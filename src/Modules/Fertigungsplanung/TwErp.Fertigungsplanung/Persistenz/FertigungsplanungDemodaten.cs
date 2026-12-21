using Microsoft.EntityFrameworkCore;
using TwErp.Fertigungsplanung.Demo;
using TwErp.Fertigungsplanung.Contracts;
using TwErp.Kernel.Persistenz;

namespace TwErp.Fertigungsplanung.Persistenz;

/// <summary>Demodaten der Fertigungsplanung: Gruppen, Schichtmodelle, sechs Arbeitsplätze, Feiertage 2026 und 2027.</summary>
internal sealed class FertigungsplanungDemodaten(FertigungsplanungDbContext db) : IDemodaten
{
    /// <summary>Idempotent: fehlende Einträge (nach Nummer bzw. Name) werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var gruppen = await db.Gruppen.IgnoreQueryFilters().Where(g => g.MandantNummer == mandant).ToDictionaryAsync(g => g.Nummer, ct);
        foreach (var (nummer, bezeichnung) in Demostamm.Gruppen.Where(g => !gruppen.ContainsKey(g.Nummer)))
        {
            var g = new ArbeitsplatzgruppeEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, Bezeichnung = bezeichnung, Version = 1 };
            db.Gruppen.Add(g);
            gruppen[nummer] = g;
        }

        var modelle = await db.Schichtmodelle.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ToDictionaryAsync(s => s.Name, ct);
        foreach (var modell in Demostamm.Schichtmodelle.Where(m => !modelle.ContainsKey(m.Name)))
        {
            var s = new SchichtmodellEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Name = modell.Name, Schichten = Schichtumwandlung.ZuDaten(modell), Version = 1 };
            db.Schichtmodelle.Add(s);
            modelle[modell.Name] = s;
        }

        var vorhanden = await db.Arbeitsplaetze.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ToListAsync(ct);
        var plaetze = vorhanden.Select(a => a.Nummer).ToHashSet();
        // Demo aus der Zeit vor den Maschinenparametern: Werte der Demo-Maschinen nachtragen, wenn noch keine gepflegt sind.
        foreach (var a in vorhanden.Where(a => a.DrehzahlMax is null && a.AntriebsleistungKw is null && a.WerkzeugwechselS is null))
        {
            if (Demostamm.Arbeitsplaetze.FirstOrDefault(p => p.Nummer == a.Nummer && p.Bezeichnung == a.Bezeichnung) is { DrehzahlMax: not null } demo)
            {
                a.DrehzahlMax = demo.DrehzahlMax;
                a.AntriebsleistungKw = demo.LeistungKw;
                a.WerkzeugwechselS = demo.WerkzeugwechselS;
            }
        }
        // Demo aus der Zeit vor den Vorgaben: Vorgaben der Demo-Maschinen nachtragen, wenn noch keine gepflegt sind.
        foreach (var a in vorhanden.Where(a => a.VerteilzeitProzent is null && a.GrundruestzeitMin is null && a.RuestzeitJeWerkzeugMin is null
            && a.WerkstueckwechselS is null && a.NebenzeitJeSchnittS is null && a.Kalibrierfaktor is null))
        {
            if (Demostamm.Arbeitsplaetze.FirstOrDefault(p => p.Nummer == a.Nummer && p.Bezeichnung == a.Bezeichnung) is { Vorgaben: { } v })
            {
                Vorgaben(a, v);
            }
        }
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var p in Demostamm.Arbeitsplaetze.Where(p => !plaetze.Contains(p.Nummer)))
        {
            db.Arbeitsplaetze.Add(new ArbeitsplatzEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = p.Nummer,
                Bezeichnung = p.Bezeichnung,
                GruppeId = gruppen[p.Gruppe].Id,
                Kostenstelle = p.Kostenstelle,
                MaschinenstundensatzEuro = p.Maschine,
                LohnstundensatzEuro = p.Lohn,
                Plaetze = p.Plaetze,
                NutzungsgradProzent = p.Nutzungsgrad,
                SchichtmodellId = modelle[p.Schichtmodell].Id,
                DrehzahlMax = p.DrehzahlMax,
                AntriebsleistungKw = p.LeistungKw,
                WerkzeugwechselS = p.WerkzeugwechselS,
                VerteilzeitProzent = p.Vorgaben?.VerteilzeitProzent,
                GrundruestzeitMin = p.Vorgaben?.GrundruestzeitMin,
                RuestzeitJeWerkzeugMin = p.Vorgaben?.RuestzeitJeWerkzeugMin,
                WerkstueckwechselS = p.Vorgaben?.WerkstueckwechselS,
                NebenzeitJeSchnittS = p.Vorgaben?.NebenzeitJeSchnittS,
                Kalibrierfaktor = p.Vorgaben?.Kalibrierfaktor,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        await db.SaveChangesAsync(ct);

        foreach (var jahr in Demostamm.Feiertagsjahre)
        {
            await StammdatenEndpunkte.FeiertageAnlegenAsync(db, jahr, mandant, ct);
        }
    }

    private static void Vorgaben(ArbeitsplatzEintrag a, Zeitvorgaben v)
    {
        a.VerteilzeitProzent = v.VerteilzeitProzent;
        a.GrundruestzeitMin = v.GrundruestzeitMin;
        a.RuestzeitJeWerkzeugMin = v.RuestzeitJeWerkzeugMin;
        a.WerkstueckwechselS = v.WerkstueckwechselS;
        a.NebenzeitJeSchnittS = v.NebenzeitJeSchnittS;
        a.Kalibrierfaktor = v.Kalibrierfaktor;
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Arbeitsplätze zuerst: sie verweisen auf Gruppen und Schichtmodelle (ON DELETE RESTRICT).
        await db.Arbeitsplaetze.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Gruppen.IgnoreQueryFilters().Where(g => g.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schichtmodelle.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Kalendertage.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
