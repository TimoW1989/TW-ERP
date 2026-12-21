using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

public enum Werkstoffart
{
    Stahl,
    Edelstahl,
    Aluminium,
    Buntmetall,
    Guss,
    Kunststoff,
    Sonstiges,
}

public enum Artikelart
{
    Rohstoff,
    Halbzeug,
    Eigenhalbzeug,
    Teil,
    Hilfsstoff,
}

/// <summary>Neuware (0 %), Rezyklat (Anteil laut Charge), Mahlgut (immer 100 %).</summary>
public enum Rezyklatart
{
    Neuware,
    Rezyklat,
    Mahlgut,
}

/// <summary>Herkunft einer Brücke: aus der Geometrie berechnet (beim Sichern neu) oder von Hand.</summary>
public enum Einheitherkunft
{
    Berechnet,
    Manuell,
}

/// <summary>Felder eines Werkstoffs zur Prüfung.</summary>
public sealed record Werkstoffwerte(string? Nummer, string? Bezeichnung, string? Kurzname, Werkstoffart? Art, decimal? DichteGcm3, string? Zerspanungsgruppe, string? Norm, string? Werkstoffnummer);

/// <summary>Feldregeln des Werkstoffs mit deutschen Meldungen.</summary>
public static class Werkstoffregeln
{
    public const int NummerMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 80;
    public const int KurznameMaxLaenge = 40;
    public const int NormMaxLaenge = 60;
    public const decimal DichteMax = 9_999.9999m;

    public static Dictionary<string, string> Pruefe(Werkstoffwerte w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var fehler = new Dictionary<string, string>();
        Text(fehler, "nummer", "Die Werkstoffnummer", w.Nummer, NummerMaxLaenge, pflicht: true);
        Text(fehler, "bezeichnung", "Die Bezeichnung", w.Bezeichnung, BezeichnungMaxLaenge, pflicht: true);
        Text(fehler, "kurzname", "Der Kurzname", w.Kurzname, KurznameMaxLaenge, pflicht: false);
        Text(fehler, "norm", "Die Norm", w.Norm, NormMaxLaenge, pflicht: false);
        Text(fehler, "werkstoffnummer", "Die Werkstoffnummer nach Norm", w.Werkstoffnummer, NummerMaxLaenge, pflicht: false);
        if (w.Art is null)
        {
            fehler["art"] = "Die Werkstoffart fehlt.";
        }
        Dichte(fehler, "dichteGcm3", w.DichteGcm3, pflicht: true);
        if (!string.IsNullOrWhiteSpace(w.Zerspanungsgruppe) && Zerspanungsgruppe.Alle.All(g => g.Kennung != w.Zerspanungsgruppe.Trim()))
        {
            fehler["zerspanungsgruppe"] = $"Die Zerspanungsgruppe {w.Zerspanungsgruppe} gibt es nicht ({string.Join(", ", Zerspanungsgruppe.Alle.Select(g => g.Kennung))}).";
        }
        return fehler;
    }

    internal static void Text(Dictionary<string, string> fehler, string feld, string was, string? wert, int max, bool pflicht)
    {
        if (string.IsNullOrWhiteSpace(wert))
        {
            if (pflicht)
            {
                fehler[feld] = $"{was} fehlt.";
            }
        }
        else if (wert.Trim().Length > max)
        {
            fehler[feld] = $"{was} darf höchstens {max} Zeichen haben.";
        }
    }

    internal static void Dichte(Dictionary<string, string> fehler, string feld, decimal? dichte, bool pflicht)
    {
        if (dichte is null)
        {
            if (pflicht)
            {
                fehler[feld] = "Die Dichte fehlt (g/cm³, z. B. 7,85 für Stahl).";
            }
        }
        else if (dichte <= 0 || dichte > DichteMax)
        {
            fehler[feld] = "Die Dichte muss größer als 0 g/cm³ sein.";
        }
    }
}

/// <summary>Felder eines Artikels zur Prüfung und Umrechnung; <paramref name="Manuell"/> sind die Brücken von Hand.</summary>
public sealed record Artikelwerte(
    string? Nummer, string? Bezeichnung, Artikelart? Art, Halbzeugform? Form, Masse Masse, decimal? DichteGcm3, decimal? WerkstoffDichteGcm3,
    string? Basiseinheit, string? Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, IReadOnlyList<Bruecke> Manuell,
    string? Farbe = null, string? Sorte = null, bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? Zeichnungsindex = null,
    Rezyklatart? Rezyklat = null);

/// <summary>Umrechnung des Artikels: alle Brücken (manuelle zuerst), davon berechnet, und die Bezugsmassen mit Rechenweg.</summary>
public sealed record Artikelumrechnungsergebnis(Artikelumrechnung Umrechnung, IReadOnlyList<Bruecke> Berechnet, IReadOnlyList<Bezugsmasse> Bezug, decimal DichteGcm3);

/// <summary>Regeln des Artikels: Pflichtfelder, Maße, Dichte, Umrechnung als Stern, Vorschlagseinheiten erreichbar.</summary>
public static class Artikelregeln
{
    public const int NummerMaxLaenge = 40;
    public const int BezeichnungMaxLaenge = 120;
    public const int TextMaxLaenge = 40;


    /// <summary>Chargenpflicht als Vorschlag: Kunststoff und Hilfsstoffe ja, Metall nein (Festlegung 3: nur wenn gefordert).</summary>
    public static bool ChargenpflichtStandard(Artikelart art, Werkstoffart? werkstoff) =>
        art == Artikelart.Hilfsstoff || werkstoff == Werkstoffart.Kunststoff;

    /// <summary>Sorte mit Kennzeichen REIN (Neuware); alle anderen Sorten (Schwarz, Grün, Schwarz-Bunt, Confetti-Bunt …) sind Rezyklat.</summary>
    public static bool IstRein(string? sorte) =>
        sorte is not null && sorte.Split([' ', '-', '/', ',', '(', ')'], StringSplitOptions.RemoveEmptyEntries).Any(t => string.Equals(t, "REIN", StringComparison.OrdinalIgnoreCase));

    /// <summary>Formen, deren Gewicht aus Maßen und Dichte folgt (brauchen eine Dichte).</summary>
    public static bool BrauchtDichte(Halbzeugform form) => form is not (Halbzeugform.Profil or Halbzeugform.Granulat or Halbzeugform.Pulver or Halbzeugform.Teil);

    public static (Dictionary<string, string> Fehler, Artikelumrechnungsergebnis? Ergebnis) Pruefe(Artikelwerte w, Func<string, bool> zaehleinheitBekannt)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(zaehleinheitBekannt);
        var fehler = new Dictionary<string, string>();
        Werkstoffregeln.Text(fehler, "nummer", "Die Artikelnummer", w.Nummer, NummerMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "bezeichnung", "Die Bezeichnung", w.Bezeichnung, BezeichnungMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "farbe", "Die Farbe", w.Farbe, TextMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "sorte", "Die Sorte", w.Sorte, TextMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "zeichnungsnummer", "Die Zeichnungsnummer", w.Zeichnungsnummer, TextMaxLaenge, pflicht: w.Zeichnungsteil);
        Werkstoffregeln.Text(fehler, "zeichnungsindex", "Der Zeichnungsindex", w.Zeichnungsindex, Indexregeln.IndexMaxLaenge, pflicht: false);
        if (!string.IsNullOrWhiteSpace(w.Zeichnungsindex) && string.IsNullOrWhiteSpace(w.Zeichnungsnummer))
        {
            fehler["zeichnungsindex"] = "Ein Index braucht die Zeichnungsnummer.";
        }
        if (w.Art is null)
        {
            fehler["art"] = "Die Artikelart fehlt.";
        }
        if (IstRein(w.Sorte) && w.Rezyklat is { } r && r != Rezyklatart.Neuware)
        {
            fehler["rezyklat"] = "Sorte REIN ist Neuware: Kennzeichen Neuware wählen oder die Sorte ändern (z. B. Schwarz, Grün, Confetti-Bunt).";
        }
        Werkstoffregeln.Dichte(fehler, "dichteGcm3", w.DichteGcm3, pflicht: false);
        if (w.Form is not { } form)
        {
            fehler["form"] = "Die Form fehlt.";
            return (fehler, null);
        }
        foreach (var (feld, meldung) in Halbzeuggeometrie.Pruefe(form, w.Masse))
        {
            fehler[feld] = meldung;
        }
        var dichte = w.DichteGcm3 is > 0 ? w.DichteGcm3.Value : w.WerkstoffDichteGcm3 ?? 0m;
        if (BrauchtDichte(form) && dichte <= 0 && !fehler.ContainsKey("dichteGcm3"))
        {
            fehler["dichteGcm3"] = "Die Dichte fehlt: einen Werkstoff wählen oder eine eigene Dichte eintragen.";
        }
        var basis = Einheiten.Finde(w.Basiseinheit);
        if (basis is null)
        {
            fehler["basiseinheit"] = string.IsNullOrWhiteSpace(w.Basiseinheit)
                ? "Die Basiseinheit fehlt."
                : $"Die Basiseinheit „{w.Basiseinheit}“ muss eine feste Einheit sein (z. B. kg, Stk, m).";
            return (fehler, null);
        }

        var berechnet = Halbzeuggeometrie.Bruecken(form, w.Masse, dichte, basis.Kennung);
        if (!berechnet.Ok)
        {
            fehler["basiseinheit"] = berechnet.Fehler!;
        }
        var manuell = w.Manuell.Select(b => b with { Einheit = Einheiten.Finde(b.Einheit)?.Kennung ?? b.Einheit?.Trim().ToUpperInvariant() ?? "" }).ToList();
        var umrechnungManuell = new Artikelumrechnung(basis.Kennung, manuell);
        foreach (var f in Umrechner.Pruefe(umrechnungManuell, zaehleinheitBekannt))
        {
            fehler[f.Bruecke is { } i ? $"einheiten[{i}]" : "basiseinheit"] = f.Meldung;
        }
        // Manuelle Brücken übersteuern berechnete derselben Dimension bzw. Zähleinheit.
        var zusatz = (berechnet.Ok ? berechnet.Wert : []).Where(b => !manuell.Any(m => GleicherPlatz(m.Einheit, b.Einheit))).ToList();
        var umrechnung = new Artikelumrechnung(basis.Kennung, [.. manuell, .. zusatz]);

        Vorschlag(fehler, "lagereinheit", "Lagereinheit", w.Lagereinheit, pflicht: true, umrechnung, zaehleinheitBekannt);
        Vorschlag(fehler, "einkaufseinheit", "Einkaufseinheit", w.Einkaufseinheit, pflicht: false, umrechnung, zaehleinheitBekannt);
        Vorschlag(fehler, "verkaufseinheit", "Verkaufseinheit", w.Verkaufseinheit, pflicht: false, umrechnung, zaehleinheitBekannt);

        var bezug = dichte > 0 ? Halbzeuggeometrie.Bezugsmassen(form, w.Masse, dichte) : [];
        return (fehler, new Artikelumrechnungsergebnis(umrechnung, zusatz, bezug, dichte));
    }

    private static bool GleicherPlatz(string a, string b)
    {
        var x = Einheiten.Finde(a);
        var y = Einheiten.Finde(b);
        return x is not null && y is not null ? x.Dimension == y.Dimension : string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static void Vorschlag(Dictionary<string, string> fehler, string feld, string was, string? kennung, bool pflicht, Artikelumrechnung u, Func<string, bool> zaehleinheitBekannt)
    {
        if (string.IsNullOrWhiteSpace(kennung))
        {
            if (pflicht)
            {
                fehler[feld] = $"Die {was} fehlt.";
            }
            return;
        }
        if (!Einheiten.IstFest(kennung) && !zaehleinheitBekannt(kennung.Trim().ToUpperInvariant()))
        {
            fehler[feld] = $"Die Einheit „{kennung}“ gibt es nicht.";
            return;
        }
        var probe = Umrechner.Umrechnen(new Menge(1m, kennung), u.Basiseinheit, u);
        if (!probe.Ok)
        {
            fehler[feld] = $"{was} {Einheiten.Anzeige(kennung)} ist nicht erreichbar: {probe.Fehler}";
        }
    }
}
