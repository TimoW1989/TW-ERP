using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Dms.Contracts;
using TwErp.Druck.Contracts;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Angebote (VA21–VA23) unter <c>/api/angebot/angebote</c>.</summary>
internal static class AngebotEndpunkte
{
    public const string Was = AngebotEintrag.Art;

    private const int ZieleMax = 10;

    public static void MapAngebote(this RouteGroupBuilder api)
    {
        api.MapGet("/stamm", async (Angebotsdienst dienst, CancellationToken ct) => Results.Ok(new { Einheiten = await dienst.AuswahlAsync(ct), Preisrechnung.Preiseinheiten })).Berechtigung(AngebotBerechtigungen.Sehen);
        api.MapGet("/kalkulationen/{nummer:int}/ziele", Kalkulationsziele).Berechtigung(AngebotBerechtigungen.Sehen);
        var g = api.MapGroup("/angebote");
        g.MapGet("", Suchen).Seitenweise<AngebotZeile>(Sortierung).Berechtigung(AngebotBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(AngebotBerechtigungen.Anlegen).PrueftSelbst(AngebotBerechtigungen.PreisAendern).ZweiVerbindungen();
        g.MapGet("/nummer/{nummer}", NachNummer).Berechtigung(AngebotBerechtigungen.Sehen);
        g.MapGet("/{id:guid}", LesenAsync).Berechtigung(AngebotBerechtigungen.Sehen);
        g.MapPut("/{id:guid}", Aendern).Berechtigung(AngebotBerechtigungen.Aendern).PrueftSelbst(AngebotBerechtigungen.PreisAendern);
        g.MapPost("/{id:guid}/rechnen", Rechnen).Berechtigung(AngebotBerechtigungen.Aendern).PrueftSelbst(AngebotBerechtigungen.PreisAendern);
        g.MapPost("/{id:guid}/preise", PreiseNeu).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/kundendaten", Kundendaten).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/anfrageposition", Anfrageposition).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/kalkulation", AusKalkulation).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/positionen/{position:guid}/neue-kalkulation", NeueKalkulation).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/version", NeueVersion).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapPost("/{id:guid}/verwerfen", Verwerfen).Berechtigung(AngebotBerechtigungen.Aendern);
        g.MapGet("/{id:guid}/vorschau", Vorschau).Berechtigung(AngebotBerechtigungen.Sehen);
        g.MapPost("/{id:guid}/ausgeben", Ausgeben).Berechtigung(AngebotBerechtigungen.Ausgeben).ZweiVerbindungen();
        g.MapPost("/{id:guid}/versendet", Versendet).Berechtigung(AngebotBerechtigungen.Ausgeben);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(AngebotBerechtigungen.Sehen);
    }

    private static readonly Listensortierung<AngebotEintrag> Sortierung = new Listensortierung<AngebotEintrag>("-nummer", a => a.Id)
        .Mit("nummer", a => a.Nummer)
        .Mit("kunde", a => a.Kunde)
        .Mit("anfrage", a => a.Anfrage, a => a.Anfrage == null)
        .Mit("angebotsdatum", a => a.Angebotsdatum)
        .Mit("gueltigBis", a => a.GueltigBis)
        .Mit("angebotswert", a => a.Angebotswert)
        .Mit("versendetAm", a => a.VersendetAm, a => a.VersendetAm == null)
        .Mit("nachfassenAm", a => a.NachfassenAm ?? a.ErinnernAb, a => a.NachfassenAm == null && a.ErinnernAb == null)
        .Mit("geaendertAm", a => a.GeaendertAm);

    // ---- Lesen ----

    /// <summary>
    /// Versionen seitenweise; ohne <paramref name="status"/> nur laufende. <paramref name="anfrage"/>: Angebote zu dieser Anfrage in jedem Status. Verbirgt der Status Treffer der Suche, nennt die Antwort ihre Zahl;
    /// <paramref name="alleStaende"/> zeigt sie.
    /// </summary>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfragen, Angebotsstatus? status, bool? alleStaende, int? anfrage, string? kunde, Faelligkeit? faellig, string? bei, Nachfassfilter? nachfassen, AngebotDbContext db,
        IServiceProvider dienste, TimeProvider zeit, CancellationToken ct)
    {
        var alle = db.Angebote.AsNoTracking();
        var nummern = anfragen.NurNummern;
        var abfrage = nummern.Count > 0 ? alle.Where(a => nummern.Contains(a.Nummer)) : alle;
        var heute = Angebotsdienst.Heute();
        if (anfrage is { } n)
        {
            abfrage = abfrage.Where(a => a.Anfrage == n);
        }
        if (Angebotsregeln.Leer(kunde) is { } k)
        {
            IReadOnlyList<string> kunden = dienste.GetService<IKundenAuskunft>() is { } stamm && await stamm.LesenAsync(k, ct) is { } info ? [.. info.FruehereNummern.Append(info.Nummer).Append(k).Distinct()] : [k];
            abfrage = abfrage.Where(a => a.Partner != null && kunden.Contains(a.Partner));
        }
        var ohneSuche = Angebotsfristen.Bei(abfrage, bei);
        var aehnlich = Aehnlichsuche.Moeglich(anfragen.Suche) && !await Gesucht(ohneSuche, db, anfragen.Suche).AnyAsync(ct);
        abfrage = Gesucht(ohneSuche, db, anfragen.Suche, aehnlich);
        var jederStand = abfrage;
        abfrage = alleStaende == true ? abfrage
            : nachfassen is { } ansicht ? Ansicht(abfrage, ansicht, heute)
            : status is { } s ? abfrage.Where(a => a.Status == s)
            : anfrage is null && nummern.Count == 0 ? abfrage.Where(a => a.Status == Angebotsstatus.Entwurf || a.Status == Angebotsstatus.Freigegeben || a.Status == Angebotsstatus.Versendet || (a.RestOffen && a.GueltigBis >= heute)) : abfrage;
        abfrage = Angebotsfristen.ImZeitraum(abfrage, faellig, Zeitgrenzen.Zu(zeit.GetUtcNow()));
        async Task<(Listenseite<AngebotZeile> Seite, int Andere)> LesenAsync()
        {
            var seite = await abfrage.SeiteAsync(alle, anfragen, Sortierung, q => q.Select(a => new AngebotZeile(a.Id, a.Nummer, a.Versionsnummer, a.Kunde, a.Partner, a.Anfrage, a.Kundenreferenz, a.Status, a.Angebotsdatum,
            a.GueltigBis, a.Netto, a.Angebotswert, a.Waehrung, a.Betreuer, a.GeaendertAm,
            a.VersendetAm, a.Status == Angebotsstatus.Versendet || (a.RestOffen && a.GueltigBis >= heute) ? a.NachfassenAm ?? (a.Nachfassungen.Any(n => n.Tag >= a.ErinnernAb) ? null : a.ErinnernAb) : null,
            (a.Status == Angebotsstatus.Freigegeben || a.Status == Angebotsstatus.Versendet) && a.GueltigBis < heute,
            (a.Status == Angebotsstatus.Versendet || (a.RestOffen && a.GueltigBis >= heute)) && (a.NachfassenAm <= heute || (a.ErinnernAb <= heute && !a.Nachfassungen.Any(n => n.Tag >= a.ErinnernAb))), a.Freigabe,
            a.Nachfassungen.OrderByDescending(n => n.Zeit).Select(n => n.Text).FirstOrDefault(), a.Nachfassungen.Max(n => (DateTimeOffset?)n.Zeit), a.RestOffen && a.GueltigBis >= heute, null)), ct);
            return (seite, alleStaende != true && Suchtext.Woerter(anfragen.Suche).Count > 0 ? await jederStand.CountAsync(ct) - seite.Treffer : 0);
        }
        var (seite, andere) = aehnlich ? await Aehnlichsuche.MitSchwelleAsync(db, LesenAsync, ct) : await LesenAsync();
        var ids = seite.Zeilen.Select(z => z.Id).ToList();
        var offen = (await db.Angebote.AsNoTracking().Include(a => a.Positionen).Include(a => a.Mengenzeilen).AsSplitQuery().Where(a => ids.Contains(a.Id) && a.Positionen.Any(p => p.Antwort != null)).ToListAsync(ct))
            .ToDictionary(a => a.Id, a => a.OffenerWert());
        return Results.Ok(new Angebotsseite([.. seite.Zeilen.Select(z => z with { OffenerWert = offen.GetValueOrDefault(z.Id) })], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, andere, aehnlich && seite.Treffer + andere > 0));
    }

    /// <summary>Jedes Wort steht im Kopf oder an einer Position; die Treffer kommen je Tabelle über ihren Index und werden vereinigt.</summary>
    /// <param name="aehnlich">Verzeiht Mehrzahl und Tippfehler; nur in <see cref="Aehnlichsuche.MitSchwelleAsync"/>.</param>
    internal static IQueryable<AngebotEintrag> Gesucht(IQueryable<AngebotEintrag> abfrage, AngebotDbContext db, string? suche, bool aehnlich = false)
    {
        foreach (var wort in Suchtext.Woerter(suche))
        {
            // Die Position trägt keinen Mandanten; ihn setzt der Filter auf dem Kopf.
            var treffer = db.Angebote.Where(aehnlich ? Aehnlichsuche.InSpalte<AngebotEintrag>(wort, a => a.Suche) : Suchfilter.InSpalte<AngebotEintrag>(wort, a => a.Suche)).Select(a => a.Id)
                .Union(db.Set<PositionEintrag>().Where(aehnlich ? Aehnlichsuche.InSpalte<PositionEintrag>(wort, p => p.Suche) : Suchfilter.MitNummern<PositionEintrag>(wort, p => p.Suche)).Select(p => p.AngebotId));
            abfrage = abfrage.Where(a => treffer.Contains(a.Id));
        }
        return abfrage;
    }

    private static IQueryable<AngebotEintrag> Ansicht(IQueryable<AngebotEintrag> abfrage, Nachfassfilter ansicht, DateOnly heute) => ansicht switch
    {
        Nachfassfilter.Faellig => Nachfassaufgabe.Faellige(abfrage, heute),
        Nachfassfilter.NichtVersendet => abfrage.Where(a => a.Status == Angebotsstatus.Freigegeben),
        Nachfassfilter.Abgelaufen => abfrage.Where(a => (a.Status == Angebotsstatus.Freigegeben || a.Status == Angebotsstatus.Versendet) && a.GueltigBis < heute),
        Nachfassfilter.Freigabe => abfrage.Where(a => a.Status == Angebotsstatus.Entwurf && a.Freigabe == Freigabestatus.Angefordert),
        _ => abfrage.Where(a => a.Status == Angebotsstatus.Freigegeben || a.Status == Angebotsstatus.Versendet || (a.RestOffen && a.GueltigBis >= heute)),
    };

    /// <summary>Genannte Version, sonst die neueste, die nicht verworfen ist.</summary>
    private static async Task<IResult> NachNummer(string nummer, int? version, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct) =>
        await db.Angebote.Where(a => a.Nummer == nummer && (version == null || a.Versionsnummer == version))
            .OrderBy(a => a.Status == Angebotsstatus.Verworfen).ThenByDescending(a => a.Versionsnummer).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct) is { } id
            ? await LesenAsync(id, db, dienst, ct)
            : Results.Problem(title: "Angebot nicht gefunden", detail: $"Das Angebot {nummer}{(version is { } v ? $"/{v}" : "")} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> LesenAsync(Guid id, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct) =>
        await db.Angebote.AsNoTracking().Include(a => a.Positionen).Include(a => a.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(a => a.Id == id, ct) is { } a
            ? Results.Ok(await dienst.AusgabeAsync(a, ct)) : Antworten.NichtGefunden(Was, id);

    internal static Task<AngebotEintrag?> LadeAsync(AngebotDbContext db, Guid id, CancellationToken ct) =>
        db.Angebote.Include(a => a.Positionen).Include(a => a.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(a => a.Id == id, ct);

    // ---- Anlegen ----

    /// <summary>Angebot ohne Anfrage, etwa am Telefon oder aus der Preisauskunft: Kunde und, wenn schon bekannt, die ersten Positionen.</summary>
    private static async Task<IResult> OhneAnfrage(AnlegenEingabe e, AngebotDbContext db, INummernkreise nummern, IAktuellerBenutzer benutzer, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        KalkulationInfo? kalkulation = null;
        if (e.Kalkulation is { } gesucht)
        {
            (kalkulation, var hindernis) = await KalkulationAsync(gesucht, dienst, dienste, ct);
            if (hindernis is not null)
            {
                return hindernis;
            }
        }
        var (partner, name) = (Angebotsregeln.Leer(e.Partner), Angebotsregeln.Leer(e.Kunde));
        if (partner is null && name is null)
        {
            (partner, name) = (kalkulation?.Partner, Angebotsregeln.Leer(kalkulation?.Kunde));
        }
        Vorhabenbefund? befund = null;
        if (partner is null && name is null)
        {
            return Antworten.Ungueltig(Was, "kunde", "Bitte den Kunden wählen oder seinen Namen angeben.");
        }
        if (name?.Length > Angebotsregeln.KundeMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "kunde", $"Höchstens {Angebotsregeln.KundeMaxLaenge} Zeichen.");
        }
        if (partner is not null)
        {
            if (dienste.GetService<IKundenAuskunft>() is not { } kunden || await kunden.LesenAsync(partner, ct) is not { } info)
            {
                return Antworten.Ungueltig(Was, "partner", $"Den Kunden {partner} gibt es nicht.");
            }
            if ((befund = await kunden.PruefeAsync(partner, Vorhaben.Angebot, ct)).Zulaessigkeit == Zulaessigkeit.Gesperrt)
            {
                return Antworten.InVerwendung(Was, befund.Meldung ?? "Der Kunde ist gesperrt.", "lässt sich nicht anlegen");
            }
            name = info.Kurzname;
        }
        var a = Entwurf(await dienst.EinstellungAsync(ct), dienst);
        (a.BetreuerId, a.Betreuer) = (benutzer.Id, await dienst.PersonennameAsync(ct));
        await dienst.KundendatenAsync(a, partner, name!, ct);
        if (Eingabefehler(await dienst.ErstePositionenAsync(a, e.Positionen ?? [], ct), dienste) is { } fehler)
        {
            return fehler;
        }
        if (kalkulation is not null)
        {
            Angebotsdienst.PositionAusKalkulation(a, kalkulation);
            await dienst.RechnenAsync(a, ct);
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (kalkulation is not null && await SchonAngebotenAsync(db, a, kalkulation.Nummer, e.Trotzdem, dienst, ct) is { } schon)
        {
            return schon;
        }
        a.Nummer = (await nummern.NaechsteAsync(Angebotsregeln.Nummernkreis, ct)).Text;
        db.Angebote.Add(a);
        Sperrvermerk(db, a, befund, "Angelegt");
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Created($"/api/angebot/angebote/{a.Id}", await dienst.AusgabeAsync(a, ct));
    }

    /// <summary>Das Modul Kalkulation fehlt oder das Recht, Kalkulationen zu sehen; null = beides da.</summary>
    private static async Task<IResult?> OhneKalkulationAsync(IServiceProvider dienste, CancellationToken ct) =>
        dienste.GetService<IKalkulationAuskunft>() is null ? Antworten.InVerwendung(Was, "Das Modul Kalkulation ist nicht installiert.", "kann keine Kalkulation übernehmen")
        : await dienste.GetRequiredService<IBerechtigungen>().HatAsync(KalkulationRechte.KalkulationSehen, ct) ? null
        : Endpunktschutz.KeineBerechtigung(dienste, KalkulationRechte.KalkulationSehen, "Zum Übernehmen brauchen Sie das Recht, Kalkulationen zu sehen.");

    /// <summary>Freigegebene Kalkulation zum Übernehmen oder die Antwort, warum es nicht geht.</summary>
    private static async Task<(KalkulationInfo? Kalkulation, IResult? Hindernis)> KalkulationAsync(int nummer, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (await OhneKalkulationAsync(dienste, ct) is { } ohne)
        {
            return (null, ohne);
        }
        var (k, grund) = await dienst.FreigegebeneAsync(nummer, ct);
        return (k, grund is null ? null : Antworten.Ungueltig(Was, "kalkulation", grund));
    }

    /// <summary>Für „In Angebot übernehmen“ an der Kalkulation: ihr Kunde und seine Entwürfe.</summary>
    private static async Task<IResult> Kalkulationsziele(int nummer, string? partner, AngebotDbContext db, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (await OhneKalkulationAsync(dienste, ct) is { } hindernis)
        {
            return hindernis;
        }
        var (k, grund) = await dienst.FreigegebeneAsync(nummer, ct);
        if (k is null)
        {
            return Results.Ok(new Kalkulationsziel(grund, null, null, []));
        }
        var kunde = Angebotsregeln.Leer(partner) ?? k.Partner;
        IReadOnlyList<Entwurfsziel> entwuerfe = kunde is null ? [] : await db.Angebote.AsNoTracking()
            .Where(a => a.Partner == kunde && a.Status == Angebotsstatus.Entwurf && !a.Positionen.Any(p => p.Kalkulation == nummer)).OrderByDescending(a => a.GeaendertAm).Take(ZieleMax)
            .Select(a => new Entwurfsziel(a.Id, a.Nummer, a.Versionsnummer, a.Version, a.Positionen.Count, a.Kundenreferenz)).ToListAsync(ct);
        return Results.Ok(new Kalkulationsziel(null, kunde, k.Kunde, entwuerfe));
    }

    /// <summary>Rückfrage, bevor dieselbe Kalkulation demselben Kunden ein zweites Mal oder an ihrer Anfrage vorbei angeboten wird. Der zweite von zwei Klicks wartet hier und sieht das erste Angebot.</summary>
    private static async Task<IResult?> SchonAngebotenAsync(AngebotDbContext db, AngebotEintrag a, int kalkulation, bool trotzdem, Angebotsdienst dienst, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "kalkulation", kalkulation)}, 0))", ct);
        if (trotzdem)
        {
            return null;
        }
        List<string> warnungen = [];
        var (partner, kunde) = (a.Partner, a.Kunde);
        if (await db.Angebote.AsNoTracking().Where(x => (partner == null ? x.Partner == null && x.Kunde == kunde : x.Partner == partner) && x.Positionen.Any(p => p.Kalkulation == kalkulation)
                && (x.Status == Angebotsstatus.Entwurf || x.Status == Angebotsstatus.Freigegeben || x.Status == Angebotsstatus.Versendet))
                .OrderByDescending(x => x.ErstelltAm).Select(x => new { x.Nummer, x.Versionsnummer, x.Status }).FirstOrDefaultAsync(ct) is { } da)
        {
            warnungen.Add($"Kalkulation {kalkulation} steht für „{kunde}“ schon in Angebot {Angebotsregeln.Kennung(da.Nummer, da.Versionsnummer)} ({Angebotsregeln.Text(da.Status)}).");
        }
        if ((await dienst.KalkulationsstandAsync(kalkulation, ct))?.OffeneAnfragen is [var anfrage, ..])
        {
            warnungen.Add($"Sie gehört zur offenen Anfrage {anfrage}. Dort nimmt „Angebot anlegen“ alle Positionen und die Anfragenummer des Kunden mit.");
        }
        return warnungen.Count == 0 ? null : Results.Problem(title: "Trotzdem anlegen?", detail: string.Join(' ', warnungen), statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["warnungen"] = warnungen });
    }

    internal static AngebotEintrag Entwurf(EinstellungEintrag einstellung, Angebotsdienst dienst)
    {
        var (jetzt, heute) = (DateTimeOffset.UtcNow, Angebotsdienst.Heute());
        return new()
        {
            Id = Guid.CreateVersion7(),
            Versionsnummer = 1,
            Status = Angebotsstatus.Entwurf,
            Angebotsdatum = heute,
            GueltigBis = Angebotsregeln.GueltigBis(heute, einstellung.GueltigkeitTage),
            ErstelltVon = dienst.Benutzername,
            Bearbeiter = [dienst.Benutzername],
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
    }

    /// <summary>Angebot aus der Anfragemappe: Kopf, Positionen, Staffeln, Einmalkosten und Texte entstehen ohne eine Eingabe.</summary>
    private static async Task<IResult> Anlegen(AnlegenEingabe e, AngebotDbContext db, INummernkreise nummern, IAktuellerBenutzer benutzer, Angebotsdienst dienst, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.Anfrage is not { } anfrage)
        {
            return await OhneAnfrage(e, db, nummern, benutzer, dienst, dienste, ct);
        }
        if (dienste.GetService<IAnfragemappe>() is null)
        {
            return Antworten.InVerwendung(Was, "Das Modul Kalkulation ist nicht installiert; ohne Anfrage geht es mit dem Kunden.", "lässt sich nicht anlegen");
        }
        if (!await rechte.HatAsync(KalkulationRechte.AnfrageSehen, ct) || !await rechte.HatAsync(KalkulationRechte.KalkulationSehen, ct))
        {
            return Results.Problem(title: "Keine Berechtigung", detail: "Zum Anlegen brauchen Sie das Recht, Anfragen und Kalkulationen zu sehen.", statusCode: StatusCodes.Status403Forbidden);
        }
        if (await dienst.MappeAsync(anfrage, ct) is not { } mappe)
        {
            return Antworten.Ungueltig(Was, "anfrage", $"Die Anfrage {anfrage} gibt es nicht.");
        }
        if (mappe.Status is Mappenstatus.Verloren or Mappenstatus.Abgelehnt)
        {
            return Antworten.InVerwendung(Was, $"Die Anfrage {anfrage} ist {(mappe.Status == Mappenstatus.Verloren ? "verloren" : "abgelehnt")}. Zum Anbieten bitte zuerst wieder öffnen.", "lässt sich nicht anlegen");
        }
        if (!mappe.Positionen.Any(Mappenstand.Anbietbar))
        {
            return Antworten.Ungueltig(Was, "anfrage", $"In der Anfrage {anfrage} ist noch keine Position freigegeben{(mappe.Positionen.Count == 0 ? "" : ": " + string.Join(", ", mappe.Positionen.Take(10).Select(p => $"Pos. {p.Position} {Mappenstand.Text(p.Status)}")))}.");
        }
        Vorhabenbefund? befund = null;
        if (mappe.Partner is { } partner && dienste.GetService<IKundenAuskunft>() is { } kunden && (befund = await kunden.PruefeAsync(partner, Vorhaben.Angebot, ct)).Zulaessigkeit == Zulaessigkeit.Gesperrt)
        {
            return Antworten.InVerwendung(Was, befund.Meldung ?? "Der Kunde ist gesperrt.", "lässt sich nicht anlegen");
        }

        var einstellung = await dienst.EinstellungAsync(ct);
        var a = Entwurf(einstellung, dienst);
        (a.Anfrage, a.Kundenreferenz, a.Anfragedatum) = (mappe.Nummer, mappe.Kundenreferenz, mappe.Eingang <= a.Angebotsdatum ? mappe.Eingang : null);
        (a.BetreuerId, a.Betreuer) = (mappe.VertriebId ?? benutzer.Id, Angebotsdienst.Kurz(mappe.Vertrieb, Angebotsregeln.NameMaxLaenge) ?? await dienst.PersonennameAsync(ct));
        await dienst.KundendatenAsync(a, mappe.Partner, mappe.Kunde, ct);
        await dienst.KontaktAsync(a, ct);
        await dienst.PositionenAusMappeAsync(a, mappe, ct);
        await dienst.TexteAsync(a, ct);
        a.Steuersatz = Angebotsdienst.Steuersatz(einstellung, a.Steuerfall);
        await dienst.RechnenAsync(a, ct);

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zwei gleichzeitige Klicks (oder Bearbeiter) ergeben ein Angebot: Der zweite wartet und sieht das erste.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "anfrage", anfrage)}, 0))", ct);
        if (!e.Trotzdem && await db.Angebote.AsNoTracking().Where(x => x.Anfrage == anfrage && (x.Status == Angebotsstatus.Entwurf || x.Status == Angebotsstatus.Freigegeben || x.Status == Angebotsstatus.Versendet))
                .OrderByDescending(x => x.ErstelltAm).Select(x => new { x.Nummer, x.Versionsnummer, x.Status }).FirstOrDefaultAsync(ct) is { } vorhanden)
        {
            return Results.Problem(title: "Zu dieser Anfrage gibt es schon ein Angebot", detail: $"Angebot {Angebotsregeln.Kennung(vorhanden.Nummer, vorhanden.Versionsnummer)} ist {Angebotsregeln.Text(vorhanden.Status)}. Dort weiterarbeiten oder ausdrücklich ein zweites anlegen.",
                statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["angebot"] = vorhanden.Nummer });
        }
        a.Nummer = (await nummern.NaechsteAsync(Angebotsregeln.Nummernkreis, ct)).Text;
        db.Angebote.Add(a);
        Sperrvermerk(db, a, befund, "Angelegt");
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Created($"/api/angebot/angebote/{a.Id}", await dienst.AusgabeAsync(a, ct));
    }

    /// <summary>Wer trotz Sperre anbietet, hat die Warnung gesehen; das steht im Protokoll.</summary>
    internal static void Sperrvermerk(AngebotDbContext db, AngebotEintrag a, Vorhabenbefund? befund, string anlass)
    {
        if (befund is { Zulaessigkeit: Zulaessigkeit.Warnung, Meldung: { } meldung })
        {
            Aenderungsprotokoll.Hinweis(db, Was, a.Kennung, $"{anlass} trotz Warnung. {meldung}");
        }
    }

    // ---- Entwurf ändern ----

    private static async Task<IResult> Aendern(Guid id, AngebotEingabe e, AngebotDbContext db, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        return Unveraenderlich(a, id, e.Version) ?? Eingabefehler(await dienst.UebernehmenAsync(a!, e, ct), dienste) ?? await FertigAsync(db, a!, e.Version, dienst, ct);
    }

    /// <summary>Dieselbe Rechnung wie beim Sichern, ohne zu sichern: So zeigt der Bildschirm nie eine andere Summe als der Server.</summary>
    private static async Task<IResult> Rechnen(Guid id, AngebotEingabe e, AngebotDbContext db, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await db.Angebote.AsNoTracking().Include(x => x.Positionen).Include(x => x.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);
        return Unveraenderlich(a, id, e.Version) ?? Eingabefehler(await dienst.UebernehmenAsync(a!, e, ct), dienste) ?? Results.Ok(await dienst.AusgabeAsync(a!, ct, vorschau: true));
    }

    private static IResult? Eingabefehler((Dictionary<string, string> Fehler, bool PreisOhneRecht) ergebnis, IServiceProvider dienste) =>
        ergebnis.Fehler.Count > 0 ? Antworten.Ungueltig(Was, ergebnis.Fehler)
        : ergebnis.PreisOhneRecht ? Endpunktschutz.KeineBerechtigung(dienste, AngebotBerechtigungen.PreisAendern, $"Nicht gesichert: Preis, Nachlass oder freie Position geändert. Dafür fehlt das Recht „Nachlass und Preis von Hand, freie Positionen“ ({AngebotBerechtigungen.PreisAendern}).")
        : null;

    private static async Task<IResult> FertigAsync(AngebotDbContext db, AngebotEintrag a, int gelesen, Angebotsdienst dienst, CancellationToken ct)
    {
        await dienst.FreigabeNachAenderungAsync(a, ct);
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, gelesen);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(await dienst.AusgabeAsync(a, ct));
    }

    /// <summary>Anschrift, Ansprechpartner und Bedingungen noch einmal aus dem Kundenstamm; auch wenn der Kunde der Anfrage erst jetzt zugeordnet ist.</summary>
    private static async Task<IResult> Kundendaten(Guid id, KundendatenEingabe e, AngebotDbContext db, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        var mappe = a!.Partner is null && a.Anfrage is { } anfrage ? await dienst.MappeAsync(anfrage, ct) : null;
        if ((a.Partner ?? mappe?.Partner ?? Angebotsregeln.Leer(e.Partner)) is not { } partner)
        {
            return Antworten.InVerwendung(Was, a.Anfrage is null ? $"„{a.Kunde}“ ist noch keinem Kunden im Stamm zugeordnet. Bitte den Kunden wählen." : $"„{a.Kunde}“ ist in der Anfrage noch keinem Kunden im Stamm zugeordnet (BP09).", "hat keinen Kunden im Stamm");
        }
        var (erstmals, waehrung) = (a.Partner is null, a.Waehrung);
        if (erstmals && (dienste.GetService<IKundenAuskunft>() is not { } kunden || await kunden.LesenAsync(partner, ct) is null))
        {
            return Antworten.Ungueltig(Was, "partner", $"Den Kunden {partner} gibt es nicht.");
        }
        await dienst.KundendatenAsync(a, partner, a.Kunde, ct);
        await dienst.TexteAsync(a, ct);
        a.Steuersatz = Angebotsdienst.Steuersatz(await dienst.EinstellungAsync(ct), a.Steuerfall);
        if (a.Waehrung != waehrung)
        {
            await dienst.WaehrungGewechseltAsync(a, ct);
        }
        else if (erstmals)
        {
            // Jetzt gelten die Preise dieses Kunden.
            await dienst.PreiseNeuAsync(a, ct);
        }
        await dienst.RechnenAsync(a, ct);
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    /// <summary>Listenpreise und Zuschläge zum Angebotsdatum neu holen; Nachlässe in % und Preise von Hand bleiben.</summary>
    private static async Task<IResult> PreiseNeu(Guid id, Versionseingabe e, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        await dienst.PreiseNeuAsync(a!, ct);
        return await FertigAsync(db, a!, e.Version, dienst, ct);
    }

    /// <summary>Eine Position der Anfrage nachholen, die beim Anlegen noch offen war oder im Angebot gelöscht wurde.</summary>
    private static async Task<IResult> Anfrageposition(Guid id, AnfragepositionEingabe e, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        if (a!.Anfrage is not { } anfrage || await dienst.MappeAsync(anfrage, ct) is not { } mappe || mappe.Positionen.FirstOrDefault(p => p.Position == e.Position) is not { } position)
        {
            return Antworten.Ungueltig(Was, "position", "Diese Position gibt es in der Anfrage nicht.");
        }
        if (a.Positionen.Any(p => p.Anfrageposition == position.Position))
        {
            return Antworten.InVerwendung(Was, $"Position {position.Position} der Anfrage steht schon im Angebot.", "enthält die Position schon");
        }
        if (!await dienst.PositionAusMappeAsync(a, position, ct))
        {
            return Antworten.InVerwendung(Was, $"Position {position.Position} der Anfrage ist {Mappenstand.Text(position.Status)}; anbieten lässt sie sich nach der Freigabe.", "kann die Position noch nicht übernehmen");
        }
        await dienst.RechnenAsync(a, ct);
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    /// <summary>Freigegebene Kalkulation als neue Position; auch neben Positionen einer Anfrage.</summary>
    private static async Task<IResult> AusKalkulation(Guid id, KalkulationEingabe e, AngebotDbContext db, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        if (e.Kalkulation is not { } nummer)
        {
            return Antworten.Ungueltig(Was, "kalkulation", "Bitte die Kalkulation wählen.");
        }
        var (k, hindernis) = await KalkulationAsync(nummer, dienst, dienste, ct);
        if (hindernis is not null)
        {
            return hindernis;
        }
        if (a!.Geordnet.FirstOrDefault(p => p.Art == Angebotspositionsart.Kalkulation && p.Kalkulation == nummer) is { } da)
        {
            return Antworten.InVerwendung(Was, $"Kalkulation {nummer} steht schon in Position {da.Nummer}.", "enthält die Kalkulation schon");
        }
        if (a.Positionen.Count + 1 + k!.Einmalkosten.Count > Angebotsregeln.PositionenMax)
        {
            return Antworten.Ungueltig(Was, "kalkulation", $"Höchstens {Angebotsregeln.PositionenMax} Positionen.");
        }
        Angebotsdienst.PositionAusKalkulation(a, k);
        await dienst.RechnenAsync(a, ct);
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    private static async Task<IResult> NeueKalkulation(Guid id, Guid position, Versionseingabe e, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        if (a!.Positionen.FirstOrDefault(p => p.Id == position) is not { } p || !await dienst.NeuereKalkulationAsync(a, p, ct))
        {
            return Antworten.InVerwendung(Was, "Zu dieser Position gibt es keine neuere freigegebene Kalkulation.", "ist schon auf dem neuesten Stand");
        }
        await dienst.RechnenAsync(a, ct);
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    // ---- Versionen ----

    /// <summary>Neuer Entwurf als Kopie mit derselben Nummer; die Vorlage bleibt mit ihrem PDF stehen. Datum und Gültigkeit beginnen neu.</summary>
    private static async Task<IResult> NeueVersion(Guid id, NeueVersionEingabe e, AngebotDbContext db, IAktuellerBenutzer benutzer, Angebotsdienst dienst, CancellationToken ct)
    {
        if (await db.Angebote.AsNoTracking().Include(x => x.Positionen).Include(x => x.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct) is not { } vorlage)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (vorlage.Version != e.Version)
        {
            return Antworten.Konflikt(Was, vorlage.Version);
        }
        if (Angebotsregeln.Leer(e.Grund)?.Length > Angebotsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.");
        }
        var versionen = await db.Angebote.Where(x => x.Nummer == vorlage.Nummer).Select(x => new { x.Versionsnummer, x.Status }).ToListAsync(ct);
        if (versionen.Find(v => v.Status == Angebotsstatus.Entwurf) is { } offen)
        {
            return EntwurfVorhanden(vorlage.Nummer, offen.Versionsnummer);
        }
        var heute = Angebotsdienst.Heute();
        var einstellung = await dienst.EinstellungAsync(ct);
        var jetzt = DateTimeOffset.UtcNow;
        var neu = new AngebotEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = vorlage.Nummer,
            Versionsnummer = versionen.Max(v => v.Versionsnummer) + 1,
            Status = Angebotsstatus.Entwurf,
            Partner = vorlage.Partner,
            Kunde = vorlage.Kunde,
            Anfrage = vorlage.Anfrage,
            Kundenreferenz = vorlage.Kundenreferenz,
            Anfragedatum = vorlage.Anfragedatum,
            BetreuerId = vorlage.BetreuerId ?? benutzer.Id,
            Betreuer = vorlage.Betreuer,
            BetreuerTelefon = vorlage.BetreuerTelefon,
            BetreuerEMail = vorlage.BetreuerEMail,
            Angebotsdatum = heute,
            GueltigBis = Angebotsregeln.GueltigBis(heute, einstellung.GueltigkeitTage),
            Sprache = Angebotsregeln.Belegsprache(vorlage.Sprache),
            Waehrung = vorlage.Waehrung,
            Anschrift = vorlage.Anschrift,
            Ansprechpartner = vorlage.Ansprechpartner,
            AnsprechpartnerEMail = vorlage.AnsprechpartnerEMail,
            Zahlungsbedingung = vorlage.Zahlungsbedingung,
            Lieferbedingung = vorlage.Lieferbedingung,
            Steuerfall = vorlage.Steuerfall,
            Kopftext = vorlage.Kopftext,
            KopftextEigen = vorlage.KopftextEigen,
            Fusstext = vorlage.Fusstext,
            FusstextEigen = vorlage.FusstextEigen,
            Steuersatz = Angebotsdienst.Steuersatz(einstellung, vorlage.Steuerfall),
            Aenderungsgrund = Angebotsregeln.Leer(e.Grund),
            Herkunft = vorlage.Herkunft,
            Herkunftsversion = vorlage.Herkunftsversion,
            Kopierart = vorlage.Kopierart,
            // Die Preise stammen von ihnen allen; eine Freigabe geht dagegen nicht mit.
            Bearbeiter = [.. vorlage.Bearbeiter.Append(dienst.Benutzername).Distinct()],
            ErstelltVon = dienst.Benutzername,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        var ids = vorlage.Positionen.ToDictionary(p => p.Id, _ => Guid.CreateVersion7());
        foreach (var p in vorlage.Geordnet)
        {
            var alterBezug = p.Art == Angebotspositionsart.Einmalkosten && Angebotsangaben.AlterBezug(p.Text) is { } n ? vorlage.Positionen.FirstOrDefault(x => x.Nummer == n) : null;
            var kopie = new PositionEintrag
            {
                Id = ids[p.Id],
                AngebotId = neu.Id,
                Nummer = p.Nummer,
                Art = p.Art,
                Anfrageposition = p.Anfrageposition,
                Artikel = p.Artikel,
                ArtikelIndex = p.ArtikelIndex,
                Zeichnungsnummer = p.Zeichnungsnummer,
                KundenSachnummer = p.KundenSachnummer,
                Bezeichnung = p.Bezeichnung,
                Artikelart = p.Artikelart,
                Werkstoff = p.Werkstoff,
                Oberflaeche = p.Oberflaeche,
                GewichtKg = p.GewichtKg,
                Text = alterBezug is null ? p.Text : null,
                BezeichnungEn = p.BezeichnungEn,
                Beistellung = p.Beistellung,
                BezugId = (alterBezug?.Id ?? p.BezugId) is { } bezug && ids.TryGetValue(bezug, out var neuerBezug) ? neuerBezug : null,
                Zaehlweise = p.Zaehlweise,
                Sorte = p.Sorte,
                Farbe = p.Farbe,
                Rezyklat = p.Rezyklat,
                LaengeMm = p.LaengeMm,
                BreiteMm = p.BreiteMm,
                StaerkeMm = p.StaerkeMm,
                AusgangsdickeMm = p.AusgangsdickeMm,
                DickentoleranzMm = p.DickentoleranzMm,
                DickentoleranzMinusMm = p.DickentoleranzMinusMm,
                MasstoleranzMm = p.MasstoleranzMm,
                Kante = p.Kante,
                Eigentum = p.Eigentum,
                LieferzeitAt = p.LieferzeitAt,
                Kalkulation = p.Kalkulation,
                Kalkulationsversion = p.Kalkulationsversion,
                Preisgrund = p.Preisgrund,
            };
            neu.Positionen.Add(kopie);
            foreach (var z in vorlage.Zeilen(p))
            {
                neu.Mengenzeilen.Add(new MengenzeileEintrag
                {
                    Id = Guid.CreateVersion7(),
                    AngebotId = neu.Id,
                    PositionId = kopie.Id,
                    Positionsnummer = p.Nummer,
                    Menge = z.Menge,
                    Einheit = z.Einheit,
                    Preiseinheit = z.Preiseinheit,
                    Grundpreis = z.Grundpreis,
                    Preisstand = z.Preisstand,
                    Ausgangspreis = z.Ausgangspreis,
                    Nachlass = z.Nachlass,
                    Preis = z.Preis,
                    Wert = z.Wert,
                });
            }
        }
        await dienst.KontaktAsync(neu, ct);
        await dienst.TexteAsync(neu, ct);
        if (e.NeueKalkulation)
        {
            foreach (var anlass in neu.Positionen.Where(p => p.Art == Angebotspositionsart.Kalkulation).DistinctBy(p => p.Kalkulation).ToList())
            {
                await dienst.NeuereKalkulationAsync(neu, anlass, ct);
            }
        }
        await dienst.RechnenAsync(neu, ct);
        db.Angebote.Add(neu);
        try
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? Results.Created($"/api/angebot/angebote/{neu.Id}", await dienst.AusgabeAsync(neu, ct));
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return EntwurfVorhanden(vorlage.Nummer, neu.Versionsnummer);
        }
    }

    private static IResult EntwurfVorhanden(string nummer, int version) =>
        Results.Problem(title: "Es gibt schon einen Entwurf", detail: $"Version {nummer}/{version} ist noch ein Entwurf. Dort weiterarbeiten oder ihn verwerfen.", statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["entwurf"] = version });

    /// <summary>Entwurf nicht weiterführen. Gelöscht wird nichts: Die Nummer bliebe sonst ohne Erklärung frei.</summary>
    private static async Task<IResult> Verwerfen(Guid id, Versionseingabe e, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        var grund = Angebotsregeln.Leer(e.Grund);
        if (grund is null || grund.Length > Angebotsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", grund is null ? "Bitte den Grund angeben." : $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.");
        }
        (a!.Status, a.Verwerfungsgrund) = (Angebotsstatus.Verworfen, grund);
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    // ---- Beleg ----

    /// <summary>PDF des gesicherten Entwurfs mit Aufdruck; wird nie abgelegt. Eine ausgegebene Version hat ihr PDF bei den Dokumenten und wird nicht neu erzeugt.</summary>
    private static async Task<IResult> Vorschau(Guid id, AngebotDbContext db, Angebotsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Angebote.AsNoTracking().Include(x => x.Positionen).Include(x => x.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Status != Angebotsstatus.Entwurf)
        {
            return Antworten.InVerwendung(Was, $"Version {a.Kennung} ist {Angebotsregeln.Text(a.Status)}; ihr PDF liegt bei den Dokumenten.", "hat keine Vorschau");
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck)
        {
            return Antworten.InVerwendung(Was, "Der Belegdruck ist nicht installiert.", "hat keine Vorschau");
        }
        await dienst.KontaktAsync(a, ct);
        var (beleg, _) = await dienst.BelegAsync(a, Belegzustand.Entwurf, ct);
        var ergebnis = Belegausgabe.Aus(await druck.ErzeugenAsync(beleg, ct));
        return ergebnis.Pdf is { } pdf ? new Belegantwort(pdf, ergebnis.Dateiname) : KeinBeleg(ergebnis);
    }

    /// <summary>Der Belegdienst lehnt ab: Jede fehlende Angabe steht einzeln in <c>fehlend</c>, damit die Oberfläche sie als Liste mit Sprungziel zeigt.</summary>
    internal static IResult KeinBeleg(Belegausgabe ergebnis) => Results.Problem(title: "PDF nicht möglich", detail: string.Join(" ", ergebnis.Fehlend.Select(f => f.Text)),
        statusCode: StatusCodes.Status400BadRequest, extensions: new Dictionary<string, object?> { ["fehlend"] = ergebnis.Fehlend });

    /// <summary>
    /// Ausgeben: prüfen, PDF erzeugen, ablegen, Version festschreiben. Der Status wird zuerst gesetzt und gesperrt; scheitert die Ablage, bleibt alles beim
    /// Entwurf. Ein zweiter Versuch legt dasselbe PDF nicht noch einmal ab.
    /// </summary>
    private static async Task<IResult> Ausgeben(Guid id, Versionseingabe e, AngebotDbContext db, IAktuellerBenutzer benutzer, Angebotsdienst dienst, Freigabedienst freigabe, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await LadeAsync(db, id, ct);
        if (Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        if (await dienst.FehlendesAsync(a!, Angebotsdienst.Heute(), ct) is { Count: > 0 } fehlend)
        {
            return Results.Problem(title: "Angebot noch nicht vollständig", detail: string.Join(" ", fehlend), statusCode: StatusCodes.Status400BadRequest);
        }
        // Geprüft wird der Stand, der gleich ausgegeben wird; eine gleichzeitige Änderung scheitert unten an der Version.
        var (gruende, schlechter, sperrt) = await freigabe.PruefeAsync(a!, await dienst.EinstellungAsync(ct), ct);
        if (sperrt)
        {
            var text = string.Join("; ", Freigaberegel.Neutral(gruende));
            // Nur der Versuch wird vermerkt, das Angebot bleibt, wie es ist.
            db.ChangeTracker.Clear();
            Aenderungsprotokoll.Hinweis(db, Was, a!.Kennung, $"Ausgeben abgelehnt, Freigabe nötig: {text}.");
            await db.SaveChangesAsync(ct);
            return Results.Problem(title: "Freigabe nötig", detail: $"{text}.{(schlechter.Count > 0 ? $" Die bisherige Freigabe gilt nicht mehr: {string.Join("; ", schlechter)}." : "")} Eine zweite Person muss das Angebot freigeben.",
                statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["freigabe"] = a.Freigabe });
        }
        Vorhabenbefund? befund = null;
        if (a!.Partner is { } partner && dienste.GetService<IKundenAuskunft>() is { } kunden && (befund = await kunden.PruefeAsync(partner, Vorhaben.Angebot, ct)).Zulaessigkeit == Zulaessigkeit.Gesperrt)
        {
            return Antworten.InVerwendung(Was, befund.Meldung ?? "Der Kunde ist gesperrt.", "lässt sich nicht ausgeben");
        }
        await dienst.KontaktAsync(a, ct);
        var (beleg, stand) = await dienst.BelegAsync(a, Belegzustand.Endgueltig, ct);
        Belegausgabe? druck = null;
        if (dienst.Belegfaehig)
        {
            druck = Belegausgabe.Aus(await dienste.GetRequiredService<IBelegdruck>().ErzeugenAsync(beleg, ct));
            if (druck.Pdf is null)
            {
                return KeinBeleg(druck);
            }
        }

        // Der Stand von damals: Was sich am Artikel oder an den Regeln später ändert, ändert dieses Angebot nicht mehr.
        foreach (var p in a.Positionen)
        {
            p.Angaben = stand[p.Id].Angaben.AlsJson();
        }

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var jetzt = DateTimeOffset.UtcNow;
        (a.Status, a.AusgegebenVon, a.AusgegebenAm, a.GeaendertAm, a.Pruefsumme, a.Demobeleg) = (Angebotsstatus.Freigegeben, dienst.Benutzername, jetzt, jetzt, druck?.Pruefsumme, druck?.Demobeleg ?? false);
        Antworten.NaechsteVersion(db, a, e.Version);
        Sperrvermerk(db, a, befund, "Ausgegeben");
        if (await Antworten.SichernAsync(db, Was, ct) is { } konflikt)
        {
            return konflikt;
        }
        if (druck is { Pdf: { } pdf })
        {
            await using var inhalt = new MemoryStream(pdf, writable: false);
            var ablage = await dienste.GetRequiredService<IDokumentablage>().AblegenAsync(new(new Objektbezug(AngebotModule.Kennung, AngebotDokumente.Art, a.Nummer), druck.Dateiname, Dokumentart.Angebot), inhalt, ct);
            if (ablage is not { Befund: Ablagebefund.Angelegt or Ablagebefund.Vorhanden, Dokument: { } dokument } || dokument.Versionen.FirstOrDefault(v => v.Sha256 == druck.Pruefsumme) is not { } abgelegt)
            {
                return Results.Problem(title: "Angebot nicht ausgegeben", detail: $"Das PDF ließ sich nicht ablegen, das Angebot bleibt ein Entwurf. {ablage.Meldung}".TrimEnd(),
                    statusCode: ablage.Befund == Ablagebefund.KeinRecht ? StatusCodes.Status403Forbidden : StatusCodes.Status409Conflict);
            }
            (a.Dokument, a.Dokumentversion) = (dokument.Id, abgelegt.Nummer);
            await db.SaveChangesAsync(ct);
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await dienst.AusgabeAsync(a, ct));
    }

    /// <summary>„Versendet“ bestätigt ein Mensch mit Weg und Empfänger. Erst damit sind die früheren Versionen abgelöst.</summary>
    private static async Task<IResult> Versendet(Guid id, VersandEingabe e, AngebotDbContext db, Angebotsdienst dienst, Abschlussdienst abschluss, CancellationToken ct)
    {
        if (await LadeAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (!Angebotsregeln.DarfWechseln(a.Status, Angebotsstatus.Versendet))
        {
            return Antworten.InVerwendung(Was, $"Version {a.Kennung} ist {Angebotsregeln.Text(a.Status)}. Versenden lässt sich nur eine ausgegebene.", "lässt sich nicht versenden");
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.Weg is not { } weg || !Enum.IsDefined(weg))
        {
            fehler["weg"] = "Bitte wählen, wie das Angebot hinausgeht.";
        }
        var empfaenger = Angebotsregeln.Leer(e.Empfaenger);
        if (empfaenger?.Length > Angebotsregeln.EmpfaengerMaxLaenge)
        {
            fehler["empfaenger"] = $"Höchstens {Angebotsregeln.EmpfaengerMaxLaenge} Zeichen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        (a.Status, a.Versandweg, a.Versandempfaenger, a.VersendetVon, a.VersendetAm) = (Angebotsstatus.Versendet, e.Weg, empfaenger, dienst.Benutzername, jetzt);
        // Verworfene bleiben verworfen.
        foreach (var alt in await db.Angebote.Where(x => x.Nummer == a.Nummer && x.Versionsnummer < a.Versionsnummer && (x.Status == Angebotsstatus.Freigegeben || x.Status == Angebotsstatus.Versendet)).ToListAsync(ct))
        {
            (alt.Status, alt.GeaendertAm) = (Angebotsstatus.Abgeloest, jetzt);
            Antworten.NaechsteVersion(db, alt, alt.Version);
        }
        await abschluss.VersendetAsync(a, ct);
        a.GeaendertAm = jetzt;
        Antworten.NaechsteVersion(db, a, e.Version);
        if (await Antworten.SichernAsync(db, Was, ct) is { } konflikt)
        {
            return konflikt;
        }
        await abschluss.AnfrageMeldenAsync(a, ct);
        return Results.Ok(await dienst.AusgabeAsync(a, ct));
    }

    private static async Task<IResult> Aenderungen(Guid id, AngebotDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Angebote.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Nummer, x.Versionsnummer, x.ErstelltAm }).FirstOrDefaultAsync(ct) is { } a
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, Angebotsregeln.Kennung(a.Nummer, a.Versionsnummer), Von: a.ErstelltAm), rechte, ct))
            : Antworten.NichtGefunden(Was, id);

    /// <summary>404, 409 (kein Entwurf mehr) oder 409 (Version veraltet); null = darf geändert werden.</summary>
    internal static IResult? Unveraenderlich(AngebotEintrag? a, Guid id, int version) =>
        a is null ? Antworten.NichtGefunden(Was, id)
        : !Angebotsregeln.Aenderbar(a.Status) ? Antworten.InVerwendung(Was, $"Version {a.Kennung} ist {Angebotsregeln.Text(a.Status)} und unveränderlich. Änderungen gehen über eine neue Version.", "ist kein Entwurf mehr")
        : a.Version != version ? Antworten.Konflikt(Was, a.Version)
        : null;
}

/// <summary>PDF zur Ansicht im Browser: fester Inhaltstyp ohne Raten, nichts lädt nach, nichts bleibt im Zwischenspeicher.</summary>
internal sealed class Belegantwort(byte[] pdf, string dateiname) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var antwort = httpContext.Response;
        antwort.ContentType = "application/pdf";
        antwort.ContentLength = pdf.Length;
        antwort.Headers.ContentDisposition = $"inline; filename=\"{dateiname}\"";
        antwort.Headers.XContentTypeOptions = "nosniff";
        antwort.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'self'";
        antwort.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        antwort.Headers["Referrer-Policy"] = "no-referrer";
        antwort.Headers.CacheControl = "no-store";
        await antwort.Body.WriteAsync(pdf, httpContext.RequestAborted);
    }
}

/// <summary>Startwert des Kreises: höchste vorhandene Nummer.</summary>
internal sealed class Angebotsnummernbestand(AngebotDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Angebotsregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        // Alle Nummern haben sieben Stellen, Text und Zahl ordnen also gleich.
        var hoechste = await db.Angebote.AsNoTracking().Where(a => a.Nummer.Length == 7).MaxAsync(a => a.Nummer, ct);
        return long.TryParse(hoechste, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
