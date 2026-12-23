using System.Globalization;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Domain;

/// <summary>Wo ein Zuschlag im Beleg steht.</summary>
public enum Zuschlagsort
{
    /// <summary>Zeile im Summenblock; nur sie zählt.</summary>
    Summe,

    /// <summary>Unter einer Alternative oder optionalen Position: Der Kunde soll wissen, was dort dazukommt.</summary>
    Position,

    /// <summary>Satz nach den Positionen, wenn es keine Summe gibt.</summary>
    Text,
}

/// <summary>Zuschlag, wie ihn das Angebot nennt; wird mit der Version gespeichert.</summary>
/// <param name="Betrag">Gesetzt bei <see cref="Zuschlagsort.Summe"/>.</param>
/// <param name="Position">Nummer der Position, zu der er gehört.</param>
/// <param name="Mindermenge">Nennt den Mindestauftragswert des Kunden; am Bildschirm nur mit dem Recht darauf.</param>
public sealed record Angebotszuschlag(Zuschlagsort Ort, string Text, string TextEn, decimal? Betrag = null, int? Position = null, bool Mindermenge = false);

/// <summary>Übersetzt die Belegregeln der Preise in Zeilen und Sätze des Angebots; gerechnet wird hier nichts.</summary>
public static class Angebotszuschlaege
{
    /// <summary>Zeilen des Summenblocks: „Energiezuschlag 2,5 % auf den Warenwert“.</summary>
    public static IEnumerable<Angebotszuschlag> Zeilen(Belegregeln regeln)
    {
        ArgumentNullException.ThrowIfNull(regeln);
        return regeln.Zeilen.Select(z =>
        {
            if (z.Art == Zuschlagsart.Mindermenge)
            {
                var (de, en) = regeln.Mindestauftragswert is { } m ? ($" (Mindestauftragswert {Euro(m.BetragEuro)})", $" (minimum order value {EuroEn(m.BetragEuro)})") : ("", "");
                return new Angebotszuschlag(Zuschlagsort.Summe, z.Bezeichnung + de, NameEn(z.Art) + en, z.Betrag, Mindermenge: true);
            }
            var satz = regeln.Saetze.FirstOrDefault(s => s.Art == z.Art && s.Position == z.Position);
            return new(Zuschlagsort.Summe, z.Bezeichnung + (satz is null ? "" : " " + Satz(satz)) + (z.Position is { } p ? $" zu Position {p}" : ""),
                NameEn(z.Art) + (satz is null ? "" : " " + SatzEn(satz)) + (z.Position is { } q ? $" for item {q}" : ""), z.Betrag, z.Position);
        });
    }

    /// <summary>Sätze statt Beträgen, wenn der Kunde die Menge erst wählt.</summary>
    /// <param name="kleinsterWert">Kleinster Wert, den der Kunde bestellen kann; der Mindestauftragswert steht nur da, wenn er greifen kann.</param>
    public static IEnumerable<Angebotszuschlag> Saetze(Belegregeln regeln, decimal kleinsterWert)
    {
        ArgumentNullException.ThrowIfNull(regeln);
        foreach (var s in regeln.Saetze)
        {
            yield return new(Zuschlagsort.Text, $"{s.Bezeichnung}{(s.Position is { } p ? $" zu Position {p}" : "")}: {Satz(s)}.", $"{NameEn(s.Art)}{(s.Position is { } q ? $" for item {q}" : "")}: {SatzEn(s)}.", Position: s.Position);
        }
        if (regeln.Mindestauftragswert is { } m && kleinsterWert < m.BetragEuro)
        {
            yield return new(Zuschlagsort.Text,
                $"Mindestauftragswert {Euro(m.BetragEuro)} netto: Liegt der Warenwert darunter, {(m.PauschaleEuro is { } pauschale ? $"berechnen wir {Euro(pauschale)} Mindermengenzuschlag" : "berechnen wir die Differenz als Mindermengenzuschlag")}.",
                $"Minimum order value {EuroEn(m.BetragEuro)} net: for goods below this value we charge {(m.PauschaleEuro is { } fix ? EuroEn(fix) : "the difference")} as a small order surcharge.", Mindermenge: true);
        }
    }

    /// <summary>Was zu Positionen dazukommt, die nicht in die Summe zählen; Zuschläge auf den ganzen Beleg nennt nur die Summe.</summary>
    public static IEnumerable<Angebotszuschlag> AnPositionen(Belegregeln regeln)
    {
        ArgumentNullException.ThrowIfNull(regeln);
        return regeln.Saetze.Where(s => s.Position is not null).Select(s =>
        {
            var betrag = regeln.Zeilen.FirstOrDefault(z => z.Art == s.Art && z.Position == s.Position)?.Betrag;
            return new Angebotszuschlag(Zuschlagsort.Position, $"zuzüglich {s.Bezeichnung} {Satz(s)}{(betrag is { } b ? $" = {Euro(b)}" : "")}", $"plus {NameEn(s.Art).ToLowerInvariant()} {SatzEn(s)}{(betrag is { } c ? $" = {EuroEn(c)}" : "")}", Position: s.Position);
        });
    }

    private static string Satz(Zuschlagssatz s) => s.Bezug switch
    {
        Zuschlagsbezug.JeKg => $"{EuroGenau(s.Wert)} je kg",
        Zuschlagsbezug.Prozent => $"{Angebotstext.Zahl(s.Wert)}\u00a0% auf den {(s.Position is null ? "Warenwert" : "Positionswert")}",
        Zuschlagsbezug.JeStueck => $"{EuroGenau(s.Wert)} je Zuschnitt",
        _ => $"{EuroGenau(s.Wert)} je Position",
    };

    private static string SatzEn(Zuschlagssatz s) => s.Bezug switch
    {
        Zuschlagsbezug.JeKg => $"{EuroGenauEn(s.Wert)} per kg",
        Zuschlagsbezug.Prozent => $"{s.Wert.ToString("0.####", CultureInfo.InvariantCulture)}\u00a0% of the {(s.Position is null ? "value of goods" : "item value")}",
        Zuschlagsbezug.JeStueck => $"{EuroGenauEn(s.Wert)} per cut piece",
        _ => $"{EuroGenauEn(s.Wert)} per item",
    };

    /// <summary>Der Belegtext einer Regel ist deutsch; der englische Beleg nennt die Art.</summary>
    private static string NameEn(Zuschlagsart art) => art switch
    {
        Zuschlagsart.Materialteuerung => "Material price surcharge",
        Zuschlagsart.Energie => "Energy surcharge",
        Zuschlagsart.Hobelpauschale => "Planing charge",
        Zuschlagsart.Zuschnittpauschale => "Cutting charge",
        _ => "Small order surcharge",
    };

    private static string Euro(decimal wert) => Angebotstext.Betrag(wert) + "\u00a0€";

    private static string EuroEn(decimal wert) => "€\u00a0" + wert.ToString("N2", CultureInfo.InvariantCulture);

    /// <summary>Sätze je kg haben bis zu vier Nachkommastellen.</summary>
    private static string EuroGenau(decimal wert) => wert.ToString("#,##0.00##", Angebotstext.De) + "\u00a0€";

    private static string EuroGenauEn(decimal wert) => "€\u00a0" + wert.ToString("#,##0.00##", CultureInfo.InvariantCulture);
}
