using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Demo;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>
/// Ergänzt im Demomandanten drei Plattenpressen mit je einer Pressform und Presszeiten. Alle Werte sind Beispiele und so gekennzeichnet.
/// Vorhandenes bleibt, wie es ist, und wird nur gezählt.
/// </summary>
internal sealed class PressenDemozusatz(RessourcenDbContext db, INummernkreise nummern, IWerkstoffAuskunft? werkstoffe = null) : IDemozusatz
{
    public string Kennung => "pressen";

    public string Bezeichnung => "Pressen";

    public string Beschreibung => "Drei Plattenpressen (12 × 2, 6 × 2 und 4 × 2 m) mit je einer Pressform und Presszeiten für PE 1000. Zeiten, Etagen, Dickenbereiche und Sätze sind frei erfundene Beispiele.";

    public async Task<Demozusatzergebnis> AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await PresszeitEndpunkte.SperreAsync(db, ct);
        var (jetzt, angelegt, vorhanden, hinweise) = (DateTimeOffset.UtcNow, 0, 0, new List<string>());

        var gruppe = await db.Gruppen.FirstOrDefaultAsync(g => g.Nummer == Demopressen.Gruppe, ct);
        if (gruppe is null)
        {
            gruppe = new() { Id = Guid.CreateVersion7(), Nummer = Demopressen.Gruppe, Bezeichnung = "Pressen", Technologie = Pressenstamm.Technologiekennung, Version = 1 };
            db.Gruppen.Add(gruppe);
        }
        var modell = await db.Schichtmodelle.FirstOrDefaultAsync(s => s.Name == Demostamm.ZweiSchicht, ct);
        if (modell is null)
        {
            modell = new() { Id = Guid.CreateVersion7(), Name = Demostamm.ZweiSchicht, Schichten = Schichtumwandlung.ZuDaten(Demostamm.Schichtmodelle.First(m => m.Name == Demostamm.ZweiSchicht)), Version = 1 };
            db.Schichtmodelle.Add(modell);
        }

        foreach (var p in Demopressen.Pressen)
        {
            if (await db.Arbeitsplaetze.FirstOrDefaultAsync(a => a.Nummer == p.Nummer, ct) is { } da)
            {
                vorhanden++;
                if (da.Bezeichnung != p.Bezeichnung)
                {
                    hinweise.Add($"Die Nummer {p.Nummer} trägt schon „{da.Bezeichnung}“; die Beispielpresse {p.Kurz} fehlt.");
                }
                continue;
            }
            db.Arbeitsplaetze.Add(new ArbeitsplatzEintrag
            {
                Id = Guid.CreateVersion7(),
                Nummer = p.Nummer,
                Bezeichnung = p.Bezeichnung,
                GruppeId = gruppe.Id,
                Kostenstelle = "5000",
                MaschinenstundensatzEuro = 100m,
                LohnstundensatzEuro = 40m,
                Plaetze = 1,
                NutzungsgradProzent = 85m,
                SchichtmodellId = modell.Id,
                Technologien = Pressenstamm.Technologiekennung,
                PressEtagen = p.Etagen,
                PressDickeVonMm = p.DickeVonMm,
                PressDickeBisMm = p.DickeBisMm,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
            angelegt++;
        }
        await db.SaveChangesAsync(ct);

        var pressen = (await Pressenstamm.PressenAsync(db, ct)).Where(p => Demopressen.Pressen.Any(d => d.Nummer == p.Nummer && d.Bezeichnung == p.Bezeichnung)).Select(p => p.Nummer).ToHashSet();
        foreach (var p in Demopressen.Pressen.Where(p => pressen.Contains(p.Nummer)))
        {
            if (await db.Betriebsmittel.AnyAsync(b => b.Bezeichnung == p.Form, ct))
            {
                vorhanden++;
                continue;
            }
            db.AlleBetriebsmittel.Add(new BetriebsmittelEintrag
            {
                Id = Guid.CreateVersion7(),
                Nummer = await BetriebsmittelEndpunkte.NummerAsync(db, nummern, null, ct),
                Bezeichnung = p.Form,
                Art = nameof(Betriebsmittelart.Pressform),
                Status = nameof(Betriebsmittelstatus.Verfuegbar),
                Eigentum = nameof(Eigentum.Eigen),
                ArbeitsplatzNummer = p.Nummer,
                FormatLaengeMm = p.LaengeMm,
                FormatBreiteMm = p.BreiteMm,
                Bemerkung = Demopressen.Kennzeichen,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
            await db.SaveChangesAsync(ct);
            angelegt++;
        }

        if (werkstoffe is not null && (await werkstoffe.LesenAsync([Demopressen.Werkstoff], ct)).Count == 0)
        {
            hinweise.Add($"Den Werkstoff {Demopressen.Werkstoff} gibt es nicht; ohne ihn fehlen die Beispielzeiten.");
        }
        // Eigene Zeiten des Benutzers gehen vor: Beispiele kommen nur, wenn zu dem Werkstoff noch gar nichts gepflegt ist.
        else if (await db.Presszeiten.CountAsync(z => z.Werkstoff == Demopressen.Werkstoff, ct) is > 0)
        {
            vorhanden += Demopressen.Zeiten.Count;
        }
        else
        {
            foreach (var z in Demopressen.Zeiten.Where(z => z.Presse is null || pressen.Contains(z.Presse)))
            {
                db.Presszeiten.Add(new PresszeitEintrag
                {
                    Id = Guid.CreateVersion7(),
                    Werkstoff = Demopressen.Werkstoff,
                    Presse = z.Presse,
                    DickeVonMm = z.DickeVonMm,
                    DickeBisMm = z.DickeBisMm,
                    VorbereitungMin = z.VorbereitungMin,
                    HeizenMin = z.HeizenMin,
                    HaltenMin = z.HaltenMin,
                    KuehlenMin = z.KuehlenMin,
                    EntnahmeMin = z.EntnahmeMin,
                    Bemerkung = z.Bemerkung,
                    ErstelltAm = jetzt,
                    GeaendertAm = jetzt,
                    Version = 1,
                });
                angelegt++;
            }
            await db.SaveChangesAsync(ct);
        }
        await transaktion.CommitAsync(ct);
        return new(angelegt, vorhanden, hinweise);
    }
}
