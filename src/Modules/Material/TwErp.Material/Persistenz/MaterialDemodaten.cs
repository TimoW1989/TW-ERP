using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Demo;
using TwErp.Material.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Material.Persistenz;

/// <summary>Demodaten Material: Werkstoffe und Artikel (idempotent nach Nummer), Umrechnung nach denselben Regeln wie beim Sichern.</summary>
internal sealed partial class MaterialDemodaten(MaterialDbContext db, IZaehleinheiten zaehleinheiten, INummernkreise nummern, Artikelnummern artikelnummern, ILogger<MaterialDemodaten> log, IAufgabenanstoss? aufgaben = null) : IDemodaten
{
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        // Stand bis v2026.12.10 (Migration kennzeichnet ihn): umnummerieren und Fehlendes ergänzen in einer Transaktion.
        var alte = await db.Artikel.Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => a.Altnummer == a.Nummer).OrderBy(a => a.ErstelltAm).ThenBy(a => a.Nummer).ToListAsync(ct);
        if (alte.Count == 0)
        {
            await ErgaenzenAsync(mandant, ct);
            return;
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var eigene = await DemoartikelUmnummerierenAsync(alte, ct);
        await ErgaenzenAsync(mandant, ct);
        await EigeneUmnummerierenAsync(eigene, ct);
        await transaktion.CommitAsync(ct);
        Umnummeriert(log, mandant, alte.Count);
    }

    /// <summary>
    /// Einmalige Umstellung des Demomandanten (Konzept Artikelanlage 4): Demoartikel bekommen ihre feste Nummer im Kreis der
    /// Art, Chargen der Träger „Zuschnitt“ wandern auf die Platte. Liefert die eigenen Artikel des Benutzers, die ihre Nummer
    /// erst nach den Demodaten bekommen. In anderen Mandanten behält jeder Artikel seine Nummer.
    /// </summary>
    private async Task<List<ArtikelEintrag>> DemoartikelUmnummerierenAsync(List<ArtikelEintrag> alte, CancellationToken ct)
    {
        // Eigene Artikel, die zufällig schon eine künftige Demonummer tragen, machen Platz.
        var ziele = Demostamm.Artikel.Select(a => a.Nummer).Concat(Demostamm.Vorartikel.Select(v => v.Eingabe.Nummer)).ToList();
        if (alte.Any(a => Demostamm.Umnummerierung.ContainsKey(a.Nummer)))
        {
            foreach (var a in await db.Artikel.Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => ziele.Contains(a.Nummer) && a.Altnummer == null).ToListAsync(ct))
            {
                a.Altnummer = a.Nummer;
                alte.Add(a);
            }
        }
        // Erst alle auf Platzhalter: alte und neue Nummern dürfen sich überdecken.
        foreach (var a in alte)
        {
            a.Nummer = $"~{a.Id:N}";
            Antworten.NaechsteVersion(db, a, a.Version);
        }
        await db.SaveChangesAsync(ct);

        var nachAlt = alte.ToDictionary(a => a.Altnummer!);
        foreach (var (alt, neu) in Demostamm.Umnummerierung)
        {
            if (nachAlt.TryGetValue(alt, out var a))
            {
                await UebertragenAsync(a, Demostamm.Artikel.First(x => x.Nummer == neu), ct);
                await UmbenennenAsync(a, neu, ct);
            }
        }
        foreach (var (alt, platteAlt) in Demostamm.Traeger)
        {
            if (nachAlt.GetValueOrDefault(alt) is { } traeger && nachAlt.GetValueOrDefault(platteAlt) is { } platte
                && (traeger.WerkstoffId, traeger.Sorte, traeger.Mass1, traeger.Form) == (platte.WerkstoffId, platte.Sorte, platte.Mass1, platte.Form))
            {
                foreach (var nr in await db.Chargen.Where(c => c.ArtikelId == traeger.Id).OrderBy(c => c.Nummer).Select(c => c.Nummer).ToListAsync(ct))
                {
                    Aenderungsprotokoll.Hinweis(db, "Charge", nr, $"Träger {alt} aufgelöst: Charge gehört jetzt zur Platte {platte.Nummer} (vorher {platteAlt})");
                }
                await db.Chargen.Where(c => c.ArtikelId == traeger.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ArtikelId, platte.Id).SetProperty(c => c.ArtikelNummer, platte.Nummer), ct);
                Aenderungsprotokoll.Hinweis(db, "Artikel", alt, $"Träger aufgelöst: Zuschnitte sind Chargen der Platte {platte.Nummer}");
                db.Artikel.Remove(traeger);
                alte.Remove(traeger);
            }
        }
        await db.SaveChangesAsync(ct);
        return [.. alte.Where(a => a.Nummer.StartsWith('~'))];
    }

    /// <summary>Was die Demodaten seit der Umstellung zusätzlich tragen; vom Benutzer Geändertes bleibt.</summary>
    private async Task UebertragenAsync(ArtikelEintrag a, ArtikelEingabe demo, CancellationToken ct)
    {
        if (Artikelvorlagen.Finde(demo.Vorlage) is { } vorlage && vorlage.Art.ToString() == a.Art)
        {
            a.Vorlage = vorlage.Kennung;
        }
        a.Kunde ??= demo.Kunde;
        a.KundeSchluessel = Vorartikelregeln.Kundenschluessel(a.Kunde);
        a.KundenSachnummer ??= demo.KundenSachnummer;
        if (demo.Zeichnungsnummer is { } zeichnung && (a.Zeichnungsnummer is null || a.Zeichnungsnummer == $"Z-{a.Altnummer}"))
        {
            // Bisher „Z-100011“: die Zeichnungsnummer hängt nicht an der Artikelnummer.
            (a.Zeichnungsteil, a.Zeichnungsnummer) = (true, zeichnung);
        }
        a.ZeichnungSchluessel = Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer);
        if (a.Zeichnungsteil && a.Indizes.Count == 0 && demo.Zeichnungsindex is { } index)
        {
            var jetzt = DateTimeOffset.UtcNow;
            a.Indizes.Add(new ArtikelIndexEintrag
            {
                Index = index,
                Status = Indexstatus.Freigegeben,
                GueltigAb = DateOnly.FromDateTime(jetzt.UtcDateTime),
                Aenderungsgrund = "Erstanlage",
                FreigegebenAm = jetzt,
                ErstelltAm = jetzt,
            });
            a.Zeichnungsindex = index;
            await db.Chargen.Where(c => c.ArtikelId == a.Id && c.ArtikelIndex == null).ExecuteUpdateAsync(s => s.SetProperty(c => c.ArtikelIndex, index), ct);
        }
        if (a.Form == nameof(Halbzeugform.Platte) && a.Laenge is null && a.Breite is null)
        {
            (a.Laenge, a.Breite) = (demo.Laenge, demo.Breite);
            var dichte = a.DichteGcm3 ?? await db.Werkstoffe.Where(w => w.Id == a.WerkstoffId).Select(w => (decimal?)w.DichteGcm3).FirstOrDefaultAsync(ct) ?? 0m;
            ArtikelEndpunkte.BerechneteNeu(db, a, dichte);
        }
    }

    /// <summary>Eigene Artikel des Benutzers im Demomandanten: je Art fortlaufend nach Anlagedatum.</summary>
    private async Task EigeneUmnummerierenAsync(List<ArtikelEintrag> eigene, CancellationToken ct)
    {
        foreach (var a in eigene)
        {
            await UmbenennenAsync(a, await artikelnummern.NaechsteAsync(Enum.Parse<Artikelart>(a.Art), ct), ct);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task UmbenennenAsync(ArtikelEintrag a, string neu, CancellationToken ct)
    {
        a.Nummer = neu;
        await db.Chargen.Where(c => c.ArtikelId == a.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ArtikelNummer, neu), ct);
        if (a.Altnummer == neu)
        {
            a.Altnummer = null;
            return;
        }
        Aenderungsprotokoll.Hinweis(db, "Artikel", neu, $"Umnummerierung {a.Altnummer} → {neu}");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demomandant {Mandant}: {Anzahl} Artikel auf die Nummernkreise der Artikelarten umgestellt.")]
    private static partial void Umnummeriert(ILogger logger, string mandant, int anzahl);

    /// <summary>Legt fehlende Demodaten an (Werkstoffe, Artikel, Vorartikel, Chargen, Zeugnisse).</summary>
    private async Task ErgaenzenAsync(string mandant, CancellationToken ct)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var werkstoffe = await db.Werkstoffe.IgnoreQueryFilters().Include(w => w.Sorten).Where(w => w.MandantNummer == mandant).ToDictionaryAsync(w => w.Nummer, ct);
        foreach (var e in Demostamm.Werkstoffe.Where(w => !werkstoffe.ContainsKey(w.Nummer!)))
        {
            var w = NeuerWerkstoff(mandant, e, jetzt);
            db.Werkstoffe.Add(w);
            werkstoffe[w.Nummer] = w;
        }
        foreach (var (nummer, sorten) in Demostamm.Sorten)
        {
            var w = werkstoffe[nummer];
            var fehlend = sorten.Where(s => w.Sorten.All(x => !Sortenregeln.Gleich(x.Bezeichnung, s.Bezeichnung))).ToList();
            if (fehlend.Count > 0)
            {
                WerkstoffEndpunkte.SortenUebernehmen(w, [.. w.Sorten.Select(x => new SorteEingabe(x.Bezeichnung, x.Neuware, [x.Farben ?? ""], x.Gesperrt, x.Id)), .. fehlend]);
            }
        }

        await db.SaveChangesAsync(ct);

        var artikel = await db.Artikel.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).Select(a => a.Nummer).ToListAsync(ct);
        var bekannt = await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct);
        foreach (var e in Demostamm.Artikel.Where(a => !artikel.Contains(a.Nummer!)))
        {
            var a = await ArtikelAnlegenAsync(e, bekannt, vorartikel: false, indexFrei: true, jetzt, ct);
            foreach (var (_, index, status, grund, notiz) in Demostamm.Indizes.Where(i => i.Artikel == a.Nummer))
            {
                var neu = new ArtikelIndexEintrag { Index = index, Status = Indexstatus.InArbeit, Aenderungsgrund = grund, Aenderungsnotiz = notiz, ErstelltAm = jetzt };
                a.Indizes.Add(neu);
                if (status == Indexstatus.Freigegeben)
                {
                    ArtikelindexEndpunkte.Markieren(a);
                    Indexregeln.Freigeben([.. a.Indizes], neu);
                    (neu.FreigegebenAm, neu.GueltigAb) = (jetzt, DateOnly.FromDateTime(jetzt.UtcDateTime));
                    a.Zeichnungsindex = neu.Index;
                }
            }
            await db.SaveChangesAsync(ct);
        }
        foreach (var (e, indexFrei, monate) in Demostamm.Vorartikel.Where(v => !artikel.Contains(v.Eingabe.Nummer!)))
        {
            var a = await ArtikelAnlegenAsync(e, bekannt, vorartikel: true, indexFrei, jetzt.AddMonths(-monate), ct);
            a.Status = nameof(Artikelstatus.Vorartikel);
            a.AngefragtAm = jetzt.AddMonths(-monate);
            a.WerkstoffText = Demostamm.Werkstofftexte.GetValueOrDefault(a.Nummer);
            await db.SaveChangesAsync(ct);
        }
        await BelegfelderAsync(mandant, ct);
        await ChargenAsync(mandant, ct);
    }

    internal static WerkstoffEintrag NeuerWerkstoff(string mandant, WerkstoffEingabe e, DateTimeOffset jetzt) => new()
    {
        Id = Guid.CreateVersion7(),
        MandantNummer = mandant,
        Nummer = e.Nummer!,
        Bezeichnung = e.Bezeichnung!,
        Kurzname = e.Kurzname,
        Art = e.Art!.Value.ToString(),
        DichteGcm3 = e.DichteGcm3!.Value,
        Zerspanungsgruppe = e.Zerspanungsgruppe,
        Norm = e.Norm,
        Werkstoffnummer = e.Werkstoffnummer,
        ErstelltAm = jetzt,
        GeaendertAm = jetzt,
        Version = 1,
    };

    /// <summary>Demoartikel aus der Zeit vor den Belegangaben bekommen ihre Werte nachgetragen, solange sie niemand geändert hat.</summary>
    private async Task BelegfelderAsync(string mandant, CancellationToken ct)
    {
        var nummern = Demostamm.Artikel.Select(e => e.Nummer).ToList();
        var artikel = await db.Artikel.IgnoreQueryFilters()
            .Where(a => a.MandantNummer == mandant && nummern.Contains(a.Nummer) && a.Version == 1 && a.Zustand == null && a.Ausfuehrung == null && a.Beschichtung == null && a.Glanzgrad == null && a.Norm == null)
            .ToListAsync(ct);
        foreach (var a in artikel)
        {
            var e = Demostamm.Artikel.First(x => x.Nummer == a.Nummer);
            (a.Zustand, a.Ausfuehrung, a.Beschichtung, a.Farbton, a.Glanzgrad, a.Norm) = (e.Zustand, e.Ausfuehrung, e.Beschichtung, e.Farbton, e.Glanzgrad?.ToString(), e.Norm);
            if (a.Vorlage == Belegkatalog.Zuschnittvorlage)
            {
                // Bis v2026.12.23 stand die Dicke vorn.
                a.Bezeichnung = e.Bezeichnung!;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<ArtikelEintrag> ArtikelAnlegenAsync(ArtikelEingabe e, Func<string, bool> zaehleinheitBekannt, bool vorartikel, bool indexFrei, DateTimeOffset zeit, CancellationToken ct)
    {
        var (fehler, plan) = await Artikelpruefung.PruefeAsync(db, zaehleinheitBekannt, e, null, ct, vorartikel);
        if (fehler.Count > 0)
        {
            throw new InvalidOperationException($"Demo-Artikel {e.Nummer}: {string.Join(" ", fehler.Values)}");
        }
        var a = new ArtikelEintrag { Id = Guid.CreateVersion7(), MandantNummer = db.MandantNummer, Nummer = e.Nummer!, ErstelltAm = zeit, Version = 1 };
        ArtikelEndpunkte.Uebernehmen(a, plan!, zeit, indexFrei);
        db.Artikel.Add(a);
        return a;
    }

    /// <summary>
    /// Demokette nach denselben Regeln wie beim Sichern (Masse, Anteil, Ring, F10); Eltern vor Kindern, je Charge gesichert.
    /// Passt eine ältere Demo-Installation nicht (z. B. Artikel noch ohne Chargenpflicht), fehlt die Charge mit Warnung im
    /// Log statt den Start zu verhindern; „Demo zurücksetzen“ stellt den vollen Stand her.
    /// </summary>
    private async Task ChargenAsync(string mandant, CancellationToken ct)
    {
        var vorhanden = await db.Chargen.IgnoreQueryFilters().Where(c => c.MandantNummer == mandant).Select(c => c.Nummer).ToListAsync(ct);
        foreach (var e in Demostamm.Chargen.Where(c => !vorhanden.Contains(c.Nummer!)))
        {
            var (fehler, plan) = await ChargenEndpunkte.PruefeAsync(db, zaehleinheiten, e, null, ct);
            if (fehler.Count > 0)
            {
                Uebersprungen(log, e.Nummer!, string.Join(" ", fehler.Values));
                continue;
            }
            var jetzt = DateTimeOffset.UtcNow;
            var c = new ChargeEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = await ChargenEndpunkte.NummerAsync(db, nummern, plan!.Nummer, ct), ErstelltAm = jetzt, Version = 1 };
            ChargenEndpunkte.Uebernehmen(c, plan, jetzt);
            db.Chargen.Add(c);
            await db.SaveChangesAsync(ct);
        }
        var zeugnisse = await db.Zeugnisse.IgnoreQueryFilters().Where(z => z.MandantNummer == mandant).Select(z => z.Nummer).ToListAsync(ct);
        var chargen = await db.Chargen.IgnoreQueryFilters().Where(c => c.MandantNummer == mandant).ToDictionaryAsync(c => c.Nummer, ct);
        var jetztZ = DateTimeOffset.UtcNow;
        foreach (var e in Demostamm.Zeugnisse.Where(z => !zeugnisse.Contains(z.Nummer!)))
        {
            var z = new ZeugnisEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Art = e.Art!.Value.ToString(),
                Nummer = e.Nummer!,
                Aussteller = e.Aussteller!,
                Datum = e.Datum,
                Dokument = e.Dokument,
                ErstelltAm = jetztZ,
                GeaendertAm = jetztZ,
                Version = 1,
            };
            foreach (var nr in (e.Chargen ?? []).Where(chargen.ContainsKey))
            {
                z.Chargen.Add(new ZeugnisChargeEintrag { ChargeId = chargen[nr].Id, ChargeNummer = nr });
            }
            if (z.Chargen.Count > 0)
            {
                db.Zeugnisse.Add(z);
            }
        }
        await db.SaveChangesAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demo-Charge {Nummer} übersprungen: {Grund}")]
    private static partial void Uebersprungen(ILogger logger, string nummer, string grund);

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zeugnisse, Bezüge und Chargen zuerst (verweisen auf Artikel bzw. Eltern, ON DELETE RESTRICT), dann Artikel
        // (verweisen auf Werkstoffe); Einheiten, Indizes und Zuordnungen fallen per CASCADE.
        await db.Zeugnisse.IgnoreQueryFilters().Where(z => z.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Chargenbezuege.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Chargen.IgnoreQueryFilters().Where(c => c.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Artikel.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Zuschnittvorgaben.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Belegvorlagen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Werkstoffe.IgnoreQueryFilters().Where(w => w.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        aufgaben?.Anstossen(mandant, Freigabeaufgaben.Definition.Kennung, null);
    }
}
