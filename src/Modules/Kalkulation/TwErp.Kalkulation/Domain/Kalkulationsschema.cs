namespace TwErp.Kalkulation.Domain;

/// <summary>Kostenarten des Mengengerüsts; jede kommt in genau einer Kostenart-Zeile des Schemas vor (Konzept 4.1).</summary>
public enum Kostenart
{
    Material,
    Ruesten,
    Laufen,
    Verbrauch,
    EinmalkostenUmgelegt,
    Fremdleistung,
}

/// <summary>Zeilenarten des Schemas – ein fester Baukasten, kein Formeleditor (Frage 1, entschieden 21.12.2026: Empfehlung (a)).</summary>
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
}

/// <summary>Rolle einer Zeile, die andere Funktionen lesen (Staffel, Liste, später Angebot), statt fester Zeilennummern.</summary>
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

/// <summary>Eine Zeile des Kalkulationsschemas als Vorgabe.</summary>
/// <param name="Nummer">Zeilennummer, z. B. "20".</param>
/// <param name="Bezeichnung">z. B. "Materialgemeinkosten".</param>
/// <param name="Typ">Zeilenart.</param>
/// <param name="Kostenarten">Bei <see cref="Zeilentyp.Kostenart"/>: die Kostenarten der Zeile.</param>
/// <param name="Basis">Bei Zuschlag und Summe: frühere Zeilen.</param>
/// <param name="SatzProzent">Bei Zuschlägen: Satz in %.</param>
/// <param name="Rolle">Rolle der Zeile.</param>
/// <param name="Zwischensumme">Wird als Zwischensumme hervorgehoben.</param>
public sealed record Schemazeilenvorgabe(
    string Nummer,
    string Bezeichnung,
    Zeilentyp Typ,
    IReadOnlyList<Kostenart> Kostenarten,
    IReadOnlyList<string> Basis,
    decimal SatzProzent = 0m,
    Schemarolle Rolle = Schemarolle.Keine,
    bool Zwischensumme = false);

/// <summary>Kalkulationsschema als Werttyp (Paket 1: Standardschema als Konstante; Paket 2 legt Schemata in die Datenbank).</summary>
public sealed record Kalkulationsschema(string Kennung, int Version, IReadOnlyList<Schemazeilenvorgabe> Zeilen);

/// <summary>Das Standardschema <c>STANDARD</c> Version 1 (entspricht dem früheren festen Schema, Fertigung getrennt in Rüsten und Laufen).</summary>
public static class Standardschema
{
    public const string Kennung = "STANDARD";

    private static Schemazeilenvorgabe K(string nr, string bez, Kostenart art, Schemarolle rolle = Schemarolle.Keine) =>
        new(nr, bez, Zeilentyp.Kostenart, [art], [], 0m, rolle);

    private static Schemazeilenvorgabe Z(string nr, string bez, decimal satz, params string[] basis) =>
        new(nr, bez, Zeilentyp.ZuschlagVomHundert, [], basis, satz);

    private static Schemazeilenvorgabe S(string nr, string bez, Schemarolle rolle, params string[] basis) =>
        new(nr, bez, Zeilentyp.Summe, [], basis, 0m, rolle, Zwischensumme: true);

    /// <summary>Standardschema mit den Sätzen der Kalkulation (Satzübersteuerung je Zeile, Abbildung wie Migration M5).</summary>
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
            new("130", "Skonto im Hundert", Zeilentyp.ZuschlagImHundert, [], ["110", "120"], z.SkontoProzent),
            new("140", "Verkaufspreis Staffelmenge", Zeilentyp.Summe, [], ["110", "120", "130"], 0m, Schemarolle.Verkaufspreis, Zwischensumme: true),
            new("150", "Einmalkosten separat", Zeilentyp.EinmalkostenSeparat, [], [], z.EinmalkostenSeparatProzent),
        ]);
    }
}
