using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Zeile der Anfrageliste (KA22/KA23).</summary>
/// <param name="Positionen">Alle Positionen; <paramref name="Fertig"/> davon kalkuliert oder freigegeben.</param>
/// <param name="Meine">Positionen, die der Aufrufer bearbeitet und die noch nicht fertig sind.</param>
public sealed record AnfrageUebersicht(
    Guid Id, int Nummer, string Kunde, string? Kundenreferenz, DateOnly Eingang, DateOnly? Angebotsfrist, string? Vertrieb, string? Kalkulator, Anfragestatus Status,
    int Positionen, int Fertig, int Rueckfragen, int NichtMachbar, int Meine, DateTimeOffset GeaendertAm);

public sealed record Anfrageliste : Listenseite<AnfrageUebersicht>
{
    public Anfrageliste(Listenseite<AnfrageUebersicht> seite)
        : base(seite)
    {
    }

    /// <summary>Offene Anfragen im Mandanten.</summary>
    public required int Offen { get; init; }

    /// <summary>Offene Anfragen, für die der Aufrufer zuständig ist oder in denen er Positionen bearbeitet.</summary>
    public required int Meine { get; init; }
}

/// <summary>Vorgaben einer Anfrage oder die Abweichung einer Position (dort ist alles Übrige null).</summary>
public sealed record Vorgabeangabe(IReadOnlyList<int>? Staffelmengen, int? Hauptmenge, int? Preiseinheit, Schemabezug? Kalkulationsschema);

/// <param name="Vorlaeufig">Kalkuliert, aber nicht freigegeben.</param>
public sealed record Positionspreis(int Menge, int Preiseinheit, decimal PreisJePreiseinheit, decimal Positionswert, bool Vorlaeufig);

public sealed record Rueckfrageausgabe(bool Offen, string? Grund, string Text, DateTimeOffset? Am, string? Von, string? Antwort, DateTimeOffset? AntwortAm, string? AntwortVon, bool AntwortNeu);

/// <param name="Vorgabe">Was gilt; <paramref name="Eigen"/> davon an der Position übersteuert (null = nichts).</param>
/// <param name="Bekannt">Letzte Kalkulation desselben Teils, solange die Position keine eigene hat.</param>
/// <param name="Hinweise">Klartext zum Artikel: gesperrt, neuerer Index.</param>
/// <param name="Zeiten">Wie viele eigene Arbeitsgänge der Kalkulation geschätzt bzw. gerechnet sind; null ohne Kalkulation.</param>
/// <param name="Nachkalkulation">Geänderte Angaben und der Weg zur neuen Fassung; null = nichts zu melden.</param>
public sealed record Positionsausgabe(
    Guid Id, int Position, int Version, string Artikel, string? Artikelstatus, string Zeichnungsnummer, string Index, bool IndexOffen, string Bezeichnung, string? Werkstoff, string? Oberflaeche,
    decimal? GewichtKg, string Verfahren, string? KundenSachnummer, string? Bemerkung, Vorgabeangabe Vorgabe, Vorgabeangabe? Eigen, DateOnly? Wunschtermin, int? LieferzeitAt,
    Positionsstatus Status, Rueckfrageausgabe? Rueckfrage, string? Ablehnung, Guid? BearbeiterId, string? Bearbeiter, int? Kalkulation, int? Kalkulationsversion,
    Positionspreis? Preis, BekannteKalkulation? Bekannt, IReadOnlyList<string> Hinweise, Zeitherkunft? Zeiten = null,
    bool Beigestellt = false, Nachkalkulationsausgabe? Nachkalkulation = null);

/// <param name="Kundenhinweis">Sperre aus dem Partnerstamm, die der Vertrieb vor dem Anbieten kennen muss.</param>
/// <param name="WertHauptmenge">Summe der Positionswerte zur Hauptmenge, soweit kalkuliert.</param>
public sealed record Anfragemappe(
    Guid Id, int Nummer, int Version, Anfragestatus Status, string Kunde, string? Partner, string? Kundenhinweis, string? Kundenreferenz, DateOnly Eingang, DateOnly? Angebotsfrist, DateOnly? Wunschtermin,
    Guid? VertriebId, string? Vertrieb, Guid? KalkulatorId, string? Kalkulator, string? Bemerkung, Vorgabeangabe Vorgabe, string? Abschlussgrund, string? Abschlusstext, DateTimeOffset? AbgeschlossenAm,
    DateTimeOffset ErstelltAm, Fortschritt Fortschritt, decimal WertHauptmenge, IReadOnlyList<Positionsausgabe> Positionen)
{
    [Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Ansprechpartner { get; init; }
}

/// <summary>Preis einer Menge in der Staffelübersicht; null = zu dieser Menge nicht kalkuliert.</summary>
public sealed record Staffelwert(int Menge, decimal PreisJePreiseinheit, decimal Positionswert);

public sealed record Einmalposten(string Art, string Bezeichnung, string Eigentum, decimal Angebotswert);

/// <param name="Hinweis">Warum es (noch) keinen Preis gibt oder dass er nicht freigegeben ist.</param>
public sealed record Staffelzeile(
    int Position, string Zeichnungsnummer, string Index, string Bezeichnung, string? Werkstoff, string? KundenSachnummer, Positionsstatus Status, string? Hinweis, bool Vorlaeufig,
    int Preiseinheit, IReadOnlyList<Staffelwert> Preise, IReadOnlyList<Einmalposten> Einmalkosten, DateOnly? Wunschtermin, int? LieferzeitAt);

/// <param name="Mengen">Spalten: alle angefragten Mengen aufsteigend.</param>
public sealed record Staffeluebersicht(int Nummer, string Kunde, string? Kundenreferenz, DateOnly? Angebotsfrist, Anfragestatus Status, IReadOnlyList<int> Mengen, Fortschritt Fortschritt, IReadOnlyList<Staffelzeile> Zeilen);

/// <summary>Liest eine Anfragemappe für die Ausgabe; Preise kommen aus dem Schnappschuss der Kalkulation, gerechnet wird nichts, Kosten kommen nicht vor.</summary>
internal static class AnfrageLeser
{
    public static async Task<Anfragemappe?> MappeAsync(KalkulationDbContext db, System.Linq.Expressions.Expression<Func<AnfrageEintrag, bool>> welche, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Anfragen.AsNoTracking().FirstOrDefaultAsync(welche, ct) is not { } a)
        {
            return null;
        }
        var positionen = await db.Anfragepositionen.AsNoTracking().Where(p => p.AnfrageId == a.Id).OrderBy(p => p.Position).ToListAsync(ct);
        var versionen = await VersionenAsync(db, positionen, q => q.Select(k => new Kopfzahlen(k.Nummer, k.Versionsnummer, k.Status, k.Losgroesse, k.Preiseinheit, k.PreisJePreiseinheit, k.Positionswert,
            k.Arbeitsgaenge.Count(x => x.FremdBasis == null), k.Arbeitsgaenge.Count(x => x.FremdBasis == null && (x.Detail == null || x.ZeitenUebersteuert)))), ct);
        var artikel = await Materialstamm.ArtikelAsync(dienste, positionen.Select(p => p.Artikel), ct);
        var bekannt = await Kalkulationsbezug.LetzteAsync(db, [.. positionen.Where(p => p.Kalkulation is null).Select(p => p.Artikel).Distinct()], ct);
        string? hinweis = null;
        if (a.Partner is { } nummer && a.Status == Anfragestatus.Offen && dienste.GetService<IKundenAuskunft>() is { } kunden)
        {
            hinweis = await kunden.PruefeAsync(nummer, Vorhaben.Angebot, ct) is { Zulaessigkeit: not Zulaessigkeit.Frei } befund ? befund.Meldung : null;
        }
        var fassungen = await Nachkalkulationen.VersionenAsync(db, positionen, ct);
        var frist = await Nachkalkulationen.FristAsync(a.Angebotsfrist, dienste, ct);
        var ausgaben = positionen.ConvertAll(p =>
        {
            var k = p.Kalkulation is { } n ? Geltende(versionen, p, n, x => x.Nummer, x => x.Status) : null;
            return Ausgabe(a, p, k, artikel.GetValueOrDefault(p.Artikel), p.Kalkulation is null ? bekannt.GetValueOrDefault(p.Artikel) : null) with
            {
                Beigestellt = p.Beigestellt,
                Nachkalkulation = p.Kalkulation is { } nr && p.Stand != Positionsstand.NichtMachbar ? Nachkalkulationen.Ausgabe(p, a, fassungen[nr], frist, Bisher(versionen, nr)) : null,
            };
        });
        return new(a.Id, a.Nummer, a.Version, a.Status, a.Kunde, a.Partner, hinweis, a.Kundenreferenz, a.Eingang, a.Angebotsfrist, a.Wunschtermin, a.VertriebId, a.Vertrieb, a.KalkulatorId, a.Kalkulator, a.Bemerkung,
            new(AnfrageEintrag.Mengen(a.Staffelmengen), a.Hauptmenge, a.Preiseinheit, a.Schema), a.Abschlussgrund, a.Abschlusstext, a.AbgeschlossenAm, a.ErstelltAm,
            Positionsregeln.Zaehlen(ausgaben.Select(p => p.Status)), ausgaben.Sum(p => p.Preis?.Positionswert ?? 0m), ausgaben)
        {
            Ansprechpartner = a.Ansprechpartner,
        };
    }

    /// <summary>Freigegebener Preis, der während der Nachkalkulation weiter gilt.</summary>
    private static Positionspreis? Bisher(List<Kopfzahlen> versionen, int nummer) =>
        versionen.FirstOrDefault(k => k.Nummer == nummer && k.Status == Versionsstatus.Freigegeben) is { Preis: { } preis, Wert: { } wert } k ? new(k.Losgroesse, k.Preiseinheit, preis, wert, false) : null;

    private sealed record Kopfzahlen(int Nummer, int Versionsnummer, Versionsstatus Status, int Losgroesse, int Preiseinheit, decimal? Preis, decimal? Wert, int Eigene, int Geschaetzt);

    private static async Task<List<T>> VersionenAsync<T>(KalkulationDbContext db, List<AnfragepositionEintrag> positionen, Func<IQueryable<KalkulationEintrag>, IQueryable<T>> laden, CancellationToken ct)
    {
        var nummern = positionen.Select(p => p.Kalkulation).OfType<int>().Distinct().ToList();
        return nummern.Count == 0 ? [] : await laden(db.Kalkulationen.AsNoTracking().Where(k => nummern.Contains(k.Nummer) && (k.Status == Versionsstatus.InArbeit || k.Status == Versionsstatus.Freigegeben))).ToListAsync(ct);
    }

    /// <summary>Freigegebene Position: die freigegebene Version; sonst die in Arbeit, ersatzweise die freigegebene.</summary>
    private static T? Geltende<T>(List<T> versionen, AnfragepositionEintrag p, int nummer, Func<T, int> nr, Func<T, Versionsstatus> status)
        where T : class =>
        versionen.Where(k => nr(k) == nummer).OrderBy(k => status(k) == (p.Stand == Positionsstand.Freigegeben ? Versionsstatus.Freigegeben : Versionsstatus.InArbeit) ? 0 : 1).FirstOrDefault();

    /// <summary>Einen Preis zeigt die Anfrage erst, wenn der Bearbeiter fertig ist; vorher ist er ein Zwischenstand.</summary>
    private static bool MitPreis(AnfragepositionEintrag p) => p.Stand is Positionsstand.Kalkuliert or Positionsstand.Freigegeben;

    private static Positionsausgabe Ausgabe(AnfrageEintrag a, AnfragepositionEintrag p, Kopfzahlen? k, ArtikelInfo? artikel, BekannteKalkulation? bekannt)
    {
        var v = p.Vorgabe(a);
        List<string> hinweise = [];
        if (artikel?.Gesperrt == true)
        {
            hinweise.Add($"Artikel {p.Artikel} ist gesperrt.");
        }
        if (Standregeln.NeuererIndex(artikel?.Indizes, p.Zeichnungsindex) is { } neuer && !Zeichnungsindex.IstOffen(neuer.Index) && !Zeichnungsindex.IstOffen(p.Zeichnungsindex))
        {
            hinweise.Add($"Am Artikel gibt es Index {neuer.Index}.");
        }
        return new(p.Id, p.Position, p.Version, p.Artikel, artikel?.Status, artikel?.Zeichnungsnummer ?? p.Zeichnungsnummer, p.Zeichnungsindex, Zeichnungsindex.IstOffen(p.Zeichnungsindex), p.Bezeichnung, p.Werkstoff, p.Oberflaeche,
            p.GewichtKg, p.Verfahren, p.KundenSachnummer, p.Bemerkung, new(v.Staffelmengen, v.Hauptmenge, v.Preiseinheit, v.Schema),
            v.Abweichend ? new(p.Staffelmengen is null ? null : AnfrageEintrag.Mengen(p.Staffelmengen), p.Hauptmenge, p.Preiseinheit, p.Schema) : null, p.Wunschtermin, p.LieferzeitAt, p.Status,
            p.Rueckfragegrund is null ? null : new(p.RueckfrageOffen, p.Rueckfragegrund, Positionsregeln.Grundtext(Positionsregeln.Rueckfragegruende, p.Rueckfragegrund, p.Rueckfrage), p.RueckfrageAm, p.RueckfrageVon, p.Antwort, p.AntwortAm, p.AntwortVon, p.AntwortNeu),
            p.Stand == Positionsstand.NichtMachbar ? Positionsregeln.Grundtext(Positionsregeln.Ablehnungsgruende, p.Ablehnungsgrund, p.Ablehnungstext) : null, p.BearbeiterId, p.Bearbeiter, p.Kalkulation, k?.Versionsnummer,
            MitPreis(p) && k is { Preis: { } preis, Wert: { } wert } ? new(k.Losgroesse, k.Preiseinheit, preis, wert, k.Status != Versionsstatus.Freigegeben) : null, bekannt, hinweise, k is null ? null : new(k.Eigene, k.Geschaetzt));
    }

    public static async Task<Staffeluebersicht?> StaffelAsync(KalkulationDbContext db, int nummer, CancellationToken ct)
    {
        if (await db.Anfragen.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } a)
        {
            return null;
        }
        var positionen = await db.Anfragepositionen.AsNoTracking().Where(p => p.AnfrageId == a.Id).OrderBy(p => p.Position).ToListAsync(ct);
        var versionen = await VersionenAsync(db, [.. positionen.Where(MitPreis)], q => q, ct);
        var zeilen = positionen.ConvertAll(p =>
        {
            var v = p.Vorgabe(a);
            var k = MitPreis(p) && p.Kalkulation is { } n ? Geltende(versionen, p, n, x => x.Nummer, x => x.Status) : null;
            var s = k?.LeseSchnappschuss();
            var preise = s is null ? [] : (s.Staffel ?? [new Staffelstufe(s.Losgroesse, 0m, 0m, s.Preiseinheit, s.PreisJePreiseinheit, s.Positionswert, 0m)])
                .Where(x => v.Staffelmengen.Contains(x.Losgroesse)).Select(x => new Staffelwert(x.Losgroesse, x.PreisJePreiseinheit, x.Positionswert)).ToList();
            var fehlend = s is null ? [] : v.Staffelmengen.Where(m => preise.All(x => x.Menge != m)).ToList();
            var vorlaeufig = k is not null && k.Status != Versionsstatus.Freigegeben;
            var hinweis = p.Status switch
            {
                Positionsstatus.NichtMachbar => Positionsregeln.Grundtext(Positionsregeln.Ablehnungsgruende, p.Ablehnungsgrund, p.Ablehnungstext),
                Positionsstatus.Rueckfrage => Positionsregeln.Grundtext(Positionsregeln.Rueckfragegruende, p.Rueckfragegrund, p.Rueckfrage),
                Positionsstatus.Offen or Positionsstatus.InArbeit when p.NachkalkulationOffen => "wird nachkalkuliert",
                Positionsstatus.Offen or Positionsstatus.InArbeit => "noch nicht kalkuliert",
                _ => string.Join("; ", new[] { vorlaeufig ? "nicht freigegeben" : null, fehlend.Count > 0 ? $"nicht kalkuliert für {string.Join(", ", fehlend)} Stk" : null }.OfType<string>()) is { Length: > 0 } t ? t : null,
            };
            return new Staffelzeile(p.Position, p.Zeichnungsnummer, p.Zeichnungsindex, p.Bezeichnung, p.Werkstoff, p.KundenSachnummer, p.Status, hinweis, vorlaeufig, s?.Preiseinheit ?? v.Preiseinheit, preise,
                [.. (s?.Ergebnis?.EinmalkostenSeparat ?? []).Select(e => new Einmalposten(e.Art.ToString(), e.Bezeichnung, e.Eigentum.ToString(), e.Angebotswert))], p.Wunschtermin ?? a.Wunschtermin, p.LieferzeitAt);
        });
        return new(a.Nummer, a.Kunde, a.Kundenreferenz, a.Angebotsfrist, a.Status, [.. positionen.SelectMany(p => p.Vorgabe(a).Staffelmengen).Concat(AnfrageEintrag.Mengen(a.Staffelmengen)).Distinct().Order()],
            Positionsregeln.Zaehlen(positionen.Select(p => p.Status)), zeilen);
    }

    private static readonly string[] KopfVorn = ["Pos.", "Zeichnung", "Index", "Bezeichnung", "Werkstoff", "Kunden-Sachnummer", "Status", "Preiseinheit Stk"];

    private static readonly string[] KopfHinten = ["Einmalkosten in €", "Einmalkosten für", "Wunschtermin", "Lieferzeit in Arbeitstagen", "Hinweis"];

    /// <summary>Eine Zeile je Position, eine Spalte je Menge; Einmalkosten stehen daneben und stecken nicht im Preis.</summary>
    public static byte[] Csv(Staffeluebersicht u)
    {
        var csv = new CsvAusgabe();
        foreach (var kopf in KopfVorn.Concat(u.Mengen.Select(m => $"Preis in € bei {m} Stk")).Concat(KopfHinten))
        {
            csv.Text(kopf);
        }
        csv.Ende();
        foreach (var z in u.Zeilen)
        {
            csv.Ganz(z.Position).Text(z.Zeichnungsnummer).Text(z.Index).Text(z.Bezeichnung).Text(z.Werkstoff).Text(z.KundenSachnummer).Text(Positionsregeln.Text(z.Status)).Ganz(z.Preiseinheit);
            foreach (var m in u.Mengen)
            {
                csv.Zahl(z.Preise.FirstOrDefault(p => p.Menge == m)?.PreisJePreiseinheit);
            }
            csv.Zahl(z.Einmalkosten.Count == 0 ? null : z.Einmalkosten.Sum(e => e.Angebotswert)).Text(string.Join(", ", z.Einmalkosten.Select(e => e.Bezeichnung)))
                .Tag(z.Wunschtermin).Ganz(z.LieferzeitAt).Text(z.Hinweis).Ende();
        }
        return csv.Bytes();
    }
}

/// <summary>Vorhandene Anfrage mit derselben Kundenreferenz.</summary>
public sealed record Referenztreffer(int Nummer, string Kundenreferenz, DateOnly Eingang, Anfragestatus Status);
