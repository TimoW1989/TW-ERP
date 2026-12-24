using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Während der Eingabe ist ein Element immer erst leer: Jeder Typ jeder Technologie rechnet mit leeren und mit Nullwerten, ohne
/// abzubrechen, nennt das fehlende Feld und lässt die Zeiten der übrigen Elemente stehen.
/// </summary>
public class ElementeLeerUndNullTests
{
    public static TheoryData<string, string> Typen()
    {
        var daten = new TheoryData<string, string>();
        foreach (var t in Detailtechnologien.Standard.Alle)
        {
            foreach (var typ in t.Elemente.Typen)
            {
                daten.Add(t.Kennung, typ.Typ);
            }
        }
        return daten;
    }

    private static IDetailtechnologie Technologie(string kennung) => Detailtechnologien.Standard.Finde(kennung)!;

    private static IReadOnlyList<Parameterdefinition> Felder(string technologie, string typ)
    {
        var elemente = Technologie(technologie).Elemente;
        return elemente.ParameterVon(elemente.Finde(typ)!);
    }

    /// <summary>Köpfe: leer, nur Werkstoff, dazu alle Zahlenfelder mit brauchbaren Maßen, und alle Zahlenfelder 0.</summary>
    private static IEnumerable<(string Name, Detailkopf Kopf)> Koepfe(string technologie)
    {
        var werkstoff = Zerspanungskopf.Neu("P2", "HM");
        var zahlen = Technologie(technologie).Kopffelder.Where(k => k.Typ != Parametertyp.Auswahl).Select(k => k.Name).ToList();
        Detailkopf Mit(decimal wert) => zahlen.Aggregate(werkstoff, (k, f) => k.MitWert(f, wert));
        yield return ("leer", Detailkopf.Leer);
        yield return ("Werkstoff", werkstoff);
        yield return ("voll", Mit(2m));
        yield return ("null", Mit(0m));
    }

    private static Detailergebnis Rechne(string technologie, Detailkopf kopf, params Elementeingabe[] elemente)
    {
        var t = Technologie(technologie);
        var maschine = new Maschinendaten(4000, 10m, 5m, "Arbeitsplatz 1", null, [technologie], 5000);
        return Detailrechner.Berechne(new Detailauftrag(kopf, [new Aufspannung(null, 20m, 0m, elemente)], Technologie: technologie, Regelwerk: t.Regelwerk), maschine);
    }

    private static Dictionary<string, decimal?> Gefuellt(string technologie, string typ) =>
        Felder(technologie, typ).Where(p => !p.Optional && p.Standard is null).ToDictionary(p => p.Name, p => (decimal?)(p.Name is "dVon" or "dGross" or "dAussen" ? 40m : 20m));

    [Theory]
    [MemberData(nameof(Typen))]
    public void Leere_und_Nullwerte_brechen_die_Rechnung_nicht_ab(string technologie, string typ)
    {
        var felder = Felder(technologie, typ);
        var voll = Gefuellt(technologie, typ);
        var faelle = new List<(string Name, Dictionary<string, decimal?> Werte)>
        {
            ("alles leer", []),
            ("alles null", felder.ToDictionary(p => p.Name, _ => (decimal?)0m)),
            ("alles gelöscht", felder.ToDictionary(p => p.Name, _ => (decimal?)null)),
            ("gefüllt", voll),
        };
        foreach (var a in felder)
        {
            faelle.Add(($"{a.Name} leer", new(voll) { [a.Name] = null }));
            faelle.Add(($"{a.Name} 0", new(voll) { [a.Name] = 0m }));
            faelle.Add(($"nur {a.Name}", new() { [a.Name] = a.Max ?? 20m }));
            faelle.AddRange(felder.Where(b => b != a).Select(b => ($"{a.Name} leer, {b.Name} 0", new Dictionary<string, decimal?>(voll) { [a.Name] = null, [b.Name] = 0m })));
        }
        var abgebrochen = new List<string>();
        foreach (var (kopfname, kopf) in Koepfe(technologie))
        {
            foreach (var (name, werte) in faelle)
            {
                try
                {
                    var e = Rechne(technologie, kopf, new Elementeingabe(typ, null, null, werte)).Elemente.Single();
                    Assert.True(e.Rechenbar || e.Meldungen.Any(m => m.Schwere == Schwere.Fehler), $"{name}: nicht rechenbar ohne Grund");
                }
                catch (Exception ex) when (ex is ArithmeticException or InvalidOperationException or ArgumentException)
                {
                    abgebrochen.Add($"Kopf {kopfname}, {name}: {ex.GetType().Name}");
                }
            }
        }
        Assert.Empty(abgebrochen);
    }

    [Theory]
    [MemberData(nameof(Typen))]
    public void Jedes_leere_Pflichtfeld_wird_an_seinem_Feld_genannt(string technologie, string typ)
    {
        var pflicht = Felder(technologie, typ).Where(p => !p.Optional && p.Standard is null).ToList();
        var e = Rechne(technologie, Zerspanungskopf.Neu("P2", "HM"), new Elementeingabe(typ, null, null, new Dictionary<string, decimal?>())).Elemente.Single();
        Assert.All(pflicht, p => Assert.Single(e.Meldungen, m => m.Parameter == p.Name && m.Schwere == Schwere.Fehler && m.Text == $"{p.Bezeichnung} fehlt."));
    }

    /// <summary>Bohren mit Tiefe, aber ohne Ø: genau ein Feld ist rot, der Ø (vorher Division durch 0, HTTP 500).</summary>
    [Theory]
    [InlineData("fraesen", "bohren", "Ø fehlt.")]
    [InlineData("bohren", "bohren", "Ø fehlt.")]
    [InlineData("drehen", "bohren-zentrisch", "Ø fehlt.")]
    [InlineData("fraesen", "senken", "Senk-Ø fehlt.")]
    [InlineData("fraesen", "reiben", "Ø fehlt.")]
    [InlineData("fraesen", "gewindebohren", "Nenn-Ø fehlt.")]
    public void Ohne_Durchmesser_ist_genau_dieses_Feld_rot(string technologie, string typ, string text)
    {
        var e = Rechne(technologie, Zerspanungskopf.Neu("P2", "HM"), new Elementeingabe(typ, null, null, new Dictionary<string, decimal?> { ["tiefe"] = 20m })).Elemente.Single();
        Assert.Equal(new Meldung(Schwere.Fehler, text, 1, "d"), Assert.Single(e.Meldungen, m => m.Parameter is not null));
    }

    [Theory]
    [MemberData(nameof(Typen))]
    public void Ein_leeres_Element_laesst_die_Zeiten_der_uebrigen_stehen(string technologie, string typ)
    {
        var kopf = Zerspanungskopf.Neu("P2", "HM");
        var planzeit = new Elementeingabe("planzeit", "Messen", null, new Dictionary<string, decimal?> { ["zeitJeStueck"] = 3m });
        var ergebnis = Rechne(technologie, kopf, planzeit, new Elementeingabe(typ, null, null, new Dictionary<string, decimal?>()));
        Assert.Equal(3m, ergebnis.Elemente[0].TnMin);
        Assert.True(ergebnis.TeMin > 3m);
    }
}
