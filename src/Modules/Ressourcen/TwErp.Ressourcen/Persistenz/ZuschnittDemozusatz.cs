using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Persistenz;
using TwErp.Ressourcen.Demo;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>
/// Zwei Plattensägen und eine Hobelmaschine für den Verschnittplan (KA31) im Demomandanten. Ein eigenes Paket, damit die übrigen Demo-Arbeitsplätze und ihre Kapazität bleiben,
/// wie sie sind. Nummern, die es schon gibt, bleiben unverändert.
/// </summary>
internal sealed class ZuschnittDemozusatz(RessourcenDbContext db) : IDemozusatz
{
    public const string Saege = "6101";
    public const string GrosseSaege = "6102";
    public const string Hobel = "6201";
    private const string Gruppe = "PLA";

    public string Kennung => "saege-hobel";

    public string Bezeichnung => "Säge und Hobel";

    public string Beschreibung => "Eine kleine und eine große Plattensäge und eine Hobelmaschine als Beispiel, mit angenommenen Grenzwerten für den Verschnittplan (KA31).";

    public async Task<Demozusatzergebnis> AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zweimal geklickt: Der zweite Lauf wartet und findet dann alles vor.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, Kennung, mandant)}, 0))", ct);
        var jetzt = DateTimeOffset.UtcNow;
        var vorhanden = await db.Arbeitsplaetze.Where(a => a.Nummer == Saege || a.Nummer == GrosseSaege || a.Nummer == Hobel).Select(a => a.Nummer).ToListAsync(ct);
        List<ArbeitsplatzEintrag> neue = [.. Plaetze().Where(p => !vorhanden.Contains(p.Nummer))];
        if (neue.Count > 0)
        {
            var gruppe = await db.Gruppen.FirstOrDefaultAsync(g => g.Nummer == Gruppe, ct);
            if (gruppe is null)
            {
                gruppe = new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = Gruppe, Bezeichnung = "Plattenbearbeitung", Version = 1 };
                db.Gruppen.Add(gruppe);
            }
            var modell = await db.Schichtmodelle.FirstOrDefaultAsync(s => s.Name == Demostamm.EinSchicht, ct);
            if (modell is null)
            {
                modell = new()
                {
                    Id = Guid.CreateVersion7(),
                    MandantNummer = mandant,
                    Name = Demostamm.EinSchicht,
                    Schichten = Schichtumwandlung.ZuDaten(Demostamm.Schichtmodelle.Single(m => m.Name == Demostamm.EinSchicht)),
                    Version = 1,
                };
                db.Schichtmodelle.Add(modell);
            }
            foreach (var p in neue)
            {
                (p.Id, p.MandantNummer, p.GruppeId, p.SchichtmodellId) = (Guid.CreateVersion7(), mandant, gruppe.Id, modell.Id);
                (p.ErstelltAm, p.GeaendertAm, p.Version) = (jetzt, jetzt, 1);
                db.Arbeitsplaetze.Add(p);
            }
            await db.SaveChangesAsync(ct);
        }
        await transaktion.CommitAsync(ct);
        return new(neue.Count, vorhanden.Count, []);
    }

    /// <summary>Alle Werte sind angenommen. Die kleine Säge nimmt beide Lagerformate (2050 × 1020, 3050 × 1250), die große auch ganze Pressplatten.</summary>
    private static ArbeitsplatzEintrag[] Plaetze() =>
    [
        new()
        {
            Nummer = Saege,
            Bezeichnung = "Plattensäge (Beispiel)",
            Kostenstelle = "6100",
            MaschinenstundensatzEuro = 32m,
            LohnstundensatzEuro = 38m,
            Plaetze = 1,
            NutzungsgradProzent = 80m,
            Technologien = "saegen",
            SaegeSchnittlaengeMm = 3_200,
            SaegeSchnitthoeheMm = 120,
            SaegeAnschlagMm = 3_100,
            SaegeTeilMinMm = 30,
            SaegeSchnittstufen = 3,
            SaegePlattenmasseKg = 400,
            SaegeKlemmrandMm = 120,
        },
        new()
        {
            Nummer = GrosseSaege,
            Bezeichnung = "Große Plattensäge (Beispiel)",
            Kostenstelle = "6100",
            MaschinenstundensatzEuro = 45m,
            LohnstundensatzEuro = 38m,
            Plaetze = 1,
            NutzungsgradProzent = 80m,
            Technologien = "saegen",
            SaegeSchnittlaengeMm = 4_300,
            SaegeSchnitthoeheMm = 200,
            SaegeAnschlagMm = 4_300,
            SaegeTeilMinMm = 30,
            SaegeSchnittstufen = 3,
            SaegePlattenmasseKg = 2_500,
            SaegeKlemmrandMm = 150,
        },
        new()
        {
            Nummer = Hobel,
            Bezeichnung = "Hobelmaschine (Beispiel)",
            Kostenstelle = "6200",
            MaschinenstundensatzEuro = 35m,
            LohnstundensatzEuro = 38m,
            Plaetze = 1,
            NutzungsgradProzent = 80m,
            Technologien = "hobeln",
            HobelSpanMm = 1.0m,
        },
    ];
}
