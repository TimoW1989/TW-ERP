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

/// <summary>
/// Felder eines Artikels zur Prüfung und Umrechnung; <paramref name="Manuell"/> sind die Brücken von Hand. Ohne
/// <paramref name="Nummer"/> vergibt sie das System. <paramref name="Endstaerke"/>: gehobelte Dicke eines Standardzuschnitts,
/// sie bestimmt das Gewicht (die Nenndicke in <paramref name="Masse"/> bleibt die der Platte).
/// </summary>
public sealed record Artikelwerte(
    string? Nummer, string? Bezeichnung, Artikelart? Art, Halbzeugform? Form, Masse Masse, decimal? DichteGcm3, decimal? WerkstoffDichteGcm3,
    string? Basiseinheit, string? Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, IReadOnlyList<Bruecke> Manuell,
    string? Farbe = null, string? Sorte = null, bool Zeichnungsteil = false, string? Zeichnungsnummer = null, string? Zeichnungsindex = null,
    Rezyklatart? Rezyklat = null, decimal? Endstaerke = null, decimal? StueckgewichtKg = null, string? Kunde = null, string? KundenSachnummer = null,
    decimal? DickentoleranzMm = null, string? HerstellerTeilenummer = null, string? Hersteller = null,
    string? Zustand = null, string? Ausfuehrung = null, string? Beschichtung = null, string? Farbton = null, string? Norm = null);

/// <summary>Umrechnung des Artikels: alle Brücken (manuelle zuerst), davon berechnet, und die Bezugsmassen mit Rechenweg.</summary>
public sealed record Artikelumrechnungsergebnis(Artikelumrechnung Umrechnung, IReadOnlyList<Bruecke> Berechnet, IReadOnlyList<Bezugsmasse> Bezug, decimal DichteGcm3);

/// <summary>Regeln des Artikels: Pflichtfelder, Maße, Dichte, Umrechnung als Stern, Vorschlagseinheiten erreichbar.</summary>
public static class Artikelregeln
{
    public const int NummerMaxLaenge = 40;
    public const int BezeichnungMaxLaenge = 120;
    public const int SperrgrundMaxLaenge = 200;
    public const int TextMaxLaenge = 40;
    public const int HerstellerMaxLaenge = 80;
    public const int DublettengrundMaxLaenge = 200;
    public const int ZustandMaxLaenge = 20;
    public const int AusfuehrungMaxLaenge = 60;
    public const int BeschichtungMaxLaenge = 60;
    public const int FarbtonMaxLaenge = 30;
    public const int NormMaxLaenge = 40;

    /// <summary>
    /// Chargenpflicht als Vorschlag: Rohstoffe und Eigenhalbzeuge ja, Halbzeuge und Fertigteile aus Kunststoff ja, aus Metall
    /// nein (nur wenn gefordert); ein Standardzuschnitt folgt seiner Platte (setzt der Aufrufer), alles andere nein.
    /// </summary>
    public static bool ChargenpflichtStandard(Artikelart art, Werkstoffart? werkstoff) => art switch
    {
        Artikelart.Rohstoff or Artikelart.Eigenhalbzeug => true,
        Artikelart.Halbzeug or Artikelart.Standardzuschnitt or Artikelart.Fertigteil => werkstoff == Werkstoffart.Kunststoff,
        _ => false,
    };

    /// <summary>Maße für Gewicht und Umrechnung: beim gehobelten Zuschnitt zählt die Endstärke statt der Nenndicke.</summary>
    public static Masse Rechenmasse(Masse masse, decimal? endstaerke)
    {
        ArgumentNullException.ThrowIfNull(masse);
        return endstaerke is > 0 ? masse with { Mass1 = endstaerke } : masse;
    }

    /// <summary>Formen, deren Gewicht aus Maßen und Dichte folgt (brauchen eine Dichte).</summary>
    public static bool BrauchtDichte(Halbzeugform form) => form is not (Halbzeugform.Profil or Halbzeugform.Granulat or Halbzeugform.Pulver or Halbzeugform.Teil);

    public static (Dictionary<string, string> Fehler, Artikelumrechnungsergebnis? Ergebnis) Pruefe(Artikelwerte w, Func<string, bool> zaehleinheitBekannt)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(zaehleinheitBekannt);
        var fehler = new Dictionary<string, string>();
        Werkstoffregeln.Text(fehler, "nummer", "Die Artikelnummer", w.Nummer, NummerMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "bezeichnung", "Die Bezeichnung", w.Bezeichnung, BezeichnungMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "farbe", "Die Farbe", w.Farbe, TextMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "sorte", "Die Sorte", w.Sorte, TextMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "zeichnungsnummer", "Die Zeichnungsnummer", w.Zeichnungsnummer, TextMaxLaenge, pflicht: w.Zeichnungsteil);
        Werkstoffregeln.Text(fehler, "zeichnungsindex", "Der Zeichnungsindex", w.Zeichnungsindex, Indexregeln.IndexMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "kunde", "Der Kunde", w.Kunde, Vorartikelregeln.KundeMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "kundenSachnummer", "Die Kunden-Sachnummer", w.KundenSachnummer, Vorartikelregeln.SachnummerMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "herstellerTeilenummer", "Die Hersteller-Teilenummer", w.HerstellerTeilenummer, TextMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "hersteller", "Der Hersteller", w.Hersteller, HerstellerMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "zustand", "Der Werkstoffzustand", w.Zustand, ZustandMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "ausfuehrung", "Die Ausführung", w.Ausfuehrung, AusfuehrungMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "beschichtung", "Die Beschichtung", w.Beschichtung, BeschichtungMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "farbton", "Der Farbton", w.Farbton, FarbtonMaxLaenge, pflicht: false);
        Werkstoffregeln.Text(fehler, "norm", "Die Norm", w.Norm, NormMaxLaenge, pflicht: false);
        if (!string.IsNullOrWhiteSpace(w.Zeichnungsnummer) && Vorartikelregeln.Zeichnungsschluessel(w.Zeichnungsnummer) is null)
        {
            fehler["zeichnungsnummer"] = "Die Zeichnungsnummer braucht mindestens einen Buchstaben oder eine Ziffer.";
        }
        if (!string.IsNullOrWhiteSpace(w.Zeichnungsindex) && string.IsNullOrWhiteSpace(w.Zeichnungsnummer))
        {
            fehler["zeichnungsindex"] = "Ein Index braucht die Zeichnungsnummer.";
        }
        if (w.Art is null)
        {
            fehler["art"] = "Die Artikelart fehlt.";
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
        if (w.Endstaerke is { } endstaerke)
        {
            if (endstaerke <= 0)
            {
                fehler["endstaerke"] = "Die Endstärke muss größer als 0 mm sein.";
            }
            else if (w.Masse.Mass1 is { } nenndicke && endstaerke > nenndicke)
            {
                fehler["endstaerke"] = $"Die Endstärke darf nicht über der Dicke der Platte liegen ({Halbzeuggeometrie.Z(nenndicke, 3)} mm).";
            }
        }
        if (w.DickentoleranzMm is { } toleranz && (toleranz <= 0 || toleranz >= (w.Endstaerke ?? w.Masse.Mass1 ?? decimal.MaxValue)))
        {
            fehler["dickentoleranzMm"] = "Die Dickentoleranz muss größer als 0 mm und kleiner als die Dicke sein.";
        }
        var masse = Rechenmasse(w.Masse, w.Endstaerke);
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

        var berechnet = Halbzeuggeometrie.Bruecken(form, masse, dichte, basis.Kennung);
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
        if (w.StueckgewichtKg is { } gewicht && Stueckbruecke(fehler, basis, gewicht, manuell) is { } stueckbruecke)
        {
            manuell.Add(stueckbruecke);
        }
        // Manuelle Brücken übersteuern berechnete derselben Dimension bzw. Zähleinheit.
        var zusatz = (berechnet.Ok ? berechnet.Wert : []).Where(b => !manuell.Any(m => GleicherPlatz(m.Einheit, b.Einheit))).ToList();
        var umrechnung = new Artikelumrechnung(basis.Kennung, [.. manuell, .. zusatz]);

        Vorschlag(fehler, "lagereinheit", "Lagereinheit", w.Lagereinheit, pflicht: true, umrechnung, zaehleinheitBekannt);
        Vorschlag(fehler, "einkaufseinheit", "Einkaufseinheit", w.Einkaufseinheit, pflicht: false, umrechnung, zaehleinheitBekannt);
        Vorschlag(fehler, "verkaufseinheit", "Verkaufseinheit", w.Verkaufseinheit, pflicht: false, umrechnung, zaehleinheitBekannt);

        var bezug = dichte > 0 ? Halbzeuggeometrie.Bezugsmassen(form, masse, dichte) : [];
        return (fehler, new Artikelumrechnungsergebnis(umrechnung, zusatz, bezug, dichte));
    }

    /// <summary>Brücke Stk ↔ kg aus dem Stückgewicht; steht sie schon in den Umrechnungen von Hand, gilt nur eines von beiden.</summary>
    private static Bruecke? Stueckbruecke(Dictionary<string, string> fehler, Einheit basis, decimal gewicht, List<Bruecke> manuell)
    {
        if (gewicht <= 0m || gewicht > 1_000_000m)
        {
            fehler["stueckgewichtKg"] = "Das Stückgewicht muss größer als 0 kg sein.";
            return null;
        }
        if (!Artikelvorlagen.StueckgewichtMoeglich(basis.Kennung))
        {
            fehler["stueckgewichtKg"] = "Ein Stückgewicht gibt es nur mit der Basiseinheit Stk oder kg.";
            return null;
        }
        var bruecke = basis.Kennung == "STK" ? new Bruecke("KG", gewicht, 1m) : new Bruecke("STK", 1m, gewicht);
        if (manuell.Any(m => GleicherPlatz(m.Einheit, bruecke.Einheit)))
        {
            fehler["stueckgewichtKg"] = $"Das Stückgewicht steht auch als Umrechnung {Einheiten.Anzeige(bruecke.Einheit)} von Hand; nur eines von beiden angeben.";
            return null;
        }
        return bruecke;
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
