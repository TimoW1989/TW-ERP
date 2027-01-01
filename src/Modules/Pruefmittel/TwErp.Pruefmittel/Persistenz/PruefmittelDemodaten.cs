using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Neun erfundene Prüfmittel: überfällig, bald fällig, in Ordnung und ausgegeben, gesperrt, ungeprüft, zu bewerten mit Messprotokoll, beim Labor, ein Hilfsmittel und ein Normal, dessen Zeugnis aus einer erledigten Sendung stammt. Die im Haus kalibrierten haben Messpunkte. Fristen relativ zum Tag des Anlegens.</summary>
internal sealed class PruefmittelDemodaten(PruefmittelDbContext db, INummernkreise nummern, IAufgabenanstoss? aufgaben = null) : IDemodaten
{
    private const string Quelle = "Demodaten";

    /// <param name="Kalibriert">Monate vor heute; null = noch nie.</param>
    private sealed record Mittel(string Nummer, string Typ, string Bezeichnung, string Hersteller, string Seriennummer, int? Kalibriert, string? Arbeitsplatz = null, string? Standort = null, decimal? Von = null, decimal? Bis = null, decimal? Wert = null, string? Labor = null, decimal? Unsicherheit = null, decimal[]? Punkte = null);

    private static readonly Mittel[] Alle =
    [
        new("PM-00001", "MESSSCHIEBER", "Messschieber digital 0–150 mm", "Muster Messzeug", "DEMO-1001", 14, "2101", Wert: 95m, Unsicherheit: 0.01m),
        new("PM-00002", "BUEGELMESSSCHRAUBE", "Bügelmessschraube 25–50 mm", "Muster Messzeug", "DEMO-1002", 12, "2101", Von: 25m, Bis: 50m, Wert: 145m, Unsicherheit: 0.001m, Punkte: [25m, 30.1m, 40m, 45.2m, 50m]),
        new("PM-00003", "HOEHENMESSGERAET", "Höhenmessgerät 600 mm", "Muster Messzeug", "DEMO-1003", 4, Standort: "Messraum", Wert: 2_400m, Labor: "Demolabor Nord"),
        new("PM-00004", "MESSUHR", "Messuhr 10 mm", "Beispiel Präzision", "DEMO-1004", 5, "2201", Wert: 60m, Labor: "Demolabor Nord"),
        new("PM-00005", "GRENZLEHRE", "Grenzlehrdorn Ø 25 H7", "Beispiel Präzision", "DEMO-1005", null, Standort: "Messraum", Wert: 110m, Labor: "Demolabor Nord"),
        new("PM-00006", "MASSBAND", "Maßband 5 m", "Beispiel Präzision", "DEMO-1006", null, "3101", Bis: 5000m, Von: 0m),
        new("PM-00007", "ENDMASS", "Endmaßsatz 47-teilig", "Muster Messzeug", "DEMO-1007", 8, Standort: "Messraum", Wert: 820m, Labor: "Demolabor Nord"),
        new("PM-00008", "TIEFENMASS", "Tiefenmessschieber 0–200 mm", "Muster Messzeug", "DEMO-1008", 11, "2201", Wert: 130m, Unsicherheit: 0.01m),
        new("PM-00009", "DREHMOMENT", "Drehmomentschlüssel 20–100 Nm", "Beispiel Präzision", "DEMO-1009", 9, "3101", Von: 20m, Bis: 100m, Wert: 210m, Labor: "Demolabor Nord"),
    ];

    /// <summary>Idempotent: Fehlendes wird angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var heute = Betriebsuhr.Tag(jetzt);
        var vorhanden = await db.Pruefmittel.IgnoreQueryFilters().Where(p => p.MandantNummer == mandant).Select(p => p.Nummer).ToListAsync(ct);
        foreach (var m in Alle.Where(m => !vorhanden.Contains(m.Nummer)))
        {
            var typ = Typkatalog.AbWerk.First(t => t.Schluessel == m.Typ);
            var p = new PruefmittelEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = m.Nummer,
                Bezeichnung = m.Bezeichnung,
                Typ = m.Typ,
                Klasse = typ.Klasse,
                Hersteller = m.Hersteller,
                Seriennummer = m.Seriennummer,
                MessbereichVon = m.Von ?? typ.Von,
                MessbereichBis = m.Bis ?? typ.Bis,
                Einheit = typ.Einheit,
                Aufloesung = typ.Aufloesung,
                FehlergrenzeFest = typ.Fehlergrenze?.Fest,
                Arbeitsplatz = m.Arbeitsplatz,
                Standort = m.Standort,
                AnschaffungswertEuro = m.Wert,
                Weg = typ.Weg,
                IntervallMonate = typ.IntervallMonate,
                Labor = m.Labor,
                ErstelltVon = Quelle,
                ErstelltAm = jetzt.AddMonths(-24),
                GeaendertAm = jetzt,
                Version = 1,
            };
            if (typ.Plan is { } plan && typ.Weg == Kalibrierweg.Intern)
            {
                p.Plan = plan with { Unsicherheit = m.Unsicherheit, Punkte = m.Punkte is { } eigene ? [.. eigene.Select(s => new Planpunkt(s))] : plan.Punkte };
            }
            foreach (var punkt in p.Messpunkte)
            {
                punkt.MandantNummer = mandant;
            }
            var akte = new Akte(p, [], []);
            if (m.Kalibriert is { } monate)
            {
                akte.Vorgaenge.Add(Kalibrierung(p, await NummerAsync(ct), Kalibrierart.Regel, heute.AddMonths(-monate), jetzt.AddMonths(-monate), abgeschlossen: true));
            }
            if (m.Nummer == "PM-00004")
            {
                akte.Meldungen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, PruefmittelId = p.Id, Grund = Sperrgrund.Heruntergefallen, Tag = heute, Zeit = jetzt, Von = Quelle });
            }
            if (m.Nummer == "PM-00008")
            {
                akte.Vorgaenge.Add(await ProtokollAsync(p, await NummerAsync(ct), heute, jetzt, ct));
            }
            if (m.Nummer == "PM-00003")
            {
                db.Ausleihen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, PruefmittelId = p.Id, An = "Demo Werker", Arbeitsplatz = "2201", Seit = jetzt.AddHours(-3), AusgegebenVon = Quelle });
            }
            if (m.Nummer == "PM-00007")
            {
                var (v, tag) = (akte.Vorgaenge[0], heute.AddMonths(-8));
                var s = await SendungAsync(akte, tag.AddDays(-9), jetzt.AddMonths(-8).AddDays(-9), ct);
                (s.Positionen[0].Stand, s.Positionen[0].ZurueckAm, s.Positionen[0].ZurueckVon, s.Positionen[0].KostenEuro) = (Positionsstand.Zurueck, jetzt.AddMonths(-8), Quelle, 164m);
                (v.Sendung, v.KostenEuro) = (s.Nummer, null);
            }
            if (m.Nummer == "PM-00009")
            {
                await SendungAsync(akte, heute.AddDays(-5), jetzt.AddDays(-5), ct);
            }
            Pruefmitteldienst.NeuRechnen(akte);
            db.Pruefmittel.Add(p);
            db.Vorgaenge.AddRange(akte.Vorgaenge);
            db.Meldungen.AddRange(akte.Meldungen);
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Pruefmittelregeln.Nummernkreis, Alle[^1].Nummer, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.Sendungen.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        // Vorgänge, Meldungen und Ausgaben fallen per CASCADE.
        await db.Pruefmittel.IgnoreQueryFilters().Where(p => p.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Typen.IgnoreQueryFilters().Where(t => t.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        foreach (var d in Pruefmittelaufgaben.Definitionen)
        {
            aufgaben?.Anstossen(mandant, d.Kennung, null);
        }
    }

    /// <summary>Fertig gemessen und eingereicht: 0,00 / 50,01 / 100,02 / 200,01 mm gegen den Endmaßsatz. Größte Abweichung +0,02 bei Grenze 0,03.</summary>
    private async Task<KalibriervorgangEintrag> ProtokollAsync(PruefmittelEintrag p, string nummer, DateOnly heute, DateTimeOffset jetzt, CancellationToken ct)
    {
        var v = Messprotokoll.Beginnen(p, Kalibrierart.Regel, nummer, Quelle, jetzt, heute);
        (v.MandantNummer, v.Pruefer, v.Temperatur, v.Status) = (p.MandantNummer, "Demo Meister", 20.5m, Vorgangsstatus.Erfasst);
        foreach (var (messwert, abweichung) in v.Messwerte.Zip([0m, 0.01m, 0.02m, 0.01m]))
        {
            (messwert.MandantNummer, messwert.Vorgefunden) = (p.MandantNummer, messwert.Soll + abweichung);
        }
        // Der Endmaßsatz steht in der Liste vor diesem Prüfmittel; fehlt er, bleibt das Protokoll ohne Normal und lässt sich nur weiter messen.
        var normal = db.Pruefmittel.Local.FirstOrDefault(x => x.MandantNummer == p.MandantNummer && x.Nummer == "PM-00007") ?? await db.Pruefmittel.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.MandantNummer == p.MandantNummer && x.Nummer == "PM-00007", ct);
        var zeugnis = normal is null ? null : db.Vorgaenge.Local.FirstOrDefault(x => x.PruefmittelId == normal.Id) ?? await db.Vorgaenge.IgnoreQueryFilters().OrderByDescending(x => x.Datum).FirstOrDefaultAsync(x => x.PruefmittelId == normal.Id, ct);
        if (normal is not null && zeugnis is not null)
        {
            v.Normale.Add(new()
            {
                MandantNummer = p.MandantNummer,
                Nummer = normal.Nummer,
                Bezeichnung = normal.Bezeichnung,
                Typ = normal.Typ,
                Seriennummer = normal.Seriennummer,
                Kalibrierung = zeugnis.Nummer,
                Zeugnisnummer = zeugnis.Zeugnisnummer,
                Labor = zeugnis.Pruefer,
                KalibriertAm = zeugnis.Datum,
                GueltigBis = normal.FaelligAm,
            });
        }
        Messprotokoll.Bewerten(v);
        return v;
    }

    /// <summary>Ans Demolabor gegangen und noch unterwegs.</summary>
    private async Task<SendungEintrag> SendungAsync(Akte a, DateOnly tag, DateTimeOffset zeit, CancellationToken ct)
    {
        var p = a.Mittel;
        var s = new SendungEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = p.MandantNummer,
            Nummer = (await nummern.NaechsteAsync(Versandregeln.Sendungskreis, ct)).Text,
            Labor = p.Labor,
            Anschrift = "Musterweg 1\n00000 Musterstadt",
            Ruecktermin = tag.AddDays(Versandregeln.RuecklaufTage),
            Versandtag = tag,
            VersendetAm = zeit,
            VersendetVon = Quelle,
            ErstelltVon = Quelle,
            ErstelltAm = zeit,
            Version = 1,
        };
        var position = new PositionEintrag { MandantNummer = p.MandantNummer, SendungId = s.Id, Sendung = s, PruefmittelId = p.Id, Pruefmittel = p.Nummer, Bezeichnung = p.Bezeichnung, Weg = p.Weg, Stand = Positionsstand.Unterwegs };
        position.Angaben = Begleitschein.Angaben(p, position, Typkatalog.AbWerk.ToDictionary(t => t.Schluessel, t => t.Bezeichnung));
        s.Positionen.Add(position);
        a.Positionen.Add(position);
        db.Sendungen.Add(s);
        return s;
    }

    private async Task<string> NummerAsync(CancellationToken ct) => (await nummern.NaechsteAsync(Pruefmittelregeln.Vorgangskreis, ct)).Text;

    private static KalibriervorgangEintrag Kalibrierung(PruefmittelEintrag p, string nummer, Kalibrierart art, DateOnly datum, DateTimeOffset zeit, bool abgeschlossen)
    {
        var intern = p.Weg == Kalibrierweg.Intern;
        return new()
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = p.MandantNummer,
            PruefmittelId = p.Id,
            Nummer = nummer,
            Status = abgeschlossen ? Vorgangsstatus.Abgeschlossen : Vorgangsstatus.Erfasst,
            Art = art,
            Weg = p.Weg,
            Datum = datum,
            Pruefer = intern ? "Demo Meister" : p.Labor,
            Zeugnisnummer = intern ? null : $"Z-{nummer[^4..]}",
            Vorgefunden = Kalibrierurteil.Bestanden,
            Hinterlassen = Kalibrierurteil.Bestanden,
            GroessteAbweichung = p.FehlergrenzeFest is { } g ? decimal.Round(g / 2m, 3) : null,
            Einheit = p.Einheit,
            Fehlergrenze = p.Fehlergrenze?.Bei(p.MessbereichBis ?? 0m),
            KostenEuro = intern ? null : 48m,
            NaechsteFaelligkeit = abgeschlossen ? Pruefmittelregeln.Faelligkeit(datum, p.IntervallMonate!.Value) : null,
            ErfasstVon = Quelle,
            ErfasstAm = zeit,
            AbgeschlossenVon = abgeschlossen ? Quelle : null,
            AbgeschlossenAm = abgeschlossen ? zeit : null,
            Version = 1,
        };
    }
}
