using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

internal enum Reklamationsfilter
{
    Offen,
    Ueberfaellig,
    Abgeschlossen,
    Alle,
}

internal enum Massnahmenfilter
{
    /// <summary>Zu erledigen oder auf Wirksamkeit zu prüfen.</summary>
    Offen,
    Meine,
    Ueberfaellig,
    Alle,
}

/// <summary>Reklamationen unter <c>/api/qualitaet/reklamationen</c> mit ihren Maßnahmen.</summary>
internal static class ReklamationEndpunkte
{
    private const string Was = Reklamationsdienst.Was;
    private const string Massnahme = "Maßnahme";

    /// <summary>So viele Maßnahmen braucht kein Fall; mehr passen auch nicht in den Bericht.</summary>
    private const int MassnahmenMax = 50;

    public static readonly Listensortierung<ReklamationEintrag> Sortierung = new Listensortierung<ReklamationEintrag>("-nummer", r => r.Id)
        .Mit("nummer", r => r.Nummer)
        .Mit("partnername", r => r.Partnername, r => r.Partnername == null, q => q.ThenByDescending(r => r.Nummer))
        .Mit("frist", r => r.Frist, gleichstand: q => q.ThenBy(r => r.Nummer));

    public static readonly Listensortierung<MassnahmeEintrag> Massnahmensortierung = new Listensortierung<MassnahmeEintrag>("frist", m => m.Id)
        .Mit("frist", m => m.ErledigtAm != null && m.PruefenAm != null ? m.PruefenAm.Value : m.Frist, gleichstand: q => q.ThenBy(m => m.Reklamation!.Nummer).ThenBy(m => m.Nr))
        .Mit("reklamation", m => m.Reklamation!.Nummer, gleichstand: q => q.ThenBy(m => m.Nr));

    public static void MapReklamationen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/reklamationen");
        g.MapGet("", Suchen).Seitenweise<Reklamationszeile>(Sortierung).Berechtigung(QualitaetBerechtigungen.Sehen);
        g.MapGet("/{nummer}", Lesen).Berechtigung(QualitaetBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten).PrueftSelbst(QualitaetFeldrechte.KostenSehen);
        g.MapPost("/{nummer}/abschluss", Abschliessen).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapPost("/{nummer}/oeffnen", Oeffnen).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapGet("/{nummer}/bericht.pdf", Reklamationsbericht.Vorschau).Berechtigung(QualitaetBerechtigungen.BerichtAusgeben);
        g.MapPost("/{nummer}/bericht", Reklamationsbericht.Ausgeben).Berechtigung(QualitaetBerechtigungen.BerichtAusgeben).ZweiVerbindungen();
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(QualitaetBerechtigungen.Sehen);
        g.MapPost("/{nummer}/massnahmen", MassnahmeAnlegen).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapPut("/{nummer}/massnahmen/{nr:int}", MassnahmeAendern).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapPost("/{nummer}/massnahmen/{nr:int}/erledigt", Erledigen).Berechtigung(QualitaetBerechtigungen.Sehen).PrueftSelbst(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapPost("/{nummer}/massnahmen/{nr:int}/wirksamkeit", Wirksamkeit).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        g.MapPost("/{nummer}/massnahmen/{nr:int}/entfallen", Entfallen).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
        api.MapGet("/massnahmen", Massnahmen).Seitenweise<Massnahmenzeile>(Massnahmensortierung).Berechtigung(QualitaetBerechtigungen.Sehen);
        api.MapGet("/personen", Personen).Berechtigung(QualitaetBerechtigungen.ReklamationBearbeiten);
    }

    public static Task<IResult> Zuordnen(string nummer, Zuordnung e, Reklamationsdienst dienst, CancellationToken ct) => dienst.ZuordnenAsync(nummer, e, ct);

    // ---- Lesen ----

    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Reklamationsfilter? zustand, Reklamationsrichtung? richtung, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, IBerechtigungen rechte, CancellationToken ct)
    {
        var heute = dienst.Heute;
        var alle = db.Reklamationen.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var offen = alle.Where(r => r.Status == Reklamationsstatus.Offen);
        var auswahl = nummern.Count > 0 ? alle.Where(r => nummern.Contains(r.Nummer)) : zustand switch
        {
            Reklamationsfilter.Ueberfaellig => offen.Where(r => r.Frist < heute),
            Reklamationsfilter.Abgeschlossen => alle.Where(r => r.Status == Reklamationsstatus.Abgeschlossen),
            Reklamationsfilter.Alle => alle,
            _ => offen,
        };
        var abfrage = richtung is { } x ? auswahl.Where(r => r.Richtung == x) : auswahl;
        var seite = await Gesucht(db, abfrage, anfrage.Suche, await rechte.HatAsync(QualitaetFeldrechte.PartnerSehen, ct)).SeiteAsync(auswahl, anfrage, Sortierung, q => q.Include(r => r.Befunde).Include(r => r.Massnahmen).AsSplitQuery(), ct);
        var texte = await katalog.TexteAsync(ct);
        var zahlen = new Dictionary<string, int>
        {
            [nameof(Reklamationsfilter.Offen)] = await offen.CountAsync(ct),
            [nameof(Reklamationsfilter.Ueberfaellig)] = await offen.CountAsync(r => r.Frist < heute, ct),
        };
        return Results.Ok(new Reklamationsseite([.. seite.Zeilen.Select(r =>
        {
            var b = Erster(r);
            return new Reklamationszeile(r.Nummer, r.Version, r.Richtung, r.Status, r.Partnername, b?.Artikel, b?.ArtikelIndex, b is null ? null : texte.GetValueOrDefault(b.Fehlerart, b.Fehlerart), r.Eingang, r.Frist, Ueberfaellig(r, heute),
                r.Massnahmen.Count(m => m.Status is Massnahmenstatus.Offen or Massnahmenstatus.Pruefen), r.Berechtigt, r.KostenEuro);
        })], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, zahlen));
    }

    /// <summary>Jedes Wort steht in der Reklamation, in einem ihrer Befunde oder, für den, der ihn sehen darf, beim Partner.</summary>
    public static IQueryable<ReklamationEintrag> Gesucht(QualitaetDbContext db, IQueryable<ReklamationEintrag> abfrage, string? suche, bool partner)
    {
        foreach (var wort in Suchtext.Woerter(suche))
        {
            var dabei = db.Befunde.AsNoTracking().Where(Suchfilter.MitNummern<BefundEintrag>(wort, b => b.Suche)).Select(b => b.ReklamationId);
            var eigen = partner ? Suchfilter.Passt<ReklamationEintrag>(wort, r => r.Nummer, r => r.Partnername, r => r.Partner, r => r.Auftrag, r => r.Fremdreferenz) : Suchfilter.Passt<ReklamationEintrag>(wort, r => r.Nummer);
            abfrage = abfrage.Where(eigen.Oder(r => dabei.Contains(r.Id)));
        }
        return abfrage;
    }

    public static BefundEintrag? Erster(ReklamationEintrag r) => r.Befunde.OrderBy(b => b.Nummer, StringComparer.Ordinal).FirstOrDefault();

    private static bool Ueberfaellig(ReklamationEintrag r, DateOnly heute) => r.Status == Reklamationsstatus.Offen && r.Frist < heute;

    public static Task<ReklamationEintrag?> LadenAsync(QualitaetDbContext db, string nummer, CancellationToken ct) =>
        db.Reklamationen.AsNoTracking().Include(r => r.Massnahmen).Include(r => r.Befunde).ThenInclude(b => b.Entscheide).AsSplitQuery().FirstOrDefaultAsync(r => r.Nummer == nummer, ct);

    public static async Task<IResult> Lesen(string nummer, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct)
    {
        if (await LadenAsync(db, nummer, ct) is not { } r)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        var texte = await katalog.TexteAsync(ct);
        List<Befundkurz> befunde = [];
        foreach (var b in r.Befunde.OrderBy(b => b.Nummer, StringComparer.Ordinal))
        {
            befunde.Add(new(b.Nummer, b.Status, texte.GetValueOrDefault(b.Fehlerart, b.Fehlerart), b.Menge, b.Artikel, b.ArtikelIndex, (await dienst.ArtikelAsync(b.Artikel, ct))?.Bezeichnung ?? (await dienst.AuftragAsync(b.Fertigungsauftrag, ct))?.Bezeichnung, b.Charge, b.Fertigungsauftrag, b.Beschreibung));
        }
        var heute = dienst.Heute;
        return Results.Ok(new Reklamationsausgabe(r.Nummer, r.Version, r.Richtung, r.Status, r.Partner, r.Partnername, r.Auftrag, r.Fremdreferenz, r.Eingang, r.Frist, Ueberfaellig(r, heute), r.Team, r.Ursache, r.Abschluss, r.Berechtigt, r.KostenEuro,
            r.ErstelltVon, r.AbgeschlossenAm, r.AbgeschlossenVon, r.Dokument, r.Dokumentversion, r.Berichtversion, r.BerichtAm, befunde,
            [.. r.Massnahmen.OrderBy(m => m.Nr).Select(m => new Massnahmenausgabe(m.Nr, m.Art, m.Status, m.Text, m.PersonId, m.Person, m.Frist, MassnahmeUeberfaellig(m, heute), m.ErledigtAm, m.ErledigtVon, m.PruefenAm, m.Wirksam, m.Pruefergebnis, m.GeprueftAm, m.GeprueftVon, m.PersonId is not null && m.PersonId == dienst.BenutzerId))],
            r.Status == Reklamationsstatus.Offen ? Reklamationsdienst.Hindernisse(r, berechtigt: true, r.Abschluss) : [], (await dienst.EinstellungAsync(ct)).WirksamkeitTage));
    }

    private static bool MassnahmeUeberfaellig(MassnahmeEintrag m, DateOnly heute) => m.Status switch
    {
        Massnahmenstatus.Offen => m.Frist < heute,
        Massnahmenstatus.Pruefen => m.PruefenAm < heute,
        _ => false,
    };

    private static async Task<IResult> Aenderungen(string nummer, QualitaetDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Reklamationen.AnyAsync(r => r.Nummer == nummer, ct)
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(ReklamationEintrag.Objektart, nummer), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Massnahmen([AsParameters] Listenanfrage anfrage, Massnahmenfilter? zustand, QualitaetDbContext db, Befunddienst dienst, CancellationToken ct)
    {
        var heute = dienst.Heute;
        var ich = dienst.BenutzerId;
        var alle = db.Massnahmen.AsNoTracking();
        var offen = alle.Where(m => !m.Entfallen && (m.ErledigtAm == null || (m.PruefenAm != null && m.Wirksam == null)));
        var bestand = zustand switch
        {
            Massnahmenfilter.Alle => alle,
            Massnahmenfilter.Meine => offen.Where(m => m.PersonId != null && m.PersonId == ich && m.ErledigtAm == null),
            Massnahmenfilter.Ueberfaellig => offen.Where(m => m.ErledigtAm == null ? m.Frist < heute : m.PruefenAm < heute),
            _ => offen,
        };
        // Eine Maßnahme hat keine eigene Nummer: Wer bestimmte sucht, nennt die Reklamation.
        var nummern = anfrage.NurNummern;
        var gesucht = nummern.Count > 0 ? alle.Where(m => nummern.Contains(m.Reklamation!.Nummer)) : bestand;
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            gesucht = gesucht.Where(Suchfilter.Passt<MassnahmeEintrag>(wort, m => m.Text, m => m.Person, m => m.Reklamation!.Nummer));
        }
        var seite = await gesucht.SeiteAsync(nummern.Count > 0 ? gesucht : bestand, anfrage, Massnahmensortierung, q => q.Include(m => m.Reklamation), ct);
        return Results.Ok(new Listenseite<Massnahmenzeile>([.. seite.Zeilen.Select(m => new Massnahmenzeile(m.Reklamation!.Nummer, m.Nr, m.Art, m.Status, m.Text, m.Person, m.Frist, m.PruefenAm, MassnahmeUeberfaellig(m, heute)))], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    private static async Task<IResult> Personen(IServiceProvider dienste, CancellationToken ct) => Results.Ok((await PersonenAsync(dienste, ct)).Select(p => new Personenwahl(p.Id, p.Name)));

    /// <summary>Wer Maßnahmen übernehmen kann: alle, die sie auch sehen.</summary>
    private static async Task<IReadOnlyList<Personeninfo>> PersonenAsync(IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IBenutzerverzeichnis>() is not { } verzeichnis)
        {
            return [];
        }
        var rollen = (await verzeichnis.RollenAsync(ct)).Where(r => r.Schluessel.Contains(QualitaetBerechtigungen.Sehen)).Select(r => r.Name).ToHashSet();
        return [.. (await verzeichnis.PersonenAsync(ct)).Where(p => p.Rollen.Any(rollen.Contains))];
    }

    // ---- Schreiben ----

    private static async Task<IResult> Aendern(string nummer, Reklamationseingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await db.Reklamationen.AsNoTracking().FirstOrDefaultAsync(r => r.Nummer == nummer, ct) is not { } gesehen)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        var fehler = new Dictionary<string, string>();
        var auftrag = await reklamationen.AuftragAsync(e.Auftrag, gesehen.Auftrag, fehler, ct);
        var referenz = Reklamationsdienst.Referenz(e.Fremdreferenz, fehler);
        var frist = e.Frist ?? gesehen.Frist;
        if (frist != gesehen.Frist)
        {
            reklamationen.FristPruefen(frist, fehler);
        }
        var (team, ursache, abschluss) = (Qualitaetsregeln.Leer(e.Team), Qualitaetsregeln.Leer(e.Ursache), Qualitaetsregeln.Leer(e.Abschluss));
        Laenge("team", team, Qualitaetsregeln.GrundMaxLaenge);
        Laenge("ursache", ursache, Qualitaetsregeln.BeschreibungMaxLaenge);
        Laenge("abschluss", abschluss, Qualitaetsregeln.BeschreibungMaxLaenge);
        var mitKosten = await rechte.HatAsync(QualitaetFeldrechte.KostenSehen, ct);
        if (mitKosten && e.KostenEuro is < 0m or > Qualitaetsregeln.KostenMax)
        {
            fehler["kostenEuro"] = "Ein Betrag ab 0 Euro.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        // Wer den Kunden nicht sieht, hat auch seine Nummern nicht geschickt: Sie bleiben.
        var mitPartner = await rechte.HatAsync(QualitaetFeldrechte.PartnerSehen, ct);
        return await reklamationen.SchreibenAsync(nummer, e.Version, r =>
        {
            (r.Frist, r.Team, r.Ursache, r.Abschluss) = (frist, team, ursache, abschluss);
            if (mitPartner)
            {
                (r.Auftrag, r.Fremdreferenz) = (auftrag, referenz);
            }
            if (mitKosten)
            {
                r.KostenEuro = e.KostenEuro is { } k ? Math.Round(k, 2, MidpointRounding.AwayFromZero) : null;
            }
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

        void Laenge(string feld, string? text, int max)
        {
            if (text?.Length > max)
            {
                fehler[feld] = $"Höchstens {Befunddienst.Zahl(max)} Zeichen.";
            }
        }
    }

    private static async Task<IResult> Abschliessen(string nummer, Abschlusseingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        await reklamationen.AbschliessenAsync(nummer, e, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

    private static async Task<IResult> Oeffnen(string nummer, Versionseingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        await reklamationen.SchreibenAsync(nummer, e.Version, r =>
        {
            if (r.Status == Reklamationsstatus.Offen)
            {
                return Antworten.InVerwendung(Was, "Sie lässt sich bearbeiten.", "ist schon offen");
            }
            (r.Status, r.Berechtigt, r.AbgeschlossenAm, r.AbgeschlossenVon) = (Reklamationsstatus.Offen, null, null, null);
            // Was nur mit dem Abschluss erledigt war, ist wieder zu entscheiden.
            foreach (var b in r.Befunde.Where(b => b.AbgeschlossenAm is not null))
            {
                b.AbgeschlossenAm = null;
                b.StatusNeu();
                Antworten.NaechsteVersion(db, b, b.Version);
            }
            return null;
        }, ct, auchAbgeschlossen: true) ?? await Lesen(nummer, db, dienst, katalog, ct);

    private static async Task<(Dictionary<string, string> Fehler, Personeninfo? Person)> PruefenAsync(Massnahmeneingabe e, MassnahmeEintrag? bisher, IServiceProvider dienste, Befunddienst dienst, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            fehler["art"] = "Bitte wählen, wozu die Maßnahme dient.";
        }
        if (Qualitaetsregeln.Leer(e.Text) is not { Length: <= Qualitaetsregeln.BeschreibungMaxLaenge })
        {
            fehler["text"] = $"Bitte beschreiben, höchstens {Befunddienst.Zahl(Qualitaetsregeln.BeschreibungMaxLaenge)} Zeichen.";
        }
        var bis = dienst.Heute.AddDays(Reklamationsregeln.FristMaxTage);
        if (e.Frist is not { } frist || (frist != bisher?.Frist && (frist < dienst.Heute || frist > bis)))
        {
            fehler["frist"] = $"Ein Tag von heute bis {bis:dd.MM.yyyy}.";
        }
        else if (e.PruefenAm is { } pruefen && (pruefen < frist || pruefen > frist.AddDays(Reklamationsregeln.FristMaxTage)))
        {
            fehler["pruefenAm"] = "Die Wirksamkeit zeigt sich erst nach der Frist, höchstens ein Jahr danach.";
        }
        var person = e.Person is { } id ? (await PersonenAsync(dienste, ct)).FirstOrDefault(p => p.Id == id) : null;
        if (person is null && !(bisher?.PersonId is { } alt && alt == e.Person))
        {
            fehler["person"] = "Bitte wählen, wer sie erledigt.";
        }
        return (fehler, person);
    }

    private static async Task<IResult> MassnahmeAnlegen(string nummer, Massnahmeneingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, IServiceProvider dienste, CancellationToken ct)
    {
        var (fehler, person) = await PruefenAsync(e, null, dienste, dienst, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Massnahme, fehler);
        }
        return await reklamationen.SchreibenAsync(nummer, e.Version, r =>
        {
            if (r.Massnahmen.Count >= MassnahmenMax)
            {
                return Antworten.InVerwendung(Massnahme, $"Mehr als {MassnahmenMax} gibt es je Reklamation nicht.", "passt nicht mehr dazu");
            }
            var m = new MassnahmeEintrag { ReklamationId = r.Id, Nr = r.Massnahmen.Select(x => x.Nr).DefaultIfEmpty().Max() + 1, Art = e.Art!.Value, Text = Qualitaetsregeln.Leer(e.Text)!, PersonId = person!.Id, Person = person.Name, Frist = e.Frist!.Value, PruefenAm = e.PruefenAm };
            r.Massnahmen.Add(m);
            db.Massnahmen.Add(m);
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);
    }

    private static async Task<IResult> MassnahmeAendern(string nummer, int nr, Massnahmeneingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, IServiceProvider dienste, CancellationToken ct)
    {
        var bisher = await db.Massnahmen.AsNoTracking().FirstOrDefaultAsync(m => m.Reklamation!.Nummer == nummer && m.Nr == nr, ct);
        var (fehler, person) = await PruefenAsync(e, bisher, dienste, dienst, ct);
        return fehler.Count > 0 ? Antworten.Ungueltig(Massnahme, fehler) : await MassnahmeAsync(nummer, nr, e.Version, reklamationen, m =>
        {
            if (m.Status != Massnahmenstatus.Offen)
            {
                return NichtOffen(m);
            }
            (m.Art, m.Text, m.Frist, m.PruefenAm) = (e.Art!.Value, Qualitaetsregeln.Leer(e.Text)!, e.Frist!.Value, e.PruefenAm);
            if (person is not null)
            {
                (m.PersonId, m.Person) = (person.Id, person.Name);
            }
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);
    }

    /// <summary>Erledigt meldet, wer verantwortlich ist, oder wer die Reklamation führt.</summary>
    private static async Task<IResult> Erledigen(string nummer, int nr, Versionseingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, IBerechtigungen rechte, CancellationToken ct)
    {
        var alle = await rechte.HatAsync(QualitaetBerechtigungen.ReklamationBearbeiten, ct);
        return await MassnahmeAsync(nummer, nr, e.Version, reklamationen, m =>
        {
            if (!alle && (m.PersonId is null || m.PersonId != dienst.BenutzerId))
            {
                return Results.Problem(title: "Nicht Ihre Maßnahme", detail: $"Erledigt meldet sie {m.Person} oder wer die Reklamation bearbeitet.", statusCode: StatusCodes.Status403Forbidden);
            }
            if (m.Status != Massnahmenstatus.Offen)
            {
                return NichtOffen(m);
            }
            (m.ErledigtAm, m.ErledigtVon) = (dienst.Jetzt, dienst.Benutzer);
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);
    }

    private static async Task<IResult> Wirksamkeit(string nummer, int nr, Wirksamkeitseingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct)
    {
        var ergebnis = Qualitaetsregeln.Leer(e.Ergebnis);
        if (e.Wirksam is not { } wirksam)
        {
            return Antworten.Ungueltig(Massnahme, "wirksam", "Bitte wählen, ob sie gewirkt hat.");
        }
        if (ergebnis is null or { Length: > Qualitaetsregeln.BeschreibungMaxLaenge })
        {
            return Antworten.Ungueltig(Massnahme, "ergebnis", "Bitte kurz schreiben, woran Sie das sehen.");
        }
        return await MassnahmeAsync(nummer, nr, e.Version, reklamationen, m =>
        {
            if (m.Status != Massnahmenstatus.Pruefen)
            {
                return Antworten.InVerwendung(Massnahme, m.Status == Massnahmenstatus.Offen ? "Sie ist noch nicht erledigt." : "Ihre Wirksamkeit ist nicht zu prüfen.", "lässt sich nicht beurteilen");
            }
            (m.Wirksam, m.Pruefergebnis, m.GeprueftAm, m.GeprueftVon) = (wirksam, ergebnis, dienst.Jetzt, dienst.Benutzer);
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);
    }

    private static async Task<IResult> Entfallen(string nummer, int nr, Versionseingabe e, QualitaetDbContext db, Reklamationsdienst reklamationen, Befunddienst dienst, Katalogdienst katalog, CancellationToken ct) =>
        await MassnahmeAsync(nummer, nr, e.Version, reklamationen, m =>
        {
            if (m.Status != Massnahmenstatus.Offen)
            {
                return NichtOffen(m);
            }
            m.Entfallen = true;
            return null;
        }, ct) ?? await Lesen(nummer, db, dienst, katalog, ct);

    private static IResult NichtOffen(MassnahmeEintrag m) => Antworten.InVerwendung(Massnahme, m.Status == Massnahmenstatus.Entfallen ? "Sie ist entfallen." : "Sie ist schon erledigt.", "ist nicht mehr offen");

    private static Task<IResult?> MassnahmeAsync(string nummer, int nr, int version, Reklamationsdienst reklamationen, Func<MassnahmeEintrag, IResult?> tun, CancellationToken ct) =>
        reklamationen.SchreibenAsync(nummer, version, r => r.Massnahmen.Find(m => m.Nr == nr) is { } m ? tun(m) : Antworten.NichtGefunden(Massnahme, $"{nummer}/{nr}"), ct);
}
