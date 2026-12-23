using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Demodaten der Kalkulation: Beispielkalkulationen „Konsole 3 mm“, „Welle Ø40×120 C45“ (mit Detailkalkulation) und
/// „Distanzbuchse“ (Preiseinheit 100, Fremdarbeitsgang je kg, Einmalkosten), „Halter geschweißt“ (Baugruppe mit zwei Unterteilen), die Schemata STANDARD 1 und FGK-PROVISION 1,
/// Schnittwerte als Richtwerte, die Bausteinbibliothek und Richtpreise je Werkstoff. Idempotent: Fehlendes wird ergänzt.
/// </summary>
internal sealed class KalkulationDemodaten(KalkulationDbContext db, INummernkreise nummern, Detailtechnologien technologien) : IDemodaten
{
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await Schemabestand.SicherstellenAsync(db, ct);
        await FgkSchemaAsync(ct);
        await KonsoleAsync(mandant, ct);
        await NeuAnlegenAsync(mandant, Beispielkalkulation.Welle(), ct);
        await NeuAnlegenAsync(mandant, Beispielkalkulation.Distanzbuchse(), ct);
        await HalterAsync(mandant, ct);
        await SchnittwerteAsync(db, mandant, ct);
        await RichtwerteAsync(db, technologien, mandant, ct);
        await BausteineAsync(mandant, ct);
        await RichtpreiseAsync(mandant, ct);
        await FremdleistungenAsync(mandant, ct);
        await FolgenAsync(mandant, ct);
    }

    /// <summary>Fremdleistungen und Folgen nur, solange der Mandant noch keine hat: gelöschte kommen beim nächsten Start nicht wieder.</summary>
    private async Task FremdleistungenAsync(string mandant, CancellationToken ct)
    {
        if (await db.Fremdleistungsarten.IgnoreQueryFilters().AnyAsync(a => a.MandantNummer == mandant, ct))
        {
            return;
        }
        await FremdleistungEndpunkte.UeblicheAsync(db, mandant, ct);
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var p in Beispielkalkulation.Fremdpreise)
        {
            var eintrag = new FremdleistungspreisEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Art = p.Art,
                Lieferant = p.Lieferant,
                Lieferantennummer = p.Nummer,
                Basis = p.Basis,
                MindestpreisEuro = p.Mindest,
                TransportEuro = p.Transport,
                LieferzeitAt = p.Lieferzeit,
                Stand = Materialstamm.Heute(),
                Bemerkung = Beispielkalkulation.Demopreis,
                GeaendertAm = jetzt,
                Version = 1,
            };
            foreach (var s in p.Staffel)
            {
                eintrag.Staffel.Add(new() { AbMenge = s.AbMenge, PreisEuro = s.PreisEuro });
            }
            db.Fremdleistungspreise.Add(eintrag);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task FolgenAsync(string mandant, CancellationToken ct)
    {
        if (await db.Arbeitsgangfolgen.IgnoreQueryFilters().AnyAsync(f => f.MandantNummer == mandant, ct))
        {
            return;
        }
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var f in Beispielkalkulation.Folgen)
        {
            var eintrag = new ArbeitsgangfolgeEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Bezeichnung = f.Bezeichnung!, Verfahren = f.Verfahren, GeaendertAm = jetzt, Version = 1 };
            foreach (var (z, i) in f.Zeilen!.Select((z, i) => (z, i)))
            {
                eintrag.Zeilen.Add(ArbeitsgangfolgezeileEintrag.Aus(z, i + 1));
            }
            db.Arbeitsgangfolgen.Add(eintrag);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Richtpreise nur, solange der Mandant noch keinen hat: gelöschte kommen beim nächsten Start nicht wieder.</summary>
    private async Task RichtpreiseAsync(string mandant, CancellationToken ct)
    {
        if (await db.Richtpreise.IgnoreQueryFilters().AnyAsync(r => r.MandantNummer == mandant, ct))
        {
            return;
        }
        var jetzt = DateTimeOffset.UtcNow;
        db.Richtpreise.AddRange(Beispielkalkulation.Richtpreise.Select(r => new RichtpreisEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = mandant,
            Werkstoff = r.Key,
            PreisEuro = r.Value,
            Stand = Materialstamm.Heute(),
            GeaendertAm = jetzt,
            Version = 1,
        }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Fehlende Richtwerte in die Schnittwerttabelle des Mandanten übernehmen; liefert (angelegt, vorhanden).</summary>
    public static async Task<(int Angelegt, int Vorhanden)> SchnittwerteAsync(KalkulationDbContext db, string mandant, CancellationToken ct)
    {
        var vorhanden = (await db.Schnittwerte.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant)
            .Select(s => new { s.Werkstoffgruppe, s.Bearbeitung, s.Schneidstoff }).ToListAsync(ct))
            .Select(s => (s.Werkstoffgruppe, s.Bearbeitung, s.Schneidstoff)).ToHashSet();
        var jetzt = DateTimeOffset.UtcNow;
        var neu = Schnittwerte.Richtwerte.Where(r => !vorhanden.Contains((r.Werkstoffgruppe, r.Bearbeitung, r.Schneidstoff))).ToList();
        db.Schnittwerte.AddRange(neu.Select(r => SchnittwertEintrag.Aus(r, mandant, jetzt)));
        await db.SaveChangesAsync(ct);
        return (neu.Count, vorhanden.Count);
    }

    /// <summary>Fehlende Richtwerte aller Technologie-Tabellen übernehmen; liefert (angelegt, vorhanden).</summary>
    public static async Task<(int Angelegt, int Vorhanden)> RichtwerteAsync(KalkulationDbContext db, Detailtechnologien technologien, string mandant, CancellationToken ct)
    {
        var vorhanden = (await db.Richtwerte.IgnoreQueryFilters().AsNoTracking().Where(r => r.MandantNummer == mandant).ToListAsync(ct))
            .Select(r => Richtwertbestand.Schluessel(r.ZuDomain())).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var jetzt = DateTimeOffset.UtcNow;
        var neu = Richtwertbestand.Mitgeliefert(technologien.Alle).Where(r => !vorhanden.Contains(Richtwertbestand.Schluessel(r))).ToList();
        db.Richtwerte.AddRange(neu.Select(r => RichtwertEintrag.Aus(r, mandant, jetzt)));
        await db.SaveChangesAsync(ct);
        return (neu.Count, vorhanden.Count);
    }

    private async Task BausteineAsync(string mandant, CancellationToken ct)
    {
        var namen = (await db.Bausteinvorlagen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).Select(b => b.Name).ToListAsync(ct)).ToHashSet();
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var (name, elemente) in Beispielkalkulation.Bausteine().Where(b => !namen.Contains(b.Name)))
        {
            db.Bausteinvorlagen.Add(new BausteinvorlageEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Name = name, Elemente = DetailJson.SchreibeElemente(elemente), GeaendertAm = jetzt, Version = 1 });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Schweißbaugruppe mit ihren Unterteilen.</summary>
    private async Task HalterAsync(string mandant, CancellationToken ct)
    {
        var name = Beispielkalkulation.Halter([]).Bezeichnung;
        if (await db.Kalkulationen.IgnoreQueryFilters().AnyAsync(k => k.MandantNummer == mandant && k.Bezeichnung == name, ct))
        {
            return;
        }
        List<Unterteil> teile = [];
        foreach (var (teil, menge) in Beispielkalkulation.Halterteile)
        {
            await NeuAnlegenAsync(mandant, teil, ct);
            var k = await db.Kalkulationen.IgnoreQueryFilters().AsNoTracking().Where(k => k.MandantNummer == mandant && k.Bezeichnung == teil.Bezeichnung)
                .OrderBy(k => k.Nummer).ThenBy(k => k.Versionsnummer).Select(k => new { k.Id, k.Nummer, k.Versionsnummer, k.Status, k.GeaendertAm }).FirstAsync(ct);
            teile.Add(new(k.Nummer, k.Versionsnummer, menge, k.Status, k.GeaendertAm, Baugruppenregeln.Kopie(teil, Standardschema.Vorlage), Standardschema.Vorlage, k.Id));
        }
        await NeuAnlegenAsync(mandant, Beispielkalkulation.Halter(teile), ct);
    }

    private async Task NeuAnlegenAsync(string mandant, Kalkulationsauftrag beispiel, CancellationToken ct)
    {
        if (await db.Kalkulationen.IgnoreQueryFilters().AnyAsync(k => k.MandantNummer == mandant && k.Bezeichnung == beispiel.Bezeichnung, ct))
        {
            return;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var nummer = checked((int)(await nummern.NaechsteAsync(KalkulationNummernbestand.Kreis, ct)).Laufnummer);
        var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        eintrag.Sichern(beispiel, Standardschema.Vorlage, jetzt, null);
        db.Kalkulationen.Add(eintrag);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Zweites Demoschema „FGK-PROVISION“ (aktiv, nicht Vorgabe), damit der Kalkulator ein abweichendes Schema sieht.</summary>
    private async Task FgkSchemaAsync(CancellationToken ct)
    {
        var vorlage = Beispielkalkulation.FgkProvision();
        if (await db.Schemata.AnyAsync(s => s.Kennung == vorlage.Kennung, ct))
        {
            return;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var eintrag = new SchemaEintrag
        {
            Id = Guid.CreateVersion7(),
            Kennung = vorlage.Kennung,
            SchemaVersion = vorlage.Version,
            Status = Schemastatus.Aktiv,
            GueltigAb = DateOnly.FromDateTime(jetzt.UtcDateTime),
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        eintrag.Uebernehmen(vorlage.Bezeichnung!, vorlage.Zeilen);
        db.Schemata.Add(eintrag);
        await db.SaveChangesAsync(ct);
    }

    private async Task KonsoleAsync(string mandant, CancellationToken ct)
    {
        var beispiel = Beispielkalkulation.Konsole();
        var vorhanden = await db.Kalkulationen.IgnoreQueryFilters().Include(k => k.Arbeitsgaenge)
            .FirstOrDefaultAsync(k => k.MandantNummer == mandant && k.Bezeichnung == beispiel.Bezeichnung, ct);
        if (vorhanden is not null)
        {
            // Demo aus der Zeit vor den Arbeitsplätzen: Verweise auf die Demo-Arbeitsplätze nachtragen.
            foreach (var ag in vorhanden.Arbeitsgaenge.Where(a => a.Arbeitsplatz is null))
            {
                ag.Arbeitsplatz = beispiel.Arbeitsgaenge.FirstOrDefault(b => b.Nummer == ag.Nummer && b.MaschinensatzEuro + b.LohnsatzEuro == ag.MaschinensatzEuro + ag.LohnsatzEuro)?.Arbeitsplatz;
            }
            await db.SaveChangesAsync(ct);
            return;
        }
        await NeuAnlegenAsync(mandant, beispiel, ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Kindzeilen löscht die Datenbank (ON DELETE CASCADE).
        // Positionen gehen mit ihrer Anfrage.
        await db.Anfragen.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Kalkulationen.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schnittwerte.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Richtwerte.IgnoreQueryFilters().Where(r => r.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Bausteinvorlagen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Richtpreise.IgnoreQueryFilters().Where(r => r.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        // Preise gehen mit ihrer Art, Zeilen mit ihrer Folge.
        await db.Fremdleistungsarten.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Arbeitsgangfolgen.IgnoreQueryFilters().Where(f => f.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schemata.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
