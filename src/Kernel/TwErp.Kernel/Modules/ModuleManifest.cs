namespace TwErp.Kernel.Modules;

/// <summary>
/// Beschreibt ein Modul: Kennung, Anzeigename, Version und Abhängigkeiten.
/// Später hängen Lizenzprüfung, Datenbankschema und Berechtigungen daran.
/// </summary>
/// <param name="Id">Kurze, stabile Kennung, z. B. "kalkulation". Wird auch Schema- und Routenpräfix.</param>
/// <param name="Name">Anzeigename, z. B. "Kalkulation".</param>
/// <param name="Version">Version des Moduls.</param>
/// <param name="DependsOn">Kennungen der Module, die vorher geladen sein müssen.</param>
public sealed record ModuleManifest(
    string Id,
    string Name,
    string Version,
    IReadOnlyList<string> DependsOn);
