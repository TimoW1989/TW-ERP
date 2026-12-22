using System.Linq.Expressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Brücke von Hand: <c>Zaehler Einheit = Nenner Basiseinheit</c>.</summary>
public sealed record EinheitEingabe(string? Einheit, decimal Zaehler, decimal Nenner);

public sealed record ArtikelEingabe(
    string? Nummer, string? Bezeichnung, Artikelart? Art, string? Werkstoff, Halbzeugform? Form,
    decimal? Mass1 = null, decimal? Mass2 = null, decimal? Mass3 = null, decimal? Laenge = null, decimal? Breite = null,
    decimal? DichteGcm3 = null, string? Farbe = null, string? Sorte = null, Rezyklatart? Rezyklat = null, bool? Chargenpflichtig = null,
    string? Basiseinheit = null, string? Lagereinheit = null, string? Einkaufseinheit = null, string? Verkaufseinheit = null,
    IReadOnlyList<EinheitEingabe>? Einheiten = null, bool Gesperrt = false, int Version = 0,
    bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? Zeichnungsindex = null);

/// <summary>Brücke mit Klartext: 1 Einheit = <c>EinsInBasis</c> Basiseinheit, 1 Basis = <c>BasisInEinheit</c> Einheit.</summary>
public sealed record EinheitAusgabe(string Einheit, string Anzeige, decimal Zaehler, decimal Nenner, string Herkunft, decimal EinsInBasis, decimal BasisInEinheit, string? Rechenweg);

public sealed record ArtikelAusgabe(
    Guid Id, string Nummer, string Bezeichnung, string Art, string? Werkstoff, string? WerkstoffBezeichnung, bool WerkstoffGesperrt, string Form, string FormBezeichnung,
    decimal? Mass1, decimal? Mass2, decimal? Mass3, decimal? Laenge, decimal? Breite, string Masskurz,
    decimal? DichteGcm3, decimal DichteWirksam, string? Dichtequelle, string? Farbe, string? Sorte, string? Zeichnungsnummer, string? Zeichnungsindex, string Rezyklat, bool Chargenpflichtig,
    string Basiseinheit, string Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, IReadOnlyList<EinheitAusgabe> Einheiten,
    bool Gesperrt, int Version, DateTimeOffset GeaendertAm,
    bool Zeichnungsteil, int WeitereFreigegebene, IReadOnlyList<IndexAusgabe> Indizes,
    string? WerkstoffKurzname = null, string? Werkstoffnummer = null);

/// <summary>Ergebnis der Vorschau (MM01/MM02 live): Feldfehler und die Umrechnung, wie sie beim Sichern entstünde.</summary>
public sealed record ArtikelVorschau(IReadOnlyDictionary<string, string> Fehler, string? Basiseinheit, IReadOnlyList<EinheitAusgabe> Einheiten, decimal DichteWirksam);

/// <summary>CRUD für Artikel unter <c>/api/material/artikel</c> (MM01–MM03) mit Umrechnung.</summary>
internal static class ArtikelEndpunkte
{
    private const string Was = "Artikel";

    public static void MapArtikel(this RouteGroupBuilder api)
    {
        api.MapGet("/artikel", Liste).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapGet("/artikel/{id:guid}", Lesen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/artikel/vorschau", Vorschau).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/artikel", Anlegen).Berechtigung(MaterialBerechtigungen.ArtikelAnlegen);
        api.MapPut("/artikel/{id:guid}", Aendern).Berechtigung(MaterialBerechtigungen.ArtikelAendern);
        api.MapDelete("/artikel/{id:guid}", Loeschen).Berechtigung(MaterialBerechtigungen.ArtikelLoeschen);
        api.MapGet("/artikel/{id:guid}/aenderungen", Aenderungen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapArtikelindex();
    }

    /// <summary>Suche in Nummer, Bezeichnung, Sorte, Farbe, Zeichnungsnummer und Werkstoff (Wörter einzeln); optional nach Werkstoff und Form.</summary>
    private static async Task<IResult> Liste(string? suche, string? nummer, string? werkstoff, Halbzeugform? form, MaterialDbContext db, CancellationToken ct)
    {
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        var abfrage = db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).AsQueryable();
        if (!string.IsNullOrEmpty(nummer))
        {
            abfrage = abfrage.Where(a => a.Nummer == nummer);
        }
        if (form is { } f)
        {
            var text = f.ToString();
            abfrage = abfrage.Where(a => a.Form == text);
        }
        if (!string.IsNullOrWhiteSpace(werkstoff))
        {
            var ids = werkstoffe.Values.Where(w => w.Nummer == werkstoff.Trim()).Select(w => (Guid?)w.Id).ToList();
            abfrage = abfrage.Where(a => ids.Contains(a.WerkstoffId));
        }
        foreach (var wort in Suchtext.Woerter(suche))
        {
            abfrage = abfrage.Where(await PasstAsync(db, wort, ct));
        }
        var liste = await abfrage.OrderBy(a => a.Nummer).ToListAsync(ct);
        return Results.Ok(liste.Select(a => Ausgabe(a, werkstoffe)));
    }

    /// <summary>Bedingung „Artikel oder sein Werkstoff enthält das Wort“ (auch für die Chargensuche).</summary>
    internal static async Task<Expression<Func<ArtikelEintrag, bool>>> PasstAsync(MaterialDbContext db, string wort, CancellationToken ct)
    {
        var werkstoffe = await db.Werkstoffe.AsNoTracking()
            .Where(Suchfilter.Passt<WerkstoffEintrag>(wort, w => w.Nummer, w => w.Werkstoffnummer, w => w.Bezeichnung, w => w.Kurzname))
            .Select(w => (Guid?)w.Id).ToListAsync(ct);
        return Suchfilter.Passt<ArtikelEintrag>(wort, a => a.Nummer, a => a.Bezeichnung, a => a.Sorte, a => a.Farbe, a => a.Zeichnungsnummer)
            .Oder(a => werkstoffe.Contains(a.WerkstoffId));
    }

    private static async Task<IResult> Lesen(Guid id, MaterialDbContext db, CancellationToken ct)
    {
        var a = await db.Artikel.AsNoTracking().Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);
        return a is null ? Antworten.NichtGefunden(Was, id) : Results.Ok(Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    /// <summary>Wie beim Sichern; mit <paramref name="id"/> wie beim Ändern dieses Artikels (Nummer ist dann nicht „doppelt“).</summary>
    private static async Task<IResult> Vorschau(ArtikelEingabe eingabe, Guid? id, MaterialDbContext db, IZaehleinheiten zaehleinheiten, CancellationToken ct)
    {
        var vorhanden = id is { } i ? await db.Artikel.AsNoTracking().Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == i, ct) : null;
        var (fehler, ergebnis, _) = await PruefeAsync(db, zaehleinheiten, eingabe, vorhanden, ct);
        var einheiten = ergebnis is null ? [] : Einheitenausgabe(ergebnis.Umrechnung, ergebnis.Berechnet, ergebnis.Bezug);
        return Results.Ok(new ArtikelVorschau(fehler, ergebnis?.Umrechnung.Basiseinheit, einheiten, ergebnis?.DichteGcm3 ?? 0m));
    }

    private static async Task<IResult> Anlegen(ArtikelEingabe eingabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, CancellationToken ct)
    {
        var (fehler, ergebnis, werkstoff) = await PruefeAsync(db, zaehleinheiten, eingabe, null, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        var a = new ArtikelEintrag { Id = Guid.CreateVersion7(), Nummer = eingabe.Nummer!.Trim(), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(a, eingabe, werkstoff, ergebnis!, jetzt);
        db.Artikel.Add(a);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(a.Nummer), ct)
            ?? Results.Created($"/api/material/artikel/{a.Id}", Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    private static async Task<IResult> Aendern(Guid id, ArtikelEingabe eingabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, CancellationToken ct)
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
        var (fehler, ergebnis, werkstoff) = await PruefeAsync(db, zaehleinheiten, eingabe, a, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        Uebernehmen(a, eingabe, werkstoff, ergebnis!, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, a, eingabe.Version);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(a.Nummer), ct)
            ?? Results.Ok(Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, MaterialDbContext db, CancellationToken ct)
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
        db.Artikel.Remove(a);
        return await Antworten.SichernAsync(db, Was, "nummer", "", ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var a = await db.Artikel.Where(a => a.Id == id).Select(a => new { a.Nummer, a.ErstelltAm }).FirstOrDefaultAsync(ct);
        return a is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Artikel", a.Nummer, Von: a.ErstelltAm), rechte, ct));
    }

    private static string Doppelt(string nummer) => $"Den Artikel {nummer} gibt es schon.";

    private static Masse Masse(ArtikelEingabe e) => new(e.Mass1, e.Mass2, e.Mass3, e.Laenge, e.Breite);

    private static Masse Masse(ArtikelEintrag a) => new(a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite);

    /// <summary>Domainregeln plus Werkstoff des Mandanten (gesperrt nur, wenn er schon am Artikel hing) und eindeutige Nummer.</summary>
    private static async Task<(Dictionary<string, string> Fehler, Artikelumrechnungsergebnis? Ergebnis, WerkstoffEintrag? Werkstoff)> PruefeAsync(
        MaterialDbContext db, IZaehleinheiten zaehleinheiten, ArtikelEingabe e, ArtikelEintrag? vorhanden, CancellationToken ct)
    {
        WerkstoffEintrag? werkstoff = null;
        string? werkstoffFehler = null;
        if (!string.IsNullOrWhiteSpace(e.Werkstoff))
        {
            (werkstoff, werkstoffFehler) = await WerkstoffEndpunkte.FindeAsync(db, e.Werkstoff, ct);
            if (werkstoff is { Gesperrt: true } && vorhanden?.WerkstoffId != werkstoff.Id)
            {
                werkstoffFehler = $"Der Werkstoff {werkstoff.Nummer} ist gesperrt und für neue Artikel nicht wählbar.";
            }
        }
        var eigene = (await zaehleinheiten.AlleAsync(ct)).Select(z => z.Kennung).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var manuell = (e.Einheiten ?? []).Select(b => new Bruecke(b.Einheit ?? "", b.Zaehler, b.Nenner)).ToList();
        var (fehler, ergebnis) = Artikelregeln.Pruefe(
            new Artikelwerte(e.Nummer, e.Bezeichnung, e.Art, e.Form, e.Form is { } f ? Halbzeuggeometrie.Normieren(f, Masse(e)) : Masse(e), e.DichteGcm3, werkstoff?.DichteGcm3,
                e.Basiseinheit, e.Lagereinheit, e.Einkaufseinheit, e.Verkaufseinheit, manuell, e.Farbe, e.Sorte, e.Zeichnungsteil, e.Zeichnungsnummer, e.Zeichnungsindex, e.Rezyklat ?? Rezyklatart.Neuware),
            eigene.Contains);
        if (werkstoffFehler is not null)
        {
            fehler["werkstoff"] = werkstoffFehler;
        }
        var nr = e.Nummer?.Trim();
        if (vorhanden is not null && nr != vorhanden.Nummer)
        {
            fehler["nummer"] = $"Die Nummer eines Artikels lässt sich nicht ändern ({vorhanden.Nummer}). Einen neuen Artikel anlegen.";
        }
        else if (vorhanden is null && !fehler.ContainsKey("nummer") && await db.Artikel.AnyAsync(a => a.Nummer == nr, ct))
        {
            fehler["nummer"] = Doppelt(nr!);
        }
        if (e.Zeichnungsteil && vorhanden?.Zeichnungsindex is null && string.IsNullOrWhiteSpace(e.Zeichnungsindex))
        {
            fehler.TryAdd("zeichnungsindex", "Zeichnungsteile brauchen einen Index (z. B. A).");
        }
        // Mit Chargen sind Basiseinheit und Rezyklat-Kennzeichen fest, soweit gespeicherte Chargen sonst nicht mehr passten.
        if (vorhanden is not null && await db.Chargen.AnyAsync(c => c.ArtikelId == vorhanden.Id, ct))
        {
            if (ergebnis is not null && ergebnis.Umrechnung.Basiseinheit != vorhanden.Basiseinheit)
            {
                fehler["basiseinheit"] = $"Der Artikel hat schon Chargen; die Basiseinheit {Einheiten.Anzeige(vorhanden.Basiseinheit)} lässt sich nicht mehr ändern.";
            }
            if ((e.Rezyklat ?? Rezyklatart.Neuware) == Rezyklatart.Neuware && vorhanden.Rezyklat != nameof(Rezyklatart.Neuware)
                && await db.Chargen.Where(c => c.ArtikelId == vorhanden.Id && c.RezyklatAnteilProzent > 0m).Select(c => c.Nummer).FirstOrDefaultAsync(ct) is { } mitRezyklat)
            {
                fehler.TryAdd("rezyklat", $"Charge {mitRezyklat} enthält Rezyklat; der Artikel kann nicht Neuware werden.");
            }
        }
        return (fehler, ergebnis, werkstoff);
    }

    private static string Kennung(string? k) => Einheiten.Finde(k)?.Kennung ?? k?.Trim().ToUpperInvariant() ?? "";

    internal static void Uebernehmen(ArtikelEintrag a, ArtikelEingabe e, WerkstoffEintrag? werkstoff, Artikelumrechnungsergebnis u, DateTimeOffset jetzt)
    {
        var form = e.Form!.Value;
        var m = Halbzeuggeometrie.Normieren(form, Masse(e));
        a.Bezeichnung = e.Bezeichnung!.Trim();
        a.Art = e.Art!.Value.ToString();
        a.WerkstoffId = werkstoff?.Id;
        a.Form = form.ToString();
        (a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite) = (m.Mass1, m.Mass2, m.Mass3, m.Laenge, m.Breite);
        a.DichteGcm3 = e.DichteGcm3 is > 0 ? e.DichteGcm3 : null;
        a.Farbe = WerkstoffEndpunkte.Leer(e.Farbe);
        a.Sorte = WerkstoffEndpunkte.Leer(e.Sorte);
        a.Zeichnungsnummer = WerkstoffEndpunkte.Leer(e.Zeichnungsnummer);
        a.Zeichnungsteil = e.Zeichnungsteil;
        // Erster Index entsteht mit dem Artikel (freigegeben, aktuell); jeder weitere über „Neuer Index“.
        if (a.Indizes.Count == 0 && WerkstoffEndpunkte.Leer(e.Zeichnungsindex) is { } erster && a.Zeichnungsnummer is not null)
        {
            a.Indizes.Add(new ArtikelIndexEintrag
            {
                Index = erster,
                Status = Indexstatus.Freigegeben,
                Aktuell = true,
                GueltigAb = DateOnly.FromDateTime(jetzt.UtcDateTime),
                Aenderungsgrund = "Erstanlage",
                FreigegebenAm = jetzt,
                ErstelltAm = jetzt,
            });
            a.Zeichnungsindex = erster;
        }
        a.Rezyklat = (e.Rezyklat ?? Rezyklatart.Neuware).ToString();
        a.Chargenpflichtig = e.Chargenpflichtig
            ?? Artikelregeln.ChargenpflichtStandard(e.Art!.Value, Enum.TryParse<Werkstoffart>(werkstoff?.Art, out var art) ? art : null);
        a.Basiseinheit = u.Umrechnung.Basiseinheit;
        a.Lagereinheit = Kennung(e.Lagereinheit);
        a.Einkaufseinheit = string.IsNullOrWhiteSpace(e.Einkaufseinheit) ? null : Kennung(e.Einkaufseinheit);
        a.Verkaufseinheit = string.IsNullOrWhiteSpace(e.Verkaufseinheit) ? null : Kennung(e.Verkaufseinheit);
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
        var neu = Halbzeuggeometrie.Bruecken(form, Masse(a), dichte, a.Basiseinheit);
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
        var bezug = dichte > 0 ? Halbzeuggeometrie.Bezugsmassen(form, Masse(a), dichte) : [];
        return new ArtikelAusgabe(
            a.Id, a.Nummer, a.Bezeichnung, a.Art, w?.Nummer, w?.Bezeichnung, w?.Gesperrt ?? false, a.Form, Halbzeuggeometrie.Beschreibung(form).Bezeichnung,
            a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite, Masskurz(form, Masse(a)),
            a.DichteGcm3, dichte, a.DichteGcm3 is not null ? "Artikel" : w is not null ? "Werkstoff" : null, a.Farbe, a.Sorte, a.Zeichnungsnummer, a.Zeichnungsindex, a.Rezyklat, a.Chargenpflichtig,
            a.Basiseinheit, a.Lagereinheit, a.Einkaufseinheit, a.Verkaufseinheit, Einheitenausgabe(u, berechnet, bezug),
            a.Gesperrt, a.Version, a.GeaendertAm,
            a.Zeichnungsteil, a.Indizes.Count(i => i.Status == Indexstatus.Freigegeben && !i.Aktuell), ArtikelindexEndpunkte.Ausgaben(a),
            w?.Kurzname, w?.Werkstoffnummer);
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
