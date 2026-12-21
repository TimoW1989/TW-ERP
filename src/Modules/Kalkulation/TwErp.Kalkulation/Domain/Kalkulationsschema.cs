using System.Text.Json.Serialization;

namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Kostenarten des Mengengerüsts (Konzept 4.1). Rüsten und Laufen gibt es gesamt oder getrennt nach Maschine, Lohn und
/// Energie; jede elementare Kostenart kommt in genau einer Kostenart-Zeile des Schemas vor (<see cref="Kostenarten.Elementar"/>).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<Kostenart>))]
public enum Kostenart
{
    Material,

    /// <summary>Rüsten gesamt: Maschine + Energie Bereitschaft + Rüstlohn.</summary>
    Ruesten,

    /// <summary>Laufen gesamt: Maschine + Energie Betrieb + Lohn × Bedienanteil.</summary>
    Laufen,
    Verbrauch,
    EinmalkostenUmgelegt,
    Fremdleistung,
    RuestenMaschine,
    RuestenLohn,
    RuestenEnergie,
    LaufenMaschine,
    LaufenLohn,
    LaufenEnergie,
}

/// <summary>Elementare Kostenarten und Zusammenfassungen (Rüsten, Laufen).</summary>
public static class Kostenarten
{
    /// <summary>Die elementaren Kostenarten; jede muss genau einmal in einer Kostenart-Zeile vorkommen.</summary>
    public static IReadOnlyList<Kostenart> Elementar { get; } =
    [
        Kostenart.Material, Kostenart.RuestenMaschine, Kostenart.RuestenLohn, Kostenart.RuestenEnergie,
        Kostenart.LaufenMaschine, Kostenart.LaufenLohn, Kostenart.LaufenEnergie, Kostenart.Verbrauch,
        Kostenart.EinmalkostenUmgelegt, Kostenart.Fremdleistung,
    ];

    /// <summary>Elementare Teile einer Kostenart (Rüsten und Laufen je drei, sonst sie selbst).</summary>
    public static IReadOnlyList<Kostenart> Teile(Kostenart art) => art switch
    {
        Kostenart.Ruesten => [Kostenart.RuestenMaschine, Kostenart.RuestenLohn, Kostenart.RuestenEnergie],
        Kostenart.Laufen => [Kostenart.LaufenMaschine, Kostenart.LaufenLohn, Kostenart.LaufenEnergie],
        _ => [art],
    };

    /// <summary>Anzeigename (Meldungen, Oberfläche).</summary>
    public static string Bezeichnung(Kostenart art) => art switch
    {
        Kostenart.Material => "Material",
        Kostenart.Ruesten => "Rüsten",
        Kostenart.Laufen => "Laufen",
        Kostenart.Verbrauch => "Verbrauchsmaterial",
        Kostenart.EinmalkostenUmgelegt => "Einmalkosten umgelegt",
        Kostenart.Fremdleistung => "Fremdleistung",
        Kostenart.RuestenMaschine => "Rüsten Maschine",
        Kostenart.RuestenLohn => "Rüsten Lohn",
        Kostenart.RuestenEnergie => "Rüsten Energie",
        Kostenart.LaufenMaschine => "Laufen Maschine",
        Kostenart.LaufenLohn => "Laufen Lohn",
        _ => "Laufen Energie",
    };
}

/// <summary>Zeilenarten des Schemas – ein fester Baukasten, kein Formeleditor (Frage 1, entschieden 21.12.2026: Empfehlung (a)).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Zeilentyp>))]
public enum Zeilentyp
{
    /// <summary>Summe der genannten Kostenarten.</summary>
    Kostenart,

    /// <summary>Satz % von der Summe der Basiszeilen.</summary>
    ZuschlagVomHundert,

    /// <summary>Basis / (1 − Satz) − Basis.</summary>
    ZuschlagImHundert,

    /// <summary>Summe der Basiszeilen.</summary>
    Summe,

    /// <summary>Satz % auf separat ausgewiesene Einmalkosten; nicht Teil des Stückpreises.</summary>
    EinmalkostenSeparat,

    /// <summary>Fester Betrag je Stück, je Los oder je Staffelmenge (Verpackung, Prüfprotokoll).</summary>
    Festbetrag,
}

/// <summary>Bezug eines Festbetrags.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Festbetragsbezug>))]
public enum Festbetragsbezug
{
    /// <summary>Betrag × verkaufte Stück m.</summary>
    JeStueck,

    /// <summary>Betrag × Anzahl Lose.</summary>
    JeLos,

    /// <summary>Betrag einmal je Staffelmenge.</summary>
    JeStaffelmenge,
}

/// <summary>Rolle einer Zeile, die andere Funktionen lesen (Staffel, Liste, später Angebot), statt fester Zeilennummern.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Schemarolle>))]
public enum Schemarolle
{
    Keine,
    Materialkosten,
    Fertigungskosten,
    Herstellkosten,
    Selbstkosten,
    Barverkaufspreis,
    Verkaufspreis,
}

/// <summary>Herkunft des Satzes einer Schemazeile in einer Kalkulation (B6).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Satzherkunft>))]
public enum Satzherkunft
{
    /// <summary>Satzvorgabe des Schemas.</summary>
    Schema,

    /// <summary>In der Kalkulation übersteuert.</summary>
    Uebersteuert,
}

/// <summary>Eine Zeile des Kalkulationsschemas als Vorgabe.</summary>
/// <param name="Nummer">Zeilennummer, z. B. "20".</param>
/// <param name="Bezeichnung">z. B. "Materialgemeinkosten".</param>
/// <param name="Typ">Zeilenart.</param>
/// <param name="Kostenarten">Bei <see cref="Zeilentyp.Kostenart"/>: die Kostenarten der Zeile.</param>
/// <param name="Basis">Bei Zuschlag und Summe: frühere Zeilen.</param>
/// <param name="SatzProzent">Bei Zuschlägen und „Einmalkosten separat“: Satzvorgabe in %.</param>
/// <param name="Rolle">Rolle der Zeile.</param>
/// <param name="Zwischensumme">Wird als Zwischensumme hervorgehoben.</param>
/// <param name="Uebersteuerbar">Satz bzw. Festbetrag ist in der Kalkulation übersteuerbar.</param>
/// <param name="BetragEuro">Bei <see cref="Zeilentyp.Festbetrag"/>: Betrag in €.</param>
/// <param name="Bezug">Bei <see cref="Zeilentyp.Festbetrag"/>: je Stück, je Los oder je Staffelmenge.</param>
/// <param name="ImAngebotAusweisen">Zeile wird später im Angebot ausgewiesen (Paket 3).</param>
public sealed record Schemazeilenvorgabe(
    string Nummer,
    string Bezeichnung,
    Zeilentyp Typ,
    IReadOnlyList<Kostenart> Kostenarten,
    IReadOnlyList<string> Basis,
    decimal SatzProzent = 0m,
    Schemarolle Rolle = Schemarolle.Keine,
    bool Zwischensumme = false,
    bool Uebersteuerbar = false,
    decimal BetragEuro = 0m,
    Festbetragsbezug Bezug = Festbetragsbezug.JeStaffelmenge,
    bool ImAngebotAusweisen = false)
{
    /// <summary>Zeilen mit Satz (oder Festbetrag), die eine Kalkulation übersteuern kann.</summary>
    [JsonIgnore]
    public bool HatSatz => Typ is Zeilentyp.ZuschlagVomHundert or Zeilentyp.ZuschlagImHundert or Zeilentyp.EinmalkostenSeparat or Zeilentyp.Festbetrag;

    /// <summary>Vorgabewert: Satz in % bzw. Festbetrag in €.</summary>
    [JsonIgnore]
    public decimal Vorgabe => Typ == Zeilentyp.Festbetrag ? BetragEuro : SatzProzent;
}

/// <summary>Kalkulationsschema als Werttyp; kommt aus der Datenbank (Paket 2) oder als <see cref="Standardschema.Vorlage"/>.</summary>
public sealed record Kalkulationsschema(string Kennung, int Version, IReadOnlyList<Schemazeilenvorgabe> Zeilen, string? Bezeichnung = null)
{
    /// <summary>Kennung und Version als Bezug für die Kalkulation.</summary>
    [JsonIgnore]
    public Schemabezug Bezug => new(Kennung, Version);
}

/// <summary>Verweis einer Kalkulation auf eine Schemaversion (fachlicher Schlüssel, T5).</summary>
public sealed record Schemabezug(string Kennung, int Version)
{
    public override string ToString() => $"{Kennung} {Version}";
}

/// <summary>
/// Satzübersteuerung je Schemazeile: Satz in % bzw. Festbetrag in € (Konzept 4.2). „wert“ steht in JSON vorn wie in
/// PostgreSQL jsonb (kürzere Schlüssel zuerst), damit ein unverändertes Sichern keine Änderung im Protokoll erzeugt.
/// </summary>
public sealed record Satzwert(string Zeile, [property: JsonPropertyOrder(-1)] decimal Wert);

/// <summary>Das Standardschema <c>STANDARD</c> Version 1 (entspricht dem früheren festen Schema, Fertigung getrennt in Rüsten und Laufen).</summary>
public static class Standardschema
{
    public const string Kennung = "STANDARD";

    public const string Bezeichnung = "Standardschema Zuschlagskalkulation";

    /// <summary>Satzvorgaben von STANDARD 1: MGK 8, Fremdleistung 10, VwGK 9, VtGK 6, Gewinn 12, Skonto 2, Einmalkosten separat 10 %.</summary>
    public static Zuschlagssaetze Vorgabesaetze { get; } = new(8m, 10m, 9m, 6m, 12m, 2m, 10m);

    /// <summary>Zeilen der Zuschlagssätze in der Reihenfolge von <see cref="Zuschlagssaetze"/> (Abbildung der Migration M5).</summary>
    public static IReadOnlyList<string> Satzzeilen { get; } = ["20", "70", "90", "100", "120", "130", "150"];

    /// <summary>STANDARD 1 mit den Satzvorgaben; Vorlage für jeden Mandanten (M5) und Rechnung ohne Datenbank.</summary>
    public static Kalkulationsschema Vorlage { get; } = Mit(Vorgabesaetze);

    private static Schemazeilenvorgabe K(string nr, string bez, Kostenart art) =>
        new(nr, bez, Zeilentyp.Kostenart, [art], []);

    private static Schemazeilenvorgabe Z(string nr, string bez, decimal satz, params string[] basis) =>
        new(nr, bez, Zeilentyp.ZuschlagVomHundert, [], basis, satz, Uebersteuerbar: true);

    private static Schemazeilenvorgabe S(string nr, string bez, Schemarolle rolle, params string[] basis) =>
        new(nr, bez, Zeilentyp.Summe, [], basis, 0m, rolle, Zwischensumme: true);

    /// <summary>STANDARD 1 mit anderen Satzvorgaben (Tests, Vergleich mit Regelwerk 1).</summary>
    public static Kalkulationsschema Mit(Zuschlagssaetze z)
    {
        ArgumentNullException.ThrowIfNull(z);
        return new(Kennung, 1,
        [
            K("10", "Materialeinzelkosten", Kostenart.Material),
            Z("20", "Materialgemeinkosten", z.MaterialgemeinkostenProzent, "10"),
            S("30", "Materialkosten", Schemarolle.Materialkosten, "10", "20"),
            K("40", "Rüstkosten", Kostenart.Ruesten),
            K("41", "Laufkosten", Kostenart.Laufen),
            K("42", "Verbrauchsmaterial", Kostenart.Verbrauch),
            K("50", "Einmalkosten umgelegt", Kostenart.EinmalkostenUmgelegt),
            K("60", "Fremdleistungen", Kostenart.Fremdleistung),
            Z("70", "Fremdleistungszuschlag", z.FremdleistungszuschlagProzent, "60"),
            S("80", "Herstellkosten", Schemarolle.Herstellkosten, "30", "40", "41", "42", "50", "60", "70"),
            Z("90", "Verwaltungsgemeinkosten", z.VerwaltungsgemeinkostenProzent, "80"),
            Z("100", "Vertriebsgemeinkosten", z.VertriebsgemeinkostenProzent, "80"),
            S("110", "Selbstkosten", Schemarolle.Selbstkosten, "80", "90", "100"),
            Z("120", "Gewinn", z.GewinnProzent, "110"),
            new("130", "Skonto im Hundert", Zeilentyp.ZuschlagImHundert, [], ["110", "120"], z.SkontoProzent, Uebersteuerbar: true),
            new("140", "Verkaufspreis Staffelmenge", Zeilentyp.Summe, [], ["110", "120", "130"], 0m, Schemarolle.Verkaufspreis, Zwischensumme: true),
            new("150", "Einmalkosten separat", Zeilentyp.EinmalkostenSeparat, [], [], z.EinmalkostenSeparatProzent, Uebersteuerbar: true),
        ], Bezeichnung);
    }

    /// <summary>Alle sieben Sätze als Übersteuerung von STANDARD 1 (Tests, frühere Zuschlagskarte).</summary>
    public static IReadOnlyList<Satzwert> Saetze(Zuschlagssaetze z)
    {
        ArgumentNullException.ThrowIfNull(z);
        decimal[] werte = [z.MaterialgemeinkostenProzent, z.FremdleistungszuschlagProzent, z.VerwaltungsgemeinkostenProzent,
            z.VertriebsgemeinkostenProzent, z.GewinnProzent, z.SkontoProzent, z.EinmalkostenSeparatProzent];
        return [.. Satzzeilen.Select((zeile, i) => new Satzwert(zeile, werte[i]))];
    }

    /// <summary>Wirksame Sätze von STANDARD 1 (Vorgabe, übersteuert durch <paramref name="saetze"/>) als Zuschlagssätze (Regelwerk 1).</summary>
    public static Zuschlagssaetze Zuschlaege(IReadOnlyList<Satzwert>? saetze)
    {
        var v = Vorgabesaetze;
        decimal S(string zeile, decimal vorgabe) => saetze?.LastOrDefault(s => s.Zeile == zeile)?.Wert ?? vorgabe;
        return new(S("20", v.MaterialgemeinkostenProzent), S("70", v.FremdleistungszuschlagProzent), S("90", v.VerwaltungsgemeinkostenProzent),
            S("100", v.VertriebsgemeinkostenProzent), S("120", v.GewinnProzent), S("130", v.SkontoProzent), S("150", v.EinmalkostenSeparatProzent));
    }
}
