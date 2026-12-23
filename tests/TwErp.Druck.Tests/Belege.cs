using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Persistenz;
using TwErp.Kernel.Mengen;

namespace TwErp.Druck.Tests;

/// <summary>Bausteine für Testbelege; Werte sind gerechnet wie beim Aufrufer (Preis × Menge ÷ Preismenge, auf Cent).</summary>
internal static class Belege
{
    public static readonly Dictionary<string, string> OhneEinheiten = [];

    public static Briefkopf Kopf { get; } = new("Testfirma GmbH", "Testfirma · Weg 1 · 12345 Ort", "Zeile unter dem Namen", ["Testfirma GmbH\nWeg 1", "Telefon 1", "Bank"], null);

    public static Mengenzeile Zeile(decimal menge, decimal preis, decimal preismenge = 1, string einheit = "STK") =>
        new(new(menge, einheit), new(preis, preismenge, einheit), decimal.Round(menge * preis / preismenge, 2, MidpointRounding.AwayFromZero));

    public static Belegposition Position(int nummer, string bezeichnung, params Mengenzeile[] mengen) => new($"{nummer}", bezeichnung, [], mengen);

    public static Beleg Angebot(IReadOnlyList<Belegposition> positionen, bool summe = true)
    {
        var netto = positionen.Where(p => p.Art == Positionsart.Normal).Sum(p => p.Mengen.Sum(m => m.Wert));
        return new(Belegart.Angebot, "A-1001", new DateOnly(2026, 3, 5))
        {
            Anschrift = ["Kunde GmbH", "Straße 5", "54321 Ort"],
            Positionen = positionen,
            Konditionen = new() { Zahlung = "Vorkasse", Lieferung = "Frei Haus einschließlich Verpackung" },
            Summe = summe ? [new("Summe der Positionen", netto, Summenart.Positionen), new("Fracht", 12.5m), new("Nettosumme", netto + 12.5m, Summenart.Ergebnis)] : [],
        };
    }

    public static Beleg Viele(int anzahl) => Angebot([.. Enumerable.Range(1, anzahl).Select(i => Position(i * 10, $"Teil {i} mit einer Bezeichnung, die über mehr als eine Zeile läuft", Zeile(i, 3.17m)) with { Unterzeilen = [$"Zeichnung Z-{i:0000}, Index A"] })]);

    public static (IReadOnlyList<IReadOnlyList<Element>> Seiten, string Titel, IReadOnlyList<string> Hinweise) Anordnen(Beleg b, Briefkopf? kopf = null, bool demo = false) => Belegaufbau.Anordnen(b, kopf ?? Kopf, OhneEinheiten, demo, Konditionenregel.Erzeugen(b, []).Zusatz);

    public static Absender Absender { get; } = new(
        new()
        {
            Firma = "Testfirma GmbH",
            Strasse = "Weg 1",
            Plz = "12345",
            Ort = "Ort",
            Sitz = "Ort",
            Registergericht = "Amtsgericht Ort",
            Registernummer = "HRB 1",
            Vertretung = [new("Alex", "Beispiel", Funktion.Geschaeftsfuehrung)],
            Agb = "Es gelten unsere AGB.",
            AgbEn = "Our terms apply.",
        }, [], new(Kopfzeilen: "Zeile unter dem Namen"), null);

    public static byte[] Pdf(Beleg b, Absender? absender = null, bool demo = false)
    {
        var e = Belegdruck.Erzeugen(b, absender ?? Absender, OhneEinheiten, demo);
        Assert.True(e.Pdf is not null, string.Join(" ", e.Fehler));
        return e.Pdf;
    }

    /// <summary>Mit <c>TWERP_BELEGPROBEN=&lt;Ordner&gt;</c> liegt die Probe danach dort zum Ansehen.</summary>
    public static void Ansehen(string name, byte[] pdf)
    {
        if (Environment.GetEnvironmentVariable("TWERP_BELEGPROBEN") is { Length: > 0 } ordner)
        {
            Directory.CreateDirectory(ordner);
            File.WriteAllBytes(Path.Combine(ordner, name + ".pdf"), pdf);
        }
    }

    public static Beleg Rechnung(Beleg b) => b with
    {
        Art = Belegart.Rechnung,
        Pflichtangaben = [new(Belegpflicht.Leistungszeitpunkt, "03.03.2026"), new(Belegpflicht.Steuerausweis, "Entgelt 100,00 €, 19 % USt 19,00 €")],
    };

    public static List<string> Texte(IReadOnlyList<Element> seite) => [.. seite.OfType<Textelement>().Select(t => t.Text)];
}
