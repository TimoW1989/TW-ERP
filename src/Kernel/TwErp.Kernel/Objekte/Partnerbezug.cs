using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Objekte;

/// <summary>Sicht, in der ein Objekt einen Partner nennt.</summary>
public enum Partnerbezugsart
{
    Kunde,
    Lieferant,
}

/// <summary>Ein Freitext, der einen Partner meint, z. B. „Demokunde 10001“ an 14 Artikeln.</summary>
/// <param name="Objektart">Klartext der Fundstelle, z. B. „Artikel“.</param>
public sealed record Partnerfreitext(string Text, Partnerbezugsart Bezug, string Objektart, int Anzahl);

/// <summary>Einen Freitext einer Partnernummer zuordnen; alle Zeilen eines Laufs tragen dieselbe Kennung.</summary>
public sealed record Partnerzuordnung(Guid Lauf, string Text, Partnerbezugsart Bezug, string Partner);

/// <summary>Zeile, die nicht ausgeführt wird, bis sie geklärt ist (z. B. zwei Artikel mit gleicher Zeichnung nach der Zuordnung).</summary>
public sealed record Partnerkonflikt(string Text, IReadOnlyList<Objektbezug> Objekte, string Grund);

/// <summary>
/// Verwendung von Geschäftspartnern in den Daten eines Moduls. Module mit Kunden- oder Lieferantenangaben implementieren ihn; das Modul
/// Partner fragt alle, ohne sie zu kennen. Module ohne diesen Bezug und Installationen ohne Partner laufen unverändert weiter.
/// </summary>
[Erweiterungspunkt]
public interface IPartnerbezug
{
    /// <summary>Kennung des Moduls, dem die Daten gehören.</summary>
    string Modul { get; }

    /// <summary>Partnernummer → Verwendungen als Klartext („14 Artikel“); nicht verwendete fehlen. Verwendete Partner werden gesperrt statt gelöscht.</summary>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default);

    /// <summary>Alle Freitexte ohne Partnernummer mit ihrer Anzahl.</summary>
    Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default);

    /// <summary>Vorschau: Konflikte, die das Zuordnen verhindern. Ändert nichts.</summary>
    Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default);

    /// <summary>Trägt die Partnernummer ein; der alte Text bleibt erhalten. Liefert die Zahl der geänderten Objekte.</summary>
    Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default);

    /// <summary>Nimmt einen ganzen Lauf zurück.</summary>
    Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default);
}
