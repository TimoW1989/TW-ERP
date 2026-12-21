using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Kalkulationsschema als Daten (Konzept 4, Paket 2): Handreferenz des zweiten Schemas, Prüfungen mit Meldung am Feld,
/// Satzübersteuerung mit Herkunft, Festbeträge und das Standardschema als Daten gleich der Konstante aus Paket 1.
/// </summary>
public class KalkulationsschemaTests
{
    private static readonly Kalkulationsschema Fgk = Beispielkalkulation.FgkProvision();

    private static Schemazeile Zeile(Kalkulationsergebnis e, string nr) => e.Schema.Single(z => z.Zeile == nr);

    private static Kalkulationsschema MitZeilen(Kalkulationsschema s, Func<List<Schemazeilenvorgabe>, List<Schemazeilenvorgabe>> aendern) =>
        s with { Zeilen = aendern([.. s.Zeilen]) };

    private static IReadOnlyList<Schemafehler> Fehler(Kalkulationsschema s) => Schemapruefung.Pruefe(s);

    [Fact]
    public void Mitgelieferte_Schemata_sind_gueltig()
    {
        Assert.Empty(Fehler(Standardschema.Vorlage));
        Assert.Empty(Fehler(Fgk));
    }

    /// <summary>
    /// Handreferenz Konsole 3 mm, 50 Stück, Schema FGK-PROVISION 1 (exakte Dezimalrechnung):
    /// Maschine Σ (tr + 50 × te) / 60 × MS = 46/60×110 + 45/60×18 + 80/60×58 + 130/60×30 = 84,3333 + 13,50 + 77,3333 + 65,00 = 240,1667;
    /// Lohn Σ (tr + 50 × te) / 60 × LS = 46/60×35 + 45/60×40 + 80/60×37 + 130/60×42 = 26,8333 + 30,00 + 49,3333 + 91,00 = 197,1667;
    /// FGK 60 % = 118,30; Fertigungskosten 555,6333; Material 232,00 + 8 % = 250,56; Programm 45,00; Pulvern 50 × 3,99 = 199,50 + 10 % = 19,95;
    /// HK 1.070,6433; VwGK 9 % 96,3579; VtGK 6 % 64,2386; SK 1.231,2398; Gewinn 12 % 147,7488; Barverkaufspreis 1.378,9886;
    /// Provision 5 % i. H. 1.378,9886 / 0,95 − 1.378,9886 = 72,5783; Skonto 2 % i. H. auf 1.451,5670 = 29,6238; VK 1.481,1908 → 29,62 € je Stück.
    /// </summary>
    [Fact]
    public void Zweites_Schema_mit_FGK_auf_Lohn_und_Provision_rechnet_die_Handreferenz()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(), Fgk);

        decimal Exakt(string nr) => Math.Round(Zeile(e, nr).Exakt, 4);
        Assert.Equal(232.0000m, Exakt("10"));
        Assert.Equal(18.5600m, Exakt("20"));
        Assert.Equal(240.1667m, Exakt("40"));
        Assert.Equal(197.1667m, Exakt("41"));
        Assert.Equal(118.3000m, Exakt("42"));
        Assert.Equal(555.6333m, Exakt("45"));
        Assert.Equal(199.5000m, Exakt("60"));
        Assert.Equal(1070.6433m, Exakt("80"));
        Assert.Equal(1231.2398m, Exakt("110"));
        Assert.Equal(1378.9886m, Exakt("125"));
        Assert.Equal(72.5783m, Exakt("130"));
        Assert.Equal(29.6238m, Exakt("135"));
        Assert.Equal(1481.1908m, Exakt("140"));
        Assert.Equal(29.62m, e.PreisJePreiseinheit);
        Assert.Equal(1481.00m, e.Positionswert);
        Assert.Equal("FGK-PROVISION 1", e.SchemaKennung);
        Assert.Equal("Fertigungsgemeinkosten auf Lohn, Provision", e.SchemaBezeichnung);
        Assert.Equal(1070.64m, Rechenkern.Cent(e.Herstellkosten));
        Assert.Equal(1231.24m, Rechenkern.Cent(e.Selbstkosten));
        Assert.Equal("60 % von Zeile 41", Zeile(e, "42").Rechenweg);
        Assert.Equal("5 % im Hundert: 1.378,9886\u00a0€ / 0,95 − 1.378,9886\u00a0€", Zeile(e, "130").Rechenweg);
        Assert.StartsWith("0010: 15 min / 60 × 35,00 €/h; ", Zeile(e, "41").Rechenweg, StringComparison.Ordinal);
    }

    [Fact]
    public void Referenzen_aus_Paket_1_bleiben_mit_dem_Standardschema_als_Daten_unveraendert()
    {
        Assert.Equal(25.03m, Rechenkern.Berechne(Beispielkalkulation.Konsole(), Standardschema.Vorlage).PreisJePreiseinheit);
        Assert.Equal(202.35m, Rechenkern.Berechne(Beispielkalkulation.Konsole(1), Standardschema.Vorlage).PreisJePreiseinheit);
        var buchse = Rechenkern.Berechne(Beispielkalkulation.Distanzbuchse(), Standardschema.Vorlage);
        Assert.Equal(217.27m, buchse.PreisJePreiseinheit);
        Assert.Equal(1086.35m, buchse.Positionswert);
    }

    [Fact]
    public void Uebersteuerter_Satz_zeigt_Herkunft_und_rechnet()
    {
        var a = Beispielkalkulation.Konsole() with { Saetze = [new Satzwert("100", 9m)] };

        var e = Rechenkern.Berechne(a, Standardschema.Vorlage);

        Assert.Equal(Satzherkunft.Uebersteuert, Zeile(e, "100").Herkunft);
        Assert.Equal(9m, Zeile(e, "100").SatzProzent);
        Assert.Equal(Satzherkunft.Schema, Zeile(e, "90").Herkunft);
        Assert.Null(Zeile(e, "80").Herkunft);
        Assert.True(e.VerkaufspreisExakt > Rechenkern.Berechne(Beispielkalkulation.Konsole()).VerkaufspreisExakt);
    }

    [Fact]
    public void Nicht_uebersteuerbarer_oder_unbekannter_Satz_wird_abgelehnt()
    {
        var gesperrt = MitZeilen(Standardschema.Vorlage, z => [.. z.Select(x => x.Nummer == "90" ? x with { Uebersteuerbar = false } : x)]);

        var ex1 = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Beispielkalkulation.Konsole() with { Saetze = [new Satzwert("90", 10m)] }, gesperrt));
        var ex2 = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Beispielkalkulation.Konsole() with { Saetze = [new Satzwert("42", 10m)] }));

        Assert.StartsWith("Zeile 90 Verwaltungsgemeinkosten: Der Satz ist im Schema nicht übersteuerbar.", ex1.Message, StringComparison.Ordinal);
        Assert.StartsWith("Satz für Zeile 42: Schema STANDARD 1 hat keine solche Zeile mit Satz.", ex2.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Festbetragsbezug.JeStueck, 50 * 1.5)]
    [InlineData(Festbetragsbezug.JeLos, 2 * 1.5)]
    [InlineData(Festbetragsbezug.JeStaffelmenge, 1.5)]
    public void Festbetrag_je_Stueck_Los_oder_Staffelmenge(Festbetragsbezug bezug, double erwartet)
    {
        var schema = MitZeilen(Standardschema.Vorlage, z =>
        {
            z.Insert(z.FindIndex(x => x.Nummer == "80"), new("75", "Verpackung", Zeilentyp.Festbetrag, [], [], BetragEuro: 1.5m, Bezug: bezug));
            return [.. z.Select(x => x.Nummer == "80" ? x with { Basis = [.. x.Basis, "75"] } : x)];
        });
        Assert.Empty(Fehler(schema));

        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(), 50, 25, schema);
        var ohne = Rechenkern.Berechne(Beispielkalkulation.Konsole(), 50, 25, Standardschema.Vorlage);

        Assert.Equal((decimal)erwartet, Zeile(e, "75").Exakt);
        Assert.Equal(ohne.Herstellkosten + (decimal)erwartet, e.Herstellkosten);
    }

    public static TheoryData<string, string, string> Ungueltig => new()
    {
        { "Vorwaertsbezug", "zeilen[1].basis", "Zeile 20: Basis 30 ist keine frühere Zeile (Vorwärtsbezug oder Zyklus)." },
        { "UnbekannteBasis", "zeilen[1].basis", "Zeile 20: Basis 11 gibt es nicht." },
        { "FehlendeKostenart", "zeilen", "Kostenart „Fremdleistung“ fehlt: sie muss in genau einer Kostenart-Zeile stehen, sonst fallen Kosten unter den Tisch." },
        { "DoppelteKostenart", "zeilen", "Kostenart „Laufen Lohn“ steht mehrfach (Zeilen 41, 43) und würde doppelt gezählt." },
        { "FehlendeRolle", "zeilen", "Die Rolle „Herstellkosten“ fehlt; genau eine Zeile muss sie tragen." },
        { "DoppelteRolle", "zeilen[10].rolle", "Die Rolle „Herstellkosten“ darf nur einmal vorkommen (Zeilen 80, 90)." },
        { "DoppelteNummer", "zeilen[4].nummer", "Zeile 40 gibt es zweimal." },
        { "NichtImPreis", "zeilen[5]", "Zeile 42 fließt nicht in den Verkaufspreis ein (keine Summe bis zur Zeile 140 enthält sie)." },
        { "Doppelt", "zeilen[0]", "Zeile 10 geht 2-mal in den Verkaufspreis ein und würde doppelt gezählt." },
        { "ImHundert", "zeilen[14].satzProzent", "Zeile 130: Ein Satz im Hundert muss zwischen 0 und unter 100 % liegen." },
        { "Kennung", "kennung", "Die Kennung braucht 1 bis 20 Zeichen: Großbuchstaben, Ziffern, Binde- oder Unterstrich (z. B. LOHNARBEIT)." },
        { "OhneBasis", "zeilen[1].basis", "Zeile 20: Die Basis fehlt (frühere Zeilen, z. B. 10, 20)." },
        { "SeparatAlsBasis", "zeilen[16].basis", "Zeile 140: Basis 150 ist „Einmalkosten separat“ und gehört nicht zum Stückpreis." },
    };

    [Theory]
    [MemberData(nameof(Ungueltig))]
    public void Ungueltige_Schemata_werden_mit_Meldung_am_Feld_abgelehnt(string fall, string feld, string meldung)
    {
        Schemazeilenvorgabe Z(List<Schemazeilenvorgabe> z, string nr) => z.Single(x => x.Nummer == nr);
        var s = Standardschema.Vorlage;
        var schema = fall switch
        {
            "Vorwaertsbezug" => MitZeilen(s, z => { z[1] = z[1] with { Basis = ["30"] }; return z; }),
            "UnbekannteBasis" => MitZeilen(s, z => { z[1] = z[1] with { Basis = ["11"] }; return z; }),
            "FehlendeKostenart" => MitZeilen(s, z => { z[7] = z[7] with { Kostenarten = [Kostenart.Verbrauch] }; z[5] = z[5] with { Kostenarten = [] }; z.RemoveAt(5); return [.. z.Select(x => x with { Basis = [.. x.Basis.Where(b => b != "42")] })]; }),
            "DoppelteKostenart" => MitZeilen(s, z => { z.Insert(6, new("43", "Lohn doppelt", Zeilentyp.Kostenart, [Kostenart.LaufenLohn], [])); return z; }),
            "FehlendeRolle" => MitZeilen(s, z => { z[9] = z[9] with { Rolle = Schemarolle.Keine }; return z; }),
            "DoppelteRolle" => MitZeilen(s, z => { z[10] = z[10] with { Rolle = Schemarolle.Herstellkosten }; return z; }),
            "DoppelteNummer" => MitZeilen(s, z => { z[4] = z[4] with { Nummer = "40" }; return z; }),
            "NichtImPreis" => MitZeilen(s, z => { var i = z.IndexOf(Z(z, "80")); z[i] = z[i] with { Basis = [.. z[i].Basis.Where(b => b != "42")] }; return z; }),
            "Doppelt" => MitZeilen(s, z => { var i = z.IndexOf(Z(z, "80")); z[i] = z[i] with { Basis = [.. z[i].Basis, "10"] }; return z; }),
            "ImHundert" => MitZeilen(s, z => { z[14] = z[14] with { SatzProzent = 100m }; return z; }),
            "Kennung" => s with { Kennung = "klein" },
            "OhneBasis" => MitZeilen(s, z => { z[1] = z[1] with { Basis = [] }; return z; }),
            _ => MitZeilen(s, z => { var vk = z[15]; z.RemoveAt(15); z.Add(vk with { Basis = [.. vk.Basis, "150"] }); return z; }),
        };

        var fehler = Fehler(schema);

        Assert.Contains(new Schemafehler(feld, meldung), fehler);
    }

    [Fact]
    public void Ungueltiges_Schema_rechnet_nicht()
    {
        var kaputt = MitZeilen(Standardschema.Vorlage, z => { z[1] = z[1] with { Basis = ["30"] }; return z; });

        var ex = Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(Beispielkalkulation.Konsole(), kaputt));

        Assert.StartsWith("Schema STANDARD 1 ist ungültig: Zeile 20: Basis 30 ist keine frühere Zeile", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Summe_nur_als_Zuschlagsbasis_ist_erlaubt_ungenutzte_nicht()
    {
        // „Fertigung“ 45 = 40 + 41 nur als Basis eines Zuschlags: erlaubt. Ohne Verwendung: Meldung.
        var basis = MitZeilen(Standardschema.Vorlage, z =>
        {
            var i = z.FindIndex(x => x.Nummer == "42");
            z.Insert(i, new("45", "Fertigung", Zeilentyp.Summe, [], ["40", "41"]));
            z.Insert(i + 1, new("46", "FGK", Zeilentyp.ZuschlagVomHundert, [], ["45"], 5m));
            return [.. z.Select(x => x.Nummer == "80" ? x with { Basis = [.. x.Basis, "46"] } : x)];
        });
        var ungenutzt = MitZeilen(Standardschema.Vorlage, z => { z.Insert(5, new("45", "Fertigung", Zeilentyp.Summe, [], ["40", "41"])); return z; });

        Assert.Empty(Fehler(basis));
        Assert.Contains(new Schemafehler("zeilen[5]", "Zeile 45 fließt in keine spätere Zeile ein."), Fehler(ungenutzt));
    }

    [Fact]
    public void Standardschema_Saetze_und_Zuschlaege_sind_Umkehrungen()
    {
        var z = new Zuschlagssaetze(1m, 2m, 3m, 4m, 5m, 6m, 7m);

        Assert.Equal(z, Standardschema.Zuschlaege(Standardschema.Saetze(z)));
        Assert.Equal(Standardschema.Vorgabesaetze, Standardschema.Zuschlaege([]));
        Assert.Equal(["20", "70", "90", "100", "120", "130", "150"], Standardschema.Saetze(z).Select(s => s.Zeile));
    }
}
