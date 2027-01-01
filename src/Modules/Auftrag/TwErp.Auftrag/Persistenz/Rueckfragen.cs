using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Was sich am Auftrag fragen lässt. Klärungspunkt, Änderungsantrag und Abweichung zur Bestellung haben eigene Wege.</summary>
internal static class Auftragsfragen
{
    public static Vorgangstyp Termin { get; } = new("auftrag.termin.vorziehen", "Termin vorziehen", AuftragEintrag.Objektart, AuftragBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 4,
        EskalationStunden = 0,
        ErledigtSichSobald = "entschieden ist",
        Rueckfrage = new()
        {
            Datumsfeld = "Wunschtermin",
            // Die Zusage steht danach im Änderungsantrag, ohne dass die Arbeitsvorbereitung noch einmal gefragt wird.
            Antwortrecht = AuftragBerechtigungen.TerminZusagen,
            Optionen =
            [
                new("zugesagt", "Zugesagt") { MitDatum = true, Folge = Terminfolge },
                new(Gegenvorschlag, "Gegenvorschlag") { MitDatum = true, AndererTag = true, Folge = Terminfolge },
                new("abgelehnt", "Abgelehnt") { BrauchtText = true },
            ],
        },
    };

    public static Vorgangstyp Kundenwunsch { get; } = new("auftrag.kunde.wunsch", "Kundenwunsch", AuftragEintrag.Objektart, AuftragBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "entschieden ist",
        Rueckfrage = new() { Optionen = [new("geht", "Geht"), new("gehtnicht", "Geht nicht") { BrauchtText = true }] },
    };

    public const string Gegenvorschlag = "gegenvorschlag";

    private const string Terminfolge = "Termin im Auftrag übernehmen oder verwerfen";
}

/// <summary>Aufträge, an denen nichts mehr zu klären ist, und die Zeichnungen der Positionen zum Anhängen. Belege des Auftrags tragen Preise und stehen deshalb nicht zur Wahl.</summary>
internal sealed class AuftragRueckfragen(AuftragDbContext db, IServiceProvider dienste) : IRueckfragenobjekt
{
    public string Modul => AuftragModule.Kennung;

    public async Task<IReadOnlyDictionary<string, string>> AbgeschlosseneAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != AuftragEintrag.Objektart)
        {
            return new Dictionary<string, string>();
        }
        var stand = await db.Auftraege.AsNoTracking().Where(a => schluessel.Contains(a.Nummer)).ToDictionaryAsync(a => a.Nummer, a => a.Status, ct);
        return schluessel.Distinct().Where(s => !stand.TryGetValue(s, out var status) || status is Auftragsstatus.Geliefert or Auftragsstatus.Abgeschlossen or Auftragsstatus.Storniert)
            .ToDictionary(s => s, s => stand.TryGetValue(s, out var status) ? $"Der Auftrag ist {Auftragsregeln.Text(status)}." : "Den Auftrag gibt es nicht mehr.");
    }

    /// <summary>Ein Rahmen hat selbst keine Termine, die haben erst seine Abrufe.</summary>
    public async Task<IReadOnlyList<string>> UnpassendeAsync(string objektart, string schluessel, CancellationToken ct = default) =>
        objektart == AuftragEintrag.Objektart && await db.Auftraege.AnyAsync(a => a.Nummer == schluessel && a.Art == Auftragsart.Rahmen, ct) ? [Auftragsfragen.Termin.Kennung] : [];

    public async Task<IReadOnlyList<Rueckfragebeleg>> BelegeAsync(string objektart, string schluessel, CancellationToken ct = default)
    {
        if (objektart != AuftragEintrag.Objektart || dienste.GetService<IDokumente>() is not { } dokumente)
        {
            return [];
        }
        var teile = await db.Positionen.AsNoTracking().Where(p => db.Auftraege.Any(a => a.Id == p.AuftragId && a.Nummer == schluessel) && p.Artikel != null && p.ArtikelIndex != null)
            .Select(p => new { p.Artikel, p.ArtikelIndex }).Distinct().OrderBy(p => p.Artikel).Take(20).ToListAsync(ct);
        var belege = new List<Rueckfragebeleg>();
        foreach (var t in teile)
        {
            if (await dokumente.ZeichnungAsync(t.Artikel, t.ArtikelIndex, ct) is var (id, v))
            {
                belege.Add(new(id, v.Nummer, v.Dateiname));
            }
        }
        return belege;
    }
}

public enum Vorschlagsstand
{
    Offen,
    Uebernommen,
    Verworfen,
}

/// <summary>
/// Tabelle <c>auftrag.terminvorschlag</c>: in einer Rückfrage zugesagter Termin. Er ändert den Auftrag nicht; gültig wird er, wenn ein Mensch ihn über die Terminzusage oder einen Änderungsantrag übernimmt.
/// </summary>
internal sealed class TerminvorschlagEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid AuftragId { get; set; }

    /// <summary>Nummer der Rückfrage.</summary>
    public string Rueckfrage { get; set; } = "";

    public DateOnly Termin { get; set; }

    /// <summary>Wer ihn zugesagt hat.</summary>
    public string Von { get; set; } = "";

    public DateTimeOffset Am { get; set; }

    public Vorschlagsstand Stand { get; set; }

    /// <summary>Kein Ja zum Wunsch, sondern ein anderer Tag.</summary>
    public bool Gegenvorschlag { get; set; }

    /// <summary>Änderungsantrag, in dem der Tag steht. Nur dort gilt die Zusage weiter; einen späteren Antrag trägt sie nicht.</summary>
    public Guid? AntragId { get; set; }

    public string? ErledigtVon { get; set; }

    public DateTimeOffset? ErledigtAm { get; set; }

    public int Version { get; set; } = 1;
}

internal sealed record TerminvorschlagAusgabe(string Rueckfrage, DateOnly Termin, string Von, DateTimeOffset Am, bool Gegenvorschlag);

/// <summary>Aus einer Zusage zum Termin wird ein Vorschlag am Auftrag.</summary>
internal sealed class RueckfrageEntschiedenBehandler(AuftragDbContext db) : Ereignisbehandler<RueckfrageEntschieden, AuftragDbContext>(db)
{
    protected override async Task VerarbeitenAsync(RueckfrageEntschieden ereignis, Ereigniskontext kontext, CancellationToken ct)
    {
        if (ereignis.Typ != Auftragsfragen.Termin.Kennung || ereignis.Datum is not { } termin
            || await Db.Auftraege.Where(a => a.Nummer == ereignis.Schluessel && (a.Status == Auftragsstatus.Erfasst || a.Status == Auftragsstatus.Bestaetigt || a.Status == Auftragsstatus.Teilgeliefert)).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct) is not { } auftrag
            || await Db.Terminvorschlaege.AnyAsync(v => v.Rueckfrage == ereignis.Nummer, ct))
        {
            return;
        }
        Db.Terminvorschlaege.Add(new() { Id = Guid.CreateVersion7(), AuftragId = auftrag, Rueckfrage = ereignis.Nummer, Termin = termin, Von = ereignis.Von[..Math.Min(ereignis.Von.Length, Auftragsregeln.NameMaxLaenge)], Am = DateTimeOffset.UtcNow, Gegenvorschlag = ereignis.Option == Auftragsfragen.Gegenvorschlag });
    }
}

/// <summary>Terminvorschläge am Auftrag lesen, übernehmen und verwerfen.</summary>
internal sealed class Terminvorschlaege(AuftragDbContext db, Auftragsdienst dienst, IServiceProvider dienste)
{
    /// <summary>Ist der Auftrag abgeschlossen, gibt es nichts mehr zu übernehmen.</summary>
    public async Task<IReadOnlyList<TerminvorschlagAusgabe>> OffeneAsync(AuftragEintrag auftrag, CancellationToken ct) => auftrag.Status != Auftragsstatus.Erfasst && !auftrag.Aenderbar ? []
        : await db.Terminvorschlaege.AsNoTracking().Where(v => v.AuftragId == auftrag.Id && v.Stand == Vorschlagsstand.Offen).OrderByDescending(v => v.Am).ThenBy(v => v.Rueckfrage)
            .Select(v => new TerminvorschlagAusgabe(v.Rueckfrage, v.Termin, v.Von, v.Am, v.Gegenvorschlag)).ToListAsync(ct);

    /// <summary>Der offene Vorschlag zu dieser Rückfrage; null, wenn er schon erledigt ist oder nicht zum Auftrag gehört.</summary>
    public Task<TerminvorschlagEintrag?> OffenAsync(Guid auftrag, string? rueckfrage, CancellationToken ct) => rueckfrage is null ? Task.FromResult<TerminvorschlagEintrag?>(null)
        : db.Terminvorschlaege.FirstOrDefaultAsync(v => v.AuftragId == auftrag && v.Rueckfrage == rueckfrage && v.Stand == Vorschlagsstand.Offen, ct);

    /// <summary>Die Zusage für einen Antrag: noch offen, oder sie steht schon in <paramref name="antrag"/>, der noch einmal bearbeitet wird. Eine früher übernommene gilt nicht noch einmal.</summary>
    public Task<TerminvorschlagEintrag?> ZusageAsync(Guid auftrag, string? rueckfrage, Guid? antrag, CancellationToken ct) => rueckfrage is null ? Task.FromResult<TerminvorschlagEintrag?>(null)
        : db.Terminvorschlaege.FirstOrDefaultAsync(v => v.AuftragId == auftrag && v.Rueckfrage == rueckfrage && (v.Stand == Vorschlagsstand.Offen || (v.Stand == Vorschlagsstand.Uebernommen && antrag != null && v.AntragId == antrag)), ct);

    /// <summary>
    /// Nach jeder Fassung des Antrags: Übernommen ist, was darin steht; was nicht mehr darin steht, ist wieder offen. Liefert den neu übernommenen Vorschlag.
    /// </summary>
    public async Task<TerminvorschlagEintrag?> ImAntragAsync(Guid antrag, TerminvorschlagEintrag? zusage, CancellationToken ct)
    {
        foreach (var v in await db.Terminvorschlaege.Where(v => v.AntragId == antrag && v.Stand == Vorschlagsstand.Uebernommen).ToListAsync(ct))
        {
            if (v != zusage)
            {
                (v.Stand, v.AntragId, v.ErledigtVon, v.ErledigtAm) = (Vorschlagsstand.Offen, null, null, null);
                v.Version++;
            }
        }
        if (zusage is not { Stand: Vorschlagsstand.Offen })
        {
            return null;
        }
        Erledigt(zusage, Vorschlagsstand.Uebernommen);
        zusage.AntragId = antrag;
        return zusage;
    }

    /// <summary>Gesichert wird vom Aufrufer, zusammen mit dem Termin oder dem Antrag.</summary>
    public void Erledigt(TerminvorschlagEintrag v, Vorschlagsstand stand)
    {
        (v.Stand, v.ErledigtVon, v.ErledigtAm) = (stand, dienst.Benutzername, DateTimeOffset.UtcNow);
        v.Version++;
    }

    /// <summary>Nach dem Sichern: Die Rückfrage ist damit auch für den Fragenden erledigt.</summary>
    public Task MeldenAsync(TerminvorschlagEintrag v, string auftrag, CancellationToken ct) => dienste.GetService<IRueckfragen>() is not { } rueckfragen ? Task.CompletedTask
        : rueckfragen.FolgeErledigtAsync(v.Rueckfrage, v.Stand == Vorschlagsstand.Verworfen ? $"Termin {v.Termin:dd.MM.yyyy} verworfen, Auftrag {auftrag} bleibt, wie er ist." : $"Termin {v.Termin:dd.MM.yyyy} in Auftrag {auftrag} übernommen.", ct);

    /// <summary>Grund für Terminhistorie und Antrag, immer mit der Nummer der Rückfrage.</summary>
    public static string Grund(string? grund, string rueckfrage)
    {
        var zusatz = $"Rückfrage {rueckfrage}";
        return grund is null ? zusatz : grund.Contains(rueckfrage, StringComparison.Ordinal) ? grund
            : $"{grund[..Math.Min(grund.Length, Auftragsregeln.GrundMaxLaenge - zusatz.Length - 3)]} ({zusatz})";
    }

    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/auftraege/{nummer}/terminvorschlaege/{rueckfrage}/verwerfen", Verwerfen).Berechtigung(AuftragBerechtigungen.Sehen).PrueftSelbst(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.TerminZusagen);

    private static async Task<IResult> Verwerfen(string nummer, string rueckfrage, AuftragDbContext db, Auftragsdienst dienst, Terminvorschlaege vorschlaege, Auftragspruefung pruefung, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (!await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct) && !await rechte.HatAsync(AuftragBerechtigungen.TerminZusagen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, AuftragBerechtigungen.Aendern);
        }
        if (await dienst.LadeAsync(nummer, true, ct) is not { } a)
        {
            return Antworten.NichtGefunden("Auftrag", nummer);
        }
        // Schon erledigt: Der zweite Klick ändert nichts und zeigt den Stand.
        if (await vorschlaege.OffenAsync(a.Id, rueckfrage, ct) is { } v)
        {
            vorschlaege.Erledigt(v, Vorschlagsstand.Verworfen);
            if (await Antworten.SichernAsync(db, "Terminvorschlag", ct) is { } konflikt)
            {
                return konflikt;
            }
            await vorschlaege.MeldenAsync(v, nummer, ct);
        }
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }
}
