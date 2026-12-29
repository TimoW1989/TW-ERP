using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Ansicht der Arbeitsliste MM05.</summary>
public enum Vorartikelansicht
{
    Offen,

    /// <summary>Freigegebene Artikel mit einem Zeichnungsindex „in Arbeit“: Aufgabe der Arbeitsvorbereitung.</summary>
    IndexOffen,
    Archivvorschlag,
    Archiviert,
}

/// <summary>Einzelne Anlage in MM05; Felder wie <see cref="Vorartikelauftrag"/>, Prüfung am Feld.</summary>
public sealed record VorartikelEingabe(string? Kunde, string? Zeichnungsnummer, string? Index, string? Bezeichnung, string? Vorlage, string? Werkstoff = null, string? KundenSachnummer = null,
    string? Oberflaeche = null, decimal? GewichtKg = null, string? Partner = null);

/// <summary>
/// Berichtigung eines Vorartikels in MM05; nicht genannte Felder (null) bleiben, eine leere Kann-Angabe wird gelöscht.
/// <paramref name="Werkstoff"/> ist der Text der Zeichnung, <paramref name="WerkstoffNummer"/> ordnet einen Werkstoff des Stamms zu und
/// lässt den Text stehen.
/// </summary>
public sealed record VorartikelBerichtigung(int Version, string? Kunde = null, string? Zeichnungsnummer = null, string? Bezeichnung = null, string? Vorlage = null,
    string? Werkstoff = null, string? WerkstoffNummer = null, string? KundenSachnummer = null, string? Oberflaeche = null, decimal? GewichtKg = null, string? Partner = null);

/// <summary>Nachgereichter Index eines Artikels mit „Index offen“.</summary>
public sealed record Indexnachtrag(string? Index);

/// <summary>Schon vorhandener Artikel zu Kunde und Zeichnung, bevor etwas erfasst ist.</summary>
public sealed record BekannteZeichnung(string Artikel, string Bezeichnung, string Status, bool Gesperrt, string? Sperrgrund, string? Vorlage, string? Werkstoff, IReadOnlyList<Artikelindexstand> Indizes);

/// <summary>
/// Ergebnis der Anlage oder Berichtigung („Berichtigt“) mit dem Stand des Artikels danach. <paramref name="Berichtigbar"/>: der Aufrufer
/// darf abweichende Angaben übernehmen.
/// </summary>
public sealed record VorartikelAntwort(string Befund, string Artikel, string Index, string Status, IReadOnlyList<string> Hinweise, Guid Id, int Version,
    bool Gesperrt, string? Sperrgrund, bool Berichtigbar, IReadOnlyList<Vorartikelabweichung> Abweichungen, IReadOnlyList<Werkstoffvorschlag> Werkstoffvorschlaege);

/// <summary>
/// Zeile der Arbeitsliste. <paramref name="Fehlend"/>: was zur Freigabe noch fehlt (leer = freigebbar). <paramref name="Index"/> ist der
/// neueste, in der Ansicht „Index offen“ der neueste in Arbeit. <paramref name="Berichtigbar"/>: für den Aufrufer.
/// </summary>
public sealed record Vorartikelzeile(Guid Id, string Nummer, string Bezeichnung, string? Kunde, string? Zeichnungsnummer, string? Index, string? Indexstatus, int WeitereIndizes,
    string? VorlageBezeichnung, string? Werkstoff, string? KundenSachnummer, bool Gesperrt, IReadOnlyList<string> Fehlend, DateTimeOffset ZuletztAm, int Version,
    Guid? IndexId, string? AktuellerIndex, string? Vorlage, string? WerkstoffNummer, string? WerkstoffText, string? Sperrgrund, bool Berichtigbar,
    string? OberflaecheText, decimal? GewichtZeichnungKg, string? Partner);

/// <summary>Arbeitsliste mit Zählern je Ansicht und der Archivfrist des Mandanten.</summary>
public sealed record Vorartikelliste : Listenseite<Vorartikelzeile>
{
    public Vorartikelliste(Listenseite<Vorartikelzeile> seite)
        : base(seite)
    {
    }

    public required int Offen { get; init; }

    public required int IndexOffen { get; init; }

    public required int Archivvorschlag { get; init; }

    public required int Archiviert { get; init; }

    public required int ArchivfristMonate { get; init; }

    public required int EinstellungVersion { get; init; }
}

/// <summary>Was zur Freigabe fehlt (Feld → Klartext) und Hinweise; <paramref name="Freigebbar"/> = nichts fehlt.</summary>
public sealed record Freigabestand(bool Freigebbar, IReadOnlyDictionary<string, string> Fehlend, IReadOnlyList<string> Hinweise);

/// <summary>
/// Freigabe zum Auftrag; <paramref name="Index"/> = bestellter Index, leer = der aktuelle. <paramref name="IndexFreigeben"/>: den
/// Index (ohne Angabe den jüngsten in Arbeit) im selben Schritt freigeben, braucht <c>material.index.freigeben</c>.
/// </summary>
public sealed record Freigabeauftrag(int Version, string? Index = null, bool IndexFreigeben = false);

public sealed record Artikelversion(Guid Id, int Version);

public sealed record Archivauftrag(IReadOnlyList<Artikelversion>? Artikel);

public sealed record Archivergebnis(IReadOnlyList<string> Archiviert, IReadOnlyList<string> Uebersprungen);

public sealed record MaterialeinstellungEingabe(int ArchivfristMonate, int Version);

/// <summary>
/// Vorartikel unter <c>/api/material/vorartikel</c> (Arbeitsliste MM05, Anlage, Archiv) und der Statuswechsel am Artikel:
/// <c>…/artikel/{id}/freigabe</c>, <c>/freigeben</c>, <c>/wiederaufnehmen</c> (Konzept Anfragebearbeitung 3).
/// </summary>
internal static class VorartikelEndpunkte
{
    private const string Was = "Artikel";
    private const int Hoechstens = 200;

    public static void MapVorartikel(this RouteGroupBuilder api)
    {
        api.MapGet("/vorartikel", Liste).Seitenweise<Vorartikelzeile>(Sortierung).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen);
        api.MapPost("/vorartikel", Anlegen).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen).ZweiVerbindungen(eigeneGrenze: true);
        api.MapPut("/vorartikel/{id:guid}", Berichtigen).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen).PrueftSelbst(MaterialBerechtigungen.ArtikelAendern);
        // Schon beim Tippen: gibt es Kunde und Zeichnung, muss nichts noch einmal eingegeben werden.
        api.MapGet("/vorartikel/bekannt", Bekannt).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen);
        api.MapGet("/vorartikel/aehnlich", Aehnlich).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen);
        api.MapPost("/vorartikel/{id:guid}/index", Nachreichen).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen);
        api.MapPost("/vorartikel/archivieren", Archivieren).Berechtigung(MaterialBerechtigungen.ArtikelArchivieren);
        api.MapPut("/vorartikel/einstellung", Einstellung).Berechtigung(MaterialBerechtigungen.ArtikelArchivieren);
        api.MapGet("/artikel/{id:guid}/freigabe", Freigabe).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/artikel/{id:guid}/freigeben", Freigeben).Berechtigung(MaterialBerechtigungen.ArtikelFreigeben).PrueftSelbst(MaterialBerechtigungen.IndexFreigeben);
        api.MapPost("/artikel/{id:guid}/wiederaufnehmen", Wiederaufnehmen).Berechtigung(MaterialBerechtigungen.ArtikelArchivieren);
    }

    private static async Task<IResult> Anlegen(VorartikelEingabe e, IVorartikel vorartikel, MaterialDbContext db, IAktuellerBenutzer benutzer, IBerechtigungen rechte, IEnumerable<IArtikelverwendung> verwendung, CancellationToken ct)
    {
        var r = await vorartikel.AnlegenOderFindenAsync(
            new Vorartikelauftrag(e.Kunde ?? "", e.Zeichnungsnummer ?? "", e.Index ?? "", e.Bezeichnung ?? "", e.Vorlage ?? "", e.Werkstoff, e.KundenSachnummer) { Oberflaeche = e.Oberflaeche, GewichtKg = e.GewichtKg, Partner = e.Partner }, ct);
        if (r.Befund == Vorartikelbefund.Abgelehnt)
        {
            return Antworten.Ungueltig("Vorartikel", r.Fehler);
        }
        var a = await db.Artikel.AsNoTracking().FirstAsync(x => x.Nummer == r.Artikel, ct);
        var antwort = new VorartikelAntwort(r.Befund.ToString(), r.Artikel!, r.Index!, r.Status!, r.Hinweise, a.Id, a.Version, r.Gesperrt, r.Sperrgrund,
            Berichtigbar(a, benutzer, await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct), await MitBelegAsync(verwendung, [a.Nummer], ct)), r.Abweichungen, r.Werkstoffvorschlaege);
        return r.Befund == Vorartikelbefund.Angelegt ? Results.Created($"/api/material/artikel?nummer={r.Artikel}", antwort) : Results.Ok(antwort);
    }

    /// <summary>Artikel zu Kunde und Zeichnungsnummer (jede Schreibweise); 204, wenn die Zeichnung neu ist.</summary>
    private static async Task<IResult> Bekannt(string? kunde, string? zeichnungsnummer, string? partner, IVorartikel vorartikel, MaterialDbContext db, CancellationToken ct)
    {
        if ((await vorartikel.BekannteAsync(kunde ?? "", partner, [zeichnungsnummer ?? ""], ct))[0].Artikel is not { } a)
        {
            return Results.NoContent();
        }
        var sperrgrund = a.Gesperrt ? await db.Artikel.AsNoTracking().Where(x => x.Nummer == a.Nummer).Select(x => x.Sperrgrund).FirstOrDefaultAsync(ct) : null;
        return Results.Ok(new BekannteZeichnung(a.Nummer, a.Bezeichnung, a.Status, a.Gesperrt, sperrgrund, a.Vorlage, a.LautZeichnung?.Werkstoff ?? a.Werkstoff, a.Indizes ?? []));
    }

    /// <summary>Artikel, die dasselbe Teil sein können, wenn <see cref="Bekannt"/> nichts findet: nur Warnungen, höchstens drei.</summary>
    private static async Task<IResult> Aehnlich(string? kunde, string? zeichnungsnummer, string? index, string? bezeichnung, string? vorlage, string? partner, IVorartikel vorartikel, CancellationToken ct) =>
        Results.Ok((await vorartikel.AehnlicheAsync(kunde ?? "", partner, [new(zeichnungsnummer ?? "", index, bezeichnung ?? "", vorlage ?? "")], ct))[0].Artikel);

    /// <summary>„Index offen“ ersetzen: darf, wer Vorartikel erfasst (der Vertrieb bekommt den Index vom Kunden).</summary>
    private static async Task<IResult> Nachreichen(Guid id, Indexnachtrag e, IVorartikel vorartikel, MaterialDbContext db, CancellationToken ct)
    {
        if (await db.Artikel.AsNoTracking().Where(x => x.Id == id).Select(x => x.Nummer).FirstOrDefaultAsync(ct) is not { } nummer)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (await vorartikel.IndexNachreichenAsync(nummer, e.Index ?? "", ct) is { } fehler)
        {
            return Antworten.Ungueltig(Was, new Dictionary<string, string> { ["index"] = fehler });
        }
        db.ChangeTracker.Clear();
        return Results.Ok(ArtikelEndpunkte.Ausgabe((await LadenAsync(db, id, ct))!, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    private static bool Berichtigbar(ArtikelEintrag a, IAktuellerBenutzer benutzer, bool darfAendern, HashSet<string> mitBeleg) =>
        Vorartikelregeln.DarfBerichtigen(Enum.Parse<Artikelstatus>(a.Status), a.Gesperrt, a.ErfasstVon is { } wer && wer == benutzer.Id && !mitBeleg.Contains(a.Nummer), darfAendern);

    /// <summary>
    /// Erfasste Angaben berichtigen, solange der Vorartikel nicht freigegeben ist: der Erfasser seine eigenen bis zur ersten Kalkulation, mit
    /// <c>material.artikel.aendern</c> jeden. Alles Weitere (Gewicht, Einheiten, Freigabe) bleibt in MM02 und der Führung.
    /// </summary>
    private static async Task<IResult> Berichtigen(Guid id, VorartikelBerichtigung e, Vorartikeldienst vorartikel, MaterialDbContext db, IAktuellerBenutzer benutzer, IBerechtigungen rechte,
        IServiceProvider dienste, IEnumerable<IArtikelverwendung> verwendung, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var darfAendern = await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct);
        if (!darfAendern && a.ErfasstVon != (benutzer.Id ?? Guid.Empty))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, MaterialBerechtigungen.ArtikelAendern,
                $"Vorartikel {a.Nummer} hat jemand anderes erfasst. Berichtigen können ihn der Erfasser, die Kalkulation und die Arbeitsvorbereitung.");
        }
        if (a.Status != nameof(Artikelstatus.Vorartikel))
        {
            return Antworten.InVerwendung(Was, $"Artikel {a.Nummer} ist {(a.Status == nameof(Artikelstatus.Freigegeben) ? "freigegeben; ändern kann ihn die Arbeitsvorbereitung (MM02)" : "archiviert; erst wieder aufnehmen")}.", "ist kein Vorartikel mehr");
        }
        var mitBeleg = darfAendern ? [] : await MitBelegAsync(verwendung, [a.Nummer], ct);
        if (mitBeleg.Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Vorartikel {a.Nummer} ist schon kalkuliert. Eine Änderung träfe die Kalkulation; berichtigen können ihn jetzt Kalkulation und Arbeitsvorbereitung.", "ist schon kalkuliert");
        }
        if (a.Gesperrt)
        {
            return Antworten.InVerwendung(Was, $"Artikel {a.Nummer} ist gesperrt{(a.Sperrgrund is { } grund ? $": {grund}" : "")}. Erst die Sperre aufheben.", "ist gesperrt");
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        var zeichnung = a.ZeichnungSchluessel;
        var (fehler, hinweise) = await vorartikel.BerichtigenAsync(a, e, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig("Vorartikel", fehler);
        }
        var ersetzt = a.ZeichnungSchluessel != zeichnung && vorartikel.ErsatzkennungErsetzt(a);
        Antworten.NaechsteVersion(db, a, e.Version);
        if (await ArtikelEndpunkte.SichernAsync(db, a, ct) is { } problem)
        {
            return problem;
        }
        if (ersetzt)
        {
            await vorartikel.DokumenteDerErsatzkennungAsync(a.Nummer, ct);
        }
        var vorschlaege = a.WerkstoffId is null ? await Werkstoffangabe.VorschlaegeAsync(db, a.WerkstoffText, ct) : [];
        return Results.Ok(new VorartikelAntwort("Berichtigt", a.Nummer, Neuester(a.Indizes)?.Index ?? "", a.Status, hinweise, a.Id, a.Version, a.Gesperrt, a.Sperrgrund,
            Berichtigbar(a, benutzer, darfAendern, mitBeleg), [], Werkstoffangabe.Ausgabe(vorschlaege)));
    }

    private static ArtikelIndexEintrag? Neuester(IEnumerable<ArtikelIndexEintrag> indizes) =>
        indizes.OrderByDescending(i => i.ErstelltAm).ThenByDescending(i => i.Index, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>„Zuletzt“ einer Zeile: der spätere Zeitpunkt von Anfrage und Änderung, wie angezeigt.</summary>
    private static readonly Listensortierung<ArtikelEintrag> Sortierung = new Listensortierung<ArtikelEintrag>("-zuletztAm", a => a.Id)
        .Mit("zuletztAm", a => a.AngefragtAm > a.GeaendertAm ? a.AngefragtAm.Value : a.GeaendertAm)
        .Mit("nummer", a => a.Nummer)
        .Mit("kunde", a => a.Kunde, a => a.Kunde == null)
        .Mit("zeichnungsnummer", a => a.Zeichnungsnummer, a => a.Zeichnungsnummer == null)
        .Mit("bezeichnung", a => a.Bezeichnung);

    /// <summary>
    /// Arbeitsliste seitenweise: offene mit der jüngsten Anfrage zuerst, Archivvorschläge mit der
    /// ältesten. Vorgeschlagen wird, was seit der Frist weder angefragt noch geändert wurde und in keinem Beleg offen ist.
    /// </summary>
    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, Vorartikelansicht? ansicht, MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, IAktuellerBenutzer benutzer, IBerechtigungen rechte,
        CancellationToken ct)
    {
        var einstellung = await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new EinstellungEintrag();
        var grenze = Vorartikelregeln.Archivgrenze(DateTimeOffset.UtcNow, einstellung.ArchivfristMonate);
        var alle = db.Artikel.AsNoTracking();
        var offen = alle.Where(a => a.Status == nameof(Artikelstatus.Vorartikel));
        var vorschlag = offen.Where(a => a.GeaendertAm < grenze && (a.AngefragtAm == null || a.AngefragtAm < grenze));
        var archiviert = alle.Where(a => a.Status == nameof(Artikelstatus.Archiviert));
        var indexOffen = alle.Where(a => a.Status == nameof(Artikelstatus.Freigegeben) && a.Indizes.Any(i => i.Status == Indexstatus.InArbeit));
        if (verwendung.Any())
        {
            var belegt = await BelegtAsync(verwendung, await vorschlag.Select(a => a.Nummer).ToListAsync(ct), ct);
            vorschlag = vorschlag.Where(a => !belegt.Contains(a.Nummer));
        }

        // Eigene Reihenfolge je Ansicht, solange der Benutzer keine wählt: in der Führung zählt, was am längsten wartet.
        (IQueryable<ArtikelEintrag> alleDerAnsicht, Func<IQueryable<ArtikelEintrag>, IOrderedQueryable<ArtikelEintrag>>? eigene) = (ansicht ?? Vorartikelansicht.Offen) switch
        {
            Vorartikelansicht.IndexOffen => (indexOffen, q => q.OrderBy(a => a.Indizes.Where(i => i.Status == Indexstatus.InArbeit).Min(i => i.ErstelltAm)).ThenBy(a => a.Nummer)),
            Vorartikelansicht.Archivvorschlag => (vorschlag, q => q.OrderBy(a => a.AngefragtAm ?? a.GeaendertAm).ThenBy(a => a.Nummer)),
            Vorartikelansicht.Archiviert => (archiviert, q => q.OrderByDescending(a => a.GeaendertAm).ThenByDescending(a => a.Nummer)),
            _ => (offen, (Func<IQueryable<ArtikelEintrag>, IOrderedQueryable<ArtikelEintrag>>?)(q => q.OrderByDescending(a => a.AngefragtAm ?? a.GeaendertAm).ThenByDescending(a => a.Nummer))),
        };
        if (anfrage.NurNummern is { Count: > 0 } nummern)
        {
            alleDerAnsicht = alleDerAnsicht.Where(a => nummern.Contains(a.Nummer));
        }
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        var abfrage = Suchtext.Woerter(anfrage.Suche).Aggregate(alleDerAnsicht, (q, wort) => q.Where(ArtikelEndpunkte.Passt(werkstoffe.Values, wort)));
        var seite = await abfrage.SeiteAsync(alleDerAnsicht, anfrage, Sortierung, q => q.Include(a => a.Einheiten).Include(a => a.Indizes), ct, eigene);
        var darfAendern = await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct);
        var mitBeleg = darfAendern ? [] : await MitBelegAsync(verwendung, [.. seite.Zeilen.Select(a => a.Nummer)], ct);
        return Results.Ok(new Vorartikelliste(seite.Mit<Vorartikelzeile>([.. seite.Zeilen.Select(a => Zeile(a, werkstoffe, Berichtigbar(a, benutzer, darfAendern, mitBeleg)))]))
        {
            Offen = await offen.CountAsync(ct),
            IndexOffen = await indexOffen.CountAsync(ct),
            Archivvorschlag = await vorschlag.CountAsync(ct),
            Archiviert = await archiviert.CountAsync(ct),
            ArchivfristMonate = einstellung.ArchivfristMonate,
            EinstellungVersion = einstellung.Version,
        });
    }

    private static async Task<HashSet<string>> BelegtAsync(IEnumerable<IArtikelverwendung> verwendung, IReadOnlyCollection<string> nummern, CancellationToken ct)
    {
        var belegt = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in verwendung)
        {
            belegt.UnionWith((await v.VerwendungAsync(nummern, ct)).Keys);
        }
        return belegt;
    }

    /// <summary>Artikel, mit denen schon jemand rechnet, auch abgeschlossen: der Erfasser darf sie nicht mehr berichtigen.</summary>
    private static async Task<HashSet<string>> MitBelegAsync(IEnumerable<IArtikelverwendung> verwendung, IReadOnlyCollection<string> nummern, CancellationToken ct)
    {
        var belegt = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in verwendung)
        {
            belegt.UnionWith((await v.RechnendeBelegeAsync(nummern, ct)).Keys);
        }
        return belegt;
    }

    private static Vorartikelzeile Zeile(ArtikelEintrag a, IReadOnlyDictionary<Guid, WerkstoffEintrag> werkstoffe, bool berichtigbar)
    {
        var w = a.WerkstoffId is { } id ? werkstoffe.GetValueOrDefault(id) : null;
        var neuester = (a.Status == nameof(Artikelstatus.Freigegeben) ? Neuester(a.Indizes.Where(i => i.Status == Indexstatus.InArbeit)) : null) ?? Neuester(a.Indizes);
        var vorlage = Artikelvorlagen.Finde(a.Vorlage);
        var fehlend = a.Status == nameof(Artikelstatus.Vorartikel) ? Fehlend(a, w) : [];
        return new(a.Id, a.Nummer, a.Bezeichnung, a.Kunde, a.Zeichnungsnummer, neuester?.Index, neuester?.Status.ToString(), Math.Max(0, a.Indizes.Count - 1),
            vorlage?.Bezeichnung, w?.Bezeichnung, a.KundenSachnummer, a.Gesperrt, [.. fehlend.Keys.Select(Kurz)], a.AngefragtAm > a.GeaendertAm ? a.AngefragtAm.Value : a.GeaendertAm, a.Version,
            neuester?.Id, a.Zeichnungsindex, a.Vorlage, w?.Nummer, a.WerkstoffText, a.Sperrgrund, berichtigbar, a.OberflaecheText, a.GewichtZeichnungKg, a.Partner);
    }

    /// <summary>Was dem Vorartikel zur Freigabe fehlt, ohne die Prüfungen gegen andere Artikel (Liste, Aufgabe „Artikel freigeben“).</summary>
    internal static Dictionary<string, string> Fehlend(ArtikelEintrag a, WerkstoffEintrag? w)
    {
        var feldfehler = Artikelvorlagen.Finde(a.Vorlage) is { } vorlage
            ? Artikelvorlagen.Pruefe(vorlage, Artikelpruefung.Vorlagenwerte(Artikelpruefung.EingabeAus(a, w?.Nummer), w?.Art == nameof(Werkstoffart.Kunststoff)))
            : [];
        return Vorartikelregeln.Freigabehindernisse(Artikelstatus.Vorartikel, a.Gesperrt, feldfehler, HatStueckgewicht(ArtikelEndpunkte.Umrechnung(a)), [.. a.Indizes], null);
    }

    /// <summary>Kurzname des fehlenden Feldes für die Liste; den ganzen Satz zeigt der Artikel.</summary>
    private static string Kurz(string feld) => feld switch
    {
        "werkstoff" => "Werkstoff",
        "stueckgewichtKg" => "Stückgewicht",
        "index" => "Indexfreigabe",
        "zeichnungsnummer" => "Zeichnungsnummer",
        "gesperrt" => "Sperre aufheben",
        _ => feld,
    };

    /// <summary>Stückgewicht von Hand oder über eine Umrechnung Stk ↔ kg.</summary>
    internal static bool HatStueckgewicht(Artikelumrechnung u) => Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", u).Ok;

    private static async Task<ArtikelEintrag?> LadenAsync(MaterialDbContext db, Guid id, CancellationToken ct) =>
        await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <summary>Alle Regeln einer Neuanlage plus Stückgewicht und freigegebener Index; Hinweise auf dieselbe Zeichnung bei anderen Kunden.</summary>
    private static async Task<(Dictionary<string, string> Fehlend, List<string> Hinweise)> FreigabestandAsync(ArtikelEintrag a, string? index, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IBerechtigungen rechte, CancellationToken ct)
    {
        var werkstoff = a.WerkstoffId is { } w ? await db.Werkstoffe.AsNoTracking().Where(x => x.Id == w).Select(x => x.Nummer).FirstOrDefaultAsync(ct) : null;
        var (fehler, _) = await Artikelpruefung.PruefeAsync(db, await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct), Artikelpruefung.EingabeAus(a, werkstoff), a, ct, freigabe: true);
        MitZeichnungstext(fehler, a);
        return (Vorartikelregeln.Freigabehindernisse(Enum.Parse<Artikelstatus>(a.Status), a.Gesperrt, fehler, HatStueckgewicht(ArtikelEndpunkte.Umrechnung(a)), [.. a.Indizes], index),
            await Vorartikeldienst.FremdeAsync(db, a.KundeSchluessel, a.Partner, a.ZeichnungSchluessel, a.Id, await rechte.HatAsync(Dublettensuche.KundenRecht, ct), ct));
    }

    /// <summary>Fehlt der Werkstoff, sagt die Meldung, was auf der Zeichnung steht.</summary>
    internal static void MitZeichnungstext(Dictionary<string, string> fehler, ArtikelEintrag a)
    {
        if (a.WerkstoffId is null && a.WerkstoffText is { } text && fehler.TryGetValue("werkstoff", out var meldung))
        {
            fehler["werkstoff"] = $"{meldung} Auf der Zeichnung steht „{text}“.";
        }
    }

    private static async Task<IResult> Freigabe(Guid id, string? index, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var (fehlend, hinweise) = await FreigabestandAsync(a, index, db, zaehleinheiten, rechte, ct);
        return Results.Ok(new Freigabestand(fehlend.Count == 0, fehlend, hinweise));
    }

    /// <summary>Vorartikel → Freigegeben mit Ereignis <see cref="ArtikelFreigegeben"/> in derselben Transaktion; ab jetzt ist die Vorlage fest.</summary>
    private static async Task<IResult> Freigeben(Guid id, Freigabeauftrag e, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.IndexFreigeben && !await rechte.HatAsync(MaterialBerechtigungen.IndexFreigeben, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, MaterialBerechtigungen.IndexFreigeben);
        }
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (e.IndexFreigeben)
        {
            ArtikelindexEndpunkte.MitArtikelFreigeben(db, a, e.Index);
        }
        var (fehlend, _) = await FreigabestandAsync(a, e.Index, db, zaehleinheiten, rechte, ct);
        if (fehlend.Count > 0)
        {
            return Antworten.Ungueltig("Freigabe", fehlend);
        }
        var index = a.Indizes.FirstOrDefault(i => string.Equals(i.Index, e.Index?.Trim(), StringComparison.OrdinalIgnoreCase))?.Index
            ?? a.Zeichnungsindex ?? a.Indizes.First(i => i.Status == Indexstatus.Freigegeben).Index;
        a.Status = nameof(Artikelstatus.Freigegeben);
        a.GeaendertAm = DateTimeOffset.UtcNow;
        db.Veroeffentlichen(new ArtikelFreigegeben(a.Nummer, index));
        return await SichernAsync(db, a, e.Version, ct);
    }

    private static async Task<IResult> Wiederaufnehmen(Guid id, Freigabeauftrag e, MaterialDbContext db, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (!Vorartikelregeln.DarfWechseln(Enum.Parse<Artikelstatus>(a.Status), Artikelstatus.Vorartikel))
        {
            return Antworten.Ungueltig(Was, "status", $"Artikel {a.Nummer} ist nicht archiviert.");
        }
        a.Status = nameof(Artikelstatus.Vorartikel);
        a.GeaendertAm = DateTimeOffset.UtcNow;
        a.AngefragtAm = a.GeaendertAm;
        return await SichernAsync(db, a, e.Version, ct);
    }

    private static async Task<IResult> SichernAsync(MaterialDbContext db, ArtikelEintrag a, int version, CancellationToken ct)
    {
        Antworten.NaechsteVersion(db, a, version);
        return await ArtikelEndpunkte.SichernAsync(db, a, ct)
            ?? Results.Ok(ArtikelEndpunkte.Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    /// <summary>
    /// Ausgewählte Artikel archivieren: Vorartikel und freigegebene ohne Chargen und Belege. Was nicht geht, bleibt mit Grund
    /// stehen; wurde einer inzwischen geändert, wird nichts archiviert (409).
    /// </summary>
    private static async Task<IResult> Archivieren(Archivauftrag e, MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, CancellationToken ct)
    {
        var auswahl = (e.Artikel ?? []).DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.Version);
        if (auswahl.Count is 0 or > Hoechstens)
        {
            return Antworten.Ungueltig("Archivieren", "artikel", auswahl.Count == 0 ? "Keine Artikel ausgewählt." : $"Höchstens {Hoechstens} Artikel auf einmal archivieren.");
        }
        var ids = auswahl.Keys.ToList();
        var artikel = await db.Artikel.Where(a => ids.Contains(a.Id)).OrderBy(a => a.Nummer).ToListAsync(ct);
        var mitChargen = await db.Chargen.AsNoTracking().Where(c => ids.Contains(c.ArtikelId)).Select(c => c.ArtikelId).Distinct().ToListAsync(ct);
        List<string> archiviert = [], uebersprungen = [];
        foreach (var a in artikel)
        {
            if (a.Version != auswahl[a.Id])
            {
                return Antworten.Konflikt($"{Was} {a.Nummer}", a.Version);
            }
            var grund = !Vorartikelregeln.DarfWechseln(Enum.Parse<Artikelstatus>(a.Status), Artikelstatus.Archiviert) ? $"{a.Nummer} ist schon archiviert."
                : mitChargen.Contains(a.Id) ? $"{a.Nummer} hat Chargen; sperren statt archivieren."
                : await Artikelpruefung.BelegeAsync(db, verwendung, a, auchAbgeschlossene: false, ct) is { } belege ? $"{belege}."
                : null;
            if (grund is not null)
            {
                uebersprungen.Add(grund);
                continue;
            }
            a.Status = nameof(Artikelstatus.Archiviert);
            a.GeaendertAm = DateTimeOffset.UtcNow;
            Antworten.NaechsteVersion(db, a, a.Version);
            archiviert.Add(a.Nummer);
        }
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(new Archivergebnis(archiviert, uebersprungen));
    }

    private static async Task<IResult> Einstellung(MaterialeinstellungEingabe e, MaterialDbContext db, CancellationToken ct)
    {
        if (e.ArchivfristMonate is < Vorartikelregeln.ArchivfristMin or > Vorartikelregeln.ArchivfristMax)
        {
            return Antworten.Ungueltig("Einstellung", "archivfristMonate", $"Die Frist liegt zwischen {Vorartikelregeln.ArchivfristMin} und {Vorartikelregeln.ArchivfristMax} Monaten.");
        }
        var zeile = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((zeile?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt("Einstellung", zeile?.Version);
        }
        if (zeile is null)
        {
            zeile = new EinstellungEintrag { MandantNummer = db.MandantFuerFilter };
            db.Einstellungen.Add(zeile);
        }
        zeile.ArchivfristMonate = e.ArchivfristMonate;
        zeile.GeaendertAm = DateTimeOffset.UtcNow;
        zeile.Version = e.Version + 1;
        return await Antworten.SichernAsync(db, "Einstellung", "archivfristMonate", "Die Einstellung wurde gleichzeitig angelegt; neu laden.", ct) ?? Results.NoContent();
    }
}
