using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Preise.Contracts;
using TwErp.Preise.Demo;
using TwErp.Preise.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Preise.Persistenz;

/// <summary>Demodaten des Moduls Preise (<see cref="Demostamm"/>).</summary>
internal sealed class PreiseDemodaten(PreiseDbContext db, INummernkreise nummern, IEnumerable<IEinsatzpreisVorlaeufer> vorlaeufer, IAufgabenanstoss? aufgaben = null) : IDemodaten
{
    private const string Quelle = "Demodaten";

    /// <summary>Idempotent: fehlende Listen und Regeln werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var vorhanden = await db.Preislisten.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).Select(l => l.Nummer).Distinct().ToListAsync(ct);
        foreach (var d in Demostamm.Listen.Where(d => !vorhanden.Contains(d.Nummer)))
        {
            var l = new PreislisteEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = d.Nummer,
                Versionsnummer = 1,
                Bezeichnung = d.Bezeichnung,
                Kunde = d.Kunde,
                Kundenname = d.Kundenname,
                Waehrung = "EUR",
                GueltigAb = d.GueltigAb,
                GueltigBis = d.GueltigBis,
                Status = Listenstatus.Freigegeben,
                Bemerkung = Demostamm.Bemerkung,
                ErstelltVon = Quelle,
                GeaendertVon = Quelle,
                FreigegebenVon = Quelle,
                FreigegebenAm = jetzt,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            };
            foreach (var zeile in d.Zeilen)
            {
                var z = new PreiszeileEintrag { Id = Guid.CreateVersion7(), ListeId = l.Id };
                z.Uebernehmen(zeile, null);
                l.Zeilen.Add(z);
            }
            db.Preislisten.Add(l);
        }
        var schluessel = await db.Regeln.IgnoreQueryFilters().Where(r => r.MandantNummer == mandant).Select(r => r.Schluessel).ToListAsync(ct);
        foreach (var (regel, kundenname) in Demostamm.Regeln.Where(d => !schluessel.Contains(Zuschlagsregeln.Schluessel(d.Regel))))
        {
            var r = new RegelEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
            r.Uebernehmen(regel, kundenname, Demostamm.Bemerkung);
            db.Regeln.Add(r);
        }
        var (nummer, name, v) = Demostamm.Vereinbart;
        if (!await db.Vereinbarungen.IgnoreQueryFilters().AnyAsync(x => x.MandantNummer == mandant && x.Nummer == nummer, ct))
        {
            db.Vereinbarungen.Add(new()
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = nummer,
                Kunde = v.Kunde!,
                Kundenname = name,
                Artikel = v.Artikel!,
                Waehrung = v.Waehrung,
                Basis = v.Einheit,
                Preismenge = v.Preismenge,
                Staffel = VereinbarungEintrag.AlsJson(v.Staffel),
                GueltigAb = v.GueltigAb!.Value,
                GueltigBis = v.GueltigBis,
                Beleg = $"{v.Belegart} {v.Belegnummer}",
                Bemerkung = v.Bemerkung,
                ErstelltVon = Quelle,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Listenregeln.Nummernkreis, Demostamm.Listen[^1].Nummer, ct);
        await nummern.NachziehenAsync(Vereinbarungsregeln.Nummernkreis, nummer, ct);
        if (await new EinsatzpreisAuskunft(db, vorlaeufer).FuehrtAsync(ct))
        {
            await EinsatzpreiseAsync(mandant, ct);
        }
    }

    /// <summary>Nur, solange der Mandant noch keinen hat: Gelöschte kommen beim nächsten Start nicht wieder. Gelten noch Altwerte, zeigt der Mandant die Übernahme.</summary>
    private async Task EinsatzpreiseAsync(string mandant, CancellationToken ct)
    {
        if (await db.Einsatzpreise.IgnoreQueryFilters().AnyAsync(z => z.MandantNummer == mandant, ct))
        {
            return;
        }
        foreach (var zeile in Demostamm.Einsatzpreise(ListenEndpunkte.Heute()))
        {
            var z = EinsatzpreisEintrag.Aus(zeile, Demostamm.Bemerkung, Quelle);
            z.MandantNummer = mandant;
            db.Einsatzpreise.Add(z);
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zeilen fallen per CASCADE.
        await db.Preislisten.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Sammellaeufe.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Vereinbarungen.IgnoreQueryFilters().Where(v => v.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einlesezuordnungen.IgnoreQueryFilters().Where(z => z.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Regeln.IgnoreQueryFilters().Where(r => r.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einsatzpreise.IgnoreQueryFilters().Where(z => z.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einsatzuebernahmen.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        // Auch wenn die Kalkulation ihre Altwerte erst nach diesem Modul löscht.
        await EinsatzpreiseAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        aufgaben?.Anstossen(mandant, Preisblattaufgaben.Definition.Kennung, null);
    }
}
