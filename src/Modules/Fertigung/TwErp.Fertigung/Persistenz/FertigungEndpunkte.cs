using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Druck.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Fertigungsaufträge unter <c>/api/fertigung/auftraege</c>.</summary>
internal static class FertigungEndpunkte
{
    private const string Was = FertigungsauftragEintrag.Objektart;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static void MapFertigungsauftraege(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auftraege");
        g.MapGet("", Auftragsliste.Suchen).Seitenweise<Auftragszeile>(Auftragsliste.Sortierung).Berechtigung(FertigungBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(FertigungBerechtigungen.Anlegen);
        g.MapPost("/aus-auftrag", AusAuftrag).Berechtigung(FertigungBerechtigungen.Anlegen);
        g.MapPost("/freigeben", Freigeben).Berechtigung(FertigungBerechtigungen.Freigeben);
        g.MapGet("/karten.pdf", Karten).Berechtigung(FertigungBerechtigungen.Freigeben);
        g.MapGet("/{nummer}", Lesen).Berechtigung(FertigungBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(FertigungBerechtigungen.Aendern).ZweiVerbindungen();
        g.MapPost("/{nummer}/abbrechen", Abbrechen).Berechtigung(FertigungBerechtigungen.Aendern).ZweiVerbindungen();
        g.MapPost("/{nummer}/abschliessen", Abschliessen).Berechtigung(FertigungBerechtigungen.Aendern).ZweiVerbindungen();
        g.MapPost("/{nummer}/kundenaenderung", Entscheiden).Berechtigung(FertigungBerechtigungen.Aendern).ZweiVerbindungen();
        g.MapPost("/{nummer}/index", IndexEntscheiden).Berechtigung(FertigungBerechtigungen.Aendern).ZweiVerbindungen();
        g.MapPost("/{nummer}/arbeitsplan", PlanUebernehmen).Berechtigung(FertigungBerechtigungen.Aendern).ZweiVerbindungen();
        g.MapPost("/{nummer}/karten", NeueKarten).Berechtigung(FertigungBerechtigungen.Freigeben).ZweiVerbindungen();
        g.MapPost("/{nummer}/halt", Anhalten).Berechtigung(FertigungBerechtigungen.HaltSetzen).ZweiVerbindungen();
        g.MapPost("/{nummer}/halt/aufheben", Weiter).Berechtigung(FertigungBerechtigungen.HaltSetzen).ZweiVerbindungen();
        g.MapGet("/{nummer}/meldungen", RueckmeldungEndpunkte.Meldungen).Berechtigung(FertigungBerechtigungen.Sehen);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(FertigungBerechtigungen.Sehen);
        api.MapGet("/kundenauftraege/{nummer}", Kundenauftrag).Berechtigung(FertigungBerechtigungen.Anlegen);
    }

    // ---- Auskünfte ----

    private static async Task<IResult> Lesen(string nummer, FertigungDbContext db, Ausgabedienst ausgabe, CancellationToken ct) =>
        await db.Voll.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is { } a ? Results.Ok(await ausgabe.AusgabeAsync(a, ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Aenderungen(string nummer, FertigungDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Fertigungsauftraege.AsNoTracking().Where(x => x.Nummer == nummer).Select(x => (DateTimeOffset?)x.ErstelltAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, nummer, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    /// <param name="Ohne">Braucht keinen Fertigungsauftrag; „Alle fehlenden anlegen“ lässt sie aus.</param>
    /// <param name="Rest">Was der Position noch fehlt, wie in CO05; so viel schlägt CO01 für einen weiteren vor.</param>
    /// <param name="Abweichung">So viele Stück sind mehr (über null) oder weniger eingeplant, als noch zu liefern ist.</param>
    private sealed record Positionswahl(int Abweichung, int Position, string Bezeichnung, string? Artikel, string? Index, decimal Menge, decimal Rest, string Einheit, DateOnly? Termin, bool Fertigbar, bool Ohne, IReadOnlyList<string> Fertigungsauftraege);

    /// <summary>Positionen eines bestätigten Kundenauftrags mit den Fertigungsaufträgen, die es dazu gibt.</summary>
    private static async Task<IResult> Kundenauftrag(string nummer, FertigungDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IAuftragAuskunft>() is not { } auskunft || await auskunft.LesenAsync(nummer, ct) is not { } auftrag)
        {
            return Results.Problem(title: "Auftrag nicht gefunden", detail: $"Einen bestätigten Auftrag {nummer} gibt es nicht.", statusCode: StatusCodes.Status404NotFound);
        }
        var da = await Auftragsabgleich.DeckungenAsync(db, [auftrag.Nummer], ct);
        var ohne = (await db.OhneAuftrag.AsNoTracking().Where(o => o.Auftrag == auftrag.Nummer).Select(o => o.Auftragsposition).ToListAsync(ct)).ToHashSet();
        return Results.Ok(new
        {
            auftrag.Nummer,
            auftrag.Kunde,
            Positionen = auftrag.Positionen.Where(p => !p.Storniert).Select(p =>
            {
                List<Deckung> auftraege = [.. da[(auftrag.Nummer, p.Position)]];
                var deckung = new Deckungsrechnung(p.Teilmengen.Select(Auftragsabgleich.Bedarf), auftraege);
                return new Positionswahl(auftraege.Exists(a => a.Status != Fertigungsstatus.Abgebrochen) ? deckung.Abweichung : 0, p.Position, p.Bezeichnung, p.Artikel, p.Index, p.Menge, deckung.Fehlend.Sum(f => f.Rest), p.Einheit, p.Teilmengen.Min(t => t.Termin),
                    p.Inhalt != Positionsinhalt.Handelsware && !p.Erledigt, ohne.Contains(p.Position), [.. auftraege.Where(a => a.Status != Fertigungsstatus.Abgebrochen).Select(a => a.Nummer)]);
            }),
        });
    }

    // ---- Anlegen ----

    /// <summary>Alle fehlenden Fertigungsaufträge eines Kundenauftrags; was es schon gibt, bleibt.</summary>
    private static async Task<IResult> AusAuftrag(Auftragsnummer e, FertigungDbContext db, Auftragsabgleich abgleich, CancellationToken ct)
    {
        if (Fertigungsregeln.Leer(e.Auftrag) is not { } nummer)
        {
            return Antworten.Ungueltig(Was, "auftrag", "Die Nummer des Kundenauftrags fehlt.");
        }
        IResult? konflikt = null;
        // Legt jemand im selben Augenblick an, rechnet der nächste Vergleich seinen Auftrag mit.
        for (var versuch = 0; versuch < Auftragsabgleich.Versuche; versuch++)
        {
            db.ChangeTracker.Clear();
            if (!await abgleich.AlleFehlendenAsync(nummer, ct))
            {
                return Antworten.Ungueltig(Was, "auftrag", $"Einen bestätigten Auftrag {nummer} gibt es nicht.");
            }
            var neu = db.ChangeTracker.Entries<FertigungsauftragEintrag>().Where(x => x.State == EntityState.Added).Select(x => x.Entity.Nummer).Order(StringComparer.Ordinal).ToList();
            konflikt = await abgleich.SichernAsync(nummer, Was, ct);
            if (konflikt is null)
            {
                return Results.Ok(new { Angelegt = neu });
            }
        }
        return konflikt!;
    }

    private static async Task<IResult> Anlegen(Neueingabe e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, Auftragsabgleich abgleich, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (e.Menge is not (>= 1 and <= Fertigungsregeln.MengeMax))
        {
            fehler["menge"] = $"Eine ganze Zahl von 1 bis {Fertigungsregeln.MengeMax}.";
        }
        if (e.Bemerkung?.Length > Fertigungsregeln.BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {Fertigungsregeln.BemerkungMaxLaenge} Zeichen.";
        }
        AuftragInfo? auftrag = null;
        AuftragspositionInfo? position = null;
        ArtikelInfo? artikel = null;
        if (Fertigungsregeln.Leer(e.Auftrag) is { } nummer)
        {
            auftrag = dienste.GetService<IAuftragAuskunft>() is { } auskunft ? await auskunft.LesenAsync(nummer, ct) : null;
            position = auftrag?.Positionen.FirstOrDefault(p => p.Position == e.Position && !p.Storniert && p.Inhalt != Positionsinhalt.Handelsware);
            if (position is null)
            {
                fehler[auftrag is null ? "auftrag" : "position"] = auftrag is null ? $"Einen bestätigten Auftrag {nummer} gibt es nicht." : "Diese Position lässt sich nicht fertigen.";
            }
        }
        else if (Fertigungsregeln.Leer(e.Artikel) is { } artikelnummer)
        {
            artikel = await dienste.GetRequiredService<IArtikelAuskunft>().LesenAsync([artikelnummer], ct) is [var gefunden, ..] ? gefunden : null;
            if (artikel is null || artikel.Gesperrt)
            {
                fehler["artikel"] = artikel is null ? $"Artikel {artikelnummer} gibt es nicht." : $"Artikel {artikelnummer} ist gesperrt.";
            }
            else if (artikel.Zeichnungsteil && (Fertigungsregeln.Leer(e.Index) ?? artikel.AktuellerIndex) is { } index && artikel.Indizes?.Any(i => i.Index == index) != true)
            {
                fehler["index"] = $"Index {index} gibt es an diesem Artikel nicht.";
            }
        }
        else if (Fertigungsregeln.Leer(e.Bezeichnung) is not { Length: <= Fertigungsregeln.NameMaxLaenge })
        {
            fehler["artikel"] = "Bitte einen Artikel wählen oder das Teil bezeichnen.";
        }
        if (e.Art is not { } art || !Enum.IsDefined(art) || (art == Fertigungsart.Kunde) != (auftrag is not null) && art == Fertigungsart.Kunde)
        {
            fehler["art"] = "Bitte wählen, wofür gefertigt wird. Für einen Kunden braucht es seinen Auftrag.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var a = await dienst.NeuAsync(e.Art!.Value, ct);
        if (auftrag is not null)
        {
            await dienst.AusAuftragAsync(a, auftrag, position!, ct);
            a.Endtermin = position!.Teilmengen.Min(t => t.Termin);
        }
        else if (artikel is not null)
        {
            (a.Artikel, a.ArtikelIndex, a.Zeichnungsnummer, a.Bezeichnung, a.Werkstoff) = (artikel.Nummer, artikel.Zeichnungsteil ? Fertigungsregeln.Leer(e.Index) ?? artikel.AktuellerIndex : null, artikel.Zeichnungsnummer, artikel.Bezeichnung, artikel.Werkstoff);
        }
        else
        {
            a.Bezeichnung = e.Bezeichnung!.Trim();
        }
        a.Endtermin = e.Endtermin ?? a.Endtermin;
        a.Bemerkung = Fertigungsregeln.Leer(e.Bemerkung) ?? a.Bemerkung;
        await dienst.UebernehmenAsync(a, await dienst.PlanAsync(position?.Kalkulation, position?.Kalkulationsversion, a.Artikel, a.ArtikelIndex, ct), e.Menge!.Value, ct);
        db.Fertigungsauftraege.Add(a);
        if (auftrag is null)
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? await Angelegt();
        }
        await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
        {
            await Auftragsabgleich.SperrenAsync(db, auftrag.Nummer, ct);
            if (e.Bekannt is { } bekannt && await db.Fertigungsauftraege.AsNoTracking().Where(x => x.Auftrag == auftrag.Nummer && x.Auftragsposition == position!.Position && x.Status != Fertigungsstatus.Abgebrochen && !bekannt.Contains(x.Nummer))
                .OrderBy(x => x.Nummer).Select(x => x.Nummer).FirstOrDefaultAsync(ct) is { } neu)
            {
                return Antworten.InVerwendung(Was, $"Zu dieser Position gibt es inzwischen den Fertigungsauftrag {neu}. Bitte die Positionen neu zeigen.", "nicht angelegt");
            }
            List<Deckung> daneben = [.. (await Auftragsabgleich.DeckungenAsync(db, [auftrag.Nummer], ct))[(auftrag.Nummer, position!.Position)]];
            var ohne = new Deckungsrechnung(position.Teilmengen.Select(Auftragsabgleich.Bedarf), daneben);
            if (e.Bestellt is { } bestellt && bestellt != position.Menge)
            {
                return Antworten.InVerwendung(Was, $"Der Kunde hat die Bestellung geändert: {position.Menge.ToString("0.###", De)} statt {bestellt.ToString("0.###", De)} Stück. {(ohne.Fehlend.Sum(f => f.Rest) is > 0m and var rest ? $"Es fehlen noch {rest.ToString("0.###", De)}." : "Es fehlt nichts mehr.")}", "nicht angelegt");
            }
            a.Stand = a.Stand with { Versandt = ohne.Versandt };
            var mit = new Deckungsrechnung(position.Teilmengen.Select(Auftragsabgleich.Bedarf), [.. daneben, Auftragsabgleich.Deckung(a)]);
            a.Stand = a.Stand with { Menge = a.Menge - Deckungsrechnung.Zusatz(a.Menge, ohne, mit) };
            if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
            {
                return problem;
            }
            await transaktion.CommitAsync(ct);
        }
        // Gesichert ist schon: Schließt jemand jetzt die Seite, zieht der Rest trotzdem nach.
        await abgleich.NachziehenAsync(a.Nummer, neu: true, menge: false, CancellationToken.None);
        return await Angelegt();

        async Task<IResult> Angelegt() => Results.Created($"/api/fertigung/auftraege/{a.Nummer}", await ausgabe.AusgabeAsync(a, ct));
    }

    // ---- Ändern ----

    /// <summary>Sperrt den Auftrag, prüft den gesehenen Stand, ändert und sichert. <paramref name="tun"/> liefert eine Ablehnung oder null.</summary>
    private static async Task<IResult> SchreibenAsync(string nummer, int version, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, Func<FertigungsauftragEintrag, Task<IResult?>> tun, CancellationToken ct)
    {
        if (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct) is not { } id)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        FertigungsauftragEintrag a;
        await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
        {
            a = (await db.SperrenAsync(id, ct))!;
            if (a.Version != version)
            {
                return Antworten.Konflikt(Was, a.Version);
            }
            if (await tun(a) is { } abgelehnt)
            {
                return abgelehnt;
            }
            Antworten.NaechsteVersion(db, a, version);
            a.GeaendertAm = dienst.Jetzt;
            if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
            {
                return problem;
            }
            await transaktion.CommitAsync(ct);
        }
        if (a.AbgleichOffen)
        {
            // Zuerst abgleichen: Ein Halt, der dabei entsteht, gehört schon in die Antwort. Ab hier ist gesichert, auch wenn die Verbindung abbricht.
            await dienst.ChargenAbgleichenAsync(a.Id);
            db.ChangeTracker.Clear();
            a = await db.Voll.AsNoTracking().FirstAsync(x => x.Id == id, ct);
        }
        return Results.Ok(await ausgabe.AusgabeAsync(a, ct));
    }

    /// <summary>Hält vorher fest, was schon versandt ist. Danach zieht der selbsttätige Rest derselben Position nach; die Antwort zeigt den Auftrag, wie er dann ist.</summary>
    private static async Task<IResult> MitRestAsync(string nummer, FertigungDbContext db, Ausgabedienst ausgabe, Auftragsabgleich abgleich, Func<Task<IResult>> schreiben, Func<bool>? menge, CancellationToken ct)
    {
        await abgleich.FesthaltenAsync(nummer, ct);
        var antwort = await schreiben();
        if (antwort is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK })
        {
            await abgleich.NachziehenAsync(nummer, neu: false, menge?.Invoke() == true, CancellationToken.None);
            db.ChangeTracker.Clear();
            return await Lesen(nummer, db, ausgabe, ct);
        }
        return antwort;
    }

    private static IResult Geht(string text) => Antworten.InVerwendung(Was, text, "lässt das nicht zu");

    private static string? Grund(string? text) => Fertigungsregeln.Leer(text) is { Length: <= Fertigungsregeln.GrundMaxLaenge } g ? g : null;

    private static async Task<IResult> Aendern(string nummer, Aenderungseingabe e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, Auftragsabgleich abgleich, CancellationToken ct)
    {
        // Vor der Sperre lesen, damit die Transaktion keine zweite Verbindung braucht.
        var plaetze = await dienst.ArbeitsplaetzeAsync((e.Arbeitsgaenge ?? []).Select(g => Fertigungsregeln.Leer(g.Arbeitsplatz)), ct);
        var neueMenge = false;
        return await MitRestAsync(nummer, db, ausgabe, abgleich, () => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, a =>
        {
            if (!Fertigungsregeln.Offen(a.Status))
            {
                return Task.FromResult<IResult?>(Geht($"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}."));
            }
            var (bisher, menge, stand) = (a.Fertigungsmenge, a.Menge, a.Stand);
            var fehler = Auftragsaenderung.Anwenden(a, e, plaetze, dienst.Jetzt);
            if (a.Status != Fertigungsstatus.Angelegt && Grund(e.Grund) is null)
            {
                fehler["grund"] = "Der Auftrag ist schon freigegeben. Bitte kurz angeben, warum er sich ändert.";
            }
            if (fehler.Count > 0)
            {
                return Task.FromResult<IResult?>(Antworten.Ungueltig(Was, fehler));
            }
            if (a.Auftrag is not null && !a.Selbsttaetig && a.Menge != menge)
            {
                (a.Stand, neueMenge) = (stand with { Menge = Deckungsrechnung.SollVonHand(menge, stand.Menge, a.Menge) }, true);
            }
            a.Status = Fertigungsregeln.Status(a.Status, a.Folge.Select(g => g.Status));
            // Entfällt der letzte Arbeitsgang oder kommt einer dazu, zählt das Los die guten Stück eines anderen.
            a.AbgleichOffen |= a.Fertigungslos is not null;
            if (a.Fertigungsmenge > bisher)
            {
                a.Weiterfertigen();
            }
            if (Grund(e.Grund) is { } grund)
            {
                Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, grund);
            }
            dienst.GeaendertMelden(a);
            return Task.FromResult<IResult?>(null);
        }, ct), () => neueMenge, ct);
    }

    /// <summary>Gibt frei, was geht, und legt je Auftrag eine Karte an; der Rest kommt mit Grund zurück.</summary>
    private static async Task<IResult> Freigeben(Freigabeeingabe e, FertigungDbContext db, Fertigungsdienst dienst, Auftragsabgleich abgleich, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        var wuensche = (e.Auftraege ?? []).Where(w => !string.IsNullOrWhiteSpace(w.Nummer)).DistinctBy(w => w.Nummer).ToList();
        if (wuensche.Count is 0 or > Fertigungsregeln.FreigabeMax)
        {
            return Antworten.Ungueltig("Freigabe", "auftraege", $"Zwischen 1 und {Fertigungsregeln.FreigabeMax} Aufträge auswählen.");
        }
        var nummern = wuensche.ConvertAll(w => w.Nummer!);
        await abgleich.VorFreigabeAsync(nummern, ct);
        var alle = (await db.Voll.Where(a => nummern.Contains(a.Nummer)).ToListAsync(ct)).ToDictionary(a => a.Nummer, StringComparer.Ordinal);
        var pruefung = await dienst.PruefenAsync(alle.Values, ct);
        List<string> frei = [];
        List<Freigabeablehnung> abgelehnt = [];
        foreach (var w in wuensche)
        {
            if (!alle.TryGetValue(w.Nummer!, out var a))
            {
                abgelehnt.Add(new(w.Nummer!, "Diesen Auftrag gibt es nicht."));
                continue;
            }
            var einwand = a.Status == Fertigungsstatus.Abgebrochen ? $"Der Auftrag ist abgebrochen. {a.Abbruchgrund}"
                : a.Status != Fertigungsstatus.Angelegt ? $"Der Auftrag ist schon {Fertigungsregeln.Text(a.Status)}."
                : a.Offen is { } w1 ? $"Der Kunde {Kundenaenderungsaufgabe.Text(w1)}. Bitte zuerst in CO02 entscheiden."
                : a.Version != w.Version ? $"Der Auftrag hat sich inzwischen geändert und geht jetzt über {a.Menge} Stück. Bitte neu laden."
                : a.Halte.Count > 0 ? $"Der Auftrag ist angehalten: {a.Halte[0].Grund}"
                : pruefung[a.Id].FirstOrDefault(p => p is { Sperrt: true, Text: not null })?.Text;
            if (einwand is not null)
            {
                abgelehnt.Add(new(a.Nummer, einwand));
                continue;
            }
            Antworten.NaechsteVersion(db, a, w.Version);
            (a.Status, a.FreigegebenVon, a.FreigegebenAm, a.GeaendertAm) = (Fertigungsstatus.Freigegeben, benutzer.Name, dienst.Jetzt, dienst.Jetzt);
            dienst.KartenAnlegen(a, 1);
            db.Veroeffentlichen(Fertigungsdienst.Freigegeben(a));
            frei.Add(a.Nummer);
        }
        // Geben zwei zugleich denselben frei, stößt der zweite schon an der Karte an.
        return await Antworten.SichernOderKonfliktAsync(db, Was, ct) ?? Results.Ok(new Freigabeantwort(frei, abgelehnt));
    }

    private static Task<IResult> Abbrechen(string nummer, Grundeingabe e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, Auftragsabgleich abgleich, CancellationToken ct) => MitRestAsync(nummer, db, ausgabe, abgleich, () => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, a =>
    {
        if (Grund(e.Grund) is not { } grund)
        {
            return Task.FromResult<IResult?>(Antworten.Ungueltig(Was, "grund", "Bitte kurz angeben, warum der Auftrag abgebrochen wird."));
        }
        if (!Fertigungsregeln.Offen(a.Status) || a.Arbeitsgaenge.Exists(g => g.Status == Gangstatus.Laeuft))
        {
            return Task.FromResult<IResult?>(Geht(Fertigungsregeln.Offen(a.Status) ? "Ein Arbeitsgang läuft gerade. Bitte erst unterbrechen." : $"Der Auftrag ist schon {Fertigungsregeln.Text(a.Status)}."));
        }
        dienst.Abbrechen(a, grund);
        return Task.FromResult<IResult?>(null);
    }, ct), null, ct);

    private static Task<IResult> Abschliessen(string nummer, Versionseingabe e, FertigungDbContext db, Fertigungsdienst dienst, Rueckmeldedienst meldungen, Ausgabedienst ausgabe, CancellationToken ct) => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, async a =>
    {
        if (a.Status != Fertigungsstatus.Fertig)
        {
            return Geht(Fertigungsregeln.Offen(a.Status) ? "Der letzte Arbeitsgang ist noch nicht fertig gemeldet." : $"Der Auftrag ist schon {Fertigungsregeln.Text(a.Status)}.");
        }
        if (a.Halte.Count > 0)
        {
            return Geht($"Der Auftrag ist angehalten: {string.Join(" ", a.Halte.Select(h => h.Grund))}");
        }
        if (a.Offen is { } w)
        {
            return Geht($"Der Kunde {Kundenaenderungsaufgabe.Text(w)}. Bitte zuerst darüber entscheiden.");
        }
        if (a.Folge.FirstOrDefault(g => g.Klaerung > 0) is { } g)
        {
            return Geht($"Am Arbeitsgang {g.Nummer} sind noch {g.Klaerung} Stück in Klärung.");
        }
        if (a.Arbeitsgaenge.Exists(x => x.Status == Gangstatus.Laeuft))
        {
            return Geht("Ein Arbeitsgang läuft noch.");
        }
        if (await meldungen.AbschlusssperreAsync(a, ct) is { } sperre)
        {
            return Geht(sperre);
        }
        (a.Status, a.BeendetAm, a.Wunsch) = (Fertigungsstatus.Abgeschlossen, dienst.Jetzt, null);
        Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, "Abgeschlossen");
        return null;
    }, ct);

    /// <summary>Was der Kunde jetzt will, übernehmen oder den Auftrag lassen, wie er ist.</summary>
    private static async Task<IResult> Entscheiden(string nummer, Entscheidung e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, Auftragsabgleich abgleich, IServiceProvider dienste, CancellationToken ct)
    {
        var vorher = await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => new { a.Wunsch, a.Auftrag, a.Auftragsposition }).FirstOrDefaultAsync(ct);
        var wunsch = Fertigungsjson.Lies<Kundenwunsch>(vorher?.Wunsch);
        var auftrag = wunsch?.Artikel is not null && vorher?.Auftrag is { } von && dienste.GetService<IAuftragAuskunft>() is { } auskunft ? await auskunft.LesenAsync(von, ct) : null;
        var plan = wunsch?.Artikel is not null ? await dienst.PlanAsync(wunsch.Kalkulation, wunsch.Kalkulationsversion, wunsch.Artikel, wunsch.Index, ct) : null;
        return await MitRestAsync(nummer, db, ausgabe, abgleich, () => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, async a =>
        {
            if (a.Offen is not { } w)
            {
                return Geht("Es ist keine Kundenänderung offen.");
            }
            if (e.Uebernehmen is not { } ja)
            {
                return Antworten.Ungueltig(Was, "uebernehmen", "Bitte wählen.");
            }
            var stand = a.Stand;
            stand = stand with { Menge = w.Menge ?? stand.Menge, Storno = stand.Storno || w.Storno };
            a.Stand = w.Artikel is null ? stand : stand with { Artikel = w.Artikel, Index = w.Index };
            a.Wunsch = null;
            var text = Kundenaenderungsaufgabe.Text(w);
            if (!ja)
            {
                Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Kundenänderung nicht übernommen (der Kunde {text})");
                return null;
            }
            if (a.Arbeitsgaenge.Exists(g => g.Status == Gangstatus.Laeuft))
            {
                return Geht("Ein Arbeitsgang läuft gerade. Bitte erst unterbrechen.");
            }
            if (w is { Storno: false, Menge: not 0, Artikel: not null } && NachAltem(a, e.NachAltemIndex, w.Artikel == a.Artikel ? w.Index : null, db) is { } gemischt)
            {
                return gemischt;
            }
            Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Kundenänderung übernommen (der Kunde {text})");
            if (w.Storno)
            {
                dienst.Abbrechen(a, "Der Kunde hat storniert.");
                return null;
            }
            if (w.Menge == 0)
            {
                dienst.Abbrechen(a, Auftragsabgleich.Entbehrlich(stand));
                a.Stand = stand with { Entbehrlich = true };
                return null;
            }
            if (w.Artikel is not null)
            {
                if (a.Artikel != w.Artikel && auftrag?.Positionen.FirstOrDefault(p => p.Position == a.Auftragsposition && p.Artikel == w.Artikel) is { } p)
                {
                    // Ein anderes Teil hat auch andere Bezeichnung, Zeichnung und Werkstoff; sie stehen auf der Karte.
                    await dienst.AusAuftragAsync(a, auftrag, p, ct);
                }
                a.NeuerIndex = a.Artikel == w.Artikel ? a.NeuerIndex : null;
                (a.Artikel, a.ArtikelIndex) = (w.Artikel, w.Index);
                var gaenge = a.Arbeitsgaenge.ConvertAll(g => g.Id);
                // Gilt derselbe Plan weiter, bleiben die Anpassungen der Arbeitsvorbereitung; an gemeldeten Arbeitsgängen hängen Rückmeldungen, auch zurückgenommene.
                if (plan is not null && (plan.Kalkulation, plan.Version) != (a.Kalkulation, a.Kalkulationsversion) && a.Einsaetze.Count == 0 && !await db.Rueckmeldungen.AnyAsync(r => gaenge.Contains(r.ArbeitsgangId), ct))
                {
                    await dienst.UebernehmenAsync(a, plan, w.Menge ?? a.Menge, ct);
                }
            }
            if (w.Artikel is not null)
            {
                Umgestellt(a, db, dienst);
            }
            if (w.Menge is { } menge)
            {
                a.Mengen(menge, a.Einstellteile, a.AusschussProzent);
                a.Weiterfertigen();
            }
            a.KartenUngueltig(dienst.Jetzt);
            dienst.GeaendertMelden(a);
            return null;
        }, ct), null, ct);
    }

    /// <summary>
    /// Ein Fertigungslos trägt genau einen Index. Sind Teile nach dem bisherigen dabei, bleibt der Auftrag bei ihm und endet mit ihnen; der Rest wird ein eigener Auftrag. Sonst stünden sie in der Rückverfolgung unter dem falschen Index.
    /// </summary>
    /// <param name="neu">Neuer Index; null = ein anderes Teil.</param>
    private static IResult? NachAltem(FertigungsauftragEintrag a, int? stueck, string? neu, FertigungDbContext db)
    {
        var gemeldet = a.Gemeldet;
        if (gemeldet == 0)
        {
            return null;
        }
        var (alt, ziel) = neu is null ? ($"{a.Artikel}{(a.ArtikelIndex is { } i ? $" Index {i}" : "")}", "dem neuen Teil") : ($"Index {a.ArtikelIndex ?? "–"}", $"Index {neu}");
        if (stueck is not { } n || n < 0 || n > gemeldet)
        {
            return Antworten.Ungueltig(Was, "nachAltemIndex", $"Es sind schon {gemeldet} Stück gemeldet. Wie viele davon sind nach {alt} gefertigt und bleiben so? 0, wenn alle {ziel} entsprechen.");
        }
        if (n > 0)
        {
            return Geht($"{n} Stück sind nach {alt} gefertigt, und ein Fertigungslos trägt nur einen Index. " + (a.Halte.Exists(h => h is { Modul: Sperrabgleich.Modul, Objektart: Sperrabgleich.Artikelindex })
                ? $"{alt} ist gesperrt: Bitte diesen Auftrag abbrechen und für die fehlende Menge in CO01 einen neuen anlegen."
                : $"Bitte bei {alt} bleiben, diesen Auftrag auf {n} Stück ändern und für die übrigen in CO01 einen neuen anlegen."));
        }
        Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Bestätigt: alle {gemeldet} gemeldeten Teile entsprechen {ziel}");
        return null;
    }

    /// <summary>Teil oder Index sind anders: Was gegen den alten Index stand, entfällt, und das Los zieht nach.</summary>
    private static void Umgestellt(FertigungsauftragEintrag a, FertigungDbContext db, Fertigungsdienst dienst)
    {
        foreach (var h in a.Halte.Where(h => h is { Modul: Sperrabgleich.Modul, Objektart: Sperrabgleich.Artikelindex } && h.Schluessel != $"{a.Artikel}/{a.ArtikelIndex}").ToList())
        {
            Haltdienst.Aendern(db, a, new(h.Modul, h.Objektart, h.Schluessel), null, dienst.Jetzt);
        }
        a.NeuerIndex = a.NeuerIndex == a.ArtikelIndex ? null : a.NeuerIndex;
        // Auch der neue Index kann gesperrt sein, und die Forderungen eines anderen Teils können Regenerat ausschließen.
        a.AbgleichOffen = true;
        if (Fertigungsregeln.Meldbar(a.Status))
        {
            Haltdienst.Aendern(db, a, Haltdienst.NeueKarte(a.Nummer), $"Umgestellt auf Index {a.ArtikelIndex ?? "–"}. Bitte neue Karten drucken und die alten einsammeln.", dienst.Jetzt);
        }
    }

    /// <summary>Beim alten Index bleiben oder auf den neuen umstellen. Bis neue Karten gedruckt sind, steht ein umgestellter Auftrag.</summary>
    private static async Task<IResult> IndexEntscheiden(string nummer, Indexentscheidung e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, CancellationToken ct)
    {
        var vorher = await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => new { a.Artikel, a.ArtikelIndex, a.NeuerIndex }).FirstOrDefaultAsync(ct);
        var artikel = await dienst.ArtikelAsync(vorher?.Artikel, ct);
        string? Stand(string? index) => artikel?.Indizes?.FirstOrDefault(i => i.Index == index)?.Status;
        var plan = e.Umstellen == true && vorher?.NeuerIndex is { } neu ? await dienst.PlanAsync(null, null, vorher.Artikel, neu, ct) : null;
        return await SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, async a =>
        {
            if (a.NeuerIndex is not { } index || a.NeuerIndex != vorher!.NeuerIndex)
            {
                return Geht("Über einen neuen Index ist hier nichts zu entscheiden.");
            }
            if (e.Umstellen is not { } ja)
            {
                return Antworten.Ungueltig(Was, "umstellen", "Bitte wählen.");
            }
            if (!ja)
            {
                if (Stand(a.ArtikelIndex) == "Gesperrt")
                {
                    return Geht($"Index {a.ArtikelIndex} ist gesperrt. Beibehalten geht erst, wenn er in MM02 wieder frei ist.");
                }
                a.NeuerIndex = null;
                Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Bleibt bei Index {a.ArtikelIndex} (neu ist {index})");
                return null;
            }
            if (Stand(index) != "Freigegeben")
            {
                return Geht($"Index {index} ist nicht freigegeben.");
            }
            if (a.Arbeitsgaenge.Exists(g => g.Status == Gangstatus.Laeuft))
            {
                return Geht("Ein Arbeitsgang läuft gerade. Bitte erst unterbrechen.");
            }
            if (NachAltem(a, e.NachAltemIndex, index, db) is { } gemischt)
            {
                return gemischt;
            }
            Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Umgestellt von Index {a.ArtikelIndex} auf {index}");
            // Was der Kunde bestellt hat, bleibt vermerkt: Sonst sähe der nächste Abgleich darin eine Änderung des Kunden.
            a.Stand = a.Stand;
            (a.ArtikelIndex, a.NeuerIndex) = (index, null);
            a.Zeichnungsnummer = artikel!.Zeichnungsnummer ?? a.Zeichnungsnummer;
            var gaenge = a.Arbeitsgaenge.ConvertAll(g => g.Id);
            if (plan is not null && a.Einsaetze.Count == 0 && (plan.Kalkulation, plan.Version) != (a.Kalkulation, a.Kalkulationsversion) && !await db.Rueckmeldungen.AnyAsync(r => gaenge.Contains(r.ArbeitsgangId), ct))
            {
                await dienst.UebernehmenAsync(a, plan, a.Menge, ct);
            }
            Umgestellt(a, db, dienst);
            a.KartenUngueltig(dienst.Jetzt);
            dienst.GeaendertMelden(a);
            return null;
        }, ct);
    }

    /// <summary>Arbeitsgänge eines früheren Auftrags desselben Teils; nur vor der Freigabe, danach hängen Karten und Meldungen daran.</summary>
    private static Task<IResult> PlanUebernehmen(string nummer, Planuebernahme e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, CancellationToken ct) => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, async a =>
    {
        if (a.Status != Fertigungsstatus.Angelegt)
        {
            return Geht($"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}. Einen anderen Arbeitsplan übernehmen geht nur vor der Freigabe.");
        }
        if (a.Arbeitsgaenge.Count > 0 && !e.Ersetzen)
        {
            return Geht("Es gibt schon Arbeitsgänge. Sie fallen nur weg, wenn das so gewählt ist.");
        }
        if (await dienst.ArbeitsgaengeUebernehmenAsync(a, Fertigungsregeln.Leer(e.Von), ct) is not { } vorlage)
        {
            return Antworten.Ungueltig(Was, "von", "Diesen Auftrag gibt es nicht, oder er ist für ein anderes Teil, noch nicht freigegeben oder abgebrochen.");
        }
        Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, $"Arbeitsplan übernommen aus {vorlage.Nummer}{(vorlage.ArtikelIndex == a.ArtikelIndex ? "" : $", dort Index {vorlage.ArtikelIndex ?? "–"}")}");
        dienst.GeaendertMelden(a);
        return null;
    }, ct);

    private static Task<IResult> Anhalten(string nummer, Grundeingabe e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, CancellationToken ct) => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, a =>
    {
        if (Grund(e.Grund) is not { } grund)
        {
            return Task.FromResult<IResult?>(Antworten.Ungueltig(Was, "grund", "Bitte den Grund angeben. Er steht an jedem Gerät."));
        }
        if (!Fertigungsregeln.Offen(a.Status))
        {
            return Task.FromResult<IResult?>(Geht($"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}."));
        }
        if (Haltdienst.Aendern(db, a, Haltdienst.VonHand(a.Nummer), grund, dienst.Jetzt))
        {
            dienst.GeaendertMelden(a);
        }
        return Task.FromResult<IResult?>(null);
    }, ct);

    private static Task<IResult> Weiter(string nummer, Versionseingabe e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, CancellationToken ct) => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, a =>
    {
        if (!Haltdienst.Aendern(db, a, Haltdienst.VonHand(a.Nummer), null, dienst.Jetzt))
        {
            return Task.FromResult<IResult?>(Geht("Es ist kein Halt von Hand gesetzt. Andere Halte lösen sich dort, wo sie entstanden sind."));
        }
        dienst.GeaendertMelden(a);
        return Task.FromResult<IResult?>(null);
    }, ct);

    // ---- Karten ----

    private static Task<IResult> NeueKarten(string nummer, Karteneingabe e, FertigungDbContext db, Fertigungsdienst dienst, Ausgabedienst ausgabe, CancellationToken ct) => SchreibenAsync(nummer, e.Version, db, dienst, ausgabe, a =>
    {
        var einwand = e.Behaelter is not (>= 1 and <= Fertigungsregeln.KartenMax) ? Antworten.Ungueltig(Was, "behaelter", $"Zwischen 1 und {Fertigungsregeln.KartenMax} Behälter.")
            : !Fertigungsregeln.Meldbar(a.Status) ? Geht("Karten gibt es erst mit der Freigabe und nur bis zum Abschluss.") : null;
        if (einwand is null)
        {
            dienst.KartenAnlegen(a, e.Behaelter!.Value);
        }
        return Task.FromResult(einwand);
    }, ct);

    /// <summary>Druckt die gültigen Karten der Aufträge; ändert nichts und lässt sich beliebig wiederholen.</summary>
    private static async Task<IResult> Karten(string[]? nummern, FertigungDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IKartendruck>() is not { } druck)
        {
            return Results.Problem(title: "Kein Druck eingerichtet", detail: "Das Modul Belegdruck fehlt.", statusCode: StatusCodes.Status409Conflict);
        }
        var auftraege = nummern is { Length: > 0 and <= Fertigungsregeln.FreigabeMax } ? await db.Voll.AsNoTracking().Where(a => nummern.Contains(a.Nummer)).OrderBy(a => a.Nummer).ToListAsync(ct) : [];
        List<Materialkarte> karten = [.. auftraege.SelectMany(a => a.Karten.Where(k => k.ErsetztAm is null).OrderBy(k => k.Nummer).Select(k => new Materialkarte(a.Nummer, k.Behaelter, k.Von, new Scancode(Scancode.Fertigungsauftrag, a.Nummer, k.Nummer).Text,
            a.Artikel, a.ArtikelIndex, a.Bezeichnung, a.Werkstoff, a.Masse, a.Menge, Kennzeichen(a), Betriebsuhr.Tag(k.GedrucktAm), k.Stand, k.Chargen)))];
        if (karten.Count == 0)
        {
            return Results.Problem(title: "Keine gültige Karte", detail: "Zu diesen Aufträgen gibt es keine gültige Karte. Bitte in CO02 neu drucken.", statusCode: StatusCodes.Status404NotFound);
        }
        var datei = await druck.ErzeugenAsync(karten, ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }

    /// <summary>Kundennamen nennt die Karte nur bei Beistellung: Das Material gehört ihm.</summary>
    private static List<string> Kennzeichen(FertigungsauftragEintrag a)
    {
        List<string> k = [];
        if (a.Erstmuster || a.Art == Fertigungsart.Muster)
        {
            k.Add("ERSTMUSTER");
        }
        if (a.Zeugnis is { } zeugnis)
        {
            k.Add($"ZEUGNIS {zeugnis}");
        }
        if ((Fertigungsjson.Lies<List<Kundenforderung>>(a.Forderungen) ?? []).Exists(f => f is { Art: nameof(Vorgabeart.Rezyklat), Wert: "Gesperrt" }))
        {
            k.Add("NUR NEUWARE");
        }
        if (a.Beistellung)
        {
            k.Add($"EIGENTUM KUNDE: {a.Kunde}");
        }
        return k;
    }
}

internal sealed record Versionseingabe(int Version);
