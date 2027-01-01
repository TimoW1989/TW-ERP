using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Ein Prüfmittel mit seinem ganzen Verlauf.</summary>
internal sealed record Akte(PruefmittelEintrag Mittel, List<KalibriervorgangEintrag> Vorgaenge, List<MeldungEintrag> Meldungen)
{
    /// <summary>In welchen Sendungen es war oder ist; mit geladener <see cref="PositionEintrag.Sendung"/>.</summary>
    public List<PositionEintrag> Positionen { get; init; } = [];

    /// <summary>Die offene Ausgabe; null = es ist nicht ausgegeben.</summary>
    public AusleiheEintrag? Ausleihe { get; init; }

    public PositionEintrag? Unterwegs => Positionen.Find(p => p.Stand == Positionsstand.Unterwegs);
}

/// <summary>Laden, Ändern unter Zeilensperre und Ausgeben; Status und Fälligkeit kommen immer aus <see cref="Lebenslauf"/>.</summary>
internal sealed class Pruefmitteldienst(PruefmittelDbContext db, IAktuellerBenutzer benutzer, TimeProvider zeit)
{
    public const string Was = "Prüfmittel";

    private EinstellungEintrag? _einstellung;
    private IReadOnlyList<Pruefmitteltyp>? _typen;

    public DateTimeOffset Jetzt => zeit.GetUtcNow();

    public DateOnly Heute => Betriebsuhr.Heute(zeit);

    public string Benutzer => benutzer.Name;

    public async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => _einstellung ??= await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    public async Task<IReadOnlyList<Pruefmitteltyp>> TypenAsync(CancellationToken ct) => _typen ??= Typkatalog.Mit((await db.Typen.AsNoTracking().Include(t => t.Messpunkte).ToListAsync(ct)).Select(t => t.Typ));

    public async Task<Akte> AkteAsync(PruefmittelEintrag p, CancellationToken ct) => new(p, await db.Vorgaenge.Where(v => v.PruefmittelId == p.Id).Include(v => v.Messwerte).Include(v => v.Normale).AsSplitQuery().ToListAsync(ct), await db.Meldungen.Where(m => m.PruefmittelId == p.Id).ToListAsync(ct))
    {
        Positionen = await db.Positionen.Where(x => x.PruefmittelId == p.Id).Include(x => x.Sendung).ToListAsync(ct),
        Ausleihe = await db.Ausleihen.FirstOrDefaultAsync(x => x.PruefmittelId == p.Id && x.ZurueckAm == null, ct),
    };

    /// <summary>
    /// Sperrt das Prüfmittel, prüft den gesehenen Stand, ändert, rechnet neu und sichert. Was andere Module oder der Nummernkreis liefern, holt der Aufrufer vorher: Die Transaktion braucht so keine zweite Verbindung.
    /// </summary>
    /// <param name="version">null: ohne Vergleich (Sperren).</param>
    /// <param name="tun">Liefert eine Ablehnung oder null.</param>
    /// <param name="nurVorgang">Am Prüfmittel ändert sich nichts, etwa bei einem Messwert: Dann behält es seine Version, und wer nebenher den Stamm pflegt, bekommt keinen Konflikt.</param>
    public async Task<(IResult? Problem, Akte? Akte)> SchreibenAsync(string nummer, int? version, Func<Akte, IResult?> tun, CancellationToken ct, bool nurVorgang = false)
    {
        await EinstellungAsync(ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.SperrenAsync(nummer, ct) is not { } p)
        {
            return (Antworten.NichtGefunden(Was, nummer), null);
        }
        if (version is { } v && v != p.Version)
        {
            return (Antworten.Konflikt(Was, p.Version), null);
        }
        var akte = await AkteAsync(p, ct);
        var vorher = p.Status;
        if (tun(akte) is { } abgelehnt)
        {
            return (abgelehnt, null);
        }
        if (!nurVorgang)
        {
            Antworten.NaechsteVersion(db, p, p.Version);
            p.GeaendertAm = Jetzt;
        }
        if (p.Status != vorher)
        {
            StatusMelden(p);
        }
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return (problem, null);
        }
        await transaktion.CommitAsync(ct);
        return (null, akte);
    }

    public void StatusMelden(PruefmittelEintrag p)
    {
        if (p.Status == Pruefmittelstatus.Frei)
        {
            db.Veroeffentlichen(new PruefmittelFreigegeben(p.Nummer, p.Bezeichnung, p.FaelligAm));
        }
        else if (p.Status is Pruefmittelstatus.Gesperrt or Pruefmittelstatus.Verloren)
        {
            db.Veroeffentlichen(new PruefmittelGesperrt(p.Nummer, p.Bezeichnung, p.Sperrtext ?? Pruefmittelregeln.Text(p.Status), p.Arbeitsplatz, Jetzt));
        }
    }

    /// <summary>
    /// Wie <see cref="SchreibenAsync(string, int?, Func{Akte, IResult?}, CancellationToken, bool)"/> für eine Sendung mit allen ihren Prüfmitteln: erst die Sendung sperren, dann die Prüfmittel in fester Reihenfolge.
    /// </summary>
    /// <param name="tun">Bekommt die Akten nach Prüfmittelnummer; wessen Status sich ändert, bekommt eine neue Version.</param>
    public async Task<IResult?> SendungSchreibenAsync(string nummer, int version, Func<SendungEintrag, IReadOnlyDictionary<string, Akte>, IResult?> tun, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.SendungSperrenAsync(nummer, ct) is not { } gesehen)
        {
            return Antworten.NichtGefunden(SendungEndpunkte.Was, nummer);
        }
        if (gesehen.Version != version)
        {
            return Antworten.Konflikt(SendungEndpunkte.Was, gesehen.Version);
        }
        await db.AlleSperrenAsync([.. gesehen.Positionen.Select(p => p.Pruefmittel)], ct);
        // Erst jetzt lesen: Ein Rücklauf sperrt nur das Prüfmittel und kann eben noch gebucht worden sein.
        var s = await db.Sendungen.Include(x => x.Positionen).FirstAsync(x => x.Nummer == nummer, ct);
        var akten = new Dictionary<string, Akte>(StringComparer.Ordinal);
        foreach (var n in s.Positionen.Select(p => p.Pruefmittel))
        {
            akten[n] = await AkteAsync(await db.Pruefmittel.Include(p => p.Messpunkte).FirstAsync(p => p.Nummer == n, ct), ct);
        }
        var vorher = akten.Values.ToDictionary(a => a.Mittel.Nummer, a => a.Mittel.Status, StringComparer.Ordinal);
        if (tun(s, akten) is { } abgelehnt)
        {
            return abgelehnt;
        }
        foreach (var p in akten.Values.Select(a => a.Mittel).Where(p => p.Status != vorher[p.Nummer]))
        {
            Antworten.NaechsteVersion(db, p, p.Version);
            p.GeaendertAm = Jetzt;
            StatusMelden(p);
        }
        Antworten.NaechsteVersion(db, s, version);
        if (await Antworten.SichernAsync(db, SendungEndpunkte.Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    /// <summary>
    /// Status, Sperrtext und Fälligkeit aus dem Verlauf. Ausgemustertes bleibt es. Außer Haus folgt aus der Sendung; ohne Sendung (übernommen aus den Betriebsmitteln) endet es mit einer Kalibrierung oder Meldung.
    /// Der Rücklauf allein gibt nichts frei: Bis eine Kalibrierung ab dem Versandtag bestanden ist, bleibt das Prüfmittel gesperrt.
    /// </summary>
    /// <param name="zurueck">Das Prüfmittel ist nachweislich wieder da.</param>
    public static void NeuRechnen(Akte a, bool zurueck = false)
    {
        var p = a.Mittel;
        var fehlt = a.Positionen.Exists(x => x.Stand == Positionsstand.NichtZurueck);
        var e = Lebenslauf.Rechnen(p.Klasse, p.IntervallMonate, p.UebernommeneFrist,
            a.Vorgaenge.Where(v => v.Status == Vorgangsstatus.Abgeschlossen).Select(v => new Kalibrierstand(v.Nummer, v.Art, v.Weg, v.Datum, v.ErfasstAm, v.AbgeschlossenAm!.Value, v.Hinterlassen!.Value, v.NaechsteFaelligkeit)),
            // Von Hand freigegeben heißt nicht nachgemessen: Wird das Hilfsmittel wieder überwacht, zählt die Meldung wieder.
            a.Meldungen.Where(m => m.FreigegebenAm is null || p.Klasse != Pruefmittelklasse.Hilfsmittel).Select(m => new Meldestand(m.Id, m.Grund, m.Text, m.Tag, m.Zeit) { Fehlt = fehlt && m.Grund == Sperrgrund.Verloren && m.FreigegebenAm is null })
                .Concat(a.Positionen.Where(x => x.Stand == Positionsstand.Zurueck && p.Klasse != Pruefmittelklasse.Hilfsmittel).Select(x => new Meldestand(x.Id, Sperrgrund.Sonstiges, Versandregeln.Ruecklaufsperre(x.Sendung!.Nummer), x.Sendung.Versandtag!.Value, x.Sendung.VersendetAm!.Value) { NurDanachErfasst = true })));
        foreach (var m in a.Meldungen)
        {
            m.ErledigtDurch = e.Erledigt.GetValueOrDefault(m.Id);
        }
        p.FaelligAm = e.FaelligAm;
        // Durchgefallen beim Labor: Dann fehlt nicht mehr die Bewertung, sondern ein brauchbares Prüfmittel.
        if (a.Positionen.Find(x => x.Stand == Positionsstand.Zurueck && Versandregeln.Ruecklaufsperre(x.Sendung!.Nummer) == e.Sperrtext) is { } zuletzt
            && a.Vorgaenge.Where(v => v.Status == Vorgangsstatus.Abgeschlossen && v.Datum >= zuletzt.Sendung!.Versandtag && v.ErfasstAm > zuletzt.Sendung.VersendetAm).MaxBy(v => v.AbgeschlossenAm) is { Hinterlassen: Kalibrierurteil.NichtBestanden } durchgefallen)
        {
            e = e with { Sperrtext = Lebenslauf.NichtBestanden(durchgefallen.Nummer) };
        }
        if (p.Status != Pruefmittelstatus.Ausgemustert && e.Status != Pruefmittelstatus.Verloren && a.Unterwegs is not null)
        {
            (p.Status, p.Sperrtext) = (Pruefmittelstatus.AusserHaus, e.Sperrtext);
            return;
        }
        if (p.Status == Pruefmittelstatus.Ausgemustert || (p.Status == Pruefmittelstatus.AusserHaus && !zurueck && e.Status == Pruefmittelstatus.Frei))
        {
            return;
        }
        (p.Status, p.Sperrtext) = (e.Status, e.Sperrtext);
    }

    /// <summary>Legt die Meldung an und sperrt. Derselbe Bezug zählt nur einmal.</summary>
    public void Melden(Akte a, Sperrgrund grund, string? text, string? bezug)
    {
        if (bezug is not null && a.Meldungen.Exists(m => m.Bezug == bezug))
        {
            return;
        }
        var m = new MeldungEintrag { Id = Guid.CreateVersion7(), PruefmittelId = a.Mittel.Id, Grund = grund, Text = text, Bezug = bezug, Tag = Heute, Zeit = Jetzt, Von = Benutzer };
        db.Meldungen.Add(m);
        a.Meldungen.Add(m);
        if (grund == Sperrgrund.Verloren && a.Unterwegs is { } position)
        {
            position.Stand = Positionsstand.NichtZurueck;
        }
        NeuRechnen(a);
    }

    /// <summary>Das Prüfmittel ist wieder da, auch wenn es beim Versand verloren oder beim Labor verschrottet hieß: Die Sendung wartet und vermisst dann nichts mehr. Frei macht das nicht.</summary>
    public void WiederDa(Akte a)
    {
        a.Meldungen.Where(m => m.Grund == Sperrgrund.Verloren).ToList().ForEach(m => m.FreigegebenAm ??= Jetzt);
        foreach (var x in a.Positionen.Where(x => x.Stand == Positionsstand.NichtZurueck))
        {
            (x.Stand, x.ZurueckAm, x.ZurueckVon) = (Positionsstand.Zurueck, Jetzt, Benutzer);
        }
    }

    /// <summary>Was am Stamm fehlt; Grundlage der Arbeitsliste nach dem Umzug.</summary>
    /// <param name="mitPunkten">Hat der Plan Messpunkte?</param>
    public static IReadOnlyList<string> Fehlt(PruefmittelEintrag p, bool mitPunkten)
    {
        List<string> f = [];
        if (p.Typ is null)
        {
            f.Add("Typ");
        }
        if (p.Seriennummer is null)
        {
            f.Add("Seriennummer");
        }
        if (p.IntervallMonate is null && p.Klasse != Pruefmittelklasse.Hilfsmittel)
        {
            f.Add("Intervall");
        }
        if (p.Weg == Kalibrierweg.Intern && !mitPunkten)
        {
            f.Add("Messpunkte");
        }
        return f;
    }

    public async Task<PruefmittelInfo> InfoAsync(PruefmittelEintrag p, DateOnly? stichtag, CancellationToken ct)
    {
        var tag = stichtag ?? Heute;
        var grund = Pruefmittelregeln.Hindernis(p.Stand, tag);
        return new(p.Nummer, p.Bezeichnung, p.Typ, p.Klasse, p.Status, p.Seriennummer, p.MessbereichVon, p.MessbereichBis, p.Einheit, p.Aufloesung, p.Fehlergrenze, p.Einschraenkung, p.Arbeitsplatz, p.FaelligAm,
            Pruefmittelregeln.Frist(p.FaelligAm, tag, (await EinstellungAsync(ct)).VorlaufTage), grund is null, grund);
    }

    /// <summary>Spätester Tag, wenn die Frist abgelaufen ist und sich noch übersteuern lässt.</summary>
    public DateOnly? UebersteuerbarBis(PruefmittelEintrag p, EinstellungEintrag einstellung)
    {
        if (p.Status != Pruefmittelstatus.Frei || p.Klasse == Pruefmittelklasse.Hilfsmittel || !(p.FaelligAm < Heute) || einstellung.UebersteuernTage == 0)
        {
            return null;
        }
        var bis = Pruefmittelregeln.UebersteuernBisHoechstens(Heute, p.GeltendesSeit, einstellung.UebersteuernTage);
        return bis >= Heute ? bis : null;
    }

    public async Task<Pruefmittelausgabe> AusgabeAsync(Akte a, CancellationToken ct)
    {
        var p = a.Mittel;
        var einstellung = await EinstellungAsync(ct);
        var typ = (await TypenAsync(ct)).FirstOrDefault(t => t.Schluessel == p.Typ);
        var hindernis = Pruefmittelregeln.Hindernis(p.Stand, Heute);
        var vorgaenge = a.Vorgaenge.OrderByDescending(v => v.Datum).ThenByDescending(v => v.ErfasstAm).ToList();
        var bewertet = vorgaenge.Find(v => v.Status == Vorgangsstatus.Abgeschlossen);
        // Eine Sperre, die nur vom Rücklauf kommt, macht aus der regelmäßigen Kalibrierung keine außer der Reihe.
        var ausserDerReihe = p.Status is Pruefmittelstatus.Gesperrt or Pruefmittelstatus.Verloren || (p.Status == Pruefmittelstatus.AusserHaus && p.Sperrtext is not null);
        var nurRuecklauf = a.Positionen.Exists(x => x.Stand == Positionsstand.Zurueck) && bewertet?.Hinterlassen != Kalibrierurteil.NichtBestanden && !a.Meldungen.Exists(m => m.ErledigtDurch is null);
        var art = bewertet is null && p.UebernommeneFrist is null ? Kalibrierart.Erstpruefung : ausserDerReihe && !nurRuecklauf ? Kalibrierart.Ausserplanmaessig : Kalibrierart.Regel;
        return new(p.Nummer, p.Version, p.Bezeichnung, p.Typ, typ?.Bezeichnung ?? p.Typ, typ?.VorEinsatz, typ?.Richtlinie, p.Klasse, p.Status, p.Sperrtext, p.Hersteller, p.Modell, p.Seriennummer, p.MessbereichVon, p.MessbereichBis, p.Einheit, p.Aufloesung, p.FehlergrenzeFest,
            p.FehlergrenzeJeLaenge, p.Einschraenkung, p.Arbeitsplatz, p.Standort, p.Eigentum, p.Kunde, p.Partner, p.Mitarbeiter, p.Fremdkennzeichnung, p.AngeschafftAm, p.AnschaffungswertEuro, p.Bemerkung, p.Weg, p.IntervallMonate, p.Labor, p.FaelligAm,
            Pruefmittelregeln.Frist(p.FaelligAm, Heute, einstellung.VorlaufTage), hindernis is null, hindernis, p.GeltendBis, p.GeltendBis is null ? null : p.UebersteuertGrund, p.GeltendBis is null ? null : p.UebersteuertVon, UebersteuerbarBis(p, einstellung), Fehlt(p, p.Messpunkte.Count > 0), art,
            p.Weg == Kalibrierweg.Intern ? vorgaenge.FirstOrDefault(v => v.Weg == Kalibrierweg.Intern)?.Pruefer ?? Benutzer : p.Labor ?? vorgaenge.FirstOrDefault(v => v.Weg == p.Weg)?.Pruefer, p.Umgezogen,
            [.. vorgaenge.Select(v => Vorgangszeile.Aus(v, Kosten(a, v)))],
            [.. a.Meldungen.OrderByDescending(m => m.Zeit).Select(m => new Meldungszeile(m.Grund, Pruefmittelregeln.Text(m.Grund), m.Text, m.Zeit, m.Von, m.ErledigtDurch ?? (m.FreigegebenAm is not null && (p.Klasse == Pruefmittelklasse.Hilfsmittel || m.Grund == Sperrgrund.Verloren) ? "Freigabe" : null)))],
            p.Plan, vorgaenge.Find(v => v.Status == Vorgangsstatus.InArbeit)?.Nummer, a.Ausleihe is { } x ? Ausleihzeile.Aus(x, p, Heute) : null, Bezug(a), Gesamtkosten(a));
    }

    /// <summary>Kosten stehen an genau einer Stelle: bei einer Sendung an deren Position, sonst am Vorgang.</summary>
    private static decimal? Kosten(Akte a, KalibriervorgangEintrag v) => v.Sendung is { } nummer ? a.Positionen.Find(x => x.Sendung!.Nummer == nummer)?.KostenEuro : v.KostenEuro;

    /// <summary>Was bezahlt ist, zählt auch, wenn die Kalibrierung dazu storniert worden ist; null, solange nichts eingetragen ist.</summary>
    internal static decimal? Gesamtkosten(Akte a)
    {
        List<decimal> kosten = [.. a.Vorgaenge.Where(v => v.Sendung is null && v.Status != Vorgangsstatus.Storniert).Select(v => v.KostenEuro).OfType<decimal>(), .. a.Positionen.Where(x => x.Stand != Positionsstand.Storniert).Select(x => x.KostenEuro).OfType<decimal>()];
        return kosten.Count == 0 ? null : kosten.Sum();
    }

    private static Sendungsbezug? Bezug(Akte a)
    {
        KalibriervorgangEintrag? Zu(PositionEintrag x) => a.Vorgaenge.FindAll(v => v.Sendung == x.Sendung!.Nummer && v.Status != Vorgangsstatus.Storniert).MaxBy(v => v.ErfasstAm);
        var position = a.Positionen.Find(x => x.Stand is Positionsstand.Vorgesehen or Positionsstand.Unterwegs)
            ?? a.Positionen.Where(x => x.Stand == Positionsstand.Zurueck && Zu(x)?.Status != Vorgangsstatus.Abgeschlossen).MaxBy(x => x.ZurueckAm);
        return position is { Sendung: { } s } ? new(s.Nummer, position.Stand, s.Labor, s.Versandtag, s.Ruecktermin, Zu(position)?.Nummer) : null;
    }
}
