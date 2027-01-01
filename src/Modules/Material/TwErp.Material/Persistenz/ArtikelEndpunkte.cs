using System.Linq.Expressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Brücke von Hand: <c>Zaehler Einheit = Nenner Basiseinheit</c>.</summary>
public sealed record EinheitEingabe(string? Einheit, decimal Zaehler, decimal Nenner);

/// <summary>
/// Artikel aus MM01/MM02 bzw. Import. <paramref name="Nummer"/>: beim Anlegen leer (vergibt das System), nur mit
/// <c>material.artikelnummer.vorgeben</c> eine übernommene Nummer; beim Ändern leer oder unverändert. <paramref name="Rezyklat"/>
/// und <paramref name="Chargenpflichtig"/> leer = Vorschlag aus Vorlage, Werkstoff und Sorte. <paramref name="Bezeichnung"/>
/// beim Anlegen leer = Vorschlag aus den Angaben (<see cref="Artikelbezeichnung"/>). <paramref name="Sperrgrund"/>: Pflicht, wenn
/// der Artikel mit dieser Eingabe gesperrt wird; an einem gesperrten Artikel leer = der bisherige bleibt. <paramref name="Partner"/>:
/// Partnernummer zum Kunden, null = nicht angegeben (bleibt bei gleichem Namen), leer = nur Text. <paramref name="Dublettengrund"/>: warum es trotz eines sicher gleichen Artikels ein eigener ist; er gilt für die in
/// <paramref name="DublettenGesehen"/> genannten Nummern (null = alle), damit niemand einen Treffer übergeht, den er nicht gesehen hat.
/// </summary>
public sealed record ArtikelEingabe(
    string? Nummer, string? Bezeichnung, Artikelart? Art, string? Werkstoff, Halbzeugform? Form,
    decimal? Mass1 = null, decimal? Mass2 = null, decimal? Mass3 = null, decimal? Laenge = null, decimal? Breite = null,
    decimal? DichteGcm3 = null, string? Farbe = null, string? Sorte = null, Rezyklatart? Rezyklat = null, bool? Chargenpflichtig = null,
    string? Basiseinheit = null, string? Lagereinheit = null, string? Einkaufseinheit = null, string? Verkaufseinheit = null,
    IReadOnlyList<EinheitEingabe>? Einheiten = null, bool Gesperrt = false, int Version = 0,
    bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? Zeichnungsindex = null,
    string? Vorlage = null, Oberflaeche? Oberflaeche = null, string? Ausgangsartikel = null, decimal? Endstaerke = null, decimal? StueckgewichtKg = null,
    string? Kunde = null, string? KundenSachnummer = null, string? ErsetztDurch = null,
    decimal? DickentoleranzMm = null, Kantenausfuehrung? Kantenausfuehrung = null, string? HerstellerTeilenummer = null,
    string? Sperrgrund = null, string? Partner = null, string? Hersteller = null, string? Dublettengrund = null, IReadOnlyList<string>? DublettenGesehen = null,
    string? Zustand = null, string? Ausfuehrung = null, string? Beschichtung = null, string? Farbton = null, Glanzgrad? Glanzgrad = null, string? Norm = null);

/// <summary>Brücke mit Klartext: 1 Einheit = <c>EinsInBasis</c> Basiseinheit, 1 Basis = <c>BasisInEinheit</c> Einheit.</summary>
public sealed record EinheitAusgabe(string Einheit, string Anzeige, decimal Zaehler, decimal Nenner, string Herkunft, decimal EinsInBasis, decimal BasisInEinheit, string? Rechenweg);

public sealed record ArtikelAusgabe(
    Guid Id, string Nummer, string Bezeichnung, string Art, string? Werkstoff, string? WerkstoffBezeichnung, bool WerkstoffGesperrt, string Form, string FormBezeichnung,
    decimal? Mass1, decimal? Mass2, decimal? Mass3, decimal? Laenge, decimal? Breite, string Masskurz,
    decimal? DichteGcm3, decimal DichteWirksam, string? Dichtequelle, string? Farbe, string? Sorte, string? Zeichnungsnummer, string? Zeichnungsindex, string Rezyklat, bool Chargenpflichtig,
    string Basiseinheit, string Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, IReadOnlyList<EinheitAusgabe> Einheiten,
    bool Gesperrt, int Version, DateTimeOffset GeaendertAm,
    bool Zeichnungsteil, int WeitereFreigegebene, IReadOnlyList<IndexAusgabe> Indizes,
    string? WerkstoffKurzname, string? Werkstoffnummer,
    string Status, int Ziffer, string ArtBezeichnung, string? Vorlage, string? VorlageBezeichnung, string? Altnummer,
    string? Oberflaeche, string? Ausgangsartikel, decimal? Endstaerke, decimal? StueckgewichtKg, string? Kunde, string? KundenSachnummer, string? ErsetztDurch,
    bool Lagergefuehrt, decimal? DickentoleranzMm, string? Kantenausfuehrung, string? HerstellerTeilenummer, string? Sperrgrund, string? WerkstoffText,
    string? OberflaecheText = null, decimal? GewichtZeichnungKg = null, string? Partner = null, string? Hersteller = null, string? Dublettengrund = null,
    string? Zustand = null, string? Ausfuehrung = null, string? Beschichtung = null, string? Farbton = null, string? Glanzgrad = null, string? Norm = null, Zeichnungsvorschlag? LautZeichnung = null);

/// <summary>Seite der Artikelliste mit den Zählern neben den Filtern.</summary>
public sealed record Artikelliste : Listenseite<ArtikelAusgabe>
{
    public Artikelliste(Listenseite<ArtikelAusgabe> seite, int gesperrt, int vorartikel)
        : base(seite)
    {
        Gesperrt = gesperrt;
        Vorartikel = vorartikel;
    }

    /// <summary>Gesperrte im gewählten Status („Gesperrte anzeigen (3)“).</summary>
    public int Gesperrt { get; }

    /// <summary>Vorartikel unter den Treffern; nur bei „Mit Vorartikeln“ gezählt.</summary>
    public int Vorartikel { get; }
}

/// <summary>Ein Teil, das zweimal angelegt ist: Dieser Artikel wird gesperrt und verweist auf den, der gilt.</summary>
/// <param name="Durch">Artikelnummer, die gilt; dieselbe Zeichnung.</param>
/// <param name="Grund">Sperrgrund; ohne Angabe „Doppelt angelegt …“.</param>
public sealed record Ersetzung(string? Durch, string? Grund = null, int Version = 0);

/// <summary>Voraussichtliche Nummer einer Art (MM01) mit Stand des Kreises; <paramref name="Nummer"/> null = Kreis voll.</summary>
public sealed record Nummernvorschau(string? Nummer, long? Frei, bool Warnung);

/// <summary>Statusfilter der Artikelliste; Vorgabe nur freigegebene Artikel.</summary>
public enum Artikelauswahl
{
    Freigegeben,
    MitVorartikeln,
    Vorartikel,
    Archiviert,
    Alle,
}

/// <summary>Ergebnis der Vorschau (MM01/MM02 live): Feldfehler und die Umrechnung, wie sie beim Sichern entstünde.</summary>
/// <param name="Bezeichnungsvorschlag">Vorschlag aus den Angaben; null, solange etwas fehlt oder die Vorlage keinen kennt.</param>
/// <param name="Rezyklat">Einordnung, wie sie gesichert würde; null ohne Vorlage.</param>
/// <param name="SorteBekannt">Steht die Sorte im Stamm des Werkstoffs? null = keine Sorte oder kein Kunststoff.</param>
/// <param name="Dubletten">Vorhandene Artikel, die derselbe sein können. Ein sicherer Treffer braucht zum Sichern einen Grund.</param>
public sealed record ArtikelVorschau(IReadOnlyDictionary<string, string> Fehler, string? Basiseinheit, IReadOnlyList<EinheitAusgabe> Einheiten, decimal DichteWirksam,
    string? Bezeichnungsvorschlag, string? Rezyklat, bool Chargenpflichtig, bool? SorteBekannt, IReadOnlyList<Dublette> Dubletten);

/// <summary>Die Artikelnummer hat gerade jemand anderes vergeben; beim Anlegen ohne Vorgabe zieht das System die nächste.</summary>
internal sealed class NummerVergebenException : Exception
{
    public NummerVergebenException()
    {
    }

    public NummerVergebenException(string message)
        : base(message)
    {
    }

    public NummerVergebenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>CRUD für Artikel unter <c>/api/material/artikel</c> (MM01–MM03) mit Umrechnung.</summary>
internal static class ArtikelEndpunkte
{
    private const string Was = "Artikel";

    public static void MapArtikel(this RouteGroupBuilder api)
    {
        api.MapGet("/artikel", Liste).Seitenweise<ArtikelAusgabe>(Sortierung).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapGet("/artikel/{id:guid}", Lesen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/artikel/vorschau", Vorschau).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapGet("/artikel/naechste-nummer", NaechsteNummer).Berechtigung(MaterialBerechtigungen.ArtikelAnlegen);
        api.MapPost("/artikel", Anlegen).Berechtigung(MaterialBerechtigungen.ArtikelAnlegen).PrueftSelbst(MaterialBerechtigungen.NummerVorgeben);
        api.MapPut("/artikel/{id:guid}", Aendern).Berechtigung(MaterialBerechtigungen.ArtikelAendern);
        api.MapDelete("/artikel/{id:guid}", Loeschen).Berechtigung(MaterialBerechtigungen.ArtikelLoeschen);
        api.MapPost("/artikel/{id:guid}/ersetzen", Ersetzen).Berechtigung(MaterialBerechtigungen.ArtikelAendern);
        api.MapGet("/artikel/{id:guid}/aenderungen", Aenderungen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapArtikelindex();
    }

    private static readonly Listensortierung<ArtikelEintrag> Sortierung = new Listensortierung<ArtikelEintrag>("nummer", a => a.Id)
        .Mit("nummer", a => a.Nummer)
        .Mit("bezeichnung", a => a.Bezeichnung)
        .Mit("zeichnungsnummer", a => a.Zeichnungsnummer, a => a.Zeichnungsnummer == null)
        .Mit("geaendertAm", a => a.GeaendertAm);

    /// <summary>
    /// Artikel seitenweise (<see cref="Listenanfrage"/>). Suche in Nummer, Altnummer, Bezeichnung, Sorte, Farbe, Zeichnungsnummer, Kunde,
    /// Kunden-Sachnummer, Hersteller-Teilenummer und Werkstoff (Wörter einzeln); Filter Werkstoff, Form, Art (je auch mehrere), Vorlage,
    /// gesperrt und chargenpflichtig. Nennt die Suche ein Maß, stehen ohne gewählte Sortierung Artikel mit genau diesem Maß vorn. Ohne <paramref name="auswahl"/> nur freigegebene Artikel; mit <paramref name="nummer"/> bzw. genannten
    /// Nummern genau diese in jedem Status. „Gesamt“ zählt den gewählten Status ohne Suche und Filter.
    /// </summary>
    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, string? nummer, string? werkstoff, Halbzeugform[]? form, Artikelart[]? art, string? vorlage,
        Artikelauswahl? auswahl, bool? gesperrt, bool? chargenpflichtig, MaterialDbContext db, CancellationToken ct)
    {
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        var nummern = string.IsNullOrEmpty(nummer) ? anfrage.NurNummern : [nummer];
        var alle = nummern.Count > 0
            ? db.Artikel.AsNoTracking().Where(a => nummern.Contains(a.Nummer))
            : Auswaehlen(db.Artikel.AsNoTracking(), auswahl ?? Artikelauswahl.Freigegeben);
        var abfrage = alle;
        if (art is { Length: > 0 })
        {
            var arten = art.Select(x => x.ToString()).ToList();
            abfrage = abfrage.Where(a => arten.Contains(a.Art));
        }
        if (!string.IsNullOrWhiteSpace(vorlage))
        {
            abfrage = abfrage.Where(a => a.Vorlage == vorlage);
        }
        if (form is { Length: > 0 })
        {
            var formen = form.Select(x => x.ToString()).ToList();
            abfrage = abfrage.Where(a => formen.Contains(a.Form));
        }
        if (chargenpflichtig is { } pflicht)
        {
            abfrage = abfrage.Where(a => a.Chargenpflichtig == pflicht);
        }
        if (!string.IsNullOrWhiteSpace(werkstoff))
        {
            var ids = werkstoffe.Values.Where(w => w.Nummer == werkstoff.Trim()).Select(w => (Guid?)w.Id).ToList();
            abfrage = abfrage.Where(a => ids.Contains(a.WerkstoffId));
        }
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            abfrage = abfrage.Where(Passt(werkstoffe.Values, wort));
        }
        if (gesperrt is { } g)
        {
            abfrage = abfrage.Where(a => a.Gesperrt == g);
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q.Include(a => a.Einheiten).Include(a => a.Indizes), ct,
            NachTreffer(anfrage.Suche, Suchmasse.Lies(anfrage.Suche, werkstoffe.Values.SelectMany(w => new[] { w.Nummer, w.Kurzname, w.Bezeichnung }))));
        return Results.Ok(new Artikelliste(seite.Mit<ArtikelAusgabe>([.. seite.Zeilen.Select(a => Ausgabe(a, werkstoffe))]),
            nummern.Count > 0 ? 0 : await alle.CountAsync(a => a.Gesperrt, ct),
            auswahl == Artikelauswahl.MitVorartikeln ? await abfrage.CountAsync(a => a.Status == nameof(Artikelstatus.Vorartikel), ct) : 0));
    }

    /// <summary>
    /// Reihenfolge der Treffer: die genaue Artikelnummer schlägt alles, dann der Nummernanfang, die genaue Dicke (bei Stangen der Durchmesser), darin das
    /// genaue Format, dann wie getippt vor anderer Schreibweise („masse“ vor „Maße“), dann nach Nummer. Null, wenn nichts davon zutrifft.
    /// </summary>
    private static Func<IQueryable<ArtikelEintrag>, IOrderedQueryable<ArtikelEintrag>>? NachTreffer(string? eingabe, Suchmasse masse)
    {
        var nummer = eingabe?.Trim() ?? "";
        var genau = Suchfilter.WieGetippt<ArtikelEintrag>(eingabe, a => a.Suche);
        if (!nummer.Any(char.IsAsciiDigit))
        {
            return genau is null ? null : q => q.OrderByDescending(genau).ThenBy(a => a.Nummer);
        }
        var anfang = Suchtext.Muster(nummer)[1..];
        return q => NachMass(q.OrderByDescending(a => a.Nummer == nummer).ThenByDescending(a => EF.Functions.Like(a.Nummer, anfang, "\\")), masse, genau);
    }

    private static IOrderedQueryable<ArtikelEintrag> NachMass(IOrderedQueryable<ArtikelEintrag> abfrage, Suchmasse masse, Expression<Func<ArtikelEintrag, bool>>? genau)
    {
        IOrderedQueryable<ArtikelEintrag> Zuletzt(IOrderedQueryable<ArtikelEintrag> q) => (genau is null ? q : q.ThenByDescending(genau)).ThenBy(a => a.Nummer);
        if (masse.Leer)
        {
            return Zuletzt(abfrage);
        }
        var dicken = masse.Dicken.ToList();
        var geordnet = abfrage.ThenByDescending(a => dicken.Contains(a.Endstaerke ?? a.Mass1 ?? 0m));
        foreach (var (laenge, breite) in masse.Formate)
        {
            geordnet = geordnet.ThenByDescending(a => (a.Laenge == laenge && a.Breite == breite) || (a.Laenge == breite && a.Breite == laenge));
        }
        return Zuletzt(geordnet);
    }

    /// <summary>Filter nach Status; Vorartikel und archivierte Artikel erscheinen nur auf Wunsch.</summary>
    internal static IQueryable<ArtikelEintrag> Auswaehlen(IQueryable<ArtikelEintrag> abfrage, Artikelauswahl auswahl)
    {
        var status = auswahl.ToString();
        return auswahl switch
        {
            Artikelauswahl.Alle => abfrage,
            Artikelauswahl.MitVorartikeln => abfrage.Where(a => a.Status != nameof(Artikelstatus.Archiviert)),
            _ => abfrage.Where(a => a.Status == status),
        };
    }

    /// <summary>Kennt der Mandant diese eigene Zähleinheit?</summary>
    internal static async Task<Func<string, bool>> ZaehleinheitenAsync(IZaehleinheiten zaehleinheiten, CancellationToken ct) =>
        (await zaehleinheiten.AlleAsync(ct)).Select(z => z.Kennung).ToHashSet(StringComparer.OrdinalIgnoreCase).Contains;

    /// <summary>Bedingung „Artikel oder sein Werkstoff enthält das Wort“; <paramref name="werkstoffe"/> = Stamm des Mandanten.</summary>
    internal static Expression<Func<ArtikelEintrag, bool>> Passt(IEnumerable<WerkstoffEintrag> werkstoffe, string wort)
    {
        var treffer = werkstoffe.Where(w => Suchtext.TrifftWoerter([wort], w.Nummer, w.Werkstoffnummer, w.Bezeichnung, w.Kurzname)).Select(w => (Guid?)w.Id).ToList();
        var eigene = Suchfilter.MitKennungen<ArtikelEintrag>(wort, a => a.Suche);
        return treffer.Count == 0 ? eigene : eigene.Oder(a => treffer.Contains(a.WerkstoffId));
    }

    private static async Task<IResult> Lesen(Guid id, MaterialDbContext db, CancellationToken ct)
    {
        var a = await db.Artikel.AsNoTracking().Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);
        return a is null ? Antworten.NichtGefunden(Was, id) : Results.Ok(Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    /// <summary>
    /// Wie beim Sichern; mit <paramref name="id"/> wie beim Ändern dieses Artikels (Nummer ist dann nicht „doppelt“). Mit
    /// <paramref name="freigabe"/> nennt sie für einen Vorartikel zusätzlich, was diesem Stand zur Freigabe fehlt.
    /// </summary>
    private static async Task<IResult> Vorschau(ArtikelEingabe eingabe, Guid? id, bool? freigabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IBerechtigungen rechte, CancellationToken ct)
    {
        var vorhanden = id is { } i ? await db.Artikel.AsNoTracking().Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == i, ct) : null;
        var stand = new Artikelpruefung.Pruefstand();
        var (fehler, _) = await Artikelpruefung.PruefeAsync(db, await ZaehleinheitenAsync(zaehleinheiten, ct), eingabe, vorhanden, ct, freigabe: freigabe == true, stand: stand);
        var ergebnis = stand.Umrechnung;
        if (freigabe == true && vorhanden is not null)
        {
            VorartikelEndpunkte.MitZeichnungstext(fehler, vorhanden);
            fehler = Vorartikelregeln.Freigabehindernisse(Enum.Parse<Artikelstatus>(vorhanden.Status), vorhanden.Gesperrt, fehler,
                ergebnis is not null && VorartikelEndpunkte.HatStueckgewicht(ergebnis.Umrechnung), [.. vorhanden.Indizes], null);
        }
        var einheiten = ergebnis is null ? [] : Einheitenausgabe(ergebnis.Umrechnung, ergebnis.Berechnet, ergebnis.Bezug);
        var werte = stand.Werte;
        var chargenpflichtig = werte is not null && stand.Art is { } art
            && (werte.Chargenpflichtig ?? Artikelregeln.ChargenpflichtStandard(art, Artikelpruefung.ArtVon(stand.Werkstoff)));
        return Results.Ok(new ArtikelVorschau(fehler, ergebnis?.Umrechnung.Basiseinheit, einheiten, ergebnis?.DichteGcm3 ?? 0m,
            stand.Bezeichnungsvorschlag, werte?.Vorlage is null ? null : werte.Rezyklat.ToString(), chargenpflichtig, stand.SorteBekannt,
            werte is null || stand.Art is not { } gruppe ? [] : vorhanden is not null && Partnerbezug.Ersetzt(vorhanden) ? []
                : await Dublettensuche.FindeAsync(db, Dublettensuche.Merkmale(werte with { Bezeichnung = werte.Bezeichnung ?? stand.Bezeichnungsvorschlag }, gruppe, stand.Werkstoff), vorhanden?.Id,
                    await rechte.HatAsync(Dublettensuche.KundenRecht, ct), ct)));
    }

    /// <summary>Voraussichtliche Nummer für MM01; vergeben wird erst beim Sichern.</summary>
    private static async Task<IResult> NaechsteNummer(Artikelart art, Artikelnummern nummern, CancellationToken ct)
    {
        var (nummer, stand) = await nummern.VorschauAsync(art, ct);
        return Results.Ok(new Nummernvorschau(nummer, stand.Frei, stand.Warnung || nummer is null));
    }

    private static async Task<IResult> Anlegen(ArtikelEingabe eingabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, Artikelnummern nummern, IBerechtigungen rechte, IAktuellerBenutzer benutzer, TimeProvider zeit, CancellationToken ct)
    {
        var (fehler, plan) = await Artikelpruefung.PruefeAsync(db, await ZaehleinheitenAsync(zaehleinheiten, ct), eingabe, null, ct);
        var vorgabe = WerkstoffEndpunkte.Leer(eingabe.Nummer);
        if (vorgabe is not null && !await rechte.HatAsync(MaterialBerechtigungen.NummerVorgeben, ct))
        {
            fehler["nummer"] = "Die Artikelnummer vergibt das System; das Feld leer lassen.";
        }
        if (Zeichnungsindex.IstOffen(eingabe.Zeichnungsindex))
        {
            fehler["zeichnungsindex"] = "„Index offen“ gibt es nur am Vorartikel (MM05 oder Anfrage); hier den Index der Zeichnung eintragen.";
        }
        else if (Zeichnungsindex.IstOhne(eingabe.Zeichnungsindex))
        {
            fehler["zeichnungsindex"] = "„Ohne Zeichnung“ gibt es nur für Teile aus einer Anfrage; hier den Index der Zeichnung eintragen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = zeit.GetUtcNow();
        var a = new ArtikelEintrag { Id = Guid.CreateVersion7(), Nummer = vorgabe ?? "", ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(a, plan!, jetzt, await rechte.HatAsync(MaterialBerechtigungen.IndexFreigeben, ct));
        var merkmale = Dublettensuche.Merkmale(a, plan!.Werkstoff);
        // Einmal vorab, damit ein erkannter Doppelter keine Nummer verbraucht; entscheidend ist die Prüfung unter der Sperre.
        if ((await Dublettensuche.PruefenAsync(db, merkmale, null, null, eingabe, ct)).Fehler is { } schonDa)
        {
            return Antworten.Ungueltig(Was, "dublettengrund", schonDa);
        }
        a.Nummer = vorgabe ?? await nummern.NaechsteAsync(plan.Art, ct);
        for (var versuch = 1; ; versuch++)
        {
            try
            {
                // Die Nummer ist schon gezogen: In der Transaktion braucht niemand eine zweite Verbindung, während er auf die Sperre wartet.
                await using var transaktion = await db.Database.BeginTransactionAsync(ct);
                await Dublettensuche.SperreAsync(db, merkmale, ct);
                var (doppelt, trotz) = await Dublettensuche.PruefenAsync(db, merkmale, null, null, eingabe, ct);
                if (doppelt is not null)
                {
                    return Antworten.Ungueltig(Was, "dublettengrund", doppelt);
                }
                db.ChangeTracker.Clear();
                db.Artikel.Add(a);
                if (trotz.Count > 0)
                {
                    Dublettensuche.Begruenden(db, a, trotz, eingabe.Dublettengrund!.Trim(), benutzer.Name);
                }
                if (await SichernAsync(db, a, ct) is { } problem)
                {
                    return problem;
                }
                await transaktion.CommitAsync(ct);
                break;
            }
            catch (NummerVergebenException) when (vorgabe is null && versuch < 5)
            {
                // Ein gleichzeitiger Import hat genau diese Nummer übernommen: die nächste ziehen.
                a.Nummer = await nummern.NaechsteAsync(plan.Art, ct);
            }
            catch (NummerVergebenException)
            {
                return Antworten.Ungueltig(Was, "nummer", Artikelpruefung.Doppelt(a.Nummer));
            }
        }
        return Results.Created($"/api/material/artikel/{a.Id}", Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    /// <summary>
    /// Ändern hält nur an, wenn der Artikel erst durch diese Änderung sicher derselbe wie ein anderer wird; Bestand mit einem alten Doppel bleibt
    /// pflegbar.
    /// </summary>
    private static async Task<IResult> Aendern(Guid id, ArtikelEingabe eingabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (a.Status == nameof(Artikelstatus.Archiviert))
        {
            return Antworten.InVerwendung(Was, $"Artikel {a.Nummer} ist archiviert und nicht änderbar; erst wieder aufnehmen (MM05).", "ist archiviert");
        }
        var (fehler, plan) = await Artikelpruefung.PruefeAsync(db, await ZaehleinheitenAsync(zaehleinheiten, ct), eingabe, a, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var vorher = Dublettensuche.Merkmale(a);
        Uebernehmen(a, plan!, DateTimeOffset.UtcNow, indexFreigeben: false);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var merkmale = Dublettensuche.Merkmale(a, plan!.Werkstoff);
        if (Artikeldubletten.Abdruck(vorher) != Artikeldubletten.Abdruck(merkmale) && !Partnerbezug.Ersetzt(a))
        {
            await Dublettensuche.SperreAsync(db, merkmale, ct);
            var (doppelt, trotz) = await Dublettensuche.PruefenAsync(db, merkmale, vorher, a.Id, eingabe, ct);
            if (doppelt is not null)
            {
                return Antworten.Ungueltig(Was, "dublettengrund", doppelt);
            }
            if (trotz.Count > 0)
            {
                List<Guid> andere = [.. trotz.Select(t => t.Id)];
                await db.Dublettenentscheide.Where(d => (d.ArtikelA == a.Id && andere.Contains(d.ArtikelB)) || (d.ArtikelB == a.Id && andere.Contains(d.ArtikelA))).ExecuteDeleteAsync(ct);
                Dublettensuche.Begruenden(db, a, trotz, eingabe.Dublettengrund!.Trim(), benutzer.Name);
            }
        }
        Antworten.NaechsteVersion(db, a, eingabe.Version);
        if (await SichernAsync(db, a, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    /// <summary>
    /// Löst den Konflikt „ein Teil, zwei Artikel“ (BP09): sperrt diesen und verweist auf den anderen. Beide Zeilen sind dabei gesperrt, sonst
    /// könnten zwei Personen gleichzeitig jeden durch den anderen ersetzen.
    /// </summary>
    private static async Task<IResult> Ersetzen(Guid id, Ersetzung e, MaterialDbContext db, CancellationToken ct)
    {
        return await ErsetzenAsync(id, e, db, (a, gilt) => gilt.ZeichnungSchluessel is null || gilt.ZeichnungSchluessel != a.ZeichnungSchluessel
            ? $"Artikel {gilt.Nummer} hat eine andere Zeichnung ({gilt.Zeichnungsnummer ?? "keine"})." : null, ct);
    }

    /// <param name="passt">Meldung, warum die beiden nicht derselbe Artikel sind; null = passt.</param>
    internal static async Task<IResult> ErsetzenAsync(Guid id, Ersetzung e, MaterialDbContext db, Func<ArtikelEintrag, ArtikelEintrag, string?> passt, CancellationToken ct)
    {
        if (WerkstoffEndpunkte.Leer(e.Durch) is not { } nummer)
        {
            return Antworten.Ungueltig(Was, "durch", "Den Artikel wählen, der gilt.");
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "SELECT * FROM \"" + db.Schema + "\".artikel WHERE id = {0} OR (mandant_nummer = {1} AND nummer = {2}) ORDER BY id FOR UPDATE";
        await db.Artikel.FromSqlRaw(sql, id, db.MandantFuerFilter, nummer).IgnoreQueryFilters().LoadAsync(ct);
        var a = db.Artikel.Local.FirstOrDefault(x => x.Id == id && x.MandantNummer == db.MandantFuerFilter);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        var gilt = db.Artikel.Local.FirstOrDefault(x => x.Nummer == nummer && x.MandantNummer == a.MandantNummer);
        var grund = WerkstoffEndpunkte.Leer(e.Grund) ?? $"Doppelt angelegt, es gilt Artikel {nummer}";
        var fehler = gilt is null ? $"Den Artikel {nummer} gibt es für diesen Mandanten nicht."
            : gilt.Id == a.Id ? "Ein Artikel kann sich nicht selbst ersetzen."
            : passt(a, gilt) is { } meldung ? meldung
            : gilt.Gesperrt || gilt.Status == nameof(Artikelstatus.Archiviert) ? $"Artikel {nummer} ist {(gilt.Gesperrt ? "gesperrt" : "archiviert")} und kann nicht der gültige sein."
            : Partnerbezug.Ersetzt(a) ? $"Artikel {a.Nummer} ist schon durch {a.ErsetztDurch} ersetzt."
            : null;
        if (fehler is not null)
        {
            return Antworten.Ungueltig(Was, "durch", fehler);
        }
        if (grund.Length > Artikelregeln.SperrgrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", $"Höchstens {Artikelregeln.SperrgrundMaxLaenge} Zeichen.");
        }
        // Schon gesperrt: Der alte Grund bleibt, der Nachfolger kommt dazu.
        (a.Sperrgrund, a.Gesperrt, a.ErsetztDurch, a.GeaendertAm) = (a.Gesperrt ? a.Sperrgrund ?? grund : grund, true, nummer, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, a, e.Version);
        if (await SichernAsync(db, a, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Sichert einen Artikel: doppelte Zeichnung eines Kunden → 400 am Feld, doppelte Nummer (nur beim gleichzeitigen Import
    /// möglich) → <see cref="NummerVergebenException"/>.
    /// </summary>
    internal static async Task<IResult?> SichernAsync(MaterialDbContext db, ArtikelEintrag a, CancellationToken ct)
    {
        try
        {
            return await Antworten.SichernAsync(db, Was, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is { } index)
        {
            return index is MaterialDbContext.Zeichnungseindeutigkeit or MaterialDbContext.PartnerZeichnungseindeutigkeit
                ? Antworten.Ungueltig(Was, "zeichnungsnummer", $"Die Zeichnung {a.Zeichnungsnummer} gibt es für den Kunden {a.Kunde} schon an einem anderen Artikel.")
                : throw new NummerVergebenException(a.Nummer, ex);
        }
    }

    /// <summary>
    /// Löschen nur bei einem Irrtum: frisch angelegt, nie zum Auftrag freigegeben, ohne Chargen, Zuschnitte und Belege
    /// (<see cref="IArtikelverwendung"/>, z. B. Kalkulationen). Sonst 409 mit dem Weg über Sperren oder Archivieren.
    /// </summary>
    private static async Task<IResult> Loeschen(Guid id, int? version, MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, HttpContext http, CancellationToken ct)
    {
        var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != a.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        var chargen = await db.Chargen.AsNoTracking().Where(c => c.ArtikelId == id).OrderBy(c => c.Nummer).Select(c => c.Nummer).ToListAsync(ct);
        if (chargen.Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Artikel {a.Nummer} hat Chargen ({string.Join(", ", chargen.Take(5))}{(chargen.Count > 5 ? " …" : "")}); sperren statt löschen.");
        }
        if (await Artikelpruefung.BelegeAsync(db, verwendung, a, auchAbgeschlossene: true, ct) is { } belege)
        {
            return Antworten.InVerwendung(Was, $"{belege}; sperren statt löschen.");
        }
        if (Artikelpruefung.Loeschhindernis(a) is { } hindernis)
        {
            return Antworten.InVerwendung(Was, $"Artikel {a.Nummer} {hindernis}; sperren oder archivieren statt löschen. Löschen geht nur bei einem Irrtum in den ersten {Vorartikelregeln.FrischStunden} Stunden.", "ist nicht löschbar");
        }
        List<string> indizes = [.. a.Indizes.Select(i => i.Index)];
        db.Artikel.Remove(a);
        if (await Antworten.SichernAsync(db, Was, "nummer", "", ct) is { } fehler)
        {
            return fehler;
        }
        await ArtikelindexDokumente.GeloeschtAsync(http.RequestServices, a.Nummer, indizes, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var a = await db.Artikel.Where(a => a.Id == id).Select(a => new { a.Nummer, a.Altnummer, a.ErstelltAm }).FirstOrDefaultAsync(ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        List<AenderungAusgabe> zeilen = [.. await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Artikel", a.Nummer, Von: a.ErstelltAm), rechte, ct)];
        if (a.Altnummer is { } alt && alt != a.Nummer)
        {
            // Einträge aus der Zeit vor der Umnummerierung stehen unter der alten Nummer.
            zeilen.AddRange(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Artikel", alt, Von: a.ErstelltAm), rechte, ct));
        }
        return Results.Ok(zeilen);
    }

    private static string Kennung(string? k) => Einheiten.Finde(k)?.Kennung ?? k?.Trim().ToUpperInvariant() ?? "";

    /// <summary>
    /// Geprüfte Werte in den Artikel. Den ersten Index legt der Artikel mit an: mit dem Recht zur Indexfreigabe
    /// (<paramref name="indexFreigeben"/>) freigegeben und aktuell, sonst „in Arbeit“.
    /// </summary>
    internal static void Uebernehmen(ArtikelEintrag a, Artikelpruefung.Plan plan, DateTimeOffset jetzt, bool indexFreigeben)
    {
        var (e, art, vorlage, werkstoff, platte, u) = plan;
        var form = e.Form!.Value;
        var m = Halbzeuggeometrie.Normieren(form, Artikelpruefung.Masse(e));
        a.Bezeichnung = e.Bezeichnung!.Trim();
        a.Art = art.ToString();
        a.Vorlage = vorlage?.Kennung;
        a.WerkstoffId = werkstoff?.Id;
        a.Form = form.ToString();
        (a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite) = (m.Mass1, m.Mass2, m.Mass3, m.Laenge, m.Breite);
        a.DichteGcm3 = e.DichteGcm3 is > 0 ? e.DichteGcm3 : null;
        a.Farbe = WerkstoffEndpunkte.Leer(e.Farbe);
        a.Sorte = WerkstoffEndpunkte.Leer(e.Sorte);
        a.Zeichnungsnummer = WerkstoffEndpunkte.Leer(e.Zeichnungsnummer);
        a.ZeichnungSchluessel = Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer);
        a.Kunde = WerkstoffEndpunkte.Leer(e.Kunde);
        a.KundeSchluessel = Vorartikelregeln.Kundenschluessel(a.Kunde);
        if (a.Partner != WerkstoffEndpunkte.Leer(e.Partner))
        {
            (a.Partner, a.PartnerLauf) = (WerkstoffEndpunkte.Leer(e.Partner), null);
        }
        a.KundenSachnummer = WerkstoffEndpunkte.Leer(e.KundenSachnummer);
        a.StueckgewichtKg = e.StueckgewichtKg;
        a.Endstaerke = e.Endstaerke;
        a.DickentoleranzMm = e.DickentoleranzMm;
        a.Kantenausfuehrung = e.Kantenausfuehrung?.ToString();
        a.HerstellerTeilenummer = WerkstoffEndpunkte.Leer(e.HerstellerTeilenummer);
        a.Hersteller = WerkstoffEndpunkte.Leer(e.Hersteller);
        a.Zustand = WerkstoffEndpunkte.Leer(e.Zustand);
        a.Ausfuehrung = WerkstoffEndpunkte.Leer(e.Ausfuehrung);
        a.Beschichtung = WerkstoffEndpunkte.Leer(e.Beschichtung);
        a.Farbton = WerkstoffEndpunkte.Leer(e.Farbton);
        a.Glanzgrad = e.Glanzgrad?.ToString();
        a.Norm = WerkstoffEndpunkte.Leer(e.Norm);
        a.Oberflaeche = form == Halbzeugform.Platte ? e.Oberflaeche?.ToString() : null;
        (a.AusgangsartikelId, a.Ausgangsartikel) = (platte?.Id, platte?.Nummer);
        a.ErsetztDurch = WerkstoffEndpunkte.Leer(e.ErsetztDurch);
        a.Zeichnungsteil = e.Zeichnungsteil;
        // Erster Index entsteht mit dem Artikel; jeder weitere über „Neuer Index“.
        if (a.Indizes.Count == 0 && WerkstoffEndpunkte.Leer(e.Zeichnungsindex) is { } erster && a.Zeichnungsnummer is not null)
        {
            a.Indizes.Add(new ArtikelIndexEintrag
            {
                Index = erster,
                Status = indexFreigeben ? Indexstatus.Freigegeben : Indexstatus.InArbeit,
                Aktuell = indexFreigeben,
                GueltigAb = indexFreigeben ? Betriebsuhr.Tag(jetzt) : null,
                Aenderungsgrund = "Erstanlage",
                FreigegebenAm = indexFreigeben ? jetzt : null,
                ErstelltAm = jetzt,
            });
            a.Zeichnungsindex = indexFreigeben ? erster : null;
        }
        a.Rezyklat = (e.Rezyklat ?? Rezyklatart.Neuware).ToString();
        a.Chargenpflichtig = e.Chargenpflichtig
            ?? Artikelregeln.ChargenpflichtStandard(art, Enum.TryParse<Werkstoffart>(werkstoff?.Art, out var werkstoffart) ? werkstoffart : null);
        a.Basiseinheit = u.Umrechnung.Basiseinheit;
        a.Lagereinheit = Kennung(e.Lagereinheit);
        a.Einkaufseinheit = string.IsNullOrWhiteSpace(e.Einkaufseinheit) ? null : Kennung(e.Einkaufseinheit);
        a.Verkaufseinheit = string.IsNullOrWhiteSpace(e.Verkaufseinheit) ? null : Kennung(e.Verkaufseinheit);
        a.Sperrgrund = !e.Gesperrt ? null : WerkstoffEndpunkte.Leer(e.Sperrgrund) ?? a.Sperrgrund;
        a.Gesperrt = e.Gesperrt;
        a.GeaendertAm = jetzt;
        a.Einheiten.Clear();
        var anzahlManuell = u.Umrechnung.Bruecken.Count - u.Berechnet.Count;
        foreach (var (b, i) in u.Umrechnung.Bruecken.Select((b, i) => (b, i)))
        {
            a.Einheiten.Add(new ArtikelEinheitEintrag
            {
                Einheit = b.Einheit,
                Zaehler = b.Zaehler,
                Nenner = b.Nenner,
                Herkunft = (i < anzahlManuell ? Einheitherkunft.Manuell : Einheitherkunft.Berechnet).ToString(),
            });
        }
    }

    /// <summary>
    /// Berechnete Brücken nach geänderter Werkstoffdichte neu schreiben (manuelle bleiben und übersteuern weiter).
    /// Ergibt die Geometrie keine Brücke mehr, bleiben die bisherigen stehen.
    /// </summary>
    internal static void BerechneteNeu(MaterialDbContext db, ArtikelEintrag a, decimal dichte)
    {
        if (!Enum.TryParse<Halbzeugform>(a.Form, out var form))
        {
            return;
        }
        var neu = Halbzeuggeometrie.Bruecken(form, Artikelpruefung.Rechenmasse(a), dichte, a.Basiseinheit);
        if (!neu.Ok)
        {
            return;
        }
        var manuell = a.Einheiten.Where(e => e.Herkunft == nameof(Einheitherkunft.Manuell)).ToList();
        foreach (var alt in a.Einheiten.Where(e => e.Herkunft == nameof(Einheitherkunft.Berechnet)).ToList())
        {
            a.Einheiten.Remove(alt);
        }
        foreach (var b in neu.Wert.Where(b => !manuell.Any(m => GleicherPlatz(m.Einheit, b.Einheit))))
        {
            a.Einheiten.Add(new ArtikelEinheitEintrag { Einheit = b.Einheit, Zaehler = b.Zaehler, Nenner = b.Nenner, Herkunft = nameof(Einheitherkunft.Berechnet) });
        }
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, a.Version);
    }

    private static bool GleicherPlatz(string a, string b) =>
        Einheiten.Finde(a) is { } x && Einheiten.Finde(b) is { } y ? x.Dimension == y.Dimension : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal static Artikelumrechnung Umrechnung(ArtikelEintrag a) =>
        new(a.Basiseinheit, [.. a.Einheiten.OrderBy(e => e.Herkunft == nameof(Einheitherkunft.Manuell) ? 0 : 1).ThenBy(e => e.Einheit).Select(e => new Bruecke(e.Einheit, e.Zaehler, e.Nenner))]);

    internal static IReadOnlyList<EinheitAusgabe> Einheitenausgabe(Artikelumrechnung u, IReadOnlyCollection<Bruecke> berechnet, IReadOnlyList<Bezugsmasse> bezug)
    {
        var basis = Einheiten.Finde(u.Basiseinheit);
        return [.. u.Bruecken.Select(b =>
        {
            var eins = Umrechner.Umrechnen(new Menge(1m, b.Einheit), u.Basiseinheit, u);
            var zurueck = Umrechner.Umrechnen(new Menge(1m, u.Basiseinheit), b.Einheit, u);
            var istBerechnet = berechnet.Contains(b);
            var weg = istBerechnet
                ? bezug.FirstOrDefault(x => x.Einheit == b.Einheit)?.Rechenweg
                    ?? bezug.FirstOrDefault(x => Einheiten.Finde(x.Einheit)?.Dimension == basis?.Dimension)?.Rechenweg
                : null;
            return new EinheitAusgabe(b.Einheit, Einheiten.Anzeige(b.Einheit), b.Zaehler, b.Nenner,
                (istBerechnet ? Einheitherkunft.Berechnet : Einheitherkunft.Manuell).ToString(),
                eins.Ok ? eins.Wert.Wert : 0m, zurueck.Ok ? zurueck.Wert.Wert : 0m, weg);
        })];
    }

    internal static ArtikelAusgabe Ausgabe(ArtikelEintrag a, IReadOnlyDictionary<Guid, WerkstoffEintrag> werkstoffe)
    {
        var w = a.WerkstoffId is { } id ? werkstoffe.GetValueOrDefault(id) : null;
        var form = Enum.Parse<Halbzeugform>(a.Form);
        ArtikelindexEndpunkte.Markieren(a);
        var dichte = a.DichteGcm3 ?? w?.DichteGcm3 ?? 0m;
        var u = Umrechnung(a);
        var berechnet = a.Einheiten.Where(e => e.Herkunft == nameof(Einheitherkunft.Berechnet)).Select(e => new Bruecke(e.Einheit, e.Zaehler, e.Nenner)).ToList();
        var bezug = dichte > 0 ? Halbzeuggeometrie.Bezugsmassen(form, Artikelpruefung.Rechenmasse(a), dichte) : [];
        var art = Artikelarten.Info(Enum.Parse<Artikelart>(a.Art));
        return new ArtikelAusgabe(
            a.Id, a.Nummer, a.Bezeichnung, a.Art, w?.Nummer, w?.Bezeichnung, w?.Gesperrt ?? false, a.Form, Halbzeuggeometrie.Beschreibung(form).Bezeichnung,
            a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite, Masskurz(form, Artikelpruefung.Rechenmasse(a)) + (a.Endstaerke is null ? "" : $" (gehobelt aus {Halbzeuggeometrie.Z(a.Mass1 ?? 0m, 3)})"),
            a.DichteGcm3, dichte, a.DichteGcm3 is not null ? "Artikel" : w is not null ? "Werkstoff" : null, a.Farbe, a.Sorte, a.Zeichnungsnummer, a.Zeichnungsindex, a.Rezyklat, a.Chargenpflichtig,
            a.Basiseinheit, a.Lagereinheit, a.Einkaufseinheit, a.Verkaufseinheit, Einheitenausgabe(u, berechnet, bezug),
            a.Gesperrt, a.Version, a.GeaendertAm,
            a.Zeichnungsteil, a.Indizes.Count(i => i.Status == Indexstatus.Freigegeben && !i.Aktuell), ArtikelindexEndpunkte.Ausgaben(a),
            w?.Kurzname, w?.Werkstoffnummer,
            a.Status, art.Ziffer, art.Bezeichnung, a.Vorlage, Artikelvorlagen.Finde(a.Vorlage)?.Bezeichnung, a.Altnummer == a.Nummer ? null : a.Altnummer,
            a.Oberflaeche, a.Ausgangsartikel, a.Endstaerke, a.StueckgewichtKg, a.Kunde, a.KundenSachnummer, a.ErsetztDurch, Artikelarten.Lagergefuehrt(art.Art),
            a.DickentoleranzMm, a.Kantenausfuehrung, a.HerstellerTeilenummer, a.Sperrgrund, a.WerkstoffText, a.OberflaecheText, a.GewichtZeichnungKg, a.Partner, a.Hersteller, a.Dublettengrund,
            a.Zustand, a.Ausfuehrung, a.Beschichtung, a.Farbton, a.Glanzgrad, a.Norm,
            a.WerkstoffText is null && a.OberflaecheText is null ? null : Zeichnungstext.Lesen(w?.Art == nameof(Werkstoffart.Kunststoff) ? null : a.WerkstoffText, w is null ? [] : Werkstoffangabe.Namen(w), a.OberflaecheText));
    }

    /// <summary>Maße kurz für Listen: „Ø 40“, „20 × 3050 × 1250“, „Ø 60 × 5“.</summary>
    internal static string Masskurz(Halbzeugform form, Masse m)
    {
        static string Z(decimal? x) => x is { } v ? Halbzeuggeometrie.Z(v, 3) : "";
        var laenge = m.Laenge is { } l ? $", L {Z(l)}" : "";
        return form switch
        {
            Halbzeugform.StangeRund => $"Ø {Z(m.Mass1)}{laenge}",
            Halbzeugform.StangeSechskant => $"SW {Z(m.Mass1)}{laenge}",
            Halbzeugform.StangeVierkant => $"{Z(m.Mass1)} × {Z(m.Mass2 ?? m.Mass1)}{laenge}",
            Halbzeugform.Flach => $"{Z(m.Mass1)} × {Z(m.Mass2)}{laenge}",
            Halbzeugform.Rohr => $"Ø {Z(m.Mass1)} × {Z(m.Mass2)}{laenge}",
            Halbzeugform.RohrRechteck => $"{Z(m.Mass1)} × {Z(m.Mass2)} × {Z(m.Mass3)}{laenge}",
            Halbzeugform.Blech or Halbzeugform.Platte => m is { Laenge: { } la, Breite: { } b } ? $"{Z(m.Mass1)} mm, {Z(la)} × {Z(b)}" : $"{Z(m.Mass1)} mm",
            Halbzeugform.Profil => laenge.TrimStart(',', ' '),
            _ => "",
        };
    }
}
