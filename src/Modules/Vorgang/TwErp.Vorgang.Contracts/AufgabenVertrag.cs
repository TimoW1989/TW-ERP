using TwErp.Kernel.Modules;

namespace TwErp.Vorgang.Contracts;

/// <summary>
/// Neue Aufgabe zu einem Objekt des Moduls, das den Vorgangstyp besitzt. <paramref name="Anlass"/> ist der Schlüssel gegen Doppelte: je
/// Typ, Objekt und Anlass gibt es höchstens eine Aufgabe.
/// </summary>
/// <param name="Typ">Vorgangstyp aus einem Manifest; er bestimmt Objektart, Leserecht, Rolle, Frist und Eskalation.</param>
/// <param name="Schluessel">Fachlicher Schlüssel des Objekts, z. B. die Artikelnummer.</param>
/// <param name="Anlass">Was den Fall eindeutig macht, z. B. <c>index:C</c> oder <c>frist:2027-01-15</c>. Neuer Fall = neuer Anlass.</param>
/// <param name="Text">Ein Satz für den Bearbeiter. Sichtbar für alle, die das Objekt sehen dürfen: keine Preise oder Sätze.</param>
public sealed record Aufgabenauftrag(string Typ, string Schluessel, string Anlass, string Text)
{
    /// <summary>Rolle statt der Vorgabe des Typs bzw. Mandanten.</summary>
    public string? Rolle { get; init; }

    /// <summary>Zuständige Person (Benutzer-Id); die Rolle sieht die Aufgabe weiterhin in ihrer Gruppe.</summary>
    public Guid? Person { get; init; }

    /// <summary>Frist in Arbeitsstunden nach Betriebskalender ab jetzt; ohne Angabe die Vorgabe des Typs.</summary>
    public int? FristStunden { get; init; }

    /// <summary>Fester Kalendertag (z. B. Termin gegenüber dem Kunden, Prüffrist): fällig zum Arbeitsende dieses Tages. Geht vor.</summary>
    public DateOnly? FristTag { get; init; }
}

public enum Aufgabenstatus
{
    Offen,

    /// <summary>Jemand hat sie angenommen.</summary>
    InArbeit,

    /// <summary>Bis zur Wiedervorlage ausgeblendet.</summary>
    Zurueckgestellt,
    Erledigt,

    /// <summary>Vom System zurückgenommen, weil die Automatik ausgeschaltet wurde.</summary>
    Zurueckgezogen,
}

/// <summary>Aufgabe aus Sicht des Moduls, dem das Objekt gehört.</summary>
public sealed record Aufgabeninfo(Guid Id, string Typ, string Schluessel, string Anlass, string Text, Aufgabenstatus Status, string Rolle, string? Zustaendig, DateTimeOffset Frist);

/// <summary>
/// Aufgaben anlegen und erledigen (Kommando des Moduls <c>vorgang</c>) im aktiven Mandanten. Beides ist idempotent und läuft in einer
/// eigenen Transaktion: nach dem Sichern der Fachänderung aufrufen. Der Dienst ändert nie das Objekt selbst.
/// </summary>
public interface IAufgaben
{
    /// <summary>
    /// Legt die Aufgabe an oder findet die vorhandene zum selben Anlass. Hat das System sie erledigt, wird sie wieder geöffnet; hat ein
    /// Mensch sie erledigt, bleibt sie es.
    /// </summary>
    Task<Guid> AnlegenAsync(Aufgabenauftrag auftrag, CancellationToken ct = default);

    /// <summary>Erledigt die offenen Aufgaben zum Objekt, ohne Anlass alle dieses Typs. Ergebnis: Zahl der erledigten.</summary>
    Task<int> ErledigenAsync(string typ, string schluessel, string? anlass, string grund, CancellationToken ct = default);

    /// <summary>
    /// Hängt eine Notiz des angemeldeten Benutzers an die offenen Aufgaben des Typs zum Objekt, z. B. die Antwort auf eine Rückfrage. Ohne
    /// offene Aufgabe geschieht nichts. Ergebnis: Zahl der Aufgaben.
    /// </summary>
    Task<int> KommentierenAsync(string typ, string schluessel, string text, CancellationToken ct = default);

    /// <summary>Offene Aufgaben zu den Objekten, z. B. für einen Hinweis auf deren Seite.</summary>
    Task<IReadOnlyList<Aufgabeninfo>> OffeneAsync(string typ, IReadOnlyCollection<string> schluessel, CancellationToken ct = default);
}

/// <summary>Aufgabe, die nach Regel gerade offen sein soll (<see cref="IAufgabenquelle"/>).</summary>
/// <param name="Schluessel">Fachlicher Schlüssel des Objekts.</param>
/// <param name="Anlass">Wie bei <see cref="Aufgabenauftrag"/>.</param>
/// <param name="FristTag">Fester Kalendertag statt der Arbeitsstunden des Typs.</param>
/// <param name="Titel">Was zu tun ist, wenn der Name des Typs zu allgemein ist („Termin zusagen“); höchstens 60 Zeichen. Er darf sich ändern, ohne dass es eine neue Aufgabe wird.</param>
/// <param name="Bedarf">Bis wann der Kunde es braucht. Danach ordnet sich die Liste; die Frist der Aufgabe bleibt eigen.</param>
/// <param name="Person">Zuständige Person beim Anlegen; gibt es sie im Mandanten nicht (mehr), liegt die Aufgabe bei der Rolle.</param>
public sealed record Aufgabensoll(string Schluessel, string Anlass, string Text, DateOnly? FristTag = null, Guid? Person = null, string? Titel = null, DateOnly? Bedarf = null);

/// <summary>
/// Automatik, die Aufgaben aus dem Zustand der eigenen Daten ableitet: Das Modul sagt, welche Aufgaben jetzt offen sein sollen, der
/// Fristenwächter legt fehlende an und erledigt überholte. Dadurch gehen nach einem Stillstand keine Fälle verloren und keine doppelt
/// ein. Läuft im Systemkontext der Automatik, nur wenn sie im Mandanten eingeschaltet ist.
/// </summary>
[Erweiterungspunkt]
public interface IAufgabenquelle
{
    /// <summary>Kennung der Automatik im eigenen Manifest.</summary>
    string Automatik { get; }

    /// <summary>Kennung des Vorgangstyps im eigenen Manifest.</summary>
    string Typ { get; }

    /// <summary>Soll-Bestand; mit <paramref name="schluessel"/> nur für diese Objekte (auch solche, die es nicht mehr gibt).</summary>
    Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default);
}

/// <summary>Stößt den Abgleich einer <see cref="IAufgabenquelle"/> an, damit eine Änderung nicht auf den nächsten Durchlauf wartet.</summary>
public interface IAufgabenanstoss
{
    /// <summary>
    /// Nach dem Sichern aufrufen; kehrt sofort zurück und wirft nicht. Geht der Anstoß verloren (Neustart), holt der regelmäßige
    /// Durchlauf ihn nach. <paramref name="schluessel"/>: die geänderten Objekte, null = alle (Import, Zurücksetzen).
    /// </summary>
    void Anstossen(string mandant, string automatik, IReadOnlyCollection<string>? schluessel);
}
