using System.Linq.Expressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Schalter über der Liste der Befunde.</summary>
internal enum Befundfilter
{
    /// <summary>Es ist noch etwas zu entscheiden oder freizugeben.</summary>
    Offen,

    /// <summary>Wartet auf eine Sonderfreigabe.</summary>
    Beantragt,

    /// <summary>Hält einen Auftrag an oder sperrt eine Charge.</summary>
    Gesperrt,
    Alle,
}

/// <summary>Befunde unter <c>/api/qualitaet/befunde</c>.</summary>
internal static class BefundEndpunkte
{
    private const string Was = Befunddienst.Was;

    public static readonly Listensortierung<BefundEintrag> Sortierung = new Listensortierung<BefundEintrag>("-nummer", b => b.Id)
        .Mit("nummer", b => b.Nummer)
        .Mit("gemeldetAm", b => b.GemeldetAm, gleichstand: q => q.ThenByDescending(b => b.Nummer))
        .Mit("artikel", b => b.Artikel, b => b.Artikel == null, q => q.ThenByDescending(b => b.Nummer))
        .Mit("menge", b => b.Menge, b => b.Menge == null, q => q.ThenByDescending(b => b.Nummer));

    private static readonly Expression<Func<BefundEintrag, bool>> Offen = b => b.Status == Befundstatus.Offen || b.Status == Befundstatus.Beantragt;

    public static void MapBefunde(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/befunde");
        g.MapGet("", Suchen).Seitenweise<Befundzeile>(Sortierung).Berechtigung(QualitaetBerechtigungen.Sehen);
        g.MapPost("", Melden).Berechtigung(QualitaetBerechtigungen.Melden).PrueftSelbst(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapGet("/{nummer}", Lesen).Berechtigung(QualitaetBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(QualitaetBerechtigungen.Entscheiden);
        g.MapPost("/{nummer}/entscheide", Entscheiden).Berechtigung(QualitaetBerechtigungen.Entscheiden).PrueftSelbst(QualitaetBerechtigungen.SonderfreigabeErteilen);
        g.MapPost("/{nummer}/entscheide/{id:guid}/buchen", Buchen).Berechtigung(QualitaetBerechtigungen.Entscheiden);
        g.MapPost("/{nummer}/entscheide/{id:guid}/freigabe", Freigeben).Berechtigung(QualitaetBerechtigungen.SonderfreigabeErteilen);
        g.MapPut("/{nummer}/sperre", Sperren).Berechtigung(QualitaetBerechtigungen.Entscheiden);
        g.MapPost("/{nummer}/sperrmenge", Sperrmenge).Berechtigung(QualitaetBerechtigungen.Entscheiden);
        g.MapPost("/{nummer}/reklamation", ReklamationEndpunkte.Zuordnen).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapGet("/{nummer}/sperrkarte.pdf", Sperrkarte).Berechtigung(QualitaetBerechtigungen.Sehen);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(QualitaetBerechtigungen.Sehen);
        api.MapGet("/fertigungsauftraege/{nummer}", Auftrag).Berechtigung(QualitaetBerechtigungen.Melden);
        api.MapGet("/fehlerwahl", Fehlerwahl).Berechtigung(QualitaetBerechtigungen.Melden);
    }

    // ---- Lesen ----

    /// <param name="zustand">Ohne Angabe alles, wo noch etwas zu tun ist.</param>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Befundfilter? zustand, Befundherkunft? herkunft, string? fehlerart, string? fertigungsauftrag, QualitaetDbContext db, Katalogdienst katalog, CancellationToken ct)
    {
        var alle = db.Befunde.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var bestand = zustand == Befundfilter.Alle ? alle : alle.Where(Offen);
        var auswahl = nummern.Count > 0 ? alle.Where(b => nummern.Contains(b.Nummer)) : zustand switch
        {
            Befundfilter.Beantragt => alle.Where(b => b.Status == Befundstatus.Beantragt),
            Befundfilter.Gesperrt => alle.Where(b => b.AuftragGesperrt || b.ChargeGesperrt),
            _ => bestand,
        };
        var abfrage = herkunft is { } h ? auswahl.Where(b => b.Herkunft == h) : auswahl;
        abfrage = Qualitaetsregeln.Leer(fehlerart) is { } f ? abfrage.Where(b => b.Fehlerart == f) : abfrage;
        abfrage = Qualitaetsregeln.Leer(fertigungsauftrag) is { } a ? abfrage.Where(b => b.Fertigungsauftrag == a) : abfrage;
        Task<Listenseite<BefundEintrag>> SeiteAsync(IQueryable<BefundEintrag> gesucht) => gesucht.SeiteAsync(auswahl, anfrage, Sortierung, q => q.Include(b => b.Entscheide).Include(b => b.Reklamation), ct);
        var seite = await SeiteAsync(Gesucht(abfrage, anfrage.Suche));
        var aehnlich = seite.Treffer == 0 && Aehnlichsuche.Moeglich(anfrage.Suche) && !await Gesucht(alle, anfrage.Suche).AnyAsync(ct);
        if (aehnlich)
        {
            seite = await Aehnlichsuche.MitSchwelleAsync(db, () => SeiteAsync(Gesucht(abfrage, anfrage.Suche, aehnlich: true)), ct);
        }
        var texte = await katalog.TexteAsync(ct);
        var zahlen = new Dictionary<string, int>
        {
            [nameof(Befundfilter.Offen)] = await alle.CountAsync(Offen, ct),
            [nameof(Befundfilter.Beantragt)] = await alle.CountAsync(b => b.Status == Befundstatus.Beantragt, ct),
            [nameof(Befundfilter.Gesperrt)] = await alle.CountAsync(b => b.AuftragGesperrt || b.ChargeGesperrt, ct),
        };
        return Results.Ok(new Befundseite([.. seite.Zeilen.Select(b => new Befundzeile(b.Nummer, b.Version, b.Herkunft, b.Status, texte.GetValueOrDefault(b.Fehlerart, b.Fehlerart), b.Menge, b.OffeneMenge, b.Fertigungsauftrag, b.Arbeitsgangnummer, b.Arbeitsplatz, b.Artikel, b.ArtikelIndex, b.Charge, b.AuftragGesperrt || b.ChargeGesperrt, b.Reklamation?.Nummer, b.GemeldetAm))],
            seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, aehnlich && seite.Treffer > 0, zahlen));
    }

    /// <summary>Alle Wörter als Bedingungen an derselben Zeile: So beginnt der Plan beim seltensten Wort.</summary>
    public static IQueryable<BefundEintrag> Gesucht(IQueryable<BefundEintrag> abfrage, string? suche, bool aehnlich = false)
    {
        Expression<Func<BefundEintrag, string>> spalte = b => b.Suche;
        return Suchtext.Woerter(suche).Aggregate(abfrage, (q, wort) => q.Where(aehnlich ? Aehnlichsuche.InSpalte(wort, spalte) : Suchfilter.MitNummern(wort, spalte)));
    }

    private static async Task<IResult> Lesen(string nummer, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        await AusgabeAsync(nummer, null, db, dienst, katalog, ct) is { } b ? Results.Ok(b) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<Befundausgabe?> AusgabeAsync(string nummer, string? hinweis, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct)
    {
        if (await db.Befunde.AsNoTracking().Include(x => x.Entscheide).Include(x => x.Reklamation).FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } b)
        {
            return null;
        }
        var gruende = await katalog.GruendeAsync(ct);
        var texte = gruende.ToDictionary(g => g.Schluessel, g => g.Bezeichnung, StringComparer.Ordinal);
        string? Name(string? grund) => grund is null ? null : texte.GetValueOrDefault(grund, grund);
        var auftrag = await dienst.AuftragAsync(b.Fertigungsauftrag, ct);
        var allein = (await dienst.EinstellungAsync(ct)).AlleinFreigeben;
        var bezeichnung = auftrag?.Bezeichnung ?? (await dienst.ArtikelAsync(b.Artikel, ct))?.Bezeichnung;
        return new(b.Nummer, b.Version, b.Herkunft, b.Status, b.Fehlerart, Name(b.Fehlerart)!, b.Menge, b.OffeneMenge, b.Verursacher, b.Beschreibung, b.Fertigungsauftrag, b.Arbeitsgangnummer, b.Arbeitsplatz, b.Artikel, b.ArtikelIndex, bezeichnung, b.Charge, b.Reklamation?.Nummer,
            b.AuftragGesperrt, b.ChargeGesperrt, b.GemeldetAm, b.GemeldetVon,
            [.. b.Entscheide.OrderBy(x => x.Nr).Select(x => new Entscheidausgabe(x.Id, x.Nr, x.Art, x.Stand, x.Menge, Name(x.Grund), x.Auflage, x.OhneBuchung, x.BeantragtVon, x.BeantragtAm, x.EntschiedenVon, x.EntschiedenAm, x.Allein, x.Bemerkung, x.Stand == Entscheidstand.Beantragt && (allein || x.BeantragtVon != dienst.Benutzer)))],
            [.. gruende.Where(g => !g.Gesperrt && Fehlerkatalog.IstFehler(g.Art)).Select(g => new Grundwahl(g.Schluessel, g.Art, g.Bezeichnung))],
            b.Menge is null && b.Status == Befundstatus.Offen ? Gaenge(auftrag) : [], allein)
        {
            Hinweis = hinweis,
        };
    }

    private static IReadOnlyList<Gangwahl> Gaenge(FertigungsauftragInfo? auftrag) => auftrag is null or { Status: Fertigungsstatus.Abgeschlossen or Fertigungsstatus.Abgebrochen } ? []
        : [.. auftrag.Arbeitsgaenge.Where(g => g.Mengen.Gut > 0).Select(g => new Gangwahl(g.Id, g.Nummer, g.Bezeichnung, g.Mengen.Gut))];

    private static async Task<IResult> Auftrag(string nummer, Befunddienst dienst, CancellationToken ct) => await dienst.AuftragAsync(nummer, ct) is { } a
        ? Results.Ok(new Auftragsvorschlag(a.Nummer, a.Artikel, a.Index, a.Bezeichnung, Gaenge(a))) : Antworten.NichtGefunden("Fertigungsauftrag", nummer);

    /// <summary>Zum Antippen nur, was auch aus der Rückmeldung einen Befund ergäbe: Ein Einrichtteil meldet niemand eigens.</summary>
    private static async Task<IResult> Fehlerwahl(Katalogdienst katalog, CancellationToken ct) =>
        Results.Ok((await katalog.GruendeAsync(ct)).Where(g => !g.Gesperrt && Fehlerkatalog.IstFehler(g.Art) && (g.MitBefund || g.Art == Grundart.Klaerung)).Select(g => new Grundwahl(g.Schluessel, g.Art, g.Bezeichnung)));

    private static async Task<IResult> Aenderungen(string nummer, QualitaetDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Befunde.AsNoTracking().Where(b => b.Nummer == nummer).Select(b => (DateTimeOffset?)b.GemeldetAm).FirstOrDefaultAsync(ct) is not null
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(BefundEintrag.Objektart, nummer), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    // ---- Schreiben ----

    private static async Task<IResult> Melden(Meldeeingabe e, QualitaetDbContext db, Befunddienst dienst, Reklamationsdienst reklamationen, Katalogdienst katalog, IBerechtigungen rechte, CancellationToken ct)
    {
        if (e.Richtung is { } richtung)
        {
            return !Enum.IsDefined(richtung) ? Antworten.Ungueltig(Was, "richtung", "Bitte wählen, wer beanstandet.")
                : !await rechte.HatAsync(QualitaetBerechtigungen.ReklamationBearbeiten, ct) ? Results.Problem(title: "Keine Berechtigung", detail: "Reklamationen erfasst, wer sie bearbeiten darf.", statusCode: StatusCodes.Status403Forbidden)
                : await reklamationen.AnlegenAsync(e, richtung, ct);
        }
        var (fehler, nummer) = (new Dictionary<string, string>(), await dienst.SchonGemeldetAsync(e.Schluessel, ct));
        string? hinweis = null;
        if (nummer is null)
        {
            (fehler, var daten) = await dienst.PruefenAsync(new(e.Schluessel, Befundherkunft.Intern, e.Fehlerart ?? "")
            {
                Menge = e.Menge,
                Beschreibung = e.Beschreibung,
                Fertigungsauftrag = e.Fertigungsauftrag,
                Arbeitsgang = e.Arbeitsgang,
                Artikel = e.Artikel,
                Index = e.Index,
                Charge = e.Charge,
            }, ct);
            if (daten is null)
            {
                return Antworten.Ungueltig(Was, fehler);
            }
            nummer = (await dienst.HinzufuegenAsync(daten, ct)).Nummer;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
            {
                db.ChangeTracker.Clear();
                nummer = await dienst.SchonGemeldetAsync(e.Schluessel, ct) ?? throw new InvalidOperationException("Der Befund ließ sich nicht anlegen.", ex);
            }
        }
        // Auch beim zweiten Senden: Vielleicht brach das erste genau davor ab.
        hinweis = await dienst.InKlaerungAsync(nummer, e.Menge, ct);
        return Results.Created($"/api/qualitaet/befunde/{nummer}", new { nummer, hinweis });
    }

    private static async Task<IResult> Aendern(string nummer, Befundeingabe e, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct)
    {
        if (await db.Befunde.AsNoTracking().FirstOrDefaultAsync(b => b.Nummer == nummer, ct) is not { } gesehen)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        var fehler = new Dictionary<string, string>();
        var (beschreibung, artikel, index, charge, fehlerart) = (Qualitaetsregeln.Leer(e.Beschreibung), Qualitaetsregeln.Leer(e.Artikel), Qualitaetsregeln.Leer(e.Index), Qualitaetsregeln.Leer(e.Charge), Qualitaetsregeln.Leer(e.Fehlerart) ?? gesehen.Fehlerart);
        if (beschreibung?.Length > Qualitaetsregeln.BeschreibungMaxLaenge)
        {
            fehler["beschreibung"] = $"Höchstens {Befunddienst.Zahl(Qualitaetsregeln.BeschreibungMaxLaenge)} Zeichen.";
        }
        if (e.Verursacher is not { } verursacher || !Enum.IsDefined(verursacher))
        {
            verursacher = gesehen.Verursacher;
        }
        if (fehlerart != gesehen.Fehlerart)
        {
            if (gesehen.Herkunft == Befundherkunft.Rueckmeldung)
            {
                fehler["fehlerart"] = "Der Grund kommt aus der Rückmeldung. Berichtigen lässt er sich dort (CO02, Meldung korrigieren).";
            }
            else if (!(await katalog.GruendeAsync(ct)).Any(g => g.Schluessel == fehlerart && !g.Gesperrt && Fehlerkatalog.IstFehler(g.Art)))
            {
                fehler["fehlerart"] = "Bitte wählen, was nicht in Ordnung ist.";
            }
        }
        if ((artikel, index) != (gesehen.Artikel, gesehen.ArtikelIndex))
        {
            foreach (var (feld, text) in gesehen.Fertigungsauftrag is null ? await dienst.TeilPruefenAsync(artikel, index, ct) : new() { ["artikel"] = "Das Teil kommt aus dem Fertigungsauftrag." })
            {
                fehler[feld] = text;
            }
        }
        if (charge != gesehen.Charge && (gesehen.ChargeGesperrt ? "Die Charge ist wegen dieses Befunds gesperrt. Zuerst freigeben." : await dienst.ChargeFehltAsync(charge, ct)) is { } meldung)
        {
            fehler["charge"] = meldung;
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        return await dienst.SchreibenAsync(nummer, e.Version, b =>
        {
            (b.Fehlerart, b.Beschreibung, b.Verursacher, b.Artikel, b.ArtikelIndex, b.Charge) = (fehlerart, beschreibung, verursacher, artikel, index, charge);
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);
    }

    private static async Task<IResult> Entscheiden(string nummer, Entscheideingabe e, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, IBerechtigungen rechte, CancellationToken ct) =>
        await dienst.EntscheidenAsync(nummer, e, await rechte.HatAsync(QualitaetBerechtigungen.SonderfreigabeErteilen, ct), ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

    /// <summary>Ein Entscheid, dessen Buchung ein Ausfall unterbrochen hat.</summary>
    private static async Task<IResult> Buchen(string nummer, Guid id, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        !await db.Befunde.AnyAsync(b => b.Nummer == nummer, ct) ? Antworten.NichtGefunden(Was, nummer) : await dienst.BuchenAsync(nummer, id, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

    private static async Task<IResult> Freigeben(string nummer, Guid id, Freigabeeingabe e, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        await dienst.FreigebenAsync(nummer, id, e, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

    private static async Task<IResult> Sperren(string nummer, Sperreingabe e, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        await dienst.SperrenAsync(nummer, e, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

    private static async Task<IResult> Sperrmenge(string nummer, Sperrmengeneingabe e, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct)
    {
        var (problem, hinweis) = await dienst.SperrmengeAsync(nummer, e, ct);
        return problem ?? Results.Ok(await AusgabeAsync(nummer, hinweis, db, dienst, katalog, ct));
    }

    /// <summary>Karte für die Kiste mit den Stück, über die noch niemand entschieden hat.</summary>
    private static async Task<IResult> Sperrkarte(string nummer, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, IServiceProvider dienste, CancellationToken ct)
    {
        if (await AusgabeAsync(nummer, null, db, dienst, katalog, ct) is not { } b)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (b.Status is not (Befundstatus.Offen or Befundstatus.Beantragt))
        {
            return Antworten.InVerwendung(Was, "Es ist nichts mehr gesperrt.", "braucht keine Sperrkarte");
        }
        if (dienste.GetService<IAufkleberdruck>() is not { } druck)
        {
            return Antworten.InVerwendung(Was, "Der Belegdruck ist nicht installiert.", "gibt es nicht als PDF");
        }
        var stueck = b.Offen > 0 ? $"{Befunddienst.Zahl(b.Offen)} Stück. " : "";
        var datei = await druck.SperrkarteAsync(new($"Befund {b.Nummer}", b.Nummer, b.Artikel, b.Index, b.Bezeichnung, $"{stueck}{b.Fehler}{(b.Fertigungsauftrag is null ? "" : $". Fertigungsauftrag {b.Fertigungsauftrag}")}", Betriebsuhr.Tag(b.GemeldetAm), dienst.Heute), ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }
}
