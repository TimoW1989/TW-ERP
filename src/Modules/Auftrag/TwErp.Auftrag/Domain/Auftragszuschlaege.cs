using System.Globalization;
using TwErp.Preise.Contracts;

namespace TwErp.Auftrag.Domain;

/// <summary>Zuschlag im Summenblock, wie ihn die Auftragsbestätigung nennt; wird mit dem Auftrag gespeichert.</summary>
/// <param name="Mindermenge">Nennt den Mindestauftragswert des Kunden; am Bildschirm nur mit dem Recht darauf.</param>
public sealed record Auftragszuschlag(string Text, string TextEn, decimal Betrag, int? Position = null, bool Mindermenge = false);

/// <summary>Übersetzt die Belegregeln der Preise in Zeilen; gerechnet wird hier nichts. Wortlaut wie im Angebot, damit der Kunde dieselbe Zeile wiederfindet.</summary>
public static class Auftragszuschlaege
{
    public static IReadOnlyList<Auftragszuschlag> Zeilen(Belegregeln regeln)
    {
        ArgumentNullException.ThrowIfNull(regeln);
        return [.. regeln.Zeilen.Select(z =>
        {
            if (z.Art == Zuschlagsart.Mindermenge)
            {
                var (de, en) = regeln.Mindestauftragswert is { } m ? ($" (Mindestauftragswert {Auftragsregeln.Betrag(m.BetragEuro)}\u00a0€)", $" (minimum order value {m.BetragEuro.ToString("N2", CultureInfo.InvariantCulture)}\u00a0€)") : ("", "");
                return new Auftragszuschlag(z.Bezeichnung + de, NameEn(z.Art) + en, z.Betrag, Mindermenge: true);
            }
            var satz = regeln.Saetze.FirstOrDefault(s => s.Art == z.Art && s.Position == z.Position);
            return new(z.Bezeichnung + (satz is null ? "" : " " + Satz(satz, Auftragsregeln.De, ["je kg", "auf den Warenwert", "auf den Positionswert", "je Zuschnitt", "je Position"])) + (z.Position is { } p ? $" zu Position {p}" : ""),
                NameEn(z.Art) + (satz is null ? "" : " " + Satz(satz, CultureInfo.InvariantCulture, ["per kg", "of the value of goods", "of the item value", "per cut piece", "per item"])) + (z.Position is { } q ? $" for item {q}" : ""), z.Betrag, z.Position);
        })];
    }

    /// <param name="worte">Bezug je kg, Prozent am Beleg, Prozent an der Position, je Zuschnitt, je Position.</param>
    private static string Satz(Zuschlagssatz s, CultureInfo kultur, string[] worte)
    {
        var euro = s.Wert.ToString("#,##0.00##", kultur) + "\u00a0€ ";
        return s.Bezug switch
        {
            Zuschlagsbezug.JeKg => euro + worte[0],
            Zuschlagsbezug.Prozent => $"{s.Wert.ToString("0.####", kultur)}\u00a0% {(s.Position is null ? worte[1] : worte[2])}",
            Zuschlagsbezug.JeStueck => euro + worte[3],
            _ => euro + worte[4],
        };
    }

    private static string NameEn(Zuschlagsart art) => art switch
    {
        Zuschlagsart.Materialteuerung => "Material price surcharge",
        Zuschlagsart.Energie => "Energy surcharge",
        Zuschlagsart.Hobelpauschale => "Planing charge",
        Zuschlagsart.Zuschnittpauschale => "Cutting charge",
        _ => "Small order surcharge",
    };
}
