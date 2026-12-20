using System.Globalization;

namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Zuschlagskalkulation für ein Teil.
///
/// Rundungsregel (bewusst festgelegt, damit der angezeigte Rechenweg aufgeht):
/// jede Schemazeile wird kaufmännisch auf Cent gerundet, Zwischensummen sind die
/// Summe der gerundeten Zeilen, und Zuschläge rechnen auf die gerundete Basis.
/// Ausnahme Fertigungskosten: Sie sind die gerundete Summe der ungerundeten
/// Arbeitsgangkosten, damit Kleinstbeträge bei großen Losen nicht verloren gehen.
/// </summary>
public static class Zuschlagskalkulation
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static Kalkulationsergebnis Berechne(Kalkulationsauftrag auftrag)
    {
        Pruefe(auftrag);

        var n = auftrag.Losgroesse;
        var z = auftrag.Zuschlaege;
        var zeilen = new List<Schemazeile>();

        // Material
        var mek = Cent(auftrag.MaterialeinzelkostenJeStueck);
        zeilen.Add(new("10", "Materialeinzelkosten", mek, ZeilenArt.Position, Rechenweg: auftrag.MaterialHinweis));
        var mgk = Zuschlag(mek, z.MaterialgemeinkostenProzent);
        zeilen.Add(new("20", "Materialgemeinkosten", mgk, ZeilenArt.Position, mek, z.MaterialgemeinkostenProzent));
        var mk = mek + mgk;
        zeilen.Add(new("30", "Materialkosten", mk, ZeilenArt.Zwischensumme));

        // Fertigung
        var ags = auftrag.Arbeitsgaenge.Select(ag =>
        {
            var zeitJeStueck = ag.RuestzeitMin / n + ag.StueckzeitMin;
            var exakt = zeitJeStueck * ag.StundensatzEuro / 60m;
            return new Arbeitsgangkosten(ag.Nummer, ag.Bezeichnung, zeitJeStueck, Cent(exakt), exakt);
        }).ToList();
        var fk = Cent(ags.Sum(a => a.KostenJeStueckExakt));
        zeilen.Add(new("40", "Fertigungskosten", fk, ZeilenArt.Position,
            Rechenweg: $"Summe (tr / n + te) × Stundensatz, {ags.Count} {(ags.Count == 1 ? "Arbeitsgang" : "Arbeitsgänge")}"));

        var sekf = Cent(auftrag.SondereinzelkostenFertigungJeLos / n);
        zeilen.Add(new("50", "Sondereinzelkosten Fertigung", sekf, ZeilenArt.Position,
            Rechenweg: $"{Euro(auftrag.SondereinzelkostenFertigungJeLos)} je Los / {n.ToString("N0", De)} Stk"));

        // Fremdleistung
        var fl = Cent(auftrag.Fremdleistungen.Sum(f => f.PreisJeStueck));
        zeilen.Add(new("60", "Fremdleistungen", fl, ZeilenArt.Position,
            Rechenweg: auftrag.Fremdleistungen.Count == 0 ? null : string.Join(", ", auftrag.Fremdleistungen.Select(f => f.Bezeichnung))));
        var flz = Zuschlag(fl, z.FremdleistungszuschlagProzent);
        zeilen.Add(new("70", "Fremdleistungszuschlag", flz, ZeilenArt.Position, fl, z.FremdleistungszuschlagProzent));

        var hk = mk + fk + sekf + fl + flz;
        zeilen.Add(new("80", "Herstellkosten", hk, ZeilenArt.Zwischensumme));

        // Verwaltung, Vertrieb
        var vwgk = Zuschlag(hk, z.VerwaltungsgemeinkostenProzent);
        zeilen.Add(new("90", "Verwaltungsgemeinkosten", vwgk, ZeilenArt.Position, hk, z.VerwaltungsgemeinkostenProzent));
        var vtgk = Zuschlag(hk, z.VertriebsgemeinkostenProzent);
        zeilen.Add(new("100", "Vertriebsgemeinkosten", vtgk, ZeilenArt.Position, hk, z.VertriebsgemeinkostenProzent));
        var sk = hk + vwgk + vtgk;
        zeilen.Add(new("110", "Selbstkosten", sk, ZeilenArt.Zwischensumme));

        // Gewinn, Skonto im Hundert
        var gewinn = Zuschlag(sk, z.GewinnProzent);
        zeilen.Add(new("120", "Gewinn", gewinn, ZeilenArt.Position, sk, z.GewinnProzent));
        var barverkaufspreis = sk + gewinn;
        var skonto = Cent(barverkaufspreis / (1m - z.SkontoProzent / 100m) - barverkaufspreis);
        zeilen.Add(new("130", "Skonto im Hundert", skonto, ZeilenArt.Position, barverkaufspreis, z.SkontoProzent));
        var vk = barverkaufspreis + skonto;
        zeilen.Add(new("140", "Verkaufspreis je Stück", vk, ZeilenArt.Ergebnis));

        return new Kalkulationsergebnis(auftrag.Bezeichnung, n, zeilen, ags, mk, fk, hk, sk, vk);
    }

    public static IReadOnlyList<Staffelstufe> Staffel(Kalkulationsauftrag auftrag, IEnumerable<int> losgroessen) =>
        losgroessen.Distinct().Order().Select(n =>
        {
            var e = Berechne(auftrag with { Losgroesse = n });
            return new Staffelstufe(n, e.Herstellkosten, e.VerkaufspreisJeStueck, e.VerkaufspreisJeLos);
        }).ToList();

    internal static decimal Cent(decimal betrag) => Math.Round(betrag, 2, MidpointRounding.AwayFromZero);

    private static decimal Zuschlag(decimal basis, decimal prozent) => Cent(basis * prozent / 100m);

    private static string Euro(decimal betrag) => betrag.ToString("N2", De) + "\u00a0€";

    private static void Pruefe(Kalkulationsauftrag auftrag)
    {
        if (auftrag.Losgroesse <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(auftrag), auftrag.Losgroesse, "Losgröße muss größer 0 sein.");
        }
        if (auftrag.MaterialeinzelkostenJeStueck < 0 || auftrag.SondereinzelkostenFertigungJeLos < 0)
        {
            throw new ArgumentException("Material- und Sondereinzelkosten dürfen nicht negativ sein.", nameof(auftrag));
        }
        foreach (var ag in auftrag.Arbeitsgaenge)
        {
            if (ag.RuestzeitMin < 0 || ag.StueckzeitMin < 0 || ag.StundensatzEuro < 0)
            {
                throw new ArgumentException($"Arbeitsgang {ag.Nummer}: Zeiten und Stundensatz dürfen nicht negativ sein.", nameof(auftrag));
            }
        }
        if (auftrag.Fremdleistungen.Any(f => f.PreisJeStueck < 0))
        {
            throw new ArgumentException("Fremdleistungen dürfen nicht negativ sein.", nameof(auftrag));
        }
        if (auftrag.Zuschlaege.SkontoProzent is < 0 or >= 100)
        {
            throw new ArgumentOutOfRangeException(nameof(auftrag), auftrag.Zuschlaege.SkontoProzent, "Skonto muss zwischen 0 und unter 100 % liegen.");
        }
    }
}
