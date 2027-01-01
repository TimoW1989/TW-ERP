using Microsoft.EntityFrameworkCore;
using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>
/// Zieht die Befunde nach, wenn sich in der Fertigung Ausschuss, Nacharbeit oder Stück in Klärung ändern. Ausschuss und Nacharbeit hat der Werker schon entschieden; über „unklar“ entscheidet noch jemand.
/// </summary>
internal sealed class Ausschussbehandler(QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog) : Ereignisbehandler<AusschussGemeldet, QualitaetDbContext>(db)
{
    /// <summary>
    /// So oft wartet ein Storno oder eine Klärung auf die Meldung davor, deren Zustellung noch einmal versucht wird; zusammen eine halbe Minute. Danach gilt: Die Meldung ist älter als dieses Modul und hat keinen Befund.
    /// </summary>
    private const int WarteVersuche = 4;

    public const string Hinfaellig = "Die Meldung dahinter ist zurückgenommen.";

    protected override async Task VerarbeitenAsync(AusschussGemeldet ereignis, Ereigniskontext kontext, CancellationToken ct)
    {
        if (ereignis.Storniert is { } storniert)
        {
            if (!await ZuruecknehmenAsync(storniert, ct) && kontext.Versuch <= WarteVersuche && await ErwartetBefundAsync(ereignis, ct))
            {
                throw new InvalidOperationException("Das Storno kam vor der Meldung, die es zurücknimmt.");
            }
        }
        else if (ereignis.Schluessel is not { } schluessel || !await EigeneBuchungAsync(ereignis, schluessel, ct))
        {
            if (ereignis.Zeilen.Any(z => z.Topf == Mengentopf.Klaerung && z.Menge < 0))
            {
                await FremdGeklaertAsync(ereignis, kontext, ct);
            }
            else
            {
                await AnlegenAsync(ereignis, kontext.Zeit, ct);
            }
        }
    }

    /// <summary>Die Buchung kommt von hier: Der Entscheid oder die gesperrte Menge ist damit bestätigt, auch wenn die Antwort an den Benutzer verloren ging.</summary>
    private async Task<bool> EigeneBuchungAsync(AusschussGemeldet e, Guid schluessel, CancellationToken ct)
    {
        if (await Db.Befunde.Include(b => b.Entscheide).FirstOrDefaultAsync(b => b.Entscheide.Any(x => x.Schluessel == schluessel), ct) is { } b)
        {
            var x = b.Entscheide.First(y => y.Schluessel == schluessel);
            // Kommt die Buchung erst nach ihrem Storno an, bleibt der Entscheid zurückgenommen.
            if (x.Stand == Entscheidstand.Vorgemerkt)
            {
                (x.Stand, x.Meldung) = (Entscheidstand.Gebucht, e.Meldung);
                await dienst.NachgezogenAsync(b, ct);
            }
            return true;
        }
        if (await Db.Befunde.Include(x => x.Entscheide).FirstOrDefaultAsync(x => x.Klaerungsschluessel == schluessel, ct) is { } gesperrt)
        {
            if (gesperrt.Klaerungsmeldung is null)
            {
                (gesperrt.Menge, gesperrt.Klaerungsmeldung) = (e.Zeilen.Where(z => z.Topf == Mengentopf.Klaerung).Sum(z => z.Menge), e.Meldung);
                (gesperrt.ArbeitsgangId, gesperrt.Arbeitsgangnummer, gesperrt.Arbeitsplatz) = (e.Arbeitsgang, e.Arbeitsgangnummer, e.Arbeitsplatz);
                await dienst.NachgezogenAsync(gesperrt, ct);
            }
            return true;
        }
        return false;
    }

    private async Task AnlegenAsync(AusschussGemeldet e, DateTimeOffset zeit, CancellationToken ct)
    {
        var gruende = (await katalog.GruendeAsync(ct)).ToDictionary(g => g.Schluessel, StringComparer.Ordinal);
        foreach (var z in e.Zeilen.Where(z => z.Menge > 0).GroupBy(z => (z.Topf, z.Grund)).Select(g => new { g.Key.Topf, g.Key.Grund, Menge = g.Sum(z => z.Menge) }))
        {
            // Über Stück in Klärung muss jemand entscheiden; alles andere regelt der Katalog.
            if (z.Topf != Mengentopf.Klaerung && gruende.GetValueOrDefault(z.Grund) is not { MitBefund: true })
            {
                continue;
            }
            var b = await dienst.NeuAsync(Befundherkunft.Rueckmeldung, $"meldung:{e.Meldung:N}/{z.Topf}/{z.Grund}", z.Grund, ct);
            (b.Menge, b.Meldung, b.GemeldetAm) = (z.Menge, e.Meldung, zeit);
            (b.Fertigungsauftrag, b.ArbeitsgangId, b.Arbeitsgangnummer, b.Arbeitsplatz) = (e.Fertigungsauftrag, e.Arbeitsgang, e.Arbeitsgangnummer, e.Arbeitsplatz);
            (b.Artikel, b.ArtikelIndex, b.Charge) = (e.Artikel, e.Index, e.Fertigungslos);
            if (Qualitaetsregeln.Entscheid(z.Topf) is { } art)
            {
                b.Entscheide.Add(new() { BefundId = b.Id, Nr = 1, Art = art, Menge = z.Menge, Grund = z.Grund, Stand = Entscheidstand.Gebucht, Schluessel = Guid.CreateVersion7(), Meldung = e.Meldung, EntschiedenAm = zeit });
            }
            b.StatusNeu();
            Db.Befunde.Add(b);
            await dienst.GemeldetAsync(b, ct);
        }
    }

    /// <summary>Jemand hat direkt am Auftrag (CO02) geklärt: Die ältesten offenen Befunde des Arbeitsgangs bekommen denselben Entscheid.</summary>
    private async Task FremdGeklaertAsync(AusschussGemeldet e, Ereigniskontext kontext, CancellationToken ct)
    {
        var nach = e.Zeilen.FirstOrDefault(z => z.Topf != Mengentopf.Klaerung && z.Menge > 0);
        var art = nach is null ? Entscheidart.InOrdnung : Qualitaetsregeln.Entscheid(nach.Topf)!.Value;
        var befunde = await Db.Befunde.Include(b => b.Entscheide).Where(b => b.ArbeitsgangId == e.Arbeitsgang && (b.Status == Befundstatus.Offen || b.Status == Befundstatus.Beantragt) && b.Menge > 0).OrderBy(b => b.GemeldetAm).ThenBy(b => b.Nummer).ToListAsync(ct);
        if (kontext.Versuch <= WarteVersuche && befunde.Sum(Ungebucht) < -e.Zeilen.Where(z => z.Topf == Mengentopf.Klaerung).Sum(z => z.Menge))
        {
            throw new InvalidOperationException("Die Klärung kam vor der Meldung, über die sie entscheidet.");
        }
        foreach (var z in e.Zeilen.Where(z => z.Topf == Mengentopf.Klaerung && z.Menge < 0))
        {
            // Ein Antrag hält die Stück nicht fest: In der Fertigung sind sie entschieden.
            var (anteile, _) = Befundregeln.Verteile([.. befunde.Select(b => new Befundregeln.Topf(b.Id, b.Fehlerart, Ungebucht(b)))], z.Grund, -z.Menge);
            foreach (var (id, menge) in anteile)
            {
                var b = befunde.First(x => x.Id == id);
                var neu = new EntscheidEintrag { BefundId = b.Id, Nr = b.Entscheide.Select(x => x.Nr).DefaultIfEmpty().Max() + 1, Art = art, Menge = menge, Grund = nach?.Grund, Stand = Entscheidstand.Gebucht, Schluessel = Guid.CreateVersion7(), Meldung = e.Meldung, EntschiedenAm = kontext.Zeit, Bemerkung = "Am Fertigungsauftrag geklärt" };
                b.Entscheide.Add(neu);
                Db.Entscheide.Add(neu);
                foreach (var x in b.Entscheide.Where(x => x.Stand == Entscheidstand.Beantragt).OrderByDescending(x => x.Nr).TakeWhile(_ => b.Stand.Where(s => Befundregeln.Zaehlt(s.Stand)).Sum(s => s.Menge) > b.Menge).ToList())
                {
                    (x.Stand, x.Bemerkung) = (Entscheidstand.Zurueckgenommen, "Die Stück sind inzwischen am Fertigungsauftrag geklärt.");
                }
                await dienst.NachgezogenAsync(b, ct);
            }
        }
    }

    private static int Ungebucht(BefundEintrag b) => b.Menge!.Value - b.Entscheide.Where(x => x.Stand == Entscheidstand.Gebucht).Sum(x => x.Menge ?? 0);

    /// <summary>Gehört zu der zurückgenommenen Meldung ein Befund oder ein Entscheid?</summary>
    private async Task<bool> ErwartetBefundAsync(AusschussGemeldet e, CancellationToken ct)
    {
        var gruende = (await katalog.GruendeAsync(ct)).Where(g => g.MitBefund).Select(g => g.Schluessel).ToHashSet(StringComparer.Ordinal);
        return e.Zeilen.Any(z => z.Topf == Mengentopf.Klaerung || gruende.Contains(z.Grund));
    }

    /// <summary>Eine Meldung ist zurückgenommen: Was aus ihr entstand, gilt nicht mehr. False, wenn nichts aus ihr entstand.</summary>
    private async Task<bool> ZuruecknehmenAsync(Guid meldung, CancellationToken ct)
    {
        var befunde = await Db.Befunde.Include(b => b.Entscheide).Where(b => (b.Meldung == meldung && b.Herkunft == Befundherkunft.Rueckmeldung) || b.Klaerungsmeldung == meldung || b.Entscheide.Any(x => x.Meldung == meldung)).ToListAsync(ct);
        foreach (var b in befunde)
        {
            if (b.Klaerungsmeldung == meldung)
            {
                // Der Befund bleibt; nur sind die Stück wieder gut gemeldet.
                (b.Menge, b.Klaerungsschluessel, b.Klaerungsmeldung) = (null, null, null);
                Befunddienst.AntraegeZuruecknehmen(b, Hinfaellig);
            }
            else if (b.Meldung == meldung)
            {
                b.Menge = 0;
                Befunddienst.AntraegeZuruecknehmen(b, Hinfaellig);
            }
            foreach (var x in b.Entscheide.Where(x => x.Meldung == meldung))
            {
                (x.Stand, x.Bemerkung) = (Entscheidstand.Zurueckgenommen, "Die Buchung in der Fertigung ist zurückgenommen.");
            }
            await dienst.NachgezogenAsync(b, ct);
        }
        return befunde.Count > 0;
    }
}

/// <summary>Der Störknopf: Nennt die Störung einen Grund mit Befund, liegt das Teil beim Meister zum Entscheiden.</summary>
internal sealed class Stoerungsbehandler(QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog) : Ereignisbehandler<ArbeitsgangGemeldet, QualitaetDbContext>(db)
{
    protected override async Task VerarbeitenAsync(ArbeitsgangGemeldet ereignis, Ereigniskontext kontext, CancellationToken ct)
    {
        if (ereignis.Storniert is { } storniert)
        {
            foreach (var b in await Db.Befunde.Include(b => b.Entscheide).Where(b => b.Meldung == storniert && b.Herkunft == Befundherkunft.Stoerung).ToListAsync(ct))
            {
                // Sind seinetwegen Stück in Klärung, bleibt der Befund: Über sie muss jemand entscheiden.
                if (b is { Menge: null, Klaerungsschluessel: null })
                {
                    b.Menge = 0;
                    Befunddienst.AntraegeZuruecknehmen(b, Ausschussbehandler.Hinfaellig);
                    await dienst.NachgezogenAsync(b, ct);
                }
            }
            return;
        }
        if (ereignis is not { Art: Meldungsart.Stoerung, Grund: { } grund } || !(await katalog.GruendeAsync(ct)).Any(g => g.Schluessel == grund && g.MitBefund))
        {
            return;
        }
        var neu = await dienst.NeuAsync(Befundherkunft.Stoerung, $"meldung:{ereignis.Meldung:N}", grund, ct);
        (neu.Meldung, neu.GemeldetAm) = (ereignis.Meldung, kontext.Zeit);
        (neu.Fertigungsauftrag, neu.ArbeitsgangId, neu.Arbeitsgangnummer, neu.Arbeitsplatz) = (ereignis.Fertigungsauftrag, ereignis.Arbeitsgang, ereignis.Arbeitsgangnummer, ereignis.Arbeitsplatz);
        (neu.Artikel, neu.ArtikelIndex, neu.Charge) = (ereignis.Artikel, ereignis.Index, ereignis.Fertigungslos);
        neu.StatusNeu();
        Db.Befunde.Add(neu);
        await dienst.GemeldetAsync(neu, ct);
    }
}
