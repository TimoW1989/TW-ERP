using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Dms.Contracts;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Aufträge (VA01–VA03, VA05) unter <c>/api/auftrag</c>.</summary>
internal static class AuftragEndpunkte
{
    public const string Was = AuftragEintrag.Objektart;

    private const int LastWochen = 12;

    public static void MapAuftraege(this RouteGroupBuilder api)
    {
        api.MapGet("/stamm", Stamm).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapGet("/terminlast", async (Termindienst termine, CancellationToken ct) => Results.Ok(await termine.LastAsync(Auftragsdienst.Heute(), LastWochen, ct))).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapGet("/angebote", Auftragsliste.OhneAuftrag).Berechtigung(AuftragBerechtigungen.Anlegen);
        api.MapGet("/angebote/{nummer}", Angebot).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapGet("/bestellnummer", Bestellnummer).Berechtigung(AuftragBerechtigungen.Anlegen);
        var g = api.MapGroup("/auftraege");
        g.MapGet("", Auftragsliste.Suchen).Seitenweise<AuftragZeile>(Auftragsliste.Sortierung).Berechtigung(AuftragBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(AuftragBerechtigungen.Anlegen).PrueftSelbst(AuftragBerechtigungen.PreisAendern).ZweiVerbindungen();
        g.MapPost("/rechnen", NeuRechnen).Berechtigung(AuftragBerechtigungen.Anlegen).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapGet("/{nummer}", Lesen).Berechtigung(AuftragBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapPost("/{nummer}/rechnen", Rechnen).Berechtigung(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapDelete("/{nummer}", Loeschen).Berechtigung(AuftragBerechtigungen.Aendern);
        g.MapPost("/{nummer}/termine", Zusagen).Berechtigung(AuftragBerechtigungen.TerminZusagen);
        g.MapPost("/{nummer}/freigeben", Freigeben).Berechtigung(AuftragBerechtigungen.Freigeben);
        Terminvorschlaege.Map(api);
        g.MapGet("/{nummer}/vorschau", Vorschau).Berechtigung(AuftragBerechtigungen.PreisSehen);
        g.MapPost("/{nummer}/bestaetigen", Bestaetigen).Berechtigung(AuftragBerechtigungen.Bestaetigen).ZweiVerbindungen();
        g.MapPost("/{nummer}/versendet", Versendet).Berechtigung(AuftragBerechtigungen.Bestaetigen);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(AuftragBerechtigungen.Sehen);
    }

    // ---- Auskünfte ----

    private static async Task<IResult> Stamm(Auftragsdienst dienst, CancellationToken ct) =>
        Results.Ok(new { Einheiten = (await dienst.EinheitenAsync(ct)).Select(e => new { Kennung = e.Kennung, Text = e.Text, Nachkommastellen = e.Nachkommastellen }) });

    private static async Task<IResult> Lesen(string nummer, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct) =>
        await dienst.LadeAsync(nummer, true, ct) is { } a ? Results.Ok(await pruefung.AusgabeAsync(a, ct)) : Antworten.NichtGefunden(Was, nummer);

    /// <summary>Lässt sich aus diesem Angebot ein Auftrag anlegen, oder gibt es ihn schon?</summary>
    private static async Task<IResult> Angebot(string nummer, AuftragDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IAngebotAuskunft>() is not { } angebote || await angebote.LesenAsync(nummer, null, ct) is not { } q)
        {
            return Antworten.NichtGefunden("Angebot", nummer);
        }
        var auftraege = await AuftraegeZuAsync(db, q.Nummer, ct);
        List<Bestellstandort> bestellungen = [.. q.Bestellungen.Select(b => new Bestellstandort(b.Nummer, b.Bestellnummer, b.Bestelldatum, auftraege.GetValueOrDefault(b.Nummer)))];
        return Results.Ok(new Angebotsstandort(q.Nummer, q.Version, q.Id, q.Angenommen, q.Stand, q.Kunde, bestellungen is [.., var letzte] && bestellungen.TrueForAll(b => b.Auftrag is not null) ? letzte.Auftrag : null, bestellungen));
    }

    /// <summary>Aufträge zum Angebot je Bestellung, auch stornierte: Sonst ließe sich dieselbe Bestellung ein zweites Mal übernehmen.</summary>
    private static Task<Dictionary<int, string>> AuftraegeZuAsync(AuftragDbContext db, string angebot, CancellationToken ct) =>
        db.Auftraege.AsNoTracking().Where(a => a.Angebot == angebot).ToDictionaryAsync(a => a.Angebotsbestellung, a => a.Nummer, ct);

    /// <summary>Aufträge des Kunden mit derselben Bestellnummer; Leer- und Trennzeichen zählen nicht. Beim Abruf zählen unter demselben Rahmen Abrufnummer oder Menge und Tag.</summary>
    private static async Task<IResult> Bestellnummer(string partner, string? nummer, string? auftrag, string? rahmen, int? rahmenposition, string? abrufnummer, decimal? menge, DateOnly? tag, Auftragsdienst dienst, CancellationToken ct) =>
        Results.Ok(await dienst.DoppelteAsync(partner, Auftragsregeln.Bestellschluessel(nummer), auftrag, Auftragsregeln.Leer(rahmen) is { } r ? new(r, rahmenposition ?? 0, Auftragsregeln.Leer(abrufnummer), menge ?? 0m, tag ?? Auftragsdienst.Heute()) : null, ct));

    private static async Task<IResult> Aenderungen(string nummer, AuftragDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Auftraege.AsNoTracking().Where(x => x.Nummer == nummer).Select(x => (DateTimeOffset?)x.ErstelltAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, nummer, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    // ---- Anlegen ----

    /// <summary>Baut den neuen Auftrag aus Angebot oder Eingabe, ohne zu sichern.</summary>
    public static async Task<(AuftragEintrag? Auftrag, Vorhabenbefund? Befund, IResult? Problem)> NeuAsync(AuftragEingabe e, bool nurRechnen, AuftragDbContext db, Auftragsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        const string Geht = "lässt sich nicht anlegen";
        Angebotsauskunft? q = null;
        AuftragEintrag? rahmen = null;
        PositionEintrag? rahmenware = null;
        if (Auftragsregeln.Leer(e.Rahmen) is { } aus)
        {
            (rahmen, rahmenware, var problem) = await RahmenEndpunkte.WaehlenAsync(aus, e.Rahmenposition, db, ct);
            if (problem is not null)
            {
                return (null, null, problem);
            }
        }
        else if (e.Art is not (Auftragsart.Auftrag or Auftragsart.Rahmen))
        {
            return (null, null, Antworten.Ungueltig(Was, "rahmen", "Bitte den Rahmen wählen, aus dem abgerufen wird."));
        }
        else if (Auftragsregeln.Leer(e.Angebot) is { } nummer)
        {
            if (dienste.GetService<IAngebotAuskunft>() is not { } angebote || (q = await angebote.LesenAsync(nummer, e.Angebotsbestellung, ct)) is null)
            {
                return (null, null, Antworten.Ungueltig(Was, "angebot", $"Das Angebot {nummer} {(e.Angebotsbestellung is { } nr ? $"oder seine {nr}. Bestellung " : "")}gibt es nicht, oder Sie dürfen es nicht sehen."));
            }
            var auftraege = await AuftraegeZuAsync(db, q.Nummer, ct);
            var ohne = e.Angebotsbestellung ?? q.Bestellungen.FirstOrDefault(b => !auftraege.ContainsKey(b.Nummer))?.Nummer ?? q.Bestellungen.Count;
            if (auftraege.GetValueOrDefault(ohne) is { } vorhanden)
            {
                return (null, null, SchonDa(q.Nummer, vorhanden));
            }
            if (ohne > 0 && ohne != q.Bestellung && (q = await angebote.LesenAsync(nummer, ohne, ct)) is null)
            {
                return (null, null, Antworten.Konflikt(Was, null));
            }
            if (!q.Angenommen)
            {
                return (null, null, Results.Problem(title: "Das Angebot ist noch nicht angenommen", detail: $"Angebot {q.Nummer} ist {q.Stand}. Zuerst die Bestellung des Kunden am Angebot erfassen, dann den Auftrag anlegen.",
                    statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["angebot"] = q.Nummer }));
            }
            if (q.Partner is null)
            {
                return (null, null, Antworten.InVerwendung(Was, $"„{q.Kunde}“ ist noch keinem Kunden im Stamm zugeordnet. Bitte zuerst am Angebot den Kunden wählen.", Geht));
            }
        }
        if ((rahmen?.Partner ?? q?.Partner ?? Auftragsregeln.Leer(e.Partner)) is not { } partner)
        {
            return (null, null, Antworten.Ungueltig(Was, "partner", "Bitte den Kunden wählen."));
        }
        if (await dienst.KundeAsync(partner, ct) is not { } kunde)
        {
            return (null, null, Antworten.Ungueltig(Was, "partner", $"Den Kunden {partner} gibt es nicht."));
        }
        var befund = await dienste.GetRequiredService<IKundenAuskunft>().PruefeAsync(partner, Vorhaben.Auftrag, ct);
        if (befund.Zulaessigkeit == Zulaessigkeit.Gesperrt)
        {
            return (null, null, Antworten.InVerwendung(Was, befund.Meldung ?? "Der Kunde ist gesperrt.", Geht));
        }
        var heute = Auftragsdienst.Heute();
        if (q is not null)
        {
            var bestellt = q.Bestelldatum ?? heute;
            var ausAngebot = await dienst.NeuAsync(bestellt, bestellt, ct);
            ausAngebot.Doppelgrund = Auftragsregeln.Kurz(Auftragsregeln.Leer(e.Doppelgrund), Auftragsregeln.GrundMaxLaenge);
            ausAngebot.Art = e.Art;
            var fehler = new Dictionary<string, string>();
            Auftragsdienst.Rahmenangaben(ausAngebot, e, neu: true, fehler);
            if (fehler.Count > 0)
            {
                return (null, null, Antworten.Ungueltig(Was, fehler));
            }
            await dienst.AusAngebotAsync(ausAngebot, q, kunde, ct);
            return (ausAngebot, befund, null);
        }
        var a = await dienst.NeuAsync(heute, heute, ct);
        if (rahmen is not null)
        {
            Auftragsdienst.AusRahmen(a, rahmen, rahmenware!, kunde);
        }
        else
        {
            Auftragsdienst.Kundendaten(a, kunde);
            a.Art = e.Art;
        }
        return (a, befund, Eingabefehler(await dienst.UebernehmenAsync(a, e, neu: true, nurRechnen, ct), dienste));
    }

    private static IResult SchonDa(string angebot, string auftrag) => Results.Problem(title: "Zu diesem Angebot gibt es schon einen Auftrag", detail: $"Angebot {angebot} ist als Auftrag {auftrag} erfasst.",
        statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["auftrag"] = auftrag });

    private static async Task<IResult> Anlegen(AuftragEingabe e, AuftragDbContext db, INummernkreise nummern, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var (a, befund, problem) = await NeuAsync(e, false, db, dienst, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zwei Klicks oder zwei Bearbeiter: Der zweite wartet und sieht den ersten.
        await SperreAsync(db, "neu", a!.Partner, ct);
        if (a.Angebot is { } angebot && (await AuftraegeZuAsync(db, angebot, ct)).GetValueOrDefault(a.Angebotsbestellung) is { } vorhanden)
        {
            return SchonDa(angebot, vorhanden);
        }
        if (await DoppelteBestellnummerAsync(a, dienst, ct) is { } doppelt)
        {
            return doppelt;
        }
        if (a.Art == Auftragsart.Abruf)
        {
            await new Rahmendienst(db).SperreAsync(a.Rahmen!, ct);
            if ((await RahmenEndpunkte.WaehlenAsync(a.Rahmen!, a.Rahmenposition, db, ct)).Problem is { } gesperrt)
            {
                return gesperrt;
            }
        }
        a.Nummer = (await nummern.NaechsteAsync(Auftragsregeln.Nummernkreis, ct)).Text;
        db.Auftraege.Add(a);
        db.Veroeffentlichen(new AuftragAngelegt(a.Nummer, a.Partner, a.Angebot, a.Angebotsversion));
        Sperrvermerk(db, a, befund, "Angelegt");
        if (Auftragsregeln.Leer(e.Vorlage) is { } vorlage && await db.Auftraege.AsNoTracking().AnyAsync(x => x.Nummer == vorlage, ct))
        {
            Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Mit Positionen aus Auftrag {vorlage}.");
        }
        if (await RahmenEndpunkte.SichernAsync(db, a, () => Antworten.SichernAsync(db, Was, ct), ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        await dienst.FreigabeVorbereitenAsync(a, ct);
        return Results.Created($"/api/auftrag/auftraege/{a.Nummer}", await pruefung.AusgabeAsync(a, ct));
    }

    /// <summary>Dieselbe Rechnung wie beim Anlegen, ohne zu sichern.</summary>
    private static async Task<IResult> NeuRechnen(AuftragEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var (a, _, problem) = await NeuAsync(e, true, db, dienst, dienste, ct);
        return problem ?? Results.Ok(await pruefung.AusgabeAsync(a!, ct));
    }

    public static Task<int> SperreAsync(AuftragDbContext db, string was, string schluessel, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, was, schluessel)}, 0))", ct);

    private static async Task<IResult?> DoppelteBestellnummerAsync(AuftragEintrag a, Auftragsdienst dienst, CancellationToken ct) =>
        a.Doppelgrund is null && await dienst.DoppelteAsync(a.Partner, a.Bestellschluessel, a.Nummer, Abrufbezug.Aus(a), ct) is [var treffer, ..]
            ? Antworten.Ungueltig(Was, "doppelgrund", treffer.Gleich is { } gleich
                ? $"Auftrag {treffer.Auftrag} vom {Auftragsregeln.Tag(treffer.Bestelldatum)} ist schon ein Abruf {(gleich == Abrufgleich.Abrufnummer ? $"mit der Nummer {a.Abrufnummer}" : "über dieselbe Menge zum selben Tag")}. Bitte den Grund angeben, z. B. zweiter Abruf."
                : $"Die Bestellnummer {a.Bestellnummer} gibt es schon im Auftrag {treffer.Auftrag} vom {Auftragsregeln.Tag(treffer.Bestelldatum)}. Bitte den Grund angeben, z. B. Nachbestellung.") : null;

    /// <summary>Wer trotz Liefersperre weitermacht, hat die Warnung gesehen; das steht im Protokoll.</summary>
    public static void Sperrvermerk(AuftragDbContext db, AuftragEintrag a, Vorhabenbefund? befund, string anlass)
    {
        if (befund is { Zulaessigkeit: Zulaessigkeit.Warnung, Meldung: { } meldung })
        {
            Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"{anlass} trotz Warnung. {meldung}");
        }
    }

    // ---- Ändern ----

    /// <summary>404, 409 (bestätigt) oder 409 (Version veraltet); null = darf geändert werden.</summary>
    public static IResult? Unveraenderlich(AuftragEintrag? a, string nummer, int? version) =>
        a is null ? Antworten.NichtGefunden(Was, nummer)
        : a.Status != Auftragsstatus.Erfasst ? Antworten.InVerwendung(Was, $"Auftrag {a.Nummer} ist {Auftragsregeln.Text(a.Status)}. Was bestätigt ist, bleibt unverändert.", "lässt sich nicht mehr ändern")
        : version is { } v && a.Version != v ? Antworten.Konflikt(Was, a.Version)
        : null;

    public static IResult? Eingabefehler((Dictionary<string, string> Fehler, bool PreisOhneRecht) ergebnis, IServiceProvider dienste) =>
        ergebnis.Fehler.Count > 0 ? Antworten.Ungueltig(Was, ergebnis.Fehler)
        : ergebnis.PreisOhneRecht ? Endpunktschutz.KeineBerechtigung(dienste, AuftragBerechtigungen.PreisAendern, $"Nicht gesichert: Preis oder Bedingung geändert. Dafür fehlt das Recht „Preis von Hand eintragen“ ({AuftragBerechtigungen.PreisAendern}).")
        : null;

    private static async Task<IResult> Aendern(string nummer, AuftragEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        return Unveraenderlich(a, nummer, e.Version) ?? Eingabefehler(await dienst.UebernehmenAsync(a!, e, neu: false, nurRechnen: false, ct), dienste) ?? await DoppelteBestellnummerAsync(a!, dienst, ct)
            ?? await FertigAsync(db, a!, e.Version, pruefung, ct);
    }

    private static async Task<IResult> Rechnen(string nummer, AuftragEingabe e, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, true, ct);
        return Unveraenderlich(a, nummer, e.Version) ?? Eingabefehler(await dienst.UebernehmenAsync(a!, e, neu: false, nurRechnen: true, ct), dienste) ?? Results.Ok(await pruefung.AusgabeAsync(a!, ct));
    }

    public static async Task<IResult> FertigAsync(AuftragDbContext db, AuftragEintrag a, int gelesen, Auftragspruefung pruefung, CancellationToken ct)
    {
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, gelesen);
        return await RahmenEndpunkte.SichernAsync(db, a, () => Antworten.SichernOderKonfliktAsync(db, Was, ct), ct) ?? Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    /// <summary>Nur ein nie bestätigter Auftrag ohne Dokumente; seine Nummer wird nicht noch einmal vergeben.</summary>
    private static async Task<IResult> Loeschen(string nummer, int version, AuftragDbContext db, Auftragsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (Unveraenderlich(a, nummer, version) is { } problem)
        {
            return problem;
        }
        if (dienste.GetService<IDokumente>() is { } dokumente && (await dokumente.ZuAsync(Bezug(nummer), ct)).Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Am Auftrag {nummer} liegen Dokumente. Sie müssen zuerst entfernt werden.", "lässt sich nicht löschen");
        }
        db.Entry(a!).Property(x => x.Version).OriginalValue = version;
        db.Auftraege.Remove(a!);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    private static Objektbezug Bezug(string nummer) => new(AuftragModule.Kennung, Was, nummer);

    // ---- Termine ----

    /// <summary>Zusage der Arbeitsvorbereitung je Position. Jede Einteilung hat ihren eigenen Stand, damit der Vertrieb am Kopf weiterarbeiten kann.</summary>
    private static async Task<IResult> Zusagen(string nummer, TerminEingabe e, AuftragDbContext db, Auftragsdienst dienst, Termindienst termine, Terminvorschlaege vorschlaege, Auftragspruefung pruefung, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (Unveraenderlich(a, nummer, null) is { } problem)
        {
            return problem;
        }
        var heute = Auftragsdienst.Heute();
        var fehler = new Dictionary<string, string>();
        var zusagen = e.Zusagen ?? [];
        if (zusagen.Count == 0 || zusagen.DistinctBy(z => (z.Position, z.Einteilung)).Count() != zusagen.Count)
        {
            return Antworten.Ungueltig("Zusage", "zusagen", "Bitte je Position und Teillieferung genau einen Termin angeben.");
        }
        var vorschlag = await vorschlaege.OffenAsync(a!.Id, e.Rueckfrage, ct);
        for (var i = 0; i < zusagen.Count; i++)
        {
            var (z, feld) = (zusagen[i], $"zusagen[{i}]");
            if (a!.Positionen.FirstOrDefault(x => x.Nummer == z.Position) is not { } p || Einteilung(a, p, z.Einteilung) is not { } t)
            {
                fehler[$"{feld}.position"] = $"Position {z.Position} braucht keinen Termin.";
                continue;
            }
            if (t.Version != z.Version)
            {
                return Antworten.Konflikt($"Position {p.Nummer}", t.Version);
            }
            if (z.Materialeingang is { } da)
            {
                if (!p.Beistellung || da > heute)
                {
                    fehler[$"{feld}.materialeingang"] = p.Beistellung ? "Der Materialeingang liegt in der Zukunft." : $"Zu Position {p.Nummer} stellt der Kunde kein Material bei.";
                    continue;
                }
                p.Materialeingang = da;
            }
            var grund = Auftragsregeln.Leer(z.Grund);
            if (grund?.Length > Auftragsregeln.GrundMaxLaenge)
            {
                fehler[$"{feld}.grund"] = $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.";
            }
            if (z.Termin is { } termin)
            {
                var fruehester = await termine.FruehesterAsync(a, p, heute, ct);
                if (Terminregel.Fehler(termin, heute, fruehester, await termine.ArbeitstagAsync(termin, ct), grund) is { } meldung)
                {
                    fehler[termin < fruehester && grund is null && termin >= heute ? $"{feld}.grund" : $"{feld}.termin"] = meldung;
                    continue;
                }
                if (t.BestaetigterTermin != termin)
                {
                    Termindienst.Setzen(a, t, termin, vorschlag?.Termin != termin ? grund : Terminvorschlaege.Grund(grund, vorschlag.Rueckfrage), dienst.Benutzername);
                }
                t.Hinweis = grund;
            }
            else if (z.Materialeingang is null)
            {
                fehler[$"{feld}.termin"] = "Der Termin fehlt.";
            }
            t.Version++;
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig("Zusage", fehler);
        }
        // Wer einen anderen Tag einträgt, hat den Vorschlag nicht übernommen.
        if (!zusagen.Any(z => z.Termin == vorschlag?.Termin))
        {
            vorschlag = null;
        }
        if (vorschlag is not null)
        {
            vorschlaege.Erledigt(vorschlag, Vorschlagsstand.Uebernommen);
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Wer gerade bestätigt, hat den Beleg mit den bisherigen Terminen schon erzeugt.
        await SperreAsync(db, "termin", nummer, ct);
        var id = a!.Id;
        if (!await db.Auftraege.AsNoTracking().AnyAsync(x => x.Id == id && x.Status == Auftragsstatus.Erfasst, ct))
        {
            return Antworten.Konflikt(Was, null);
        }
        if (await Antworten.SichernAsync(db, "Termin", ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        if (vorschlag is not null)
        {
            await vorschlaege.MeldenAsync(vorschlag, nummer, ct);
        }
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    /// <param name="nummer">0 = die erste.</param>
    public static EinteilungEintrag? Einteilung(AuftragEintrag a, PositionEintrag p, int nummer) => nummer == 0 ? a.Zu(p) is [var erste, ..] ? erste : null : a.Zu(p).FirstOrDefault(t => t.Nummer == nummer);

    // ---- Freigeben und Bestätigen ----

    /// <summary>Vier-Augen: Wer einen Preis oder die Zahlungsbedingung geändert hat, gibt den Auftrag nicht selbst frei.</summary>
    private static async Task<IResult> Freigeben(string nummer, Versionseingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        if (!a!.WartetAufFreigabe)
        {
            return Antworten.InVerwendung(Was, a.Zurueckgegeben ? "Die Freigabe ist zurückgegeben; der Vertrieb legt den Auftrag erneut vor." : "Der Auftrag braucht keine Freigabe.", "ist nicht freizugeben");
        }
        if (a.Preisbearbeiter.Contains(dienst.Benutzername) || a.Preisbearbeiter.Contains(benutzer.Name))
        {
            return Results.Problem(title: "Freigabe durch eine zweite Person", detail: "Sie haben an den Preisen dieses Auftrags selbst gearbeitet. Freigeben muss jemand anderes.", statusCode: StatusCodes.Status403Forbidden);
        }
        (a.FreigabeVon, a.FreigabeAm, a.Freigabestand) = (dienst.Benutzername, DateTimeOffset.UtcNow, a.Freigabepruefsumme);
        a.Summieren();
        return await FertigAsync(db, a, e.Version, pruefung, ct);
    }

    /// <summary>PDF der Auftragsbestätigung als Entwurf; wird nicht abgelegt.</summary>
    private static async Task<IResult> Vorschau(string nummer, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        if (await dienst.LadeAsync(nummer, true, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (a.Status != Auftragsstatus.Erfasst)
        {
            return Antworten.InVerwendung(Was, $"Auftrag {nummer} ist {Auftragsregeln.Text(a.Status)}; das PDF liegt bei den Dokumenten.", "hat keine Vorschau");
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck)
        {
            return Antworten.InVerwendung(Was, "Der Belegdruck ist nicht installiert.", "hat keine Vorschau");
        }
        await dienst.KontaktAsync(a, ct);
        var ergebnis = Belegausgabe.Aus(await druck.ErzeugenAsync((await pruefung.PruefeAsync(a, Belegzustand.Entwurf, false, ct)).Beleg, ct));
        return ergebnis.Pdf is { } pdf ? new Belegantwort(pdf, ergebnis.Dateiname) : KeinBeleg(ergebnis);
    }

    public static IResult KeinBeleg(Belegausgabe ergebnis) => Results.Problem(title: "PDF nicht möglich", detail: string.Join(" ", ergebnis.Fehlend.Select(f => f.Text)),
        statusCode: StatusCodes.Status400BadRequest, extensions: new Dictionary<string, object?> { ["fehlend"] = ergebnis.Fehlend });

    public static IResult TerminGeaendert() => Results.Problem(title: "Termin geändert", detail: "Die Arbeitsvorbereitung hat inzwischen einen Termin zugesagt oder geändert. Bitte neu laden und den Termin prüfen.",
        statusCode: StatusCodes.Status409Conflict);

    /// <summary>
    /// Bestätigen: prüfen, PDF erzeugen, Termine des Vertriebs zusagen, Auftragsbestätigung Version 1 festschreiben, ablegen und die Folgemodule benachrichtigen. Alles in einer Transaktion; scheitert die Ablage, bleibt der Auftrag erfasst.
    /// </summary>
    private static async Task<IResult> Bestaetigen(string nummer, BestaetigungEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (Unveraenderlich(a, nummer, e.Version) is { } problem)
        {
            return problem;
        }
        Vorhabenbefund? befund = null;
        if (dienste.GetService<IKundenAuskunft>() is { } kunden && (befund = await kunden.PruefeAsync(a!.Partner, Vorhaben.Auftrag, ct)).Zulaessigkeit == Zulaessigkeit.Gesperrt)
        {
            return Antworten.InVerwendung(Was, befund.Meldung ?? "Der Kunde ist gesperrt.", "lässt sich nicht bestätigen");
        }
        if (e.Termine is { } gesehen && a!.Geordnet.Any(p => gesehen.Any(g => g.Position == p.Nummer && Einteilung(a, p, g.Einteilung) is { } t && g.Version != t.Version)))
        {
            return TerminGeaendert();
        }
        if (a is { Bestellart: Bestellart.Schriftlich, Abgeglichen: false } && !e.Entspricht)
        {
            return Antworten.Ungueltig(Was, "entspricht", "Bitte die Bestellung des Kunden mit dem Auftrag vergleichen: Entspricht sie, oder was weicht ab?");
        }
        await dienst.KontaktAsync(a!, ct);
        var stand = await pruefung.PruefeAsync(a!, Belegzustand.Endgueltig, true, ct);
        if (stand.Offen.Count > 0)
        {
            return Results.Problem(title: "Vor der Bestätigung ist noch etwas offen", detail: string.Join(" ", stand.Offen.Select(o => o.Text)), statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["fehlend"] = stand.Offen });
        }
        Belegausgabe? druck = null;
        if (pruefung.Belegfaehig)
        {
            druck = Belegausgabe.Aus(await dienste.GetRequiredService<IBelegdruck>().ErzeugenAsync(stand.Beleg, ct));
            if (druck.Pdf is null)
            {
                return KeinBeleg(druck);
            }
        }

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Sagt die Arbeitsvorbereitung gerade einen anderen Termin zu, darf das PDF nicht den alten nennen.
        await SperreAsync(db, "termin", nummer, ct);
        var id = a!.Id;
        // Ein zweiter Klick oder ein zweites Fenster hat gewartet und war zu spät.
        if (!await db.Auftraege.AsNoTracking().AnyAsync(x => x.Id == id && x.Version == e.Version && x.Status == Auftragsstatus.Erfasst, ct))
        {
            return Antworten.Konflikt(Was, null);
        }
        if (a.Art == Auftragsart.Abruf)
        {
            await new Rahmendienst(db).SperreAsync(a.Rahmen!, ct);
            var (rahmen, ware, gesperrt) = await RahmenEndpunkte.WaehlenAsync(a.Rahmen!, a.Rahmenposition, db, ct);
            if (gesperrt is not null)
            {
                return gesperrt;
            }
            // Solange das PDF entstand, kann jemand den Rahmen geändert haben; es nennt dann den alten Preis.
            if (Rahmendienst.Neuerungen(rahmen!, ware!, a.Ware()!) is [_, ..] neu)
            {
                return Results.Problem(title: "Der Rahmen hat sich gerade geändert", detail: string.Join(" ", neu), statusCode: StatusCodes.Status409Conflict);
            }
        }
        var heute = await db.Einteilungen.AsNoTracking().Where(t => t.AuftragId == id).Select(t => new { t.Id, t.Version }).ToDictionaryAsync(t => t.Id, t => t.Version, ct);
        if (a.Einteilungen.Any(t => heute.GetValueOrDefault(t.Id) != t.Version))
        {
            return TerminGeaendert();
        }
        var geklaert = await db.Klaerungspunkte.AsNoTracking().Where(k => k.AuftragId == id).Select(k => new { k.Id, k.Version }).ToDictionaryAsync(k => k.Id, k => k.Version, ct);
        if (geklaert.Count != a.Klaerungspunkte.Count || a.Klaerungspunkte.Any(k => geklaert.GetValueOrDefault(k.Id) != k.Version))
        {
            return Antworten.Konflikt(Was, null);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (e.Entspricht && !a.Abgeglichen)
        {
            a.Abgleichen(dienst.Benutzername);
        }
        foreach (var p in a.Positionen.Where(p => p.Zeugnis is not null && Auftragsregeln.Liefert(p.Art) && a.Klaerung(p, Klaerungsart.Zeugnis) is null))
        {
            a.Klaerungspunkte.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Art = Klaerungsart.Zeugnis, Erledigt = true, Vermerk = p.Zeugnis, Von = dienst.Benutzername, Am = jetzt });
        }
        foreach (var t in a.Einteilungen.Where(t => stand.Selbst.ContainsKey(t.Id)).ToList())
        {
            Termindienst.Setzen(a, t, stand.Selbst[t.Id], null, dienst.Benutzername);
            t.Version++;
        }
        foreach (var p in a.Positionen)
        {
            // Der Stand von damals: Was sich am Artikel oder an den Regeln später ändert, ändert diesen Auftrag nicht mehr.
            (p.Angaben, p.Status) = (stand.Angaben[p.Id].Angaben.AlsJson(), Positionsstatus.Bestaetigt);
            (p.Vereinbart, p.VereinbartJe) = (p.Preis, p.Preiseinheit);
        }
        a.Status = Statusregel.Kopf([.. a.Positionen.Select(p => p.Status)]);
        var ab = new BestaetigungEintrag
        {
            Id = Guid.CreateVersion7(),
            AuftragId = a.Id,
            Nummer = 1,
            Art = Bestaetigungsart.Bestaetigung,
            Datum = stand.Beleg.Datum,
            Abbild = Auftragsjson.Schreibe(stand.Beleg),
            Abweichungen = stand.Abweichungen.Count > 0 ? Auftragsjson.Schreibe(stand.Abweichungen) : null,
            Pruefsumme = druck?.Pruefsumme,
            Demobeleg = druck?.Demobeleg ?? false,
            AusgegebenVon = dienst.Benutzername,
            AusgegebenAm = jetzt,
            FreigabeVon = a.FreigabeVon,
        };
        a.Bestaetigungen.Add(ab);
        a.GeaendertAm = jetzt;
        Antworten.NaechsteVersion(db, a, e.Version);
        Sperrvermerk(db, a, befund, "Bestätigt");
        // Ein Rahmen löst keine Fertigung aus; das tun seine Abrufe.
        if (a.Art != Auftragsart.Rahmen)
        {
            db.Veroeffentlichen(new AuftragFreigegeben(a.Nummer, a.Partner, [.. a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)).Select(p => Teil(a, p))]));
        }
        if (await Antworten.SichernAsync(db, Was, ct) is { } konflikt)
        {
            return konflikt;
        }
        if (await AblegenAsync(db, a, ab, druck, dienste, "Auftrag nicht bestätigt", "Das PDF ließ sich nicht ablegen, der Auftrag bleibt unbestätigt.", ct) is { } gescheitert)
        {
            return gescheitert;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    public static Auftragsteil Teil(AuftragEintrag a, PositionEintrag p) => new(p.Nummer, p.Artikel, p.ArtikelIndex, p.Menge, p.Einheit, p.Beistellung, p.Kalkulation, p.Kalkulationsversion,
        [.. a.Zu(p).Select(t => new Auftragseinteilung(t.Nummer, t.Menge, t.BestaetigterTermin))]);

    /// <summary>Legt das PDF bei den Dokumenten ab und merkt sich, welches es ist; null = gelungen oder kein PDF.</summary>
    public static async Task<IResult?> AblegenAsync(AuftragDbContext db, AuftragEintrag a, BestaetigungEintrag ab, Belegausgabe? druck, IServiceProvider dienste, string titel, string folge, CancellationToken ct)
    {
        if (druck is not { Pdf: { } pdf })
        {
            return null;
        }
        await using var inhalt = new MemoryStream(pdf, writable: false);
        var ablage = await dienste.GetRequiredService<IDokumentablage>().AblegenAsync(new(Bezug(a.Nummer), druck.Dateiname, Dokumentart.Auftragsbestaetigung), inhalt, ct);
        if (ablage is not { Befund: Ablagebefund.Angelegt or Ablagebefund.Vorhanden, Dokument: { } dokument } || dokument.Versionen.FirstOrDefault(v => v.Sha256 == druck.Pruefsumme) is not { } abgelegt)
        {
            return Results.Problem(title: titel, detail: $"{folge} {ablage.Meldung}".TrimEnd(), statusCode: ablage.Befund == Ablagebefund.KeinRecht ? StatusCodes.Status403Forbidden : StatusCodes.Status409Conflict);
        }
        (ab.Dokument, ab.Dokumentversion) = (dokument.Id, abgelegt.Nummer);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>„Versendet“ bestätigt ein Mensch mit Weg und Empfänger.</summary>
    private static async Task<IResult> Versendet(string nummer, VersandEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        if (await dienst.LadeAsync(nummer, false, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (a.Bestaetigungen.MaxBy(b => b.Nummer) is not { VersendetAm: null } ab)
        {
            return Antworten.InVerwendung(Was, a.Bestaetigungen.Count == 0 ? $"Auftrag {nummer} ist noch nicht bestätigt." : "Die Auftragsbestätigung ist schon als versendet gemeldet.", "lässt sich nicht als versendet melden");
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.Weg is not { } weg || !Enum.IsDefined(weg))
        {
            fehler["weg"] = "Bitte wählen, wie die Auftragsbestätigung hinausgeht.";
        }
        var empfaenger = Auftragsregeln.Leer(e.Empfaenger);
        if (empfaenger?.Length > Auftragsregeln.EmpfaengerMaxLaenge)
        {
            fehler["empfaenger"] = $"Höchstens {Auftragsregeln.EmpfaengerMaxLaenge} Zeichen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        (ab.Versandweg, ab.Versandempfaenger, ab.VersendetVon, ab.VersendetAm) = (e.Weg, empfaenger, dienst.Benutzername, DateTimeOffset.UtcNow);
        return await FertigAsync(db, a, e.Version, pruefung, ct);
    }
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
