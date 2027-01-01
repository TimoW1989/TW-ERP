using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Erfundene Aufträge des Demokunden 100001: Teile nach Zeichnung, die auf den Termin der Arbeitsvorbereitung warten, zwei Zuschnitte vom Telefon, die sofort bestätigt werden können, und ein
/// bestätigter Auftrag. Dazu ein Rahmen über 1.200 Stück mit einem gelieferten Abruf über 850; 350 sind übrig. Der Kunde steht als Abbild drin; die Nachbarmodule müssen nicht installiert sein. Preise von Hand, weil sich Demopreise nicht nach dem Tag richten sollen.
/// </summary>
internal sealed class AuftragDemodaten(AuftragDbContext db, INummernkreise nummern, IServiceProvider dienste) : IDemodaten
{
    private const string Quelle = "Demodaten";
    private const string Preisgrund = "Demodaten, frei erfunden";

    /// <param name="Wunsch">Tage ab heute.</param>
    private sealed record Ware(Auftragspositionsart Art, string Bezeichnung, decimal Menge, decimal Preis, int Preiseinheit, int Lieferzeit, int Wunsch, string? Artikel = null, string? Index = null, string? Zeichnung = null,
        string? Werkstoff = null, string? Oberflaeche = null, Zuschnittdaten? Zuschnitt = null);

    private static Zuschnittdaten Platte(decimal laenge, decimal breite) => new("PE1000", "REIN", "natur", "Neuware", "Gehobelt", laenge, breite, 20m);

    /// <summary>Idempotent: fehlende Aufträge werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await AuftraegeAsync(mandant, ct);
        await FragenAsync(ct);
    }

    /// <summary>Der Vertrieb braucht den bestätigten Auftrag früher. Erst wenn die Aufträge gesichert sind: Der Fristenwächter schließt Rückfragen zu Aufträgen, die es nicht gibt.</summary>
    private async Task FragenAsync(CancellationToken ct)
    {
        if (dienste.GetService<IDemofragen>() is { } fragen)
        {
            await fragen.AnlegenAsync(new(1, Auftragsfragen.Termin.Kennung, "3000003", "Der Kunde baut eine Woche früher auf. Schaffen wir das?", Systemrollen.Vertrieb, Werktag(Auftragsdienst.Heute().AddDays(10))), ct);
        }
    }

    private async Task AuftraegeAsync(string mandant, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var vorhanden = await db.Auftraege.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).Select(a => a.Nummer).ToListAsync(ct);
        AuftragEintrag[] alle =
        [
            Neu(mandant, "3000001", "Demo-Bestellung 5001", null, heute.AddDays(-1),
                new(Auftragspositionsart.Fertigteil, "Achse C45 Ø 38 × 120", 20, 24.80m, 1, 15, 35, "50000002", "A", "Z-2041-12"),
                new(Auftragspositionsart.Fertigteil, "Lagerbuchse POM-C Ø 40/25 × 30", 100, 313.27m, 100, 15, 35, "50000001", "A", "Z-2041-07")),
            Neu(mandant, "3000002", null, "Erika Beispiel", heute,
                new(Auftragspositionsart.Zuschnitt, "Zuschnitt PE 1000", 4, 45.50m, 1, 5, 14, Zuschnitt: Platte(500, 625)),
                new(Auftragspositionsart.Zuschnitt, "Zuschnitt PE 1000", 2, 88.00m, 1, 5, 14, Zuschnitt: Platte(1000, 625))),
            Neu(mandant, "3000003", "Demo-Bestellung 4990", null, heute.AddDays(-6), new Ware(Auftragspositionsart.Frei, "Distanzbuchse", 50, 9.40m, 1, 15, 21, Index: "B", Zeichnung: "DEMO-1001", Werkstoff: "C45 (1.0503)", Oberflaeche: "brüniert")),
            Neu(mandant, Rahmennummer, "Demo-Rahmen 77", null, heute.AddDays(-60), Rahmenware(1200)),
            Neu(mandant, Abrufnummer, "Demo-Rahmen 77", null, heute.AddDays(-40), Rahmenware(850)),
        ];
        foreach (var a in alle.Where(a => !vorhanden.Contains(a.Nummer)))
        {
            if (a.Nummer == "3000003")
            {
                Bestaetigen(a, heute.AddDays(-5));
            }
            else if (a.Nummer == Rahmennummer)
            {
                (a.Art, a.LaufzeitVon, a.LaufzeitBis) = (Auftragsart.Rahmen, a.Eingang, Rahmenregel.Vorschlag(a.Eingang));
                a.Einteilungen.Clear();
                a.Positionen.Single().Mindestabruf = 100;
                Bestaetigen(a, heute.AddDays(-59));
                (a.FreigabeVon, a.FreigabeAm, a.Freigabestand, a.Freigabepflichtig) = ("Demo Administrator", a.Bestaetigungen.Single().AusgegebenAm, a.Freigabepruefsumme, false);
            }
            else if (a.Nummer == Abrufnummer)
            {
                (a.Art, a.Rahmen, a.Rahmenposition, a.Abrufnummer) = (Auftragsart.Abruf, Rahmennummer, a.Positionen.Single().Nummer, "1");
                a.Positionen.Single().Preisquelle = Auftragspreisquelle.Rahmen;
                a.Positionen.Single().Preisgrund = null;
                Bestaetigen(a, heute.AddDays(-39));
                Liefern(a, Werktag(heute.AddDays(-20)));
            }
            db.Auftraege.Add(a);
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Auftragsregeln.Nummernkreis, alle[^1].Nummer, ct);
    }

    private const string Rahmennummer = "3000004";
    private const string Abrufnummer = "3000005";

    private static Ware Rahmenware(decimal menge) => new(Auftragspositionsart.Zuschnitt, "Zuschnitt PE 1000", menge, 14.80m, 1, 10, -20, Zuschnitt: Platte(300, 200));

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Positionen, Einteilungen und Bestätigungen fallen per CASCADE.
        await db.Auftraege.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AuftraegeAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        await FragenAsync(ct);
    }

    private static AuftragEintrag Neu(string mandant, string nummer, string? bestellung, string? besteller, DateOnly eingang, params Ware[] waren)
    {
        var jetzt = DateTimeOffset.UtcNow;
        const string zahlung = "Zahlbar innerhalb von 14 Tagen mit 2 % Skonto oder 30 Tagen netto.";
        var a = new AuftragEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = mandant,
            Nummer = nummer,
            Status = Auftragsstatus.Erfasst,
            Partner = "100001",
            Kunde = "Demokunde 10001",
            Bestellart = bestellung is null ? Bestellart.Telefonisch : Bestellart.Schriftlich,
            Bestellnummer = bestellung,
            Bestellschluessel = Auftragsregeln.Bestellschluessel(bestellung),
            Besteller = besteller,
            Bestelldatum = eingang,
            Eingang = eingang,
            Zuschlagstag = eingang,
            Betreuer = "Demo Vertrieb",
            BetreuerTelefon = "000 000000-12",
            BetreuerEMail = "vertrieb@demofirma.example",
            Rechnungsanschrift = "Demokunde 10001 GmbH\nMusterstraße 1\n00001 Musterstadt",
            Ansprechpartner = "Erika Beispiel",
            AnsprechpartnerEMail = "einkauf@kunde1.example.com",
            Zahlungsbedingung = zahlung,
            Zahlungsvorgabe = zahlung,
            Lieferbedingung = "Frei Haus einschließlich Verpackung.",
            Lieferungsvorgabe = "Frei Haus einschließlich Verpackung.",
            Steuerfall = "Inland",
            ErstelltVon = Quelle,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        foreach (var w in waren)
        {
            var p = new PositionEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                AuftragId = a.Id,
                Nummer = Auftragsregeln.NaechsteNummer(a.Positionen.Select(x => x.Nummer)),
                Art = w.Art,
                Artikel = w.Artikel,
                ArtikelIndex = w.Index,
                Zeichnungsnummer = w.Zeichnung,
                Bezeichnung = w.Bezeichnung,
                Menge = w.Menge,
                Einheit = "STK",
                Preis = w.Preis,
                Preiseinheit = w.Preiseinheit,
                Preisquelle = Auftragspreisquelle.Hand,
                Preisgrund = Preisgrund,
                Zuschnitt = w.Zuschnitt is { } z ? Auftragsjson.Schreibe(z) : null,
                Werkstoff = w.Werkstoff,
                Oberflaeche = w.Oberflaeche,
                LieferzeitAt = w.Lieferzeit,
            };
            p.Rechnen();
            a.Positionen.Add(p);
            a.Einteilungen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, AuftragId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Menge = p.Menge, Wunschtermin = Werktag(Auftragsdienst.Heute().AddDays(w.Wunsch)) });
        }
        a.Summieren();
        return a;
    }

    /// <summary>Zugesagt und als Version 1 bestätigt, ohne PDF: Belegdruck und Dokumente gehören anderen Modulen.</summary>
    private static void Bestaetigen(AuftragEintrag a, DateOnly tag)
    {
        var am = new DateTimeOffset(tag.ToDateTime(new(9, 0)), TimeSpan.Zero);
        foreach (var t in a.Einteilungen)
        {
            (t.BestaetigterTermin, t.ZugesagtVon, t.ZugesagtAm) = (t.Wunschtermin, Quelle, am);
        }
        foreach (var p in a.Positionen)
        {
            p.Status = Positionsstatus.Bestaetigt;
            (p.Vereinbart, p.VereinbartJe) = (p.Preis, p.Preiseinheit);
        }
        a.Bestaetigungen.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, Nummer = 1, Datum = tag, AusgegebenVon = Quelle, AusgegebenAm = am, Versandweg = Versandweg.EMail, Versandempfaenger = a.AnsprechpartnerEMail, VersendetVon = Quelle, VersendetAm = am });
        a.Summieren();
    }

    private static void Liefern(AuftragEintrag a, DateOnly tag)
    {
        foreach (var t in a.Einteilungen)
        {
            (t.Geliefert, t.Erledigt) = (t.Menge, true);
            a.Lieferungen.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, EinteilungId = t.Id, Positionsnummer = t.Positionsnummer, Einteilungsnummer = t.Nummer, Menge = t.Menge, Datum = tag, Beleg = "Demo-Lieferschein 1", Von = Quelle, Am = new(tag.ToDateTime(new(9, 0)), TimeSpan.Zero) });
        }
        a.Lieferstand();
    }

    private static DateOnly Werktag(DateOnly tag) => tag.DayOfWeek switch
    {
        DayOfWeek.Saturday => tag.AddDays(2),
        DayOfWeek.Sunday => tag.AddDays(1),
        _ => tag,
    };
}
