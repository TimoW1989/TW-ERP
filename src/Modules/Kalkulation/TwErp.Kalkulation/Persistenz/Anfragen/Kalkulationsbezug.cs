using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Letzte Kalkulation eines Teils: Grundlage des Hinweises „schon kalkuliert“ in Anfrage und MM05.</summary>
/// <param name="Stand">Freigabe, sonst letztes Sichern.</param>
/// <param name="PreisJePreiseinheit">Verkaufspreis bei <paramref name="Losgroesse"/>; keine Kosten.</param>
public sealed record BekannteKalkulation(
    string Artikel, Guid Id, int Nummer, int Versionsnummer, Versionsstatus Status, string? Index, DateTimeOffset Stand, int AlterTage, int Losgroesse, int Preiseinheit, decimal PreisJePreiseinheit);

/// <summary>
/// Verbindung zwischen Kalkulation und Anfrageposition in beide Richtungen. Der Stand der Position folgt den Versionen im selben Sichern, damit Liste und
/// Kalkulation nie Verschiedenes sagen.
/// </summary>
internal static class Kalkulationsbezug
{
    /// <summary>Je Artikel die zuletzt freigegebene Kalkulation, sonst die zuletzt gesicherte; Teile ohne Kalkulation fehlen.</summary>
    public static async Task<Dictionary<string, BekannteKalkulation>> LetzteAsync(KalkulationDbContext db, IReadOnlyCollection<string> artikel, CancellationToken ct)
    {
        if (artikel.Count == 0)
        {
            return [];
        }
        var alle = await db.Kalkulationen.AsNoTracking()
            .Where(k => k.Artikel != null && artikel.Contains(k.Artikel) && k.Status != Versionsstatus.Verworfen && k.PreisJePreiseinheit != null)
            .Select(k => new { Artikel = k.Artikel!, k.Id, k.Nummer, k.Versionsnummer, k.Status, k.Zeichnungsindex, k.FreigegebenAm, k.GeaendertAm, k.Losgroesse, k.Preiseinheit, Preis = k.PreisJePreiseinheit!.Value }).ToListAsync(ct);
        var heute = Materialstamm.Heute();
        return alle.GroupBy(k => k.Artikel, StringComparer.Ordinal).ToDictionary(g => g.Key, g =>
        {
            var k = g.Where(x => x.Status == Versionsstatus.Freigegeben).MaxBy(x => x.FreigegebenAm) ?? g.MaxBy(x => x.GeaendertAm)!;
            var stand = k.FreigegebenAm ?? k.GeaendertAm;
            return new BekannteKalkulation(k.Artikel, k.Id, k.Nummer, k.Versionsnummer, k.Status, k.Zeichnungsindex, stand, Standregeln.Tage(Betriebsuhr.Tag(stand), heute), k.Losgroesse, k.Preiseinheit, k.Preis);
        }, StringComparer.Ordinal);
    }

    /// <summary>Position, zu der eine Kalkulation entsteht: offen, vom Aufrufer bearbeitet oder frei, mit demselben Teil.</summary>
    public static async Task<(AnfragepositionEintrag? Position, IResult? Problem)> FuerNeueAsync(KalkulationDbContext db, Guid id, string? artikel, IServiceProvider dienste, CancellationToken ct)
    {
        var p = await db.Anfragepositionen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null || !await db.Anfragen.AnyAsync(a => a.Id == p.AnfrageId && a.Status == Anfragestatus.Offen, ct))
        {
            return (null, AnfrageAntworten.Gesperrt("Die Anfrageposition gibt es nicht mehr oder die Anfrage ist abgeschlossen."));
        }
        if (Fremd(p, dienste))
        {
            return (null, AnfrageAntworten.Gesperrt(FremdText(p)));
        }
        if (p.Stand == Positionsstand.NichtMachbar)
        {
            return (null, AnfrageAntworten.Gesperrt($"Position {p.Position} ist als nicht machbar gekennzeichnet; erst wieder öffnen."));
        }
        return p.Artikel != artikel
            ? (null, Results.ValidationProblem(new Dictionary<string, string[]> { ["artikel"] = [$"Position {p.Position} ist Artikel {p.Artikel}; hier steht {artikel ?? "kein Artikel"}."] }, title: "Kalkulation nicht möglich", detail: $"Position {p.Position} ist Artikel {p.Artikel}."))
            : (p, null);
    }

    /// <summary>Angemeldeter Benutzer mit seinem Namen statt der Anmeldekennung: So liest ihn der Kollege.</summary>
    public static async Task<(Guid? Id, string Name)> IchAsync(IServiceProvider dienste, CancellationToken ct)
    {
        var ich = dienste.GetRequiredService<IAktuellerBenutzer>();
        var personen = dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis ? await verzeichnis.PersonenAsync(ct) : [];
        return (ich.Id, personen.FirstOrDefault(p => p.Id == ich.Id)?.Name ?? ich.Name);
    }

    public static bool Fremd(AnfragepositionEintrag p, IServiceProvider dienste) => p.BearbeiterId is { } wer && wer != dienste.GetRequiredService<IAktuellerBenutzer>().Id;

    public static string FremdText(AnfragepositionEintrag p) => $"Position {p.Position} der Anfrage {p.Anfrage} bearbeitet {p.Bearbeiter}. Zum Ändern die Position erst übernehmen.";

    /// <summary>Neue Kalkulation an die Position hängen (nicht gesichert); sie beruht auf den Angaben, die jetzt angefragt sind.</summary>
    public static async Task AnhaengenAsync(KalkulationDbContext db, AnfragepositionEintrag p, int nummer, (Guid? Id, string Name) wer, CancellationToken ct)
    {
        if (p.Kalkulation != nummer)
        {
            Nachkalkulationen.Vergessen(p);
        }
        p.Grundlage = p.Angefragt(await db.Anfragen.FirstAsync(a => a.Id == p.AnfrageId, ct));
        p.Kalkulation = nummer;
        p.Stand = Positionsstand.InArbeit;
        p.AntwortNeu = false;
        if (p.BearbeiterId is null)
        {
            (p.BearbeiterId, p.Bearbeiter) = (wer.Id, wer.Name);
        }
        p.Geaendert(db);
    }

    /// <summary>
    /// Vor dem Sichern einer Kalkulation: Gehört sie zu einer Position, die ein anderer bearbeitet, bleibt sie unverändert (409). Sonst gilt die Position
    /// als in Arbeit und eine neue Antwort als gesehen.
    /// </summary>
    public static async Task<IResult?> BeimSichernAsync(KalkulationDbContext db, int nummer, IServiceProvider dienste, CancellationToken ct)
    {
        var positionen = await OffeneAsync(db, nummer, ct);
        if (positionen.Count > 0 && positionen.All(p => Fremd(p, dienste)))
        {
            return AnfrageAntworten.Gesperrt(FremdText(positionen[0]));
        }
        foreach (var p in positionen.Where(p => !Fremd(p, dienste) && (p.AntwortNeu || p.Stand == Positionsstand.Offen || p.Nachkalkulation == Nachkalkulationsstand.Angefragt)))
        {
            p.AntwortNeu = false;
            p.Nachkalkulation = p.Nachkalkulation == Nachkalkulationsstand.Angefragt ? Nachkalkulationsstand.Begonnen : p.Nachkalkulation;
            p.Stand = Positionsregeln.AusVersionen(p.Stand, inArbeit: true, freigegeben: false);
            p.Geaendert(db);
        }
        return null;
    }

    /// <summary>Stand der Positionen nach Freigeben, Verwerfen, Löschen oder neuer Version (nicht gesichert). <paramref name="versionen"/>: danach geltende Versionen.</summary>
    /// <param name="freigegeben">Version, die gerade freigegeben wird; sonst null.</param>
    public static async Task NachziehenAsync(KalkulationDbContext db, int nummer, IReadOnlyCollection<Versionsstatus> versionen, CancellationToken ct, int? freigegeben = null)
    {
        foreach (var p in await OffeneAsync(db, nummer, ct))
        {
            var stand = Positionsregeln.AusVersionen(p.Stand, versionen.Contains(Versionsstatus.InArbeit), versionen.Contains(Versionsstatus.Freigegeben));
            var kalkulation = versionen.Count == 0 ? null : p.Kalkulation;
            var nachkalkulation = p.Nachkalkulation;
            stand = Nachkalkulationen.Nachziehen(p, stand, versionen, freigegeben);
            if (stand != p.Stand || kalkulation != p.Kalkulation || nachkalkulation != p.Nachkalkulation || db.Entry(p).State == EntityState.Modified)
            {
                (p.Stand, p.Kalkulation) = (stand, kalkulation);
                p.Geaendert(db);
            }
        }
    }

    internal static Task<List<AnfragepositionEintrag>> OffeneAsync(KalkulationDbContext db, int nummer, CancellationToken ct) =>
        db.Anfragepositionen.Where(p => p.Kalkulation == nummer && db.Anfragen.Any(a => a.Id == p.AnfrageId && a.Status == Anfragestatus.Offen)).OrderBy(p => p.Anfrage).ToListAsync(ct);

    /// <summary>
    /// „Index offen“ ist ersetzt: Positionen und Kalkulationen in Arbeit tragen den Index, die Rückfrage danach ist beantwortet (nicht gesichert). Freigegebene
    /// Versionen gibt es ohne Index nicht. Mit <paramref name="zeichnung"/> hatte das Teil bisher keine Zeichnung: Ihre Nummer kommt mit, ein leerer Index wird zur
    /// Rückfrage, und wer schon rechnet, erfährt es. Eine freigegebene Version ohne Zeichnung bleibt, wie sie ist; die Position zeigt dann „nachkalkulieren“.
    /// </summary>
    public static async Task IndexEintragenAsync(KalkulationDbContext db, string artikel, string index, string? von, CancellationToken ct, string? zeichnung = null)
    {
        var bisher = zeichnung is null ? Zeichnungsindex.Offen : Zeichnungsindex.Ohne;
        foreach (var p in await db.Anfragepositionen.Where(p => p.Artikel == artikel && p.Zeichnungsindex == bisher
            && !db.Anfragepositionen.Any(x => x.AnfrageId == p.AnfrageId && x.Artikel == artikel && x.Zeichnungsindex == index)).ToListAsync(ct))
        {
            p.Zeichnungsindex = index;
            if (zeichnung is not null)
            {
                MitZeichnung(p, zeichnung, index, von);
            }
            else if (p is { RueckfrageOffen: true, Rueckfragegrund: Positionsregeln.IndexOffen })
            {
                (p.RueckfrageOffen, p.Antwort, p.AntwortAm, p.AntwortVon) = (false, $"Index {index}", DateTimeOffset.UtcNow, von);
                // Wer noch nicht angefangen hat, muss nichts nachtragen.
                p.AntwortNeu = p.Kalkulation is not null;
            }
            p.Geaendert(db);
        }
        foreach (var k in await db.Kalkulationen.Where(k => k.Artikel == artikel && k.Zeichnungsindex == bisher && k.Status == Versionsstatus.InArbeit).ToListAsync(ct))
        {
            k.Zeichnungsindex = index;
            k.Zeichnungsnummer = zeichnung ?? k.Zeichnungsnummer;
            k.Version++;
            k.GeaendertAm = DateTimeOffset.UtcNow;
        }
    }

    private static void MitZeichnung(AnfragepositionEintrag p, string zeichnung, string index, string? von)
    {
        p.Zeichnungsnummer = zeichnung;
        var andereFrage = p is { RueckfrageOffen: true, Rueckfragegrund: not Positionsregeln.ZeichnungFehlt };
        var jetzt = DateTimeOffset.UtcNow;
        if (andereFrage)
        {
            return;
        }
        if (Positionsregeln.BrauchtRueckfrage(index))
        {
            (p.RueckfrageOffen, p.Rueckfragegrund, p.Rueckfrage, p.RueckfrageAm, p.RueckfrageVon) = (true, Positionsregeln.IndexOffen, null, jetzt, von);
            (p.Antwort, p.AntwortAm, p.AntwortVon, p.AntwortNeu) = (null, null, null, false);
        }
        else if (p.RueckfrageOffen || p.Kalkulation is not null)
        {
            if (!p.RueckfrageOffen)
            {
                (p.Rueckfragegrund, p.Rueckfrage, p.RueckfrageAm, p.RueckfrageVon) = (Positionsregeln.ZeichnungFehlt, null, jetzt, von);
            }
            (p.RueckfrageOffen, p.Antwort, p.AntwortAm, p.AntwortVon, p.AntwortNeu) = (false, $"Zeichnung {zeichnung}, Index {index}", jetzt, von, p.Kalkulation is not null);
        }
    }
}

/// <summary>Der Index kam in MM02 oder MM05 nach: Positionen und Kalkulationen ziehen mit. Zweimal zugestellt wirkt es einmal.</summary>
internal sealed class IndexNachgereichtBehandler(KalkulationDbContext db) : Ereignisbehandler<ArtikelindexNachgereicht, KalkulationDbContext>(db)
{
    protected override Task VerarbeitenAsync(ArtikelindexNachgereicht ereignis, Ereigniskontext kontext, CancellationToken ct) =>
        Kalkulationsbezug.IndexEintragenAsync(Db, ereignis.Artikel, ereignis.Index, null, ct, ereignis.Zeichnungsnummer);
}

/// <summary>Einheitliche Antworten der Anfragemappe.</summary>
internal static class AnfrageAntworten
{
    public static IResult NichtGefunden(string was) => Results.Problem(title: $"{was} nicht gefunden", detail: $"{was} gibt es in diesem Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);

    public static IResult Gesperrt(string grund) => Results.Problem(title: "Nicht möglich", detail: grund, statusCode: StatusCodes.Status409Conflict);

    public static IResult Konflikt(string was) => Results.Problem(title: $"{was} wurde inzwischen geändert",
        detail: $"{was} hat gerade jemand anderes geändert. Bitte neu laden und die Änderung erneut vornehmen.", statusCode: StatusCodes.Status409Conflict);

    public static IResult Ungueltig(IReadOnlyDictionary<string, string> fehler, string titel) =>
        Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), title: titel, detail: string.Join(" ", fehler.Values.Distinct().Take(5)));

    public static IResult Ungueltig(string feld, string meldung, string titel = "Anfrage") => Ungueltig(new Dictionary<string, string> { [feld] = meldung }, titel);

    public static string Nr(int nummer) => nummer.ToString(CultureInfo.InvariantCulture);
}
