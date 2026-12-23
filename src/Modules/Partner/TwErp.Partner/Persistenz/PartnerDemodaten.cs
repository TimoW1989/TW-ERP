using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Partner.Demo;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Demodaten des Moduls Partner: Bedingungen und acht erfundene Partner (<see cref="Demostamm"/>).</summary>
internal sealed class PartnerDemodaten(PartnerDbContext db, INummernkreise nummern) : IDemodaten
{
    private const string Quelle = "Demodaten";

    /// <summary>Idempotent: fehlende Einträge (nach Nummer bzw. Schlüssel) werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var bedingungen = await db.Bedingungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ToListAsync(ct);
        foreach (var b in Demostamm.Zahlungsbedingungen.Where(b => !bedingungen.Exists(x => x.Art == BedingungEintrag.Zahlung && x.Schluessel == b.Schluessel)))
        {
            db.Bedingungen.Add(new BedingungEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Art = BedingungEintrag.Zahlung,
                Schluessel = b.Schluessel,
                Bezeichnung = b.Bezeichnung,
                TageNetto = b.Netto,
                SkontoProzent = b.Skonto,
                SkontoTage = b.SkontoTage,
                Belegtext = b.Text,
                BelegtextEn = b.TextEn,
                Vorgabe = b.Vorgabe && !bedingungen.Exists(x => x.Art == BedingungEintrag.Zahlung && x.Vorgabe),
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        foreach (var b in Demostamm.Lieferbedingungen.Where(b => !bedingungen.Exists(x => x.Art == BedingungEintrag.Lieferung && x.Schluessel == b.Schluessel)))
        {
            db.Bedingungen.Add(new BedingungEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Art = BedingungEintrag.Lieferung,
                Schluessel = b.Schluessel,
                Bezeichnung = b.Bezeichnung,
                Ort = b.Ort,
                Belegtext = b.Text,
                BelegtextEn = b.TextEn,
                Vorgabe = b.Vorgabe && !bedingungen.Exists(x => x.Art == BedingungEintrag.Lieferung && x.Vorgabe),
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }

        var vorhanden = await db.Partner.IgnoreQueryFilters().Where(p => p.MandantNummer == mandant).Select(p => p.Nummer).ToListAsync(ct);
        foreach (var d in Demostamm.Partner.Where(d => !vorhanden.Contains(d.Nummer)))
        {
            Anlegen(mandant, d, jetzt);
        }
        await db.SaveChangesAsync(ct);
        await nummern.NachziehenAsync(Partnerregeln.Nummernkreis, Demostamm.Partner[^1].Nummer, ct);
    }

    private void Anlegen(string mandant, Demopartner d, DateTimeOffset jetzt)
    {
        var p = new PartnerEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = mandant,
            Nummer = d.Nummer,
            Name = d.Name,
            Kurzname = d.Kurzname,
            Land = d.Land,
            Waehrung = "EUR",
            UstIdNr = d.UstIdNr,
            Debitorennummer = d.Debitorennummer,
            Kreditorennummer = d.Kreditorennummer,
            Bemerkung = d.Bemerkung,
            ErsetztDurch = d.ErsetztDurch,
            Adresszaehler = d.Adressen.Count,
            Personenzaehler = d.Personen.Count,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        PartnerEndpunkte.Schluessel(p);
        foreach (var r in d.Rollen)
        {
            p.Rollen.Add(new RolleEintrag
            {
                PartnerId = p.Id,
                Rolle = r.Rolle.ToString(),
                Status = r.Status.ToString(),
                Zahlungsbedingung = r.Zahlung,
                Lieferbedingung = r.Lieferung,
                Versandart = r.Versandart,
                Regelspediteur = r.Regelspediteur,
                UnsereKundennummer = r.UnsereNummer,
                MindestbestellwertEuro = r.Mindestbestellwert,
                MindestauftragswertEuro = r.Mindestauftragswert,
                RegelLieferzeitTage = r.LieferzeitTage,
                Verfahren = r.Verfahren,
            });
        }
        db.Partner.Add(p);
        foreach (var (a, i) in d.Adressen.Select((a, i) => (a, i + 1)))
        {
            var e = new AdresseEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, PartnerId = p.Id, PartnerNummer = p.Nummer, Nummer = i, Vorgabe = true, ErstelltAm = jetzt, Version = 1 };
            TeilEndpunkte.Uebernehmen(e, new AdresseEingabe(a.Art, a.Bezeichnung, null, a.Strasse, null, a.Plz, a.Ort, a.Land, a.Anlieferzeiten, a.Fahrerhinweis, a.RechnungsEMail), jetzt);
            db.Adressen.Add(e);
            if (i == 1)
            {
                TeilEndpunkte.OrtMerken(p, e);
            }
        }
        foreach (var (k, i) in d.Personen.Select((k, i) => (k, i + 1)))
        {
            var e = new AnsprechpartnerEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, PartnerId = p.Id, PartnerNummer = p.Nummer, Nummer = i, ErstelltAm = jetzt, Version = 1 };
            TeilEndpunkte.Uebernehmen(e, new AnsprechpartnerEingabe(k.Name, [.. PartnerEndpunkte.Liste(k.Aufgaben).Select(Enum.Parse<Kontaktaufgabe>)], k.Telefon, null, k.EMail,
                VorgabeFuer: [.. PartnerEndpunkte.Liste(k.VorgabeFuer).Select(Enum.Parse<Empfangsbeleg>)], Inaktiv: k.Inaktiv), p.Land, jetzt);
            db.Ansprechpartner.Add(e);
        }
        foreach (var s in d.Sperren)
        {
            db.Sperren.Add(new SperreEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                PartnerId = p.Id,
                PartnerNummer = p.Nummer,
                Art = s.Art.ToString(),
                Sperrgrund = s.Grund.ToString(),
                Sperrtext = s.Text,
                GesetztVon = Quelle,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        foreach (var v in d.Vorgaben)
        {
            db.Vorgaben.Add(new VorgabeEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                PartnerId = p.Id,
                PartnerNummer = p.Nummer,
                Art = v.Art.ToString(),
                Wert = v.Wert,
                Zusatz = v.Zusatz,
                Lieferadresse = v.Lieferadresse,
                Artikel = v.Artikel,
                Quelle = v.Quelle,
                GueltigAb = new DateOnly(2026, 1, 1),
                GeaendertVon = Quelle,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
    }

    public async Task ZuruecksetzenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Rollen, Adressen, Ansprechpartner, Sperren und Vorgaben fallen per CASCADE.
        await db.Zuordnungslaeufe.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Importlaeufe.IgnoreQueryFilters().Where(l => l.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Importzuordnungen.IgnoreQueryFilters().Where(i => i.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Partner.IgnoreQueryFilters().Where(p => p.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Bedingungen.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Einstellungen.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
    }
}
