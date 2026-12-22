using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Listen;

namespace TwErp.Kernel.Data.Listen;

/// <summary>Lädt eine Seite einer Liste aus der Datenbank: sortiert, begrenzt und mit Trefferzahl.</summary>
public static class Listenabruf
{
    /// <summary>Ab so vielen übersprungenen Zeilen lohnt die zweite Abfrage.</summary>
    private const int TiefAb = 1000;

    /// <summary>
    /// <paramref name="treffer"/> ist der gefilterte Bestand, <paramref name="gesamt"/> der Bestand ohne Suche und Filter (dieselbe Abfrage,
    /// wenn nichts gefiltert ist). <paramref name="laden"/> bekommt nur noch die Zeilen der Seite: hier stehen <c>Include</c> oder eine
    /// Projektion auf die gezeigten Spalten. <paramref name="eigene"/>: Reihenfolge ohne Angabe des Benutzers, wenn sie kein Zeilenfeld ist.
    /// </summary>
    public static async Task<Listenseite<TZeile>> SeiteAsync<T, TZeile>(
        this IQueryable<T> treffer,
        IQueryable<T> gesamt,
        Listenanfrage anfrage,
        Listensortierung<T> sortierung,
        Func<IQueryable<T>, IQueryable<TZeile>> laden,
        CancellationToken ct,
        Func<IQueryable<T>, IOrderedQueryable<T>>? eigene = null)
    {
        ArgumentNullException.ThrowIfNull(treffer);
        ArgumentNullException.ThrowIfNull(anfrage);
        ArgumentNullException.ThrowIfNull(sortierung);
        ArgumentNullException.ThrowIfNull(laden);
        var seite = sortierung.Anwenden(treffer, anfrage.Sortierung, eigene).Skip(anfrage.Uebersprungen).Take(anfrage.Zeilen);
        if (anfrage.Uebersprungen >= TiefAb)
        {
            // Weit hinten: erst nur die Schlüssel der Seite (aus dem Index), sonst läse die Datenbank jede übersprungene Zeile ganz.
            var schluessel = await seite.Select(sortierung.Nachrang).ToListAsync(ct);
            seite = sortierung.Anwenden(treffer.Where(In(sortierung.Nachrang, schluessel)), anfrage.Sortierung, eigene);
        }
        var zeilen = await laden(seite).ToListAsync(ct);
        // Eine nicht volle Seite ist die letzte: ihre Zeilen ergeben die Trefferzahl ohne zweite Abfrage.
        var letzte = zeilen.Count < anfrage.Zeilen && (zeilen.Count > 0 || anfrage.Seitennummer == 1);
        var anzahl = letzte ? anfrage.Uebersprungen + zeilen.Count : await treffer.CountAsync(ct);
        return new Listenseite<TZeile>(zeilen, anzahl, ReferenceEquals(treffer, gesamt) ? anzahl : await gesamt.CountAsync(ct), anfrage.Seitennummer, anfrage.Zeilen);
    }

    private static Expression<Func<T, bool>> In<T>(Expression<Func<T, Guid>> schluessel, List<Guid> werte)
    {
        Expression<Func<List<Guid>>> liste = () => werte;
        return Expression.Lambda<Func<T, bool>>(Expression.Call(liste.Body, nameof(List<Guid>.Contains), null, schluessel.Body), schluessel.Parameters);
    }
}
