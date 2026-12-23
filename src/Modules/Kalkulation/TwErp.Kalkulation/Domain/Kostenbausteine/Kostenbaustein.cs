using System.Globalization;
using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Domain.Kostenbausteine;

/// <summary>Eingaben eines Kostenbausteins, wie sie am Arbeitsgang stehen.</summary>
/// <param name="Typ">Schlüssel des Bausteins (<see cref="IKostenbaustein.Typ"/>).</param>
/// <param name="Werte">Eingaben nach Name; null oder fehlend = Vorgabe des Bausteins.</param>
public sealed record Bausteineingabe(string Typ, IReadOnlyDictionary<string, decimal?> Werte);

/// <summary>Was ein Kostenbaustein für den Arbeitsgang vorschlägt; übernommen wird es auf Knopfdruck.</summary>
/// <param name="TrMin">Rüstzeit je Los.</param>
/// <param name="TeMin">Stückzeit je Teil, auf 0,0001 min.</param>
/// <param name="VerbrauchJeStueckEuro">Verbrauchsmaterial je Teil.</param>
/// <param name="Kostenweg">Rechenweg; nennt Preise.</param>
/// <param name="Rechenbar">Ohne Fehler: Die Werte dürfen übernommen werden.</param>
public sealed record Bausteinergebnis(decimal TrMin, decimal TeMin, decimal VerbrauchJeStueckEuro, IReadOnlyList<string> Kostenweg, IReadOnlyList<Meldung> Meldungen, bool Rechenbar);

/// <summary>Beschreibung für die Oberfläche; sie zeichnet die Maske daraus.</summary>
public sealed record Kostenbausteininfo(string Typ, string Bezeichnung, IReadOnlyList<Parameterdefinition> Parameter);

/// <summary>
/// Erweiterungspunkt: rechnet aus wenigen Eingaben Zeiten und Verbrauch eines eigenen Arbeitsgangs (Konzept Kalkulation-Ausbau 3.8). Anders als die
/// Detailkalkulation kennt er keine Elemente, anders als eine Arbeitsgangfolge (KA14) keine Arbeitsgänge.
/// </summary>
public interface IKostenbaustein
{
    string Typ { get; }

    string Bezeichnung { get; }

    IReadOnlyList<Parameterdefinition> Parameter { get; }

    /// <param name="wert">Geprüfter Wert je Parameter: Eingabe oder Vorgabe; 0 bei einem leeren freiwilligen Feld.</param>
    Bausteinergebnis Berechne(Func<string, decimal> wert);
}

/// <summary>Alle Kostenbausteine, mit gemeinsamer Prüfung der Eingaben.</summary>
public static class Kostenbausteine
{
    public static IReadOnlyList<IKostenbaustein> Alle { get; } = [new Pulverbeschichtung()];

    public static IReadOnlyList<Kostenbausteininfo> Beschreibungen { get; } = [.. Alle.Select(b => new Kostenbausteininfo(b.Typ, b.Bezeichnung, b.Parameter))];

    public static IKostenbaustein? Finde(string? typ) => Alle.FirstOrDefault(b => b.Typ == typ);

    /// <summary>Formfehler, die sich nicht speichern lassen, oder null; fehlende Werte sind keiner.</summary>
    public static string? PruefeFormal(Bausteineingabe? eingabe)
    {
        if (eingabe is null)
        {
            return null;
        }
        return Finde(eingabe.Typ) is not { } b ? $"Den Kostenbaustein „{eingabe.Typ}“ gibt es nicht."
            : eingabe.Werte is null ? $"{b.Bezeichnung}: Die Werte fehlen."
            : eingabe.Werte.Keys.FirstOrDefault(k => b.Parameter.All(p => p.Name != k)) is { } fremd ? $"{b.Bezeichnung}: Das Feld „{fremd}“ gibt es nicht."
            : Fehler(b, eingabe.Werte).FirstOrDefault(m => eingabe.Werte.GetValueOrDefault(m.Parameter!) is not null)?.Text;
    }

    public static Bausteinergebnis Berechne(Bausteineingabe eingabe)
    {
        ArgumentNullException.ThrowIfNull(eingabe);
        if (Finde(eingabe.Typ) is not { } b)
        {
            throw new ArgumentException($"Den Kostenbaustein „{eingabe.Typ}“ gibt es nicht.");
        }
        var werte = eingabe.Werte ?? new Dictionary<string, decimal?>();
        var fehler = Fehler(b, werte);
        return fehler.Count > 0
            ? new(0m, 0m, 0m, [], fehler, false)
            : b.Berechne(name => werte.GetValueOrDefault(name) ?? b.Parameter.First(p => p.Name == name).Standard ?? 0m);
    }

    private static List<Meldung> Fehler(IKostenbaustein b, IReadOnlyDictionary<string, decimal?> werte)
    {
        List<Meldung> fehler = [];
        foreach (var p in b.Parameter)
        {
            var text = (werte.GetValueOrDefault(p.Name) ?? p.Standard) switch
            {
                null => p.Optional ? null : $"{p.Bezeichnung} fehlt.",
                { } w when w < p.Min || w > p.Max => $"{p.Bezeichnung}: {Zahl(p.Min!.Value)} bis {Zahl(p.Max!.Value)}{(p.Einheit is null ? "" : " " + p.Einheit)}.",
                { } w when p.Typ == Parametertyp.Ganzzahl && w != decimal.Truncate(w) => $"{p.Bezeichnung}: nur ganze Zahlen.",
                _ => null,
            };
            if (text is not null)
            {
                fehler.Add(new(Schwere.Fehler, text, Parameter: p.Name));
            }
        }
        return fehler;
    }

    internal static string Zahl(decimal wert) => wert.ToString("#,##0.######", CultureInfo.GetCultureInfo("de-DE"));
}

/// <summary>
/// Pulverbeschichten im Haus als Schnellweg: Pulver je Teil = Fläche × Schichtdicke × Dichte / 1000 / Wirkungsgrad, te = Takt / Teile je Gehänge,
/// tr = Farbwechsel. Beispiel 0,12 m² × 80 µm × 1,5 g/cm³ / 1000 / 0,60 = 0,024 kg.
/// </summary>
public sealed class Pulverbeschichtung : IKostenbaustein
{
    public const string Schluessel = "pulverbeschichtung";

    /// <summary>Parameter mit der Oberfläche; die Maske füllt ihn aus dem Kopf der Kalkulation.</summary>
    public const string Oberflaeche = "oberflaecheM2";

    public string Typ => Schluessel;

    public string Bezeichnung => "Pulverbeschichtung";

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        new(Oberflaeche, "Oberfläche je Teil", "m²", Min: 0.0001m, Max: 1_000m, Hinweis: "aus dem Kopf der Kalkulation", Gruppe: "Pulver"),
        new("schichtdickeUm", "Schichtdicke", "µm", Standard: 80m, Min: 1m, Max: 1_000m, Hinweis: "Richtwert 80", Gruppe: "Pulver"),
        new("dichteGcm3", "Pulverdichte", "g/cm³", Standard: 1.5m, Min: 0.1m, Max: 10m, Hinweis: "Richtwert 1,5", Gruppe: "Pulver"),
        new("wirkungsgradProzent", "Auftragswirkungsgrad", "%", Standard: 60m, Min: 1m, Max: 100m, Hinweis: "Richtwert 60, mit Rückgewinnung höher", Gruppe: "Pulver"),
        // Der Name steht in den Feldrechten: Preise sieht nur, wer Kosten sehen darf.
        new("preisEuro", "Pulverpreis", "€/kg", Min: 0m, Max: 100_000m, Gruppe: "Pulver"),
        new("taktMin", "Takt je Gehänge", "min", Min: 0m, Max: 10_000m, Gruppe: "Zeiten"),
        new("teileJeGehaenge", "Teile je Gehänge", "Stk", Parametertyp.Ganzzahl, Standard: 1m, Min: 1m, Max: 100_000m, Gruppe: "Zeiten"),
        new("farbwechselMin", "Farbwechsel je Los", "min", Standard: 0m, Min: 0m, Max: 10_000m, Gruppe: "Zeiten"),
        new("farbeLaeuftDurch", "Farbe läuft durch", null, Parametertyp.Schalter, Standard: 0m, Min: 0m, Max: 1m, Hinweis: "kein Farbwechsel", Gruppe: "Zeiten"),
    ];

    /// <summary>Pulver je Teil in kg.</summary>
    public static decimal PulverKg(decimal flaecheM2, decimal schichtdickeUm, decimal dichteGcm3, decimal wirkungsgradProzent) =>
        flaecheM2 * schichtdickeUm * dichteGcm3 / 10m / wirkungsgradProzent;

    public Bausteinergebnis Berechne(Func<string, decimal> wert)
    {
        ArgumentNullException.ThrowIfNull(wert);
        var (flaeche, dicke, dichte, wirkung, preis) = (wert(Oberflaeche), wert("schichtdickeUm"), wert("dichteGcm3"), wert("wirkungsgradProzent"), wert("preisEuro"));
        var (takt, teile, wechsel, durch) = (wert("taktMin"), wert("teileJeGehaenge"), wert("farbwechselMin"), wert("farbeLaeuftDurch") == 1m);
        var kg = PulverKg(flaeche, dicke, dichte, wirkung);
        var verbrauch = Math.Round(kg * preis, 6, MidpointRounding.AwayFromZero);
        var te = Math.Round(takt / teile, 4, MidpointRounding.AwayFromZero);
        var tr = durch ? 0m : wechsel;
        List<Meldung> meldungen = [];
        if (takt == 0m)
        {
            meldungen.Add(new(Schwere.Warnung, "Ohne Takt kostet das Beschichten keine Zeit.", Parameter: "taktMin"));
        }
        if (!durch && wechsel == 0m)
        {
            meldungen.Add(new(Schwere.Warnung, "Farbwechsel fehlt; läuft die Farbe durch, das ankreuzen.", Parameter: "farbwechselMin"));
        }
        return new(tr, te, verbrauch,
        [
            $"Pulver je Teil = {Z(flaeche)} m² × {Z(dicke)} µm × {Z(dichte)} g/cm³ / 1.000 / {Z(wirkung / 100m)} = {Z(kg)} kg",
            $"Verbrauch = {Z(kg)} kg × {Z(preis)} €/kg = {Z(verbrauch)} € je Teil",
            $"te = {Z(takt)} min / {Z(teile)} Stk = {Z(te)} min",
            durch ? "tr = 0 min, die Farbe läuft durch" : $"tr = Farbwechsel {Z(tr)} min je Los",
        ], meldungen, true);
    }

    private static string Z(decimal wert) => Kostenbausteine.Zahl(wert);
}
