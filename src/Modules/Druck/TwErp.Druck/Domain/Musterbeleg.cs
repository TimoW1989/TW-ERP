using TwErp.Druck.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Druck.Domain;

/// <summary>Umfang des Musters: eine Seite, viele Positionen mit Übertrag oder Staffelpreise ohne Summe.</summary>
internal enum Musterumfang
{
    Kurz,
    Lang,
    Staffel,
}

/// <summary>Beleg mit erfundenen Daten für die Vorschau in OVT1 und OX02. Fester Inhalt, damit nur Briefkopf und Texte des Mandanten den Unterschied machen.</summary>
internal static class Musterbeleg
{
    public const int LangePositionen = 75;

    public static DateOnly Datum { get; } = new(2026, 1, 15);

    public static Belegtextwerte Werte { get; } = new("Alex Beispiel", "MUSTER-4711", Datum.AddDays(30));

    public static Beleg Erzeugen(Musterumfang umfang, Belegsprache sprache, string? kopftext, string? fusstext, Belegart art = Belegart.Angebot)
    {
        var de = sprache == Belegsprache.De;
        string T(string deutsch, string englisch) => de ? deutsch : englisch;
        Menge Stk(decimal wert) => new(wert, "STK");

        var halter = new Belegposition("10", T("Halterung Größe 2, gefräst und entgratet", "Bracket size 2, milled and deburred"),
            [T("Zeichnung Z-1001, Index B", "Drawing Z-1001, index B"), T("Werkstoff EN AW-6082, 120 × 80 × 15 mm", "Material EN AW-6082, 120 × 80 × 15 mm")],
            [Zeile(Stk(50), 18.32m, 1, T("3 Wochen", "3 weeks"))]);
        // Beide Oberflächen mit gleichem Maß: Zuschnitte zählen in Stück und kosten je m².
        var masse = new Zuschnitt(1200, 800, 20) { FlaecheM2 = 0.96m, GewichtKg = 17.856m };
        var gehobelt = new Belegposition("20", T("Zuschnitt aus Platte PE 1000, gehobelt", "Cut-to-size PE 1000 sheet, planed"), [], [Zeile(new(9.6m, "M2"), 84.50m, 1, null) with { Stueck = 10 }])
        {
            Zuschnitt = masse with { Material = T("PE 1000 schwarz (Rezyklat)", "PE 1000 black (recycled)"), Oberflaeche = T("beidseitig gehobelt", "planed on both sides"), Kanten = T("sägerau", "as sawn"), DickentoleranzMm = 0.2m },
        };
        var pressblank = new Belegposition("30", T("Zuschnitt aus Platte PE 1000, pressblank", "Cut-to-size PE 1000 sheet, as pressed"), [], [Zeile(new(9.6m, "M2"), 97m, 1, null) with { Stueck = 10 }])
        {
            Art = Positionsart.Alternative,
            AlternativeZu = "20",
            Zuschnitt = masse with { Material = T("PE 1000 natur REIN (Neuware)", "PE 1000 natural REIN (virgin)"), Oberflaeche = T("pressblank", "as pressed, not planed"), Kanten = T("gefast", "chamfered"), DickentoleranzMm = 1m },
        };
        var einmal = new Belegposition("40", T("Einmalkosten Vorrichtung", "One-off cost for fixture"), [], [Zeile(Stk(1), 350m, 1, null)]);
        var kleinteil = new Belegposition("50", T("Distanzhülse Ø 12 × 30 mm", "Spacer sleeve Ø 12 × 30 mm"), [T("Preis je 100 Stück", "Price per 100 pieces")], [Zeile(Stk(1500), 41.75m, 100, null)]);

        IReadOnlyList<Belegposition> positionen = umfang switch
        {
            Musterumfang.Staffel => [halter with { Mengen = [Zeile(Stk(50), 18.32m, 1, T("3 Wochen", "3 weeks")), Zeile(Stk(100), 16.90m, 1, T("3 Wochen", "3 weeks")), Zeile(Stk(500), 14.25m, 1, T("5 Wochen", "5 weeks"))] },
                kleinteil with { Mengen = [Zeile(Stk(1500), 41.75m, 100, null), Zeile(Stk(5000), 36.20m, 100, null)] }],
            Musterumfang.Lang => [.. Enumerable.Range(1, LangePositionen).Select(i => (new[] { halter, gehobelt, pressblank, einmal, kleinteil }[(i - 1) % 5]) with { Nummer = $"{i * 10}", AlternativeZu = $"{(i - 1) * 10}" })],
            _ => [halter, gehobelt, pressblank, einmal],
        };
        var netto = positionen.Where(p => p.Art == Positionsart.Normal).Sum(p => p.Mengen.Sum(m => m.Wert));
        return new(art, "MUSTER-1", Datum)
        {
            Zustand = Belegzustand.Muster,
            Sprache = sprache,
            Anschrift = de ? ["Musterkunde GmbH", "Einkauf", "Beispielweg 1", "12345 Musterstadt"] : ["Sample Customer Ltd", "Purchasing", "1 Example Road", "12345 Sampletown"],
            Pflichtangaben = Angaben(art, netto + 25m, de),
            Bezug = art != Belegart.Angebot ? [new(T("Ansprechpartner", "Contact"), Werte.Ansprechpartner!)] : [new(T("Ihre Anfrage", "Your reference"), Werte.Kundenreferenz!), new(T("Ansprechpartner", "Contact"), Werte.Ansprechpartner!), new(T("Gültig bis", "Valid until"), Belegsatz.Datum(Werte.GueltigBis!.Value, sprache))],
            Kopftext = kopftext,
            Positionen = positionen,
            Summe = umfang == Musterumfang.Staffel ? [] :
            [
                new(T("Summe der Positionen", "Total of items"), netto, Summenart.Positionen),
                new(T("Verpackung", "Packaging"), 25m),
                new(T("Nettosumme", "Net total"), netto + 25m, Summenart.Ergebnis),
            ],
            Fusstext = fusstext,
        };
    }

    private static IReadOnlyList<Pflichtangabe> Angaben(Belegart art, decimal netto, bool de)
    {
        var sprache = de ? Belegsprache.De : Belegsprache.En;
        string Geld(decimal wert) => Belegsatz.Geld(wert, "EUR", sprache);
        var steuer = decimal.Round(netto * 0.19m, 2, MidpointRounding.AwayFromZero);
        var tag = new Pflichtangabe(Belegpflicht.Leistungszeitpunkt, Belegsatz.Datum(Datum.AddDays(-2), sprache));
        var satz = new Pflichtangabe(Belegpflicht.Steuerausweis, de ? $"Entgelt {Geld(netto)}, 19 % USt {Geld(steuer)}, Gesamtbetrag {Geld(netto + steuer)}" : $"Net {Geld(netto)}, 19 % VAT {Geld(steuer)}, total {Geld(netto + steuer)}");
        var bezug = new Pflichtangabe(Belegpflicht.Rechnungsbezug, "MUSTER-0, " + Belegsatz.Datum(Datum.AddDays(-20), sprache));
        return art switch
        {
            Belegart.Rechnung => [tag, satz],
            Belegart.Gutschrift => [bezug, tag, satz],
            Belegart.Mahnung => [bezug],
            Belegart.Lieferschein => [tag],
            _ => [],
        };
    }

    private static Mengenzeile Zeile(Menge menge, decimal preis, decimal preismenge, string? lieferzeit) =>
        new(menge, new(preis, preismenge, menge.Einheit), decimal.Round(preis * menge.Wert / preismenge, 2, MidpointRounding.AwayFromZero), lieferzeit);
}
