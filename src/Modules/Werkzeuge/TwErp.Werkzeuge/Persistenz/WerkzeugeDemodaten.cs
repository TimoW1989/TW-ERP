using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Zwei Schränke, zehn Komponenten, fünf Komplettwerkzeuge, drei Werkzeuglisten und zwei Magazine mit sechs Haltern. Vom Schaftfräser Ø 12 sind in zwölf Wochen 30 verbraucht: Er steht zum Nachbestellen an.</summary>
internal sealed class WerkzeugeDemodaten(WerkzeugeDbContext db, INummernkreise nummern, IAufgabenanstoss? aufgaben = null) : IDemodaten
{
    private const string Quelle = "Demodaten";

    private sealed record Teil(string Nummer, string Klasse, string Bezeichnung, string Hersteller, string Bestellnummer, decimal Preis, int Packung, int Neu, string Ort, (string Kuerzel, decimal? Zahl, string? Text)[] Merkmale, int? Melden = null, int? Hoechst = null, int Gebraucht = 0,
        int ZumSchleifen = 0, string? Schneidstoff = null, int? Schneiden = null, string Lieferant = "Werkzeughandel Beispiel");

    private sealed record Typ(string Nummer, string Klasse, string Bezeichnung, decimal? Laenge, decimal? Durchmesser, string? Aufnahme, string Maschine, string[] Teile);

    private static readonly (string Pfad, Lagerortart Art, string? Platz)[] Orte =
    [
        ("Schrank 1", Lagerortart.Schrank, null), ("Schrank 1 / Schublade 1", Lagerortart.Schublade, null), ("Schrank 1 / Schublade 1 / Fach 1", Lagerortart.Fach, null), ("Schrank 1 / Schublade 1 / Fach 2", Lagerortart.Fach, null),
        ("Schrank 1 / Schublade 1 / Fach 3", Lagerortart.Fach, null), ("Schrank 1 / Schublade 2", Lagerortart.Schublade, null), ("Schrank 1 / Schublade 3", Lagerortart.Schublade, null),
        ("Schrank 2", Lagerortart.Schrank, null), ("Schrank 2 / Schublade 1", Lagerortart.Schublade, null), ("Werkzeugwagen 1", Lagerortart.Wagen, null),
    ];

    private static readonly Teil[] Teile =
    [
        new("WK-000001", "SCHAFTFRAESER", "Schaftfräser Ø 12 lang", "Muster Tools", "MT-1200-4", 48.50m, 10, 11, "Schrank 1 / Schublade 1 / Fach 1", [("DC", 12m, null), ("APMX", 26m, null), ("OAL", 83m, null), ("DMM", 12m, null)], 11, 30, 4, 2, "VHM", 4),
        new("WK-000002", "SCHAFTFRAESER", "Schaftfräser Ø 6", "Muster Tools", "MT-0600-4", 21.90m, 5, 9, "Schrank 1 / Schublade 1 / Fach 2", [("DC", 6m, null), ("APMX", 13m, null), ("OAL", 57m, null), ("DMM", 6m, null)], 4, Schneidstoff: "VHM", Schneiden: 4),
        new("WK-000003", "BOHRER", "Bohrer Ø 8,5", "Muster Tools", "MT-B0850", 32m, 1, 6, "Schrank 1 / Schublade 2", [("DC", 8.5m, null), ("LU", 47m, null), ("OAL", 89m, null), ("SIG", 140m, null)], 2, ZumSchleifen: 3, Schneidstoff: "VHM", Schneiden: 2),
        new("WK-000004", "GEWINDEWERKZEUG", "Gewindebohrer M10", "Beispiel Präzision", "BP-M10-6H", 18.40m, 1, 5, "Schrank 1 / Schublade 2", [("TDZ", null, "M10"), ("TP", 1.5m, null), ("PHD", 8.5m, null)], 2, Schneidstoff: "HSS-E", Schneiden: 3),
        new("WK-000005", "WENDESCHNEIDPLATTE", "Wendeplatte CNMG 120408 für Stahl", "Beispiel Präzision", "BP-CNMG120408-S", 9.20m, 10, 42, "Schrank 1 / Schublade 3", [("SSC", null, "CNMG 1204"), ("IC", 12.7m, null), ("RE", 0.8m, null), ("GRADE", null, "P25")], 20, 60, Schneidstoff: "HM", Schneiden: 4),
        new("WK-000006", "DREHHALTER", "Drehhalter PCLNL 2525", "Beispiel Präzision", "BP-PCLNL2525", 86m, 1, 2, "Schrank 1 / Schublade 3", [("H", 25m, null), ("B", 25m, null), ("KAPR", 95m, null), ("HAND", null, "links"), ("MIID", null, "CNMG 1204")]),
        new("WK-000007", "HALTER", "Schrumpffutter SK40 Ø 12", "Beispiel Präzision", "BP-SK40-S12", 142m, 1, 6, "Schrank 2 / Schublade 1", [("CCMS", null, "SK40"), ("DCONWS", 12m, null), ("LPR", 80m, null)]),
        new("WK-000008", "HALTER", "Spannzangenfutter SK40 ER32", "Beispiel Präzision", "BP-SK40-ER32", 98m, 1, 8, "Schrank 2 / Schublade 1", [("CCMS", null, "SK40"), ("DCONWS", 20m, null), ("LPR", 70m, null)]),
        new("WK-000009", "ZWISCHENSTUECK", "Spannzange ER32 Ø 9–8", "Beispiel Präzision", "BP-ER32-09", 14.50m, 1, 4, "Schrank 2 / Schublade 1", [("CCMS", null, "ER32"), ("DCONWS", 9m, null)]),
        new("WK-000010", "VERSCHLEISSTEIL", "Schneiddüse 1,5 mm", "Muster Lasertechnik", "ML-D15", 6.80m, 10, 7, "Schrank 2 / Schublade 1", [("DCB", 1.5m, null)], 10, 40, Lieferant: "Laserbedarf Beispiel"),
    ];

    private static readonly Typ[] Typen =
    [
        new("T-10001", "SCHAFTFRAESER", "Schaftfräser Ø 12 im Schrumpffutter", 125m, 12m, "SK40", "2201", ["WK-000007", "WK-000001"]),
        new("T-20001", "BOHRER", "Bohrer Ø 8,5 für M10", 140m, 8.5m, "SK40", "2201", ["WK-000008", "WK-000009", "WK-000003"]),
        new("T-20002", "GEWINDEWERKZEUG", "Gewindebohrer M10", 135m, 10m, "SK40", "2201", ["WK-000008", "WK-000004"]),
        new("T-30001", "WENDESCHNEIDPLATTE", "Schruppen außen CNMG 1204", null, null, "Vierkant 25", "2101", ["WK-000006", "WK-000005"]),
        new("T-30002", "WENDESCHNEIDPLATTE", "Schlichten außen CNMG 1204", null, null, "Vierkant 25", "2101", ["WK-000006", "WK-000005"]),
    ];

    private static readonly (string Arbeitsplatz, int Plaetze)[] Magazine = [("2101", 12), ("2201", 24)];

    private sealed record Halter(string Kennzeichen, string Werkzeug, decimal? Laenge, decimal? Radius, decimal? Rest, string? Arbeitsplatz = null, int? Platz = null, bool Verschlissen = false);

    /// <summary>Für den Drehauftrag an 2101 reicht das Schruppwerkzeug nicht und das zum Schlichten liegt fertig auf dem Wagen. Wie weit der Gewindebohrer an 2201 noch reicht, hat niemand eingetragen.</summary>
    private static readonly Halter[] Haltersatz =
    [
        new("H-00001", "T-10001", 125.012m, 6.003m, 35m, "2201", 1),
        new("H-00002", "T-10001", 125.108m, 5.998m, 60m),
        new("H-00003", "T-30001", null, null, 20m, "2101", 1),
        new("H-00004", "T-30002", null, null, 45m),
        new("H-00005", "T-20001", 140.254m, 4.25m, 0m, "2201", 2, Verschlissen: true),
        new("H-00006", "T-20002", 135.041m, 5m, null, "2201", 3),
    ];

    /// <summary>Idempotent: Fehlendes wird angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var orte = await OrteAsync(mandant, ct);
        var teile = await db.Komponenten.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ToDictionaryAsync(k => k.Nummer, k => k.Id, ct);
        foreach (var t in Teile.Where(t => !teile.ContainsKey(t.Nummer)))
        {
            var k = Komponente(t, mandant, jetzt);
            teile[t.Nummer] = k.Id;
            db.Komponenten.Add(k);
            Bestand(k, t, orte[t.Ort], jetzt);
        }
        var typen = await db.Komplettwerkzeuge.IgnoreQueryFilters().Where(t => t.MandantNummer == mandant).ToDictionaryAsync(t => t.Nummer, t => t.Id, ct);
        foreach (var t in Typen.Where(t => !typen.ContainsKey(t.Nummer)))
        {
            var satz = new KomplettwerkzeugEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = t.Nummer, Bezeichnung = t.Bezeichnung, Klasse = t.Klasse, LaengeMm = t.Laenge, DurchmesserMm = t.Durchmesser, Aufnahme = t.Aufnahme, ErstelltVon = Quelle, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
            satz.Stueckliste.AddRange(t.Teile.Select((n, i) => new StuecklistenEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, KomplettwerkzeugId = satz.Id, Komponente = n, KomponenteId = teile[n], Menge = 1, Reihenfolge = i + 1 }));
            satz.Maschinen.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, KomplettwerkzeugId = satz.Id, Arbeitsplatz = t.Maschine });
            if (t.Nummer == "T-10001")
            {
                satz.Schnittwerte.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, KomplettwerkzeugId = satz.Id, Gruppe = "P", Vc = 180m, Vorschub = 0.06m });
            }
            typen[t.Nummer] = satz.Id;
            db.Komplettwerkzeuge.Add(satz);
        }
        await ListeAsync(mandant, "WL-00001", "2201", "O1201-FLANSCH", "Flansch, erste Seite", Listenstatus.Freigegeben, [("1", "T-10001", 2.4m), ("2", "T-20001", 0.088m), ("3", "T-20002", 4m)], typen, jetzt, ct);
        await ListeAsync(mandant, "WL-00002", "2101", "O0815-WELLE", "Welle schruppen", Listenstatus.InArbeit, [("1", "T-30001", 1.8m)], typen, jetzt, ct);
        // Passt zum freigegebenen Fertigungsauftrag 4000003.
        await ListeAsync(mandant, "WL-00003", "2101", "O2041", "Buchse drehen", Listenstatus.Freigegeben, [("1", "T-30001", 1.2m), ("2", "T-30002", 0.3m)], typen, jetzt, ct);
        await HalterAsync(mandant, orte["Werkzeugwagen 1"], teile, typen, jetzt, ct);
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Werkzeugregeln.Komponentenkreis, Teile[^1].Nummer, ct);
        await nummern.NachziehenAsync(Werkzeugregeln.Typkreis(Werkzeugart.Schaftfraeser), "T-10001", ct);
        await nummern.NachziehenAsync(Werkzeugregeln.Typkreis(Werkzeugart.Bohrer), "T-20002", ct);
        await nummern.NachziehenAsync(Werkzeugregeln.Typkreis(Werkzeugart.Drehhalter), "T-30002", ct);
        await nummern.NachziehenAsync(Werkzeugregeln.Listenkreis, "WL-00003", ct);
        await nummern.NachziehenAsync(Halterregeln.Kreis, Haltersatz[^1].Kennzeichen, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Versionen, Zeilen, Stücklisten und Merkmale fallen per CASCADE. Gegenbuchungen und Fächer verweisen auf andere ihrer Art: In einer Anweisung prüft die Datenbank erst am Ende.
        await db.Werkzeuglisten.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Buchungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant && b.StornoZuId != null).ExecuteDeleteAsync(ct);
        await db.Buchungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Exemplarbewegungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant && b.StornoZuId != null).ExecuteDeleteAsync(ct);
        await db.Exemplarbewegungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Exemplare.IgnoreQueryFilters().Where(h => h.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Magazine.IgnoreQueryFilters().Where(m => m.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Komplettwerkzeuge.IgnoreQueryFilters().Where(t => t.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Bestaende.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Komponenten.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        for (var geloescht = 1; geloescht > 0;)
        {
            // Von den Fächern zu den Schränken.
            geloescht = await db.Lagerorte.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant && !db.Lagerorte.IgnoreQueryFilters().Any(u => u.ElternId == l.Id)).ExecuteDeleteAsync(ct);
        }
        await db.Klassen.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        aufgaben?.Anstossen(mandant, Nachbestellaufgabe.Definition.Kennung, null);
        aufgaben?.Anstossen(mandant, Bruchaufgabe.Definition.Kennung, null);
    }

    private async Task<Dictionary<string, Guid>> OrteAsync(string mandant, CancellationToken ct)
    {
        var orte = await db.Lagerorte.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ToDictionaryAsync(l => l.Pfad, l => l.Id, ct);
        foreach (var (pfad, art, platz) in Orte.Where(o => !orte.ContainsKey(o.Pfad)))
        {
            var schnitt = pfad.LastIndexOf(" / ", StringComparison.Ordinal);
            var ort = new LagerortEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ElternId = schnitt < 0 ? null : orte[pfad[..schnitt]], Art = art, Bezeichnung = schnitt < 0 ? pfad : pfad[(schnitt + 3)..], Pfad = pfad, Arbeitsplatz = platz, Version = 1 };
            orte[pfad] = ort.Id;
            db.Lagerorte.Add(ort);
        }
        return orte;
    }

    /// <summary>Wie bei der Aufnahme vorhandener Werkzeuge: Die Teile waren schon entnommen, der Bestand bleibt.</summary>
    private async Task HalterAsync(string mandant, Guid wagen, Dictionary<string, Guid> teile, Dictionary<string, Guid> typen, DateTimeOffset jetzt, CancellationToken ct)
    {
        var magazine = await db.Magazine.IgnoreQueryFilters().Where(m => m.MandantNummer == mandant).Select(m => m.Arbeitsplatz).ToListAsync(ct);
        db.Magazine.AddRange(Magazine.Where(m => !magazine.Contains(m.Arbeitsplatz)).Select(m => new MagazinEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Arbeitsplatz = m.Arbeitsplatz, Plaetze = m.Plaetze, Version = 1 }));
        var da = await db.Exemplare.IgnoreQueryFilters().Where(h => h.MandantNummer == mandant).Select(h => new { h.Kennzeichen, h.Arbeitsplatz, h.Platz }).ToListAsync(ct);
        foreach (var d in Haltersatz.Where(d => !da.Exists(x => x.Kennzeichen == d.Kennzeichen || (d.Platz is not null && x.Arbeitsplatz == d.Arbeitsplatz && x.Platz == d.Platz))))
        {
            var h = new ExemplarEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Kennzeichen = d.Kennzeichen, Zustand = Exemplarzustand.Zerlegt, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
            db.Exemplare.Add(h);
            var zeit = jetzt.AddDays(-2);
            Bewegen(h, Exemplarbewegungsart.Montiert, d.Werkzeug, zeit, () =>
            {
                (h.Zustand, h.KomplettwerkzeugId, h.Komplettwerkzeug, h.LagerortId) = (Exemplarzustand.Bereit, typen[d.Werkzeug], d.Werkzeug, wagen);
                (h.LaengeMm, h.RadiusMm, h.Rest, h.RestAm) = (d.Laenge, d.Radius, d.Rest, d.Rest is null ? null : zeit);
                (h.GemessenAm, h.Messquelle) = (d.Laenge is null ? null : zeit, d.Laenge is null ? null : Messquelle.Voreinstellgeraet);
                h.Teile.AddRange(Typen.First(t => t.Nummer == d.Werkzeug).Teile.Select((n, i) => new ExemplarteilEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ExemplarId = h.Id, KomponenteId = teile[n], Menge = 1, Reihenfolge = i + 1 }));
            });
            if (d.Platz is not null)
            {
                Bewegen(h, Exemplarbewegungsart.Eingesetzt, d.Werkzeug, zeit.AddMinutes(10), () => (h.Zustand, h.LagerortId, h.Arbeitsplatz, h.Platz, h.Eingetragen) = (Exemplarzustand.InMaschine, null, d.Arbeitsplatz, d.Platz, true));
            }
            if (d.Verschlissen)
            {
                Bewegen(h, Exemplarbewegungsart.Verschlissen, d.Werkzeug, zeit.AddMinutes(20), () => h.Zustand = Exemplarzustand.Verschlissen);
            }
        }
    }

    private void Bewegen(ExemplarEintrag h, Exemplarbewegungsart art, string werkzeug, DateTimeOffset zeit, Action tun)
    {
        var vorher = Halterdienst.Vorher(h);
        tun();
        db.Exemplarbewegungen.Add(new()
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = h.MandantNummer,
            ExemplarId = h.Id,
            Stand = art switch { Exemplarbewegungsart.Montiert => 1, Exemplarbewegungsart.Eingesetzt => 2, _ => 3 },
            Schluessel = Guid.CreateVersion7(),
            Art = art,
            Komplettwerkzeug = werkzeug,
            LagerortId = h.LagerortId,
            Arbeitsplatz = h.Arbeitsplatz,
            Platz = h.Platz,
            Vorher = vorher,
            Zeit = zeit,
            Tag = DateOnly.FromDateTime(zeit.LocalDateTime),
            Von = Quelle,
        });
    }

    private static KomponenteEintrag Komponente(Teil t, string mandant, DateTimeOffset jetzt)
    {
        var k = new KomponenteEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = mandant,
            Nummer = t.Nummer,
            Bezeichnung = t.Bezeichnung,
            Klasse = t.Klasse,
            Schneidstoff = t.Schneidstoff,
            Schneiden = t.Schneiden,
            Hersteller = t.Hersteller,
            Bestellnummer = t.Bestellnummer,
            Lieferant = t.Lieferant,
            PreisEuro = t.Preis,
            Packung = t.Packung,
            Meldebestand = t.Melden,
            Hoechstbestand = t.Hoechst,
            Kurztext = Werkzeugregeln.Leer(Werkzeugregeln.Kurztext(t.Merkmale, Klassenkatalog.AbWerk.First(w => w.Schluessel == t.Klasse).Merkmale)),
            ErstelltVon = Quelle,
            ErstelltAm = jetzt.AddDays(-90),
            GeaendertAm = jetzt,
            Version = 1,
        };
        k.Merkmale.AddRange(t.Merkmale.Select(m => new MerkmalEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, KomponenteId = k.Id, Kuerzel = m.Kuerzel, Zahl = m.Zahl, Text = m.Text }));
        return k;
    }

    private void Bestand(KomponenteEintrag k, Teil t, Guid ort, DateTimeOffset jetzt)
    {
        k.BestandNeu = t.Neu;
        foreach (var (zustand, menge) in new[] { (Bestandszustand.Neu, t.Neu), (Bestandszustand.Gebraucht, t.Gebraucht), (Bestandszustand.ZumSchleifen, t.ZumSchleifen) }.Where(b => b.Item2 > 0))
        {
            db.Bestaende.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = k.MandantNummer, KomponenteId = k.Id, LagerortId = ort, Zustand = zustand, Menge = menge });
        }
        // Verbrauch: sechsmal fünf Stück in zwölf Wochen.
        var wochen = k.Nummer == "WK-000001" ? 6 : 0;
        Buchen(k, Buchungsart.Zugang, t.Neu + (wochen * 5), null, new(ort, Bestandszustand.Neu), jetzt.AddDays(-84));
        for (var w = wochen; w > 0; w--)
        {
            Buchen(k, Buchungsart.Entnahme, 5, new(ort, Bestandszustand.Neu), null, jetzt.AddDays(-14 * w + 7));
        }
        // Jede Rückgabe mit eigener Uhrzeit, sonst wechselt ihre Reihenfolge im Verlauf.
        var minute = 1;
        foreach (var (zustand, menge) in new[] { (Bestandszustand.Gebraucht, t.Gebraucht), (Bestandszustand.ZumSchleifen, t.ZumSchleifen) }.Where(b => b.Item2 > 0))
        {
            Buchen(k, Buchungsart.Rueckgabe, menge, null, new(ort, zustand), jetzt.AddDays(-7).AddMinutes(minute++));
        }
    }

    private void Buchen(KomponenteEintrag k, Buchungsart art, int menge, Bestandsplatz? von, Bestandsplatz? nach, DateTimeOffset zeit) => db.Buchungen.Add(new()
    {
        Id = Guid.CreateVersion7(),
        MandantNummer = k.MandantNummer,
        KomponenteId = k.Id,
        Schluessel = Guid.CreateVersion7(),
        Art = art,
        Menge = menge,
        VonLagerortId = von?.Lagerort,
        VonZustand = von?.Zustand,
        NachLagerortId = nach?.Lagerort,
        NachZustand = nach?.Zustand,
        Verbrauch = Buchungsregeln.Verbrauch(art, new(von, nach, menge)),
        Zeit = zeit,
        Tag = DateOnly.FromDateTime(zeit.LocalDateTime),
        Von = Quelle,
    });

    private async Task ListeAsync(string mandant, string nummer, string platz, string programm, string bezeichnung, Listenstatus status, (string Platz, string Werkzeug, decimal Eingriff)[] zeilen, Dictionary<string, Guid> typen, DateTimeOffset jetzt, CancellationToken ct)
    {
        var schluessel = ListenEndpunkte.Programmschluessel(programm);
        if (await db.Werkzeuglisten.IgnoreQueryFilters().AnyAsync(l => l.MandantNummer == mandant && (l.Nummer == nummer || (l.Arbeitsplatz == platz && l.Programmschluessel == schluessel)), ct))
        {
            return;
        }
        var liste = new WerkzeuglisteEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, Arbeitsplatz = platz, Programm = programm, Programmschluessel = schluessel, ErstelltVon = Quelle, ErstelltAm = jetzt, Version = 1 };
        var version = new ListenversionEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = mandant,
            WerkzeuglisteId = liste.Id,
            Nummer = nummer,
            Versionsnummer = 1,
            Status = status,
            Bezeichnung = bezeichnung,
            FreigegebenVon = status == Listenstatus.Freigegeben ? Quelle : null,
            FreigegebenAm = status == Listenstatus.Freigegeben ? jetzt : null,
            ErstelltVon = Quelle,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        version.Zeilen.AddRange(zeilen.Select((z, i) => new ListenzeileEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ListenversionId = version.Id, Zeile = i + 1, Platz = z.Platz, Komplettwerkzeug = z.Werkzeug, KomplettwerkzeugId = typen[z.Werkzeug], EingriffJeTeil = z.Eingriff }));
        db.Werkzeuglisten.Add(liste);
        db.Listenversionen.Add(version);
    }
}
