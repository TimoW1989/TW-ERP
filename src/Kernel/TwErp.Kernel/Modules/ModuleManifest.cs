using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Modules;

/// <summary>
/// Beschreibt ein Modul: Kennung, Anzeigename, Version, Abhängigkeiten und die Berechtigungen, die es anmeldet.
/// </summary>
/// <param name="Id">Kurze, stabile Kennung, z. B. "kalkulation". Wird auch Schema-, Routen- und Berechtigungspräfix.</param>
/// <param name="Name">Anzeigename, z. B. "Kalkulation".</param>
/// <param name="Version">Version des Moduls.</param>
/// <param name="DependsOn">Kennungen der Module, die vorher geladen sein müssen.</param>
/// <param name="Berechtigungen">Berechtigungen des Moduls (<c>&lt;modul&gt;.&lt;objekt&gt;.&lt;aktion&gt;</c>).</param>
/// <param name="Rollen">Mitgelieferte Rolle (<see cref="Systemrollen"/>) → Schlüssel dieses Moduls.</param>
public sealed record ModuleManifest(
    string Id,
    string Name,
    string Version,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<Berechtigung>? Berechtigungen = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Rollen = null);
