using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Demo;
using TwErp.Ressourcen.Contracts;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Vorgang.Contracts;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>
/// Demodaten des Moduls Ressourcen: Gruppen, Schichtmodelle, sechs Arbeitsplätze mit Energiebedarf, Feiertage 2026 und 2027,
/// Energiepreise und neun Betriebsmittel (eine Form im Kundeneigentum, ein überfälliges Prüfmittel).
/// </summary>
internal sealed class RessourcenDemodaten(RessourcenDbContext db, INummernkreise nummern, IAufgabenanstoss? aufgaben = null) : IDemodaten
{
    /// <summary>Idempotent: fehlende Einträge (nach Nummer bzw. Name) werden angelegt, Vorhandenes bleibt.</summary>
    public async Task AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        var gruppen = await db.Gruppen.IgnoreQueryFilters().Where(g => g.MandantNummer == mandant).ToDictionaryAsync(g => g.Nummer, ct);
        foreach (var (nummer, bezeichnung, technologie) in Demostamm.Gruppen.Where(g => !gruppen.ContainsKey(g.Nummer)))
        {
            var g = new ArbeitsplatzgruppeEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, Nummer = nummer, Bezeichnung = bezeichnung, Technologie = technologie, Version = 1 };
            db.Gruppen.Add(g);
            gruppen[nummer] = g;
        }
        // Demo aus der Zeit vor den Technologien: Vorgabe der Demo-Gruppen nachtragen, wenn noch keine gepflegt ist.
        foreach (var (nummer, bezeichnung, technologie) in Demostamm.Gruppen)
        {
            if (gruppen[nummer] is { Technologie: null } g && g.Bezeichnung == bezeichnung)
            {
                g.Technologie = technologie;
            }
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
        // Demo aus der Zeit vor dem Arbeitsraum: Werte der Demo-Maschinen nachtragen, wenn noch keine gepflegt sind.
        foreach (var a in vorhanden.Where(a => (a.VorschubMaxMmMin ?? a.VerfahrwegXMm ?? a.VerfahrwegYMm ?? a.VerfahrwegZMm ?? a.VakuumLaengeMm ?? a.VakuumBreiteMm) is null))
        {
            if (Demostamm.Arbeitsplaetze.FirstOrDefault(p => p.Nummer == a.Nummer && p.Bezeichnung == a.Bezeichnung) is { Arbeitsraum: { } raum })
            {
                Arbeitsraum(a, raum);
            }
        }
        // Demo aus der Zeit vor den Technologien: eigene Technologien der Demo-Maschinen nachtragen, wenn keine gepflegt sind.
        foreach (var a in vorhanden.Where(a => a.Technologien is null))
        {
            a.Technologien = Demostamm.Arbeitsplaetze.FirstOrDefault(p => p.Nummer == a.Nummer && p.Bezeichnung == a.Bezeichnung)?.Technologien;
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
        // Demo aus der Zeit vor der Kostenart Energie: Energiebedarf der Demo-Maschinen nachtragen, wenn keiner gepflegt ist.
        foreach (var a in vorhanden.Where(a => a.Energiebedarf is not { Count: > 0 }))
        {
            if (Demostamm.Arbeitsplaetze.Any(p => p.Nummer == a.Nummer && p.Bezeichnung == a.Bezeichnung))
            {
                a.Energiebedarf = Energie(a.Nummer);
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
                Technologien = p.Technologien,
                VorschubMaxMmMin = p.Arbeitsraum?.VorschubMaxMmMin,
                VerfahrwegXMm = p.Arbeitsraum?.VerfahrwegXMm,
                VerfahrwegYMm = p.Arbeitsraum?.VerfahrwegYMm,
                VerfahrwegZMm = p.Arbeitsraum?.VerfahrwegZMm,
                VakuumLaengeMm = p.Arbeitsraum?.VakuumLaengeMm,
                VakuumBreiteMm = p.Arbeitsraum?.VakuumBreiteMm,
                Energiebedarf = Energie(p.Nummer),
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        var preise = await db.Energiepreise.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).Select(e => new { e.Energieart, e.GueltigAb }).ToListAsync(ct);
        foreach (var p in Demostamm.Energiepreise.Where(p => !preise.Any(v => v.Energieart == p.Art.ToString() && v.GueltigAb == p.GueltigAb)))
        {
            db.Energiepreise.Add(new EnergiepreisEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Energieart = p.Art.ToString(),
                GueltigAb = p.GueltigAb,
                EnergiepreisEuro = p.Preis.Betrag,
                Preismenge = p.Preis.Preismenge,
                Preiseinheit = p.Preis.Einheit,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
        }
        await db.SaveChangesAsync(ct);

        await BetriebsmittelAnlegenAsync(mandant, jetzt, ct);

        foreach (var jahr in Demostamm.Feiertagsjahre)
        {
            await StammdatenEndpunkte.FeiertageAnlegenAsync(db, jahr, mandant, ct);
        }
    }

    private static List<EnergiebedarfDaten> Energie(string arbeitsplatz) =>
        Demostamm.Energie.TryGetValue(arbeitsplatz, out var bedarf)
            ? [.. bedarf.Select(b => new EnergiebedarfDaten
            {
                Energieart = b.Art.ToString(),
                Einheit = b.Anschlussleistung.Einheit,
                Anschlussleistung = b.Anschlussleistung.Wert,
                LeistungBetrieb = b.LeistungBetrieb?.Wert,
                LeistungBereitschaft = b.LeistungBereitschaft?.Wert,
            })]
            : [];

    /// <summary>Fehlende Demo-Betriebsmittel (nach Bezeichnung) mit Nummern aus dem Kreis; der Mandant kommt aus dem Kontext.</summary>
    private async Task BetriebsmittelAnlegenAsync(string mandant, DateTimeOffset jetzt, CancellationToken ct)
    {
        var vorhanden = await db.Betriebsmittel.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).Select(b => b.Bezeichnung).ToListAsync(ct);
        var heute = DateOnly.FromDateTime(DateTime.Now);
        foreach (var m in Demostamm.Betriebsmittel.Where(m => !vorhanden.Contains(m.Bezeichnung)))
        {
            db.Betriebsmittel.Add(new BetriebsmittelEintrag
            {
                Id = Guid.CreateVersion7(),
                MandantNummer = mandant,
                Nummer = await BetriebsmittelEndpunkte.NummerAsync(db, nummern, null, ct),
                Bezeichnung = m.Bezeichnung,
                Art = m.Art.ToString(),
                Status = nameof(Betriebsmittelstatus.Verfuegbar),
                Eigentum = m.Kunde is null ? nameof(Eigentum.Eigen) : nameof(Eigentum.Kunde),
                Kunde = m.Kunde,
                Kundenkennzeichnung = m.Kundenkennzeichnung,
                ArbeitsplatzNummer = m.Arbeitsplatz,
                Standort = m.Standort,
                FaelligAm = m.FristTage is { } t ? heute.AddDays(t) : null,
                StandmengeWert = m.Standmenge?.Wert,
                StandmengeEinheit = m.Standmenge?.Einheit,
                AnschaffungswertEuro = m.Anschaffungswert,
                Bemerkung = m.Bemerkung,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            });
            await db.SaveChangesAsync(ct);
        }
    }

    private static void Arbeitsraum(ArbeitsplatzEintrag a, Arbeitsraumdaten raum)
    {
        a.VorschubMaxMmMin = raum.VorschubMaxMmMin;
        a.VerfahrwegXMm = raum.VerfahrwegXMm;
        a.VerfahrwegYMm = raum.VerfahrwegYMm;
        a.VerfahrwegZMm = raum.VerfahrwegZMm;
        a.VakuumLaengeMm = raum.VakuumLaengeMm;
        a.VakuumBreiteMm = raum.VakuumBreiteMm;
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
        await db.Betriebsmittel.IgnoreQueryFilters().Where(b => b.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Energiepreise.IgnoreQueryFilters().Where(e => e.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Presszeiten.IgnoreQueryFilters().Where(z => z.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        // Arbeitsplätze zuerst: sie verweisen auf Gruppen und Schichtmodelle (ON DELETE RESTRICT).
        await db.Arbeitsplaetze.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Gruppen.IgnoreQueryFilters().Where(g => g.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Schichtmodelle.IgnoreQueryFilters().Where(s => s.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        await db.Kalendertage.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant).ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await AnlegenAsync(mandant, ct);
        await transaktion.CommitAsync(ct);
        aufgaben?.Anstossen(mandant, Pruefaufgaben.Definition.Kennung, null);
    }
}
