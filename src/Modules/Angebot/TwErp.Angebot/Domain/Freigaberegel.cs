namespace TwErp.Angebot.Domain;

/// <summary>Stand der Freigabe durch eine zweite Person; das Angebot ist dabei immer ein Entwurf.</summary>
public enum Freigabestatus
{
    Keine,
    Angefordert,
    Erteilt,

    /// <summary>Mit Grund zurückgegeben.</summary>
    Abgelehnt,
}

/// <summary>Ab hier braucht ein Angebot die Freigabe einer zweiten Person; unter der Preisgrenze und bei anderer Zahlungsbedingung immer (entschieden 23.12.2026).</summary>
/// <param name="FreierPreisEuro">Wert einer Mengenzeile mit Preis von Hand, zu der es keinen kalkulierten oder gelisteten gibt; null = nicht prüfen.</param>
public sealed record Freigabegrenzen(decimal AngebotswertEuro, decimal NachlassProzent, decimal? FreierPreisEuro = 500m, int GueltigkeitTage = 90)
{
    public static Freigabegrenzen AbWerk { get; } = new(10_000m, 5m);
}

public enum Freigabeart
{
    Angebotswert,
    Nachlass,
    Preisgrenze,
    FreierPreis,
    Gueltigkeit,
    Zahlungsbedingung,
}

/// <param name="Text">Für alle, die das Angebot sehen: nennt nie die Preisgrenze.</param>
/// <param name="Preisgrenzen">Zeilen unter der Preisgrenze; zeigen darf sie nur, wer das Feldrecht hat.</param>
public sealed record Freigabegrund(Freigabeart Art, string Text, IReadOnlyList<Freigabezeile> Preisgrenzen);

/// <summary>Mengenzeile für die Freigabe.</summary>
/// <param name="Ausgangspreis">Kalkulierter Preis oder Listenpreis; null = Preis von Hand ohne Vergleich.</param>
/// <param name="Preisgrenze">Selbstkosten zur Preiseinheit des Angebots auf Cent; null = es gibt keine.</param>
/// <param name="GrenzeUnbekannt">Die Position ist kalkuliert, ihre Preisgrenze war aber nicht zu lesen: Jeder Nachlass braucht dann die Freigabe.</param>
public sealed record Freigabezeile(Guid Position, int Nummer, decimal Menge, string Einheit, int Preiseinheit, decimal Preis, decimal Wert, decimal? Ausgangspreis, decimal? Preisgrenze = null, bool GrenzeUnbekannt = false)
{
    public decimal? Nachlass => Preisrechnung.Abweichung(Ausgangspreis, Preis);

    /// <summary>Billiger als der Preis, den der erlaubte Nachlass auf Cent ergibt: 21,94 − 5 % = 20,843 → 20,84 ist frei, 20,83 nicht. Am Prozentsatz gemessen wären schon 20,84 zu viel (5,01 %).</summary>
    public bool UeberNachlass(decimal prozent) => Ausgangspreis is { } a && Preis < Preisrechnung.MitNachlass(a, prozent);

    public bool UnterPreisgrenze => Preisgrenze is { } g ? Preis < g : GrenzeUnbekannt && (Ausgangspreis is null || Preis < Ausgangspreis);
}

/// <summary>Alles am Angebot, wonach sich die Freigabe richtet; beim Freigeben wird es festgehalten.</summary>
/// <param name="Hoechstwert">Siehe <see cref="Summenregel.Hoechstwert"/>.</param>
/// <param name="Zahlungsbedingung">Text im Beleg, wenn er vom Kundenstamm abweicht, sonst null.</param>
/// <param name="Waehrung">Währung der Beträge, wenn nicht Euro. Ohne Kurs lässt sich keine Grenze in Euro darauf anwenden; Angebotswert und Preis von Hand ohne Vergleich brauchen dann immer die Freigabe.</param>
public sealed record Freigabefall(decimal Angebotswert, decimal Hoechstwert, IReadOnlyList<Freigabezeile> Zeilen, int GueltigkeitTage, string? Partner, string? Zahlungsbedingung, string? Waehrung = null)
{
    /// <summary>Derselbe Fall, als gäbe es keine Preisgrenze. Danach richtet sich, was jemand ohne Recht auf sie schon beim Tippen erfährt.</summary>
    public Freigabefall OhnePreisgrenze() => this with { Zeilen = [.. Zeilen.Select(z => z with { Preisgrenze = null, GrenzeUnbekannt = false })] };
}

/// <summary>Wann ein Angebot eine zweite Person braucht und wie lange deren Freigabe gilt. „Über der Grenze“ heißt echt größer: genau 10.000,00 € und genau 5 % (auf Cent gerundet) sind frei.</summary>
public static class Freigaberegel
{
    /// <summary>Was jemand ohne Recht auf die Preisgrenze davon erfährt.</summary>
    public const string Preisabweichung = "Preisabweichung";

    public static IReadOnlyList<Freigabegrund> Gruende(Freigabefall fall, Freigabegrenzen grenzen)
    {
        ArgumentNullException.ThrowIfNull(fall);
        ArgumentNullException.ThrowIfNull(grenzen);
        List<Freigabegrund> gruende = [];
        void Weil(Freigabeart art, string text) => gruende.Add(new(art, text, []));
        if (fall.Waehrung is { } fremd)
        {
            Weil(Freigabeart.Angebotswert, $"Angebotswert {Angebotstext.Betrag(fall.Hoechstwert)}\u00a0{fremd}: ohne Umrechnung nicht mit der Grenze in Euro vergleichbar");
        }
        else if (fall.Hoechstwert > grenzen.AngebotswertEuro)
        {
            Weil(Freigabeart.Angebotswert, $"Angebotswert {Angebotstext.Betrag(fall.Hoechstwert)}\u00a0€ über {Angebotstext.Betrag(grenzen.AngebotswertEuro)}\u00a0€{(fall.Hoechstwert > fall.Angebotswert ? " (Alternativen und Wunschpositionen mitgezählt)" : "")}");
        }
        if (fall.Zeilen.Where(z => z.UeberNachlass(grenzen.NachlassProzent)).Max(z => z.Nachlass) is { } nachlass)
        {
            // Knapp darüber sagt eine Nachkommastelle nichts: „5 % über 5 %“.
            var text = Angebotstext.Prozent(nachlass) == Angebotstext.Prozent(grenzen.NachlassProzent) ? "etwas mehr als " + Angebotstext.Prozent(grenzen.NachlassProzent) : Angebotstext.Prozent(nachlass) + " über " + Angebotstext.Prozent(grenzen.NachlassProzent);
            Weil(Freigabeart.Nachlass, $"Nachlass {text}");
        }
        if (fall.Zeilen.Where(z => z.UnterPreisgrenze).ToList() is { Count: > 0 } darunter)
        {
            gruende.Add(new(Freigabeart.Preisgrenze, Preisabweichung, darunter));
        }
        if (fall.Zeilen.Where(z => Frei(z, grenzen, fall.Waehrung)).Select(z => z.Nummer).Distinct().ToList() is { Count: > 0 } frei)
        {
            var ueber = fall.Waehrung is null ? $" über {Angebotstext.Betrag(grenzen.FreierPreisEuro ?? 0m)}\u00a0€" : $" in {fall.Waehrung}";
            Weil(Freigabeart.FreierPreis, $"Preis von Hand{ueber} ohne Vergleichspreis in Position {string.Join(", ", frei)}");
        }
        if (fall.GueltigkeitTage > grenzen.GueltigkeitTage)
        {
            Weil(Freigabeart.Gueltigkeit, $"{fall.GueltigkeitTage} Tage gültig, mehr als {grenzen.GueltigkeitTage}");
        }
        if (fall.Zahlungsbedingung is not null)
        {
            Weil(Freigabeart.Zahlungsbedingung, "Zahlungsbedingung weicht vom Kundenstamm ab");
        }
        return gruende;
    }

    /// <summary>
    /// Die Gründe für jemanden ohne Recht auf die Preisgrenze: Braucht das Angebot schon aus einem anderen Grund die Freigabe, bleibt sie unerwähnt; sonst steht „Preisabweichung“ da, ohne
    /// Position und Betrag.
    /// </summary>
    public static IReadOnlyList<string> Neutral(IReadOnlyList<Freigabegrund> gruende)
    {
        ArgumentNullException.ThrowIfNull(gruende);
        var andere = gruende.Where(g => g.Art != Freigabeart.Preisgrenze).Select(g => g.Text).ToList();
        return andere.Count > 0 || gruende.Count == 0 ? andere : [Preisabweichung];
    }

    /// <summary>In fremder Währung sagt der Betrag nichts über die Grenze in Euro: Dann zählt jeder Preis ohne Vergleich.</summary>
    private static bool Frei(Freigabezeile z, Freigabegrenzen grenzen, string? waehrung) => z.Ausgangspreis is null && (waehrung is null ? z.Wert > grenzen.FreierPreisEuro : grenzen.FreierPreisEuro is not null);

    /// <summary>
    /// Was seit der Freigabe schlechter geworden ist; leer = sie gilt noch. Ein niedrigerer Preis zählt immer, auch innerhalb der Grenzen: Freigegeben ist das Angebot, nicht die Regel.
    /// Ein höherer Preis, weniger Positionen oder ein anderer Text stören sie nicht.
    /// </summary>
    public static IReadOnlyList<string> Verschlechtert(Freigabefall frei, Freigabefall jetzt, Freigabegrenzen grenzen)
    {
        ArgumentNullException.ThrowIfNull(frei);
        ArgumentNullException.ThrowIfNull(jetzt);
        ArgumentNullException.ThrowIfNull(grenzen);
        List<string> l = [];
        if (jetzt.Partner != frei.Partner)
        {
            l.Add("anderer Kunde");
        }
        // Freigaben von früher kennen die Währung nicht: Dann bleibt nur der Vergleich der Beträge.
        if (frei.Waehrung is not null && jetzt.Waehrung != frei.Waehrung)
        {
            l.Add("andere Währung");
        }
        else if ((jetzt.Waehrung is not null || jetzt.Hoechstwert > grenzen.AngebotswertEuro) && jetzt.Hoechstwert > frei.Hoechstwert)
        {
            l.Add("höherer Angebotswert");
        }
        foreach (var z in jetzt.Zeilen)
        {
            var ort = $"Position {z.Nummer}";
            if (frei.Zeilen.FirstOrDefault(f => f.Position == z.Position && f.Menge == z.Menge && f.Einheit == z.Einheit) is not { } alt)
            {
                if (z.UnterPreisgrenze || z.UeberNachlass(grenzen.NachlassProzent) || Frei(z, grenzen, jetzt.Waehrung))
                {
                    l.Add($"{ort}: neue Menge oder Position mit abweichendem Preis");
                }
            }
            else if (z.Preis * alt.Preiseinheit < alt.Preis * z.Preiseinheit)
            {
                l.Add($"{ort}: niedrigerer Preis");
            }
            else if ((z.UeberNachlass(grenzen.NachlassProzent) && z.Nachlass > (alt.Nachlass ?? 0m)) || (z.UnterPreisgrenze && !(alt.UnterPreisgrenze && GrenzeNichtHoeher(z, alt))) || (Frei(z, grenzen, jetzt.Waehrung) && alt.Ausgangspreis is not null))
            {
                l.Add($"{ort}: neuer Vergleichspreis");
            }
        }
        if (jetzt.GueltigkeitTage > grenzen.GueltigkeitTage && jetzt.GueltigkeitTage > frei.GueltigkeitTage)
        {
            l.Add("länger gültig");
        }
        if (jetzt.Zahlungsbedingung is not null && jetzt.Zahlungsbedingung != frei.Zahlungsbedingung)
        {
            l.Add("andere Zahlungsbedingung");
        }
        return [.. l.Distinct()];
    }

    /// <summary>War die Grenze schon beim Freigeben unbekannt, ist sie es zum selben Preis noch: Sonst gälte keine Freigabe je.</summary>
    private static bool GrenzeNichtHoeher(Freigabezeile jetzt, Freigabezeile frei) =>
        jetzt.Preisgrenze is { } g ? g * frei.Preiseinheit <= frei.Preisgrenze * jetzt.Preiseinheit : frei.Preisgrenze is null;

    /// <summary>Beteiligt ist, wer das Angebot bearbeitet oder die Freigabe angefordert hat; bei Vier Augen gibt er nicht frei.</summary>
    public static bool Mitgearbeitet(string name, IEnumerable<string> bearbeiter, string? angefordertVon) => angefordertVon == name || bearbeiter.Contains(name);
}
