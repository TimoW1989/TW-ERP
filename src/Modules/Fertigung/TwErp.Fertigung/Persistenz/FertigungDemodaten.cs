using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>
/// Drei erfundene Fertigungsaufträge: einer zum bestätigten Kundenauftrag 3000003 in Arbeit, einer für Lager, der auf die Freigabe wartet, und ein freigegebener, den noch niemand begonnen hat.
/// Teil, Kunde und Arbeitsplatz stehen als Abbild drin; die Nachbarmodule müssen nicht installiert sein.
/// </summary>
internal sealed class FertigungDemodaten(FertigungDbContext db, INummernkreise nummern, IServiceProvider dienste) : IDemodaten
{
    private const string Quelle = "Demodaten";

    private sealed record Gang(string Bezeichnung, string Platz, string Gruppe, decimal Ruesten, decimal Stueck, string? Programm = null);

    /// <summary>Idempotent: fehlende Aufträge werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await AuftraegeAsync(mandant, ct);
        await FragenAsync(ct);
    }

    /// <summary>Eine Frage vom Gerät. Erst wenn die Aufträge gesichert sind: Der Fristenwächter schließt Rückfragen zu Aufträgen, die es nicht gibt.</summary>
    private async Task FragenAsync(CancellationToken ct)
    {
        if (dienste.GetService<IDemofragen>() is { } fragen)
        {
            await fragen.AnlegenAsync(new(2, Fertigungsfragen.Werkstatt.Kennung, "4000001", "Arbeitsgang 0020 Entgraten. Zeichnung unklar: Fase innen auch brechen?", Systemrollen.Werker), ct);
        }
    }

    private async Task AuftraegeAsync(string mandant, CancellationToken ct)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var heute = Betriebsuhr.Tag(jetzt);
        var vorhanden = await db.Fertigungsauftraege.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).Select(a => a.Nummer).ToListAsync(ct);

        var buchse = Neu(mandant, "4000001", Fertigungsart.Kunde, "Distanzbuchse", 50, 2, heute.AddDays(14), jetzt,
            new("Drehen", "2101", "2100", 45m, 3.2m, "O1001"), new("Entgraten", "3301", "3300", 5m, 0.5m));
        (buchse.Auftrag, buchse.Auftragsposition, buchse.Einteilung, buchse.Partner, buchse.Kunde, buchse.Bestellnummer) = ("3000003", 10, 1, "100001", "Demokunde 10001", "Demo-Bestellung 4990");
        (buchse.ArtikelIndex, buchse.Zeichnungsnummer, buchse.Werkstoff, buchse.Masse, buchse.Oberflaeche, buchse.Selbsttaetig) = ("B", "DEMO-1001", "C45 (1.0503)", "Ø 40 × 32", "brüniert", true);
        buchse.Stand = new(buchse.Menge, buchse.Endtermin, buchse.Artikel, buchse.ArtikelIndex);
        Material(buchse, "Rundstahl Ø 40 C45", "20000001", "1.0503", "Ø 40 × 32", 0.316m);
        Freigeben(buchse, jetzt.AddDays(-2));

        var achse = Neu(mandant, "4000002", Fertigungsart.Lager, "Achse C45 Ø 38 × 120", 20, 1, heute.AddDays(28), jetzt,
            new("Drehen", "2101", "2100", 40m, 6.5m), new("Fräsen", "2201", "2200", 30m, 2.4m), new("Entgraten", "3301", "3300", 5m, 0.8m));
        (achse.Artikel, achse.ArtikelIndex, achse.Zeichnungsnummer, achse.Werkstoff, achse.Masse) = ("50000002", "A", "Z-2041-12", "1.0503", "Ø 40 × 123");
        Material(achse, "Rundstahl Ø 40 C45", "20000001", "1.0503", "Ø 40 × 123", 1.213m);

        var lager = Neu(mandant, "4000003", Fertigungsart.Lager, "Lagerbuchse POM-C Ø 40/25 × 30", 100, 2, heute.AddDays(21), jetzt,
            new("Drehen", "2101", "2100", 35m, 1.8m, "O2041"), new("Entgraten", "3301", "3300", 0m, 0.4m));
        (lager.Artikel, lager.ArtikelIndex, lager.Zeichnungsnummer, lager.Werkstoff, lager.Masse) = ("50000001", "A", "Z-2041-07", "POM-C", "Ø 45 × 33");
        Material(lager, "Rundstab POM-C Ø 45", null, "POM-C", "Ø 45 × 33", 0.074m);
        Freigeben(lager, jetzt.AddDays(-1));

        FertigungsauftragEintrag[] alle = [buchse, achse, lager];
        db.Fertigungsauftraege.AddRange(alle.Where(a => !vorhanden.Contains(a.Nummer)));
        if (!vorhanden.Contains(buchse.Nummer))
        {
            ErstenGangMelden(buchse, jetzt.AddDays(-1));
            StangeZuordnen(buchse, jetzt.AddDays(-1));
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Fertigungsregeln.Nummernkreis, alle[^1].Nummer, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Arbeitsgänge, Material, Zuordnungen, Karten und Rückmeldungen fallen per CASCADE.
        await db.Fertigungsauftraege.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Gruende.IgnoreQueryFilters().Where(g => g.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AuftraegeAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        await FragenAsync(ct);
    }

    private static FertigungsauftragEintrag Neu(string mandant, string nummer, Fertigungsart art, string bezeichnung, int menge, int einstellteile, DateOnly endtermin, DateTimeOffset jetzt, params Gang[] gaenge)
    {
        var a = new FertigungsauftragEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, Art = art, Bezeichnung = bezeichnung, Endtermin = Werktag(endtermin), ErstelltVon = Quelle, ErstelltAm = jetzt.AddDays(-3), GeaendertAm = jetzt };
        a.Mengen(menge, einstellteile, 0m);
        for (var i = 0; i < gaenge.Length; i++)
        {
            var g = gaenge[i];
            a.Arbeitsgaenge.Add(new()
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                FertigungsauftragId = a.Id,
                Nummer = $"{(i + 1) * 10:0000}",
                Folge = i + 1,
                Bezeichnung = g.Bezeichnung,
                Arbeitsplatz = g.Platz,
                Gruppe = g.Gruppe,
                RuestzeitMin = g.Ruesten,
                StueckzeitMin = g.Stueck,
                Programm = g.Programm,
            });
        }
        return a;
    }

    private static void Material(FertigungsauftragEintrag a, string bezeichnung, string? artikel, string werkstoff, string masse, decimal kg) => a.Material.Add(new()
    {
        Id = Guid.CreateVersion7(),
        MandantNummer = a.MandantNummer,
        FertigungsauftragId = a.Id,
        Zeile = 1,
        Bezeichnung = bezeichnung,
        Artikel = artikel,
        Werkstoff = werkstoff,
        Masse = masse,
        TeileJeZuschnitt = 1,
        KgJeZuschnitt = kg,
    });

    private static void Freigeben(FertigungsauftragEintrag a, DateTimeOffset am)
    {
        (a.Status, a.FreigegebenVon, a.FreigegebenAm) = (Fertigungsstatus.Freigegeben, Quelle, am);
        a.Karten.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = a.MandantNummer, FertigungsauftragId = a.Id, Nummer = 1, Stand = a.Kartenstand, GedrucktAm = am });
    }

    /// <summary>Erster Arbeitsgang gestartet und fertig: 51 gut, 1 Ausschuss, 195 Minuten bei 211,4 Minuten Vorgabe.</summary>
    private void ErstenGangMelden(FertigungsauftragEintrag a, DateTimeOffset am)
    {
        const decimal Minuten = 195m;
        var g = a.Folge[0];
        RueckmeldungEintrag Meldung(Meldungsart art, DateTimeOffset zeit, Gangzustand vorher) => new()
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = a.MandantNummer,
            Schluessel = Guid.CreateVersion7(),
            FertigungsauftragId = a.Id,
            ArbeitsgangId = g.Id,
            Stand = ++g.Version,
            Art = art,
            Zeit = zeit,
            Melder = Quelle,
            Karte = 1,
            Vorstand = Fertigungsjson.Schreibe(vorher),
        };
        var ende = am.AddMinutes((double)Minuten);
        var fertig = Meldung(Meldungsart.Start, am, new(Gangstatus.Offen, null, null, false));
        db.Rueckmeldungen.Add(fertig);
        fertig = Meldung(Meldungsart.Fertig, ende, new(Gangstatus.Laeuft, Zeitphase.Ruesten, am, false));
        (fertig.Phase, fertig.ZeitVon, fertig.DauerMin) = (Zeitphase.Ungetrennt, am, Minuten);
        fertig.Zeilen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = a.MandantNummer, RueckmeldungId = fertig.Id, Topf = Mengentopf.Gut, Menge = 51 });
        fertig.Zeilen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = a.MandantNummer, RueckmeldungId = fertig.Id, Topf = Mengentopf.Ausschuss, Menge = 1, Grund = Grundregeln.AbWerk.First(x => x.Art == Grundart.Ausschuss).Schluessel });
        db.Rueckmeldungen.Add(fertig);
        (g.Status, g.Geruestet, g.Mengen) = (Gangstatus.Fertig, true, new(51, 1, 0, 0));
        g.Zeit(Zeitphase.Ungetrennt, Minuten);
        a.Status = Fertigungsstatus.InArbeit;
    }

    /// <summary>Stange mit 3.1-Zeugnis aus den Demochargen: 52 Zuschnitte zu 0,316 kg.</summary>
    private static void StangeZuordnen(FertigungsauftragEintrag a, DateTimeOffset am) => a.Einsaetze.Add(new()
    {
        Id = Guid.CreateVersion7(),
        MandantNummer = a.MandantNummer,
        Schluessel = Guid.CreateVersion7(),
        FertigungsauftragId = a.Id,
        MaterialId = a.Material[0].Id,
        Art = Materialbuchung.Einsatz,
        Material = "20000001",
        Charge = "26-000013",
        Menge = 52m,
        Einheit = "STK",
        MasseKg = 16.432m,
        Zeit = am,
        Melder = Quelle,
        Karte = 1,
    });

    private static DateOnly Werktag(DateOnly tag) => tag.DayOfWeek switch
    {
        DayOfWeek.Saturday => tag.AddDays(2),
        DayOfWeek.Sunday => tag.AddDays(1),
        _ => tag,
    };
}
