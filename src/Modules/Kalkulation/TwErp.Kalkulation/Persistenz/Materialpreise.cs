using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Preise.Contracts;
using Preisherkunft = TwErp.Kalkulation.Domain.Preisherkunft;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Heutiger Preis des Materials einer Position. Genau eines ist gesetzt: <paramref name="PreisEuro"/> oder <paramref name="Meldung"/>.</summary>
/// <param name="Preisstand">Beginn der Gültigkeit.</param>
/// <param name="Preisstichtag">Tag, für den gefragt wurde.</param>
/// <param name="Preisnachweis">Woher der Preis kommt, ohne Betrag.</param>
/// <param name="Meldung">Warum es keinen gibt, ohne Betrag.</param>
/// <param name="Hinweis">Ein genauerer Preis gilt nicht, deshalb gilt der allgemeinere.</param>
public sealed record Materialpreis(decimal? PreisEuro, string Einheit, DateOnly? Preisstand, DateOnly? GueltigBis, Preisherkunft Preisherkunft, DateOnly Preisstichtag, string? Preisnachweis, string? Meldung,
    string? Hinweis = null)
{
    public Materialposition Auf(Materialposition p) => p with { PreisEuro = PreisEuro, Einheit = Einheit, Preisherkunft = Preisherkunft, Preisstand = Preisstand, Preisnachweis = Preisnachweis, Preisstichtag = Preisstichtag };
}

/// <summary>
/// Die eine Stelle, an der die Kalkulation nach Materialpreisen fragt. Quelle ist das Modul Preise (VK16); solange dort die Altwerte aus KA13 nicht übernommen sind, gelten diese. Ohne das Modul Preise
/// gibt es keinen Vorschlag, der Preis kommt dann von Hand (T4).
/// </summary>
internal static class Materialpreise
{
    public const int NachweisMaxLaenge = 400;

    private const string KiloGramm = "KG";

    /// <summary>
    /// Je Position der heutige Preis; null, wenn niemand einen nennt: beigestellt, ohne Artikel und Werkstoff, ohne Modul Preise oder ohne das Recht auf Kosten. Der Preis darf auch nicht über ein Ergebnis
    /// herauskommen.
    /// </summary>
    /// <param name="eigeneEinheit">Den Preis in der Einheit liefern, in der er gepflegt ist, statt in der der Position.</param>
    /// <param name="nurBefund">Ohne Kostenrecht erlaubt, der Aufrufer gibt aber nur Texte aus, nie den Betrag.</param>
    public static async Task<IReadOnlyList<Materialpreis?>> FindenAsync(IReadOnlyList<Materialposition> positionen, IServiceProvider dienste, CancellationToken ct, bool eigeneEinheit = false, bool nurBefund = false)
    {
        var ergebnis = new Materialpreis?[positionen.Count];
        var gefragt = Enumerable.Range(0, positionen.Count).Where(i => !positionen[i].Beigestellt && (Materialstamm.Leer(positionen[i].Artikel) ?? Materialstamm.Leer(positionen[i].Werkstoff)) is not null).ToList();
        if (gefragt.Count == 0 || !dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert || dienste.GetService<IEinsatzpreisAuskunft>() is not { } auskunft
            || !(nurBefund || await dienste.GetRequiredService<IBerechtigungen>().HatAsync(KalkulationBerechtigungen.Details, ct)))
        {
            return ergebnis;
        }
        var stichtag = Materialstamm.Heute();
        var artikel = await Materialstamm.ArtikelAsync(dienste, gefragt.Select(i => Materialstamm.Leer(positionen[i].Artikel)), ct);
        ArtikelInfo? Info(int i) => Materialstamm.Leer(positionen[i].Artikel) is { } n ? artikel.GetValueOrDefault(n) : null;
        string? Werkstoff(int i) => Materialstamm.Leer(positionen[i].Werkstoff) ?? Info(i)?.Werkstoff;

        if (!await auskunft.FuehrtAsync(ct))
        {
            var stoffe = gefragt.Select(Werkstoff).OfType<string>().Distinct().ToList();
            var alt = await dienste.GetRequiredService<KalkulationDbContext>().Richtpreise.AsNoTracking().Where(r => stoffe.Contains(r.Werkstoff)).ToDictionaryAsync(r => r.Werkstoff, StringComparer.Ordinal, ct);
            foreach (var i in gefragt.Where(i => Werkstoff(i) is not null && (eigeneEinheit || positionen[i].Einheit == KiloGramm)))
            {
                ergebnis[i] = alt.GetValueOrDefault(Werkstoff(i)!) is { } r
                    ? new(r.PreisEuro, KiloGramm, r.Stand, null, Preisherkunft.Richtpreis, stichtag, $"Richtpreis {r.Werkstoff} vom {Tag(r.Stand)}", null)
                    : new(null, KiloGramm, null, null, Preisherkunft.Richtpreis, stichtag, null, $"Für {Werkstoff(i)} gibt es keinen Richtpreis.");
            }
            return ergebnis;
        }

        var rechner = dienste.GetService<IHalbzeugrechner>();
        var antworten = await auskunft.PreiseAsync([.. gefragt.Select(i => Anfrage(positionen[i], Info(i), Werkstoff(i), rechner, eigeneEinheit))], stichtag, ct);
        foreach (var (i, a) in gefragt.Zip(antworten))
        {
            ergebnis[i] = a.Preis is { } p
                ? new(p.Betrag, p.Einheit, p.GueltigAb, p.GueltigBis, Preisherkunft.Materialpreis, a.Stichtag, Gekuerzt(p.Herkunft), null, p.Hinweis)
                : new(null, positionen[i].Einheit, null, null, Preisherkunft.Materialpreis, a.Stichtag, null, a.KeinPreis);
        }
        return ergebnis;
    }

    private static Einsatzanfrage Anfrage(Materialposition p, ArtikelInfo? info, string? werkstoff, IHalbzeugrechner? rechner, bool eigeneEinheit)
    {
        var zuschnitt = p.Art == Materialart.Zuschnitt;
        var form = zuschnitt ? p.Form ?? info?.Form : info?.Form;
        return new(Materialstamm.Leer(p.Artikel), werkstoff, info?.Sorte, form, form is "Platte" or "Blech" ? (zuschnitt ? p.Mass1 : null) ?? info?.NenndickeMm : null, eigeneEinheit ? null : p.Einheit,
            zuschnitt ? JeZuschnitt(p, rechner) : info?.Umrechnung, zuschnitt, info?.Umrechnung);
    }

    /// <summary>
    /// Ein Stück ist ein Zuschnitt. Das Gewicht wird aus Maß und Dichte neu gerechnet, nicht aus dem gespeicherten, gerundeten: Sonst wiche ein umgerechneter Preis in der letzten Stelle ab und gälte als geändert.
    /// </summary>
    internal static Artikelumrechnung JeZuschnitt(Materialposition p, IHalbzeugrechner? rechner)
    {
        List<Bruecke> bruecken = [];
        var kg = p.KgJeZuschnitt;
        if (rechner is not null && p.Form is { } form && rechner.Zuschnitt(form, new Artikelmasse(p.Mass1, p.Mass2, p.Mass3, p.Laenge, p.Breite), p.DichteGcm3 ?? 0m) is { Fehler.Count: 0 } g)
        {
            kg = g.Kg;
        }
        if (kg is > 0)
        {
            bruecken.Add(new(KiloGramm, kg.Value, 1m));
        }
        if (p.Laenge is > 0)
        {
            bruecken.Add(new("M", p.Laenge.Value / 1_000m, 1m));
            if (p.Breite is > 0)
            {
                bruecken.Add(new("M2", p.Laenge.Value * p.Breite.Value / 1_000_000m, 1m));
            }
        }
        return new("STK", bruecken);
    }

    private static string Tag(DateOnly tag) => tag.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    internal static string? Gekuerzt(string? text) => text is null ? null : text[..Math.Min(text.Length, NachweisMaxLaenge)];
}

/// <summary>Altwerte aus KA13 für die Übernahme in VK16. Sie bleiben danach in ihrer Tabelle und sind nur noch lesbar.</summary>
internal sealed class Richtpreisvorlaeufer(KalkulationDbContext db) : IEinsatzpreisVorlaeufer
{
    public string Name => "Richtpreise Material (KA13)";

    public async Task<IReadOnlyList<Einsatzaltwert>> LesenAsync(CancellationToken ct = default) =>
        [.. (await db.Richtpreise.AsNoTracking().OrderBy(r => r.Werkstoff).ToListAsync(ct)).Select(r => new Einsatzaltwert(r.Werkstoff, r.PreisEuro, "KG", r.Stand))];
}
