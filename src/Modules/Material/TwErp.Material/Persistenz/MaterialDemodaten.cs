using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Demo;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Demodaten Material: Werkstoffe und Artikel (idempotent nach Nummer), Umrechnung nach denselben Regeln wie beim Sichern.</summary>
internal sealed partial class MaterialDemodaten(MaterialDbContext db, IZaehleinheiten zaehleinheiten, INummernkreise nummern, ILogger<MaterialDemodaten> log) : IDemodaten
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
                    [.. (e.Einheiten ?? []).Select(b => new TwErp.Kernel.Mengen.Bruecke(b.Einheit!, b.Zaehler, b.Nenner))], e.Farbe, e.Sorte, e.Zeichnungsteil, e.Zeichnungsnummer, e.Zeichnungsindex, e.Rezyklat ?? Rezyklatart.Neuware),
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
        await ChargenAsync(mandant, ct);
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
        await db.Werkstoffe.IgnoreQueryFilters().Where(w => w.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
