using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Objekte;
using TwErp.Material.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>
/// Halte, die aus dem Modul Material kommen: gesperrte Charge, gesperrter Zeichnungsindex und Regenerat, wo nur Neuware erlaubt ist. Sie folgen immer dem Zustand dort, nie einem einzelnen Ereignis; aufheben kann sie nur, wer die Sperre löst.
/// </summary>
internal sealed class Sperrabgleich(FertigungDbContext db, Fertigungsdienst dienst, IServiceProvider dienste)
{
    public const string Modul = "material";
    public const string Charge = "Charge";
    public const string Artikelindex = "Artikelindex";
    public const string Regenerat = "Regenerat";

    /// <summary>Halte, die ein Auftrag haben soll; je Auslöser einer.</summary>
    internal sealed record Haltsoll(string Objektart, string Schluessel, string Grund);

    /// <summary>Warum eine Charge nicht verwendet werden darf; null = frei.</summary>
    public static string? Sperrtext(Chargenlage lage) =>
        lage.Charge.Status == "Gesperrt" ? $"Charge {lage.Charge.Nummer} ist gesperrt{(Fertigungsregeln.Leer(lage.Sperrgrund) is { } g ? $": {g}" : ".")}"
        : lage.GesperrteVorfahren.Count > 0 ? $"Charge {lage.GesperrteVorfahren[0]} ist gesperrt; {lage.Charge.Nummer} ist daraus entstanden." : null;

    public static string Regenerattext(ChargeInfo c) =>
        $"Charge {c.Nummer} enthält {Chargenverfolgung.Zahl(Math.Max(0.1m, Math.Round(c.RezyklatAnteilProzent, 1, MidpointRounding.AwayFromZero)))} % Regenerat. Für diesen Auftrag ist nur Neuware erlaubt.";

    public async Task<IReadOnlyList<Haltsoll>> SollAsync(FertigungsauftragEintrag a, CancellationToken ct)
    {
        List<Haltsoll> soll = [];
        IReadOnlyDictionary<string, ArtikelInfo>? artikel = null;
        if (!Fertigungsregeln.Offen(a.Status))
        {
            return soll;
        }
        if (dienste.GetService<IChargen>() is { } chargen)
        {
            foreach (var nummer in a.Chargen.Concat(a.Fertigungslos is { } los ? [los] : Array.Empty<string>()))
            {
                if (await chargen.LageAsync(nummer, ct) is not { } lage)
                {
                    continue;
                }
                if (lage.Charge.Status == "Gesperrt")
                {
                    var was = nummer == a.Fertigungslos ? "Fertigungslos" : "Charge";
                    soll.Add(new(Charge, nummer, Fertigungsdienst.Kurz($"{was} {nummer} ist gesperrt{(Fertigungsregeln.Leer(lage.Sperrgrund) is { } g ? $": {g}" : ".")}", Fertigungsregeln.GrundMaxLaenge)));
                }
                if (nummer != a.Fertigungslos && lage.Charge.RezyklatAnteilProzent > 0m && a.NurNeuware(artikel ??= await dienst.ArtikelAsync(a, ct)))
                {
                    soll.Add(new(Regenerat, nummer, Regenerattext(lage.Charge)));
                }
                soll.AddRange(lage.GesperrteVorfahren.Where(v => nummer != a.Fertigungslos || !a.Chargen.Contains(v)).Select(v => new Haltsoll(Charge, v, $"Charge {v} ist gesperrt; {nummer} ist daraus entstanden.")));
            }
        }
        if (a is { Artikel: { } teil, ArtikelIndex: { } index } && (await dienst.ArtikelAsync(teil, ct))?.Indizes?.Any(i => i.Index == index && i.Status == "Gesperrt") == true)
        {
            soll.Add(new(Artikelindex, $"{teil}/{index}", $"Zeichnungsindex {index} ist gesperrt."));
        }
        return [.. soll.DistinctBy(s => (s.Objektart, s.Schluessel))];
    }

    /// <summary>true = an den Halten hat sich etwas geändert.</summary>
    public bool Anwenden(FertigungsauftragEintrag a, IReadOnlyList<Haltsoll> soll)
    {
        var geaendert = false;
        foreach (var weg in a.Halte.Where(h => h.Modul == Modul && !soll.Any(s => (s.Objektart, s.Schluessel) == (h.Objektart, h.Schluessel))).ToList())
        {
            geaendert |= Haltdienst.Aendern(db, a, new(weg.Modul, weg.Objektart, weg.Schluessel), null, dienst.Jetzt);
        }
        foreach (var s in soll)
        {
            geaendert |= Haltdienst.Aendern(db, a, new(Modul, s.Objektart, s.Schluessel), s.Grund, dienst.Jetzt);
        }
        if (geaendert)
        {
            dienst.GeaendertMelden(a);
        }
        return geaendert;
    }

    /// <summary>Aufträge, in denen das Los oder etwas daraus steckt: Bekam es nachträglich Regenerat, steht der, der nur Neuware nimmt.</summary>
    public async Task FolgeauftraegeAsync(Guid eigener, string los, CancellationToken ct)
    {
        List<string> betroffen = [los];
        if (dienste.GetService<IChargenAuskunft>() is { } auskunft)
        {
            betroffen.AddRange((await auskunft.NachfahrenAsync(los, ct)).Select(n => n.Charge.Nummer));
        }
        foreach (var id in await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Id != eigener && a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen
            && a.Einsaetze.Any(e => e.Charge != null && betroffen.Contains(e.Charge))).OrderBy(a => a.Nummer).Select(a => a.Id).ToListAsync(ct))
        {
            await NachlesenAsync(id, ct);
        }
    }

    /// <summary>Halte eines Auftrags nach dem Zuordnen, Zurücknehmen und Umstellen.</summary>
    public async Task NachlesenAsync(Guid id, CancellationToken ct)
    {
        // Ändert jemand dazwischen Charge oder Index, gilt die Auskunft nicht mehr: noch einmal.
        for (var versuch = 0; versuch < 3; versuch++)
        {
            db.ChangeTracker.Clear();
            if (await db.Voll.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct) is not { } vorher)
            {
                return;
            }
            var soll = await SollAsync(vorher, ct);
            var ist = vorher.Halte.Where(h => h.Modul == Modul).Select(h => new Haltsoll(h.Objektart, h.Schluessel, h.Grund)).ToHashSet();
            if (ist.SetEquals(soll))
            {
                return;
            }
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            var a = (await db.SperrenAsync(id, ct))!;
            if (a.ArtikelIndex != vorher.ArtikelIndex || a.Fertigungslos != vorher.Fertigungslos || a.Status != vorher.Status || !a.Chargen.SequenceEqual(vorher.Chargen))
            {
                continue;
            }
            if (Anwenden(a, soll))
            {
                a.Version++;
                a.GeaendertAm = dienst.Jetzt;
                await db.SaveChangesAsync(ct);
                await transaktion.CommitAsync(ct);
            }
            return;
        }
    }

    /// <summary>Alle offenen Aufträge, in denen die Charge oder etwas daraus Entstandenes steckt. Sichern muss der Aufrufer.</summary>
    public async Task ZuChargeAsync(string charge, CancellationToken ct)
    {
        List<string> betroffen = [charge];
        if (dienste.GetService<IChargenAuskunft>() is { } auskunft)
        {
            betroffen.AddRange((await auskunft.NachfahrenAsync(charge, ct)).Select(n => n.Charge.Nummer));
        }
        // Halte ohne passende Charge gehören dazu: Wurde sie inzwischen zurückgenommen, löst sich der Halt hier.
        await AlleAsync(db.Voll.Where(a => a.Einsaetze.Any(e => e.Charge != null && betroffen.Contains(e.Charge)) || (a.Fertigungslos != null && betroffen.Contains(a.Fertigungslos))
            || a.Halte.Any(h => h.Modul == Modul && h.Objektart == Charge && h.Schluessel == charge)), null, ct);
    }

    /// <summary>Alle offenen Aufträge dieses Artikels: Halt bei gesperrtem Index, Entscheidung bei neuem.</summary>
    /// <param name="index">Index, der freigegeben oder gesperrt worden ist.</param>
    /// <param name="neu">Er ist mit der Freigabe der aktuelle geworden.</param>
    public async Task ZuArtikelAsync(string artikel, string index, bool neu, CancellationToken ct)
    {
        var aktuell = (await dienst.ArtikelAsync(artikel, ct))?.AktuellerIndex;
        await AlleAsync(db.Voll.Where(a => a.Artikel == artikel && a.ArtikelIndex != null), a =>
        {
            // Entschiedenes bleibt entschieden: Vorgelegt wird nur, was dieses Ereignis angeht.
            if (aktuell is null || !(neu ? aktuell == index : a.ArtikelIndex == index || a.NeuerIndex == index))
            {
                return false;
            }
            var vorlage = a.ArtikelIndex == aktuell || a.Status == Fertigungsstatus.Fertig ? null : aktuell;
            var geaendert = a.NeuerIndex != vorlage;
            a.NeuerIndex = vorlage;
            return geaendert;
        }, ct);
    }

    private async Task AlleAsync(IQueryable<FertigungsauftragEintrag> auftraege, Func<FertigungsauftragEintrag, bool>? dazu, CancellationToken ct)
    {
        foreach (var a in await auftraege.Where(a => a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen).OrderBy(a => a.Nummer).ToListAsync(ct))
        {
            var geaendert = Anwenden(a, await SollAsync(a, ct));
            if (dazu?.Invoke(a) == true || geaendert)
            {
                Antworten.NaechsteVersion(db, a, a.Version);
                a.GeaendertAm = dienst.Jetzt;
            }
        }
    }
}

internal sealed class ChargeGesperrtBehandler(FertigungDbContext db, Sperrabgleich sperren) : Ereignisbehandler<ChargeGesperrt, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(ChargeGesperrt ereignis, Ereigniskontext kontext, CancellationToken ct) => sperren.ZuChargeAsync(ereignis.Charge, ct);
}

internal sealed class ChargeFreigegebenBehandler(FertigungDbContext db, Sperrabgleich sperren) : Ereignisbehandler<ChargeFreigegeben, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(ChargeFreigegeben ereignis, Ereigniskontext kontext, CancellationToken ct) => sperren.ZuChargeAsync(ereignis.Charge, ct);
}

internal sealed class ArtikelindexGesperrtBehandler(FertigungDbContext db, Sperrabgleich sperren) : Ereignisbehandler<ArtikelindexGesperrt, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(ArtikelindexGesperrt ereignis, Ereigniskontext kontext, CancellationToken ct) => sperren.ZuArtikelAsync(ereignis.Artikel, ereignis.Index, neu: false, ct);
}

internal sealed class ArtikelindexFreigegebenBehandler(FertigungDbContext db, Sperrabgleich sperren) : Ereignisbehandler<ArtikelindexFreigegeben, FertigungDbContext>(db)
{
    protected override Task VerarbeitenAsync(ArtikelindexFreigegeben ereignis, Ereigniskontext kontext, CancellationToken ct) => sperren.ZuArtikelAsync(ereignis.Artikel, ereignis.Index, ereignis.Aktuell, ct);
}
