using TwErp.Kernel.Mengen;

namespace TwErp.Auftrag.Domain;

/// <summary>Woher der Preis einer Position kommt, in der Reihenfolge des Vorrangs.</summary>
public enum Auftragspreisquelle
{
    /// <summary>Es gibt keinen; ein Mensch muss ihn eintragen.</summary>
    Keine,
    Angebot,

    /// <summary>Preisauskunft: Vereinbarung, Kundenliste oder Standardliste.</summary>
    Preisliste,
    Hand,

    /// <summary>Abruf: der Preis des Rahmens. Er geht allem vor, auch einem Preis von Hand.</summary>
    Rahmen,
}

/// <summary>Was ein Angebot für die bestellte Menge nennt. Die Staffelwahl kommt fertig aus dem Modul Angebot.</summary>
/// <param name="Kennung">„2000123/2“.</param>
/// <param name="Preis">Je <paramref name="Preiseinheit"/>; null = das Angebot nennt für diese Menge keinen.</param>
/// <param name="Hinweis">Menge zwischen zwei Staffeln.</param>
/// <param name="KeinPreis">Grund, z. B. unter der kleinsten Staffel.</param>
public sealed record Angebotsstand(string Kennung, DateOnly Vom, DateOnly GueltigBis, string? Index, decimal? Preis, int Preiseinheit, string? Hinweis = null, string? KeinPreis = null);

/// <summary>Antwort der Preisauskunft zum Bestelleingang.</summary>
/// <param name="Betrag">Je <paramref name="Preiseinheit"/>; null = keiner.</param>
public sealed record Auskunftsstand(decimal? Betrag, int Preiseinheit, string? Herkunft, string? KeinPreis);

/// <param name="Angebot">Das Angebot, dessen Preis gilt.</param>
/// <param name="Hinweise">Was der Vertrieb dazu wissen muss; sie nennen Preise.</param>
public sealed record Preiswahl(Auftragspreisquelle Quelle, decimal? Betrag, int Preiseinheit, string? Herkunft, string? KeinPreis, Angebotsstand? Angebot, IReadOnlyList<string> Hinweise);

/// <summary>
/// Gültiges Angebot vor Kundenpreis vor Standard (Konzept Auftrag, 4.2). Es zählt der Tag des Bestelleingangs; ein Liefertermin kommt in der Rechnung nicht vor, und eine Uhr liest sie nicht.
/// </summary>
public static class Preisfindung
{
    /// <param name="angebote">Das jüngste zuerst.</param>
    public static Preiswahl Waehle(DateOnly eingang, string? index, IReadOnlyList<Angebotsstand> angebote, Auskunftsstand auskunft)
    {
        ArgumentNullException.ThrowIfNull(angebote);
        ArgumentNullException.ThrowIfNull(auskunft);
        var gueltig = angebote.Where(a => Gilt(a, eingang, index)).ToList();
        if (gueltig.Find(a => a.Preis is not null) is { } bestes)
        {
            List<string> hinweise = bestes.Hinweis is { } h ? [h] : [];
            if (auskunft.Betrag is { } liste && Jeweils(liste, auskunft.Preiseinheit) != Jeweils(bestes.Preis!.Value, bestes.Preiseinheit))
            {
                hinweise.Add($"Aus der Preisliste wären es {Preis(liste, auskunft.Preiseinheit)}; es gilt das Angebot.");
            }
            return new(Auftragspreisquelle.Angebot, bestes.Preis, bestes.Preiseinheit, $"Angebot {bestes.Kennung}, gültig bis {Auftragsregeln.Tag(bestes.GueltigBis)}", null, bestes, hinweise);
        }
        List<string> warum = [];
        if (gueltig is [var ohne, ..])
        {
            warum.Add($"Angebot {ohne.Kennung}: {ohne.KeinPreis ?? "nennt für diese Menge keinen Preis."}");
        }
        else if (angebote.FirstOrDefault(a => a.Vom <= eingang && a.GueltigBis < eingang && GleicherIndex(a.Index, index)) is { } alt)
        {
            warum.Add($"Angebot {alt.Kennung} galt nur bis {Auftragsregeln.Tag(alt.GueltigBis)}{(alt.Preis is { } p ? $", Angebotspreis {Preis(p, alt.Preiseinheit)}" : "")}{(auskunft.Betrag is { } b ? $", Preis heute {Preis(b, auskunft.Preiseinheit)}" : "")}.");
        }
        else if (angebote.FirstOrDefault(a => a.Vom <= eingang && a.GueltigBis >= eingang) is { } anderer)
        {
            warum.Add($"Angebot {anderer.Kennung} gilt für Index {anderer.Index ?? "–"}, bestellt ist Index {index ?? "–"}. Den neuen Index bewerten lassen.");
        }
        return auskunft.Betrag is { } betrag
            ? new(Auftragspreisquelle.Preisliste, betrag, auskunft.Preiseinheit, auskunft.Herkunft, null, null, warum)
            : new(Auftragspreisquelle.Keine, null, auskunft.Preiseinheit, null, auskunft.KeinPreis ?? "Es gibt keinen Preis.", null, warum);
    }

    /// <summary>Am Tag des Eingangs ausgegeben und nicht abgelaufen, für denselben Zeichnungsindex. Der letzte Tag zählt mit.</summary>
    public static bool Gilt(Angebotsstand angebot, DateOnly eingang, string? index)
    {
        ArgumentNullException.ThrowIfNull(angebot);
        return angebot.Vom <= eingang && eingang <= angebot.GueltigBis && GleicherIndex(angebot.Index, index);
    }

    private static bool GleicherIndex(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

    private static decimal Jeweils(decimal preis, int preiseinheit) => preis / preiseinheit;

    private static string Preis(decimal preis, int preiseinheit) => $"{Auftragsregeln.Betrag(preis)}\u00a0€{(preiseinheit == 1 ? "" : $" je {preiseinheit}")}";
}

/// <param name="Warenwert">Alle Positionen, auch Einmalkosten, ohne Zuschläge.</param>
public sealed record Summen(decimal Warenwert, decimal Netto, decimal? Steuer, decimal? Endbetrag);

/// <summary>Summe des Auftrags aus den schon gerundeten Positionswerten.</summary>
public static class Auftragssumme
{
    /// <returns>null, solange ein Preis fehlt.</returns>
    public static Summen? Berechne(IEnumerable<decimal?> werte, decimal zuschlaege, decimal? steuersatz)
    {
        ArgumentNullException.ThrowIfNull(werte);
        var summe = 0m;
        foreach (var w in werte)
        {
            if (w is not { } wert)
            {
                return null;
            }
            summe += wert;
        }
        var netto = summe + zuschlaege;
        var steuer = steuersatz is { } satz ? Geldrundung.Cent(netto * satz / 100m) : (decimal?)null;
        return new(summe, netto, steuer, netto + steuer);
    }
}
