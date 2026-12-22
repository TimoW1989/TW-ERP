using TwErp.Kernel.Mengen;

namespace TwErp.Material.Domain;

/// <summary>
/// Rest einer Charge = Entstehung − Verwendung in Folgechargen. Ausdrücklich „nicht verwendet“ und kein Lagerbestand:
/// Entnahmen ohne Folgecharge kennt erst das Modul <c>lager</c>. Bei überbuchten Chargen (Altbestand, begründete
/// Messdifferenz) ist der Rest negativ.
/// </summary>
/// <param name="Menge">Entstehungsmenge in der Einheit der Charge.</param>
/// <param name="MasseKg">Masse bei Entstehung.</param>
/// <param name="VerwendetKg">Summe der Bezüge aller Folgechargen.</param>
public sealed record Chargenrest(decimal Menge, decimal MasseKg, decimal VerwendetKg)
{
    public decimal NichtVerwendetKg => MasseKg - VerwendetKg;

    /// <summary>Rest in der Einheit der Charge (anteilig nach Masse), auf die gespeicherten sechs Stellen.</summary>
    public decimal NichtVerwendeteMenge => MasseKg > 0m ? Chargenverwendung.Gerundet(Menge * NichtVerwendetKg / MasseKg) : 0m;

    public bool Ueberbucht => VerwendetKg > MasseKg;
}

/// <summary>Zulässige Verwendung: Masse, wie sie gespeichert wird, und der Grund, falls die Eltern-Charge damit überbucht ist.</summary>
public sealed record Verwendungsbefund(decimal MasseKg, bool Ueberbucht, string? Grund);

/// <summary>
/// Eine Charge lässt sich nicht öfter verwenden, als sie entstanden ist: die Summe aller Bezüge bleibt ≤ Masse bei
/// Entstehung. Mehr geht nur mit Begründung (z. B. Messdifferenz, Stange länger als berechnet).
/// </summary>
public static class Chargenverwendung
{
    public const int GrundMaxLaenge = 200;

    /// <summary>Bis 1 g gilt als Rundung beim Umrechnen (m → kg) und wird auf den Rest gekürzt statt abgewiesen.</summary>
    public const decimal RundungKg = 0.001m;

    /// <summary>Genauigkeit gespeicherter Mengen und Massen (<c>numeric(18,6)</c>).</summary>
    public static decimal Gerundet(decimal wert) => Math.Round(wert, 6, MidpointRounding.AwayFromZero);

    /// <summary>Prüft einen Bezug gegen den Rest der Eltern-Charge.</summary>
    /// <param name="charge">Nummer der Eltern-Charge (für die Meldung).</param>
    /// <param name="entstehungKg">Masse der Eltern-Charge bei Entstehung.</param>
    /// <param name="andereKg">Summe aller übrigen Bezüge auf die Eltern-Charge.</param>
    /// <param name="neuKg">Masse dieses Bezugs.</param>
    /// <param name="grund">Begründung für einen Überverbrauch.</param>
    /// <param name="bisherKg">Gespeicherte Masse desselben Bezugs beim Ändern, sonst null.</param>
    /// <param name="bisherGrund">Gespeicherte Begründung desselben Bezugs.</param>
    public static Ergebnis<Verwendungsbefund> Pruefe(string charge, decimal entstehungKg, decimal andereKg, decimal neuKg, string? grund,
        decimal? bisherKg = null, string? bisherGrund = null)
    {
        var neu = Gerundet(neuKg);
        var rest = entstehungKg - andereKg;
        if (neu <= rest)
        {
            return Ergebnis.Gut(new Verwendungsbefund(neu, false, null));
        }
        if (rest > 0m && neu - rest <= RundungKg)
        {
            return Ergebnis.Gut(new Verwendungsbefund(rest, false, null));
        }
        var text = string.IsNullOrWhiteSpace(grund) ? null : grund.Trim();
        if (text is { Length: > GrundMaxLaenge })
        {
            return Ergebnis.Schlecht<Verwendungsbefund>($"Die Begründung darf höchstens {GrundMaxLaenge} Zeichen haben.");
        }
        // Altbestand (vor der Prüfung überbucht, ohne Grund) bleibt änderbar, solange der Bezug nicht wächst.
        if (text is not null || (bisherKg is { } b && neu <= b && bisherGrund is null))
        {
            return Ergebnis.Gut(new Verwendungsbefund(neu, true, text));
        }
        return Ergebnis.Schlecht<Verwendungsbefund>(
            $"Von Charge {charge} sind {Z(Math.Max(0m, rest))} kg von {Z(entstehungKg)} kg noch nicht verwendet; {Z(neu)} kg sind {Z(neu - Math.Max(0m, rest))} kg zu viel. "
            + "Menge verringern oder den Überverbrauch begründen (z. B. Messdifferenz).");
    }

    /// <summary>Hinweis, wenn eine Folgecharge schwerer ist als alles, was in sie eingegangen ist; sonst null.</summary>
    public static string? SchwererAlsEinsatz(decimal masseKg, decimal einsatzKg, bool hatEltern) =>
        hatEltern && masseKg - einsatzKg > RundungKg
            ? $"Die Charge ist mit {Z(masseKg)} kg schwerer als die eingesetzte Menge ({Z(einsatzKg)} kg, {Z(masseKg - einsatzKg)} kg mehr). Menge, Maße und Eltern-Chargen prüfen."
            : null;

    private static string Z(decimal kg) => Chargentexte.Z(kg, 3);
}
