using TwErp.Kernel.Automatik;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Modules;

/// <summary>
/// Beschreibt ein Modul: Kennung, Anzeigename, Version, Abhängigkeiten und die Berechtigungen, die es anmeldet; dazu
/// (Zielmodell, Abschnitt „Manifest und Architekturtests“) Schicht, optional genutzte Verträge, Ereignisse,
/// Vorgangstypen, Nummernkreise und Transaktionscodes. Die Architekturtests vergleichen das Manifest mit den
/// tatsächlichen Referenzen.
/// </summary>
/// <param name="Id">Kurze, stabile Kennung, z. B. "kalkulation". Wird auch Schema-, Routen- und Berechtigungspräfix.</param>
/// <param name="Name">Anzeigename, z. B. "Kalkulation".</param>
/// <param name="Version">Version des Moduls.</param>
/// <param name="DependsOn">Kennungen der Module, die vorher geladen sein müssen (Pflicht).</param>
/// <param name="Berechtigungen">Berechtigungen des Moduls (<c>&lt;modul&gt;.&lt;objekt&gt;.&lt;aktion&gt;</c>).</param>
/// <param name="Rollen">Mitgelieferte Rolle (<see cref="Systemrollen"/>) → Schlüssel dieses Moduls.</param>
public sealed record ModuleManifest(
    string Id,
    string Name,
    string Version,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<Berechtigung>? Berechtigungen = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Rollen = null)
{
    /// <summary>Schicht des Moduls; bestimmt, wessen Verträge es referenzieren darf (<see cref="Schichtregel"/>).</summary>
    public Schicht Schicht { get; init; } = Schicht.Stammdaten;

    /// <summary>Module, deren Verträge optional genutzt werden (<c>GetService</c>, Leitplanke T4); ohne sie läuft das Modul weiter.</summary>
    public IReadOnlyList<string> Nutzt { get; init; } = [];

    /// <summary>Ereignis-records aus dem eigenen Vertrag, die das Modul in sein Ausgangsbuch schreibt.</summary>
    public IReadOnlyList<Type> Veroeffentlicht { get; init; } = [];

    /// <summary>Ereignis-records tieferer Module, für die das Modul einen <c>IEreignisbehandler&lt;T&gt;</c> registriert.</summary>
    public IReadOnlyList<Type> Abonniert { get; init; } = [];

    /// <summary>Vorgangstypen, die das Modul besitzt; das Modul <c>vorgang</c> führt daraus Aufgaben.</summary>
    public IReadOnlyList<Vorgangstyp> Vorgangstypen { get; init; } = [];

    /// <summary>Automatiken des Moduls mit Stufe und Vorgabe; je Mandant abschaltbar (Leitplanke F16).</summary>
    public IReadOnlyList<AutomatikDefinition> Automatiken { get; init; } = [];

    /// <summary>Nummernkreise des Moduls (Kennung <c>&lt;modul&gt;.&lt;objekt&gt;</c>, bei mehreren je Objekt <c>….&lt;art&gt;</c>).</summary>
    public IReadOnlyList<NummernkreisDefinition> Nummernkreise { get; init; } = [];

    /// <summary>Transaktionscodes der Seiten des Moduls (eindeutig über alle Module, wie in <c>web/src/lib/router.ts</c>).</summary>
    public IReadOnlyList<Transaktionscode> Transaktionscodes { get; init; } = [];

    /// <summary>
    /// Frühere Kennungen nach einer Umbenennung des Moduls. Bestehende Installationen ziehen um: das alte Schema wird vor
    /// den Migrationen umbenannt (samt Migrationshistorie und Änderungsprotokoll), Rechte mit altem Präfix in den Rollen
    /// werden beim Start auf die neue Kennung umgeschrieben. Eine frühere Kennung darf nie wieder vergeben werden.
    /// </summary>
    public IReadOnlyList<string> FruehereKennungen { get; init; } = [];

    /// <summary>Pflicht- und optionale Abhängigkeiten zusammen.</summary>
    public IReadOnlySet<string> AlleAbhaengigkeiten => DependsOn.Concat(Nutzt).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
