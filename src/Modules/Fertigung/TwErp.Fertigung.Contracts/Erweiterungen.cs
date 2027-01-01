using TwErp.Kernel.Modules;

namespace TwErp.Fertigung.Contracts;

/// <summary>Art eines zusätzlichen Feldes in der Rückmeldung.</summary>
public enum Maskenfeldart
{
    /// <summary>Zahl mit Einheit und Grenzen.</summary>
    Zahl,
    JaNein,
    Auswahl,
    Foto,
    Scan,
}

/// <summary>Zusätzliches Feld in der Rückmeldung.</summary>
/// <param name="Schluessel">Eindeutig je Modul, z. B. <c>qualitaet.merkmal.3</c>.</param>
/// <param name="JeTeil">Wie oft das Feld auszufüllen ist, z. B. je geprüftem Teil; 1 = einmal.</param>
/// <param name="Von">Untere Grenze, einschließlich.</param>
/// <param name="Bis">Obere Grenze, einschließlich.</param>
public sealed record Maskenfeld(string Schluessel, string Bezeichnung, Maskenfeldart Art, bool Pflicht, int JeTeil = 1, string? Einheit = null, decimal? Von = null, decimal? Bis = null, IReadOnlyList<Maskenauswahl>? Auswahl = null);

public sealed record Maskenauswahl(string Schluessel, string Bezeichnung);

/// <summary>Ausgefüllter Wert.</summary>
/// <param name="Teil">Laufende Nummer ab 1 bei Feldern je Teil.</param>
/// <param name="Wert">Zahl mit Punkt, <c>true</c>/<c>false</c>, Schlüssel der Auswahl, gescannter Text oder Dokumentkennung des Fotos.</param>
public sealed record Maskenwert(string Schluessel, int Teil, string Wert);

/// <summary>Wozu jemand eine Maske oder Sperre erfragt.</summary>
/// <param name="Sollmenge">Stück, die der Arbeitsgang bearbeiten soll.</param>
/// <param name="Mengen">Was schon gemeldet ist.</param>
/// <param name="GutNeu">Gute Stück der Meldung, um die es geht; 0 beim Start.</param>
public sealed record Meldelage(string Fertigungsauftrag, Guid Arbeitsgang, string Arbeitsgangnummer, string? Arbeitsplatz, string? Artikel, string? Index, int Sollmenge, Mengenstand Mengen, int GutNeu);

/// <summary>Zusätzliche Felder in der Rückmeldung, z. B. Messwerte. Die Werte bekommt das Modul mit der gebuchten Meldung zurück.</summary>
[Erweiterungspunkt]
public interface IRueckmeldemaske
{
    Task<IReadOnlyList<Maskenfeld>> FelderAsync(Meldelage lage, Meldungsart art, CancellationToken ct = default);

    /// <summary>Die Meldung ist gebucht. Läuft, bevor sie festgeschrieben ist: Ein Fehler nimmt sie zurück. Mit derselben Meldung erneut aufgerufen, ändert sich nichts.</summary>
    Task UebernehmenAsync(Meldelage lage, Guid meldung, IReadOnlyList<Maskenwert> werte, CancellationToken ct = default);
}

public enum Sperrpunkt
{
    VorStart,

    /// <summary>Vor mehr als einem guten Stück, also nach dem ersten Teil.</summary>
    VorSerie,
    VorFertig,
    VorAbschluss,
}

/// <summary>Darf es weitergehen? Andere Module halten hier an, ohne dass die Fertigung sie kennt.</summary>
[Erweiterungspunkt]
public interface IRueckmeldesperre
{
    /// <summary>Klartext für den Werker, z. B. „Erstteil ist noch nicht freigegeben.“; null = keine Einwände.</summary>
    /// <param name="lage">Vor dem Abschluss steht sie für den letzten Arbeitsgang.</param>
    Task<string?> GrundAsync(Sperrpunkt punkt, Meldelage lage, CancellationToken ct = default);
}

/// <summary>Grund aus einem Katalog.</summary>
/// <param name="Schluessel">Unveränderlich; steht an jeder Meldung.</param>
/// <param name="Gesperrt">Nicht mehr wählbar; an alten Meldungen bleibt er lesbar.</param>
public sealed record Grund(string Schluessel, Grundart Art, string Bezeichnung, bool Gesperrt = false);

/// <summary>Gründe, die die Fertigung selbst kennt: ab Werk und aus der Zeit vor dem gemeinsamen Fehlerkatalog (OCO1). Der Katalog baut darauf auf, damit kein Schlüssel verloren geht.</summary>
public interface IGrundliste
{
    Task<IReadOnlyList<Grund>> EigeneAsync(CancellationToken ct = default);
}

/// <summary>Führt ein anderes Modul den gemeinsamen Fehlerkatalog, liefert es ihn hier; ohne eines gilt der Katalog aus OCO1. So gibt es die Gründe nur einmal.</summary>
[Erweiterungspunkt(mehrfach: false)]
public interface IGrundkatalog
{
    Task<IReadOnlyList<Grund>> AlleAsync(CancellationToken ct = default);
}
