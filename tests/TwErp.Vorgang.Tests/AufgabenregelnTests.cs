using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Tests;

/// <summary>Abgleich, Eskalationskette, Aktionen und das Sammeln der Anstöße.</summary>
public class AufgabenregelnTests
{
    private static Aufgabensoll Soll(string schluessel, string anlass = "a", string text = "t") => new(schluessel, anlass, text);

    private static Aufgabenist Ist(string schluessel, Aufgabenstatus status, bool vomSystem = false, string anlass = "a", string text = "t") =>
        new(Guid.NewGuid(), schluessel, anlass, text, status, vomSystem);

    [Fact]
    public void Abgleich_legt_an_schliesst_oeffnet_und_achtet_was_ein_Mensch_erledigt_hat()
    {
        var weg = Ist("weg", Aufgabenstatus.InArbeit);
        var zurueck = Ist("zurueck", Aufgabenstatus.Erledigt, vomSystem: true);
        var mensch = Ist("mensch", Aufgabenstatus.Erledigt);
        var gestellt = Ist("gestellt", Aufgabenstatus.Zurueckgestellt, text: "alt");

        var plan = Abgleich.Planen([Soll("neu"), Soll("zurueck"), Soll("mensch"), Soll("gestellt", text: "neu")], [weg, zurueck, mensch, gestellt]);

        Assert.Equal(["neu"], plan.Anlegen.Select(s => s.Schluessel));
        Assert.Equal([zurueck.Id], plan.Oeffnen.Select(o => o.Id));
        Assert.Equal([(gestellt.Id, "neu")], plan.Texte.Select(t => (t.Id, t.Soll.Text)));
        Assert.Equal([weg.Id], plan.Abschliessen);
    }

    [Fact]
    public void Neuer_Anlass_am_selben_Objekt_ist_eine_neue_Aufgabe()
    {
        var alt = Ist("BM-1", Aufgabenstatus.Offen, anlass: "frist:2026-12-01");
        var plan = Abgleich.Planen([Soll("BM-1", "frist:2027-12-01")], [alt]);
        Assert.Equal(("frist:2027-12-01", alt.Id), (plan.Anlegen.Single().Anlass, plan.Abschliessen.Single()));
    }

    private static Aufgabenist Angewandt(Aufgabenist a, Abgleichsplan p) =>
        p.Abschliessen.Contains(a.Id) ? a with { Status = Aufgabenstatus.Erledigt, VomSystemAbgeschlossen = true }
        : p.Oeffnen.Any(o => o.Id == a.Id) ? a with { Status = Aufgabenstatus.Offen, VomSystemAbgeschlossen = false, Text = p.Oeffnen.First(o => o.Id == a.Id).Soll.Text }
        : p.Texte.Any(t => t.Id == a.Id) ? a with { Text = p.Texte.First(t => t.Id == a.Id).Soll.Text }
        : a;

    [Property]
    public Property Nach_dem_Abgleich_ist_genau_das_Soll_offen_und_ein_zweiter_aendert_nichts()
    {
        var schluessel = Gen.Elements("A", "B", "C", "D");
        var soll = Gen.ListOf(from s in schluessel from a in Gen.Elements("x", "y") from t in Gen.Elements("t1", "t2") select Soll(s, a, t));
        var ist = Gen.ListOf(from s in schluessel
                             from a in Gen.Elements("x", "y")
                             from st in Gen.Elements(Enum.GetValues<Aufgabenstatus>())
                             from v in Gen.Elements(true, false)
                             select Ist(s, st, v && !Aufgabenregeln.IstOffen(st), a, "t1"));
        return Prop.ForAll(soll.ToArbitrary(), ist.ToArbitrary(), (s, i) =>
        {
            var bestand = i.DistinctBy(a => (a.Schluessel, a.Anlass)).ToList();
            var plan = Abgleich.Planen(s, bestand);
            var danach = bestand.Select(a => Angewandt(a, plan)).Concat(plan.Anlegen.Select(n => Ist(n.Schluessel, Aufgabenstatus.Offen, anlass: n.Anlass, text: n.Text))).ToList();
            var vonHand = bestand.Where(a => !Aufgabenregeln.IstOffen(a.Status) && !a.VomSystemAbgeschlossen).Select(a => (a.Schluessel, a.Anlass)).ToHashSet();
            var offen = danach.Where(a => Aufgabenregeln.IstOffen(a.Status)).Select(a => (a.Schluessel, a.Anlass)).ToList();
            return offen.Count == offen.Distinct().Count()
                && offen.ToHashSet().SetEquals(s.Select(x => (x.Schluessel, x.Anlass)).Where(x => !vonHand.Contains(x)))
                && Abgleich.Planen(s, danach).Leer;
        });
    }

    [Fact]
    public void Eskalation_folgt_der_Kette_und_endet_auch_bei_einem_Kreis()
    {
        var kette = new Dictionary<string, string?> { ["Werker"] = "Meister", ["Meister"] = "Leitung", ["Leitung"] = null, ["X"] = "Y", ["Y"] = "X" };
        Assert.Equal("Meister", Eskalation.Naechste("Werker", null, kette));
        Assert.Equal("Leitung", Eskalation.Naechste("Werker", "Meister", kette));
        Assert.Null(Eskalation.Naechste("Werker", "Leitung", kette));
        Assert.Equal("Y", Eskalation.Naechste("X", null, kette));
        Assert.Null(Eskalation.Naechste("X", "Y", kette));
        // Kette inzwischen geändert: die zuletzt erreichte Rolle kommt nicht mehr vor.
        Assert.Null(Eskalation.Naechste("Werker", "Fremd", kette));
        Assert.Null(Eskalation.Naechste("Unbekannt", null, kette));
    }

    [Theory]
    [InlineData(Aufgabenaktion.Erledigen, Aufgabenstatus.Zurueckgestellt, false, true)]
    [InlineData(Aufgabenaktion.Annehmen, Aufgabenstatus.Erledigt, false, false)]
    [InlineData(Aufgabenaktion.Weitergeben, Aufgabenstatus.Zurueckgezogen, true, false)]
    [InlineData(Aufgabenaktion.Oeffnen, Aufgabenstatus.Erledigt, false, true)]
    [InlineData(Aufgabenaktion.Oeffnen, Aufgabenstatus.Erledigt, true, false)]
    [InlineData(Aufgabenaktion.Oeffnen, Aufgabenstatus.Offen, false, false)]
    public void Aktionen_je_Status(Aufgabenaktion aktion, Aufgabenstatus status, bool vomSystem, bool erlaubt) =>
        Assert.Equal(erlaubt, Aufgabenregeln.Hindernis(aktion, status, vomSystem) is null);

    [Fact]
    public void Kommentar_ist_nur_mit_Pflicht_noetig_und_begrenzt()
    {
        Assert.Null(Aufgabenregeln.Kommentarfehler(" ", false, "Die Begründung"));
        Assert.Equal("Die Begründung fehlt.", Aufgabenregeln.Kommentarfehler(" ", true, "Die Begründung"));
        Assert.NotNull(Aufgabenregeln.Kommentarfehler(new string('x', Aufgabenregeln.KommentarMaxLaenge + 1), false, "Die Begründung"));
    }

    [Fact]
    public async Task Anstoesse_sammeln_sich_je_Mandant_und_Automatik()
    {
        using var a = new Aufgabenanstoss();
        a.Anstossen("900", "m.a.b", []);
        Assert.False(await a.WartenAsync(TimeSpan.Zero, CancellationToken.None));

        a.Anstossen("900", "m.a.b", ["1", "2"]);
        a.Anstossen("900", "m.a.b", ["2", "3"]);
        a.Anstossen("901", "m.a.b", ["9"]);
        a.Anstossen("900", "m.a.c", [.. Enumerable.Range(0, Aufgabenanstoss.Hoechstens + 1).Select(i => $"{i}")]);
        a.Geschaltet("901", "m.a.b");
        Assert.True(await a.WartenAsync(TimeSpan.Zero, CancellationToken.None));

        var offen = a.Nehmen();
        Assert.Equal(["1", "2", "3"], offen[("900", "m.a.b")]!.Order());
        Assert.Null(offen[("901", "m.a.b")]);
        Assert.Null(offen[("900", "m.a.c")]);
        Assert.Empty(a.Nehmen());
        Assert.False(await a.WartenAsync(TimeSpan.Zero, CancellationToken.None));
    }
}
