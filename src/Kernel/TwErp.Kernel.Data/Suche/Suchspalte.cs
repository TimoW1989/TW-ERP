using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TwErp.Kernel.Suche;

namespace TwErp.Kernel.Data.Suche;

/// <summary>
/// Suchspalte großer Tabellen: alle durchsuchten Felder in der Vergleichsform von <see cref="Suchtext"/>, von der Datenbank berechnet
/// (<c>GENERATED ALWAYS … STORED</c>, kann also nie veralten), mit Trigramm-Index. Eine Suche ist damit ein <c>LIKE '%wort%'</c> auf einer
/// Spalte statt je Feld zehnmal <c>replace</c> auf jeder Zeile. Die Felder trennt ein Zeilenumbruch: er kommt in keinem Suchwort vor,
/// ein Wort findet also nie über zwei Felder hinweg. Kleinschreibung nach der Sortierfolge der Datenbank.
/// </summary>
public static class Suchspalte
{
    /// <summary>Ausdruck der berechneten Spalte über <paramref name="spalten"/> (Spaltennamen; ohne Benutzereingaben).</summary>
    public static string Ausdruck(params string[] spalten)
    {
        ArgumentNullException.ThrowIfNull(spalten);
        // translate ersetzt Zeichen für Zeichen: erst die gleichgesetzten, die übrigen ohne Gegenstück fallen weg.
        var von = string.Concat(Suchtext.Gleichgesetzt.Select(g => g.Alt)) + string.Concat(Suchtext.Unbeachtet);
        var nach = string.Concat(Suchtext.Gleichgesetzt.Select(g => g.Neu));
        var text = string.Join(" || E'\\n' || ", spalten.Select(s => $"coalesce({s}, '')"));
        return $"lower(translate({text}, {Literal(von)}, {Literal(nach)}))";
    }

    /// <summary>Eine Nummer ohne ihre Trennzeichen, als weiteres Feld der Suchspalte; gefunden mit <see cref="Suchfilter.MitNummern{T}"/>.</summary>
    public static string OhneTrennzeichen(string spalte) => $"translate({spalte}, '{Suchtext.Trennzeichen}', '')";

    /// <summary>Berechnete Spalte samt Index am Modell; die Erweiterung <c>pg_trgm</c> legt die Kern-Migration an.</summary>
    public static void HatSuchspalte<T>(this EntityTypeBuilder<T> entitaet, System.Linq.Expressions.Expression<Func<T, string>> spalte, params string[] spalten)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(entitaet);
        ArgumentNullException.ThrowIfNull(spalte);
        entitaet.Property(spalte).HasComputedColumnSql(Ausdruck(spalten), stored: true).IsRequired();
        var name = ((System.Linq.Expressions.MemberExpression)spalte.Body).Member.Name;
        entitaet.HasIndex(name).HasMethod("gin").HasOperators("gin_trgm_ops");
    }

    /// <summary>Sonderzeichen in der Form <c>U&amp;'\00d8'</c>: in der Migration lesbar und unabhängig vom Zeichensatz der Datei.</summary>
    private static string Literal(string text) =>
        "U&'" + string.Concat(text.Select(z => z is >= ' ' and <= '~' and not '\'' and not '\\' ? z.ToString() : $"\\{(int)z:x4}")) + "'";
}
