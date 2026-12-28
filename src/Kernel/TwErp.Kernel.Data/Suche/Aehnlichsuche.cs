using System.Data;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Suche;

namespace TwErp.Kernel.Data.Suche;

/// <summary>
/// Zweiter Versuch, wenn eine Suche genau nichts findet: „Halteplatten“ und „Haltplatte“ finden „Halteplatte“. Verglichen werden Trigramme gegen die <see cref="Suchspalte"/>, mit
/// demselben Index wie die genaue Suche. Nur für Wörter aus Buchstaben: Eine Nummer mit einer anderen Ziffer ist ein anderes Teil. Wer das nutzt, kennzeichnet die Treffer als ähnlich.
/// </summary>
public static class Aehnlichsuche
{
    /// <summary>Anteil gemeinsamer Trigramme. 0,5 verzeiht einen Tippfehler ab etwa acht Buchstaben; „Grundplatte“ ist keine „Halteplatte“ (0,41).</summary>
    private const string Schwelle = "0.5";

    private const int MindestLaenge = 5;

    private static readonly MethodInfo Aehnlich = typeof(NpgsqlTrigramsDbFunctionsExtensions).GetMethod(
        nameof(NpgsqlTrigramsDbFunctionsExtensions.TrigramsAreWordSimilar), [typeof(DbFunctions), typeof(string), typeof(string)])!;

    public static bool Geeignet(string wort)
    {
        ArgumentNullException.ThrowIfNull(wort);
        return wort.Length >= MindestLaenge && wort.All(char.IsLetter);
    }

    /// <summary>Lohnt der zweite Versuch? Ohne ein geeignetes Wort fände er nichts anderes.</summary>
    public static bool Moeglich(string? eingabe) => Suchtext.Woerter(eingabe).Any(Geeignet);

    /// <summary>Bedingung „die Suchspalte enthält das Wort oder ein ähnliches“; ungeeignete Wörter zählen genau.</summary>
    public static Expression<Func<T, bool>> InSpalte<T>(string wort, Expression<Func<T, string>> spalte)
    {
        ArgumentNullException.ThrowIfNull(spalte);
        var genau = Suchfilter.MitNummern(wort, spalte);
        if (!Geeignet(wort))
        {
            return genau;
        }
        // Eigenschaft statt Konstante: EF macht daraus einen SQL-Parameter.
        var gesucht = Expression.Property(Expression.Constant(new Suchwort(wort)), nameof(Suchwort.Wert));
        return genau.Oder(Expression.Lambda<Func<T, bool>>(Expression.Call(Aehnlich, Expression.Constant(EF.Functions), gesucht, spalte.Body), spalte.Parameters));
    }

    /// <summary>Führt die Abfrage mit der Schwelle dieser Suche aus. Sie gilt nur in der eigenen Transaktion, die Verbindung kommt unverändert in den Pool zurück.</summary>
    public static async Task<TErgebnis> MitSchwelleAsync<TErgebnis>(DbContext db, Func<Task<TErgebnis>> abfrage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(abfrage);
        await using var transaktion = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.Database.ExecuteSqlRawAsync($"select set_config('pg_trgm.word_similarity_threshold', '{Schwelle}', true)", ct);
        var ergebnis = await abfrage();
        await transaktion.CommitAsync(ct);
        return ergebnis;
    }

    private sealed record Suchwort(string Wert);
}
