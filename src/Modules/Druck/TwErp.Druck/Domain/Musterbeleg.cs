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

        var ab = new Lieferzeit(15);
        var halter = new Belegposition("10", T("Halterung Größe 2, gefräst und entgratet", "Bracket size 2, milled and deburred"),
            ["EN AW-6082 T6", T("Zeichnung Z-1001, Index B · Ihre Sachnummer 88-1001", "Drawing Z-1001, revision B · Your part no. 88-1001")],
            [Zeile(Stk(50), 18.32m, 1)])
        { Lieferzeit = ab };
        // Beide Oberflächen mit gleichem Maß: Zuschnitte zählen in Stück und kosten je m².
        var platten = Zeile(new(9.6m, "M2"), 84.50m, 1) with { Stueck = 10, JeStueck = 0.96m };
        var masse = T("0,96 m²/Stk · 17,856 kg/Stk, gesamt 178,56 kg", "0.96 m²/pc · 17.856 kg/pc, total 178.56 kg");
        var gehobelt = new Belegposition("20", T("Zuschnitt aus Platte", "Cut-to-size sheet"),
            [T("PE 1000 schwarz · Regenerat · beidseitig gehobelt", "PE 1000 black · recycled material · planed on both sides"), T("1200 × 800 × 20 mm ± 0,2 · Kanten sägerau", "1200 × 800 × 20 mm ± 0.2 · edges as sawn"), masse], [platten])
        { Lieferzeit = ab };
        var pressblank = new Belegposition("30", T("Zuschnitt aus Platte", "Cut-to-size sheet"),
            [T("PE 1000 natur · Neuware · pressblank", "PE 1000 natural · virgin grade · as pressed"), T("1200 × 800 × 20 mm ± 1 · Kanten gefast", "1200 × 800 × 20 mm ± 1 · edges chamfered"), masse],
            [Zeile(new(9.6m, "M2"), 97m, 1) with { Stueck = 10, JeStueck = 0.96m }])
        { Art = Positionsart.Alternative, AlternativeZu = "20", Lieferzeit = ab };
        var einmal = new Belegposition("40", T("Vorrichtung zum Fräsen", "Milling fixture"), [], [Zeile(Stk(1), 350m, 1)]) { Einmalig = new("10") };
        var kleinteil = new Belegposition("50", T("Distanzhülse Ø 12 × 30 mm", "Spacer sleeve Ø 12 × 30 mm"), [T("C45 (1.0503) · verzinkt", "C45 (1.0503) · zinc-plated")], [Zeile(Stk(1500), 41.75m, 100)]) { Lieferzeit = ab };

        IReadOnlyList<Belegposition> positionen = umfang switch
        {
            Musterumfang.Staffel => [halter with { Mengen = [Zeile(Stk(50), 18.32m, 1), Zeile(Stk(100), 16.90m, 1), Zeile(Stk(500), 14.25m, 1)] },
                kleinteil with { Nummer = "20", Mengen = [Zeile(Stk(1500), 41.75m, 100), Zeile(Stk(5000), 36.20m, 100)], Lieferzeit = new(25) }],
            Musterumfang.Lang => [.. Enumerable.Range(1, LangePositionen).Select(i => (new[] { halter, gehobelt, pressblank, einmal, kleinteil }[(i - 1) % 5]) with
            {
                Nummer = $"{i * 10}",
                AlternativeZu = i % 5 == 3 ? $"{(i - 1) * 10}" : null,
                Einmalig = i % 5 == 4 ? new($"{(i - 3) * 10}") : null,
            })],
            _ => [halter, gehobelt, pressblank, einmal],
        };
        if (art == Belegart.Preisliste)
        {
            positionen = [.. Enumerable.Range(1, umfang == Musterumfang.Lang ? LangePositionen : 2).Select(i => (i % 2 == 1 ? halter : gehobelt) with
            {
                Nummer = $"{i}",
                Mengen = [],
                Lieferzeit = null,
                Preisstufen = i % 2 == 1 ? [Stufe(0, 18.32m, "STK"), Stufe(100, 16.90m, "STK"), Stufe(500, 14.25m, "STK")] : [Stufe(0, 84.50m, "M2")],
            })];
        }
        if (Belegpruefung.OhnePreise(art))
        {
            positionen = [.. positionen.Where(p => p.Art == Positionsart.Normal && p.Einmalig is null).Select(p => p with { Mengen = [], Lieferzeit = null })];
        }
        var netto = positionen.Where(p => p.Art == Positionsart.Normal).Sum(p => p.Mengen.Sum(m => m.Wert));
        return new(art, "MUSTER-1", Datum)
        {
            Zustand = Belegzustand.Muster,
            Sprache = sprache,
            Anschrift = de ? ["Musterkunde GmbH", "Einkauf", "Beispielweg 1", "12345 Musterstadt"] : ["Sample Customer Ltd", "Purchasing", "1 Example Road", "12345 Sampletown"],
            Pflichtangaben = Angaben(art, netto + 25m, de),
            Kontakt = new(Werte.Ansprechpartner!, "000 000000-12", "alex.beispiel@example.com"),
            Konditionen = new() { Zahlung = T("14 Tage 2 % Skonto, 30 Tage netto", "14 days 2 % discount, 30 days net"), Lieferung = T("FCA Musterstadt (Incoterms 2020), einschließlich Verpackung", "FCA Musterstadt (Incoterms 2020), packaging included"), Nettopreise = art != Belegart.Rechnung },
            Bezug = art != Belegart.Angebot ? [] : [new(T("Ihre Anfrage", "Your enquiry"), T("MUSTER-4711 vom 12.01.2026", "MUSTER-4711 of 12 Jan 2026")), new(T("Gültig bis", "Valid until"), Belegsatz.Datum(Werte.GueltigBis!.Value, sprache))],
            Kopftext = kopftext,
            Positionen = positionen,
            Summe = umfang == Musterumfang.Staffel || art is Belegart.Preisliste || Belegpruefung.OhnePreise(art) ? [] :
            [
                new(T("Summe der Positionen", "Total of items"), netto, Summenart.Positionen),
                new(T("Fracht", "Freight"), 25m),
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

    private static Preisstufe Stufe(decimal ab, decimal preis, string einheit) => new(new(ab, einheit), new(preis, 1, einheit));

    private static Mengenzeile Zeile(Menge menge, decimal preis, decimal preismenge) =>
        new(menge, new(preis, preismenge, menge.Einheit), decimal.Round(preis * menge.Wert / preismenge, 2, MidpointRounding.AwayFromZero));
}
