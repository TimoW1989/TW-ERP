using System.Globalization;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Stufe einer Charge; alle Stufen sind Knoten derselben Tabelle (Konzept Kern-Datenmodell 4.1).</summary>
public enum Chargenstufe
{
    Zukauf,
    Mischung,
    Mahlgut,
    Pressung,
    Platte,
    Zuschnitt,
    Reststueck,
    Fertigungslos,
}

/// <summary>Frei oder gesperrt; eine Sperre vererbt sich nicht, die Verfolgung zeigt gesperrte Vorfahren.</summary>
public enum Chargenstatus
{
    Frei,
    Gesperrt,
}

/// <summary>Bezug Eltern → Kind: Komponente geht ein (Einsatz) oder Kind ist Teilmenge derselben Ware (Teilung).</summary>
public enum Bezugsart
{
    Einsatz,
    Teilung,
}

/// <summary>Zeugnisart nach EN 10204 (2.1, 2.2, 3.1, 3.2) bzw. Konformitätserklärung (Lebensmittelkontakt).</summary>
public enum Zeugnisart
{
    W21,
    W22,
    A31,
    A32,
    Konformitaet,
}

/// <summary>Herkunft zum Lesen: Zugang (Zukauf), Mahlgut (auch direkt zurückgeführter Anguss) oder Produktion.</summary>
public enum Chargenherkunft
{
    Zugang,
    Produktion,
    Mahlgut,
}

/// <summary>Kennzeichen und Bezeichnungen der Chargen.</summary>
public static class Chargentexte
{
    public static Chargenherkunft Herkunft(Chargenstufe stufe) => stufe switch
    {
        Chargenstufe.Zukauf => Chargenherkunft.Zugang,
        Chargenstufe.Mahlgut => Chargenherkunft.Mahlgut,
        _ => Chargenherkunft.Produktion,
    };

    public static string Stufe(Chargenstufe stufe) => stufe == Chargenstufe.Reststueck ? "Reststück" : stufe.ToString();

    public static string Zeugnis(Zeugnisart art) => art switch
    {
        Zeugnisart.W21 => "2.1 Werksbescheinigung",
        Zeugnisart.W22 => "2.2 Werkszeugnis",
        Zeugnisart.A31 => "3.1 Abnahmeprüfzeugnis",
        Zeugnisart.A32 => "3.2 Abnahmeprüfzeugnis",
        _ => "Konformitätserklärung",
    };

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Zahl zum Lesen mit höchstens <paramref name="stellen"/> Nachkommastellen (deutsch, ohne Tausenderpunkte).</summary>
    public static string Z(decimal wert, int stellen = 4) => Math.Round(wert, stellen, MidpointRounding.AwayFromZero).ToString("0.##########", De);
}

/// <summary>Eltern-Charge in der Anteilsrechnung: Bezugsmasse und ihr (gespeicherter) Anteil.</summary>
public sealed record Elternanteil(string Charge, Chargenstufe Stufe, decimal MasseKg, decimal AnteilProzent);

/// <summary>Zeile des Rechenwegs: Masse × Anteil = Rezyklat in kg.</summary>
public sealed record Rezyklatzeile(string Charge, string Stufe, decimal MasseKg, decimal AnteilProzent, decimal RezyklatKg);

/// <summary>Rechenweg des Rezyklatanteils (B5): Art (Gewichtet, Mahlgut, Eingabe, Kennzeichen, Neuware), Zeilen, Summen, Ergebnis, Klartext.</summary>
public sealed record Rezyklatweg(string Art, IReadOnlyList<Rezyklatzeile> Zeilen, decimal SummeMasseKg, decimal SummeRezyklatKg, decimal AnteilProzent, string Text);

/// <summary>
/// Rezyklatanteil einer Charge (Konzept 4.2, Festlegung 1): massengewichtet Σ(mᵢ · aᵢ) ÷ Σ mᵢ über die Eltern-Bezüge;
/// Mahlgut und direkt zurückgeführter Anguss zählen immer als 100 %, auch aus Neuware; ohne Eltern gilt die Eingabe
/// (Zugang), sonst das Kennzeichen des Artikels (Rezyklat 100 %, Neuware 0 %). Ein Neuware-Artikel nimmt keine
/// Charge mit Anteil &gt; 0 an. Rein, ungerundet, ohne double.
/// </summary>
public static class Rezyklatrechnung
{
    public static Ergebnis<Rezyklatweg> Rechne(Chargenstufe stufe, Rezyklatart artikel, IReadOnlyList<Elternanteil> eltern, decimal? eingabe)
    {
        ArgumentNullException.ThrowIfNull(eltern);
        var mahlgut = stufe == Chargenstufe.Mahlgut || artikel == Rezyklatart.Mahlgut;
        if (eingabe is { } e)
        {
            if (mahlgut)
            {
                return Ergebnis.Schlecht<Rezyklatweg>("Mahlgut zählt immer als 100 % Regenerat; das Feld leer lassen.");
            }
            if (eltern.Count > 0)
            {
                return Ergebnis.Schlecht<Rezyklatweg>("Der Regeneratanteil wird aus den Eltern-Chargen berechnet; das Feld leer lassen.");
            }
            if (e is < 0m or > 100m)
            {
                return Ergebnis.Schlecht<Rezyklatweg>("Der Regeneratanteil muss zwischen 0 und 100 % liegen.");
            }
        }
        if (eltern.Any(x => x.MasseKg <= 0m))
        {
            return Ergebnis.Schlecht<Rezyklatweg>("Jede Eltern-Charge braucht eine Bezugsmasse größer als 0 kg.");
        }
        if (eltern.Any(x => x.AnteilProzent is < 0m or > 100m))
        {
            return Ergebnis.Schlecht<Rezyklatweg>("Der Anteil einer Eltern-Charge liegt außerhalb von 0 bis 100 %.");
        }

        var zeilen = eltern.Select(x => new Rezyklatzeile(x.Charge, Chargentexte.Stufe(x.Stufe), x.MasseKg, x.AnteilProzent, x.MasseKg * x.AnteilProzent / 100m)).ToList();
        var summe = zeilen.Sum(z => z.MasseKg);
        var rezyklat = zeilen.Sum(z => z.RezyklatKg);
        Rezyklatweg weg;
        if (mahlgut)
        {
            weg = new("Mahlgut", zeilen, summe, summe, 100m,
                "Mahlgut und direkt zurückgeführter Anguss zählen immer als 100 % Regenerat, auch wenn die Eltern Neuware waren.");
        }
        else if (eltern.Count == 0)
        {
            weg = eingabe is { } wert
                ? new("Eingabe", [], 0m, 0m, wert, $"Zugang ohne Eltern-Charge: Anteil laut Eingabe {Chargentexte.Z(wert)} %.")
                : artikel == Rezyklatart.Rezyklat
                    ? new("Kennzeichen", [], 0m, 0m, 100m, "Artikel mit Kennzeichen Regenerat ohne Angabe des Anteils: 100 % angenommen.")
                    : new("Neuware", [], 0m, 0m, 0m, "Neuware ohne Eltern-Charge: 0 % Regenerat.");
        }
        else
        {
            // Gewichtetes Mittel liegt mathematisch zwischen Minimum und Maximum der Eltern; die Klammer hält das auch
            // bei der letzten Dezimalstelle (gleiche Eltern ⇒ exakt derselbe Anteil, Teilung erhält den Anteil).
            var anteil = Math.Clamp(rezyklat * 100m / summe, eltern.Min(x => x.AnteilProzent), eltern.Max(x => x.AnteilProzent));
            var glieder = string.Join(" + ", zeilen.Select(z => $"{Chargentexte.Z(z.MasseKg)} kg × {Chargentexte.Z(z.AnteilProzent)} %"));
            weg = new("Gewichtet", zeilen, summe, rezyklat, anteil,
                $"Σ(m · a) ÷ Σ m = ({glieder}) ÷ {Chargentexte.Z(summe)} kg = {Chargentexte.Z(rezyklat)} kg Regenerat ÷ {Chargentexte.Z(summe)} kg = {Chargentexte.Z(anteil)} %");
        }
        if (artikel == Rezyklatart.Neuware && weg.AnteilProzent > 0m)
        {
            var quellen = zeilen.Where(z => z.AnteilProzent > 0m).Select(z => z.Charge).ToList();
            return Ergebnis.Schlecht<Rezyklatweg>(
                $"Der Artikel ist Neuware (Sorte REIN) und nimmt keine Charge mit Regenerat an: {Chargentexte.Z(weg.AnteilProzent)} %"
                + (quellen.Count > 0 ? $" aus {string.Join(", ", quellen)}." : "."));
        }
        return Ergebnis.Gut(weg);
    }
}

/// <summary>Knoten für die Rezyklatprüfung: Charge oder Vorfahre mit Stufe, Kennzeichen des Artikels und gespeichertem Anteil.</summary>
public sealed record Rezyklatknoten(string Charge, Chargenstufe Stufe, Rezyklatart Artikel, decimal AnteilProzent, bool HatEltern);

/// <summary>
/// Rezyklatsperre (Konzept 3.4): <see cref="Rezyklatvorgabe.KeinRezyklat"/> erlaubt nur Ware mit exakt 0 % und ohne
/// Rezyklat-Kennzeichen an der Charge oder einem Vorfahren (Sorte erkennbar: nur REIN ist Neuware). Ursachen sind die
/// Quellen: Mahlgut, Zugänge mit Anteil &gt; 0 und Artikel mit Kennzeichen Rezyklat ohne Eltern.
/// </summary>
public static class Rezyklatregel
{
    public static Rezyklatbefund PruefeCharge(Abnehmer abnehmer, Rezyklatknoten charge, IReadOnlyList<Rezyklatknoten> vorfahren)
    {
        ArgumentNullException.ThrowIfNull(abnehmer);
        ArgumentNullException.ThrowIfNull(charge);
        ArgumentNullException.ThrowIfNull(vorfahren);
        List<Rezyklatknoten> alle = [charge, .. vorfahren];
        var quellen = alle.Where(Quelle).Select(k => k.Charge).Distinct().ToList();
        var gekennzeichnet = alle.Where(k => k.Artikel != Rezyklatart.Neuware).Select(k => k.Charge).Distinct().ToList();
        var rezyklat = charge.AnteilProzent > 0m || quellen.Count > 0 || gekennzeichnet.Count > 0;
        var ursachen = quellen.Count > 0 ? quellen : gekennzeichnet;
        var anteil = Chargentexte.Z(charge.AnteilProzent, 2);
        if (abnehmer.Vorgabe == Rezyklatvorgabe.Keine)
        {
            return new(true, charge.AnteilProzent, $"Keine Vorgabe für {abnehmer.Bezeichnung}: Charge {charge.Charge} mit {anteil} % Regenerat zulässig.", ursachen);
        }
        if (!rezyklat)
        {
            return new(true, 0m, $"Zulässig für {abnehmer.Bezeichnung}: Charge {charge.Charge} ist Neuware (0 % Regenerat, kein Vorfahre mit Regenerat).", []);
        }
        var aus = ursachen.Where(u => u != charge.Charge).ToList();
        return new(false, charge.AnteilProzent,
            $"Gesperrt für {abnehmer.Bezeichnung} (kein Regenerat): Charge {charge.Charge} enthält {anteil} % Regenerat"
            + (aus.Count > 0 ? $" aus {string.Join(", ", aus)}." : charge.Artikel != Rezyklatart.Neuware ? " (Artikel mit Kennzeichen Regenerat)." : "."),
            ursachen);
    }

    public static Rezyklatbefund PruefeArtikel(Abnehmer abnehmer, string artikel, Rezyklatart kennzeichen)
    {
        ArgumentNullException.ThrowIfNull(abnehmer);
        if (kennzeichen == Rezyklatart.Neuware)
        {
            return new(true, 0m, $"Zulässig für {abnehmer.Bezeichnung}: Artikel {artikel} ist Neuware (REIN) und nimmt nur Chargen mit 0 % Regenerat an.", []);
        }
        var text = kennzeichen == Rezyklatart.Mahlgut ? "Mahlgut (100 % Regenerat)" : "Regenerat";
        return abnehmer.Vorgabe == Rezyklatvorgabe.Keine
            ? new(true, 100m, $"Keine Vorgabe für {abnehmer.Bezeichnung}: Artikel {artikel} ({text}) zulässig.", [artikel])
            : new(false, 100m, $"Gesperrt für {abnehmer.Bezeichnung} (kein Regenerat): Artikel {artikel} trägt das Kennzeichen {text}.", [artikel]);
    }

    private static bool Quelle(Rezyklatknoten k) =>
        k.Stufe == Chargenstufe.Mahlgut || k.Artikel == Rezyklatart.Mahlgut || (!k.HatEltern && (k.AnteilProzent > 0m || k.Artikel == Rezyklatart.Rezyklat));
}

/// <summary>Masse einer Charge mit Herkunft (Berechnet aus Maß und Dichte, Umrechnung des Artikels, Eingegeben) und Rechenweg.</summary>
public sealed record Chargenmasse(decimal MasseKg, string Herkunft, string Rechenweg);

/// <summary>
/// Masse bei Entstehung (Festlegung 2): Platten, Zuschnitte und Reststücke aus L × B × d × ρ, Stangenabschnitte aus kg/m ×
/// Länge, sonst über die Umrechnung des Artikels nach kg; nur wenn nichts davon geht, von Hand (gewogen).
/// </summary>
public static class Chargenmassen
{
    public static Ergebnis<Chargenmasse> Rechne(Halbzeugform form, Masse artikelmasse, decimal dichte, Artikelumrechnung umrechnung, Menge menge,
        decimal? laenge, decimal? breite, decimal? dicke, decimal? eingegeben)
    {
        ArgumentNullException.ThrowIfNull(artikelmasse);
        ArgumentNullException.ThrowIfNull(umrechnung);
        if (menge.Wert <= 0m)
        {
            return Ergebnis.Schlecht<Chargenmasse>("Die Menge muss größer als 0 sein.");
        }
        if (laenge is <= 0m || breite is <= 0m || dicke is <= 0m)
        {
            return Ergebnis.Schlecht<Chargenmasse>("Maße müssen größer als 0 mm sein.");
        }
        var berechnet = Berechnet(form, artikelmasse, dichte, umrechnung, menge, laenge, breite, dicke);
        if (berechnet is { } b)
        {
            if (eingegeben is { } x && x != b.MasseKg)
            {
                return Ergebnis.Schlecht<Chargenmasse>($"Die Masse wird aus Maß und Dichte berechnet ({Chargentexte.Z(b.MasseKg)} kg); das Feld leer lassen.");
            }
            return Ergebnis.Gut(b);
        }
        if (eingegeben is > 0m)
        {
            return Ergebnis.Gut(new Chargenmasse(eingegeben.Value, "Eingegeben", $"{Chargentexte.Z(eingegeben.Value)} kg von Hand eingetragen (gewogen), keine Umrechnung nach kg am Artikel."));
        }
        return Ergebnis.Schlecht<Chargenmasse>(
            "Die Masse lässt sich nicht berechnen: Länge und Breite eintragen (Zuschnitt, Reststück), am Artikel eine Umrechnung nach kg pflegen oder die Masse angeben.");
    }

    private static Chargenmasse? Berechnet(Halbzeugform form, Masse m, decimal dichte, Artikelumrechnung umrechnung, Menge menge, decimal? laenge, decimal? breite, decimal? dicke)
    {
        var stueck = Einheiten.Finde(menge.Einheit)?.Kennung == "STK";
        var n = menge.Wert;
        if (stueck && dichte > 0m && form is Halbzeugform.Platte or Halbzeugform.Blech && laenge is { } l && breite is { } b && (dicke ?? m.Mass1) is { } d)
        {
            var kg = Halbzeuggeometrie.KgJeStueck(l, b, d, dichte);
            return new(kg * n, "Berechnet",
                $"{Chargentexte.Z(l)} × {Chargentexte.Z(b)} × {Chargentexte.Z(d)} mm × {Chargentexte.Z(dichte)} g/cm³ ÷ 10⁶ = {Chargentexte.Z(kg)} kg/Stk; "
                + $"{Chargentexte.Z(n)} Stk × {Chargentexte.Z(kg)} kg = {Chargentexte.Z(kg * n)} kg");
        }
        if (stueck && dichte > 0m && laenge is { } la && breite is null
            && Halbzeuggeometrie.Bezugsmassen(form, m, dichte).FirstOrDefault(x => x.Einheit == "M") is { } jeMeter)
        {
            var kg = jeMeter.KgJeEinheit * la / 1_000m;
            return new(kg * n, "Berechnet",
                $"{Chargentexte.Z(jeMeter.KgJeEinheit)} kg/m × {Chargentexte.Z(la)} mm ÷ 1 000 = {Chargentexte.Z(kg)} kg/Stk; "
                + $"{Chargentexte.Z(n)} Stk × {Chargentexte.Z(kg)} kg = {Chargentexte.Z(kg * n)} kg");
        }
        var kgMenge = Umrechner.Umrechnen(menge, "KG", umrechnung);
        if (!kgMenge.Ok)
        {
            return null;
        }
        if (Einheiten.Finde(menge.Einheit)?.Dimension == Dimension.Masse)
        {
            return new(kgMenge.Wert.Wert, "Berechnet", $"{Chargentexte.Z(n)} {Einheiten.Anzeige(menge.Einheit)} = {Chargentexte.Z(kgMenge.Wert.Wert)} kg");
        }
        var eins = Umrechner.Umrechnen(new Menge(1m, menge.Einheit), "KG", umrechnung).Wert.Wert;
        return new(kgMenge.Wert.Wert, "Umrechnung",
            $"{Chargentexte.Z(n)} {Einheiten.Anzeige(menge.Einheit)} × {Chargentexte.Z(eins)} kg/{Einheiten.Anzeige(menge.Einheit)} = {Chargentexte.Z(kgMenge.Wert.Wert)} kg (Umrechnung des Artikels)");
    }

    /// <summary>
    /// Masse der verwendeten Teilmenge einer Eltern-Charge: Masseeinheit direkt, gleiche Einheit wie die Eltern-Charge
    /// anteilig (beachtet deren Maße), sonst über die Umrechnung des Eltern-Artikels; zuletzt die Eingabe.
    /// </summary>
    public static Ergebnis<decimal> Bezug(Menge bezug, Menge eltern, decimal elternMasseKg, Artikelumrechnung elternUmrechnung, decimal? eingegeben)
    {
        ArgumentNullException.ThrowIfNull(elternUmrechnung);
        if (bezug.Wert <= 0m)
        {
            return Ergebnis.Schlecht<decimal>("Die verwendete Menge muss größer als 0 sein.");
        }
        if (eingegeben is { } x)
        {
            return x > 0m ? Ergebnis.Gut(x) : Ergebnis.Schlecht<decimal>("Die Bezugsmasse muss größer als 0 kg sein.");
        }
        if (Einheiten.Finde(bezug.Einheit)?.Dimension == Dimension.Masse)
        {
            return Ergebnis.Gut(Umrechner.Umrechnen(bezug, "KG").Wert.Wert);
        }
        if (string.Equals(Einheiten.Finde(bezug.Einheit)?.Kennung ?? bezug.Einheit, Einheiten.Finde(eltern.Einheit)?.Kennung ?? eltern.Einheit, StringComparison.OrdinalIgnoreCase) && eltern.Wert > 0m)
        {
            return Ergebnis.Gut(elternMasseKg * bezug.Wert / eltern.Wert);
        }
        var kg = Umrechner.Umrechnen(bezug, "KG", elternUmrechnung);
        return kg.Ok
            ? Ergebnis.Gut(kg.Wert.Wert)
            : Ergebnis.Schlecht<decimal>($"Die Menge in {Einheiten.Anzeige(bezug.Einheit)} lässt sich nicht in kg umrechnen; die Bezugsmasse angeben.");
    }
}

/// <summary>Feldregeln für Chargen und Zeugnisse mit deutschen Meldungen; Nummernvorschlag <c>JJ-NNNNNN</c>.</summary>
public static class Chargenregeln
{
    public const int NummerMaxLaenge = 20;
    public const int TextMaxLaenge = 80;
    public const int KurzMaxLaenge = 40;
    public const int DokumentMaxLaenge = 200;
    public const int RechenwegMaxLaenge = 400;

    /// <summary>Nummernkreis der Chargen (Manifest), Format <c>JJ-NNNNNN</c>.</summary>
    public const string Nummernkreis = "material.charge";

    public const string Nummernformat = "{JJ}-{N:6}";

    /// <summary>Höchste Laufnummer des Jahres unter vorhandenen Nummern (Startwert des Kreises); andere Formate zählen nicht.</summary>
    public static long HoechsteLaufnummer(int jahr, IEnumerable<string> vorhandene)
    {
        ArgumentNullException.ThrowIfNull(vorhandene);
        return vorhandene.Select(n => Kernel.Nummern.Nummernformat.Laufnummer(Nummernformat, jahr, n) ?? 0).DefaultIfEmpty(0).Max();
    }

    /// <summary>Nummer: Pflicht, höchstens 20 Zeichen, ohne Leerzeichen und Schrägstrich (steht in Adressen und Etiketten).</summary>
    public static string? NummerFehler(string? nummer)
    {
        if (string.IsNullOrWhiteSpace(nummer))
        {
            return "Die Chargennummer fehlt.";
        }
        var n = nummer.Trim();
        if (n.Length > NummerMaxLaenge)
        {
            return $"Die Chargennummer darf höchstens {NummerMaxLaenge} Zeichen haben.";
        }
        return n.Any(c => char.IsWhiteSpace(c) || c is '/' or '\\' or '?' or '#')
            ? "Die Chargennummer darf keine Leerzeichen und keine Zeichen / \\ ? # enthalten."
            : null;
    }

    /// <summary>
    /// Eigene Maße an der Charge (Konzept Artikelanlage 2.3): Breite und Dicke nur bei Platten und Blechen; Zuschnitt und
    /// Reststück in Stück brauchen auf dem Plattenartikel Länge × Breite, sonst zählte jedes Stück als ganze Platte. Nach dem
    /// Hobeln darf ein Zuschnitt dünner sein als die Nenndicke, nie dicker. Feld → Meldung.
    /// </summary>
    public static Dictionary<string, string> Masspruefung(Halbzeugform form, bool standardzuschnitt, Chargenstufe? stufe, bool inStueck,
        decimal? laenge, decimal? breite, decimal? dicke, decimal? nenndicke)
    {
        var fehler = new Dictionary<string, string>();
        var platte = form is Halbzeugform.Platte or Halbzeugform.Blech;
        var teilstueck = stufe is Chargenstufe.Zuschnitt or Chargenstufe.Reststueck;
        if (!platte)
        {
            if (breite is not null)
            {
                fehler["breiteMm"] = "Eine Breite gibt es nur bei Platten und Blechen.";
            }
            if (dicke is not null)
            {
                fehler["dickeMm"] = "Eine Dicke gibt es nur bei Platten und Blechen.";
            }
            return fehler;
        }
        if (teilstueck && !standardzuschnitt && inStueck && (laenge is null || breite is null))
        {
            fehler[laenge is null ? "laengeMm" : "breiteMm"] = $"{(stufe == Chargenstufe.Zuschnitt ? "Ein Zuschnitt" : "Ein Reststück")} braucht eigene Maße (Länge und Breite); ohne sie zählte die ganze Platte.";
        }
        else if (laenge is null != breite is null)
        {
            fehler[laenge is null ? "laengeMm" : "breiteMm"] = "Maße nur mit Länge und Breite (oder beide leer).";
        }
        if (teilstueck && dicke > nenndicke)
        {
            fehler["dickeMm"] = $"Dicker als die Platte: höchstens {Chargentexte.Z(nenndicke!.Value)} mm.";
        }
        return fehler;
    }

    /// <summary>Freitext höchstens <paramref name="max"/> Zeichen.</summary>
    public static void Text(Dictionary<string, string> fehler, string feld, string was, string? wert, int max, bool pflicht = false) =>
        Werkstoffregeln.Text(fehler, feld, was, wert, max, pflicht);
}
