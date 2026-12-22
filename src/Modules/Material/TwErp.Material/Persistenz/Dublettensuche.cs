using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Suche;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vorhandener Artikel mit denselben Merkmalen; <paramref name="Grund"/> sagt, worin er übereinstimmt.</summary>
public sealed record Dublette(string Nummer, string Bezeichnung, string Status, bool Gesperrt, string Grund);

/// <summary>
/// Mögliche Dubletten beim Anlegen (Hinweis, kein Verbot): gleiche Art, Werkstoff, Sorte, Farbe, Oberfläche und Maße. Was keine
/// solchen Merkmale hat, vergleicht sich über die Zeichnung (Teile, Baugruppen) bzw. über Bezeichnung und Hersteller-Teilenummer
/// (Handelsware, Hilfsstoffe, Leistungen). Archivierte zählen nicht.
/// </summary>
internal static class Dublettensuche
{
    private const int Hoechstens = 3;

    public static async Task<IReadOnlyList<Dublette>> FindeAsync(MaterialDbContext db, ArtikelEingabe e, Artikelart art, Guid? werkstoff, Guid? eigener, CancellationToken ct)
    {
        var (artName, id) = (art.ToString(), eigener ?? Guid.Empty);
        var abfrage = db.Artikel.AsNoTracking().Include(a => a.Einheiten).Where(a => a.Art == artName && a.Id != id && a.Status != nameof(Artikelstatus.Archiviert));
        return art switch
        {
            Artikelart.Fertigteil or Artikelart.Baugruppe => await ZeichnungAsync(abfrage, e, ct),
            Artikelart.Handelsware or Artikelart.Hilfsstoff or Artikelart.Dienstleistung => await NameAsync(abfrage, e, ct),
            _ => await MerkmaleAsync(abfrage, e, art, werkstoff, ct),
        };
    }

    private static async Task<IReadOnlyList<Dublette>> MerkmaleAsync(IQueryable<ArtikelEintrag> abfrage, ArtikelEingabe e, Artikelart art, Guid? werkstoff, CancellationToken ct)
    {
        if (e.Form is not { } form || (werkstoff is null && string.IsNullOrWhiteSpace(e.Farbe)))
        {
            return [];
        }
        var m = Halbzeuggeometrie.Normieren(form, Artikelpruefung.Masse(e));
        if (Halbzeuggeometrie.Pruefe(form, m).Count > 0 || (art == Artikelart.Standardzuschnitt && m is not { Laenge: not null, Breite: not null }))
        {
            return [];
        }
        var (formName, oberflaeche, endstaerke, vorlage) = (form.ToString(), e.Oberflaeche?.ToString(), e.Endstaerke, e.Vorlage);
        var gleicheMasse = await abfrage.Where(a => a.WerkstoffId == werkstoff && a.Form == formName && a.Oberflaeche == oberflaeche && a.Mass1 == m.Mass1 && a.Mass2 == m.Mass2 && a.Mass3 == m.Mass3
                && a.Laenge == m.Laenge && a.Breite == m.Breite && a.Endstaerke == endstaerke && (a.Vorlage == null || a.Vorlage == vorlage))
            .OrderBy(a => a.Nummer).ToListAsync(ct);
        var mitSorte = Sortenregeln.Schluessel(e.Sorte).Length > 0 || Sortenregeln.Schluessel(e.Farbe).Length > 0;
        var grund = m == new Masse() ? "gleicher Werkstoff, gleiche Sorte und Farbe"
            : mitSorte ? "gleicher Werkstoff, gleiche Sorte, Farbe, Oberfläche und Maße" : "gleicher Werkstoff, gleiche Maße";
        // Profile unterscheidet erst das Metergewicht.
        var meter = Meter(e.Einheiten?.FirstOrDefault(b => Einheiten.Finde(b.Einheit)?.Kennung == "M") is { } b ? (b.Zaehler, b.Nenner) : null);
        return Treffer(gleicheMasse.Where(a => Gleich(a.Sorte, e.Sorte) && Gleich(a.Farbe, e.Farbe)
            && (form != Halbzeugform.Profil || Meter(a.Einheiten.FirstOrDefault(x => x.Einheit == "M") is { } x ? (x.Zaehler, x.Nenner) : null) == meter)), grund);
    }

    private static async Task<IReadOnlyList<Dublette>> ZeichnungAsync(IQueryable<ArtikelEintrag> abfrage, ArtikelEingabe e, CancellationToken ct) =>
        Vorartikelregeln.Zeichnungsschluessel(e.Zeichnungsnummer) is not { } zeichnung
            ? []
            : Treffer(await abfrage.Where(a => a.ZeichnungSchluessel == zeichnung).OrderBy(a => a.Nummer).ToListAsync(ct), "gleiche Zeichnungsnummer");

    private static async Task<IReadOnlyList<Dublette>> NameAsync(IQueryable<ArtikelEintrag> abfrage, ArtikelEingabe e, CancellationToken ct)
    {
        var hersteller = Suchtext.Normalisieren(e.HerstellerTeilenummer);
        if (hersteller.Length == 0 && string.IsNullOrWhiteSpace(e.Bezeichnung))
        {
            return [];
        }
        // Gleich heißt auch enthalten: die Suchspalte grenzt ein, sonst läse jede Vorschau beim Tippen alle Artikel der Art. Genau vergleicht erst der Code.
        Expression<Func<ArtikelEintrag, bool>>[] enthalten = [.. new[] { hersteller, Suchtext.Normalisieren(e.Bezeichnung) }.Where(t => t.Length > 0)
            .Select(t => Suchfilter.InSpalte<ArtikelEintrag>(t, a => a.Suche))];
        if (enthalten.Length == 0)
        {
            return [];
        }
        var alle = await abfrage.Where(enthalten.Aggregate((x, y) => x.Oder(y))).OrderBy(a => a.Nummer).Select(a => new { a.Nummer, a.Bezeichnung, a.HerstellerTeilenummer, a.Status, a.Gesperrt }).ToListAsync(ct);
        return [.. alle
            .Select(a => (a, Nummer: hersteller.Length > 0 && Suchtext.Normalisieren(a.HerstellerTeilenummer) == hersteller, Name: Suchtext.Gleich(a.Bezeichnung, e.Bezeichnung)))
            .Where(x => x.Nummer || x.Name).Take(Hoechstens)
            .Select(x => new Dublette(x.a.Nummer, x.a.Bezeichnung, x.a.Status, x.a.Gesperrt, x.Nummer ? "gleiche Hersteller-Teilenummer" : "gleiche Bezeichnung"))];
    }

    private static IReadOnlyList<Dublette> Treffer(IEnumerable<ArtikelEintrag> artikel, string grund) =>
        [.. artikel.Take(Hoechstens).Select(a => new Dublette(a.Nummer, a.Bezeichnung, a.Status, a.Gesperrt, grund))];

    private static bool Gleich(string? a, string? b) => Sortenregeln.Schluessel(a) == Sortenregeln.Schluessel(b);

    /// <summary>kg je m aus der Umrechnung; null ohne Metergewicht.</summary>
    private static decimal? Meter((decimal Zaehler, decimal Nenner)? b) => b is { Zaehler: > 0 } x ? decimal.Round(x.Nenner / x.Zaehler, 6) : null;
}
