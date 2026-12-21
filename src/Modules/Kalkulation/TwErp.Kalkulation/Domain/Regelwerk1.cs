using System.Globalization;

namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Ergebnis einer Kalkulation, wie es zu einem Zeitpunkt gerechnet wurde („Stand von damals“, B7). Paket 1 schreibt nur
/// Schnappschüsse mit Regelwerk 1 für den Altbestand (Migration M4); Paket 2 schreibt beim Sichern jeden Schnappschuss.
/// </summary>
/// <param name="Regelwerk">Rechenregeln, mit denen gerechnet wurde.</param>
/// <param name="Zeitpunkt">Wann gerechnet wurde.</param>
/// <param name="Schema">Schemazeilen je Stück (Regelwerk 1: jede Zeile auf Cent gerundet).</param>
/// <param name="HerstellkostenJeStueck">Herstellkosten je Stück (sensibel).</param>
/// <param name="VerkaufspreisJeStueck">Verkaufspreis je Stück.</param>
/// <param name="PreisJePreiseinheit">Belegwert je Preiseinheit.</param>
/// <param name="Positionswert">Wert der Losgröße.</param>
public sealed record Schnappschuss(
    int Regelwerk,
    DateTimeOffset Zeitpunkt,
    int Losgroesse,
    int Preiseinheit,
    IReadOnlyList<Schemazeile> Schema,
    decimal HerstellkostenJeStueck,
    decimal VerkaufspreisJeStueck,
    decimal PreisJePreiseinheit,
    decimal Positionswert);

/// <summary>
/// Regelwerk 1, eingefroren (Annahme A7): der Rechenkern bis v2026.12.5. Jede Schemazeile je Stück auf Cent gerundet,
/// Zuschläge auf die gerundete Basis, Fertigungskosten als gerundete Summe der ungerundeten Arbeitsgänge, Sondereinzelkosten
/// je Los durch die Losgröße. Nur noch zum Erzeugen der Schnappschüsse des Altbestands (Migration M4); bleibt im Code, bis
/// kein unterstützter Stand ihn mehr braucht. Nicht ändern – sonst ändern sich die Preise alter Kalkulationen.
/// </summary>
public static class Regelwerk1
{
    public const int Nummer = 1;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Arbeitsgang im Format bis v2026.12.5: ein Gesamtsatz.</summary>
    public sealed record Arbeitsgang(string Nummer, string Bezeichnung, decimal RuestzeitMin, decimal StueckzeitMin, decimal StundensatzEuro);

    /// <summary>Fremdleistung im Format bis v2026.12.5: Betrag je Stück.</summary>
    public sealed record Fremdleistung(string Bezeichnung, decimal PreisJeStueck);

    /// <summary>Auftrag im Format bis v2026.12.5 mit Sondereinzelkosten je Los.</summary>
    public sealed record Auftrag(
        string Bezeichnung,
        int Losgroesse,
        decimal MaterialeinzelkostenJeStueck,
        string? MaterialHinweis,
        IReadOnlyList<Arbeitsgang> Arbeitsgaenge,
        decimal SondereinzelkostenFertigungJeLos,
        IReadOnlyList<Fremdleistung> Fremdleistungen,
        Zuschlagssaetze Zuschlaege);

    /// <summary>
    /// Ein migrierter Auftrag zurück im alten Format (Umkehrung von M1–M3): Maschinensatz = alter Gesamtsatz (Lohn 0,
    /// Bedienanteil 1, Energie 0), Fremdarbeitsgang je Stück = Fremdleistung, umgelegte Einmalkosten je Los = Sondereinzelkosten.
    /// </summary>
    public static Auftrag Aus(Kalkulationsauftrag a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(
            a.Bezeichnung,
            a.Losgroesse,
            a.MaterialeinzelkostenJeStueck,
            a.MaterialHinweis,
            [.. a.Arbeitsgaenge.Where(g => g.Fremd is null).Select(g => new Arbeitsgang(g.Nummer, g.Bezeichnung, g.RuestzeitMin, g.StueckzeitMin, g.MaschinensatzEuro + (g.LohnsatzEuro * g.Bedienanteil) + g.EnergieBetriebEuro))],
            a.Einmalkosten.Where(e => e.Verrechnung != Verrechnung.Separat).Sum(e => e.BetragEuro),
            [.. a.Arbeitsgaenge.Where(g => g.Fremd is not null).Select(g => new Fremdleistung(g.Bezeichnung, g.Fremd!.PreisEuro))],
            a.Zuschlaege);
    }

    /// <summary>Schnappschuss des Altbestands mit Regelwerk 1.</summary>
    public static Schnappschuss Schnappschuss(Kalkulationsauftrag a, DateTimeOffset zeitpunkt)
    {
        var alt = Aus(a);
        var zeilen = Berechne(alt);
        decimal B(string z) => zeilen.Single(s => s.Zeile == z).Betrag;
        var vk = B("140");
        return new(Nummer, zeitpunkt, alt.Losgroesse, 1, zeilen, B("80"), vk, vk, vk * alt.Losgroesse);
    }

    /// <summary>Schemazeilen je Stück, Rechnung unverändert wie bis v2026.12.5.</summary>
    public static IReadOnlyList<Schemazeile> Berechne(Auftrag auftrag)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        if (auftrag.Losgroesse <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(auftrag), auftrag.Losgroesse, "Losgröße muss größer 0 sein.");
        }
        if (auftrag.Zuschlaege.SkontoProzent is < 0 or >= 100)
        {
            throw new ArgumentOutOfRangeException(nameof(auftrag), auftrag.Zuschlaege.SkontoProzent, "Skonto muss zwischen 0 und unter 100 % liegen.");
        }

        var n = auftrag.Losgroesse;
        var z = auftrag.Zuschlaege;
        var zeilen = new List<Schemazeile>();
        void Zeile(string nr, string bez, decimal betrag, ZeilenArt art, decimal? basis = null, decimal? satz = null, string? weg = null) =>
            zeilen.Add(new(nr, bez, art, betrag, betrag, betrag, basis, satz, weg));

        var mek = Cent(auftrag.MaterialeinzelkostenJeStueck);
        Zeile("10", "Materialeinzelkosten", mek, ZeilenArt.Position, weg: auftrag.MaterialHinweis);
        var mgk = Zuschlag(mek, z.MaterialgemeinkostenProzent);
        Zeile("20", "Materialgemeinkosten", mgk, ZeilenArt.Position, mek, z.MaterialgemeinkostenProzent);
        var mk = mek + mgk;
        Zeile("30", "Materialkosten", mk, ZeilenArt.Zwischensumme);

        var fk = Cent(auftrag.Arbeitsgaenge.Sum(ag => ((ag.RuestzeitMin / n) + ag.StueckzeitMin) * ag.StundensatzEuro / 60m));
        Zeile("40", "Fertigungskosten", fk, ZeilenArt.Position,
            weg: $"Summe (tr / n + te) × Stundensatz, {auftrag.Arbeitsgaenge.Count} {(auftrag.Arbeitsgaenge.Count == 1 ? "Arbeitsgang" : "Arbeitsgänge")}");

        var sekf = Cent(auftrag.SondereinzelkostenFertigungJeLos / n);
        Zeile("50", "Sondereinzelkosten Fertigung", sekf, ZeilenArt.Position,
            weg: $"{auftrag.SondereinzelkostenFertigungJeLos.ToString("N2", De)}\u00a0€ je Los / {n.ToString("N0", De)} Stk");

        var fl = Cent(auftrag.Fremdleistungen.Sum(f => f.PreisJeStueck));
        Zeile("60", "Fremdleistungen", fl, ZeilenArt.Position,
            weg: auftrag.Fremdleistungen.Count == 0 ? null : string.Join(", ", auftrag.Fremdleistungen.Select(f => f.Bezeichnung)));
        var flz = Zuschlag(fl, z.FremdleistungszuschlagProzent);
        Zeile("70", "Fremdleistungszuschlag", flz, ZeilenArt.Position, fl, z.FremdleistungszuschlagProzent);

        var hk = mk + fk + sekf + fl + flz;
        Zeile("80", "Herstellkosten", hk, ZeilenArt.Zwischensumme);
        var vwgk = Zuschlag(hk, z.VerwaltungsgemeinkostenProzent);
        Zeile("90", "Verwaltungsgemeinkosten", vwgk, ZeilenArt.Position, hk, z.VerwaltungsgemeinkostenProzent);
        var vtgk = Zuschlag(hk, z.VertriebsgemeinkostenProzent);
        Zeile("100", "Vertriebsgemeinkosten", vtgk, ZeilenArt.Position, hk, z.VertriebsgemeinkostenProzent);
        var sk = hk + vwgk + vtgk;
        Zeile("110", "Selbstkosten", sk, ZeilenArt.Zwischensumme);
        var gewinn = Zuschlag(sk, z.GewinnProzent);
        Zeile("120", "Gewinn", gewinn, ZeilenArt.Position, sk, z.GewinnProzent);
        var bvp = sk + gewinn;
        var skonto = Cent((bvp / (1m - (z.SkontoProzent / 100m))) - bvp);
        Zeile("130", "Skonto im Hundert", skonto, ZeilenArt.Position, bvp, z.SkontoProzent);
        Zeile("140", "Verkaufspreis je Stück", bvp + skonto, ZeilenArt.Ergebnis);
        return zeilen;
    }

    private static decimal Cent(decimal betrag) => Math.Round(betrag, 2, MidpointRounding.AwayFromZero);

    private static decimal Zuschlag(decimal basis, decimal prozent) => Cent(basis * prozent / 100m);
}
