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
/// <param name="Beispiele">Einige Nummern der Objekte zum Nachsehen.</param>
public sealed record Partnerfreitext(string Text, Partnerbezugsart Bezug, string Objektart, int Anzahl, IReadOnlyList<string>? Beispiele = null);

/// <summary>Einen Freitext einer Partnernummer zuordnen; alle Zeilen eines Laufs tragen dieselbe Kennung.</summary>
/// <param name="Text">Genau die Schreibweise aus <see cref="Partnerfreitext"/>.</param>
public sealed record Partnerzuordnung(Guid Lauf, string Text, Partnerbezugsart Bezug, string Partner);

/// <summary>Zeile, die nicht ausgeführt wird, bis sie geklärt ist (z. B. zwei Artikel mit gleicher Zeichnung nach der Zuordnung).</summary>
public sealed record Partnerkonflikt(string Text, IReadOnlyList<Objektbezug> Objekte, string Grund);

/// <summary>Zuordnen oder Zurücknehmen geht so nicht; das Modul hat nichts geändert.</summary>
public sealed class PartnerkonfliktException : Exception
{
    public PartnerkonfliktException()
    {
    }

    public PartnerkonfliktException(string message)
        : base(message)
    {
    }

    public PartnerkonfliktException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public PartnerkonfliktException(IReadOnlyList<Partnerkonflikt> konflikte)
        : base(string.Join(" ", (konflikte ?? []).Select(k => k.Grund))) => Konflikte = konflikte ?? [];

    public IReadOnlyList<Partnerkonflikt> Konflikte { get; } = [];
}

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

    /// <summary>
    /// Trägt die Partnernummer ein, ganz oder gar nicht; der alte Text bleibt erhalten. Liefert die Zahl der geänderten Objekte. Bei
    /// Konflikten: <see cref="PartnerkonfliktException"/>, nichts ist geändert.
    /// </summary>
    Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default);

    /// <summary>Nimmt einen ganzen Lauf zurück, beliebig oft aufrufbar. Was seit dem Lauf von Hand anders zugeordnet ist, bleibt.</summary>
    Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default);
}

/// <summary>Partner, wie ihn ein Beleg speichert.</summary>
/// <param name="Name">Kurzname; so steht der Partner als Text im Beleg.</param>
/// <param name="Gesperrt">Stammsatz gesperrt: für neue Zuordnungen nicht wählbar.</param>
public sealed record Partnerstammsatz(string Nummer, string Name, bool Gesperrt);

/// <summary>
/// Partnerstamm für Module, die das Modul Partner nicht kennen dürfen (Stammdaten darunter): prüft eine Nummer und nennt den Namen dazu.
/// Ohne Modul Partner nicht vorhanden, dann bleibt es beim Text.
/// </summary>
[Erweiterungspunkt(mehrfach: false)]
public interface IPartnerverzeichnis
{
    /// <summary>Partner mit passender Rolle; ein ersetzter Satz führt zum Nachfolger. null, wenn es ihn nicht gibt.</summary>
    Task<Partnerstammsatz?> LesenAsync(string nummer, Partnerbezugsart bezug, CancellationToken ct = default);

    /// <summary>Der eine nicht gesperrte Partner, dessen Kurzname genau dieser Text ist (ohne Groß-/Kleinschreibung); null bei keinem oder mehreren.</summary>
    Task<Partnerstammsatz?> MitNamenAsync(string text, Partnerbezugsart bezug, CancellationToken ct = default);
}

/// <summary>Kunde oder Lieferant eines Objekts: Text und, wenn zugeordnet, die Partnernummer.</summary>
public sealed record Partnerangabe(string? Text, string? Partner)
{
    /// <summary>Spaltenbreite der Partnernummer in den Modulen.</summary>
    public const int NummerMaxLaenge = 20;

    /// <summary>
    /// Regel für jede Erfassung. <paramref name="neu"/> mit <c>Partner = null</c>: nicht angegeben, die bisherige Nummer bleibt, solange der Text
    /// derselbe ist; leer: bewusst nur Text. Eine neu gewählte Nummer muss es geben und wählbar sein; der Text ist dann ihr Kurzname. Eine
    /// unveränderte Nummer bleibt samt altem Text stehen, auch wenn der Partner inzwischen gesperrt ist.
    /// </summary>
    public static async Task<(Partnerangabe Angabe, string? Fehler)> PruefenAsync(IPartnerverzeichnis? verzeichnis, Partnerangabe neu, Partnerangabe? bisher, Partnerbezugsart bezug, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(neu);
        var text = string.IsNullOrWhiteSpace(neu.Text) ? null : neu.Text.Trim();
        if (neu.Partner is null)
        {
            return (new(text, text is not null && text == bisher?.Text ? bisher.Partner : null), null);
        }
        var nummer = neu.Partner.Trim();
        if (nummer.Length == 0)
        {
            return (new(text, null), null);
        }
        if (nummer == bisher?.Partner)
        {
            return (new(text ?? bisher.Text, nummer), null);
        }
        if (verzeichnis is null)
        {
            return (new(text, null), "Das Modul Partner ist nicht installiert; den Namen als Text eintragen.");
        }
        return await verzeichnis.LesenAsync(nummer, bezug, ct) switch
        {
            null => (new(text, null), $"Den Partner {nummer} gibt es nicht mit der Rolle {bezug}."),
            { Gesperrt: true } p => (new(text, null), $"Partner {p.Nummer} {p.Name} ist gesperrt und nicht neu wählbar."),
            var p => (new(p.Name, p.Nummer), null),
        };
    }
}
