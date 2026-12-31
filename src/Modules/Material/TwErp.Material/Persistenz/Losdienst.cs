using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Nummern;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IChargen"/>: Fertigungslose und Reststücke, die ein anderer Beleg führt.</summary>
internal sealed class Losdienst(MaterialDbContext db, INummernkreise nummern, TimeProvider zeit) : IChargen
{
    private const string Kilogramm = "KG";

    public Task<string> NummerAsync(CancellationToken ct = default) => ChargenEndpunkte.NummerAsync(db, nummern, null, ct);

    public async Task<Chargenlage?> LageAsync(string nummer, CancellationToken ct = default)
    {
        if (await FindeAsync(nummer, ct) is not { } c)
        {
            return null;
        }
        var artikel = await db.Artikel.AsNoTracking().FirstAsync(a => a.Id == c.ArtikelId, ct);
        var werkstoff = artikel.WerkstoffId is { } w ? await db.Werkstoffe.AsNoTracking().Where(x => x.Id == w).Select(x => x.Nummer).FirstOrDefaultAsync(ct) : null;
        var vorfahren = (await Chargenkette.RueckwaertsAsync(db, c.Id, ct)).Chargen.ToList();
        var davon = await db.Chargen.AsNoTracking().Where(x => vorfahren.Contains(x.Id)).OrderBy(x => x.Nummer).Select(x => new { x.Nummer, x.Status }).ToListAsync(ct);
        var kinder = await db.Chargenbezuege.AsNoTracking().Where(b => b.ElternId == c.Id).Join(db.Chargen, b => b.KindId, k => k.Id, (b, k) => new { b.MasseKg, k.Fuehrung }).ToListAsync(ct);
        return new(ChargenAuskunft.Info(c), artikel.Bezeichnung, werkstoff, artikel.Form, c.LaengeMm, c.BreiteMm, c.DickeMm, c.LieferantenCharge, c.Sperrgrund,
            [.. davon.Where(x => x.Status == nameof(Chargenstatus.Gesperrt)).Select(x => x.Nummer)], [.. davon.Select(x => x.Nummer)],
            await new ChargenAuskunft(db).ZeugnisseAsync(c.Nummer, ct), kinder.Where(k => k.Fuehrung is null).Sum(k => k.MasseKg), kinder.Count > 0, c.Fuehrung);
    }

    public async Task<Restbefund> RestPruefenAsync(string charge, decimal? menge, decimal? laenge, decimal? breite, decimal? dicke, CancellationToken ct = default) =>
        await db.Chargen.AsNoTracking().FirstOrDefaultAsync(c => c.Nummer == charge, ct) is { } c
            ? Reststuecke.Pruefe(await QuelleAsync(c, ct), menge, laenge, breite, dicke)
            : new(new Dictionary<string, string> { ["charge"] = $"Die Charge {charge} gibt es nicht." }, 0m, "", 0m, "");

    public async Task<IReadOnlyList<string>> AbgleichenAsync(Losvorgabe vorgabe, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vorgabe);
        db.ChangeTracker.Clear();
        List<string> hindernisse = [];
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var bisher = await db.Chargen.AsNoTracking().Where(c => c.Fuehrung == vorgabe.Fuehrung).Select(c => c.Nummer).ToListAsync(ct);
        string[] beteiligt = [.. bisher.Concat(vorgabe.Reste.SelectMany(r => new[] { r.Nummer, r.Charge })).Concat(vorgabe.Los is { } l ? l.Einsatz.Select(e => e.Charge).Append(l.Nummer) : []).Distinct(StringComparer.Ordinal)];
        await ChargenEndpunkte.SperrenAsync(db, beteiligt, null, ct);
        // Erst nach der Sperre lesen: Was hier steht, ändert bis zum Ende niemand.
        var chargen = await db.Chargen.Include(c => c.Eltern).Where(c => beteiligt.Contains(c.Nummer)).ToDictionaryAsync(c => c.Nummer, StringComparer.Ordinal, ct);
        var jetzt = zeit.GetUtcNow();

        foreach (var weg in chargen.Values.Where(c => c.Fuehrung == vorgabe.Fuehrung && c.Stufe == nameof(Chargenstufe.Reststueck) && vorgabe.Reste.All(r => r.Nummer != c.Nummer)).ToList())
        {
            if (await db.Chargenbezuege.AnyAsync(b => b.ElternId == weg.Id, ct))
            {
                hindernisse.Add($"Reststück {weg.Nummer} ist schon weiterverwendet und bleibt.");
                continue;
            }
            db.Chargen.Remove(weg);
        }
        foreach (var r in vorgabe.Reste)
        {
            if (!chargen.TryGetValue(r.Charge, out var quelle))
            {
                hindernisse.Add($"Die Charge {r.Charge} des Reststücks {r.Nummer} gibt es nicht mehr.");
            }
            else if (!chargen.TryGetValue(r.Nummer, out var da))
            {
                var befund = Reststuecke.Pruefe(await QuelleAsync(quelle, ct), r.Einheit == quelle.Einheit ? r.Menge : null, r.LaengeMm, r.BreiteMm, r.DickeMm);
                if (befund.Fehler.Count > 0)
                {
                    hindernisse.Add($"Reststück {r.Nummer}: {string.Join(" ", befund.Fehler.Values)}");
                    continue;
                }
                db.Chargen.Add(Rest(quelle, r, befund, vorgabe.Fuehrung, jetzt));
            }
            else if (da.Fuehrung != vorgabe.Fuehrung)
            {
                hindernisse.Add($"Die Chargennummer {r.Nummer} ist schon vergeben.");
            }
        }
        await db.SaveChangesAsync(ct);

        if (vorgabe.Los is { } los)
        {
            await LosAsync(los, vorgabe.Fuehrung, chargen, hindernisse, jetzt, ct);
        }
        await transaktion.CommitAsync(ct);
        return hindernisse;
    }

    private async Task LosAsync(Fertigungslos los, string fuehrung, Dictionary<string, ChargeEintrag> chargen, List<string> hindernisse, DateTimeOffset jetzt, CancellationToken ct)
    {
        var artikel = await db.Artikel.AsNoTracking().Include(a => a.Einheiten).FirstOrDefaultAsync(a => a.Nummer == los.Artikel, ct);
        if (artikel is null)
        {
            hindernisse.Add($"Den Artikel {los.Artikel} gibt es nicht; Fertigungslos {los.Nummer} fehlt.");
            return;
        }
        var neu = !chargen.TryGetValue(los.Nummer, out var c);
        if (neu)
        {
            c = new ChargeEintrag
            {
                Id = Guid.CreateVersion7(),
                Nummer = los.Nummer,
                Stufe = nameof(Chargenstufe.Fertigungslos),
                Status = nameof(Chargenstatus.Frei),
                Fuehrung = fuehrung,
                Herkunftsbeleg = fuehrung,
                EntstandenAm = Zeitgrenzen.Zu(jetzt).Heute,
                ErstelltAm = jetzt,
                GeaendertAm = jetzt,
                Version = 1,
            };
        }
        else if (c!.Fuehrung != fuehrung)
        {
            hindernisse.Add($"Die Chargennummer {los.Nummer} ist schon vergeben.");
            return;
        }

        List<(ChargeEintrag Charge, decimal Kg, string? Grund)> einsatz = [];
        foreach (var e in los.Einsatz.Where(e => e.MasseKg > 0m))
        {
            if (!chargen.TryGetValue(e.Charge, out var eltern) || eltern.Id == c.Id)
            {
                hindernisse.Add($"Die eingesetzte Charge {e.Charge} gibt es nicht mehr.");
                continue;
            }
            var andere = await db.Chargenbezuege.Where(b => b.ElternId == eltern.Id && b.KindId != c.Id).SumAsync(b => b.MasseKg, ct);
            var kg = Chargenverwendung.Gerundet(e.MasseKg);
            einsatz.Add((eltern, kg, andere + kg - eltern.MasseKg > Chargenverwendung.RundungKg ? Kurz(e.Grund ?? "Mehr verbraucht als gerechnet.", Chargenverwendung.GrundMaxLaenge) : null));
        }

        var masse = await MasseAsync(artikel, los, einsatz.Sum(e => e.Kg), ct);
        (c.ArtikelId, c.ArtikelNummer, c.ArtikelIndex, c.Menge, c.Einheit) = (artikel.Id, artikel.Nummer, los.Index, los.Menge, ChargenEndpunkte.Kennung(los.Einheit));
        (c.MasseKg, c.MasseHerkunft, c.MasseRechenweg) = (Chargenverwendung.Gerundet(masse.MasseKg), masse.Herkunft, Kurz(masse.Rechenweg, Chargenregeln.RechenwegMaxLaenge));
        c.RezyklatAnteilProzent = Anteil(artikel.Rezyklat, [.. einsatz.Select(e => new Elternanteil(e.Charge.Nummer, Enum.Parse<Chargenstufe>(e.Charge.Stufe), e.Kg, e.Charge.RezyklatAnteilProzent))]);
        var bezugGeaendert = false;
        foreach (var weg in c.Eltern.Where(b => einsatz.All(e => e.Charge.Id != b.ElternId)).ToList())
        {
            c.Eltern.Remove(weg);
            bezugGeaendert = true;
        }
        foreach (var (eltern, kg, grund) in einsatz)
        {
            var b = c.Eltern.FirstOrDefault(x => x.ElternId == eltern.Id);
            if (b is null)
            {
                c.Eltern.Add(b = new ChargenbezugEintrag { ElternId = eltern.Id, ElternNummer = eltern.Nummer, Art = nameof(Bezugsart.Einsatz), Einheit = Kilogramm });
            }
            bezugGeaendert |= (b.MasseKg, b.Ueberbuchungsgrund) != (kg, grund);
            (b.Menge, b.MasseKg, b.Ueberbuchungsgrund) = (kg, kg, grund);
        }
        if (neu)
        {
            db.Chargen.Add(c);
        }
        else if (bezugGeaendert || db.Entry(c).State == EntityState.Modified)
        {
            c.GeaendertAm = jetzt;
            Antworten.NaechsteVersion(db, c, c.Version);
        }
        await db.SaveChangesAsync(ct);
        if (!neu)
        {
            await NachfahrenAsync(c.Id, jetzt, ct);
        }
    }

    /// <summary>Der Anteil eines Loses kann sich ändern, wenn schon etwas daraus entstanden ist: Die Folgechargen rechnen mit.</summary>
    private async Task NachfahrenAsync(Guid start, DateTimeOffset jetzt, CancellationToken ct)
    {
        Queue<(Guid Id, int Ebene)> offen = new([(start, 0)]);
        while (offen.TryDequeue(out var stelle))
        {
            if (stelle.Ebene >= Genealogie.MaxTiefe)
            {
                continue;
            }
            var kinder = await db.Chargen.Include(c => c.Eltern).Where(c => c.Eltern.Any(b => b.ElternId == stelle.Id)).OrderBy(c => c.Id).ToListAsync(ct);
            foreach (var kind in kinder)
            {
                var ids = kind.Eltern.Select(b => b.ElternId).ToList();
                var eltern = await db.Chargen.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
                var artikel = await db.Artikel.AsNoTracking().Where(a => a.Id == kind.ArtikelId).Select(a => a.Rezyklat).FirstAsync(ct);
                var anteil = Anteil(artikel, [.. kind.Eltern.Select(b => new Elternanteil(b.ElternNummer, Enum.Parse<Chargenstufe>(eltern[b.ElternId].Stufe), b.MasseKg, eltern[b.ElternId].RezyklatAnteilProzent))], Enum.Parse<Chargenstufe>(kind.Stufe));
                if (anteil == kind.RezyklatAnteilProzent)
                {
                    continue;
                }
                kind.RezyklatAnteilProzent = anteil;
                kind.GeaendertAm = jetzt;
                Antworten.NaechsteVersion(db, kind, kind.Version);
                await db.SaveChangesAsync(ct);
                offen.Enqueue((kind.Id, stelle.Ebene + 1));
            }
        }
    }

    /// <summary>
    /// Anteil aus dem, was wirklich eingesetzt ist. Ein Neuware-Artikel dürfte kein Regenerat annehmen (die Fertigung weist es beim Scannen ab); steckt es trotzdem drin, zählt die Wahrheit und nicht die Regel.
    /// </summary>
    private static decimal Anteil(string artikel, IReadOnlyList<Elternanteil> eltern, Chargenstufe stufe = Chargenstufe.Fertigungslos)
    {
        var weg = Rezyklatrechnung.Rechne(stufe, Enum.Parse<Rezyklatart>(artikel), eltern, null);
        return Math.Round((weg.Ok ? weg : Rezyklatrechnung.Rechne(stufe, Rezyklatart.Rezyklat, eltern, null)).Wert.AnteilProzent, 10, MidpointRounding.AwayFromZero);
    }

    private async Task<Chargenmasse> MasseAsync(ArtikelEintrag artikel, Fertigungslos los, decimal einsatzKg, CancellationToken ct)
    {
        if (los.Menge <= 0m)
        {
            return new(0m, "Berechnet", "Noch keine gute Menge gemeldet.");
        }
        var kg = Chargenmassen.Rechne(Enum.Parse<Halbzeugform>(artikel.Form), Artikelpruefung.Rechenmasse(artikel), await DichteAsync(artikel, ct), ArtikelEndpunkte.Umrechnung(artikel),
            new(los.Menge, ChargenEndpunkte.Kennung(los.Einheit)), null, null, null, null);
        return kg.Ok ? kg.Wert
            : los.MasseKg is { } m ? new(m, "Eingegeben", "Gewicht aus dem Fertigungsauftrag; der Artikel kennt keines.")
            : new(einsatzKg, "Eingegeben", "Gewicht des eingesetzten Materials; der Artikel kennt keines.");
    }

    private static ChargeEintrag Rest(ChargeEintrag quelle, Reststueck r, Restbefund befund, string fuehrung, DateTimeOffset jetzt)
    {
        var c = new ChargeEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = r.Nummer,
            ArtikelId = quelle.ArtikelId,
            ArtikelNummer = quelle.ArtikelNummer,
            ArtikelIndex = quelle.ArtikelIndex,
            Stufe = nameof(Chargenstufe.Reststueck),
            Menge = befund.Menge,
            Einheit = befund.Einheit,
            LaengeMm = r.LaengeMm,
            BreiteMm = r.BreiteMm,
            DickeMm = r.DickeMm,
            MasseKg = befund.MasseKg,
            MasseHerkunft = "Berechnet",
            MasseRechenweg = Kurz($"Rest aus Charge {quelle.Nummer}{(befund.Text.Length > 0 ? $", {befund.Text}" : "")} = {Chargentexte.Z(befund.MasseKg)} kg", Chargenregeln.RechenwegMaxLaenge),
            RezyklatAnteilProzent = quelle.RezyklatAnteilProzent,
            EntstandenAm = Zeitgrenzen.Zu(jetzt).Heute,
            HaltbarBis = quelle.HaltbarBis,
            Lieferant = quelle.Lieferant,
            LieferantenCharge = quelle.LieferantenCharge,
            Schmelze = quelle.Schmelze,
            Status = nameof(Chargenstatus.Frei),
            Herkunftsbeleg = fuehrung,
            Fuehrung = fuehrung,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        c.Eltern.Add(new ChargenbezugEintrag { ElternId = quelle.Id, ElternNummer = quelle.Nummer, Art = nameof(Bezugsart.Teilung), Menge = befund.MasseKg, Einheit = Kilogramm, MasseKg = befund.MasseKg });
        return c;
    }

    private async Task<Restquelle> QuelleAsync(ChargeEintrag c, CancellationToken ct)
    {
        var a = await db.Artikel.AsNoTracking().Include(x => x.Einheiten).FirstAsync(x => x.Id == c.ArtikelId, ct);
        return new(Enum.Parse<Halbzeugform>(a.Form), Artikelpruefung.Rechenmasse(a), await DichteAsync(a, ct), ArtikelEndpunkte.Umrechnung(a), new(c.Menge, c.Einheit), c.MasseKg, c.LaengeMm, c.BreiteMm, c.DickeMm);
    }

    private async Task<decimal> DichteAsync(ArtikelEintrag a, CancellationToken ct) =>
        a.DichteGcm3 ?? (a.WerkstoffId is { } id ? await db.Werkstoffe.AsNoTracking().Where(w => w.Id == id).Select(w => w.DichteGcm3).FirstOrDefaultAsync(ct) : 0m);

    /// <summary>Ein Scanner liefert Großbuchstaben; von Hand vergebene Nummern können kleine haben. Gleich nur bis auf die Schreibweise heißt: eindeutig oder gar nicht.</summary>
    private async Task<ChargeEintrag?> FindeAsync(string nummer, CancellationToken ct)
    {
        var n = nummer.Trim();
        if (n.Length is 0 or > Chargenregeln.NummerMaxLaenge)
        {
            return null;
        }
        if (await db.Chargen.AsNoTracking().FirstOrDefaultAsync(c => c.Nummer == n, ct) is { } genau)
        {
            return genau;
        }
        var muster = n.Replace("\\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);
        var aehnlich = await db.Chargen.AsNoTracking().Where(c => EF.Functions.ILike(c.Nummer, muster, @"\")).Take(2).ToListAsync(ct);
        return aehnlich.Count == 1 ? aehnlich[0] : null;
    }

    private static string Kurz(string text, int laenge) => text.Length > laenge ? text[..laenge] : text;
}
