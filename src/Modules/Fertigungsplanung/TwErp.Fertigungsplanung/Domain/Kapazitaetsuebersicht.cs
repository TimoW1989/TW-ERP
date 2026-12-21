using System.Globalization;

namespace TwErp.Fertigungsplanung.Domain;

/// <summary>Ein Arbeitsplatz als Eingabe der Übersicht.</summary>
public sealed record UebersichtPlatz(string Nummer, string Bezeichnung, string GruppeNummer, string GruppeBezeichnung, Kapazitaetsparameter Parameter);

/// <summary>Spalte der Übersicht: eine ISO-Kalenderwoche mit ihren Tagen ohne Kapazität (Betriebskalender).</summary>
public sealed record UebersichtWoche(int Jahr, int Kalenderwoche, DateOnly Von, DateOnly Bis, IReadOnlyList<Kalendertag> FreieTage);

/// <summary>Stunden je Woche (gleiche Reihenfolge wie <see cref="KapazitaetsuebersichtErgebnis.Wochen"/>) und Summe.</summary>
/// <param name="BelastungStunden">Vorbereitet für die Plantafel (Phase 2): bis dahin immer null.</param>
public sealed record UebersichtZeile(string Nummer, string Bezeichnung, IReadOnlyList<decimal> Stunden, decimal Summe, decimal? BelastungStunden = null);

public sealed record UebersichtGruppe(string Nummer, string Bezeichnung, IReadOnlyList<decimal> Stunden, decimal Summe, IReadOnlyList<UebersichtZeile> Arbeitsplaetze, decimal? BelastungStunden = null);

public sealed record KapazitaetsuebersichtErgebnis(
    DateOnly Von,
    DateOnly Bis,
    IReadOnlyList<UebersichtWoche> Wochen,
    IReadOnlyList<UebersichtGruppe> Gruppen,
    IReadOnlyList<decimal> Stunden,
    decimal Summe);

/// <summary>
/// Kapazität in Stunden je Arbeitsplatz, Arbeitsplatzgruppe und ISO-Kalenderwoche über mehrere ganze Wochen
/// (übliche Kapazitätsübersicht, Transaktion CM01). Jede Zelle ist die Summe der gerundeten Tageswerte aus <see cref="Kapazitaetsrechnung"/>,
/// Gruppen- und Gesamtsummen addieren die Zellen; so passen alle Summen exakt zueinander. Persistenzfrei.
/// </summary>
public static class Kapazitaetsuebersicht
{
    public const int StandardWochen = 8;
    public const int MaxWochen = 26;

    /// <param name="ab">Beliebiger Tag; die Übersicht beginnt am Montag seiner Woche.</param>
    /// <exception cref="ArgumentOutOfRangeException">Wochen nicht zwischen 1 und <see cref="MaxWochen"/>.</exception>
    public static KapazitaetsuebersichtErgebnis Berechne(IEnumerable<UebersichtPlatz> plaetze, IEnumerable<Kalendertag> kalender, DateOnly ab, int wochen = StandardWochen)
    {
        ArgumentNullException.ThrowIfNull(plaetze);
        ArgumentNullException.ThrowIfNull(kalender);
        if (wochen is < 1 or > MaxWochen)
        {
            throw new ArgumentOutOfRangeException(nameof(wochen), wochen, $"Die Übersicht umfasst 1 bis {MaxWochen} Wochen.");
        }

        var von = Kapazitaetsrechnung.Wochenbeginn(ab);
        var bis = von.AddDays((wochen * 7) - 1);
        var tage = kalender.Where(k => k.Datum >= von && k.Datum <= bis).DistinctBy(k => k.Datum).OrderBy(k => k.Datum).ToList();

        var spalten = Enumerable.Range(0, wochen).Select(i =>
        {
            var montag = von.AddDays(i * 7);
            var datum = montag.ToDateTime(TimeOnly.MinValue);
            return new UebersichtWoche(ISOWeek.GetYear(datum), ISOWeek.GetWeekOfYear(datum), montag, montag.AddDays(6), [.. tage.Where(k => k.Datum >= montag && k.Datum <= montag.AddDays(6))]);
        }).ToList();

        var gruppen = plaetze
            .Select(p => (Platz: p, Stunden: (IReadOnlyList<decimal>)[.. Kapazitaetsrechnung.Berechne(p.Parameter, tage, von, bis).Wochen.Select(w => w.Stunden)]))
            .GroupBy(x => (x.Platz.GruppeNummer, x.Platz.GruppeBezeichnung))
            .OrderBy(g => g.Key.GruppeNummer, StringComparer.Ordinal)
            .Select(g =>
            {
                var zeilen = g.OrderBy(x => x.Platz.Nummer, StringComparer.Ordinal)
                    .Select(x => new UebersichtZeile(x.Platz.Nummer, x.Platz.Bezeichnung, x.Stunden, x.Stunden.Sum()))
                    .ToList();
                var stunden = Spaltensummen(zeilen.Select(z => z.Stunden), wochen);
                return new UebersichtGruppe(g.Key.GruppeNummer, g.Key.GruppeBezeichnung, stunden, stunden.Sum(), zeilen);
            })
            .ToList();

        var gesamt = Spaltensummen(gruppen.Select(g => g.Stunden), wochen);
        return new KapazitaetsuebersichtErgebnis(von, bis, spalten, gruppen, gesamt, gesamt.Sum());
    }

    private static decimal[] Spaltensummen(IEnumerable<IReadOnlyList<decimal>> zeilen, int wochen)
    {
        var summe = new decimal[wochen];
        foreach (var z in zeilen)
        {
            for (var i = 0; i < wochen; i++)
            {
                summe[i] += z[i];
            }
        }
        return summe;
    }
}
