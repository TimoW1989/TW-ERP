using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Änderungsantrag nach der Bestätigung unter <c>/api/auftrag/auftraege/{nummer}/aenderung</c>. Der Auftrag selbst ändert sich erst mit „Änderung bestätigen“.</summary>
internal static class AenderungEndpunkte
{
    private const string Was = AuftragEndpunkte.Was;

    private const string Aenderung = "Änderung";

    /// <summary>Was die Arbeitsvorbereitung mit einem Klick meldet.</summary>
    public const string NochNichtBegonnen = "Noch nicht begonnen";

    /// <summary>Dasselbe, wenn von einer betroffenen Position schon etwas geliefert ist.</summary>
    public const string TeilweiseGeliefert = "Teilweise geliefert";

    public static void MapAenderung(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auftraege/{nummer}/aenderung");
        g.MapPost("/rechnen", Rechnen).Berechtigung(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapPut("", Sichern).Berechtigung(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.PreisAendern);
        g.MapPost("/stand", Stand).Berechtigung(AuftragBerechtigungen.TerminZusagen);
        g.MapPost("/freigeben", Freigeben).Berechtigung(AuftragBerechtigungen.Freigeben);
        g.MapPost("/verwerfen", Verwerfen).Berechtigung(AuftragBerechtigungen.Aendern);
        g.MapGet("/vorschau", Vorschau).Berechtigung(AuftragBerechtigungen.PreisSehen);
        g.MapPost("/bestaetigen", Bestaetigen).Berechtigung(AuftragBerechtigungen.Bestaetigen).PrueftSelbst(AuftragBerechtigungen.Stornieren).ZweiVerbindungen();
    }

    /// <summary>404, 409 (nicht bestätigt oder erledigt) oder 409 (Version veraltet); null = lässt sich über einen Antrag ändern.</summary>
    public static IResult? NichtAenderbar(AuftragEintrag? a, string nummer, int? version) =>
        a is null ? Antworten.NichtGefunden(Was, nummer)
        : a.Status == Auftragsstatus.Erfasst ? Antworten.InVerwendung(Was, $"Auftrag {a.Nummer} ist noch nicht bestätigt und lässt sich direkt ändern.", "braucht keinen Änderungsantrag")
        : !a.Aenderbar ? Antworten.InVerwendung(Was, $"Auftrag {a.Nummer} ist {Auftragsregeln.Text(a.Status)}. Was der Kunde jetzt noch braucht, ist ein neuer Auftrag.", "lässt sich nicht mehr ändern")
        : version is { } v && a.Version != v ? Antworten.Konflikt(Was, a.Version)
        : null;

    /// <summary>Wie <see cref="NichtAenderbar"/>, und es muss ein Antrag offen sein.</summary>
    private static IResult? OhneAntrag(AuftragEintrag? a, string nummer, int? version) => NichtAenderbar(a, nummer, version)
        ?? (a!.Antrag is null ? Antworten.InVerwendung(Was, "Es gibt keine offene Änderung.", "hat keine offene Änderung") : null);

    // ---- Stellen ----

    private static async Task<(Aenderungsstand? Stand, IResult? Problem)> AusEingabeAsync(string nummer, AenderungEingabe e, AenderungsantragEintrag? bisher, bool nurRechnen, Auftragsdienst dienst, Terminvorschlaege vorschlaege, Aenderungspruefung aenderungen, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        if (await dienst.PaarAsync(nummer, ct) is not var (alt, neu))
        {
            return (null, Antworten.NichtGefunden(Was, nummer));
        }
        var (werte, fehler, ohneRecht) = await dienst.AenderungAsync(alt, neu, e, await vorschlaege.ZusageAsync(alt.Id, e.Rueckfrage, bisher?.Id, ct), nurRechnen, ct);
        if (AuftragEndpunkte.Eingabefehler((fehler, ohneRecht), dienste) is { } problem)
        {
            return (null, problem);
        }
        var jetzt = DateTimeOffset.UtcNow;
        var antrag = bisher ?? new() { Id = Guid.CreateVersion7(), AuftragId = alt.Id, Nummer = 0, Von = dienst.Benutzername, Am = jetzt };
        antrag.Ausloeser = e.Ausloeser;
        antrag.Grund = Auftragsregeln.Leer(e.Grund);
        antrag.Storno = werte.Positionen.Any(w => w.Storno is not null);
        antrag.BrauchtStand = await dienst.BrauchtStandAsync(alt, neu, werte, ct);
        var ware = Auftragsdienst.Warenstand(neu, werte);
        if (antrag.StandVon is not null && antrag.Warenstand == ware)
        {
            Auftragsdienst.Zusagenuebernehmen(neu, Antragswerte.Aus(antrag.Werte));
        }
        else
        {
            (antrag.Fertigungsstand, antrag.StandVon, antrag.StandAm) = (null, null, null);
        }
        antrag.Warenstand = ware;
        neu.Antragsbearbeiter = [benutzer.Name, dienst.Benutzername];
        var stand = await aenderungen.PruefeAsync(alt, neu, werte, antrag, Belegzustand.Entwurf, true, ct);
        antrag.Freigabepflichtig = stand.Freigabepflichtig;
        if (stand.Freigabegruende.Count == 0 || antrag.Freigabestand != neu.Freigabepruefsumme)
        {
            (antrag.FreigabeVon, antrag.FreigabeAm, antrag.Freigabestand) = (null, null, null);
        }
        antrag.Werte = werte.AlsJson();
        return (stand, null);
    }

    /// <summary>Vergleich alt und neu mit allem, was die Änderung verlangt, ohne zu sichern.</summary>
    private static async Task<IResult> Rechnen(string nummer, AenderungEingabe e, Auftragsdienst dienst, Terminvorschlaege vorschlaege, Auftragspruefung pruefung, Aenderungspruefung aenderungen, IAktuellerBenutzer benutzer, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, true, ct);
        if (NichtAenderbar(a, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        var (stand, problem) = await AusEingabeAsync(nummer, e, a!.Antrag, true, dienst, vorschlaege, aenderungen, benutzer, dienste, ct);
        return problem ?? Results.Ok(await aenderungen.AusgabeAsync(stand!, await rechte.SchluesselAsync(ct), pruefung, ct));
    }

    /// <summary>Sichert den Antrag; je Auftrag ist höchstens einer offen. Der Auftrag gilt weiter wie bestätigt.</summary>
    public static async Task<IResult> Sichern(string nummer, AenderungEingabe e, AuftragDbContext db, Auftragsdienst dienst, Terminvorschlaege vorschlaege, Auftragspruefung pruefung, Aenderungspruefung aenderungen, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (NichtAenderbar(a, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        var bisher = a!.Antrag;
        var (stand, problem) = await AusEingabeAsync(nummer, e, bisher, false, dienst, vorschlaege, aenderungen, benutzer, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (stand!.Werte is { Positionen.Count: 0, LaufzeitBis: null })
        {
            return Antworten.Ungueltig(Aenderung, "positionen", "Es ist nichts geändert.");
        }
        var antrag = stand.Antrag;
        antrag.Bearbeiter = [.. antrag.Bearbeiter.Append(benutzer.Name).Append(dienst.Benutzername)
            // Wer sich den Preis selbst vereinbart hat, gibt ihn nicht auch noch frei.
            .Concat(stand.Neu.Preisfaelle.Any(p => p.Eigene is not null) ? [a.ErstelltVon] : [])
            // Ebenso, wer den Preis im Rahmen genannt hat, über den dieser Abruf hinausgeht.
            .Concat(stand.Neu.Preisfaelle.Any(p => p.UeberRahmen) ? stand.Neu.Preisbearbeiter : []).Distinct()];
        if (bisher is null)
        {
            antrag.Nummer = a.Antraege.Select(x => x.Nummer).DefaultIfEmpty(0).Max() + 1;
            a.Antraege.Add(antrag);
        }
        else
        {
            antrag.Version++;
        }
        // Übernommen ist die Zusage nur, wenn ihr Tag wirklich im Antrag steht.
        var zusage = await vorschlaege.ZusageAsync(a.Id, e.Rueckfrage, antrag.Id, ct) is { } z
            && stand.Werte.Positionen.Any(w => w.Storno is null && w.Einteilungen.Any(t => !t.Erledigt && (t.BestaetigterTermin == z.Termin || t.Wunschtermin == z.Termin))) ? z : null;
        if (zusage is not null)
        {
            antrag.Grund = Terminvorschlaege.Grund(antrag.Grund, zusage.Rueckfrage);
        }
        var vorschlag = await vorschlaege.ImAntragAsync(antrag.Id, zusage, ct);
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, e.Version);
        if (await Antworten.SichernOderKonfliktAsync(db, Was, ct) is { } konflikt)
        {
            return konflikt;
        }
        if (vorschlag is not null)
        {
            await vorschlaege.MeldenAsync(vorschlag, nummer, ct);
        }
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    // ---- Stand der Fertigung ----

    /// <summary>
    /// Die Arbeitsvorbereitung sagt, was schon gefertigt oder beschafft ist, und nennt die Termine. Ohne Angabe gilt, was die Fertigung und die Lieferungen melden, sonst „Noch nicht begonnen“, mit den gewünschten Terminen: ein Klick.
    /// </summary>
    private static async Task<IResult> Stand(string nummer, StandEingabe e, AuftragDbContext db, Auftragsdienst dienst, Termindienst termine, Auftragspruefung pruefung, IEnumerable<IAuftragsbindung> module, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (OhneAntrag(a, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        var antrag = a!.Antrag!;
        if (!antrag.BrauchtStand)
        {
            return Antworten.InVerwendung(Was, "Diese Änderung betrifft die Fertigung nicht.", "braucht keine Auskunft der Arbeitsvorbereitung");
        }
        var fehler = new Dictionary<string, string>();
        var text = Auftragsregeln.Leer(e.Stand);
        if (text?.Length > Auftragsregeln.PositionstextMaxLaenge)
        {
            fehler["stand"] = $"Höchstens {Auftragsregeln.PositionstextMaxLaenge} Zeichen.";
        }
        if (await dienst.PaarAsync(nummer, ct) is not var (alt, neu))
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        var werte = Antragswerte.Aus(antrag.Werte);
        if (Auftragsdienst.Anwenden(neu, werte, dienst.Benutzername) is { } veraltet)
        {
            return Antworten.InVerwendung(Was, veraltet, "ist inzwischen teilweise geliefert");
        }
        var heute = Auftragsdienst.Heute();
        var genannt = e.Termine ?? [];
        foreach (var w in werte.Positionen.Where(w => w.Position.Status != Positionsstatus.Storniert && Auftragsregeln.Liefert(w.Position.Art)))
        {
            var p = neu.Positionen.First(x => x.Id == w.Position.Id);
            foreach (var t in w.Einteilungen.Where(t => !t.Erledigt))
            {
                var i = Enumerable.Range(0, genannt.Count).FirstOrDefault(i => genannt[i].Position == p.Nummer && (genannt[i].Einteilung == t.Nummer || (genannt[i].Einteilung == 0 && t == w.Einteilungen[0])), -1);
                var eigener = i < 0 ? null : genannt[i].Termin;
                if (eigener is null && (t.BestaetigterTermin is not null || Termindienst.NachMaterialeingang(p)))
                {
                    continue;
                }
                var feld = i < 0 ? $"position{p.Nummer}" : $"termine[{i}].termin";
                if ((eigener ?? await dienst.StandvorschlagAsync(alt, neu, p, t, ct)) is not { } tag)
                {
                    fehler[feld] = $"Position {p.Nummer}: Der Termin fehlt.";
                    continue;
                }
                var grund = i < 0 ? null : Auftragsregeln.Leer(genannt[i].Grund);
                if ((Terminregel.Fehler(tag, heute, await dienst.StandfruehesterAsync(alt, neu, p, t, ct), await termine.ArbeitstagAsync(tag, ct), grund) ?? (grund?.Length > Auftragsregeln.GrundMaxLaenge ? $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen." : null)) is { } meldung)
                {
                    fehler[feld] = $"Position {p.Nummer}: {meldung}";
                    continue;
                }
                Termindienst.Setzen(neu, t, tag, grund, dienst.Benutzername);
                t.Hinweis = grund;
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig("Stand der Fertigung", fehler);
        }
        text ??= await GemeldetAsync(nummer, alt, werte, module, ct);
        (antrag.Fertigungsstand, antrag.StandVon, antrag.StandAm, antrag.Werte) = (text, dienst.Benutzername, DateTimeOffset.UtcNow, werte.AlsJson());
        antrag.Version++;
        return await AuftragEndpunkte.FertigAsync(db, a, e.Version, pruefung, ct);
    }

    /// <summary>Was Lieferungen und Rückmeldungen zu den geänderten Positionen hergeben: Ein leeres Feld behauptet nichts, was die Werkstatt anders gemeldet hat.</summary>
    private static async Task<string> GemeldetAsync(string nummer, AuftragEintrag alt, Antragswerte werte, IEnumerable<IAuftragsbindung> module, CancellationToken ct)
    {
        List<string> teile = [];
        if (werte.Positionen.Any(w => alt.Einteilungen.Any(t => t.PositionId == w.Position.Id && t.Geliefert > 0m)))
        {
            teile.Add(TeilweiseGeliefert);
        }
        var positionen = werte.Positionen.Select(w => w.Position.Nummer).ToHashSet();
        foreach (var m in module)
        {
            teile.AddRange((await m.StandAsync(nummer, ct)).Where(b => b.Begonnen && positionen.Contains(b.Position)).Select(b => $"Position {b.Position}: {b.Text}"));
        }
        var text = teile.Count == 0 ? NochNichtBegonnen : string.Join(". ", teile);
        return text.Length <= Auftragsregeln.PositionstextMaxLaenge ? text : text[..(Auftragsregeln.PositionstextMaxLaenge - 1)] + "…";
    }

    // ---- Entscheiden ----

    /// <summary>Vier-Augen wie vor der ersten Bestätigung. Gemessen wird am ursprünglich vereinbarten Preis, nicht am zuletzt geänderten.</summary>
    private static async Task<IResult> Freigeben(string nummer, Versionseingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (OhneAntrag(a, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        var antrag = a!.Antrag!;
        if (!antrag.Freigabepflichtig || antrag.FreigabeVon is not null)
        {
            return Antworten.InVerwendung(Was, "Die Änderung braucht keine Freigabe.", "ist nicht freizugeben");
        }
        if (Aenderungspruefung.DarfNichtFreigeben(antrag, a.Preisbearbeiter, benutzer.Name) || Aenderungspruefung.DarfNichtFreigeben(antrag, a.Preisbearbeiter, dienst.Benutzername))
        {
            return Results.Problem(title: "Freigabe durch eine zweite Person", detail: "Sie haben an den Preisen dieses Auftrags selbst gearbeitet. Freigeben muss jemand anderes.", statusCode: StatusCodes.Status403Forbidden);
        }
        if (await dienst.PaarAsync(nummer, ct) is not var (_, neu) || Auftragsdienst.Anwenden(neu, Antragswerte.Aus(antrag.Werte), antrag.Von) is not null)
        {
            return Antworten.Konflikt(Was, null);
        }
        (antrag.FreigabeVon, antrag.FreigabeAm, antrag.Freigabepflichtig, antrag.Freigabestand) = (dienst.Benutzername, DateTimeOffset.UtcNow, false, neu.Freigabepruefsumme);
        antrag.Version++;
        return await AuftragEndpunkte.FertigAsync(db, a, e.Version, pruefung, ct);
    }

    /// <summary>Verwerfen ändert am Auftrag nichts; der Antrag bleibt mit seinem Grund stehen. Das geht auch, wenn inzwischen alles geliefert ist: Sonst bliebe der Antrag für immer offen.</summary>
    private static async Task<IResult> Verwerfen(string nummer, HaltEingabe e, AuftragDbContext db, Auftragsdienst dienst, Terminvorschlaege vorschlaege, Auftragspruefung pruefung, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if ((a?.Antrag is null ? OhneAntrag(a, nummer, e.Version) : a.Version != e.Version ? Antworten.Konflikt(Was, a.Version) : null) is { } nicht)
        {
            return nicht;
        }
        var antrag = a!.Antrag!;
        (antrag.Status, antrag.Verwerfgrund, antrag.ErledigtVon, antrag.ErledigtAm) = (AenderungsantragEintrag.Verworfen, Auftragsregeln.Kurz(Auftragsregeln.Leer(e.Grund), Auftragsregeln.GrundMaxLaenge), dienst.Benutzername, DateTimeOffset.UtcNow);
        antrag.Version++;
        // Die Zusage der Arbeitsvorbereitung gilt noch; sie steht wieder am Auftrag.
        await vorschlaege.ImAntragAsync(antrag.Id, null, ct);
        return await AuftragEndpunkte.FertigAsync(db, a, e.Version, pruefung, ct);
    }

    /// <summary>PDF der nächsten Version als Entwurf; wird nicht abgelegt.</summary>
    private static async Task<IResult> Vorschau(string nummer, Auftragsdienst dienst, Aenderungspruefung aenderungen, IServiceProvider dienste, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, true, ct);
        if (OhneAntrag(a, nummer, null) is { } nicht)
        {
            return nicht;
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck)
        {
            return Antworten.InVerwendung(Was, "Der Belegdruck ist nicht installiert.", "hat keine Vorschau");
        }
        var (stand, problem) = await AusAntragAsync(a!, Belegzustand.Entwurf, false, dienst, aenderungen, ct);
        if (problem is not null)
        {
            return problem;
        }
        var ergebnis = Belegausgabe.Aus(await druck.ErzeugenAsync(stand!.Beleg!, ct));
        return ergebnis.Pdf is { } pdf ? new Belegantwort(pdf, ergebnis.Dateiname) : AuftragEndpunkte.KeinBeleg(ergebnis);
    }

    private static async Task<(Aenderungsstand? Stand, IResult? Problem)> AusAntragAsync(AuftragEintrag a, Belegzustand zustand, bool mitDruck, Auftragsdienst dienst, Aenderungspruefung aenderungen, CancellationToken ct)
    {
        var werte = Antragswerte.Aus(a.Antrag!.Werte);
        if (await dienst.PaarAsync(a.Nummer, ct) is not var (alt, neu))
        {
            return (null, Antworten.Konflikt(Was, null));
        }
        if (Auftragsdienst.Anwenden(neu, werte, dienst.Benutzername) is { } veraltet)
        {
            return (null, Antworten.InVerwendung(Was, veraltet, "ist inzwischen teilweise geliefert"));
        }
        neu.Lieferstand();
        await dienst.KontaktAsync(neu, ct);
        var stand = await aenderungen.PruefeAsync(alt, neu, werte, a.Antrag, zustand, mitDruck, ct);
        return stand.Beleg is null ? (null, Antworten.InVerwendung(Was, "Zu diesem Auftrag gibt es keine Auftragsbestätigung.", "lässt sich nicht ändern")) : (stand, null);
    }

    /// <summary>
    /// Änderung bestätigen: prüfen, PDF der nächsten Version erzeugen, die neuen Werte in den Auftrag schreiben, ablegen und die Folgemodule benachrichtigen. Alles in einer Transaktion; vorher gilt der alte Stand,
    /// danach der neue, dazwischen gibt es nichts. Frühere Versionen bleiben, wie sie ausgegeben sind.
    /// </summary>
    public static async Task<IResult> Bestaetigen(string nummer, Versionseingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, Aenderungspruefung aenderungen, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var gelesen = await dienst.LadeAsync(nummer, true, ct);
        if (OhneAntrag(gelesen, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        if (gelesen!.Antrag!.Storno && !await rechte.HatAsync(AuftragBerechtigungen.Stornieren, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, AuftragBerechtigungen.Stornieren, $"Ein Storno bestätigt, wer das Recht „Stornieren“ hat ({AuftragBerechtigungen.Stornieren}). Der Antrag ist gesichert.");
        }
        var (stand, problem) = await AusAntragAsync(gelesen, Belegzustand.Endgueltig, true, dienst, aenderungen, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (stand!.Offen.Count > 0)
        {
            return Results.Problem(title: "Vor der Bestätigung ist noch etwas offen", detail: string.Join(" ", stand.Offen.Select(o => o.Text)), statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["fehlend"] = stand.Offen });
        }
        var befund = dienste.GetService<IKundenAuskunft>() is { } kunden ? await kunden.PruefeAsync(gelesen.Partner, Vorhaben.Auftrag, ct) : null;
        Belegausgabe? druck = null;
        if (pruefung.Belegfaehig)
        {
            druck = Belegausgabe.Aus(await dienste.GetRequiredService<IBelegdruck>().ErzeugenAsync(stand.Beleg!, ct));
            if (druck.Pdf is null)
            {
                return AuftragEndpunkte.KeinBeleg(druck);
            }
        }

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Wer gerade eine Lieferung meldet oder zum zweiten Mal klickt, wartet hier.
        await AuftragEndpunkte.SperreAsync(db, "termin", nummer, ct);
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (OhneAntrag(a, nummer, e.Version) is { } spaeter)
        {
            return spaeter;
        }
        var damals = stand.Alt.Einteilungen.ToDictionary(t => t.Id, t => t.Version);
        if (a!.Einteilungen.Count != damals.Count || a.Einteilungen.Any(t => damals.GetValueOrDefault(t.Id) != t.Version))
        {
            return Results.Problem(title: "Inzwischen geliefert", detail: "Zu diesem Auftrag ist gerade eine Lieferung gemeldet worden. Bitte neu laden und die Änderung prüfen.", statusCode: StatusCodes.Status409Conflict);
        }
        var antrag = a.Antrag!;
        var jetzt = DateTimeOffset.UtcNow;
        if (Auftragsdienst.Anwenden(a, Antragswerte.Aus(antrag.Werte), dienst.Benutzername) is not null)
        {
            return Antworten.Konflikt(Was, null);
        }
        foreach (var p in a.Positionen)
        {
            if (p.Angaben is null)
            {
                p.Angaben = stand.Angaben[p.Id].Angaben.AlsJson();
            }
            if (stand.Alt.Positionen.All(x => x.Id != p.Id))
            {
                (p.Vereinbart, p.VereinbartJe) = (p.Preis, p.Preiseinheit);
            }
            if (p.Status == Positionsstatus.Storniert)
            {
                (p.Halt, p.Haltgrund) = (false, null);
            }
        }
        if (await ImRahmenAsync(db, stand, a, antrag, ct) is { } rahmenproblem)
        {
            return rahmenproblem;
        }
        a.Lieferstand();
        var ab = new BestaetigungEintrag
        {
            Id = Guid.CreateVersion7(),
            AuftragId = a.Id,
            Nummer = stand.Beleg!.Version,
            Art = a.Status == Auftragsstatus.Storniert ? Bestaetigungsart.Storno : Bestaetigungsart.Aenderung,
            Datum = stand.Beleg.Datum,
            Abbild = Auftragsjson.Schreibe(stand.Beleg),
            Aenderungen = Auftragsjson.Schreibe(stand.Vergleich),
            Pruefsumme = druck?.Pruefsumme,
            Demobeleg = druck?.Demobeleg ?? false,
            AusgegebenVon = dienst.Benutzername,
            AusgegebenAm = jetzt,
            FreigabeVon = antrag.FreigabeVon,
        };
        a.Bestaetigungen.Add(ab);
        (antrag.Status, antrag.ErledigtVon, antrag.ErledigtAm) = (AenderungsantragEintrag.Bestaetigt, dienst.Benutzername, jetzt);
        antrag.Version++;
        a.GeaendertAm = jetzt;
        Antworten.NaechsteVersion(db, a, e.Version);
        AuftragEndpunkte.Sperrvermerk(db, a, befund, "Änderung bestätigt");
        Melden(db, stand.Alt, a, ab.Nummer);
        if (await Antworten.SichernAsync(db, Was, ct) is { } konflikt)
        {
            return konflikt;
        }
        if (await AuftragEndpunkte.AblegenAsync(db, a, ab, druck, dienste, "Änderung nicht bestätigt", "Das PDF ließ sich nicht ablegen, es gilt weiter der bisherige Stand.", ct) is { } gescheitert)
        {
            return gescheitert;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    /// <summary>Prüft unter der Sperre des Rahmens noch einmal, ob die Änderung zu dem passt, was inzwischen abgerufen ist.</summary>
    /// <param name="a">Der Auftrag mit den neuen Werten, noch nicht gesichert.</param>
    private static async Task<IResult?> ImRahmenAsync(AuftragDbContext db, Aenderungsstand stand, AuftragEintrag a, AenderungsantragEintrag antrag, CancellationToken ct)
    {
        if (a.Art == Auftragsart.Auftrag)
        {
            return null;
        }
        const string Titel = "Inzwischen abgerufen";
        static IResult Veraltet(string text) => Results.Problem(title: Titel, detail: text, statusCode: StatusCodes.Status409Conflict);
        var rahmen = new Rahmendienst(db);
        await rahmen.SperreAsync(a.Rahmen ?? a.Nummer, ct);
        if (a.Art == Auftragsart.Rahmen)
        {
            foreach (var p in a.Geordnet)
            {
                if (stand.Alt.Positionen.FirstOrDefault(x => x.Id == p.Id) is { } vorher && await rahmen.GrenzeAsync(a, vorher, p, ct) is var (_, text))
                {
                    return Veraltet($"{text} Bitte die Änderung anpassen.");
                }
            }
            return null;
        }
        if (await rahmen.LageAsync(a, ct) is not { } lage || lage.Anlaesse.Count == 0)
        {
            return null;
        }
        var fragen = string.Join(" ", lage.Fragen);
        if (antrag.Grund is null || Rahmenregel.Ueber(lage.Menge, lage.Abruf) > stand.Werte.Ueberzogen)
        {
            return Veraltet($"{fragen} Bitte die Änderung prüfen und mit Grund neu sichern.");
        }
        a.Abrufgrund = antrag.Grund;
        Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Abruf aus Rahmen {a.Rahmen} mit Grund: {fragen}");
        return null;
    }

    /// <summary>Stornierte Positionen meldet ein eigenes Ereignis, alles andere „geaendert“. Preise nennt keines; ein nur geänderter Preis geht die Fertigung nichts an.</summary>
    private static void Melden(AuftragDbContext db, AuftragEintrag alt, AuftragEintrag neu, int bestaetigung)
    {
        // Die Folgemodule kennen einen Rahmen nicht.
        if (neu.Art == Auftragsart.Rahmen)
        {
            return;
        }
        List<Auftragsaenderung> geaendert = [];
        List<Auftragsteil> storniert = [];
        foreach (var p in neu.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)))
        {
            var vorher = alt.Positionen.FirstOrDefault(x => x.Id == p.Id) is { } v ? (Status: v.Status, Teil: AuftragEndpunkte.Teil(alt, v)) : ((Positionsstatus Status, Auftragsteil Teil)?)null;
            var nachher = AuftragEndpunkte.Teil(neu, p);
            if (p.Status == Positionsstatus.Storniert)
            {
                if (vorher is { Status: not Positionsstatus.Storniert } x)
                {
                    storniert.Add(x.Teil);
                }
            }
            else if (vorher is not { } y || Auftragsjson.Schreibe(y.Teil) != Auftragsjson.Schreibe(nachher))
            {
                geaendert.Add(new(p.Nummer, vorher?.Teil, nachher, p.Halt));
            }
        }
        if (geaendert.Count > 0)
        {
            db.Veroeffentlichen(new AuftragGeaendert(neu.Nummer, neu.Partner, bestaetigung, neu.Halt, geaendert));
        }
        if (storniert.Count > 0)
        {
            db.Veroeffentlichen(new AuftragStorniert(neu.Nummer, neu.Partner, bestaetigung, neu.Status == Auftragsstatus.Storniert, storniert));
        }
        if (neu.Status == Auftragsstatus.Geliefert)
        {
            db.Veroeffentlichen(new AuftragAbgeschlossen(neu.Nummer, neu.Partner));
        }
    }
}
