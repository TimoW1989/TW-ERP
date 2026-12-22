using System.Text.Json;

namespace TwErp.Betrieb;

/// <summary>Stand einer Version auf dieser Installation.</summary>
public sealed class Versionsstand
{
    /// <summary>Zeitpunkt, zu dem die Version in Dev aktiv wurde und der Health-Check grün war.</summary>
    public DateTimeOffset? DevErfolgreich { get; set; }

    /// <summary>Umgebungen, in denen ein Update auf diese Version scheiterte (Rückfall).</summary>
    public List<string> Gescheitert { get; set; } = [];

    /// <summary>Bewusst mit <c>zurueck</c> verlassen: wird nicht erneut angeboten.</summary>
    public List<string> Verlassen { get; set; } = [];
}

/// <summary>
/// Lokaler Freigabestatus (<c>freigaben.json</c>, Konzept 4.3). Regel: Prod nimmt nur Versionen, die auf dieser
/// Installation in Dev erfolgreich liefen – abschaltbar nur mit <c>--ohne-dev</c> (wird protokolliert).
/// </summary>
public sealed class Freigaben
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public Dictionary<string, Versionsstand> Versionen { get; set; } = [];

    public static Freigaben Laden(string datei) =>
        File.Exists(datei) ? JsonSerializer.Deserialize<Freigaben>(File.ReadAllText(datei)) ?? new() : new();

    public void Speichern(string datei) => Betriebsablauf.Ersetzen(datei, JsonSerializer.SerializeToUtf8Bytes(this, Format));

    public Versionsstand Stand(string version)
    {
        if (!Versionen.TryGetValue(version, out var stand))
        {
            stand = new Versionsstand();
            Versionen[version] = stand;
        }
        return stand;
    }

    /// <summary>Darf <paramref name="version"/> in <paramref name="umgebung"/> aktiviert werden? Null = ja, sonst die Ablehnung.</summary>
    public string? Ablehnung(string umgebung, string version, bool ohneDev, bool erneut)
    {
        Versionen.TryGetValue(version, out var stand);
        if (!erneut && stand?.Verlassen.Contains(umgebung) == true)
        {
            return $"Version {version} wurde in {umgebung} mit „zurueck“ verlassen und wird nicht erneut angeboten (erzwingen: --erneut).";
        }
        if (umgebung == "prod" && !ohneDev && stand?.DevErfolgreich is null)
        {
            return $"Prod nimmt nur Versionen, die auf dieser Installation in Dev erfolgreich liefen. Version {version} zuerst in Dev aktualisieren und prüfen.";
        }
        if (umgebung == "prod" && !ohneDev && stand!.Verlassen.Contains("dev"))
        {
            return $"Version {version} wurde in Dev wieder verlassen. Prod nimmt nur Versionen, die in Dev geblieben sind.";
        }
        return null;
    }
}
