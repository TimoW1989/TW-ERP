using TwErp.Druck.Contracts;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Pruefmittel.Persistenz;

namespace TwErp.Pruefmittel.Tests;

/// <summary>Ausgabe, Versand und Rücklauf ohne Datenbank; alle Erwartungen von Hand, alle Tage fest.</summary>
public sealed class VersandTests
{
    private static readonly DateOnly Heute = new(2026, 11, 10);

    private static DateTimeOffset Um(DateOnly tag, int stunde = 12) => new(tag.Year, tag.Month, tag.Day, stunde, 0, 0, TimeSpan.Zero);

    private static Pruefmittelstand Stand(Pruefmittelstatus status, Pruefmittelklasse klasse = Pruefmittelklasse.Ueberwacht, DateOnly? faellig = null, string? sperrtext = null) =>
        new PruefmittelEintrag { Klasse = klasse, Status = status, FaelligAm = faellig, Sperrtext = sperrtext }.Stand;

    // ---- Wer darf raus? ----

    [Fact]
    public void Ausgegeben_wird_nur_was_heute_benutzt_werden_darf()
    {
        Assert.Null(Versandregeln.Ausgabehindernis(Stand(Pruefmittelstatus.Frei, faellig: Heute), Heute));
        Assert.Null(Versandregeln.Ausgabehindernis(Stand(Pruefmittelstatus.Frei, Pruefmittelklasse.Hilfsmittel), Heute));
        Assert.Equal("Die Kalibrierung ist seit dem 10.11.2026 überfällig.", Versandregeln.Ausgabehindernis(Stand(Pruefmittelstatus.Frei, faellig: new(2026, 11, 9)), Heute));
        Assert.Contains("Heruntergefallen", Versandregeln.Ausgabehindernis(Stand(Pruefmittelstatus.Gesperrt, sperrtext: "Heruntergefallen"), Heute), StringComparison.Ordinal);
        Assert.Contains("Außer Haus", Versandregeln.Ausgabehindernis(Stand(Pruefmittelstatus.AusserHaus), Heute), StringComparison.Ordinal);
        Assert.Contains("Normal", Versandregeln.Ausgabehindernis(Stand(Pruefmittelstatus.Frei, Pruefmittelklasse.Normal, new(2027, 1, 31)), Heute), StringComparison.Ordinal);
        foreach (var status in new[] { Pruefmittelstatus.Ungeprueft, Pruefmittelstatus.Verloren, Pruefmittelstatus.Ausgemustert })
        {
            Assert.NotNull(Versandregeln.Ausgabehindernis(Stand(status), Heute));
        }
    }

    [Theory]
    [InlineData(Pruefmittelstatus.Frei, true)]
    [InlineData(Pruefmittelstatus.Gesperrt, true)]
    [InlineData(Pruefmittelstatus.Ungeprueft, true)]
    [InlineData(Pruefmittelstatus.AusserHaus, false)]
    [InlineData(Pruefmittelstatus.Verloren, false)]
    [InlineData(Pruefmittelstatus.Ausgemustert, false)]
    public void Ins_Paket_darf_auch_Gesperrtes(Pruefmittelstatus status, bool darf) => Assert.Equal(darf, Versandregeln.Versandhindernis(Stand(status)) is null);

    [Fact]
    public void Ein_Hilfsmittel_geht_nicht_ans_Labor() => Assert.Contains("Hilfsmittel", Versandregeln.Versandhindernis(Stand(Pruefmittelstatus.Frei, Pruefmittelklasse.Hilfsmittel)), StringComparison.Ordinal);

    // ---- Stand und Kosten der Sendung ----

    [Fact]
    public void Stand_der_Sendung_folgt_aus_den_Positionen()
    {
        static Sendungsstatus S(bool versendet, bool storniert, params Positionsstand[] p) => Versandregeln.Status(versendet, storniert, p);
        Assert.Equal(Sendungsstatus.Entwurf, S(false, false));
        Assert.Equal(Sendungsstatus.Unterwegs, S(true, false, Positionsstand.Zurueck, Positionsstand.Unterwegs));
        Assert.Equal(Sendungsstatus.Erledigt, S(true, false, Positionsstand.Zurueck, Positionsstand.NichtZurueck, Positionsstand.Storniert));
        Assert.Equal(Sendungsstatus.Storniert, S(true, true, Positionsstand.Storniert));
    }

    public static TheoryData<decimal, int, decimal[]> Rechnungen => new()
    {
        { 100m, 3, [33.34m, 33.33m, 33.33m] },
        { 0.05m, 3, [0.02m, 0.02m, 0.01m] },
        { 0m, 2, [0m, 0m] },
        { 187.50m, 1, [187.50m] },
    };

    [Theory]
    [MemberData(nameof(Rechnungen))]
    public void Rechnung_geht_auf_den_Cent_auf(decimal gesamt, int anzahl, decimal[] teile) => Assert.Equal(teile, Versandregeln.Verteilen(gesamt, anzahl));

    // ---- Verlauf eines Prüfmittels ----

    /// <summary>Kalibriert am 15.10.2025, alle 12 Monate: Frist 31.10.2026. Versandt am 05.11.2026 mit PS-1.</summary>
    private static Akte Versendet()
    {
        var p = new PruefmittelEintrag { Nummer = "PM-1", Klasse = Pruefmittelklasse.Ueberwacht, Weg = Kalibrierweg.Extern, IntervallMonate = 12 };
        var tag = new DateOnly(2026, 11, 5);
        var a = new Akte(p, [Vorgang("KV-1", new(2025, 10, 15), Kalibrierurteil.Bestanden, new(2026, 10, 31))], [])
        {
            Positionen = [new() { Stand = Positionsstand.Unterwegs, Sendung = new() { Nummer = "PS-1", Versandtag = tag, VersendetAm = Um(tag) } }],
        };
        Pruefmitteldienst.NeuRechnen(a);
        return a;
    }

    private static KalibriervorgangEintrag Vorgang(string nummer, DateOnly tag, Kalibrierurteil urteil, DateOnly? frist = null, int stunde = 15) => new()
    {
        Nummer = nummer,
        Status = Vorgangsstatus.Abgeschlossen,
        Art = Kalibrierart.Regel,
        Weg = Kalibrierweg.Extern,
        Datum = tag,
        ErfasstAm = Um(tag, stunde),
        AbgeschlossenAm = Um(tag, stunde),
        Vorgefunden = urteil,
        Hinterlassen = urteil,
        NaechsteFaelligkeit = frist,
    };

    private static void Zurueck(Akte a)
    {
        a.Positionen[0].Stand = Positionsstand.Zurueck;
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
    }

    private static (Pruefmittelstatus, string?) Status(Akte a) => (a.Mittel.Status, a.Mittel.Sperrtext);

    [Fact]
    public void Ruecklauf_allein_macht_nicht_frei()
    {
        var a = Versendet();
        Assert.Equal((Pruefmittelstatus.AusserHaus, null), Status(a));
        Zurueck(a);
        Assert.Equal((Pruefmittelstatus.Gesperrt, "Zurück aus PS-1, Kalibrierung noch nicht bewertet"), Status(a));
        // Ein Zeugnis vom Tag vor dem Versand kann nicht aus dieser Sendung stammen.
        a.Vorgaenge.Add(Vorgang("KV-2", new(2026, 11, 4), Kalibrierurteil.Bestanden, new(2027, 11, 30)));
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(Pruefmittelstatus.Gesperrt, a.Mittel.Status);
        a.Vorgaenge.Add(Vorgang("KV-3", new(2026, 11, 9), Kalibrierurteil.Bestanden, new(2027, 11, 30)));
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(((Pruefmittelstatus.Frei, (string?)null), new DateOnly(2027, 11, 30)), (Status(a), a.Mittel.FaelligAm!.Value));
        // Storniert der Beauftragte das Zeugnis, fehlt die Bewertung wieder.
        a.Vorgaenge[^1].Status = Vorgangsstatus.Storniert;
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(Pruefmittelstatus.Gesperrt, a.Mittel.Status);
    }

    [Fact]
    public void Nicht_bestanden_aus_dem_Labor_bleibt_gesperrt_und_sagt_warum()
    {
        var a = Versendet();
        Zurueck(a);
        a.Vorgaenge.Add(Vorgang("KV-2", new(2026, 11, 9), Kalibrierurteil.NichtBestanden));
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal((Pruefmittelstatus.Gesperrt, "Kalibrierung KV-2 nicht bestanden"), Status(a));
    }

    /// <summary>Das Zeugnis kommt oft per E-Mail vor dem Paket.</summary>
    [Fact]
    public void Zeugnis_vor_dem_Paket_ist_erst_mit_dem_Ruecklauf_etwas_wert()
    {
        var a = Versendet();
        a.Vorgaenge.Add(Vorgang("KV-2", new(2026, 11, 9), Kalibrierurteil.Bestanden, new(2027, 11, 30)));
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(Pruefmittelstatus.AusserHaus, a.Mittel.Status);
        Zurueck(a);
        Assert.Equal(Pruefmittelstatus.Frei, a.Mittel.Status);
    }

    [Fact]
    public void Eine_alte_Sperre_ueberlebt_die_Reise()
    {
        var a = Versendet();
        a.Meldungen.Add(new() { Id = Guid.NewGuid(), Grund = Sperrgrund.Heruntergefallen, Tag = new(2026, 11, 2), Zeit = Um(new(2026, 11, 2)) });
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal((Pruefmittelstatus.AusserHaus, "Heruntergefallen"), Status(a));
        // Doch nicht mitgeschickt: Sie gilt weiter.
        a.Positionen[0].Stand = Positionsstand.Storniert;
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
        Assert.Equal((Pruefmittelstatus.Gesperrt, "Heruntergefallen"), Status(a));
    }

    [Fact]
    public void Storno_stellt_den_Stand_davor_her()
    {
        var a = Versendet();
        a.Positionen[0].Stand = Positionsstand.Storniert;
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
        Assert.Equal(((Pruefmittelstatus.Frei, (string?)null), new DateOnly(2026, 10, 31)), (Status(a), a.Mittel.FaelligAm!.Value));
    }

    [Fact]
    public void Unterwegs_verloren_heisst_verloren()
    {
        var a = Versendet();
        a.Meldungen.Add(new() { Id = Guid.NewGuid(), Grund = Sperrgrund.Verloren, Tag = Heute, Zeit = Um(Heute) });
        a.Positionen[0].Stand = Positionsstand.NichtZurueck;
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(Pruefmittelstatus.Verloren, a.Mittel.Status);
    }

    /// <summary>Das Paket ist weg, das Zeugnis kommt trotzdem per E-Mail: Papier bringt kein Prüfmittel zurück.</summary>
    [Fact]
    public void Ein_Zeugnis_macht_Verlorenes_nicht_frei()
    {
        var a = Versendet();
        a.Meldungen.Add(new() { Id = Guid.NewGuid(), Grund = Sperrgrund.Verloren, Tag = Heute, Zeit = Um(Heute) });
        a.Positionen[0].Stand = Positionsstand.NichtZurueck;
        a.Vorgaenge.Add(Vorgang("KV-2", new(2026, 11, 12), Kalibrierurteil.Bestanden, new(2027, 11, 30)));
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
        Assert.Equal((Pruefmittelstatus.Verloren, "Verloren"), Status(a));
        // Im Haus verloren und danach kalibriert heißt: Es ist wieder da.
        a.Positionen.Clear();
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
        Assert.Equal(Pruefmittelstatus.Frei, a.Mittel.Status);
    }

    /// <summary>Versand nachträglich mit dem 05.11. gebucht, am 08.11.: Was schon vorher im System stand, sagt nichts über den Zustand nach der Reise.</summary>
    [Fact]
    public void Eine_Kalibrierung_von_vor_der_Buchung_hebt_die_Ruecklaufsperre_nicht_auf()
    {
        var a = Versendet();
        a.Positionen[0].Sendung!.VersendetAm = Um(new(2026, 11, 8));
        a.Vorgaenge.Add(Vorgang("KV-2", new(2026, 11, 6), Kalibrierurteil.Bestanden, new(2027, 11, 30)));
        Zurueck(a);
        Assert.Equal(Pruefmittelstatus.Gesperrt, a.Mittel.Status);
    }

    /// <summary>40 € für die Kalibrierung im Haus, 60 € Anteil an PS-1, 25 € an einer stornierten Sendung und 9 € an einer stornierten Kalibrierung: Es zählen 100 €.</summary>
    [Fact]
    public void Kosten_zaehlen_einmal()
    {
        var a = Versendet();
        Assert.Null(Pruefmitteldienst.Gesamtkosten(a));
        a.Vorgaenge[0].KostenEuro = 40m;
        a.Vorgaenge.Add(new() { Nummer = "KV-2", Status = Vorgangsstatus.Storniert, KostenEuro = 9m });
        a.Positionen[0].KostenEuro = 60m;
        a.Positionen.Add(new() { Stand = Positionsstand.Storniert, KostenEuro = 25m, Sendung = new() { Nummer = "PS-0" } });
        Assert.Equal(100m, Pruefmitteldienst.Gesamtkosten(a));
    }

    // ---- Begleitschein ----

    [Fact]
    public void Begleitschein_nennt_dem_Labor_alles_Noetige_und_keine_Kosten()
    {
        var p = new PruefmittelEintrag
        {
            Nummer = "PM-1",
            Typ = "MESSUHR",
            Hersteller = "Muster",
            Modell = "M10",
            Seriennummer = "S-7",
            MessbereichVon = 0m,
            MessbereichBis = 10m,
            Einheit = "mm",
            FehlergrenzeFest = 0.015m,
            AnschaffungswertEuro = 777m,
        };
        p.Plan = Kalibrierplan.Leer with { Punkte = [new(0m), new(2.5m), new(10m)] };
        var position = new PositionEintrag { Pruefmittel = "PM-1", Bezeichnung = "Messuhr 10 mm", Weg = Kalibrierweg.ExternAkkreditiert, Justieren = false, KostenEuro = 888m };
        var angaben = Begleitschein.Angaben(p, position, new Dictionary<string, string> { ["MESSUHR"] = "Messuhr" });
        Assert.Equal("""
            Messuhr · Muster M10 · Seriennummer S-7
            Messbereich 0 bis 10 mm · Fehlergrenze ± 0,015 mm
            Akkreditierte Kalibrierung mit Zeugnis. Bitte nicht justieren.
            Messpunkte: 0 · 2,5 · 10 mm
            """.ReplaceLineEndings("\n"), angaben);

        var s = new SendungEintrag { Nummer = "PS-1", Labor = "Labor A", Anschrift = "Weg 1\n00000 Ort", Ruecktermin = new(2026, 12, 1), Positionen = { position, new() { Pruefmittel = "PM-0", Stand = Positionsstand.Storniert } } };
        var b = Begleitschein.Beleg(s, _ => angaben, null, Heute);
        Assert.Equal((Belegart.Begleitschein, Belegzustand.Entwurf, Heute), (b.Art, b.Zustand, b.Datum));
        Assert.Equal(["Labor A", "Weg 1", "00000 Ort"], b.Anschrift);
        var zeile = Assert.Single(b.Positionen);
        Assert.Equal(("1", "PM-1 Messuhr 10 mm"), (zeile.Nummer, zeile.Bezeichnung));
        Assert.Empty(b.Summe);
        Assert.DoesNotContain(b.Positionen.SelectMany(z => z.Unterzeilen).Append(b.Kopftext!), t => t.Contains("777", StringComparison.Ordinal) || t.Contains("888", StringComparison.Ordinal));
        // Nach dem Versand ist er endgültig und trägt den Versandtag, gleich wann er gedruckt wird.
        (s.VersendetAm, s.Versandtag) = (Um(new(2026, 11, 5)), new(2026, 11, 5));
        b = Begleitschein.Beleg(s, _ => angaben, null, Heute);
        Assert.Equal((Belegzustand.Endgueltig, new DateOnly(2026, 11, 5)), (b.Zustand, b.Datum));
    }
}
