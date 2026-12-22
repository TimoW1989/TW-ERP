using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Suche;

namespace TwErp.Kernel.Data.Suche;

/// <summary>
/// <see cref="Suchtext"/> als Datenbankabfrage: je Wort <c>replace(…feld…) ILIKE @muster ESCAPE '\'</c> über alle Felder.
/// Suchwörter gehen nur als Parameter in das SQL, LIKE-Sonderzeichen sind maskiert; Mandantenfilter bleiben unberührt.
/// </summary>
public static class Suchfilter
{
    private static readonly MethodInfo Ersetzen = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;

    private static readonly MethodInfo ILike = typeof(NpgsqlDbFunctionsExtensions).GetMethod(
        nameof(NpgsqlDbFunctionsExtensions.ILike), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    /// <summary>Nur Zeilen, in denen jedes Suchwort in mindestens einem Feld vorkommt; leere Eingabe filtert nicht.</summary>
    public static IQueryable<T> Suche<T>(this IQueryable<T> abfrage, string? eingabe, params Expression<Func<T, string?>>[] felder)
    {
        ArgumentNullException.ThrowIfNull(abfrage);
        return Suchtext.Woerter(eingabe).Aggregate(abfrage, (a, wort) => a.Where(Passt(wort, felder)));
    }

    /// <summary>Bedingung „ein Feld enthält das Wort“; <paramref name="wort"/> kommt aus <see cref="Suchtext.Woerter"/>.</summary>
    public static Expression<Func<T, bool>> Passt<T>(string wort, params Expression<Func<T, string?>>[] felder)
    {
        ArgumentNullException.ThrowIfNull(felder);
        var zeile = Expression.Parameter(typeof(T), "x");
        // Zugriff auf eine Eigenschaft statt Konstante: EF macht daraus einen SQL-Parameter.
        Expression muster = Expression.Property(Expression.Constant(new Suchmuster(Suchtext.Muster(wort))), nameof(Suchmuster.Wert));
        Expression? alle = null;
        foreach (var feld in felder)
        {
            Expression text = Expression.Coalesce(new Tausch(feld.Parameters[0], zeile).Visit(feld.Body), Expression.Constant(""));
            foreach (var weg in Suchtext.Unbeachtet)
            {
                text = Expression.Call(text, Ersetzen, Expression.Constant(weg), Expression.Constant(""));
            }
            foreach (var (alt, neu) in Suchtext.Gleichgesetzt)
            {
                text = Expression.Call(text, Ersetzen, Expression.Constant(alt), Expression.Constant(neu));
            }
            var treffer = Expression.Call(ILike, Expression.Constant(EF.Functions), text, muster, Expression.Constant("\\"));
            alle = alle is null ? treffer : Expression.OrElse(alle, treffer);
        }
        return Expression.Lambda<Func<T, bool>>(alle ?? Expression.Constant(false), zeile);
    }

    /// <summary>Verknüpft zwei Bedingungen mit ODER (z. B. eigenes Feld oder Treffer in einer anderen Tabelle).</summary>
    public static Expression<Func<T, bool>> Oder<T>(this Expression<Func<T, bool>> links, Expression<Func<T, bool>> rechts)
    {
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(rechts);
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(links.Body, new Tausch(rechts.Parameters[0], links.Parameters[0]).Visit(rechts.Body)), links.Parameters[0]);
    }

    private sealed record Suchmuster(string Wert);

    private sealed class Tausch(ParameterExpression alt, ParameterExpression neu) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == alt ? neu : base.VisitParameter(node);
    }
}
