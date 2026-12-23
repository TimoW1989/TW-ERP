using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Was ein Beleg unter dem Mindestauftragswert tut (Einstellung je Mandant); den Betrag selbst führt der Kundenstamm.</summary>
public enum Mindermengenart
{
    /// <summary>Bis auf den Mindestauftragswert auffüllen.</summary>
    Auffuellen,

    /// <summary>Fester Betrag, solange der Warenwert darunter liegt.</summary>
    Pauschale,
}

/// <param name="MindestwertEuro">0 = keiner; null = ohne Kunde oder nicht bekannt.</param>
/// <param name="Eigener">Eigener Wert des Kunden statt des Standards.</param>
/// <param name="PauschaleEuro">Nur bei <see cref="Mindermengenart.Pauschale"/>.</param>
public sealed record Mindermengenregel(decimal? MindestwertEuro, bool Eigener = false, Mindermengenart Art = Mindermengenart.Auffuellen, decimal? PauschaleEuro = null);

/// <summary>
/// Belegregeln in fester Reihenfolge (Konzept Preise, Abschnitt 7): Zuschläge je Position, Summe Warenwert, Zuschläge auf den Beleg, Mindestauftragswert. Jede Zeile wird für
/// sich auf Cent gerundet. Der Mindestauftragswert misst sich am Warenwert ohne Zuschläge, sonst hinge er von seiner eigenen Folge ab.
/// </summary>
public static class Belegrechnung
{
    private const string Euro = "EUR";

    /// <param name="kunden">Wirksame Nummer zuerst, dann die ersetzten; leer ohne Kunde.</param>
    public static Belegregeln Rechne(Beleganfrage beleg, IReadOnlyList<string> kunden, IReadOnlyCollection<Zuschlagsregel> regeln, Mindermengenregel mindermenge)
    {
        ArgumentNullException.ThrowIfNull(beleg);
        ArgumentNullException.ThrowIfNull(kunden);
        ArgumentNullException.ThrowIfNull(regeln);
        ArgumentNullException.ThrowIfNull(mindermenge);
        var zeilen = new List<Zuschlagszeile>();
        var saetze = new List<Zuschlagssatz>();
        var fehlt = new List<string>();
        void Satz(Zuschlagsregel r, int? position) => saetze.Add(new(r.Art, r.Bezeichnung, r.Bezug, r.Wert, position));
        void Zeile(Zuschlagsregel r, string rechnung, decimal betrag, int? position)
        {
            if (Geldrundung.Cent(betrag) is > 0 and var b)
            {
                zeilen.Add(new(r.Art, r.Bezeichnung, rechnung, b, position));
            }
        }
        // Beträge stehen in Euro; umgerechnet wird nicht.
        bool InEuro(Zuschlagsregel r)
        {
            if (r.Bezug == Zuschlagsbezug.Prozent || beleg.Waehrung == Euro)
            {
                return true;
            }
            var text = $"{r.Bezeichnung} ist in Euro festgelegt, der Beleg steht in {beleg.Waehrung}; umgerechnet wird nicht.";
            if (!fehlt.Contains(text))
            {
                fehlt.Add(text);
            }
            return false;
        }

        foreach (var p in beleg.Positionen)
        {
            // Kalkulierte Teile haben kein Material: Ihr Preis ist kein Materialpreis.
            if (p.Material is not null && Zuschlagsregeln.Finde(regeln, Zuschlagsart.Materialteuerung, kunden, p.Material, beleg.Stichtag) is { ImBeleg: true, Wert: > 0 } mt && InEuro(mt))
            {
                Satz(mt, p.Nr);
                if (mt.Bezug == Zuschlagsbezug.Prozent)
                {
                    Zeile(mt, $"{Preistext.Geld(p.Positionswert, beleg.Waehrung)} × {Preistext.Zahl(mt.Wert)} %", p.Positionswert * mt.Wert / 100m, p.Nr);
                }
                else if (p.GewichtKg is { } kg)
                {
                    Zeile(mt, $"{Preistext.Menge(kg, "KG")} × {Preistext.Geld(mt.Wert, Euro)}", kg * mt.Wert, p.Nr);
                }
                else
                {
                    fehlt.Add($"{mt.Bezeichnung}: Position {p.Nr} hat kein Gewicht.");
                }
            }
            if (p.Zuschnitte <= 0)
            {
                continue;
            }
            foreach (var art in new[] { Zuschlagsart.Hobelpauschale, Zuschlagsart.Zuschnittpauschale })
            {
                if ((art == Zuschlagsart.Zuschnittpauschale || p.Gehobelt) && Zuschlagsregeln.Finde(regeln, art, kunden, p.Material, beleg.Stichtag) is { Wert: > 0 } r && InEuro(r))
                {
                    Satz(r, p.Nr);
                    if (r.Bezug == Zuschlagsbezug.JePosition)
                    {
                        Zeile(r, "je Position", r.Wert, p.Nr);
                    }
                    else
                    {
                        Zeile(r, $"{Preistext.Menge(p.Zuschnitte, "STK")} × {Preistext.Geld(r.Wert, Euro)}", p.Zuschnitte * r.Wert, p.Nr);
                    }
                }
            }
        }

        var warenwert = beleg.Positionen.Sum(p => Geldrundung.Cent(p.Positionswert));
        if (Zuschlagsregeln.Finde(regeln, Zuschlagsart.Energie, kunden, null, beleg.Stichtag) is { Wert: > 0 } e && beleg.Positionen.Count > 0 && InEuro(e))
        {
            Satz(e, null);
            if (e.Bezug == Zuschlagsbezug.Prozent)
            {
                Zeile(e, $"{Preistext.Geld(warenwert, beleg.Waehrung)} Warenwert × {Preistext.Zahl(e.Wert)} %", warenwert * e.Wert / 100m, null);
            }
            else
            {
                if (beleg.Positionen.Where(p => p.GewichtKg is null).Select(p => p.Nr).ToList() is { Count: > 0 } ohne)
                {
                    fehlt.Add($"{e.Bezeichnung}: Ohne Gewicht und deshalb nicht enthalten: Position {string.Join(", ", ohne)}.");
                }
                var kg = beleg.Positionen.Sum(p => p.GewichtKg ?? 0m);
                Zeile(e, $"{Preistext.Menge(kg, "KG")} × {Preistext.Geld(e.Wert, Euro)}", kg * e.Wert, null);
            }
        }

        // Nichts zu berechnen (leer oder alles kostenlos): Dann füllt auch nichts auf.
        if (mindermenge.MindestwertEuro is > 0 and var mindest && warenwert > 0)
        {
            if (beleg.Waehrung != Euro)
            {
                fehlt.Add($"Der Mindestauftragswert steht in Euro, der Beleg in {beleg.Waehrung}; umgerechnet wird nicht.");
            }
            else if (warenwert < mindest)
            {
                var name = Zuschlagsregeln.Name(Zuschlagsart.Mindermenge);
                var woher = mindermenge.Eigener ? "Mindestauftragswert des Kunden" : "Mindestauftragswert";
                if (mindermenge.Art == Mindermengenart.Pauschale)
                {
                    if (mindermenge.PauschaleEuro is > 0 and var pauschale)
                    {
                        zeilen.Add(new(Zuschlagsart.Mindermenge, name, $"Pauschale unter {Preistext.Geld(mindest, Euro)} {woher}", Geldrundung.Cent(pauschale), null));
                    }
                }
                else
                {
                    zeilen.Add(new(Zuschlagsart.Mindermenge, name, $"{Preistext.Geld(mindest, Euro)} {woher} − {Preistext.Geld(warenwert, Euro)} Warenwert", mindest - warenwert, null));
                }
            }
        }
        return new(zeilen, warenwert, warenwert + zeilen.Sum(z => z.Betrag), [.. fehlt.Select(t => new Preishinweis(Preishinweisart.ZuschlagFehlt, t, true))])
        {
            Mengenvorteile = [.. beleg.Positionen.Select(Vorteil).OfType<Mengenvorteil>()],
            Saetze = saetze,
            Mindestauftragswert = mindermenge.MindestwertEuro is > 0 and var betrag && beleg.Waehrung == Euro && (mindermenge.Art == Mindermengenart.Auffuellen || mindermenge.PauschaleEuro > 0)
                ? new(betrag, mindermenge.Art == Mindermengenart.Pauschale ? mindermenge.PauschaleEuro : null) : null,
        };

        // Den ganzen Beleg mit der größeren Menge noch einmal rechnen: Auffüllen oder Zuschläge je kg können den Vorteil aufheben.
        Mengenvorteil? Vorteil(Belegposition p, int i)
        {
            var passend = p.Groessere.Where(g => g.Waehrung == beleg.Waehrung && g.Ersparnis > 0 && g.Gesamtpreis + g.Ersparnis == p.Positionswert).OrderBy(g => g.Menge).ToList();
            if (passend.Count == 0)
            {
                return null;
            }
            List<Belegposition> ohne = [.. beleg.Positionen.Select(x => x with { Groessere = [] })];
            var jetzt = Rechne(beleg with { Positionen = ohne }, kunden, regeln, mindermenge).Summe;
            return passend.Find(g =>
            {
                List<Belegposition> groesser = [.. ohne];
                groesser[i] = ohne[i] with { Positionswert = g.Gesamtpreis, GewichtKg = g.GewichtKg, Zuschnitte = g.Zuschnitte };
                return Rechne(beleg with { Positionen = groesser }, kunden, regeln, mindermenge).Summe < jetzt;
            }) is { } vorteil ? vorteil with { Position = p.Nr } : null;
        }
    }
}
