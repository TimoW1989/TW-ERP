using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Material.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <param name="Zeilen">Zeilen unter der Bezeichnung, höchstens drei: was es ist, welcher Stand, Gewicht.</param>
/// <param name="Fehlend">Was fehlt, z. B. „Werkstoff“; steht nur in der Oberfläche, nie im Beleg.</param>
internal sealed record Positionsangaben(IReadOnlyList<string> Zeilen, IReadOnlyList<string> Fehlend);

/// <summary>
/// Angaben zum Artikel an der Belegposition. Die einzige Stelle, die entscheidet, was gespeichert wird, was im Beleg steht und was fehlt. Der gleichnamige
/// Vertrag des Moduls Material mit Katalog je Artikelart und Belegart (docs/konzepte/belegangaben.md) ersetzt sie. Kosten, Lieferanten, Fremdbearbeiter und
/// Einsatzgewicht kommen hier nie vor.
/// </summary>
internal interface IPositionsangaben
{
    /// <summary>Schreibt den heutigen Stand aus Anfrage und Artikelstamm an die Position; spätere Änderungen dort ändern das Angebot nicht.</summary>
    Task UebernehmenAsync(PositionEintrag p, Mappenposition quelle, CancellationToken ct);

    /// <summary>Aus den gespeicherten Werten. Einmalkosten, Textpositionen und freien Leistungen ohne Zeichnung fehlt nichts.</summary>
    Positionsangaben Angaben(PositionEintrag p);
}

/// <summary>Zeichnungsteile und Baugruppen aus der Kalkulation.</summary>
internal sealed class Zeichnungsteilangaben(IServiceProvider dienste) : IPositionsangaben
{
    /// <summary>Artikelart des Stamms; ihr Werkstoff steht an den Einzelteilen.</summary>
    public const string Baugruppe = "Baugruppe";

    public async Task UebernehmenAsync(PositionEintrag p, Mappenposition quelle, CancellationToken ct)
    {
        var artikel = dienste.GetService<IArtikelAuskunft>() is { } stamm && await stamm.LesenAsync([quelle.Artikel], ct) is [var gefunden, ..] ? gefunden : null;
        var werkstoff = artikel?.Werkstoff is { } nummer && dienste.GetService<IWerkstoffAuskunft>() is { } werkstoffe
            && await werkstoffe.LesenAsync([nummer], ct) is [var treffer, ..] ? treffer : null;
        p.Artikelart = artikel?.Art;
        p.Werkstoff = Kurz(Werkstofftext(quelle.Werkstoff ?? artikel?.LautZeichnung?.Werkstoff, werkstoff?.Nummer ?? artikel?.Werkstoff, werkstoff?.Bezeichnung));
        p.Oberflaeche = Kurz(Angebotsregeln.Leer(quelle.Oberflaeche ?? artikel?.LautZeichnung?.Oberflaeche ?? artikel?.Oberflaeche));
        p.GewichtKg = quelle.GewichtKg ?? artikel?.LautZeichnung?.GewichtKg;
    }

    public Positionsangaben Angaben(PositionEintrag p) => p.Art == Angebotspositionsart.Einmalkosten ? new([], []) : new(Zeilen(p), Fehlend(p));

    /// <summary>Ohne Zeichnungsnummer entfällt die Angabe samt Index; die Artikelnummer ist keine Zeichnung.</summary>
    private static List<string> Zeilen(PositionEintrag p) => [.. new[]
    {
        Verbinde(p.Werkstoff, p.Oberflaeche),
        Verbinde(p.Zeichnungsnummer is { } zeichnung ? $"Zeichnung {zeichnung}{(p.ArtikelIndex is { } index ? $", Index {index}" : "")}" : null, p.KundenSachnummer is { } s ? $"Ihre Sachnummer {s}" : null),
        p.GewichtKg is { } kg ? $"{Angebotstext.Zahl(kg)}\u00a0kg/Stk" : null,
    }.OfType<string>()];

    private static List<string> Fehlend(PositionEintrag p) => p.Art == Angebotspositionsart.Kalkulation || (p.Art == Angebotspositionsart.Frei && p.Zeichnungsnummer is not null)
        ? [.. new[] { p.Zeichnungsnummer is null ? "Zeichnungsnummer" : null, p.Werkstoff is null && p.Artikelart != Baugruppe ? "Werkstoff" : null, p.Oberflaeche is null ? "Oberfläche" : null }.OfType<string>()]
        : [];

    /// <summary>
    /// Kurzname und Nummer, z. B. „C45 (1.0503)“. Es gilt, was auf der Zeichnung steht: Die Nummer kommt nur dazu, wenn der Text genau diesen Werkstoff nennt
    /// („42CrMo4+QT“, aber nicht „C45E“ zu C45). Ohne Zeichnungsangabe gilt der Stamm.
    /// </summary>
    internal static string? Werkstofftext(string? zeichnung, string? nummer, string? name)
    {
        var text = Angebotsregeln.Leer(zeichnung);
        if (text is null)
        {
            return name is null || name == nummer ? nummer : $"{name} ({nummer})";
        }
        if (nummer is null || name is null || (Nennt(text, nummer) && Nennt(text, name)))
        {
            return text;
        }
        return Nennt(text, name) ? $"{text} ({nummer})" : string.Equals(text, nummer, StringComparison.OrdinalIgnoreCase) ? $"{name} ({nummer})" : text;
    }

    /// <summary>Als eigenes Wort, nicht als Teil eines längeren Kurznamens.</summary>
    private static bool Nennt(string text, string wort)
    {
        for (var i = text.IndexOf(wort, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(wort, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            if ((i == 0 || !char.IsLetterOrDigit(text[i - 1])) && (i + wort.Length == text.Length || !char.IsLetterOrDigit(text[i + wort.Length])))
            {
                return true;
            }
        }
        return false;
    }

    private static string? Verbinde(params string?[] teile) => teile.OfType<string>().ToList() is { Count: > 0 } l ? string.Join(" · ", l) : null;

    private static string? Kurz(string? text) => Angebotsdienst.Kurz(text, Angebotsregeln.AngabeMaxLaenge);
}
