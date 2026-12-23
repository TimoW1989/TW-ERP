using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Kalender;

/// <summary>Was bei einer Person oder Rolle liegt. <paramref name="Woche"/> enthält <paramref name="Heute"/>, beide ohne Überfälliges.</summary>
/// <param name="Bei">Name oder Rolle; null = noch niemandem zugeordnet.</param>
public sealed record Fristzahl(string? Bei, int Ueberfaellig, int Heute, int Woche);

/// <summary>Eine Art von Fristen für die Leitungsübersicht, z. B. „Anfragen“.</summary>
/// <param name="Transaktion">Transaktionscode der Liste; sie nimmt die Filter <c>faellig</c> und <c>bei</c> aus der Adresse und zeigt dann genau die gezählten Zeilen.</param>
public sealed record Fristenzeile(string Bezeichnung, string Transaktion, IReadOnlyList<Fristzahl> Bei);

/// <summary>
/// Fristen eines Moduls für die Leitungsübersicht der Startseite. Das Modul prüft die Rechte des angemeldeten Benutzers selbst und
/// nennt nur Zahlen und Zuständige, nie Preise oder Kosten.
/// </summary>
[Erweiterungspunkt]
public interface IFristenuebersicht
{
    /// <summary>null, wenn der Benutzer diese Objekte nicht sehen darf.</summary>
    Task<Fristenzeile?> LesenAsync(Zeitgrenzen grenzen, CancellationToken ct = default);
}
