using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Prüft einen Beleg vor dem Druck: Grenzen des Aufbaus und die Rechenprobe. Ein Beleg, der nicht aufgeht, wird nicht gedruckt.</summary>
internal static class Belegpruefung
{
    public const int MaxPositionen = 1000;
    public const int MaxAnschrift = 8;
    public const int MaxZeile = 200;
    public const int MaxText = 8000;
    public const int MaxListe = 40;

    /// <summary>So viele Verstöße genügen, um den Fehler zu finden.</summary>
    private const int MaxFehler = 20;

    public static IReadOnlyList<string> Pruefe(Beleg b)
    {
        var fehler = new List<string>();
        void Wenn(bool verstoss, string meldung)
        {
            if (verstoss && fehler.Count < MaxFehler)
            {
                fehler.Add(meldung);
            }
        }

        Wenn(string.IsNullOrWhiteSpace(b.Nummer) || b.Nummer.Length > 40, "Die Belegnummer fehlt oder hat mehr als 40 Zeichen.");
        Wenn(b.Version is < 1 or > 9999, "Die Version des Belegs ist ungültig.");
        Wenn(b.Waehrung is not { Length: 3 } || !b.Waehrung.All(char.IsAsciiLetterUpper), "Die Währung ist keine dreistellige ISO-Kennung.");
        Wenn(b.Anschrift.Count > MaxAnschrift || b.Anschrift.Any(ZuLang), $"Die Anschrift hat mehr als {MaxAnschrift} Zeilen oder eine Zeile über {MaxZeile} Zeichen.");
        Wenn(b.Bezug.Count > 12 || b.Bezug.Any(a => a.Bezeichnung.Length > 60 || ZuLang(a.Wert)), "Mehr als 12 Bezugsangaben oder eine zu lange Angabe.");
        Wenn(b.Pflichtangaben.Any(p => ZuLang(p.Wert)) || b.Pflichtangaben.Select(p => p.Art).Distinct().Count() != b.Pflichtangaben.Count, $"Eine Pflichtangabe kommt doppelt vor oder hat mehr als {MaxZeile} Zeichen.");
        Wenn(b.Kopftext?.Length > MaxText || b.Fusstext?.Length > MaxText, $"Kopf- und Fußtext haben höchstens {MaxText} Zeichen.");
        Wenn(new[] { b.Konditionen.Zahlung, b.Konditionen.Lieferung, b.Konditionen.Verpackung }.Any(t => t?.Length > MaxText), $"Eine Bedingung hat mehr als {MaxText} Zeichen.");
        Wenn(b.Kontakt is { } k && new[] { k.Name, k.Telefon, k.EMail }.OfType<string>().Any(ZuLang), "Eine Angabe zum Ansprechpartner ist zu lang.");
        Wenn(b.Abweichungen.Count > MaxPositionen || b.Abweichungen.Any(a => ZuLang(a.Merkmal) || new[] { a.Bestellt, a.Bestaetigt }.Any(w => w.Text?.Length > MaxText)), "Zu viele oder zu lange Abweichungen von der Bestellung.");
        Wenn(b.Abweichungen.Any(a => a.Position is { } nr && !b.Positionen.Any(p => p.Nummer == nr)), "Eine Abweichung nennt eine Position, die es nicht gibt.");
        Wenn(b.Aenderungen.Count > MaxPositionen || b.Aenderungen.Any(a => ZuLang(a.Merkmal) || new[] { a.Alt, a.Neu }.Any(w => w.Text?.Length > MaxText)), "Zu viele oder zu lange Änderungen gegenüber der vorigen Version.");
        Wenn(b.Aenderungen.Any(a => a.Position is { } nr && !b.Positionen.Any(p => p.Nummer == nr)), "Eine Änderung nennt eine Position, die es nicht gibt.");
        Wenn((b.Aenderungen.Count > 0 && b.Ersetzt is null) || b.Ersetzt?.Version >= b.Version, "Zu den Änderungen fehlt die Version, die der Beleg ablöst.");
        Wenn(b.Positionen.Count == 0, "Der Beleg hat keine Position.");
        Wenn(b.Positionen.Count > MaxPositionen, $"Der Beleg hat mehr als {MaxPositionen} Positionen.");
        Wenn(b.Positionen.Select(p => p.Nummer).Distinct(StringComparer.Ordinal).Count() != b.Positionen.Count, "Eine Positionsnummer kommt doppelt vor.");
        var nummern = b.Positionen.Select(p => p.Nummer).ToHashSet(StringComparer.Ordinal);
        foreach (var p in b.Positionen.Take(MaxPositionen))
        {
            var pos = $"Position {p.Nummer}: ";
            Wenn(p.Nummer.Length is 0 or > 8, pos + "Die Nummer hat 1 bis 8 Zeichen.");
            Wenn(string.IsNullOrWhiteSpace(p.Bezeichnung) || p.Bezeichnung.Length > MaxText, pos + "Die Bezeichnung fehlt oder ist zu lang.");
            Wenn(p.Unterzeilen.Count > MaxListe || p.Unterzeilen.Any(u => u.Length > MaxText), pos + "Zu viele oder zu lange Unterzeilen.");
            Wenn(p.Mengen.Count > MaxListe, pos + $"Mehr als {MaxListe} Mengenzeilen.");
            Wenn(p.Art == Positionsart.Alternative && string.IsNullOrWhiteSpace(p.AlternativeZu), pos + "Zur Alternative fehlt die Position.");
            Wenn(new[] { p.AlternativeZu, p.Einmalig?.ZuPosition }.OfType<string>().Any(n => n == p.Nummer || !nummern.Contains(n)), pos + "Die Position, auf die sie sich bezieht, gibt es nicht.");
            Wenn(p.Lieferzeit?.Arbeitstage is < 0 or > 9999, pos + "Die Lieferzeit ist ungültig.");
            Wenn(p.Fehlend.Count > MaxListe || p.Fehlend.Any(a => ZuLang(a.Bezeichnung)), pos + "Zu viele oder zu lange fehlende Angaben.");
            Wenn(p.Preisstufen.Count > MaxListe || (p.Preisstufen.Count > 0 && (p.Mengen.Count > 0 || b.Summe.Count > 0)), pos + $"Mehr als {MaxListe} Preisstufen, oder daneben Mengen oder eine Summe.");
            Wenn(p.Preisstufen.Any(s => s.Ab.Wert < 0 || s.Preis.Betrag < 0 || s.Preis.Preismenge <= 0), pos + "Eine Preisstufe ist ungültig.");
            foreach (var m in p.Mengen)
            {
                Wenn(m.Stueck <= 0, pos + "Die Stückzahl ist nicht größer als 0.");
                Wenn(m.Stueck * m.JeStueck is { } gesamt && Math.Abs(gesamt - m.Menge.Wert) > 0.01m, pos + "Die Menge ist nicht Stückzahl mal Menge je Stück.");
                Wenn(m.Menge.Wert <= 0, pos + "Die Menge ist nicht größer als 0.");
                Wenn(m.Preis.Preismenge <= 0, pos + "Die Preismenge ist nicht größer als 0.");
                Wenn(!Cent(m.Wert), pos + "Der Positionswert ist nicht auf zwei Stellen gerundet.");
                // Der Empfänger rechnet nach. Braucht es eine Artikelumrechnung (Preis je kg, Menge in Stk), kennt sie nur der Aufrufer.
                Wenn(m.Preis.Preismenge > 0 && m.Preis.Je(m.Menge) is { Ok: true } soll && Math.Abs(soll.Wert - m.Wert) > 0.01m, pos + "Der Wert ist nicht Menge mal Preis.");
            }
        }
        Wenn(OhnePreise(b.Art) && (b.Summe.Count > 0 || b.Positionen.Any(p => p.Mengen.Count + p.Preisstufen.Count > 0)), "Dieser Beleg nennt keine Mengen und Preise.");
        if (b.Summe.Count > 0)
        {
            Summe(b, Wenn);
        }
        return fehler;
    }

    private static void Summe(Beleg b, Action<bool, string> wenn)
    {
        var zaehlend = b.Positionen.Where(p => p.Art == Positionsart.Normal).ToList();
        wenn(zaehlend.Any(p => p.Mengen.Count > 1), "Ein Staffelangebot hat keine Summe.");
        wenn(b.Summe.Count > 20 || b.Summe.Any(z => string.IsNullOrWhiteSpace(z.Bezeichnung) || ZuLang(z.Bezeichnung)), "Der Summenblock hat zu viele Zeilen oder eine ungültige Bezeichnung.");
        wenn(b.Summe.Any(z => !Cent(z.Betrag)), "Ein Betrag im Summenblock ist nicht auf zwei Stellen gerundet.");
        wenn(b.Summe[0].Art != Summenart.Positionen || b.Summe.Count(z => z.Art == Summenart.Positionen) != 1, "Der Summenblock beginnt mit der Summe der Positionen.");
        wenn(b.Summe[0].Betrag != zaehlend.Sum(p => p.Mengen.Sum(m => m.Wert)), "Die Summe der Positionen stimmt nicht mit den Positionen überein.");
        var laufend = b.Summe[0].Betrag;
        foreach (var z in b.Summe.Skip(1))
        {
            if (z.Art == Summenart.Betrag)
            {
                laufend += z.Betrag;
            }
            wenn(z.Art == Summenart.Ergebnis && z.Betrag != laufend, $"„{z.Bezeichnung}“ stimmt nicht mit den Zeilen darüber überein.");
        }
    }

    /// <summary>Belege, die nur beschreiben: kein Spaltenkopf für Menge und Preis.</summary>
    public static bool OhnePreise(Belegart art) => art is Belegart.Begleitschein or Belegart.Reklamationsbericht;

    private static bool Cent(decimal wert) => decimal.Round(wert, 2) == wert && Math.Abs(wert) < 1_000_000_000_000m;

    private static bool ZuLang(string text) => text.Length > MaxZeile;
}
