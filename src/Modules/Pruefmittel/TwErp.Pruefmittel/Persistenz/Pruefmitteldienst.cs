using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Ein Prüfmittel mit seinem ganzen Verlauf.</summary>
internal sealed record Akte(PruefmittelEintrag Mittel, List<KalibriervorgangEintrag> Vorgaenge, List<MeldungEintrag> Meldungen);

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

    public async Task<Akte> AkteAsync(PruefmittelEintrag p, CancellationToken ct) => new(p, await db.Vorgaenge.Where(v => v.PruefmittelId == p.Id).Include(v => v.Messwerte).Include(v => v.Normale).AsSplitQuery().ToListAsync(ct), await db.Meldungen.Where(m => m.PruefmittelId == p.Id).ToListAsync(ct));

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

    /// <summary>Status, Sperrtext und Fälligkeit aus dem Verlauf. Ausgemustertes bleibt es; außer Haus endet mit einer Kalibrierung oder Meldung.</summary>
    /// <param name="zurueck">Das Prüfmittel ist nachweislich wieder da.</param>
    public static void NeuRechnen(Akte a, bool zurueck = false)
    {
        var p = a.Mittel;
        var e = Lebenslauf.Rechnen(p.Klasse, p.IntervallMonate, p.UebernommeneFrist,
            a.Vorgaenge.Where(v => v.Status == Vorgangsstatus.Abgeschlossen).Select(v => new Kalibrierstand(v.Nummer, v.Art, v.Weg, v.Datum, v.ErfasstAm, v.AbgeschlossenAm!.Value, v.Hinterlassen!.Value, v.NaechsteFaelligkeit)),
            // Von Hand freigegeben heißt nicht nachgemessen: Wird das Hilfsmittel wieder überwacht, zählt die Meldung wieder.
            a.Meldungen.Where(m => m.FreigegebenAm is null || p.Klasse != Pruefmittelklasse.Hilfsmittel).Select(m => new Meldestand(m.Id, m.Grund, m.Text, m.Tag, m.Zeit)));
        foreach (var m in a.Meldungen)
        {
            m.ErledigtDurch = e.Erledigt.GetValueOrDefault(m.Id);
        }
        p.FaelligAm = e.FaelligAm;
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
        NeuRechnen(a);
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
        var art = !vorgaenge.Exists(v => v.Status == Vorgangsstatus.Abgeschlossen) && p.UebernommeneFrist is null ? Kalibrierart.Erstpruefung : p.Status is Pruefmittelstatus.Gesperrt or Pruefmittelstatus.Verloren ? Kalibrierart.Ausserplanmaessig : Kalibrierart.Regel;
        return new(p.Nummer, p.Version, p.Bezeichnung, p.Typ, typ?.Bezeichnung ?? p.Typ, typ?.VorEinsatz, typ?.Richtlinie, p.Klasse, p.Status, p.Sperrtext, p.Hersteller, p.Modell, p.Seriennummer, p.MessbereichVon, p.MessbereichBis, p.Einheit, p.Aufloesung, p.FehlergrenzeFest,
            p.FehlergrenzeJeLaenge, p.Einschraenkung, p.Arbeitsplatz, p.Standort, p.Eigentum, p.Kunde, p.Partner, p.Mitarbeiter, p.Fremdkennzeichnung, p.AngeschafftAm, p.AnschaffungswertEuro, p.Bemerkung, p.Weg, p.IntervallMonate, p.Labor, p.FaelligAm,
            Pruefmittelregeln.Frist(p.FaelligAm, Heute, einstellung.VorlaufTage), hindernis is null, hindernis, p.GeltendBis, p.GeltendBis is null ? null : p.UebersteuertGrund, p.GeltendBis is null ? null : p.UebersteuertVon, UebersteuerbarBis(p, einstellung), Fehlt(p, p.Messpunkte.Count > 0), art,
            p.Weg == Kalibrierweg.Intern ? vorgaenge.FirstOrDefault(v => v.Weg == Kalibrierweg.Intern)?.Pruefer ?? Benutzer : p.Labor ?? vorgaenge.FirstOrDefault(v => v.Weg == p.Weg)?.Pruefer, p.Umgezogen,
            [.. vorgaenge.Select(Vorgangszeile.Aus)],
            [.. a.Meldungen.OrderByDescending(m => m.Zeit).Select(m => new Meldungszeile(m.Grund, Pruefmittelregeln.Text(m.Grund), m.Text, m.Zeit, m.Von, m.ErledigtDurch ?? (m.FreigegebenAm is not null && (p.Klasse == Pruefmittelklasse.Hilfsmittel || m.Grund == Sperrgrund.Verloren) ? "Freigabe" : null)))],
            p.Plan, vorgaenge.Find(v => v.Status == Vorgangsstatus.InArbeit)?.Nummer);
    }
}
