using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Demo;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Demodaten Material: Werkstoffe und Artikel (idempotent nach Nummer), Umrechnung nach denselben Regeln wie beim Sichern.</summary>
internal sealed class MaterialDemodaten(MaterialDbContext db) : IDemodaten
{
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var werkstoffe = await db.Werkstoffe.IgnoreQueryFilters().Where(w => w.MandantNummer == mandant).ToDictionaryAsync(w => w.Nummer, ct);
        foreach (var e in Demostamm.Werkstoffe.Where(w => !werkstoffe.ContainsKey(w.Nummer!)))
        {
            var w = new WerkstoffEintrag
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
            db.Werkstoffe.Add(w);
            werkstoffe[w.Nummer] = w;
        }

        var artikel = await db.Artikel.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).Select(a => a.Nummer).ToListAsync(ct);
        var eigene = Mengeneinheiten.Demo.Select(d => d.Kennung).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Demostamm.Artikel.Where(a => !artikel.Contains(a.Nummer!)))
        {
            var w = e.Werkstoff is { } nr ? werkstoffe[nr] : null;
            var (fehler, ergebnis) = Artikelregeln.Pruefe(
                new Artikelwerte(e.Nummer, e.Bezeichnung, e.Art, e.Form, new Masse(e.Mass1, e.Mass2, e.Mass3, e.Laenge, e.Breite), e.DichteGcm3, w?.DichteGcm3,
                    e.Basiseinheit, e.Lagereinheit, e.Einkaufseinheit, e.Verkaufseinheit,
                    [.. (e.Einheiten ?? []).Select(b => new TwErp.Kernel.Mengen.Bruecke(b.Einheit!, b.Zaehler, b.Nenner))], e.Farbe, e.Sorte, e.Zeichnungsteil, e.Zeichnungsnummer, e.Zeichnungsindex),
                eigene.Contains);
            if (fehler.Count > 0)
            {
                throw new InvalidOperationException($"Demo-Artikel {e.Nummer}: {string.Join(" ", fehler.Values)}");
            }
            var a = new ArtikelEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = e.Nummer!, ErstelltAm = jetzt, Version = 1 };
            ArtikelEndpunkte.Uebernehmen(a, e, w, ergebnis!, jetzt);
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
            db.Artikel.Add(a);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Artikel zuerst: sie verweisen auf Werkstoffe (ON DELETE RESTRICT); Einheiten fallen per CASCADE.
        await db.Artikel.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Werkstoffe.IgnoreQueryFilters().Where(w => w.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
