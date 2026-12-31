using Microsoft.Extensions.Configuration;
using TwErp.Betrieb.Vertrag;
using TwErp.Kernel.Betrieb;

namespace TwErp.Kernel.Data.Betrieb;

/// <summary>Version des laufenden Hosts (<c>JJJJ.M.N</c>).</summary>
public sealed record Hostversion(string Version);

/// <summary>Verbindung zum Betriebsdienst (Update über die Oberfläche).</summary>
/// <param name="Ordner">Ordner <c>betrieb</c> der Installation (<c>Betrieb:Ordner</c>); null in Entwicklung und Testversion.</param>
/// <param name="Umgebung">Eigene Umgebung; Aufträge gehen immer nur an sie.</param>
/// <param name="Unterstuetzt">Den Betriebsdienst gibt es unter Windows und Linux.</param>
/// <param name="WaechterAktiv">Hintergrunddienst läuft (<c>Betrieb:Updatewaechter</c>, Standard true; Tests rufen ihn ausdrücklich).</param>
public sealed record BetriebsdienstOptionen(string? Ordner, string? Umgebung, bool Unterstuetzt, bool WaechterAktiv)
{
    public bool IstInstallation => Ordner is not null && Umgebung is not null;

    public static BetriebsdienstOptionen Lesen(IConfiguration konfiguration, UmgebungOptionen umgebung)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        ArgumentNullException.ThrowIfNull(umgebung);
        return new BetriebsdienstOptionen(
            konfiguration["Betrieb:Ordner"] is { Length: > 0 } ordner ? ordner : null,
            umgebung.Kennung,
            OperatingSystem.IsWindows() || OperatingSystem.IsLinux(),
            konfiguration.GetValue("Betrieb:Updatewaechter", true));
    }

    /// <summary>So heißt der Dienst in Meldungen auf diesem System.</summary>
    internal static string Dienstbezeichnung => OperatingSystem.IsWindows() ? "Windows-Dienst TwErp-Betrieb" : "Dienst TwErp-Betrieb";

    /// <summary>Befehl zum Kopieren, der einen fehlenden oder stehenden Betriebsdienst in Gang bringt; null, wenn es dafür keinen gibt. Ohne
    /// <c>sudo</c>: Ein Debian, bei dessen Installation root ein Passwort bekam, hat es nicht; die Seite sagt, dass es root braucht.</summary>
    internal string? Befehl(string dienst) => (dienst, OperatingSystem.IsWindows()) switch
    {
        ("fehlt", true) => $"& \"{Path.Combine(AppContext.BaseDirectory, "twerp-betrieb.exe")}\" einrichten --umgebung {Umgebung}",
        ("fehlt", false) => $"{Path.Combine(AppContext.BaseDirectory, "twerp-betrieb")} einrichten --umgebung {Umgebung}",
        ("antwortetNicht", false) => "systemctl restart TwErp-Betrieb",
        _ => null,
    };

    /// <summary>
    /// Ordner <c>betrieb</c> aus dem Ort der Konfiguration <c>&lt;Wurzel&gt;/&lt;Umgebung&gt;/konfig/twerp.json</c>. So findet auch eine schon
    /// laufende Umgebung einen nachträglich eingerichteten Betriebsdienst, ohne geänderte Konfiguration und ohne Neustart.
    /// </summary>
    public static string? OrdnerAus(string? konfigdatei, string? umgebung)
    {
        if (konfigdatei is null || umgebung is null)
        {
            return null;
        }
        var konfig = Path.GetDirectoryName(konfigdatei);
        var eigene = Path.GetDirectoryName(konfig);
        return Path.GetFileName(konfig) == "konfig" && string.Equals(Path.GetFileName(eigene), umgebung, StringComparison.OrdinalIgnoreCase)
            && Path.GetDirectoryName(eigene) is { } wurzel
                ? Path.Combine(wurzel, Betriebsordner.Name)
                : null;
    }
}

/// <summary>Was der Host mit dem Betriebsdienst austauscht: Zustand lesen, Auftrag ablegen – mehr nicht.</summary>
public interface IBetriebsdienstzugang
{
    /// <summary>Letzter Zustand oder null, wenn es keinen Betriebsdienst gibt.</summary>
    Betriebszustand? Zustand();

    /// <summary>Legt einen Auftrag ab; wirft <see cref="IOException"/> oder <see cref="UnauthorizedAccessException"/>.</summary>
    void Beauftragen(Updateauftrag auftrag);
}

/// <summary>Dateien im Ordner <c>betrieb</c>. Lesen und Löschen im Auftragsordner ist dem Host verwehrt, daher kein Umbenennen.</summary>
internal sealed class Betriebsdienstdateien(BetriebsdienstOptionen optionen) : IBetriebsdienstzugang
{
    public Betriebszustand? Zustand() =>
        optionen.IstInstallation ? Zustandsformat.Lesen(Betriebsordner.Zustandsdatei(optionen.Ordner!, optionen.Umgebung!)) : null;

    public void Beauftragen(Updateauftrag auftrag)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        if (!optionen.IstInstallation)
        {
            throw new IOException("Keine Installation mit Betriebsdienst.");
        }
        // Ausschließend geöffnet: der Betriebsdienst liest erst, wenn alles geschrieben ist.
        using var strom = new FileStream(
            Path.Combine(Betriebsordner.Auftraege(optionen.Ordner!, optionen.Umgebung!), Auftragsformat.Dateiname(auftrag.Kennung)),
            FileMode.CreateNew, FileAccess.Write, FileShare.None);
        strom.Write(Auftragsformat.Schreiben(auftrag));
    }
}
