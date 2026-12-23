using System.Globalization;
using TwErp.Kernel.Mengen;

namespace TwErp.Preise.Domain;

/// <summary>Zahlen, Mengen und Preise in Meldungen und im Rechenweg.</summary>
internal static class Preistext
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static string Zahl(decimal wert) => wert.ToString("#,##0.######", De);

    /// <summary>Mindestens zwei Nachkommastellen, weitere nur, wenn es sie gibt: 6,80 · 75,5625.</summary>
    public static string Geld(decimal betrag, string waehrung) => $"{betrag.ToString("#,##0.00####", De)} {(waehrung == "EUR" ? "€" : waehrung)}";

    public static string Menge(decimal wert, string einheit) => $"{Zahl(wert)} {Einheiten.Anzeige(einheit)}";

    /// <summary>„kg“, bei anderer Preismenge „100 Stk“.</summary>
    public static string Je(decimal preismenge, string einheit) => preismenge == 1m ? Einheiten.Anzeige(einheit) : Menge(preismenge, einheit);

    public static string Tag(DateOnly tag) => tag.ToString("dd.MM.yyyy", De);
}
