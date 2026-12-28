using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Was nach dem Versand kommt: nachfassen, annehmen, absagen, Preise festschreiben; unter <c>/api/angebot/angebote/{id}</c>.</summary>
internal static class AbschlussEndpunkte
{
    private const string Was = AngebotEintrag.Art;

    /// <summary>Einheiten, in denen Preise vereinbart werden können.</summary>
    private static readonly string[] Preiseinheiten = ["KG", "M2", "M", "STK"];

    public static void MapAbschluss(this RouteGroupBuilder api)
    {
        api.MapGet("/absagegruende", () => Results.Ok(Abschlussregeln.Absagegruende)).Berechtigung(AngebotBerechtigungen.Sehen);
        var g = api.MapGroup("/angebote/{id:guid}");
        g.MapPost("/nachfassen", Nachfassen).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapGet("/annahme", Vorbereiten).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapPost("/annahme/pruefen", Pruefen).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapPost("/annahme", Annehmen).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapPost("/absage", Absagen).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapPost("/absage/zuruecknehmen", Zuruecknehmen).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapPost("/oeffnen", Oeffnen).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapGet("/vereinbarung", Vereinbarungsvorschlag).Berechtigung(AngebotBerechtigungen.Abschliessen);
        g.MapPost("/vereinbarung", Festschreiben).Berechtigung(AngebotBerechtigungen.Abschliessen);
    }

    /// <summary>404, 409 (nicht beim Kunden) oder 409 (Version veraltet); null = darf weitergehen.</summary>
    private static IResult? NichtOffen(AngebotEintrag? a, Guid id, int version, string titel) =>
        a is null ? Antworten.NichtGefunden(Was, id)
        : !Angebotsregeln.Offen(a.Status) && !a.RestOffen ? Antworten.InVerwendung(Was, $"Version {a.Kennung} ist {Angebotsregeln.Text(a.Status)}. Das geht nur bei einer ausgegebenen oder versendeten oder mit offenem Rest.", titel)
        : a.Version != version ? Antworten.Konflikt(Was, a.Version)
        : null;

    private static async Task<IResult> FertigAsync(AngebotDbContext db, AngebotEintrag a, int gelesen, Angebotsdienst dienst, Abschlussdienst? melden, CancellationToken ct)
    {
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, gelesen);
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        if (melden is not null)
        {
            await melden.AnfrageMeldenAsync(a, ct);
        }
        return Results.Ok(await dienst.AusgabeAsync(a, ct));
    }

    /// <summary>Gespräch notieren; der offene Termin ist damit erledigt, ein neuer nur auf Wunsch gesetzt.</summary>
    private static async Task<IResult> Nachfassen(Guid id, NachfassEingabe e, AngebotDbContext db, Angebotsdienst dienst, CancellationToken ct)
    {
        var a = await AngebotEndpunkte.LadeAsync(db, id, ct);
        if (NichtOffen(a, id, e.Version, "wartet nicht auf Antwort") is { } problem)
        {
            return problem;
        }
        var heute = Angebotsdienst.Heute();
        var fehler = new Dictionary<string, string>();
        var text = Angebotsregeln.Leer(e.Text);
        if (text is null || text.Length > Angebotsregeln.NotizMaxLaenge)
        {
            fehler["text"] = text is null ? "Bitte kurz notieren, was besprochen ist." : $"Höchstens {Angebotsregeln.NotizMaxLaenge} Zeichen.";
        }
        if (e.Wieder is { } wieder && (wieder <= heute || wieder > heute.AddDays(Angebotsregeln.GueltigkeitMaxTage)))
        {
            fehler["wieder"] = "Der nächste Termin muss nach heute liegen, höchstens zwei Jahre voraus.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        a!.Nachfassungen.Add(new() { Id = Guid.CreateVersion7(), AngebotId = a.Id, Zeit = DateTimeOffset.UtcNow, Tag = heute, Von = dienst.Benutzername, Text = text! });
        a.NachfassenAm = e.Wieder;
        return await FertigAsync(db, a, e.Version, dienst, null, ct);
    }

    /// <summary>Warnungen vor der Annahme, damit sie im Dialog stehen, bevor jemand bestätigt.</summary>
    private static async Task<IResult> Vorbereiten(Guid id, DateOnly? bestelldatum, AngebotDbContext db, Abschlussdienst dienst, CancellationToken ct) =>
        await AngebotEndpunkte.LadeAsync(db, id, ct) is not { } a ? Antworten.NichtGefunden(Was, id) : Results.Ok(await dienst.VorbereitenAsync(a, bestelldatum, ct));

    /// <summary>Rechnet die eingegebenen Mengen, ohne etwas zu sichern.</summary>
    private static async Task<IResult> Pruefen(Guid id, Annahmepruefung e, AngebotDbContext db, Abschlussdienst dienst, CancellationToken ct) =>
        await AngebotEndpunkte.LadeAsync(db, id, ct) is not { } a ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await dienst.VorschauAsync(a, [.. (e.Positionen ?? []).Where(p => p.Position is not null).Select(p => new Annahmeposition(p.Position!.Value, p.Menge))], ct));

    private static async Task<IResult> Annehmen(Guid id, AnnahmeEingabe e, AngebotDbContext db, Angebotsdienst dienst, Abschlussdienst abschluss, CancellationToken ct)
    {
        var a = await AngebotEndpunkte.LadeAsync(db, id, ct);
        if (NichtOffen(a, id, e.Version, "lässt sich nicht annehmen") is { } problem)
        {
            return problem;
        }
        if ((e.Positionen ?? []).Any(p => p.Position is null))
        {
            return Antworten.Ungueltig(Was, "positionen", "Bitte die Position angeben.");
        }
        var ergebnis = await abschluss.AnnehmenAsync(a!, new(a!.Nummer, a.Versionsnummer, e.Bestellnummer, e.Bestelldatum ?? default, [.. (e.Positionen ?? []).Select(p => new Annahmeposition(p.Position!.Value, p.Menge))])
        {
            Telefonisch = e.Telefonisch,
            Besteller = e.Besteller,
            RestOffen = e.RestOffen,
            Restgrund = e.Restgrund,
            Resttext = e.Resttext,
            Entscheidung = e.Entscheidung,
            GeseheneWarnungen = e.GeseheneWarnungen ?? [],
        }, e.Version, ct);
        return ergebnis.Ausgang switch
        {
            Annahmeausgang.Angenommen or Annahmeausgang.Vorhanden => Results.Ok(await dienst.AusgabeAsync(a, ct)),
            Annahmeausgang.Ungueltig => Antworten.Ungueltig(Was, ergebnis.Fehler),
            Annahmeausgang.EntscheidungNoetig => Results.ValidationProblem(new Dictionary<string, string[]> { ["entscheidung"] = [ergebnis.Meldung!] }, detail: ergebnis.Meldung, title: "Bitte entscheiden",
                extensions: new Dictionary<string, object?> { ["warnungen"] = ergebnis.Warnungen }),
            Annahmeausgang.Konflikt => Antworten.Konflikt(Was, null),
            _ => Antworten.InVerwendung(Was, ergebnis.Meldung ?? "", "lässt sich nicht annehmen"),
        };
    }

    private static async Task<IResult> Absagen(Guid id, AbsageEingabe e, AngebotDbContext db, Angebotsdienst dienst, Abschlussdienst abschluss, CancellationToken ct)
    {
        var a = await AngebotEndpunkte.LadeAsync(db, id, ct);
        if (NichtOffen(a, id, e.Version, "lässt sich nicht absagen") is { } problem)
        {
            return problem;
        }
        var fehler = Abschlussregeln.Grundfehler(e.Grund, e.Text);
        if (e.Positionen is { Count: 0 })
        {
            fehler["positionen"] = "Bitte mindestens eine Position wählen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if (e.Positionen is { } gewaehlt && a!.Positionen.Where(p => p.Antwort == Positionsantwort.Bestellt && gewaehlt.Contains(p.Nummer)).Select(p => p.Nummer).Order().ToList() is { Count: > 0 } bestellt)
        {
            return Antworten.Ungueltig(Was, "positionen", $"Position {string.Join(", ", bestellt)} ist schon bestellt und lässt sich nicht absagen.");
        }
        if (abschluss.Absagen(a!, e.Positionen, e.Grund!, Angebotsregeln.Leer(e.Text)) is { Count: > 0 } unbekannt)
        {
            return Antworten.Ungueltig(Was, "positionen", $"Position {string.Join(", ", unbekannt)} gibt es im Angebot nicht.");
        }
        return await FertigAsync(db, a!, e.Version, dienst, a!.Status == Angebotsstatus.Abgesagt ? abschluss : null, ct);
    }

    /// <summary>Irrtum bei einer Teilabsage: Diese Position ist wieder offen, die übrigen Absagen bleiben.</summary>
    private static async Task<IResult> Zuruecknehmen(Guid id, RuecknahmeEingabe e, AngebotDbContext db, Angebotsdienst dienst, Abschlussdienst abschluss, CancellationToken ct)
    {
        var a = await AngebotEndpunkte.LadeAsync(db, id, ct);
        if (a is { Status: Angebotsstatus.TeilweiseAngenommen, RestOffen: false } && Angebotsregeln.Abgelaufen(a.GueltigBis, Angebotsdienst.Heute()))
        {
            return Antworten.InVerwendung(Was, $"Das Angebot galt nur bis {Angebotstext.Tag(a.GueltigBis)}. Der Rest braucht ein neues Angebot.", "ist abgelaufen");
        }
        return (a is { Status: Angebotsstatus.TeilweiseAngenommen, RestOffen: false } && a.Version == e.Version ? null : NichtOffen(a, id, e.Version, "hat keine einzelne Absage")) is { } problem ? problem
            : e.Position is not { } nummer || !await abschluss.ZuruecknehmenAsync(a!, nummer, ct) ? Antworten.Ungueltig(Was, "position", "Diese Position ist nicht abgesagt.")
            : await FertigAsync(db, a!, e.Version, dienst, null, ct);
    }

    /// <summary>Irrtum bei Annahme oder Absage: wieder offen, mit Grund im Protokoll.</summary>
    private static async Task<IResult> Oeffnen(Guid id, Versionseingabe e, AngebotDbContext db, Angebotsdienst dienst, Abschlussdienst abschluss, IServiceProvider dienste, CancellationToken ct)
    {
        if (await AngebotEndpunkte.LadeAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (!Angebotsregeln.Abgeschlossen(a.Status))
        {
            return Antworten.InVerwendung(Was, $"Version {a.Kennung} ist {Angebotsregeln.Text(a.Status)}.", "ist nicht abgeschlossen");
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        // Zurück geht immer nur die letzte Bestellung.
        foreach (var bindung in a.Bestellt ? dienste.GetServices<IAngebotsbindung>() : [])
        {
            if (await bindung.BelegAsync(a.Nummer, a.Bestellungen[^1].Nummer, ct) is { } beleg)
            {
                return Antworten.InVerwendung(Was, $"Aus der Bestellung ist schon {beleg} entstanden.", "lässt sich nicht wieder öffnen");
            }
        }
        var grund = Angebotsregeln.Leer(e.Grund);
        if (grund is null || grund.Length > Angebotsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", grund is null ? "Bitte den Grund angeben." : $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.");
        }
        var neuere = await db.Angebote.Where(x => x.Nummer == a.Nummer && x.Versionsnummer > a.Versionsnummer && x.Status != Angebotsstatus.Entwurf && x.Status != Angebotsstatus.Verworfen).Select(x => x.Status).ToListAsync(ct);
        // Eine Bestellung geht immer zurück, sonst ließe sich die neuere Version nie bestellen.
        if (neuere.Count > 0 && a.Status == Angebotsstatus.Abgesagt)
        {
            return Antworten.InVerwendung(Was, "Der Kunde hat schon eine neuere Version. Dort weiterarbeiten.", "lässt sich nicht wieder öffnen");
        }
        await abschluss.OeffnenAsync(a, grund, neuere.Exists(s => s != Angebotsstatus.Freigegeben), ct);
        return await FertigAsync(db, a, e.Version, dienst, abschluss, ct);
    }

    // ---- Preisvereinbarung ----

    /// <summary>
    /// Bestellte Teile mit Artikel und allen angebotenen Staffeln. Zuschnitte haben keinen eigenen Artikel; ihr Preis kommt aus der Preisliste und braucht keine Vereinbarung.
    /// </summary>
    private static List<(PositionEintrag P, Vereinbarungswunsch Wunsch)> Wuensche(AngebotEintrag a, DateOnly? bis) =>
        a is not { Partner: { } kunde, Bestelldatum: not null } ? [] :
        [.. a.Geordnet.Where(p => p is { Antwort: Positionsantwort.Bestellt, Artikel: not null, Art: Angebotspositionsart.Kalkulation or Angebotspositionsart.Artikel }).Select(p => (P: p, Zeilen: a.Zeilen(p)))
            .Where(x => x.Zeilen.Count > 0 && x.Zeilen.All(z => z.Preis is not null && z.Preiseinheit == x.Zeilen[0].Preiseinheit && Preiseinheiten.Contains(z.Einheit)))
            .Select(x => (x.P, new Vereinbarungswunsch(kunde, x.P.Artikel!, x.P.ArtikelIndex, x.Zeilen[0].Einheit, x.Zeilen[0].Preiseinheit, [.. x.Zeilen.Select(z => new Vereinbarungsstufe(z.Menge, z.Preis!.Value))], a.Bestellungen.First(b => b.Nummer == (x.P.Bestellung ?? 1)).Bestelldatum, bis,
                new("Angebot", a.Nummer, a.Versionsnummer, x.P.Nummer.ToString(System.Globalization.CultureInfo.InvariantCulture), new Objektbezug(AngebotModule.Kennung, AngebotEintrag.Art, a.Kennung))) { Waehrung = a.Waehrung, ImBelegFreigegebenVon = ZweitePerson(a) }))];

    /// <summary>Wer die Preise dieser Version als zweite Person freigegeben hat: Dann entscheidet niemand noch einmal über dieselben. Wer selbst mitgearbeitet hat (ohne Vier Augen möglich), zählt nicht.</summary>
    private static string? ZweitePerson(AngebotEintrag a) =>
        a is { Freigabe: Freigabestatus.Erteilt, FreigabeVon: { } von } && !Freigaberegel.Mitgearbeitet(von, a.Bearbeiter, a.FreigabeAngefordertVon) ? von : null;

    private static async Task<IResult> Vereinbarungsvorschlag(Guid id, AngebotDbContext db, IServiceProvider dienste, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await AngebotEndpunkte.LadeAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        // Ein Jahr als Vorschlag: Unbefristet bliebe der Preis auch dann stehen, wenn das Material teurer wird.
        var bis = a.Bestelldatum?.AddYears(1).AddDays(-1);
        if (dienste.GetService<IPreisvereinbarung>() is not { } vereinbarung || !await rechte.HatAsync(PreiseRechte.VereinbarungAendern, ct) || Wuensche(a, bis) is not { Count: > 0 } wuensche)
        {
            return Results.Ok(new VereinbarungsvorschlagAusgabe(null, null, []));
        }
        // Aus mehreren Bestellungen gilt jeder Preis ab seiner eigenen.
        var ab = wuensche.Select(w => w.Wunsch.GueltigAb).Distinct().ToList();
        return Results.Ok(new VereinbarungsvorschlagAusgabe(ab.Count > 1 ? null : a.Bestelldatum, bis, Zeilen(wuensche, await vereinbarung.VorschlagenAsync([.. wuensche.Select(w => w.Wunsch)], ct))));
    }

    private static List<VereinbarungszeileAusgabe> Zeilen(List<(PositionEintrag P, Vereinbarungswunsch Wunsch)> wuensche, IReadOnlyList<Vereinbarungsergebnis> ergebnisse) =>
        [.. wuensche.Zip(ergebnisse, (w, r) => new VereinbarungszeileAusgabe(w.P.Nummer, w.Wunsch.Artikel, w.Wunsch.Index, w.P.Bezeichnung, [.. w.Wunsch.Stufen.Select(s => new VereinbarungsstufeAusgabe(s.AbMenge, s.Preis))], w.Wunsch.Einheit, w.Wunsch.Preismenge,
            r.Befund, r.Vereinbarung?.Nummer, [.. r.Fehler.Values], r.Hinweise, r.Verdraengt, r.Freigabehinweis, r.Vereinbarung?.WartetAufFreigabe == true))];

    /// <summary>Schreibt die Preise der gewählten Positionen für den Kunden fest; ein zweiter Klick legt nichts Zweites an.</summary>
    private static async Task<IResult> Festschreiben(Guid id, FestschreibenEingabe e, AngebotDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await AngebotEndpunkte.LadeAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (dienste.GetService<IPreisvereinbarung>() is not { } vereinbarung)
        {
            return Antworten.InVerwendung(Was, "Das Modul Preise ist nicht installiert.", "hat keine Preisvereinbarung");
        }
        if (e.GueltigBis < a.Bestelldatum)
        {
            return Antworten.Ungueltig(Was, "gueltigBis", "Das Ende liegt vor der Bestellung.");
        }
        var wuensche = Wuensche(a, e.GueltigBis).Where(w => e.Positionen?.Contains(w.P.Nummer) == true).ToList();
        if (wuensche.Count == 0)
        {
            return Antworten.Ungueltig(Was, "positionen", "Bitte mindestens eine bestellte Position mit Artikel wählen.");
        }
        // Was der Kunde schon zugesagt bekam, verdrängt niemand aus Versehen (Leitplanke F16).
        var ungesehen = (await vereinbarung.VorschlagenAsync([.. wuensche.Select(w => w.Wunsch)], ct)).Zip(wuensche, (r, w) => (w.P.Nummer, Alt: r.Verdraengt.Where(v => e.Verdraengt?.Contains(v.Nummer) != true).ToList())).Where(x => x.Alt.Count > 0).ToList();
        if (ungesehen.Count > 0)
        {
            return Antworten.Ungueltig(Was, "positionen", string.Join(" ", ungesehen.Select(x => $"Position {x.Nummer} verdrängt {string.Join(", ", x.Alt.Select(v => v.Nummer))}{(x.Alt.Exists(v => v.Teurer) ? "; für den Kunden wird es teurer" : "")}.")) + " Bitte bestätigen oder die Position abwählen.");
        }
        var ergebnisse = await vereinbarung.AnlegenAsync([.. wuensche.Select(w => w.Wunsch)], ct);
        return ergebnisse.Any(r => r.Befund == Vereinbarungsbefund.KeinRecht) ? Endpunktschutz.KeineBerechtigung(dienste, PreiseRechte.VereinbarungAendern, "Zum Festschreiben fehlt das Recht, Preisvereinbarungen anzulegen.")
            : ergebnisse.Where(r => r.Befund == Vereinbarungsbefund.Ungueltig).ToList() is { Count: > 0 } falsch ? Antworten.Ungueltig(Was, "positionen", string.Join(" ", falsch.SelectMany(r => r.Fehler.Values).Distinct()))
            : Results.Ok(new VereinbarungsvorschlagAusgabe(a.Bestelldatum, e.GueltigBis, Zeilen(wuensche, ergebnisse)));
    }
}
