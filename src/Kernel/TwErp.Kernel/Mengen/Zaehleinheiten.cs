using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Mengen;

/// <summary>Mandanteneigene Zähleinheit (Dimension Anzahl, ohne festen Faktor): Platte, Tafel, Karton …</summary>
public sealed record Zaehleinheit(string Kennung, string Bezeichnung, bool Gesperrt);

/// <summary>Zähleinheiten des aktiven Mandanten (<c>kern.mengeneinheit</c>); ohne Datenbank leer.</summary>
public interface IZaehleinheiten
{
    Task<IReadOnlyList<Zaehleinheit>> AlleAsync(CancellationToken ct = default);
}

/// <summary>
/// Meldet, wo ein Modul eine Einheitenkennung verwendet (z. B. „Artikel 4711“), damit der Kern eine verwendete
/// Zähleinheit nicht löscht. Module registrieren dazu eine Implementierung; Einheiten sind Kennungen, keine Fremdschlüssel.
/// Erweiterungspunkt: Schnittstelle im Kern, Implementierungen in beliebig vielen Modulen.
/// </summary>
[Erweiterungspunkt]
public interface IEinheitenverwendung
{
    Task<IReadOnlyList<string>> VerwendungAsync(string kennung, CancellationToken ct = default);
}
