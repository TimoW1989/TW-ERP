using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Betriebsmittel (CF01–CF03) unter <c>/api/ressourcen/betriebsmittel</c>.</summary>
internal static class BetriebsmittelEndpunkte
{
    private const string Was = "Betriebsmittel";

    public static void MapBetriebsmittel(this RouteGroupBuilder api)
    {
        api.MapGet("/betriebsmittel", Liste).Berechtigung(RessourcenBerechtigungen.BetriebsmittelSehen);
        api.MapGet("/betriebsmittel/vorschlag", Vorschlag).Berechtigung(RessourcenBerechtigungen.BetriebsmittelAnlegen);
        api.MapGet("/betriebsmittel/{id:guid}", Lesen).Berechtigung(RessourcenBerechtigungen.BetriebsmittelSehen);
        api.MapPost("/betriebsmittel", Anlegen).Berechtigung(RessourcenBerechtigungen.BetriebsmittelAnlegen);
        api.MapPut("/betriebsmittel/{id:guid}", Aendern).Berechtigung(RessourcenBerechtigungen.BetriebsmittelAendern);
        api.MapDelete("/betriebsmittel/{id:guid}", Loeschen).Berechtigung(RessourcenBerechtigungen.BetriebsmittelLoeschen);
        api.MapGet("/betriebsmittel/{id:guid}/aenderungen", Aenderungen).Berechtigung(RessourcenBerechtigungen.BetriebsmittelSehen);
    }

    /// <summary>Auswahllisten ohne Datenbank (Arten, Status, Eigentum, Einheiten der Standmenge).</summary>
    public static object Stamm() => new
    {
        Arten = Betriebsmittelregeln.Arten.Select(a => new { Wert = a.ToString(), Text = Betriebsmittelregeln.Text(a) }),
        Status = Enum.GetValues<Betriebsmittelstatus>().Select(s => new { Wert = s.ToString(), Text = Betriebsmittelregeln.Text(s) }),
        Eigentum = Enum.GetValues<Eigentum>().Select(e => new { Wert = e.ToString(), Text = Betriebsmittelregeln.Text(e) }),
        Standmengeneinheiten = Betriebsmittelregeln.Standmengeneinheiten.Select(e => new { e.Kennung, e.Anzeige, Dimension = e.Dimension.ToString() }),
        Betriebsmittelregeln.VorlaufTage,
    };

    private static DateOnly Heute() => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Alle Betriebsmittel (kleiner Stamm, die Oberfläche filtert); mit <paramref name="nummern"/> nur diese („Zuletzt bearbeitet“).</summary>
    private static async Task<IResult> Liste(string? nummer, string[]? nummern, string? art, string? arbeitsplatz, RessourcenDbContext db, CancellationToken ct)
    {
        var abfrage = db.Betriebsmittel.AsNoTracking();
        if (nummern is { Length: > 0 })
        {
            abfrage = abfrage.Where(b => nummern.Contains(b.Nummer));
        }
        if (!string.IsNullOrEmpty(nummer))
        {
            abfrage = abfrage.Where(b => b.Nummer == nummer);
        }
        if (!string.IsNullOrEmpty(art))
        {
            abfrage = abfrage.Where(b => b.Art == art);
        }
        if (!string.IsNullOrEmpty(arbeitsplatz))
        {
            abfrage = abfrage.Where(b => b.ArbeitsplatzNummer == arbeitsplatz);
        }
        var liste = await abfrage.OrderBy(b => b.Nummer).ToListAsync(ct);
        var plaetze = await PlatznamenAsync(db, ct);
        return Results.Ok(liste.Select(b => Ausgabe(b, plaetze)));
    }

    private static async Task<IResult> Vorschlag(INummernkreise nummern, CancellationToken ct) =>
        Results.Ok(new { Nummer = await nummern.VorschauAsync(Betriebsmittelregeln.Nummernkreis, ct) });

    private static async Task<IResult> Lesen(Guid id, RessourcenDbContext db, CancellationToken ct)
    {
        var b = await db.Betriebsmittel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return b is null ? Antworten.NichtGefunden(Was, id) : Results.Ok(Ausgabe(b, await PlatznamenAsync(db, ct)));
    }

    private static async Task<IResult> Anlegen(BetriebsmittelEingabe eingabe, RessourcenDbContext db, IBerechtigungen rechte, INummernkreise nummern, CancellationToken ct)
    {
        // Ohne saetze.sehen zählt ein gesendeter Anschaffungswert nicht (wie die Sätze am Arbeitsplatz).
        if (!await rechte.HatAsync(RessourcenBerechtigungen.SaetzeSehen, ct))
        {
            eingabe = eingabe with { AnschaffungswertEuro = null };
        }
        (eingabe, var kunde) = await KundeAsync(db, Bereinigt(eingabe), null, ct);
        if (await PruefeAsync(db, eingabe, null, kunde, ct) is { } fehler)
        {
            return fehler;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var b = new BetriebsmittelEintrag { Id = Guid.CreateVersion7(), Nummer = await NummerAsync(db, nummern, eingabe.Nummer, ct), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(b, eingabe, jetzt);
        db.AlleBetriebsmittel.Add(b);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(b.Nummer), ct)
            ?? Results.Created($"/api/ressourcen/betriebsmittel/{b.Id}", Ausgabe(b, await PlatznamenAsync(db, ct)));
    }

    /// <summary>Leer → nächste Nummer aus dem Kreis (von Hand belegte überspringen); von Hand im Kreisformat → Kreis nachziehen.</summary>
    internal static async Task<string> NummerAsync(RessourcenDbContext db, INummernkreise nummern, string? nummer, CancellationToken ct)
    {
        if (nummer is not null)
        {
            await nummern.NachziehenAsync(Betriebsmittelregeln.Nummernkreis, nummer, ct);
            return nummer;
        }
        for (var versuch = 0; ; versuch++)
        {
            var neu = (await nummern.NaechsteAsync(Betriebsmittelregeln.Nummernkreis, ct)).Text;
            if (versuch >= 100 || !await db.AlleBetriebsmittel.AnyAsync(b => b.Nummer == neu, ct))
            {
                return neu;
            }
        }
    }

    private static async Task<IResult> Aendern(Guid id, BetriebsmittelEingabe eingabe, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var b = await db.Betriebsmittel.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (b is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (!await rechte.HatAsync(RessourcenBerechtigungen.SaetzeSehen, ct))
        {
            eingabe = eingabe with { AnschaffungswertEuro = b.AnschaffungswertEuro };
        }
        if (b.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, b.Version);
        }
        (eingabe, var kunde) = await KundeAsync(db, Bereinigt(eingabe), b, ct);
        if (await PruefeAsync(db, eingabe, b, kunde, ct) is { } fehler)
        {
            return fehler;
        }
        Uebernehmen(b, eingabe, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, b, eingabe.Version);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(b.Nummer), ct)
            ?? Results.Ok(Ausgabe(b, await PlatznamenAsync(db, ct)));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, RessourcenDbContext db, CancellationToken ct)
    {
        var b = await db.Betriebsmittel.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (b is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != b.Version)
        {
            return Antworten.Konflikt(Was, b.Version);
        }
        // Noch keine Belege mit Betriebsmitteln (Plantafel, Arbeitsplan); mit ihnen kommt ein Erweiterungspunkt wie beim Arbeitsplatz.
        db.AlleBetriebsmittel.Remove(b);
        return await Antworten.SichernAsync(db, Was, "nummer", "", ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var b = await db.Betriebsmittel.Where(b => b.Id == id).Select(b => new { b.Nummer, b.ErstelltAm }).FirstOrDefaultAsync(ct);
        return b is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Betriebsmittel", b.Nummer, Von: b.ErstelltAm), rechte, ct));
    }

    private static string Doppelt(string nummer) => $"Das Betriebsmittel {nummer} gibt es schon.";

    /// <summary>Leertexte → null, Nummer getrimmt; bei eigenem Eigentum zählen Kunde und Kennzeichnung nicht.</summary>
    private static BetriebsmittelEingabe Bereinigt(BetriebsmittelEingabe e)
    {
        static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var eigen = e.Eigentum == nameof(Eigentum.Eigen);
        return e with
        {
            Nummer = T(e.Nummer),
            Bezeichnung = e.Bezeichnung?.Trim(),
            Kunde = eigen ? null : T(e.Kunde),
            Partner = eigen ? "" : e.Partner,
            Kundenkennzeichnung = eigen ? null : T(e.Kundenkennzeichnung),
            Arbeitsplatz = T(e.Arbeitsplatz),
            Standort = T(e.Standort),
            StandmengeEinheit = e.StandmengeWert is null ? null : Einheiten.Finde(e.StandmengeEinheit)?.Kennung ?? T(e.StandmengeEinheit),
            Bemerkung = T(e.Bemerkung),
            FormatLaengeMm = e.Art == nameof(Betriebsmittelart.Pressform) ? e.FormatLaengeMm : null,
            FormatBreiteMm = e.Art == nameof(Betriebsmittelart.Pressform) ? e.FormatBreiteMm : null,
            BesaeumrandMm = e.Art == nameof(Betriebsmittelart.Pressform) ? e.BesaeumrandMm : null,
        };
    }

    /// <summary>Text und Partnernummer des Eigentümers nach <see cref="Partnerangabe"/>; dazu die Meldung am Feld.</summary>
    private static async Task<(BetriebsmittelEingabe Eingabe, string? Fehler)> KundeAsync(RessourcenDbContext db, BetriebsmittelEingabe e, BetriebsmittelEintrag? vorhanden, CancellationToken ct)
    {
        var (kunde, fehler) = await Partnerangabe.PruefenAsync(db.Partnerverzeichnis, new(e.Kunde, e.Partner), vorhanden is null ? null : new(vorhanden.Kunde, vorhanden.Partner), Partnerbezugsart.Kunde, ct);
        return (e with { Kunde = kunde.Text, Partner = kunde.Partner }, fehler);
    }

    private static async Task<IResult?> PruefeAsync(RessourcenDbContext db, BetriebsmittelEingabe e, BetriebsmittelEintrag? vorhanden, string? kunde, CancellationToken ct)
    {
        var fehler = Betriebsmittelregeln.Pruefe(new Betriebsmittelwerte(e.Nummer, e.Bezeichnung, e.Art, e.Status, e.Eigentum, e.Kunde, e.Kundenkennzeichnung,
            e.Standort, e.FaelligAm, e.StandmengeWert, e.StandmengeEinheit, e.AnschaffungswertEuro, e.Bemerkung, e.FormatLaengeMm, e.FormatBreiteMm, e.BesaeumrandMm));
        if (kunde is not null)
        {
            fehler["kunde"] = kunde;
        }
        if (vorhanden is not null && e.Nummer is not null && e.Nummer != vorhanden.Nummer)
        {
            fehler["nummer"] = $"Die Nummer eines Betriebsmittels lässt sich nicht ändern ({vorhanden.Nummer}).";
        }
        else if (vorhanden is null && e.Nummer is { } nr && !fehler.ContainsKey("nummer") && await db.AlleBetriebsmittel.AnyAsync(b => b.Nummer == nr, ct))
        {
            fehler["nummer"] = Doppelt(nr);
        }
        if (e.Arbeitsplatz is { } platz && !await db.Arbeitsplaetze.AnyAsync(a => a.Nummer == platz, ct))
        {
            fehler["arbeitsplatz"] = $"Den Arbeitsplatz {platz} gibt es für diesen Mandanten nicht.";
        }
        else if (e.Arbeitsplatz is { } presse && e.Art == nameof(Betriebsmittelart.Pressform) && !(await Pressenstamm.PressenAsync(db, ct)).Any(p => p.Nummer == presse))
        {
            fehler["arbeitsplatz"] = $"Eine Pressform gehört zu einer Presse. Der Arbeitsplatz {presse} hat die Technologie Plattenpressen nicht.";
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null;
    }

    private static void Uebernehmen(BetriebsmittelEintrag b, BetriebsmittelEingabe e, DateTimeOffset jetzt)
    {
        b.Bezeichnung = e.Bezeichnung!;
        b.Art = e.Art!;
        b.Status = e.Status!;
        b.Eigentum = e.Eigentum!;
        b.Kunde = e.Kunde;
        if (b.Partner != e.Partner)
        {
            (b.Partner, b.PartnerLauf) = (e.Partner, null);
        }
        b.Kundenkennzeichnung = e.Kundenkennzeichnung;
        b.ArbeitsplatzNummer = e.Arbeitsplatz;
        b.Standort = e.Standort;
        b.FaelligAm = e.FaelligAm;
        b.StandmengeWert = e.StandmengeWert;
        b.StandmengeEinheit = e.StandmengeEinheit;
        b.AnschaffungswertEuro = e.AnschaffungswertEuro;
        b.Bemerkung = e.Bemerkung;
        b.FormatLaengeMm = e.FormatLaengeMm;
        b.FormatBreiteMm = e.FormatBreiteMm;
        b.BesaeumrandMm = e.BesaeumrandMm;
        b.GeaendertAm = jetzt;
    }

    private static Task<Dictionary<string, string>> PlatznamenAsync(RessourcenDbContext db, CancellationToken ct) =>
        db.Arbeitsplaetze.AsNoTracking().ToDictionaryAsync(a => a.Nummer, a => a.Bezeichnung, ct);

    internal static BetriebsmittelInfo Info(BetriebsmittelEintrag b, DateOnly heute)
    {
        var art = Enum.Parse<Betriebsmittelart>(b.Art);
        var status = Enum.Parse<Betriebsmittelstatus>(b.Status);
        var frist = Betriebsmittelregeln.Frist(b.FaelligAm, heute);
        return new BetriebsmittelInfo(b.Nummer, b.Bezeichnung, art, status, Enum.Parse<Eigentum>(b.Eigentum), b.Kunde, b.Kundenkennzeichnung,
            b.ArbeitsplatzNummer, b.Standort, b.FaelligAm, frist, Betriebsmittelregeln.Einsetzbar(art, status, frist),
            b.StandmengeWert is { } w ? new Menge(w, b.StandmengeEinheit!) : null, b.FormatLaengeMm, b.FormatBreiteMm, b.BesaeumrandMm);
    }

    private static BetriebsmittelAusgabe Ausgabe(BetriebsmittelEintrag b, IReadOnlyDictionary<string, string> plaetze)
    {
        var i = Info(b, Heute());
        return new BetriebsmittelAusgabe(b.Id, b.Nummer, b.Bezeichnung, b.Art, Betriebsmittelregeln.Text(i.Art), b.Status, Betriebsmittelregeln.Text(i.Status),
            b.Eigentum, b.Kunde, b.Kundenkennzeichnung, b.ArbeitsplatzNummer,
            b.ArbeitsplatzNummer is { } p ? plaetze.GetValueOrDefault(p) : null,
            b.Standort, b.FaelligAm, i.Frist.ToString(), i.Einsetzbar, b.StandmengeWert, b.StandmengeEinheit,
            b.StandmengeEinheit is { } e ? Einheiten.Anzeige(e) : null, b.AnschaffungswertEuro, b.Bemerkung, b.Version, b.GeaendertAm, b.Partner, b.FormatLaengeMm, b.FormatBreiteMm, b.BesaeumrandMm);
    }
}

/// <summary>Vertrag <see cref="IBetriebsmittelAuskunft"/> (Plantafel, Kalkulation, Instandhaltung); Frist zum heutigen Tag.</summary>
internal sealed class BetriebsmittelAuskunft(RessourcenDbContext db) : IBetriebsmittelAuskunft
{
    private static DateOnly Heute() => DateOnly.FromDateTime(DateTime.Now);

    public async Task<IReadOnlyList<BetriebsmittelInfo>> AlleAsync(Betriebsmittelart? art = null, CancellationToken ct = default)
    {
        var a = art?.ToString();
        var liste = await db.Betriebsmittel.AsNoTracking().Where(b => a == null || b.Art == a).OrderBy(b => b.Nummer).ToListAsync(ct);
        return [.. liste.Select(b => BetriebsmittelEndpunkte.Info(b, Heute()))];
    }

    public async Task<IReadOnlyDictionary<string, BetriebsmittelInfo>> LesenAsync(IEnumerable<string> nummern, CancellationToken ct = default)
    {
        var liste = nummern.Distinct().ToList();
        var treffer = await db.Betriebsmittel.AsNoTracking().Where(b => liste.Contains(b.Nummer)).ToListAsync(ct);
        return treffer.ToDictionary(b => b.Nummer, b => BetriebsmittelEndpunkte.Info(b, Heute()));
    }

    public async Task<IReadOnlyList<BetriebsmittelInfo>> FuerArbeitsplatzAsync(string arbeitsplatznummer, CancellationToken ct = default)
    {
        var liste = await db.Betriebsmittel.AsNoTracking().Where(b => b.ArbeitsplatzNummer == arbeitsplatznummer).OrderBy(b => b.Nummer).ToListAsync(ct);
        return [.. liste.Select(b => BetriebsmittelEndpunkte.Info(b, Heute()))];
    }
}

/// <summary>Startwert des Kreises <c>ressourcen.betriebsmittel</c>: höchste vorhandene <c>BM-NNNNN</c> im Mandanten.</summary>
internal sealed class BetriebsmittelNummernbestand(RessourcenDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Betriebsmittelregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        var anfang = Nummernformat.Anfang(Betriebsmittelregeln.Nummernformat, 0);
        var vorhandene = await db.AlleBetriebsmittel.AsNoTracking().Where(b => b.Nummer.StartsWith(anfang)).Select(b => b.Nummer).ToListAsync(ct);
        return Betriebsmittelregeln.HoechsteLaufnummer(vorhandene);
    }
}
