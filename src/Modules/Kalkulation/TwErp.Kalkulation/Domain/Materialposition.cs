using System.Globalization;
using System.Text.Json.Serialization;
using TwErp.Kernel.Mengen;

namespace TwErp.Kalkulation.Domain;

/// <summary>Wie eine Materialposition ihren Bedarf bestimmt.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Materialart>))]
public enum Materialart
{
    /// <summary>Zuschnitt oder Abschnitt aus Platte, Blech, Stange oder Rohr; enthält ein oder mehrere Teile.</summary>
    Zuschnitt,

    /// <summary>Feste Menge je Teil: Kaufteil, Schrauben, Granulat.</summary>
    Menge,
}

/// <summary>Woher der Preis einer Materialposition stammt (B6).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Preisherkunft>))]
public enum Preisherkunft
{
    Manuell,

    /// <summary>Richtpreis des Werkstoffs am <see cref="Materialposition.Preisstand"/> (KA13, bis zur Übernahme in VK16).</summary>
    Richtpreis,

    /// <summary>Materialpreis aus dem Modul Preise (VK16), gültig ab <see cref="Materialposition.Preisstand"/>.</summary>
    Materialpreis,
}

/// <summary>
/// Strukturierte Materialposition (Konzept Plattenbearbeitung 7). Alle Werte sind der „Stand von damals“ (B7): eine Änderung an
/// Artikel, Werkstoff oder Materialpreis ändert sie nicht. Preis und Gewicht gelten immer für die Ausgangsdicke; die
/// Endstärke wirkt nur auf Abtrag und Liefergewicht.
/// </summary>
/// <param name="Artikel">Einsatzmaterial aus dem Artikelstamm (Platte, Stange, Kaufteil) oder null.</param>
/// <param name="Werkstoff">Werkstoffnummer; ohne Artikel die einzige Angabe zum Material.</param>
/// <param name="Form">Halbzeugform des Moduls Material (Platte, StangeRund …), nur beim Zuschnitt.</param>
/// <param name="Mass1">Platte, Blech: Ausgangsdicke; Rundstange: Ø; sonst laut Form, in mm.</param>
/// <param name="Laenge">Länge des Zuschnitts bzw. Abschnitts in mm (mit Sägefuge, wenn sie bezahlt wird).</param>
/// <param name="Breite">Breite des Zuschnitts in mm (Platte, Blech).</param>
/// <param name="Endstaerke">Dicke nach dem Hobeln in mm; null = Ausgangsdicke.</param>
/// <param name="TeileJeZuschnitt">Fertige Teile aus einem Zuschnitt; je Los wird auf ganze Zuschnitte aufgerundet.</param>
/// <param name="MengeJeTeil">Bei <see cref="Materialart.Menge"/>: Bedarf je Teil in <paramref name="Einheit"/>.</param>
/// <param name="VerschnittProzent">Zuschlag auf den Einsatz.</param>
/// <param name="Einheit">Preis je dieser Einheit; beim Zuschnitt KG, STK (je Zuschnitt), M oder M2.</param>
/// <param name="PreisEuro">Preis je <paramref name="Einheit"/>; null = noch offen.</param>
/// <param name="Beigestellt">Material kommt vom Kunden: kein Preis, Menge und Gewicht bleiben sichtbar.</param>
/// <param name="KgJeZuschnitt">Gewicht des Zuschnitts in Ausgangsdicke; rechnet das Modul Material (F9), sonst von Hand.</param>
/// <param name="Gewichtsweg">Rechenweg dazu.</param>
/// <param name="Preisnachweis">Welcher Eintrag den Preis lieferte, ohne Betrag; null bei Preis von Hand.</param>
/// <param name="Preisstichtag">Tag, für den der Preis galt.</param>
/// <param name="Verschnittnachweis">Rohmaß und Verschnitt stammen aus dem Verschnittplan (KA31), mit Tag und Format; null = von Hand. Rechnet nicht mit.</param>
/// <param name="Verschnittmenge">Teile je Los, für die der Plan galt; weicht die Menge später ab, sagt es die Oberfläche.</param>
public sealed record Materialposition(
    string Bezeichnung,
    Materialart Art = Materialart.Zuschnitt,
    string? Artikel = null,
    string? Werkstoff = null,
    string? Form = null,
    decimal? Mass1 = null,
    decimal? Mass2 = null,
    decimal? Mass3 = null,
    decimal? Laenge = null,
    decimal? Breite = null,
    decimal? Endstaerke = null,
    decimal? DichteGcm3 = null,
    int TeileJeZuschnitt = 1,
    decimal MengeJeTeil = 1m,
    decimal VerschnittProzent = 0m,
    string Einheit = "KG",
    decimal? PreisEuro = null,
    Preisherkunft Preisherkunft = Preisherkunft.Manuell,
    DateOnly? Preisstand = null,
    bool Beigestellt = false,
    decimal? KgJeZuschnitt = null,
    string? Gewichtsweg = null,
    string? Preisnachweis = null,
    DateOnly? Preisstichtag = null,
    string? Verschnittnachweis = null,
    int? Verschnittmenge = null)
{
    public const int VerschnittnachweisMaxLaenge = 200;

    /// <summary>Maße, Teile je Zuschnitt oder Material haben sich geändert: Der Verschnittplan gilt nicht mehr, sein Prozentsatz bleibt als Wert von Hand.</summary>
    public Materialposition OhneVerschnittplan() => this with { Verschnittnachweis = null, Verschnittmenge = null };

    /// <summary>Platte oder Blech: nur sie haben Ausgangsdicke und Endstärke.</summary>
    [JsonIgnore]
    public bool IstFlach => Form is "Platte" or "Blech";
}

/// <summary>Bedarf und Kosten einer Materialposition für eine Staffelmenge, ungerundet.</summary>
/// <param name="Zuschnitte">Ganze Zuschnitte über alle Lose; null bei fester Menge je Teil.</param>
/// <param name="FreiePlaetze">Plätze im letzten Zuschnitt jedes Loses, die leer bleiben.</param>
/// <param name="Einsatz">Bedarf in <paramref name="Einheit"/> einschließlich Verschnitt.</param>
/// <param name="EinsatzKg">Einsatzgewicht einschließlich Verschnitt; null, wenn unbekannt.</param>
/// <param name="AbtragMm">Hobeln: Ausgangsdicke − Endstärke, beidseitig verteilt; null ohne Hobeln.</param>
/// <param name="SpaeneKg">Hobelspäne über alle Zuschnitte.</param>
/// <param name="KostenJeLos">Kosten der Staffelmenge (sensibel).</param>
/// <param name="KostenJeStueck">KostenJeLos / m (sensibel).</param>
/// <param name="Kostenweg">Rechenweg mit Preis (sensibel).</param>
public sealed record Materialbedarf(
    string Bezeichnung,
    int? Zuschnitte,
    int? FreiePlaetze,
    decimal Einsatz,
    string Einheit,
    decimal? EinsatzKg,
    decimal? AbtragMm,
    decimal? SpaeneKg,
    decimal KostenJeLos,
    decimal KostenJeStueck,
    string Kostenweg);

/// <summary>Rechenregeln der Materialposition: ganze Zuschnitte je Los, Preis nach Ausgangsdicke, Abtrag beim Hobeln.</summary>
public static class Materialrechnung
{
    /// <summary>Ab diesem Abtrag lohnt meist Pressen statt Hobeln (Annahme; pflegbar mit der Technologie Hobeln). Nur ein Hinweis.</summary>
    public const decimal HinweisAbtragMm = 10m;

    public const int TeileJeZuschnittMax = 10_000;

    public const decimal MassMaxMm = 100_000m;

    /// <summary>Preiseinheiten eines Zuschnitts.</summary>
    public static IReadOnlyList<string> Zuschnitteinheiten { get; } = ["KG", "STK", "M", "M2"];

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Ganze Zuschnitte für <paramref name="teile"/> Teile: ⌈Teile / Teile je Zuschnitt⌉.</summary>
    public static int Zuschnitte(int teile, int teileJeZuschnitt) => (teile / teileJeZuschnitt) + (teile % teileJeZuschnitt == 0 ? 0 : 1);

    /// <summary>Teile je Zuschnitt der führenden Position (erster Zuschnitt), auf den sich Zeiten „je Zuschnitt“ beziehen; null ohne Zuschnitt.</summary>
    public static int? TeileJeZuschnitt(IEnumerable<Materialposition>? positionen) =>
        positionen?.FirstOrDefault(p => p.Art == Materialart.Zuschnitt)?.TeileJeZuschnitt;

    /// <summary>Einwand gegen eine Position oder null; <paramref name="nummer"/> ab 1.</summary>
    public static string? Pruefe(Materialposition p, int nummer)
    {
        ArgumentNullException.ThrowIfNull(p);
        var wer = $"Materialposition {nummer}";
        if (string.IsNullOrWhiteSpace(p.Bezeichnung))
        {
            return $"{wer}: Die Bezeichnung fehlt.";
        }
        if (p.PreisEuro is null && !p.Beigestellt)
        {
            return $"{wer}: Der Preis fehlt.";
        }
        if (p.PreisEuro is < 0 or > Rechenkern.Grenzen.Betrag)
        {
            return $"{wer}: Der Preis muss zwischen 0 und {Rechenkern.Grenzen.Betrag.ToString("N0", De)} € liegen.";
        }
        if (p.VerschnittProzent is < 0 or > Rechenkern.Grenzen.Prozent)
        {
            return $"{wer}: Der Verschnitt muss zwischen 0 und {Rechenkern.Grenzen.Prozent.ToString("N0", De)} % liegen.";
        }
        if (p.KgJeZuschnitt is < 0 or > Rechenkern.Grenzen.GewichtOderFlaeche)
        {
            return $"{wer}: Das Gewicht des Zuschnitts ist unplausibel.";
        }
        if (p.Art == Materialart.Menge)
        {
            return p.MengeJeTeil is <= 0 or > Rechenkern.Grenzen.GewichtOderFlaeche ? $"{wer}: Die Menge je Teil muss größer 0 sein."
                : !Einheiten.IstFest(p.Einheit) ? $"{wer}: Die Einheit „{p.Einheit}“ ist unbekannt."
                : null;
        }
        if (p.TeileJeZuschnitt is < 1 or > TeileJeZuschnittMax)
        {
            return $"{wer}: Teile je Zuschnitt müssen zwischen 1 und {TeileJeZuschnittMax.ToString("N0", De)} liegen.";
        }
        if (new[] { p.Mass1, p.Mass2, p.Mass3, p.Laenge, p.Breite, p.Endstaerke }.Any(m => m is <= 0 or > MassMaxMm))
        {
            return $"{wer}: Maße müssen größer 0 und höchstens {MassMaxMm.ToString("N0", De)} mm sein.";
        }
        if (p.Endstaerke is { } end)
        {
            if (!p.IstFlach || p.Mass1 is not { } dicke)
            {
                return $"{wer}: Eine Endstärke gibt es nur bei Platte und Blech mit Ausgangsdicke.";
            }
            if (end > dicke)
            {
                return $"{wer}: Die Endstärke {Zahl(end)} mm ist größer als die Ausgangsdicke {Zahl(dicke)} mm.";
            }
        }
        return p.Einheit switch
        {
            "KG" when p.KgJeZuschnitt is not > 0 => $"{wer}: Für einen Preis je kg fehlt das Gewicht des Zuschnitts (Maße und Dichte).",
            "M" when p.Laenge is null => $"{wer}: Für einen Preis je m fehlt die Länge des Zuschnitts.",
            "M2" when p.Laenge is null || p.Breite is null => $"{wer}: Für einen Preis je m² fehlen Länge und Breite des Zuschnitts.",
            "KG" or "STK" or "M" or "M2" => null,
            _ => $"{wer}: Der Preis eines Zuschnitts gilt je kg, Stk, m oder m².",
        };
    }

    /// <summary>Bedarf und Kosten für die Fertigungsmengen <paramref name="nF"/> der Lose; je Los wird für sich aufgerundet.</summary>
    /// <param name="menge">Verkaufte Stück m (für die Kosten je Stück).</param>
    public static Materialbedarf Berechne(Materialposition p, IReadOnlyList<int> nF, int menge)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(nF);
        var faktor = 1m + (p.VerschnittProzent / 100m);
        var preis = p.Beigestellt ? 0m : p.PreisEuro ?? 0m;
        var teile = nF.Sum();
        var verschnitt = p.VerschnittProzent == 0m ? "" : $" × {Zahl(faktor)}";
        var anzeige = Einheiten.Anzeige(p.Einheit);
        var preisweg = p.Beigestellt ? " (beigestellt)" : $" × {Eur(preis)}/{anzeige}";

        if (p.Art == Materialart.Menge)
        {
            var einsatz = teile * p.MengeJeTeil * faktor;
            var kosten = Kosten(einsatz);
            var kg = Umrechner.Umrechnen(new Menge(einsatz, p.Einheit), "KG");
            return new(p.Bezeichnung, null, null, einsatz, p.Einheit, kg.Ok ? kg.Wert.Wert : null, null, null, kosten, kosten / menge,
                $"{Ganz(teile)} Stk × {Zahl(p.MengeJeTeil)} {anzeige}{verschnitt}{preisweg}");
        }

        var zuschnitte = nF.Sum(n => Zuschnitte(n, p.TeileJeZuschnitt));
        var jeZuschnitt = p.Einheit switch
        {
            "STK" => 1m,
            "M" => p.Laenge!.Value / 1_000m,
            "M2" => p.Laenge!.Value * p.Breite!.Value / 1_000_000m,
            _ => p.KgJeZuschnitt!.Value,
        };
        var bedarf = zuschnitte * jeZuschnitt * faktor;
        var betrag = Kosten(bedarf);
        var einsatzKg = p.KgJeZuschnitt is { } gewicht ? zuschnitte * gewicht * faktor : (decimal?)null;
        var abtrag = p is { Endstaerke: { } end, Mass1: { } dicke } && end < dicke ? dicke - end : (decimal?)null;
        // Späne entstehen nur an den Zuschnitten selbst, nicht am Verschnitt.
        var spaene = abtrag is { } a && p.KgJeZuschnitt is { } kgZ ? zuschnitte * kgZ * a / p.Mass1!.Value : (decimal?)null;
        var teilung = p.TeileJeZuschnitt == 1 ? "" : $" ({string.Join(" + ", nF.Distinct().Count() == 1 && nF.Count > 1 ? [$"{nF.Count} × {Ganz(nF[0])}"] : nF.Select(Ganz))} Stk ÷ {Ganz(p.TeileJeZuschnitt)}, aufgerundet)";
        return new(p.Bezeichnung, zuschnitte, (int)(((long)zuschnitte * p.TeileJeZuschnitt) - teile), bedarf, p.Einheit, einsatzKg, abtrag, spaene, betrag, betrag / menge,
            $"{Ganz(zuschnitte)} {(zuschnitte == 1 ? "Zuschnitt" : "Zuschnitte")}{teilung}{(p.Einheit == "STK" ? "" : $" × {Zahl(jeZuschnitt)} {anzeige}")}{verschnitt}{preisweg}");

        decimal Kosten(decimal einsatz)
        {
            var e = new Preis(preis, 1m, p.Einheit).Je(new Menge(einsatz, p.Einheit));
            return e.Ok ? e.Wert : throw new ArgumentException(e.Fehler);
        }
    }

    private static string Zahl(decimal wert) => wert.ToString("#,##0.######", De);

    private static string Eur(decimal betrag) => betrag.ToString("#,##0.00##", De) + "\u00a0€";

    private static string Ganz(int menge) => menge.ToString("N0", De);
}
