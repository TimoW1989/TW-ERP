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
/// Benutzer genau dieses nicht sehen darf. <paramref name="Transaktion"/> öffnet das Objekt.
/// </summary>
public sealed record Aufgabenzeile(Guid Id, string Typ, string TypBezeichnung, string Schluessel, string? Objekt, string? Transaktion, string? Text, bool VomSystem,
    string Rolle, string? Zustaendig, bool Meine, DateTimeOffset Frist, bool Ueberfaellig, Aufgabenstatus Status, DateTimeOffset? WiedervorlageAm,
    int Eskalationsstufe, string? EskalationsRolle, DateTimeOffset ErstelltAm, DateTimeOffset? ErledigtAm, string? ErledigtVon, int Version, DateOnly? Bedarf = null);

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
        api.MapPost("/aufgaben/{id:guid}/annehmen", (Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, CancellationToken ct) =>
            AktionAsync(id, e, z, Aufgabenaktion.Annehmen, false, async (a, _) => { await d.AnnehmenAsync(a); return null; }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/kommentar", Kommentar).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/erledigen", (Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, CancellationToken ct) =>
            AktionAsync(id, e, z, Aufgabenaktion.Erledigen, null, (a, text) => { d.VonHandErledigen(a, text); return Task.FromResult<IResult?>(null); }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
        api.MapPost("/aufgaben/{id:guid}/oeffnen", (Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, CancellationToken ct) =>
            AktionAsync(id, e, z, Aufgabenaktion.Oeffnen, false, async (a, text) => { await d.VonHandOeffnenAsync(a, text, ct); return null; }, ct)).Berechtigung(VorgangBerechtigungen.AufgabeBearbeiten);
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
        private List<string>? _typen;
        private List<string>? _rollen;

        public VorgangDbContext Db => db;

        public DateTimeOffset Jetzt { get; } = zeit.GetUtcNow();

        public Guid Ich { get; } = benutzer.Id ?? Guid.Empty;

        public Task<bool> HatAsync(string recht, CancellationToken ct) => rechte.HatAsync(recht, ct);

        public Vorgangstyp Typ(string kennung) => katalog.Vorgangstypen[kennung];

        public async Task<List<string>> RollenAsync(CancellationToken ct) => _rollen ??= [.. await verzeichnis.MeineRollenAsync(ct)];

        /// <summary>Alle Aufgaben, deren Objektart der Benutzer lesen darf.</summary>
        public async Task<IQueryable<AufgabeEintrag>> SichtbarAsync(CancellationToken ct)
        {
            if (_typen is null)
            {
                var schluessel = await rechte.SchluesselAsync(ct);
                _typen = [.. katalog.Vorgangstypen.Values.Where(t => schluessel.Contains(t.Sehen)).Select(t => t.Kennung)];
            }
            var typen = _typen;
            return db.Aufgaben.Where(a => typen.Contains(a.Typ));
        }

        /// <summary>Mir zugeordnet oder an eine meiner Rollen, solange niemand anderes sie hat.</summary>
        public async Task<Expression<Func<AufgabeEintrag, bool>>> MeineAsync(CancellationToken ct)
        {
            var (ich, rollen) = (Ich, await RollenAsync(ct));
            return a => a.ZustaendigId == ich || (a.ZustaendigId == null && rollen.Contains(a.Rolle)) || (a.EskalationsRolle != null && rollen.Contains(a.EskalationsRolle));
        }

        public async Task<Expression<Func<AufgabeEintrag, bool>>> GruppeAsync(CancellationToken ct)
        {
            var (ich, rollen) = (Ich, await RollenAsync(ct));
            return a => a.ZustaendigId == ich || rollen.Contains(a.Rolle) || (a.EskalationsRolle != null && rollen.Contains(a.EskalationsRolle));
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
            var anzeigen = new Dictionary<(string Modul, string Art, string Schluessel), Objektanzeige>();
            foreach (var gruppe in aufgaben.GroupBy(a => (Modul: a.Typ.Split('.')[0], Typ(a.Typ).Objektart)))
            {
                if (aufloeser.FirstOrDefault(x => x.Modul == gruppe.Key.Modul) is not { } modul)
                {
                    continue;
                }
                foreach (var (schluessel, anzeige) in await modul.AufloesenAsync(gruppe.Key.Objektart, [.. gruppe.Select(a => a.Objektschluessel).Distinct()], ct))
                {
                    anzeigen[(gruppe.Key.Modul, gruppe.Key.Objektart, schluessel)] = anzeige;
                }
            }
            return [.. aufgaben.Select(a =>
            {
                var typ = Typ(a.Typ);
                var o = anzeigen.GetValueOrDefault((a.Typ.Split('.')[0], typ.Objektart, a.Objektschluessel));
                var offen = Aufgabenregeln.IstOffen(a.Status);
                return new Aufgabenzeile(a.Id, a.Typ, a.Titel ?? typ.Bezeichnung, a.Objektschluessel, o?.Bezeichnung, o?.Transaktion, o is null ? null : a.Text, a.Automatik is not null,
                    a.Rolle, a.Zustaendig, offen && meine(a), a.Frist, offen && a.Frist < Jetzt, a.Status, a.WiedervorlageAm, a.Eskalationsstufe, a.EskalationsRolle, a.ErstelltAm, a.ErledigtAm, a.ErledigtVon, a.Version, o is null ? null : a.Bedarf);
            })];
        }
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
        d.Kommentieren(a, e.Kommentar!.Trim());
        return await SichernAsync(a, z, ct);
    }

    private static Task<IResult> Zurueckstellen(Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, Vorgangsvorgaben vorgaben, CancellationToken ct) =>
        AktionAsync(id, e, z, Aufgabenaktion.Zurueckstellen, true, async (a, grund) =>
        {
            var heute = (await vorgaben.ArbeitszeitAsync(ct)).Tag(z.Jetzt);
            if (e.Bis is not { } bis || bis <= heute || bis > heute.AddYears(1))
            {
                return Antworten.Ungueltig(Was, "bis", "Einen Tag ab morgen und höchstens ein Jahr voraus wählen.");
            }
            await d.ZurueckstellenAsync(a, bis, grund!, ct);
            return null;
        }, ct);

    private static async Task<Empfaengerliste> EmpfaengerAsync(Vorgangstyp typ, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        var alle = await verzeichnis.RollenAsync(ct);
        var rollen = alle.ToDictionary(r => r.Name, r => r.Schluessel);
        // Beide Rechte dürfen aus verschiedenen Rollen derselben Person stammen.
        var personen = (await verzeichnis.PersonenAsync(ct)).Where(p =>
        {
            var schluessel = p.Rollen.Where(rollen.ContainsKey).SelectMany(r => rollen[r]).ToHashSet(StringComparer.Ordinal);
            return schluessel.Contains(typ.Sehen) && schluessel.Contains(VorgangBerechtigungen.AufgabeBearbeiten);
        });
        return new([.. alle.Where(r => Geeignet(r, typ)).Select(r => r.Name)], [.. personen.Select(p => new Empfaengerperson(p.Id, p.Name, p.Rollen))]);
    }

    internal static bool Geeignet(Rolleninfo rolle, Vorgangstyp typ) => rolle.Schluessel.Contains(typ.Sehen) && rolle.Schluessel.Contains(VorgangBerechtigungen.AufgabeBearbeiten);

    private static async Task<IResult> Empfaenger(Guid id, Zugriff z, IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
        await z.FindeAsync(id, ct) is { } a ? Results.Ok(await EmpfaengerAsync(z.Typ(a.Typ), verzeichnis, ct)) : Antworten.NichtGefunden();

    private static Task<IResult> Weitergeben(Guid id, Aufgabeneingabe e, Zugriff z, Aufgabendienst d, IBenutzerverzeichnis verzeichnis, CancellationToken ct) =>
        AktionAsync(id, e, z, Aufgabenaktion.Weitergeben, false, async (a, kommentar) =>
        {
            if (e.Rolle is null == e.Person is null)
            {
                return Antworten.Ungueltig(Was, "empfaenger", "Eine Rolle oder eine Person wählen.");
            }
            var erlaubt = await EmpfaengerAsync(z.Typ(a.Typ), verzeichnis, ct);
            var person = e.Person is { } p ? erlaubt.Personen.FirstOrDefault(x => x.Id == p) : null;
            if (e.Rolle is not null ? !erlaubt.Rollen.Contains(e.Rolle) : person is null)
            {
                return Antworten.Ungueltig(Was, "empfaenger", "Der Empfänger darf diese Aufgabe oder das Objekt dazu nicht sehen.");
            }
            d.Weitergeben(a, e.Rolle, person is null ? null : new Personeninfo(person.Id, person.Name, person.Rollen), kommentar);
            return null;
        }, ct);
}
