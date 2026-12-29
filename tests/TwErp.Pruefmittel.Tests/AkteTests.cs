using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Pruefmittel.Persistenz;

namespace TwErp.Pruefmittel.Tests;

/// <summary>Übersteuern, Freigeben und Eingaben am ganzen Prüfmittel, alle mit festen Tagen.</summary>
public sealed class AkteTests
{
    private static DateTimeOffset Um(DateOnly tag) => new(tag.Year, tag.Month, tag.Day, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Kalibriert am 15.10.2025, alle 12 Monate: Frist 31.10.2026. Am 05.11.2026 bis 19.11.2026 übersteuert.</summary>
    private static Akte Uebersteuert()
    {
        var a = new Akte(new PruefmittelEintrag { Nummer = "PM-1", Klasse = Pruefmittelklasse.Ueberwacht, Weg = Kalibrierweg.Intern, IntervallMonate = 12 }, [Bestanden("KV-1", new(2025, 10, 15), new(2026, 10, 31))], []);
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(new DateOnly(2026, 10, 31), a.Mittel.FaelligAm);
        (a.Mittel.UebersteuertSeit, a.Mittel.UebersteuertBis, a.Mittel.UebersteuertGrund) = (new(2026, 11, 5), new(2026, 11, 19), "Eilauftrag");
        return a;
    }

    private static KalibriervorgangEintrag Bestanden(string nummer, DateOnly tag, DateOnly frist) => new()
    {
        Nummer = nummer,
        Status = Vorgangsstatus.Abgeschlossen,
        Art = Kalibrierart.Regel,
        Weg = Kalibrierweg.Intern,
        Datum = tag,
        ErfasstAm = Um(tag),
        AbgeschlossenAm = Um(tag),
        Vorgefunden = Kalibrierurteil.Bestanden,
        Hinterlassen = Kalibrierurteil.Bestanden,
        NaechsteFaelligkeit = frist,
    };

    private static string? Hindernis(Akte a, DateOnly tag) => Pruefmittelregeln.Hindernis(a.Mittel.Stand, tag);

    /// <summary>Intervall 12 → 11 → 12: Die Frist wandert auf den 30.09. und zurück, die 14 Tage laufen weiter ab dem 05.11.</summary>
    [Fact]
    public void Ein_anderes_Intervall_verschafft_keine_neuen_Tage()
    {
        var a = Uebersteuert();
        foreach (var (intervall, frist) in new[] { (11, new DateOnly(2026, 9, 30)), (12, new DateOnly(2026, 10, 31)) })
        {
            a.Mittel.IntervallMonate = intervall;
            Pruefmitteldienst.NeuRechnen(a);
            Assert.Equal(frist, a.Mittel.FaelligAm);
            Assert.Null(Hindernis(a, new(2026, 11, 19)));
            Assert.NotNull(Hindernis(a, new(2026, 11, 20)));
            Assert.Equal(new DateOnly(2026, 11, 5), a.Mittel.GeltendesSeit);
        }
    }

    /// <summary>Kalibriert am 10.11.2026 (Frist 30.11.2027) und wieder storniert: Es gilt genau der Stand davor, auch die laufenden 14 Tage.</summary>
    [Fact]
    public void Kalibriert_und_storniert_beginnt_die_Tage_nicht_neu()
    {
        var a = Uebersteuert();
        var neu = Bestanden("KV-2", new(2026, 11, 10), new(2027, 11, 30));
        a.Vorgaenge.Add(neu);
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
        Assert.Equal((new DateOnly(2027, 11, 30), null, null), (a.Mittel.FaelligAm!.Value, a.Mittel.GeltendesSeit, a.Mittel.GeltendBis));
        // Läuft die neue Frist ab, hilft die alte Übersteuerung nicht.
        Assert.NotNull(Hindernis(a, new(2027, 12, 1)));
        neu.Status = Vorgangsstatus.Storniert;
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal((new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 19)), (a.Mittel.FaelligAm!.Value, a.Mittel.GeltendesSeit!.Value, a.Mittel.GeltendBis!.Value));
    }

    /// <summary>Als Hilfsmittel von Hand freigegeben und danach wieder überwacht: Der Sturz ist nie nachgemessen worden.</summary>
    [Fact]
    public void Freigabe_als_Hilfsmittel_zaehlt_nicht_fuer_die_Abnahme()
    {
        var a = Uebersteuert();
        a.Meldungen.Add(new() { Id = Guid.NewGuid(), Grund = Sperrgrund.Heruntergefallen, Tag = new(2026, 3, 2), Zeit = Um(new(2026, 3, 2)), FreigegebenAm = Um(new(2026, 3, 3)) });
        a.Mittel.Klasse = Pruefmittelklasse.Hilfsmittel;
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(Pruefmittelstatus.Frei, a.Mittel.Status);
        a.Mittel.Klasse = Pruefmittelklasse.Ueberwacht;
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal((Pruefmittelstatus.Gesperrt, "Heruntergefallen"), (a.Mittel.Status, a.Mittel.Sperrtext));
        a.Vorgaenge.Add(Bestanden("KV-2", new(2026, 3, 4), new(2027, 3, 31)));
        Pruefmitteldienst.NeuRechnen(a);
        Assert.Equal(Pruefmittelstatus.Frei, a.Mittel.Status);
    }

    private static Dictionary<string, string> Pruefen(PruefmittelEintrag p, Kalibrierart art, Kalibrierweg weg) =>
        KalibrierungEndpunkte.Pruefen(p, new(1, art, weg, new(2026, 11, 10), "Prüfer A", null, Kalibrierurteil.NichtBestanden, Kalibrierurteil.Bestanden, null, null, null, null, true), new(2026, 11, 10));

    /// <summary>Sonst ließe sich die Frage nach den Teilen mit einer zweiten „Erstprüfung“ umgehen.</summary>
    [Fact]
    public void Eine_Erstpruefung_gibt_es_nur_solange_nichts_kalibriert_ist()
    {
        var p = new PruefmittelEintrag { Klasse = Pruefmittelklasse.Ueberwacht, Weg = Kalibrierweg.Intern, IntervallMonate = 12 };
        Assert.Empty(Pruefen(p, Kalibrierart.Erstpruefung, Kalibrierweg.Intern));
        p.FaelligAm = new(2026, 11, 30);
        Assert.Equal(["art"], Pruefen(p, Kalibrierart.Erstpruefung, Kalibrierweg.Intern).Keys);
        Assert.Equal(["rueckwirkung"], Pruefen(p, Kalibrierart.Regel, Kalibrierweg.Intern).Keys);
    }

    /// <summary>„Nur Zwischenprüfung“ verschiebt die Frist: Das entscheidet der Plan, nicht, wer den Vorgang einträgt.</summary>
    [Fact]
    public void Nur_Zwischenpruefung_geht_nur_wenn_der_Plan_es_so_vorsieht()
    {
        var p = new PruefmittelEintrag { Klasse = Pruefmittelklasse.Ueberwacht, Weg = Kalibrierweg.ExternAkkreditiert, IntervallMonate = 12 };
        Assert.Contains("weg", Pruefen(p, Kalibrierart.Erstpruefung, Kalibrierweg.NurZwischenpruefung).Keys);
        p.Weg = Kalibrierweg.NurZwischenpruefung;
        Assert.Empty(Pruefen(p, Kalibrierart.Erstpruefung, Kalibrierweg.NurZwischenpruefung));
    }
}
