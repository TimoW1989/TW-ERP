using System.Linq.Expressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Wessen Aufgaben die Liste zeigt.</summary>
public enum Aufgabensicht
{
    /// <summary>Mir zugeordnet oder an eine meiner Rollen gerichtet und noch von niemandem angenommen, auch nach einer Eskalation.</summary>
    Meine,

    /// <summary>Alle meiner Rollen, auch die, die Kollegen angenommen haben (Vertretung).</summary>
    Gruppe,

    /// <summary>Alle Rollen; braucht <c>vorgang.alle.sehen</c>.</summary>
    Alle,
}

/// <summary>Welcher Stand der Aufgaben gezeigt wird.</summary>
public enum Aufgabenstand
{
    Offen,
    Zurueckgestellt,
    Abgeschlossen,
}

/// <summary>
/// Zeile der Aufgabenliste. <paramref name="Objekt"/> und <paramref name="Text"/> sind null, wenn es das Objekt nicht mehr gibt oder der
/// Benutzer genau dieses nicht sehen darf; <paramref name="Objekt"/> ist leer bei einer Aufgabe ohne Objekt. <paramref name="Transaktion"/> öffnet das Objekt,
/// <paramref name="Rueckfrage"/> ist die Rückfrage dahinter, <paramref name="Vertretung"/> heißt: Sie gehört jemandem, den der Benutzer vertritt.
/// </summary>
public sealed record Aufgabenzeile(Guid Id, string Typ, string TypBezeichnung, string Schluessel, string? Objekt, string? Transaktion, string? Text, bool VomSystem,
    string Rolle, string? Zustaendig, bool Meine, DateTimeOffset Frist, bool Ueberfaellig, Aufgabenstatus Status, DateTimeOffset? WiedervorlageAm,
    int Eskalationsstufe, string? EskalationsRolle, DateTimeOffset ErstelltAm, DateTimeOffset? ErledigtAm, string? ErledigtVon, int Version, DateOnly? Bedarf = null, Guid? Rueckfrage = null, bool Vertretung = false);

public sealed record Verlaufszeile(Guid Id, DateTimeOffset Zeit, string Art, string Wer, bool VomSystem, string? Text);

/// <summary>Aufgabe mit Verlauf (neueste zuerst). <paramref name="ErledigtSichSobald"/>: wodurch das System sie selbst abschließt.</summary>
public sealed record Aufgabendetail(Aufgabenzeile Aufgabe, string? ErledigtSichSobald, bool Bearbeitbar, IReadOnlyList<Verlaufszeile> Verlauf);

public sealed record Aufgabenzaehler(int Offen, int Ueberfaellig);

/// <summary>Aktion an einer Aufgabe. <paramref name="Bis"/> beim Zurückstellen; <paramref name="Rolle"/> oder <paramref name="Person"/> beim Weitergeben.</summary>
public sealed record Aufgabeneingabe(int Version, string? Kommentar = null, DateOnly? Bis = null, string? Rolle = null, Guid? Person = null);

public sealed record Empfaengerperson(Guid Id, string Name, IReadOnlyList<string> Rollen);

/// <summary>An wen eine Aufgabe gehen kann: nur wer Aufgaben und das Objekt sehen darf.</summary>
public sealed record Empfaengerliste(IReadOnlyList<string> Rollen, IReadOnlyList<Empfaengerperson> Personen);

/// <summary>Arbeitsvorrat (SBWP) unter <c>/api/vorgang/aufgaben</c>.</summary>
internal static class AufgabenEndpunkte
{
    private const string Was = "Aufgabe";
    private const int VerlaufHoechstens = 200;

    private static readonly Listensortierung<AufgabeEintrag> Sortierung = new Listensortierung<AufgabeEintrag>("bedarf", a => a.Id)
        // Eine überschrittene Frist geht vor, auch wenn der Kunde die Ware erst später braucht.
        .Mit("bedarf", a => a.Frist < DateTimeOffset.UtcNow && a.Frist < a.Dringlich ? a.Frist : a.Dringlich, gleichstand: q => q.ThenBy(a => a.Frist).ThenBy(a => a.Typ).ThenBy(a => a.Objektschluessel))
        .Mit("frist", a => a.Frist, gleichstand: q => q.ThenBy(a => a.Typ).ThenBy(a => a.Objektschluessel))
        .Mit("typ", a => a.Typ)
        .Mit("schluessel", a => a.Objektschluessel)
        .Mit("rolle", a => a.Rolle)
        .Mit("zustaendig", a => a.Zustaendig, a => a.Zustaendig == null)
        .Mit("erstelltAm", a => a.ErstelltAm)
        .Mit("erledigtAm", a => a.ErledigtAm, a => a.ErledigtAm == null);

    public static void MapAufgaben(this RouteGroupBuilder api)
    {
        api.MapGet("/aufgaben", Liste).Seitenweise<Aufgabenzeile>(Sortierung).Berechtigung(VorgangBerechtigungen.AufgabeSehen).PrueftSelbst(VorgangBerechtigungen.AlleSehen);
        api.MapGet("/aufgaben/zaehler", Zaehler).Berechtigung(VorgangBerechtigungen.AufgabeSehen).Hintergrundabfrage();
        api.MapGet("/aufgaben/{id:guid}", Lesen).Berechtigung(VorgangBerechtigungen.AufgabeSehen);
        api.MapGet("/aufgaben/{id:guid}/aenderungen", Aenderungen).Berechtigung(VorgangBerechtigungen.AufgabeSehen);
        api.MapGet("/aufgaben/{id:guid}/empfaenger", Empfaenger).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapGet("/aufgaben/empfaenger", EmpfaengerVonHand).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben", Anlegen).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/annehmen", (Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, Rueckfragendienst r, CancellationToken ct) =>
            AktionAsync(id, e, z, Aufgabenaktion.Annehmen, false, async (a, _) => { await d.AnnehmenAsync(a); await r.VermerkenAsync(a, Beitragsart.Uebernommen, null, ct); return null; }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/kommentar", Kommentar).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/erledigen", (Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, Rueckfragendienst r, CancellationToken ct) =>
            AktionAsync(id, e, z, Aufgabenaktion.Erledigen, null, async (a, text) =>
            {
                if (await r.AufgabeErledigtAsync(a, ct) is { } hindernis)
                {
                    return Antworten.Ungueltig(Was, "status", hindernis);
                }
                d.VonHandErledigen(a, text);
                return null;
            }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/oeffnen", (Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, CancellationToken ct) =>
            AktionAsync(id, e, z, Aufgabenaktion.Oeffnen, false, async (a, text) =>
            {
                if (a.RueckfrageId is not null)
                {
                    return Antworten.Ungueltig(Was, "status", "Die Rückfrage ist erledigt. Wenn noch etwas offen ist, am Objekt eine neue stellen.");
                }
                await d.VonHandOeffnenAsync(a, text, ct);
                return null;
            }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/zurueckstellen", Zurueckstellen).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/weitergeben", Weitergeben).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
    }

    // ---------- Zugriff ----------

    /// <summary>
    /// Was der angemeldete Benutzer sehen darf. Jede Abfrage beginnt hier: Aufgaben ohne Leserecht am Objekt kommen in keiner Liste, keiner
    /// Zahl und keinem Einzelabruf vor.
    /// </summary>
    internal sealed class Zugriff(VorgangDbContext db, ModuleCatalog katalog, IBerechtigungen rechte, IBenutzerverzeichnis verzeichnis, IAktuellerBenutzer benutzer, IEnumerable<IObjektbezugAufloeser> aufloeser, TimeProvider zeit)
    {
        /// <summary>Eine Aufgabe von Hand ohne Objekt: Wer die Aufgabe sehen darf, sieht auch ihren Text.</summary>
        private static readonly Objektanzeige OhneObjekt = new("", null);

        private List<string>? _typen;
        private List<Guid>? _vertretene;
        private List<string>? _rollen;

        public VorgangDbContext Db => db;

        public DateTimeOffset Jetzt { get; } = zeit.GetUtcNow();

        public Guid Ich { get; } = benutzer.Id ?? Guid.Empty;

        public Task<bool> HatAsync(string recht, CancellationToken ct) => rechte.HatAsync(recht, ct);

        public Vorgangstyp Typ(string kennung) => katalog.Vorgangstypen[kennung];

        public async Task<List<string>> RollenAsync(CancellationToken ct) => _rollen ??= [.. await verzeichnis.MeineRollenAsync(ct)];

        /// <summary>Vorgangstypen, deren Objekte der Benutzer lesen darf.</summary>
        public async Task<List<string>> TypenAsync(CancellationToken ct)
        {
            if (_typen is null)
            {
                var schluessel = await rechte.SchluesselAsync(ct);
                _typen = [.. katalog.Vorgangstypen.Values.Where(t => schluessel.Contains(t.Sehen)).Select(t => t.Kennung)];
            }
            return _typen;
        }

        /// <summary>Alle Aufgaben, deren Objektart der Benutzer lesen darf.</summary>
        public async Task<IQueryable<AufgabeEintrag>> SichtbarAsync(CancellationToken ct)
        {
            var typen = await TypenAsync(ct);
            var bezuege = typen.Select(t => $"{t.Split('.')[0]}.{Typ(t).Objektart}").Distinct().ToList();
            return db.Aufgaben.Where(a => typen.Contains(a.Typ) && (a.BezugModul == null || bezuege.Contains(a.BezugModul + "." + a.BezugArt)));
        }

        /// <summary>Wen der Benutzer heute vertritt. Das erweitert nur, wessen Aufgaben er sieht, nie seine Rechte; es wirkt nicht über zwei Ecken.</summary>
        public async Task<List<Guid>> VertreteneAsync(CancellationToken ct)
        {
            if (_vertretene is null)
            {
                var (ich, heute) = (Ich, Betriebsuhr.Tag(Jetzt));
                _vertretene = await db.Vertretungen.AsNoTracking().Where(v => v.VertreterId == ich && v.Von <= heute && v.Bis >= heute).Select(v => v.PersonId).Distinct().ToListAsync(ct);
            }
            return _vertretene;
        }

        /// <summary>Recht, mit dem man Objekte dieser Art sieht; null, wenn kein Vorgangstyp die Art kennt.</summary>
        public string? Objektrecht(string? modul, string? objektart) =>
            modul is null or VorgangModule.Kennung ? null : katalog.Vorgangstypen.Values.FirstOrDefault(t => t.Objektart == objektart && t.Kennung.StartsWith(modul + ".", StringComparison.Ordinal))?.Sehen;

        /// <summary>Objekt für den Benutzer; null, wenn es keines gibt oder er es nicht sehen darf.</summary>
        public async Task<Objektanzeige?> ObjektAsync(string modul, string objektart, string schluessel, CancellationToken ct) =>
            aufloeser.FirstOrDefault(x => x.Modul == modul) is { } a ? (await a.AufloesenAsync(objektart, [schluessel], ct)).GetValueOrDefault(schluessel) : null;

        /// <summary>Mir zugeordnet oder an eine meiner Rollen, solange niemand anderes sie hat.</summary>
        public async Task<Expression<Func<AufgabeEintrag, bool>>> MeineAsync(CancellationToken ct)
        {
            var (ich, rollen, vertretene) = (Ich, await RollenAsync(ct), await VertreteneAsync(ct));
            return a => a.ZustaendigId == ich || (a.ZustaendigId != null && vertretene.Contains(a.ZustaendigId.Value))
                || (a.ZustaendigId == null && rollen.Contains(a.Rolle)) || (a.EskalationsRolle != null && rollen.Contains(a.EskalationsRolle));
        }

        public async Task<Expression<Func<AufgabeEintrag, bool>>> GruppeAsync(CancellationToken ct)
        {
            var (ich, rollen, vertretene) = (Ich, await RollenAsync(ct), await VertreteneAsync(ct));
            return a => a.ZustaendigId == ich || (a.ZustaendigId != null && vertretene.Contains(a.ZustaendigId.Value)) || a.AngelegtVonId == ich
                || (!a.Persoenlich && rollen.Contains(a.Rolle)) || (a.EskalationsRolle != null && rollen.Contains(a.EskalationsRolle));
        }

        /// <summary>Einzelne Aufgabe: eigene, die der eigenen Rollen oder mit <c>vorgang.alle.sehen</c> jede; sonst null.</summary>
        public async Task<AufgabeEintrag?> FindeAsync(Guid id, CancellationToken ct)
        {
            var abfrage = (await SichtbarAsync(ct)).Where(a => a.Id == id);
            if (!await HatAsync(VorgangBerechtigungen.AlleSehen, ct))
            {
                abfrage = abfrage.Where(await GruppeAsync(ct));
            }
            return await abfrage.FirstOrDefaultAsync(ct);
        }

        /// <summary>Zeilen mit Bezeichnung und Link; beides liefert das Modul des Objekts und prüft dabei die Rechte des Benutzers.</summary>
        public async Task<IReadOnlyList<Aufgabenzeile>> ZeilenAsync(IReadOnlyList<AufgabeEintrag> aufgaben, CancellationToken ct)
        {
            var meine = (await MeineAsync(ct)).Compile();
            var vertretene = await VertreteneAsync(ct);
            var anzeigen = new Dictionary<(string Modul, string Art, string Schluessel), Objektanzeige>();
            foreach (var gruppe in aufgaben.GroupBy(Bezug))
            {
                if (aufloeser.FirstOrDefault(x => x.Modul == gruppe.Key.Modul) is not { } modul)
                {
                    continue;
                }
                foreach (var (schluessel, anzeige) in await modul.AufloesenAsync(gruppe.Key.Art, [.. gruppe.Select(a => a.Objektschluessel).Distinct()], ct))
                {
                    anzeigen[(gruppe.Key.Modul, gruppe.Key.Art, schluessel)] = anzeige;
                }
            }
            return [.. aufgaben.Select(a =>
            {
                var typ = Typ(a.Typ);
                var (modul, art) = Bezug(a);
                var o = modul == VorgangModule.Kennung ? OhneObjekt : anzeigen.GetValueOrDefault((modul, art, a.Objektschluessel));
                var offen = Aufgabenregeln.IstOffen(a.Status);
                return new Aufgabenzeile(a.Id, a.Typ, a.Titel ?? typ.Bezeichnung, a.Objektschluessel, o?.Bezeichnung, o?.Transaktion, o is null ? null : a.Text, a.Automatik is not null,
                    a.Rolle, a.Zustaendig, offen && meine(a), a.Frist, offen && a.Frist < Jetzt, a.Status, a.WiedervorlageAm, a.Eskalationsstufe, a.EskalationsRolle, a.ErstelltAm, a.ErledigtAm, a.ErledigtVon, a.Version, o is null ? null : a.Bedarf, a.RueckfrageId, offen && a.ZustaendigId is { } wer && wer != Ich && vertretene.Contains(wer));
            })];
        }

        private (string Modul, string Art) Bezug(AufgabeEintrag a) => a.BezugModul is { } modul ? (modul, a.BezugArt ?? "") : (a.Typ.Split('.')[0], Typ(a.Typ).Objektart);
    }

    // ---------- Lesen ----------

    /// <summary>Offen heißt: jetzt zu tun. Zurückgestellte erscheinen am Morgen ihrer Wiedervorlage von selbst wieder.</summary>
    internal static IQueryable<AufgabeEintrag> ImStand(IQueryable<AufgabeEintrag> abfrage, Aufgabenstand stand, DateTimeOffset jetzt) => stand switch
    {
        Aufgabenstand.Zurueckgestellt => abfrage.Where(a => a.Status == Aufgabenstatus.Zurueckgestellt && a.WiedervorlageAm > jetzt),
        Aufgabenstand.Abgeschlossen => abfrage.Where(a => a.Status == Aufgabenstatus.Erledigt || a.Status == Aufgabenstatus.Zurueckgezogen),
        _ => abfrage.Where(a => a.Status == Aufgabenstatus.Offen || a.Status == Aufgabenstatus.InArbeit || (a.Status == Aufgabenstatus.Zurueckgestellt && a.WiedervorlageAm <= jetzt)),
    };

    internal static IQueryable<AufgabeEintrag> ImZeitraum(IQueryable<AufgabeEintrag> abfrage, Faelligkeit? faellig, Zeitgrenzen g) => faellig switch
    {
        Faelligkeit.Ueberfaellig => abfrage.Where(a => a.Frist < g.Jetzt),
        Faelligkeit.Heute => abfrage.Where(a => a.Frist >= g.Jetzt && a.Frist < g.Morgen),
        Faelligkeit.Woche => abfrage.Where(a => a.Frist >= g.Jetzt && a.Frist < g.NaechsteWoche),
        _ => abfrage,
    };

    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, Aufgabensicht? sicht, Aufgabenstand? stand, Faelligkeit? faellig, string? bei, Zugriff z, IServiceProvider dienste, CancellationToken ct)
    {
        var s = sicht ?? Aufgabensicht.Meine;
        if (s == Aufgabensicht.Alle && !await z.HatAsync(VorgangBerechtigungen.AlleSehen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, VorgangBerechtigungen.AlleSehen);
        }
        var alle = ImStand((await z.SichtbarAsync(ct)).AsNoTracking(), stand ?? Aufgabenstand.Offen, z.Jetzt);
        alle = s switch
        {
            Aufgabensicht.Alle => alle,
            Aufgabensicht.Gruppe => alle.Where(await z.GruppeAsync(ct)),
            _ => alle.Where(await z.MeineAsync(ct)),
        };
        if (anfrage.NurNummern is { Count: > 0 } nummern)
        {
            alle = alle.Where(a => nummern.Contains(a.Objektschluessel));
        }
        var gefiltert = ImZeitraum(alle, faellig, Zeitgrenzen.Zu(z.Jetzt));
        if (!string.IsNullOrWhiteSpace(bei))
        {
            gefiltert = gefiltert.Where(a => (a.Zustaendig ?? a.Rolle) == bei.Trim());
        }
        var treffer = Suchtext.Woerter(anfrage.Suche).Aggregate(gefiltert, (q, wort) => q.Where(Suchfilter.InSpalte<AufgabeEintrag>(wort, a => a.Suche)));
        // Abgeschlossene: ohne Wunsch des Benutzers die jüngsten zuerst.
        var seite = await treffer.SeiteAsync(alle, anfrage, Sortierung, q => q, ct, stand == Aufgabenstand.Abgeschlossen ? q => q.OrderByDescending(a => a.ErledigtAm) : null);
        return Results.Ok(seite.Mit(await z.ZeilenAsync(seite.Zeilen, ct)));
    }

    private static async Task<IResult> Zaehler(Zugriff z, CancellationToken ct)
    {
        var jetzt = z.Jetzt;
        var zahlen = await ImStand((await z.SichtbarAsync(ct)).AsNoTracking(), Aufgabenstand.Offen, jetzt).Where(await z.MeineAsync(ct))
            .GroupBy(_ => 1).Select(g => new { Offen = g.Count(), Ueberfaellig = g.Count(a => a.Frist < jetzt) }).FirstOrDefaultAsync(ct);
        return Results.Ok(new Aufgabenzaehler(zahlen?.Offen ?? 0, zahlen?.Ueberfaellig ?? 0));
    }

    private static async Task<IResult> Lesen(Guid id, Zugriff z, CancellationToken ct) =>
        await z.FindeAsync(id, ct) is { } a ? Results.Ok(await DetailAsync(a, z, ct)) : Antworten.NichtGefunden();

    private static async Task<Aufgabendetail> DetailAsync(AufgabeEintrag a, Zugriff z, CancellationToken ct)
    {
        var zeile = (await z.ZeilenAsync([a], ct))[0];
        // Ohne Sicht auf das Objekt verrät auch der Verlauf nichts: er wiederholt den Text und die Kommentare dazu.
        var verlauf = zeile.Objekt is null ? [] : await z.Db.Verlauf.AsNoTracking().Where(v => v.AufgabeId == a.Id).OrderByDescending(v => v.Zeit).ThenByDescending(v => v.Id).Take(VerlaufHoechstens).ToListAsync(ct);
        return new(zeile, z.Typ(a.Typ).ErledigtSichSobald, await z.HatAsync(VorgangBerechtigungen.AufgabeBearbeiten, ct),
            [.. verlauf.Select(v => new Verlaufszeile(v.Id, v.Zeit, v.Art.ToString(), v.Wer, v.VomSystem, v.Text))]);
    }

    private static async Task<IResult> Aenderungen(Guid id, Zugriff z, IBerechtigungen rechte, CancellationToken ct) =>
        await z.FindeAsync(id, ct) is { } a && (await z.ZeilenAsync([a], ct))[0].Objekt is not null
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(z.Db, new AenderungFilter(Was, id.ToString()), rechte, ct))
            : Antworten.NichtGefunden();

    // ---------- Aktionen ----------

    /// <summary>
    /// Gemeinsamer Ablauf: finden, Version, Regel, Kommentar, ausführen, sichern. <paramref name="kommentarPflicht"/> null: Pflicht, wenn
    /// sich die Aufgabe sonst selbst erledigt.
    /// </summary>
    private static async Task<IResult> AktionAsync(Guid id, Aufgabeneingabe e, Zugriff z, Aufgabenaktion aktion, bool? kommentarPflicht, Func<AufgabeEintrag, string?, Task<IResult?>> ausfuehren, CancellationToken ct)
    {
        if (await z.FindeAsync(id, ct) is not { } a)
        {
            return Antworten.NichtGefunden();
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (Aufgabenregeln.Hindernis(aktion, a.Status, a.VomSystemAbgeschlossen) is { } hindernis)
        {
            return Antworten.Ungueltig(Was, "status", hindernis);
        }
        if (Aufgabenregeln.Kommentarfehler(e.Kommentar, kommentarPflicht ?? z.Typ(a.Typ).ErledigtSichSobald is not null, "Die Begründung") is { } fehler)
        {
            return Antworten.Ungueltig(Was, "kommentar", fehler);
        }
        return await ausfuehren(a, string.IsNullOrWhiteSpace(e.Kommentar) ? null : e.Kommentar.Trim()) ?? await SichernAsync(a, z, ct);
    }

    private static async Task<IResult> SichernAsync(AufgabeEintrag a, Zugriff z, CancellationToken ct)
    {
        try
        {
            await z.Db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Antworten.Konflikt(Was, null);
        }
        return Results.Ok(await DetailAsync(a, z, ct));
    }

    private static async Task<IResult> Kommentar(Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, CancellationToken ct)
    {
        if (await z.FindeAsync(id, ct) is not { } a)
        {
            return Antworten.NichtGefunden();
        }
        // Ohne Versionsprüfung: ein Kommentar überschreibt nichts, auch wenn die Aufgabe sich inzwischen geändert hat.
        if (Aufgabenregeln.Kommentarfehler(e.Kommentar, true, "Der Kommentar") is { } fehler)
        {
            return Antworten.Ungueltig(Was, "kommentar", fehler);
        }
        if (a.RueckfrageId is not null)
        {
            return Antworten.Ungueltig(Was, "kommentar", "Bitte an der Rückfrage antworten oder nachfragen; dort lesen es alle Beteiligten.");
        }
        d.Kommentieren(a, e.Kommentar!.Trim());
        return await SichernAsync(a, z, ct);
    }

    private static Task<IResult> Zurueckstellen(Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, Rueckfragendienst r, Vorgangsvorgaben vorgaben, CancellationToken ct) =>
        AktionAsync(id, e, z, Aufgabenaktion.Zurueckstellen, true, async (a, grund) =>
        {
            var heute = (await vorgaben.ArbeitszeitAsync(ct)).Tag(z.Jetzt);
            if (e.Bis is not { } bis || bis <= heute || bis > heute.AddYears(1))
            {
                return Antworten.Ungueltig(Was, "bis", "Einen Tag ab morgen und höchstens ein Jahr voraus wählen.");
            }
            await d.ZurueckstellenAsync(a, bis, grund!, ct);
            await r.VermerkenAsync(a, Beitragsart.Zurueckgestellt, $"Bis {bis:dd.MM.yyyy}: {grund}", ct);
            return null;
        }, ct);

    /// <summary>Wer eine Aufgabe dieses Typs bekommen kann; <paramref name="zusatzrecht"/> gilt zusätzlich: das Recht am Objekt einer Aufgabe von Hand oder das Antwortrecht einer Rückfrage.</summary>
    internal static async Task<Empfaengerliste> EmpfaengerAsync(Vorgangstyp typ, string? zusatzrecht, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        string[] noetig = [typ.Sehen, VorgangBerechtigungen.AufgabeBearbeiten, .. zusatzrecht is null ? [] : new[] { zusatzrecht }];
        var alle = await verzeichnis.RollenAsync(ct);
        var rollen = alle.ToDictionary(r => r.Name, r => r.Schluessel);
        // Die Rechte dürfen aus verschiedenen Rollen derselben Person stammen.
        var personen = (await verzeichnis.PersonenAsync(ct)).Where(p =>
        {
            var schluessel = p.Rollen.Where(rollen.ContainsKey).SelectMany(r => rollen[r]).ToHashSet(StringComparer.Ordinal);
            return noetig.All(schluessel.Contains);
        });
        return new([.. alle.Where(r => noetig.All(r.Schluessel.Contains)).Select(r => r.Name)], [.. personen.Select(p => new Empfaengerperson(p.Id, p.Name, p.Rollen))]);
    }

    /// <summary>Kann die Rolle für diesen Typ zuständig sein?</summary>
    internal static bool Geeignet(Rolleninfo rolle, Vorgangstyp typ) => Bearbeitet(rolle, typ) && (typ.Rueckfrage?.Antwortrecht is not { } recht || rolle.Schluessel.Contains(recht));

    /// <summary>Hat die Rolle eine Aufgabenliste und sieht das Objekt?</summary>
    internal static bool Bearbeitet(Rolleninfo rolle, Vorgangstyp typ) => rolle.Schluessel.Contains(typ.Sehen) && rolle.Schluessel.Contains(VorgangBerechtigungen.AufgabeBearbeiten);

    /// <summary>Weitergeben geht nur an jemanden, der die Rückfrage auch beantworten darf; die Aufgabe beim Fragenden braucht das nicht.</summary>
    private static string? Zusatzrecht(AufgabeEintrag a, Zugriff z) => Rueckfragendienst.BeimEmpfaenger(a) ? z.Typ(a.Typ).Rueckfrage?.Antwortrecht : z.Objektrecht(a.BezugModul, a.BezugArt);

    private static async Task<IResult> Empfaenger(Guid id, Zugriff z, IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
        await z.FindeAsync(id, ct) is { } a ? Results.Ok(await EmpfaengerAsync(z.Typ(a.Typ), Zusatzrecht(a, z), verzeichnis, ct)) : Antworten.NichtGefunden();

    private static Task<IResult> Weitergeben(Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, Rueckfragendienst r, IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
        AktionAsync(id, e, z, Aufgabenaktion.Weitergeben, false, async (a, kommentar) =>
        {
            if (e.Rolle is null == e.Person is null)
            {
                return Antworten.Ungueltig(Was, "empfaenger", "Eine Rolle oder eine Person wählen.");
            }
            var erlaubt = await EmpfaengerAsync(z.Typ(a.Typ), Zusatzrecht(a, z), verzeichnis, ct);
            var person = e.Person is { } p ? erlaubt.Personen.FirstOrDefault(x => x.Id == p) : null;
            if (e.Rolle is not null ? !erlaubt.Rollen.Contains(e.Rolle) : person is null)
            {
                return Antworten.Ungueltig(Was, "empfaenger", "Der Empfänger darf diese Aufgabe oder das Objekt dazu nicht sehen.");
            }
            d.Weitergeben(a, e.Rolle, person is null ? null : new Personeninfo(person.Id, person.Name, person.Rollen), kommentar);
            await r.VermerkenAsync(a, Beitragsart.Weitergegeben, $"An {person?.Name ?? $"„{a.Rolle}“"}{(kommentar is null ? "." : $": {kommentar}")}", ct);
            return null;
        }, ct);

    // ---------- Von Hand ----------

    private static async Task<IResult> EmpfaengerVonHand(string? modul, string? objektart, Zugriff z, IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
        modul is not null && z.Objektrecht(modul, objektart) is null ? Antworten.ObjektNichtGefunden()
            : Results.Ok(await EmpfaengerAsync(z.Typ(Handaufgabe.Kennung), z.Objektrecht(modul, objektart), verzeichnis, ct));

    private static async Task<IResult> Anlegen(Handeingabe e, Zugriff z, Aufgabendienst d, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        const string was = "Aufgabe";
        var schon = await z.Db.Aufgaben.AsNoTracking().FirstOrDefaultAsync(a => a.Typ == Handaufgabe.Kennung && a.Anlass == e.Eingabe.ToString(), ct);
        if (schon is not null)
        {
            // Dieselbe Eingabe noch einmal: Die erste Antwort kam nicht an.
            return schon.AngelegtVonId == z.Ich ? Results.Ok(await DetailAsync(schon, z, ct)) : Antworten.NichtGefunden();
        }
        var fehler = new Dictionary<string, string>();
        var heute = Betriebsuhr.Tag(z.Jetzt);
        if (e.Eingabe == Guid.Empty)
        {
            fehler["eingabe"] = "Die Kennung der Eingabe fehlt.";
        }
        if (string.IsNullOrWhiteSpace(e.Text) || e.Text.Trim().Length > Aufgabenregeln.TextMaxLaenge)
        {
            fehler["text"] = string.IsNullOrWhiteSpace(e.Text) ? "Bitte schreiben, was zu tun ist." : $"Höchstens {Aufgabenregeln.TextMaxLaenge} Zeichen.";
        }
        if (e.Frist is { } f && (f < heute || f > heute.AddYears(1)))
        {
            fehler["frist"] = "Einen Tag ab heute und höchstens ein Jahr voraus wählen.";
        }
        if (e.Modul is not null && (z.Objektrecht(e.Modul, e.Objektart) is not { } recht || !await z.HatAsync(recht, ct) || await z.ObjektAsync(e.Modul, e.Objektart ?? "", e.Schluessel ?? "", ct) is null))
        {
            return Antworten.ObjektNichtGefunden();
        }
        var erlaubt = await EmpfaengerAsync(z.Typ(Handaufgabe.Kennung), z.Objektrecht(e.Modul, e.Objektart), verzeichnis, ct);
        var person = e.Rolle is not null ? null : erlaubt.Personen.FirstOrDefault(p => p.Id == (e.Person ?? z.Ich));
        if ((e.Rolle is not null && e.Person is not null) || (e.Rolle is null ? person is null : !erlaubt.Rollen.Contains(e.Rolle)))
        {
            fehler["empfaenger"] = "Der Empfänger darf Aufgaben oder das Objekt dazu nicht sehen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(was, fehler);
        }
        var a = await d.StellenAsync(Handaufgabe.Kennung, e.Modul is null ? "" : e.Schluessel!, e.Eingabe.ToString(), Handaufgabe.Vorgangstyp.Bezeichnung, e.Text!.Trim(),
            e.Rolle ?? person!.Rollen.FirstOrDefault(erlaubt.Rollen.Contains) ?? (person!.Rollen is [var erste, ..] ? erste : ""), person is null ? null : new(person.Id, person.Name, person.Rollen), e.Frist, person is null, ct);
        (a.BezugModul, a.BezugArt, a.AngelegtVonId, a.Persoenlich) = (e.Modul, e.Modul is null ? null : e.Objektart, z.Ich, person is not null);
        try
        {
            await z.Db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            z.Db.ChangeTracker.Clear();
            return await Anlegen(e, z, d, verzeichnis, ct);
        }
        return Results.Ok(await DetailAsync(a, z, ct));
    }
}

/// <summary>Neue Aufgabe von Hand. Ohne <paramref name="Rolle"/> und <paramref name="Person"/> für den Benutzer selbst, ohne <paramref name="Modul"/> ohne Objekt.</summary>
/// <param name="Eingabe">Kennung des Browsers: doppelt gesendet zählt einmal.</param>
public sealed record Handeingabe(Guid Eingabe, string? Text, string? Rolle = null, Guid? Person = null, DateOnly? Frist = null, string? Modul = null, string? Objektart = null, string? Schluessel = null);

/// <summary>Aufgaben, die ein Mensch für sich oder andere anlegt; der einzige Typ dieses Moduls.</summary>
internal static class Handaufgabe
{
    public const string Kennung = "vorgang.aufgabe.hand";

    public static Vorgangstyp Vorgangstyp { get; } = new(Kennung, "Von Hand angelegt", "Aufgabe", VorgangBerechtigungen.AufgabeSehen, Systemrollen.Arbeitsvorbereitung) { EskalationStunden = 0 };
}
