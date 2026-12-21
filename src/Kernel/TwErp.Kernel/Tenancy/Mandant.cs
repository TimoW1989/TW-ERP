namespace TwErp.Kernel.Tenancy;

/// <summary>
/// Ein Mandant. Nummer 900 ist der Demomandant: er wird mit Beispieldaten
/// installiert, lässt sich zurücksetzen und ist in der Oberfläche als DEMO markiert.
/// </summary>
public sealed record Mandant(string Nummer, string Name, bool IstDemo, bool Gesperrt = false)
{
    public const string DemoNummer = "900";

    public static Mandant Demo { get; } = new(DemoNummer, "Demo Lohnfertigung GmbH", true);
}
