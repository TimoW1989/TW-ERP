using System.Linq.Expressions;

namespace TwErp.Kernel.Listen;

/// <summary>Erlaubte Sortierfelder einer Liste, für die Prüfung der Anfrage.</summary>
public interface IListensortierung
{
    /// <summary>JSON-Namen der Zeilenfelder: ist ein Feld für den Benutzer verborgen, darf er auch nicht danach sortieren.</summary>
    IReadOnlyCollection<string> Felder { get; }
}

/// <summary>
/// Sortierung einer Liste: benannte Felder und immer ein eindeutiger Nachrang (Id) in derselben Richtung. Ohne ihn dürfte die
/// Datenbank gleiche Werte bei jeder Abfrage anders ordnen – eine Zeile stünde dann auf zwei Seiten und eine andere auf keiner.
/// </summary>
public sealed class Listensortierung<T>(string vorgabe, Expression<Func<T, Guid>> nachrang) : IListensortierung
{
    private readonly Dictionary<string, Func<IQueryable<T>, bool, IOrderedQueryable<T>>> _felder = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Felder => _felder.Keys;

    /// <summary>Eindeutiger Schlüssel der Zeile.</summary>
    public Expression<Func<T, Guid>> Nachrang => nachrang;

    /// <summary>
    /// Feld aufnehmen; <paramref name="feld"/> ist der JSON-Name in der Zeile. <paramref name="leer"/>: Zeilen ohne Wert stehen immer am Ende.
    /// <paramref name="gleichstand"/>: Reihenfolge gleicher Werte, wenn der Benutzer sie wiedererkennen soll; die Id hängt nur davon ab, was zuerst angelegt wurde.
    /// </summary>
    public Listensortierung<T> Mit<TWert>(string feld, Expression<Func<T, TWert>> wert, Expression<Func<T, bool>>? leer = null, Func<IOrderedQueryable<T>, IOrderedQueryable<T>>? gleichstand = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(feld);
        _felder.Add(feld, (q, absteigend) =>
        {
            var sortiert = leer is null
                ? absteigend ? q.OrderByDescending(wert) : q.OrderBy(wert)
                : absteigend ? q.OrderBy(leer).ThenByDescending(wert) : q.OrderBy(leer).ThenBy(wert);
            return gleichstand is null ? sortiert : gleichstand(sortiert);
        });
        return this;
    }

    /// <summary>
    /// Sortiert nach <paramref name="sortierung"/>, ohne Angabe nach <paramref name="eigene"/> bzw. der Vorgabe der Liste. Unbekannte
    /// Felder hat <see cref="Listenschutz"/> schon abgelehnt.
    /// </summary>
    public IQueryable<T> Anwenden(IQueryable<T> abfrage, string? sortierung, Func<IQueryable<T>, IOrderedQueryable<T>>? eigene = null)
    {
        ArgumentNullException.ThrowIfNull(abfrage);
        if (string.IsNullOrEmpty(sortierung) && eigene is not null)
        {
            return eigene(abfrage).ThenBy(nachrang);
        }
        var (feld, absteigend) = Listenanfrage.Sortierfeld(string.IsNullOrEmpty(sortierung) ? vorgabe : sortierung);
        var sortiert = _felder[feld](abfrage, absteigend);
        return absteigend ? sortiert.ThenByDescending(nachrang) : sortiert.ThenBy(nachrang);
    }
}
