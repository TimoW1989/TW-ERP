using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Kommando <see cref="IVorartikel"/>: je Kunde und Zeichnung genau ein Artikel. Gleichzeitige Aufrufe mit demselben Schlüssel
/// laufen über eine Sperre nacheinander (eine Nummer, kein zweiter Artikel); der eindeutige Index in der Datenbank ist das
/// zweite Netz, falls jemand denselben Schlüssel gerade in MM02 einträgt.
/// </summary>
internal sealed class Vorartikeldienst(MaterialDbContext db, IZaehleinheiten zaehleinheiten, Artikelnummern nummern) : IVorartikel
{
    private static readonly TimeSpan Geduld = TimeSpan.FromSeconds(30);

    public async Task<Vorartikelergebnis> AnlegenOderFindenAsync(Vorartikelauftrag auftrag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        var fehler = Pflichtfelder(auftrag);
        if (fehler.Count > 0)
        {
            return Abgelehnt(fehler);
        }
        var ende = DateTime.UtcNow + Geduld;
        while (true)
        {
            await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
            {
                // Nur versuchen, nicht warten: Wartende halten sonst alle Verbindungen, und dem Ersten fehlt die für den Nummernkreis.
                if (await SperreAsync(auftrag, ct))
                {
                    try
                    {
                        var ergebnis = await AusfuehrenAsync(auftrag, ct);
                        await transaktion.CommitAsync(ct);
                        return ergebnis;
                    }
                    catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null || ex is DbUpdateConcurrencyException)
                    {
                        // Gleichzeitig in MM02 geändert bzw. Nummer importiert: von vorn mit dem neuen Stand.
                        db.ChangeTracker.Clear();
                    }
                }
            }
            if (DateTime.UtcNow > ende)
            {
                throw new TimeoutException($"Vorartikel {auftrag.Zeichnungsnummer}: die Zeichnung wird gerade an anderer Stelle bearbeitet.");
            }
            await Task.Delay(Random.Shared.Next(5, 40), ct);
        }
    }

    private static Dictionary<string, string> Pflichtfelder(Vorartikelauftrag a)
    {
        var fehler = new Dictionary<string, string>();
        Werkstoffregeln.Text(fehler, "kunde", "Der Kunde", a.Kunde, Vorartikelregeln.KundeMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "zeichnungsnummer", "Die Zeichnungsnummer", a.Zeichnungsnummer, Artikelregeln.TextMaxLaenge, pflicht: true);
        if (!fehler.ContainsKey("zeichnungsnummer") && Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer) is null)
        {
            fehler["zeichnungsnummer"] = "Die Zeichnungsnummer braucht mindestens einen Buchstaben oder eine Ziffer.";
        }
        Werkstoffregeln.Text(fehler, "index", "Der Zeichnungsindex", a.Index, Indexregeln.IndexMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "bezeichnung", "Die Bezeichnung", a.Bezeichnung, Artikelregeln.BezeichnungMaxLaenge, pflicht: true);
        Werkstoffregeln.Text(fehler, "kundenSachnummer", "Die Kunden-Sachnummer", a.KundenSachnummer, Vorartikelregeln.SachnummerMaxLaenge, pflicht: false);
        if (Artikelvorlagen.Finde(a.Vorlage) is not { } vorlage)
        {
            fehler["vorlage"] = string.IsNullOrWhiteSpace(a.Vorlage) ? "Das Verfahren fehlt (z. B. Drehteil)." : $"Die Vorlage „{a.Vorlage}“ gibt es nicht.";
        }
        else if (!Artikelvorlagen.Vorartikelfaehig(vorlage))
        {
            fehler["vorlage"] = $"{vorlage.Bezeichnung} ist kein Zeichnungsteil; einen Vorartikel gibt es für Fertigteile und Baugruppen.";
        }
        return fehler;
    }

    private static Vorartikelergebnis Abgelehnt(IReadOnlyDictionary<string, string> fehler) => new(Vorartikelbefund.Abgelehnt, null, null, null, [], fehler);

    private async Task<bool> SperreAsync(Vorartikelauftrag a, CancellationToken ct)
    {
        var schluessel = string.Join('|', db.Schema, "vorartikel", db.MandantFuerFilter, Vorartikelregeln.Kundenschluessel(a.Kunde), Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer));
        return await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({schluessel}, 0)) AS \"Value\"").SingleAsync(ct);
    }

    private async Task<Vorartikelergebnis> AusfuehrenAsync(Vorartikelauftrag auftrag, CancellationToken ct)
    {
        var kunde = Vorartikelregeln.Kundenschluessel(auftrag.Kunde);
        var zeichnung = Vorartikelregeln.Zeichnungsschluessel(auftrag.Zeichnungsnummer);
        var hinweise = await FremdeAsync(db, kunde, zeichnung, null, ct);
        var vorhanden = await db.Artikel.Include(a => a.Einheiten).Include(a => a.Indizes).FirstOrDefaultAsync(a => a.KundeSchluessel == kunde && a.ZeichnungSchluessel == zeichnung, ct);
        return vorhanden is null ? await AnlegenAsync(auftrag, hinweise, ct) : await FindenAsync(vorhanden, auftrag, hinweise, ct);
    }

    private async Task<Vorartikelergebnis> AnlegenAsync(Vorartikelauftrag auftrag, List<string> hinweise, CancellationToken ct)
    {
        var vorlage = Artikelvorlagen.Finde(auftrag.Vorlage)!;
        var eingabe = new ArtikelEingabe(null, auftrag.Bezeichnung, vorlage.Art, auftrag.Werkstoff, null, Basiseinheit: vorlage.Basiseinheit, Zeichnungsteil: true,
            Zeichnungsnummer: auftrag.Zeichnungsnummer, Zeichnungsindex: auftrag.Index, Vorlage: vorlage.Kennung, Kunde: auftrag.Kunde, KundenSachnummer: auftrag.KundenSachnummer);
        var (fehler, plan) = await Artikelpruefung.PruefeAsync(db, await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct), eingabe, null, ct, vorartikel: true);
        if (fehler.Count > 0)
        {
            return Abgelehnt(fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        var a = new ArtikelEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = await nummern.NaechsteAsync(plan!.Art, ct),
            Status = nameof(Artikelstatus.Vorartikel),
            AngefragtAm = jetzt,
            ErstelltAm = jetzt,
            Version = 1,
        };
        ArtikelEndpunkte.Uebernehmen(a, plan, jetzt, indexFreigeben: false);
        db.Artikel.Add(a);
        await db.SaveChangesAsync(ct);
        return new(Vorartikelbefund.Angelegt, a.Nummer, a.Indizes.Single().Index, a.Status, hinweise, new Dictionary<string, string>());
    }

    private async Task<Vorartikelergebnis> FindenAsync(ArtikelEintrag a, Vorartikelauftrag auftrag, List<string> hinweise, CancellationToken ct)
    {
        var befund = Vorartikelbefund.Gefunden;
        var jetzt = DateTimeOffset.UtcNow;
        var index = auftrag.Index.Trim();
        var zeile = a.Indizes.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase));
        if (zeile is null)
        {
            zeile = new ArtikelIndexEintrag { Index = index, Status = Indexstatus.InArbeit, Aenderungsgrund = "Anfrage", ErstelltAm = jetzt };
            a.Indizes.Add(zeile);
            befund = Vorartikelbefund.IndexErgaenzt;
        }
        else if (zeile.Status == Indexstatus.Gesperrt)
        {
            hinweise.Add($"Index {zeile.Index} ist gesperrt: {zeile.Sperrgrund}");
        }
        if (a.Status == nameof(Artikelstatus.Archiviert))
        {
            a.Status = nameof(Artikelstatus.Vorartikel);
            befund = Vorartikelbefund.Reaktiviert;
        }
        if (a.Gesperrt)
        {
            hinweise.Add(Artikelpruefung.Unverwendbar(a) ?? $"Artikel {a.Nummer} ist gesperrt.");
        }
        if (!string.Equals(a.Bezeichnung, auftrag.Bezeichnung.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            hinweise.Add($"Der Artikel heißt „{a.Bezeichnung}“; die Bezeichnung bleibt.");
        }
        if (befund != Vorartikelbefund.Gefunden)
        {
            a.GeaendertAm = jetzt;
            Antworten.NaechsteVersion(db, a, a.Version);
            await db.SaveChangesAsync(ct);
        }
        // Wiederholanfrage: zählt für den Archivvorschlag, ist aber keine Änderung am Artikel (keine neue Version, kein Protokoll).
        await db.Artikel.Where(x => x.Id == a.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AngefragtAm, jetzt), ct);
        return new(befund, a.Nummer, zeile.Index, a.Status, hinweise, new Dictionary<string, string>());
    }

    /// <summary>Hinweise auf dieselbe Zeichnungsnummer bei anderen Kunden oder ohne Kunden (kein Treffer der Dublettenprüfung).</summary>
    internal static async Task<List<string>> FremdeAsync(MaterialDbContext db, string? kunde, string? zeichnung, Guid? eigener, CancellationToken ct)
    {
        var id = eigener ?? Guid.Empty;
        var fremde = zeichnung is null
            ? []
            : await db.Artikel.AsNoTracking().Where(a => a.ZeichnungSchluessel == zeichnung && a.Id != id && (a.KundeSchluessel == null || a.KundeSchluessel != kunde))
                .OrderBy(a => a.Nummer).Take(5).Select(a => new { a.Nummer, a.Bezeichnung, a.Kunde }).ToListAsync(ct);
        return [.. fremde.Select(f => $"Gleiche Zeichnungsnummer {(f.Kunde is null ? "ohne Kunden" : $"bei {f.Kunde}")}: Artikel {f.Nummer} {f.Bezeichnung}.")];
    }
}
