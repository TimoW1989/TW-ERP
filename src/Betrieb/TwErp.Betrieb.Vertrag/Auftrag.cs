using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TwErp.Betrieb.Vertrag;

/// <summary>Kalender-Version <c>JJJJ.M.N</c>: einzige Form, die Auftrag und Bezugsquelle nennen dürfen.</summary>
public static partial class Versionsnummer
{
    /// <summary>Genau <c>JJJJ.M.N</c>, ohne führende Nullen, Zusätze oder Pfadzeichen.</summary>
    public static bool IstGueltig(string? version) => version is { Length: <= 12 } && Muster().IsMatch(version);

    /// <summary>Ist <paramref name="version"/> neuer als <paramref name="aktiv"/>? Ungültiges ist nie neuer.</summary>
    public static bool IstNeuer(string? version, string? aktiv) =>
        IstGueltig(version) && IstGueltig(aktiv) && Version.Parse(version!) > Version.Parse(aktiv!);

    [GeneratedRegex(@"\A20[0-9]{2}\.(?:[1-9]|1[0-2])\.(?:0|[1-9][0-9]{0,3})\z")]
    private static partial Regex Muster();
}

/// <summary>Was der Host beauftragen darf; mehr gibt es nicht.</summary>
public static class Auftragsart
{
    /// <summary>Update der eigenen Umgebung auf eine veröffentlichte Version.</summary>
    public const string Aktualisieren = "aktualisieren";

    /// <summary>Liste der veröffentlichten Versionen neu laden.</summary>
    public const string Pruefen = "pruefen";
}

/// <summary>
/// Auftrag des Hosts an den Betriebsdienst: nur diese festen Felder, keine Pfade, Adressen oder Befehlsargumente.
/// Der Betriebsdienst vertraut keinem davon und prüft alles selbst.
/// </summary>
/// <param name="Format">Formatnummer, siehe <see cref="Auftragsformat.Nummer"/>.</param>
/// <param name="Kennung">32 Hexziffern, zugleich Dateiname; jede Kennung wird höchstens einmal ausgeführt.</param>
/// <param name="Art"><see cref="Auftragsart"/>.</param>
/// <param name="Umgebung">Eigene Umgebung des Hosts; muss zum Auftragsordner passen.</param>
/// <param name="Version">Zielversion, bei <see cref="Auftragsart.Pruefen"/> leer.</param>
/// <param name="Benutzer">Anmeldename für das Protokoll (Angabe des Hosts, keine geprüfte Identität).</param>
/// <param name="Zeitpunkt">Ausstellung; nach wenigen Minuten ist der Auftrag verfallen.</param>
public sealed record Updateauftrag(int Format, string Kennung, string Art, string Umgebung, string Version, string Benutzer, DateTimeOffset Zeitpunkt);

/// <summary>Strenges Lesen und Schreiben von Auftragsdateien.</summary>
public static partial class Auftragsformat
{
    public const int Nummer = 1;

    /// <summary>Größer ist kein Auftrag; mehr wird nie gelesen.</summary>
    public const int MaxBytes = 2048;

    /// <summary>Unbekannte, doppelte und fehlende Felder, Kommentare und abweichende Schreibweise sind Fehler.</summary>
    private static readonly JsonSerializerOptions Streng = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 2,
    };

    public static string Dateiname(string kennung) => kennung + ".json";

    /// <summary>Kennung aus dem Dateinamen oder null, wenn er nicht genau <c>&lt;32 Hexziffern&gt;.json</c> lautet.</summary>
    public static string? KennungAus(string? dateiname) =>
        dateiname is { Length: 37 } && dateiname.EndsWith(".json", StringComparison.Ordinal) && Kennungsmuster().IsMatch(dateiname[..32]) ? dateiname[..32] : null;

    public static byte[] Schreiben(Updateauftrag auftrag) => JsonSerializer.SerializeToUtf8Bytes(auftrag, Streng);

    /// <summary>Liest und prüft die Form. Genau einer der beiden Werte ist gesetzt; der Grund enthält nie Text aus der Datei.</summary>
    public static (Updateauftrag? Auftrag, string? Grund) Lesen(ReadOnlySpan<byte> inhalt, string dateiname)
    {
        if (KennungAus(dateiname) is not { } kennung)
        {
            return (null, "Dateiname ungültig");
        }
        if (inhalt.Length is 0 or > MaxBytes)
        {
            return (null, "leer oder zu groß");
        }
        Updateauftrag? auftrag;
        try
        {
            auftrag = JsonSerializer.Deserialize<Updateauftrag>(inhalt, Streng);
        }
        catch (JsonException)
        {
            return (null, "kein gültiger Auftrag (Format)");
        }
        return auftrag switch
        {
            null => (null, "kein gültiger Auftrag (Format)"),
            { Format: not Nummer } => (null, "unbekannte Formatnummer"),
            _ when auftrag.Kennung != kennung => (null, "Kennung passt nicht zum Dateinamen"),
            _ when auftrag.Umgebung is not ("prod" or "dev") => (null, "Umgebung ungültig"),
            _ when !Benutzermuster().IsMatch(auftrag.Benutzer) => (null, "Benutzer ungültig"),
            { Art: Auftragsart.Aktualisieren } when !Versionsnummer.IstGueltig(auftrag.Version) => (null, "Version ungültig"),
            { Art: Auftragsart.Pruefen } when auftrag.Version.Length > 0 => (null, "Version ungültig"),
            { Art: not (Auftragsart.Aktualisieren or Auftragsart.Pruefen) } => (null, "unbekannte Auftragsart"),
            _ => (auftrag, null),
        };
    }

    [GeneratedRegex(@"\A[0-9a-f]{32}\z")]
    private static partial Regex Kennungsmuster();

    [GeneratedRegex(@"\A[A-Za-z0-9._@-]{1,100}\z")]
    private static partial Regex Benutzermuster();
}
