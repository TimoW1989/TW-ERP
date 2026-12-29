using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Tests;

/// <summary>Status und Fälligkeit aus dem Verlauf.</summary>
public sealed class LebenslaufTests
{
    private static readonly DateOnly Tag = new(2027, 1, 15);

    private static DateTimeOffset Um(DateOnly tag, int stunde = 12) => new(tag.Year, tag.Month, tag.Day, stunde, 0, 0, TimeSpan.Zero);

    private static Kalibrierstand Gut(string nummer, DateOnly tag, int monate = 12, Kalibrierart art = Kalibrierart.Regel, int stunde = 12) =>
        new(nummer, art, Kalibrierweg.Intern, tag, Um(tag, stunde), Um(tag, stunde), Kalibrierurteil.Bestanden, art == Kalibrierart.Zwischenpruefung ? null : Pruefmittelregeln.Faelligkeit(tag, monate));

    private static Kalibrierstand Schlecht(string nummer, DateOnly tag, Kalibrierart art = Kalibrierart.Regel) => new(nummer, art, Kalibrierweg.Intern, tag, Um(tag), Um(tag), Kalibrierurteil.NichtBestanden, null);

    private static Meldestand Sturz(DateOnly tag, int stunde = 12, Sperrgrund grund = Sperrgrund.Heruntergefallen) => new(Guid.NewGuid(), grund, null, tag, Um(tag, stunde));

    private static Verlaufsergebnis Rechnen(Kalibrierstand[] v, Meldestand[] m, int? intervall = 12, DateOnly? uebernommen = null, Pruefmittelklasse klasse = Pruefmittelklasse.Ueberwacht) => Lebenslauf.Rechnen(klasse, intervall, uebernommen, v, m);

    [Fact]
    public void Neu_ist_ungeprueft_ein_Hilfsmittel_gleich_frei()
    {
        Assert.Equal((Pruefmittelstatus.Ungeprueft, null), (Rechnen([], []).Status, Rechnen([], []).FaelligAm));
        Assert.Equal(Pruefmittelstatus.Frei, Rechnen([], [], null, klasse: Pruefmittelklasse.Hilfsmittel).Status);
    }

    [Fact]
    public void Erstpruefung_gibt_frei_und_setzt_die_Frist()
    {
        var e = Rechnen([Gut("KV-1", Tag, art: Kalibrierart.Erstpruefung)], []);
        Assert.Equal((Pruefmittelstatus.Frei, (DateOnly?)new DateOnly(2028, 1, 31)), (e.Status, e.FaelligAm));
    }

    [Fact]
    public void Nicht_bestanden_sperrt_bis_zur_naechsten_guten()
    {
        var schlecht = Schlecht("KV-2", Tag.AddMonths(6));
        var e = Rechnen([Gut("KV-1", Tag), schlecht], []);
        Assert.Equal((Pruefmittelstatus.Gesperrt, "Kalibrierung KV-2 nicht bestanden", (DateOnly?)new DateOnly(2028, 1, 31)), (e.Status, e.Sperrtext, e.FaelligAm));
        Assert.Equal(Pruefmittelstatus.Frei, Rechnen([Gut("KV-1", Tag), schlecht, Gut("KV-3", Tag.AddMonths(6), stunde: 15)], []).Status);
    }

    [Fact]
    public void Zwischenpruefung_verschiebt_nichts_sperrt_aber_wenn_sie_misslingt()
    {
        Assert.Equal(new DateOnly(2028, 1, 31), Rechnen([Gut("KV-1", Tag), Gut("KV-2", Tag.AddMonths(6), art: Kalibrierart.Zwischenpruefung)], []).FaelligAm);
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen([Gut("KV-1", Tag), Schlecht("KV-2", Tag.AddMonths(6), Kalibrierart.Zwischenpruefung)], []).Status);
    }

    [Fact]
    public void Meldung_sperrt_bis_eine_spaetere_Kalibrierung_sie_erledigt()
    {
        var sturz = Sturz(Tag.AddMonths(3));
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen([Gut("KV-1", Tag)], [sturz]).Status);
        // Am selben Tag, aber vor der Meldung abgeschlossen: sagt nichts über den Sturz.
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen([Gut("KV-1", Tag), Gut("KV-2", Tag.AddMonths(3), stunde: 8)], [sturz]).Status);
        var e = Rechnen([Gut("KV-1", Tag), Gut("KV-2", Tag.AddMonths(3), stunde: 16)], [sturz]);
        Assert.Equal((Pruefmittelstatus.Frei, "KV-2"), (e.Status, e.Erledigt[sturz.Id]));
    }

    /// <summary>Ein nachgetragenes altes Zeugnis hebt keine Sperre auf.</summary>
    [Fact]
    public void Nachgetragene_alte_Kalibrierung_erledigt_keine_Meldung()
    {
        var alt = Gut("KV-1", Tag) with { ErfasstAm = Um(Tag.AddMonths(6)), AbgeschlossenAm = Um(Tag.AddMonths(6)) };
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen([alt], [Sturz(Tag.AddMonths(3))]).Status);
    }

    /// <summary>Um 10 Uhr kalibriert und eingetragen, um 12 Uhr heruntergefallen, um 16 Uhr bewertet: Die Messung sagt nichts über den Sturz.</summary>
    [Fact]
    public void Vor_dem_Sturz_eingetragen_danach_bewertet_hebt_die_Sperre_nicht_auf()
    {
        var sturz = Sturz(Tag);
        var vorher = Gut("KV-2", Tag, stunde: 10) with { AbgeschlossenAm = Um(Tag, 16) };
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen([vorher], [sturz]).Status);
        Assert.Equal(Pruefmittelstatus.Frei, Rechnen([vorher, Gut("KV-3", Tag, stunde: 14)], [sturz]).Status);
    }

    /// <summary>Durchgefallen und deshalb zum Hilfsmittel gemacht: darf benutzt werden, nur nicht für die Abnahme. Zurückgestuft sperrt derselbe Vorgang wieder.</summary>
    [Fact]
    public void Nicht_bestanden_sperrt_kein_Hilfsmittel()
    {
        Kalibrierstand[] v = [Gut("KV-1", Tag), Schlecht("KV-2", Tag.AddMonths(6))];
        Assert.Equal((Pruefmittelstatus.Frei, null, null), (Rechnen(v, [], null, klasse: Pruefmittelklasse.Hilfsmittel).Status, Rechnen(v, [], null, klasse: Pruefmittelklasse.Hilfsmittel).Sperrtext, Rechnen(v, [], null, klasse: Pruefmittelklasse.Hilfsmittel).FaelligAm));
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen(v, []).Status);
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen(v, [Sturz(Tag.AddMonths(7))], null, klasse: Pruefmittelklasse.Hilfsmittel).Status);
    }

    /// <summary>Kalibriert am 15.01.2027, 20.01.2028 und 10.01.2029, alle 12 Monate. Fristen von Hand: 31.01.2028, 31.01.2029, 31.01.2030.</summary>
    [Fact]
    public void Storno_der_letzten_und_einer_mittleren()
    {
        static Kalibrierstand Fest(string nummer, string tag, string frist) => Gut(nummer, DateOnly.Parse(tag, null)) with { NaechsteFaelligkeit = DateOnly.Parse(frist, null) };
        var (erste, mittlere, letzte) = (Fest("KV-1", "2027-01-15", "2028-01-31"), Fest("KV-2", "2028-01-20", "2029-01-31"), Fest("KV-3", "2029-01-10", "2030-01-31"));
        Assert.Equal(new DateOnly(2030, 1, 31), Rechnen([erste, mittlere, letzte], []).FaelligAm);
        Assert.Equal(new DateOnly(2029, 1, 31), Rechnen([erste, mittlere], []).FaelligAm);
        Assert.Equal(new DateOnly(2030, 1, 31), Rechnen([erste, letzte], []).FaelligAm);
        Assert.Equal((Pruefmittelstatus.Ungeprueft, null), (Rechnen([], []).Status, Rechnen([], []).FaelligAm));
        // Die mittlere hat einen Sturz erledigt: Ohne sie übernimmt das die nächste gute, ohne beide ist wieder gesperrt.
        var sturz = Sturz(new(2028, 1, 10));
        Assert.Equal("KV-3", Rechnen([erste, letzte], [sturz]).Erledigt[sturz.Id]);
        Assert.Equal(Pruefmittelstatus.Gesperrt, Rechnen([erste], [sturz]).Status);
    }

    [Fact]
    public void Verloren_steht_als_eigener_Status() => Assert.Equal(Pruefmittelstatus.Verloren, Rechnen([Gut("KV-1", Tag)], [Sturz(Tag.AddDays(1), grund: Sperrgrund.Verloren)]).Status);

    [Fact]
    public void Kuerzeres_Intervall_wirkt_sofort_laengeres_erst_beim_naechsten_Mal()
    {
        Assert.Equal(new DateOnly(2027, 7, 31), Rechnen([Gut("KV-1", Tag)], [], 6).FaelligAm);
        Assert.Equal(new DateOnly(2028, 1, 31), Rechnen([Gut("KV-1", Tag)], [], 24).FaelligAm);
    }

    [Fact]
    public void Uebernommene_Frist_gilt_bis_zur_ersten_Kalibrierung()
    {
        var alt = new DateOnly(2027, 3, 10);
        Assert.Equal((Pruefmittelstatus.Frei, (DateOnly?)alt), (Rechnen([], [], null, alt).Status, Rechnen([], [], null, alt).FaelligAm));
        Assert.Equal(new DateOnly(2028, 1, 31), Rechnen([Gut("KV-1", Tag)], [], 12, alt).FaelligAm);
    }

    /// <summary>Ein Storno ist nur das Weglassen: Wer einen Vorgang dazunimmt und wieder streicht, steht wie zuvor, gleich in welcher Reihenfolge erfasst.</summary>
    [Property]
    public Property Reihenfolge_des_Erfassens_ist_gleich() => Prop.ForAll(Gen.Choose(0, 1500).ArrayOf().ToArbitrary(), tage =>
    {
        var folge = tage.Distinct().Select((t, i) => i % 3 == 2 ? Schlecht($"KV-{i}", Tag.AddDays(t)) : Gut($"KV-{i}", Tag.AddDays(t))).ToArray();
        var (a, b) = (Rechnen(folge, []), Rechnen([.. folge.Reverse()], []));
        var gut = folge.Where(v => v.Hinterlassen == Kalibrierurteil.Bestanden).Select(v => v.NaechsteFaelligkeit).Max();
        return (a.Status, a.Sperrtext, a.FaelligAm) == (b.Status, b.Sperrtext, b.FaelligAm) && a.FaelligAm == gut;
    });
}
