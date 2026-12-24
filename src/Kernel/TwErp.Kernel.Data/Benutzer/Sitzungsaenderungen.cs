using System.Collections.Concurrent;

namespace TwErp.Kernel.Data.Benutzer;

/// <summary>
/// Merkt sich, wann ein Benutzer deaktiviert wurde oder ein neues Passwort bekam. Eine Sitzung, die davor zuletzt geprüft wurde, prüft
/// <see cref="Sitzung.PruefeAsync"/> bei der nächsten Anfrage gegen die Datenbank statt erst nach <see cref="AnmeldeOptionen.StempelPruefung"/>; der
/// geänderte Sicherheitsstempel beendet sie dort endgültig, auch wenn das Konto inzwischen wieder aktiv ist. Der Merkzettel liegt im Speicher (ein
/// Host je Installation): Nach einem Neustart gilt jede Sitzung einmal als ungeprüft.
/// </summary>
public sealed class Sitzungsaenderungen(TimeProvider zeit)
{
    private readonly long _start = zeit.GetUtcNow().ToUnixTimeSeconds();
    private readonly ConcurrentDictionary<Guid, long> _geaendert = new();

    /// <summary>Nach dem Speichern aufrufen: Alle Sitzungen des Benutzers werden bei ihrer nächsten Anfrage geprüft.</summary>
    public void Melde(Guid benutzer) => _geaendert[benutzer] = zeit.GetUtcNow().ToUnixTimeSeconds();

    /// <summary>Liegt die letzte Prüfung vor der Änderung oder in derselben Sekunde, zählt sie nicht mehr.</summary>
    public bool NeuPruefen(string? benutzer, DateTimeOffset geprueft) =>
        geprueft.ToUnixTimeSeconds() is var s && (s <= _start || (Guid.TryParse(benutzer, out var id) && _geaendert.TryGetValue(id, out var wann) && s <= wann));
}
