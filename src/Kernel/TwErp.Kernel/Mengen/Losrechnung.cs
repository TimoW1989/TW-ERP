namespace TwErp.Kernel.Mengen;

/// <summary>Mengen eines Fertigungsloses. Kalkulation und Fertigung rechnen beide hiermit, damit Plan und Soll nie auseinanderlaufen.</summary>
public static class Losrechnung
{
    /// <summary>Los + Einstellteile + Ausschuss, dieser auf ganze Stück aufgerundet.</summary>
    public static int Fertigungsmenge(int los, int einstellteile, decimal ausschussProzent) =>
        checked(los + einstellteile + (int)Math.Ceiling(los * ausschussProzent / 100m));

    /// <summary>Ganze Zuschnitte, Aufspannungen oder andere Einheiten für <paramref name="teile"/> Teile: ⌈Teile / Teile je Einheit⌉.</summary>
    public static int Aufgerundet(int teile, int teileJeEinheit) => (teile / teileJeEinheit) + (teile % teileJeEinheit == 0 ? 0 : 1);
}
