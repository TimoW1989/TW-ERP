using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Eltern-Chargen nicht überbuchen: Rest, Überverbrauch nur mit Begründung, Altbestand, Rundung, Gewichtshinweis.</summary>
public class ChargenverwendungTests
{
    /// <summary>Rundstahl Ø 40 aus der Demo: 36 m = 355,125664 kg, davon 6,5 m = 64,119911 kg verwendet ⇒ Rest 29,5 m = 291,005753 kg.</summary>
    [Fact]
    public void Rest_in_kg_und_in_der_Einheit_der_Charge()
    {
        var rest = new Chargenrest(36m, 355.125664m, 64.119911m);
        Assert.Equal(291.005753m, rest.NichtVerwendetKg);
        Assert.Equal(29.5m, Math.Round(rest.NichtVerwendeteMenge, 4));
        Assert.False(rest.Ueberbucht);
        var ueber = new Chargenrest(36m, 355.125664m, 419.245575m);
        Assert.Equal(-64.119911m, ueber.NichtVerwendetKg);
        Assert.True(ueber.Ueberbucht);
        Assert.Equal(0m, new Chargenrest(5m, 0m, 0m).NichtVerwendeteMenge);
    }

    [Fact]
    public void Genau_der_Rest_geht_mehr_nur_mit_Begruendung()
    {
        Assert.Equal(new Verwendungsbefund(40m, false, null), Chargenverwendung.Pruefe("C-1", 100m, 60m, 40m, "unnötiger Grund").Wert);
        var ohne = Chargenverwendung.Pruefe("C-1", 100m, 60m, 45m, "  ");
        Assert.Equal("Von Charge C-1 sind 40 kg von 100 kg noch nicht verwendet; 45 kg sind 5 kg zu viel. "
            + "Menge verringern oder den Überverbrauch begründen (z. B. Messdifferenz).", ohne.Fehler);
        Assert.Equal(new Verwendungsbefund(45m, true, "Messdifferenz"), Chargenverwendung.Pruefe("C-1", 100m, 60m, 45m, " Messdifferenz ").Wert);
        Assert.Contains("höchstens 200 Zeichen", Chargenverwendung.Pruefe("C-1", 100m, 60m, 45m, new string('x', 201)).Fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Rundung_bis_1_g_wird_auf_den_Rest_gekuerzt_sonst_nicht()
    {
        Assert.Equal(new Verwendungsbefund(40m, false, null), Chargenverwendung.Pruefe("C-1", 100m, 60m, 40.001m, null).Wert);
        Assert.False(Chargenverwendung.Pruefe("C-1", 100m, 60m, 40.0011m, null).Ok);
        // Ohne Rest gibt es nichts zu kürzen.
        Assert.False(Chargenverwendung.Pruefe("C-1", 100m, 100m, 0.0005m, null).Ok);
        Assert.Contains("sind 0 kg von 100 kg", Chargenverwendung.Pruefe("C-1", 100m, 120m, 1m, null).Fehler, StringComparison.Ordinal);
    }

    /// <summary>Vor dieser Prüfung überbuchte Bezüge (ohne Grund) lassen sich weiter sichern, aber nicht vergrößern.</summary>
    [Fact]
    public void Altbestand_bleibt_aenderbar_waechst_aber_nicht()
    {
        Assert.Equal(new Verwendungsbefund(50m, true, null), Chargenverwendung.Pruefe("C-1", 100m, 80m, 50m, null, bisherKg: 50m).Wert);
        Assert.Equal(new Verwendungsbefund(30m, true, null), Chargenverwendung.Pruefe("C-1", 100m, 80m, 30m, null, bisherKg: 50m).Wert);
        Assert.False(Chargenverwendung.Pruefe("C-1", 100m, 80m, 51m, null, bisherKg: 50m).Ok);
        // Ein einmal eingetragener Grund lässt sich nicht einfach löschen.
        Assert.False(Chargenverwendung.Pruefe("C-1", 100m, 80m, 50m, null, bisherKg: 50m, bisherGrund: "Messdifferenz").Ok);
    }

    [Fact]
    public void Hinweis_wenn_die_Folgecharge_schwerer_ist_als_der_Einsatz()
    {
        Assert.Equal("Die Charge ist mit 214 kg schwerer als die eingesetzte Menge (49,323 kg, 164,677 kg mehr). Menge, Maße und Eltern-Chargen prüfen.",
            Chargenverwendung.SchwererAlsEinsatz(214m, 49.323m, true));
        Assert.Null(Chargenverwendung.SchwererAlsEinsatz(49.323m, 49.323m, true));
        Assert.Null(Chargenverwendung.SchwererAlsEinsatz(49.324m, 49.323m, true));
        Assert.Null(Chargenverwendung.SchwererAlsEinsatz(10m, 0m, false));
    }

    private static readonly Gen<decimal> Kg = Gen.Choose(1, 50_000_000).Select(n => n / 100_000m);

    [Property]
    public Property Ohne_Begruendung_bleibt_die_Summe_der_Verwendungen_hoechstens_die_Entstehung() =>
        Prop.ForAll(Kg.ToArbitrary(), Gen.ListOf(Kg).ToArbitrary(), (entstehung, wuensche) =>
        {
            var verwendet = 0m;
            foreach (var w in wuensche)
            {
                var b = Chargenverwendung.Pruefe("C", entstehung, verwendet, w, null);
                // Abgewiesen wird genau dann, wenn der Wunsch den Rest um mehr als die Rundung übersteigt.
                if (b.Ok != (w <= entstehung - verwendet || (entstehung > verwendet && w - (entstehung - verwendet) <= Chargenverwendung.RundungKg)))
                {
                    return false;
                }
                verwendet += b.Ok ? b.Wert.MasseKg : 0m;
            }
            return verwendet <= entstehung && new Chargenrest(1m, entstehung, verwendet).NichtVerwendetKg >= 0m;
        });

    [Property]
    public Property Ueberbuchung_traegt_immer_einen_Grund_und_der_vorgeschlagene_Rest_ist_immer_zulaessig() =>
        Prop.ForAll(Kg.ToArbitrary(), Kg.ToArbitrary(), Kg.ToArbitrary(), (entstehung, andere, neu) =>
        {
            var b = Chargenverwendung.Pruefe("C", entstehung, andere, neu, "Messdifferenz");
            var rest = new Chargenrest(1m, entstehung, andere).NichtVerwendetKg;
            return b.Ok && b.Wert.Ueberbucht == (b.Wert.Grund is not null) && b.Wert.Ueberbucht == (andere + b.Wert.MasseKg > entstehung)
                && (rest <= 0m || Chargenverwendung.Pruefe("C", entstehung, andere, rest, null).Ok);
        });
}
