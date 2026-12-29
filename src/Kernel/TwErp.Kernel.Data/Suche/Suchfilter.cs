using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Suche;

namespace TwErp.Kernel.Data.Suche;

/// <summary>
/// <see cref="Suchtext"/> als Datenbankabfrage: je Wort <c>replace(…feld…) ILIKE @muster ESCAPE '\'</c> über alle Felder.
/// Suchwörter gehen nur als Parameter in das SQL, LIKE-Sonderzeichen sind maskiert; Mandantenfilter bleiben unberührt.
/// Große Tabellen haben stattdessen eine <see cref="Suchspalte"/> (<see cref="InSpalte{T}"/>).
/// </summary>
public static class Suchfilter
{
    private static readonly MethodInfo Ersetzen = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;

    private static readonly MethodInfo ILike = typeof(NpgsqlDbFunctionsExtensions).GetMethod(
        nameof(NpgsqlDbFunctionsExtensions.ILike), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    private static readonly MethodInfo Like = typeof(DbFunctionsExtensions).GetMethod(
        nameof(DbFunctionsExtensions.Like), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    /// <summary>Nur Zeilen, in denen jedes Suchwort in mindestens einem Feld vorkommt; leere Eingabe filtert nicht.</summary>
    public static IQueryable<T> Suche<T>(this IQueryable<T> abfrage, string? eingabe, params Expression<Func<T, string?>>[] felder)
    {
        ArgumentNullException.ThrowIfNull(abfrage);
        return Suchtext.Woerter(eingabe).Aggregate(abfrage, (a, wort) => a.Where(Passt(wort, felder)));
    }

    /// <summary>Bedingung „ein Feld enthält das Wort“; <paramref name="wort"/> kommt aus <see cref="Suchtext.Woerter"/>.</summary>
    public static Expression<Func<T, bool>> Passt<T>(string wort, params Expression<Func<T, string?>>[] felder) => Passt(Muster(wort), felder);

    /// <summary>Wie <see cref="Passt{T}(string, Expression{Func{T, string}}[])"/>, aber nur wie getippt: zum Ordnen vieler Treffer, wo jede weitere Schreibweise je Zeile kostet.</summary>
    public static Expression<Func<T, bool>> PasstWieGetippt<T>(string wort, params Expression<Func<T, string?>>[] felder) => Passt([Parameter(wort)], felder);

    private static Expression<Func<T, bool>> Passt<T>(List<Expression> muster, Expression<Func<T, string?>>[] felder)
    {
        ArgumentNullException.ThrowIfNull(felder);
        var zeile = Expression.Parameter(typeof(T), "x");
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
            foreach (var m in muster)
            {
                var treffer = Expression.Call(ILike, Expression.Constant(EF.Functions), text, m, Expression.Constant("\\"));
                alle = alle is null ? treffer : Expression.OrElse(alle, treffer);
            }
        }
        return Expression.Lambda<Func<T, bool>>(alle ?? Expression.Constant(false), zeile);
    }

    /// <summary>Bedingung „die Suchspalte (<see cref="Suchspalte"/>) enthält das Wort“; ab drei Zeichen mit Trigramm-Index.</summary>
    public static Expression<Func<T, bool>> InSpalte<T>(string wort, Expression<Func<T, string>> spalte)
    {
        ArgumentNullException.ThrowIfNull(spalte);
        var treffer = Muster(wort).Select(m => (Expression)Expression.Call(Like, Expression.Constant(EF.Functions), spalte.Body, m, Expression.Constant("\\")));
        return Expression.Lambda<Func<T, bool>>(treffer.Aggregate(Expression.OrElse), spalte.Parameters);
    }

    /// <summary>Wie <see cref="InSpalte{T}"/>, dazu Kennungen mit anderen Bindestrichen und Punkten (<see cref="Suchtext.Kennungen"/>).</summary>
    public static Expression<Func<T, bool>> MitKennungen<T>(string wort, Expression<Func<T, string>> spalte) =>
        Suchtext.Kennungen(wort).Skip(1).Aggregate(InSpalte(wort, spalte), (bisher, form) => bisher.Oder(InSpalte(form, spalte)));

    /// <summary>Wie <see cref="InSpalte{T}"/>, dazu Nummern in jeder Gliederung („B2027002“ findet „B-2027-002“), wenn die Spalte sie auch ohne Trennzeichen führt (<see cref="Suchspalte.OhneTrennzeichen"/>).</summary>
    public static Expression<Func<T, bool>> MitNummern<T>(string wort, Expression<Func<T, string>> spalte) =>
        Suchtext.OhneTrennzeichen(wort) is { } frei && frei != wort ? InSpalte(wort, spalte).Oder(InSpalte(frei, spalte)) : InSpalte(wort, spalte);

    /// <summary>
    /// Bedingung „steht so in der Suchspalte, wie es getippt ist“, um genaue Treffer nach vorn zu ordnen: „masse“ findet auch „Maße“, „Masse“ steht davor.
    /// Null, wenn kein Wort eine andere Schreibweise hat (<see cref="Umlaute"/>).
    /// </summary>
    public static Expression<Func<T, bool>>? WieGetippt<T>(string? eingabe, Expression<Func<T, string>> spalte)
    {
        ArgumentNullException.ThrowIfNull(spalte);
        Expression? alle = null;
        foreach (var wort in Suchtext.Woerter(eingabe).Where(w => Umlaute.Schreibweisen(w).Count > 1))
        {
            var genau = Expression.Call(Like, Expression.Constant(EF.Functions), spalte.Body, Parameter(wort), Expression.Constant("\\"));
            alle = alle is null ? genau : Expression.AndAlso(alle, genau);
        }
        return alle is null ? null : Expression.Lambda<Func<T, bool>>(alle, spalte.Parameters);
    }

    /// <summary>Verknüpft zwei Bedingungen mit ODER (z. B. eigenes Feld oder Treffer in einer anderen Tabelle).</summary>
    public static Expression<Func<T, bool>> Oder<T>(this Expression<Func<T, bool>> links, Expression<Func<T, bool>> rechts)
    {
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(rechts);
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(links.Body, new Tausch(rechts.Parameters[0], links.Parameters[0]).Visit(rechts.Body)), links.Parameters[0]);
    }

    /// <summary>LIKE-Muster des Wortes und seiner gleichbedeutenden Formen.</summary>
    private static List<Expression> Muster(string wort) =>
        [.. Fachbegriffe.Suchformen(wort).Select(Parameter)];

    /// <summary>Zugriff auf eine Eigenschaft statt Konstante: EF macht daraus einen SQL-Parameter.</summary>
    private static Expression Parameter(string wort) => Expression.Property(Expression.Constant(new Suchmuster(Suchtext.Muster(wort))), nameof(Suchmuster.Wert));

    private sealed record Suchmuster(string Wert);

    private sealed class Tausch(ParameterExpression alt, ParameterExpression neu) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == alt ? neu : base.VisitParameter(node);
    }
}
