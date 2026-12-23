using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Werkstoff, den ein Teil laut Anfrageposition oder Artikel haben soll, und der Vergleich mit dem kalkulierten Material.</summary>
internal static class Teilwerkstoff
{
    /// <summary>Die Angabe der Position hat Vorrang; passt sie zu keinem Werkstoff, gilt der des Artikels. Null = niemand nennt einen.</summary>
    public static async Task<(string Angabe, WerkstoffInfo? Stamm)?> LesenAsync(string? position, ArtikelInfo? artikel, IServiceProvider dienste, CancellationToken ct)
    {
        var angabe = Materialstamm.Leer(position) ?? Materialstamm.Leer(artikel?.LautZeichnung?.Werkstoff);
        if (angabe is not null && dienste.GetService<IWerkstoffAuskunft>() is { } auskunft && await auskunft.AusTextAsync(angabe, ct) is { } gefunden)
        {
            return (angabe, gefunden);
        }
        if (artikel?.Werkstoff is { } nummer && (await Materialstamm.WerkstoffeAsync(dienste, [nummer], ct)).Values.FirstOrDefault() is { } w)
        {
            return (angabe ?? w.Bezeichnung, w);
        }
        return angabe is null ? null : (angabe, null);
    }

    public static async Task<Zielwerkstoff?> ZielAsync(string? position, ArtikelInfo? artikel, IServiceProvider dienste, CancellationToken ct)
    {
        if (await LesenAsync(position, artikel, dienste, ct) is not var (angabe, stamm))
        {
            return null;
        }
        var preis = (await Materialstamm.RichtpreiseAsync(dienste, [stamm?.Nummer], ct)).Values.FirstOrDefault();
        return new(angabe, stamm?.Nummer, stamm?.Bezeichnung, stamm?.DichteGcm3, preis?.PreisEuro, preis?.Stand);
    }

    /// <summary>
    /// Warnungen vor der Freigabe: Keine Materialposition hat den Werkstoff des Teils. Bei Baugruppen genügt eine passende; ohne Material oder ohne Angabe gibt es nichts zu
    /// vergleichen.
    /// </summary>
    public static async Task<IReadOnlyList<string>> WarnungenAsync(KalkulationEintrag k, IServiceProvider dienste, CancellationToken ct)
    {
        var kalkuliert = k.Materialpositionen.OrderBy(m => m.Position).Select(m => m.Werkstoff).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        if (kalkuliert.Count == 0 || dienste.GetService<IWerkstoffAuskunft>() is null)
        {
            return [];
        }
        var artikel = (await Materialstamm.ArtikelAsync(dienste, [k.Artikel], ct)).Values.FirstOrDefault();
        var positionen = await dienste.GetRequiredService<KalkulationDbContext>().Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation == k.Nummer)
            .OrderBy(p => p.Anfrage).ThenBy(p => p.Position).Select(p => new { p.Kennung, p.Werkstoff }).ToListAsync(ct);
        List<(string Wo, string? Angabe)> quellen = positionen.Count == 0 ? [("Artikel " + k.Artikel, null)] : [.. positionen.Select(p => ("Anfrage " + p.Kennung, p.Werkstoff))];
        List<string> warnungen = [];
        foreach (var gruppe in quellen.GroupBy(q => q.Angabe))
        {
            if (await LesenAsync(gruppe.Key, artikel, dienste, ct) is (var angabe, { } soll) && !kalkuliert.Contains(soll.Nummer))
            {
                var namen = await Materialstamm.WerkstoffeAsync(dienste, kalkuliert, ct);
                warnungen.Add($"Kalkuliert ist {string.Join(", ", kalkuliert.Select(n => namen.TryGetValue(n, out var w) ? $"{w.Bezeichnung} ({n})" : n))}, "
                    + $"{string.Join(", ", gruppe.Select(q => q.Wo))} verlangt {angabe}{(angabe.Contains(soll.Nummer, StringComparison.Ordinal) ? "" : $" ({soll.Nummer})")}.");
            }
        }
        return warnungen;
    }
}
