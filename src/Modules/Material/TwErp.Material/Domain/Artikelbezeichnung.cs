using System.Globalization;

namespace TwErp.Material.Domain;

/// <summary>Angaben, aus denen die Bezeichnung entsteht; <paramref name="Werkstoff"/> = üblicher Name (<see cref="Artikelbezeichnung.Werkstoffname"/>).</summary>
public sealed record Bezeichnungsangaben(
    Artikelvorlage Vorlage, Halbzeugform Form, Masse Masse, string? Werkstoff = null, Werkstoffart? Werkstoffart = null, string? Sorte = null, string? Farbe = null,
    Rezyklatart Rezyklat = Rezyklatart.Neuware, Oberflaeche? Oberflaeche = null, decimal? Endstaerke = null);

/// <summary>
/// Bezeichnungsvorschlag je Vorlage (Konzept Artikelanlage 3.3): „Platte PE 1000 natur REIN 20 mm, 3050 × 1250“,
/// „Rundstahl Ø 40 C45“. Rein und ohne Zustand; überschreiben darf der Benutzer immer.
/// </summary>
public static class Artikelbezeichnung
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>
    /// Name, unter dem der Werkstoff üblich ist: Edelstahl und Aluminium über die Nummer (1.4301, EN AW-6082), Kunststoffe über den
    /// Kurznamen (PE 1000), übrige Metalle über die Bezeichnung (C45, S235JR).
    /// </summary>
    public static string Werkstoffname(Werkstoffart? art, string nummer, string bezeichnung, string? kurzname) => art switch
    {
        Werkstoffart.Edelstahl or Werkstoffart.Aluminium => nummer,
        Werkstoffart.Kunststoff or Werkstoffart.Sonstiges => string.IsNullOrWhiteSpace(kurzname) ? bezeichnung : kurzname,
        _ => bezeichnung,
    };

    /// <summary>Vorschlag; null, solange Werkstoff oder Maße fehlen und bei Vorlagen, deren Name nicht aus den Angaben folgt (Teil, Baugruppe, Handelsware …).</summary>
    public static string? Vorschlag(Bezeichnungsangaben a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var werkstoff = Text(a.Werkstoff);
        var zusatz = Sortenzusatz(Text(a.Sorte), Text(a.Farbe), a.Rezyklat);
        var m = a.Masse;
        string?[]? teile = a.Vorlage.Art switch
        {
            Artikelart.Rohstoff => werkstoff is null && Text(a.Farbe) is null ? null : [Rohstoffwort(a), werkstoff, zusatz],
            Artikelart.Standardzuschnitt => werkstoff is not null && (a.Endstaerke ?? m.Mass1) is { } dicke && m is { Laenge: { } l, Breite: { } b }
                ? ["Zuschnitt", werkstoff, zusatz, $"{Z(l)} × {Z(b)} × {Z(dicke)}", Pressblank(a)]
                : null,
            Artikelart.Halbzeug or Artikelart.Eigenhalbzeug when werkstoff is not null => Halbzeugteile(a, werkstoff, zusatz),
            _ => null,
        };
        return teile is null ? null : Kuerzen(string.Join(' ', teile.Where(t => !string.IsNullOrEmpty(t))));
    }

    private static string?[]? Halbzeugteile(Bezeichnungsangaben a, string werkstoff, string? zusatz)
    {
        var m = a.Masse;
        var stahl = a.Werkstoffart is Werkstoffart.Stahl or Werkstoffart.Edelstahl;
        string Stange(string wort) => wort + (stahl ? "stahl" : "stange");
        return a.Form switch
        {
            Halbzeugform.StangeRund when m.Mass1 is { } d => [Stange("Rund"), $"Ø {Z(d)}", werkstoff, zusatz],
            Halbzeugform.StangeSechskant when m.Mass1 is { } sw => [Stange("Sechskant"), $"SW {Z(sw)}", werkstoff, zusatz],
            Halbzeugform.StangeVierkant when m.Mass1 is { } b => [Stange("Vierkant"), $"{Z(b)} × {Z(m.Mass2 ?? b)}", werkstoff, zusatz],
            Halbzeugform.Flach when m is { Mass1: { } b, Mass2: { } h } => [Stange("Flach"), $"{Z(b)} × {Z(h)}", werkstoff, zusatz],
            Halbzeugform.Rohr when m is { Mass1: { } d, Mass2: { } s } => [$"Rohr Ø {Z(d)} × {Z(s)}", werkstoff, zusatz],
            Halbzeugform.RohrRechteck when m is { Mass1: { } b, Mass2: { } h, Mass3: { } s } => [$"Rechteckrohr {Z(b)} × {Z(h)} × {Z(s)}", werkstoff, zusatz],
            Halbzeugform.Profil => [$"Profil {werkstoff}{(zusatz is null ? "" : " " + zusatz)}{(m.Laenge is { } l ? $", {Z(l)} mm" : "")}"],
            Halbzeugform.Blech when m.Mass1 is { } d => ["Blech", werkstoff, zusatz, $"{Z(d)} mm{Format(m, "Tafel ")}"],
            Halbzeugform.Platte when m.Mass1 is { } d => ["Platte", werkstoff, zusatz, $"{Z(d)} mm{(Pressblank(a) is { } p ? $" {p}" : "")}{Format(m, "")}"],
            _ => null,
        };
    }

    /// <summary>
    /// Farbe und Sorte ohne Doppelung, Rezyklat immer genannt: natur + REIN = „natur REIN“, schwarz + Schwarz = „schwarz
    /// (Rezyklat)“, schwarz + Schwarz-Bunt = „Schwarz-Bunt (Rezyklat)“. Mahlgut sagt das schon mit dem ersten Wort.
    /// </summary>
    private static string? Sortenzusatz(string? sorte, string? farbe, Rezyklatart rezyklat)
    {
        var doppelt = farbe is not null && sorte is not null && Sortenregeln.Schluessel(sorte).Contains(Sortenregeln.Schluessel(farbe), StringComparison.Ordinal);
        var name = doppelt ? (Sortenregeln.Gleich(sorte, farbe) ? farbe : sorte) : string.Join(' ', new[] { farbe, sorte }.OfType<string>());
        var zusatz = rezyklat == Rezyklatart.Rezyklat ? "(Regenerat)" : "";
        var text = $"{name} {zusatz}".Trim();
        return text.Length == 0 ? null : text;
    }

    private static string Rohstoffwort(Bezeichnungsangaben a) => a.Vorlage.Kennung == "granulat" ? Halbzeuggeometrie.Beschreibung(a.Form).Bezeichnung : a.Vorlage.Bezeichnung;

    private static string? Pressblank(Bezeichnungsangaben a) => a.Oberflaeche == Domain.Oberflaeche.Pressblank ? "pressblank" : null;

    private static string Format(Masse m, string wort) => m is { Laenge: { } l, Breite: { } b } ? $", {wort}{Z(l)} × {Z(b)}" : "";

    /// <summary>Maß ohne Tausenderpunkte, höchstens drei Nachkommastellen: 3050, 60,3.</summary>
    private static string Z(decimal wert) => wert.ToString("0.###", De);

    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Kuerzen(string s) => s.Length <= Artikelregeln.BezeichnungMaxLaenge ? s : s[..Artikelregeln.BezeichnungMaxLaenge].TrimEnd();
}
