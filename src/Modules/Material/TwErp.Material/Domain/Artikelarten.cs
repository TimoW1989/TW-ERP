using TwErp.Kernel.Nummern;

namespace TwErp.Material.Domain;

/// <summary>
/// Artikelart = Gruppe der Artikelnummer (Konzept Artikelanlage 2.1). Nach dem Anlegen fest, weil die Nummer aus ihrem Kreis
/// stammt; gespeichert wird der Name. Die Gruppenziffer steht in <see cref="Artikelarten"/>, nicht im Zahlenwert.
/// </summary>
public enum Artikelart
{
    Rohstoff,
    Halbzeug,
    Eigenhalbzeug,
    Standardzuschnitt,
    Fertigteil,
    Baugruppe,
    Handelsware,
    Hilfsstoff,
    Dienstleistung,
}

/// <summary>Oberfläche eines Plattenartikels: gehobelt (Regelfall) oder pressblank (ungehobelt, glatter, eigener Artikel).</summary>
public enum Oberflaeche
{
    Gehobelt,
    Pressblank,
}

/// <summary>Kantenausführung eines Standardzuschnitts; ohne Angabe ist sie nicht festgelegt.</summary>
public enum Kantenausfuehrung
{
    Saegerau,
    Gefast,
    Gehobelt,
}

/// <summary>Eine Artikelart mit Gruppenziffer, Bezeichnung, Inhalt und Nummernkreis.</summary>
public sealed record Artikelartinfo(Artikelart Art, int Ziffer, string Bezeichnung, string Beschreibung, string Kreis)
{
    /// <summary>Vorgabe des Bereichs: 8 Stellen, erste Ziffer = Gruppe, z. B. 30000001 – 39999999.</summary>
    public long Von => Ziffer * 10_000_000L + 1;

    public long Bis => Ziffer * 10_000_000L + 9_999_999L;
}

/// <summary>Die neun Artikelarten; einzige Stelle für Ziffer und Nummernkreis je Art.</summary>
public static class Artikelarten
{
    public const string Kreisobjekt = "material.artikel";

    public static IReadOnlyList<Artikelartinfo> Alle { get; } =
    [
        A(Artikelart.Rohstoff, 1, "Rohstoff", "Granulat, Pulverlack, Masterbatch, Eigenmischung, Mahlgut"),
        A(Artikelart.Halbzeug, 2, "Halbzeug", "zugekauft: Stangen, Rohre, Profile, Bleche, Platten"),
        A(Artikelart.Eigenhalbzeug, 3, "Eigenhalbzeug", "selbst hergestellt: gepresste Platten, extrudierte Profile"),
        A(Artikelart.Standardzuschnitt, 4, "Standardzuschnitt", "wiederkehrender Zuschnitt mit festem Maß aus einer Platte"),
        A(Artikelart.Fertigteil, 5, "Fertigteil", "Zeichnungsteile: Drehen, Fräsen, Blech, Spritzguss"),
        A(Artikelart.Baugruppe, 6, "Baugruppe", "montierte oder geschweißte Einheit aus mehreren Artikeln"),
        A(Artikelart.Handelsware, 7, "Handelsware", "zugekauft und unverändert verkauft"),
        A(Artikelart.Hilfsstoff, 8, "Hilfs- und Betriebsstoff", "Kühlschmierstoff, Schutzgas, Schweißzusatz, Verpackung"),
        A(Artikelart.Dienstleistung, 9, "Dienstleistung", "Fremdleistung, Fracht, Programmierung; nie im Lager"),
    ];

    public static Artikelartinfo Info(Artikelart art) => Alle.First(a => a.Art == art);

    public static int Ziffer(Artikelart art) => Info(art).Ziffer;

    public static string Kreis(Artikelart art) => Info(art).Kreis;

    /// <summary>Dienstleistungen liegen nie im Lager und haben keine Chargen.</summary>
    public static bool Lagergefuehrt(Artikelart art) => art != Artikelart.Dienstleistung;

    /// <summary>Nummernkreise für das Manifest.</summary>
    public static IReadOnlyList<NummernkreisDefinition> Nummernkreise { get; } =
        [.. Alle.Select(a => new NummernkreisDefinition(a.Kreis, $"Artikel {a.Bezeichnung}", "{N}", a.Von, a.Bis))];

    private static Artikelartinfo A(Artikelart art, int ziffer, string bezeichnung, string beschreibung) =>
        new(art, ziffer, bezeichnung, beschreibung, $"{Kreisobjekt}.{art.ToString().ToLowerInvariant()}");
}
