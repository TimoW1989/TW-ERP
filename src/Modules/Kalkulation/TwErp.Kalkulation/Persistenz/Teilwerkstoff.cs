using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Der Werkstoff der Anfrage steht nicht im Stamm, das kalkulierte Material ist also ungeprüft.</summary>
/// <param name="Artikel">Hier lässt sich der Werkstoff zuordnen; danach prüft die Freigabe wieder.</param>
public sealed record Werkstoffhinweis(string Text, string Angabe, string? Artikel);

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

    /// <param name="rohteil">Position, die den Werkstoff bekommt: Form und Dicke bestimmen den Preis mit.</param>
    public static async Task<Zielwerkstoff?> ZielAsync(string? position, ArtikelInfo? artikel, Materialposition? rohteil, IServiceProvider dienste, CancellationToken ct)
    {
        if (await LesenAsync(position, artikel, dienste, ct) is not var (angabe, stamm))
        {
            return null;
        }
        if (stamm is null)
        {
            return new(angabe, null);
        }
        var gesucht = (rohteil ?? new Materialposition("")) with { Artikel = null, Werkstoff = stamm.Nummer, DichteGcm3 = stamm.DichteGcm3, KgJeZuschnitt = null, Einheit = "KG", Beigestellt = false };
        var preis = (await Materialpreise.FindenAsync([gesucht], dienste, ct))[0];
        return new(angabe, stamm.Nummer, stamm.Bezeichnung, stamm.DichteGcm3, preis?.PreisEuro, preis?.Preisstand, preis?.Preisherkunft ?? Preisherkunft.Materialpreis, preis?.Preisnachweis, preis?.Preisstichtag, preis?.Meldung);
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
        var (artikel, quellen) = await QuellenAsync(k, dienste, ct);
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

    /// <summary>
    /// Kennt der Stamm den Werkstofftext nicht und hat auch der Artikel keinen Werkstoff, vergleicht <see cref="WarnungenAsync"/> nichts. Das darf nicht wie „geprüft“ aussehen:
    /// Die Freigabe verlangt dann eine Bestätigung.
    /// </summary>
    public static async Task<IReadOnlyList<Werkstoffhinweis>> HinweiseAsync(KalkulationEintrag k, IServiceProvider dienste, CancellationToken ct)
    {
        if (k.Materialpositionen.Count == 0 || dienste.GetService<IWerkstoffAuskunft>() is null)
        {
            return [];
        }
        var (artikel, quellen) = await QuellenAsync(k, dienste, ct);
        List<Werkstoffhinweis> hinweise = [];
        foreach (var gruppe in quellen.GroupBy(q => q.Angabe))
        {
            if (await LesenAsync(gruppe.Key, artikel, dienste, ct) is (var angabe, null))
            {
                hinweise.Add(new($"Werkstoff der Anfrage konnte nicht geprüft werden: „{angabe}“ ({string.Join(", ", gruppe.Select(q => q.Wo))}) steht nicht im Werkstoffstamm. "
                    + $"Kalkuliert ist {string.Join(", ", k.Materialpositionen.OrderBy(m => m.Position).Select(m => m.Bezeichnung).Distinct())}.", angabe, artikel?.Nummer));
            }
        }
        return hinweise;
    }

    /// <summary>Wer den Werkstoff verlangt: die Positionen dieser Kalkulation, ohne Anfrage der Artikel.</summary>
    private static async Task<(ArtikelInfo? Artikel, List<(string Wo, string? Angabe)> Quellen)> QuellenAsync(KalkulationEintrag k, IServiceProvider dienste, CancellationToken ct)
    {
        var artikel = (await Materialstamm.ArtikelAsync(dienste, [k.Artikel], ct)).Values.FirstOrDefault();
        var positionen = await dienste.GetRequiredService<KalkulationDbContext>().Anfragepositionen.AsNoTracking().Where(p => p.Kalkulation == k.Nummer)
            .OrderBy(p => p.Anfrage).ThenBy(p => p.Position).Select(p => new { p.Kennung, p.Werkstoff }).ToListAsync(ct);
        return (artikel, positionen.Count == 0 ? [("Artikel " + k.Artikel, null)] : [.. positionen.Select(p => ("Anfrage " + p.Kennung, p.Werkstoff))]);
    }
}
