using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Charge, von der ein Rest zurückkommt, wie die Regel sie sieht.</summary>
/// <param name="Artikelmass">Maße des Artikels; bei Platten ist <c>Mass1</c> die Nenndicke.</param>
/// <param name="LaengeMm">Eigenes Maß der Charge, sonst null.</param>
public sealed record Restquelle(Halbzeugform Form, Masse Artikelmass, decimal DichteGcm3, Artikelumrechnung Umrechnung, Menge Menge, decimal MasseKg, decimal? LaengeMm, decimal? BreiteMm, decimal? DickeMm);

/// <summary>
/// Rest zurück: ein Stück mit Maß und tatsächlicher Dicke (Platte), mit Länge (Stange) oder eine Menge (Granulat, Teile). Er ist nie größer, dicker oder schwerer als das, woher er kommt; nach dem Hobeln darf er dünner sein.
/// </summary>
public static class Reststuecke
{
    /// <summary>Kleinste Länge und Breite eines Rests, außer die Charge ist selbst schmaler.</summary>
    public const decimal MassMinMm = 10m;

    public static Restbefund Pruefe(Restquelle q, decimal? menge, decimal? laenge, decimal? breite, decimal? dicke)
    {
        ArgumentNullException.ThrowIfNull(q);
        var fehler = new Dictionary<string, string>();
        var (l0, b0, d0) = (q.LaengeMm ?? q.Artikelmass.Laenge, q.BreiteMm ?? q.Artikelmass.Breite, q.DickeMm ?? q.Artikelmass.Mass1);
        switch (Chargenlage.Restart(q.Form.ToString()))
        {
            case Restmass.Platte:
                Pflicht("laenge", "Die Länge", laenge);
                Pflicht("breite", "Die Breite", breite);
                Pflicht("dicke", "Die Dicke", dicke);
                var schmal = l0 is { } sl0 && b0 is { } sb0 ? Math.Min(sl0, sb0) : b0;
                Millimeter("laenge", laenge, schmal);
                Millimeter("breite", breite, schmal);
                if (fehler.Count == 0)
                {
                    // Ein Stück lässt sich drehen: verglichen wird die lange mit der langen Seite.
                    if (l0 is { } gl && b0 is { } gb && (Math.Max(laenge!.Value, breite!.Value) > Math.Max(gl, gb) || Math.Min(laenge.Value, breite.Value) > Math.Min(gl, gb)))
                    {
                        fehler["laenge"] = $"Größer als die Charge: höchstens {Z(gl)} × {Z(gb)} mm.";
                    }
                    if (d0 is { } gd && dicke > gd)
                    {
                        fehler["dicke"] = $"Dicker als die Charge: höchstens {Z(gd)} mm.";
                    }
                }
                return fehler.Count > 0 ? Schlecht() : Masse(Chargenmassen.Rechne(q.Form, q.Artikelmass, q.DichteGcm3, q.Umrechnung, new(1m, "STK"), laenge, breite, dicke, null), "laenge", 1m, "STK",
                    $"{Z(laenge!.Value)} × {Z(breite!.Value)} × {Z(dicke!.Value)} mm");
            case Restmass.Stange:
                Pflicht("laenge", "Die Länge", laenge);
                Millimeter("laenge", laenge, l0);
                if (fehler.Count == 0 && l0 is { } sl && laenge > sl)
                {
                    fehler["laenge"] = $"Länger als die Charge: höchstens {Z(sl)} mm.";
                }
                if (fehler.Count > 0)
                {
                    return Schlecht();
                }
                var kg = Chargenmassen.Rechne(q.Form, q.Artikelmass, q.DichteGcm3, q.Umrechnung, new(1m, "STK"), laenge, null, null, null);
                // Profile kennen ihr Metergewicht nur aus der Umrechnung.
                return Masse(q.Form != Halbzeugform.Profil && kg.Ok ? kg : Chargenmassen.Rechne(q.Form, q.Artikelmass, q.DichteGcm3, q.Umrechnung, new(laenge!.Value / 1_000m, "M"), null, null, null, null), "laenge", 1m, "STK",
                    $"{Z(laenge!.Value)} mm lang");
            default:
                Pflicht("menge", "Die Menge", menge);
                if (fehler.Count == 0 && menge > q.Menge.Wert)
                {
                    fehler["menge"] = $"Mehr als die Charge: höchstens {Z(q.Menge.Wert)} {Einheiten.Anzeige(q.Menge.Einheit)}.";
                }
                return fehler.Count > 0 ? Schlecht() : Fertig(q.MasseKg * menge!.Value / q.Menge.Wert, menge.Value, q.Menge.Einheit, "", "menge");
        }

        void Pflicht(string feld, string was, decimal? wert)
        {
            if (wert is null)
            {
                fehler[feld] = $"{was} fehlt.";
            }
            else if (wert is <= 0m or > 1_000_000m)
            {
                fehler[feld] = $"{was} muss größer als 0 sein.";
            }
        }

        // „0,4“ sind getippte Meter: Als 0,4 mm läge der Rest im Regal, ohne dass ihn eine Suche je findet.
        void Millimeter(string feld, decimal? wert, decimal? charge)
        {
            if (wert is > 0m and < MassMinMm and var w && !fehler.ContainsKey(feld) && !(charge <= w))
            {
                fehler[feld] = $"Bitte in Millimeter: {Z(w)} m sind {Z(w * 1_000m)} mm. Das kleinste Maß ist {Z(MassMinMm)} mm.";
            }
        }

        Restbefund Schlecht() => new(fehler, 0m, "", 0m, "");

        Restbefund Masse(Kernel.Mengen.Ergebnis<Chargenmasse> kg, string feld, decimal stueck, string einheit, string text)
        {
            if (kg.Ok)
            {
                return Fertig(kg.Wert.MasseKg, stueck, einheit, text, feld);
            }
            fehler[feld] = "Das Gewicht lässt sich nicht berechnen: Am Artikel fehlen Dichte oder Maße.";
            return Schlecht();
        }

        Restbefund Fertig(decimal kg, decimal stueck, string einheit, string text, string feld)
        {
            var masse = Chargenverwendung.Gerundet(kg);
            if (masse > q.MasseKg)
            {
                fehler[feld] = $"Schwerer als die Charge: {Z(masse)} kg von {Z(q.MasseKg)} kg.";
                return Schlecht();
            }
            return new(fehler, stueck, einheit, masse, text);
        }
    }

    private static string Z(decimal wert) => Chargentexte.Z(wert, 3);
}
