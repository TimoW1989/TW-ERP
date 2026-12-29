using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;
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
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Kopf mit den Vorgaben für alle Positionen. <paramref name="Partner"/>: Nummer aus dem Partnerstamm, dann gilt dessen Kurzname; leer = Freitext.</summary>
public sealed record Anfragekopf(
    string? Kunde, string? Partner = null, string? Kundenreferenz = null, DateOnly? Eingang = null, DateOnly? Angebotsfrist = null, DateOnly? Wunschtermin = null, Guid? VertriebId = null, Guid? KalkulatorId = null,
    string? Bemerkung = null, IReadOnlyList<int>? Staffelmengen = null, int? Hauptmenge = null, int? Preiseinheit = null, Schemabezug? Kalkulationsschema = null,
    string? Ansprechpartner = null);

/// <summary>Neue Anfrage, auf Wunsch gleich mit der Teileliste (alles oder nichts) und den Zeichnungen dazu.</summary>
public sealed record Anfrageanlage(Anfragekopf? Kopf, IReadOnlyList<Positionszeile>? Zeilen = null, IReadOnlyList<Zeilendatei>? Dateien = null);

/// <summary>Datei im Eingang, die zum Teil einer Zeile gehört.</summary>
/// <param name="Zeile">Stelle (ab 0) in den Zeilen des Auftrags.</param>
/// <param name="Dateiname">Nur für Meldungen.</param>
public sealed record Zeilendatei(Guid Eingang, int Zeile, string? Dateiname = null);

public sealed record Anfrageaenderung(int Version, Anfragekopf? Kopf);

/// <summary>Eingefügter Text; <paramref name="Zuordnung"/> und <paramref name="MitKopf"/> korrigieren, was falsch erkannt ist.</summary>
public sealed record Einleseauftrag(string? Text, IReadOnlyList<Anfragespalte>? Zuordnung = null, bool? MitKopf = null);

/// <param name="Anfrage">Vorhandene Anfrage, sonst null (noch nicht gesichert).</param>
public sealed record Pruefauftrag(Guid? Anfrage, string? Kunde, IReadOnlyList<Positionszeile>? Zeilen, string? Partner = null);

public sealed record Zeilenauftrag(IReadOnlyList<Positionszeile>? Zeilen, IReadOnlyList<Zeilendatei>? Dateien = null);

/// <summary>Angaben einer Position; <paramref name="Eigen"/> null oder leer = es gelten die Vorgaben der Anfrage.</summary>
/// <param name="Beigestellt">Material vom Kunden; null = bleibt.</param>
/// <param name="Index">Neuer Zeichnungsindex; null = bleibt. „Index offen“ ersetzt nur „Index nachreichen“.</param>
/// <param name="Zeichnungsnummer">Berichtigte Zeichnungsnummer, solange nicht kalkuliert ist; null = bleibt. Sie ändert sich auch am Vorartikel.</param>
public sealed record Positionsaenderung(
    int Version, string? Bezeichnung, string? Werkstoff, string? Oberflaeche, decimal? GewichtKg, string? KundenSachnummer, string? Bemerkung, Vorgabeangabe? Eigen, DateOnly? Wunschtermin, int? LieferzeitAt,
    bool? Beigestellt = null, string? Index = null, string? Zeichnungsnummer = null);

public enum Positionsaktion
{
    /// <summary>Selbst übernehmen, auch von einem anderen.</summary>
    Uebernehmen,
    Zuweisen,
    Rueckfrage,
    Antwort,

    /// <summary>Antwort zur Kenntnis genommen.</summary>
    Gesehen,
    NichtMachbar,
    Kalkuliert,

    /// <summary>„Nicht machbar“ oder „kalkuliert“ zurücknehmen.</summary>
    Oeffnen,

    /// <summary>Vorhandene Kalkulation desselben Teils verwenden.</summary>
    KalkulationVerwenden,
    Entfernen,
}

public sealed record Positionsversion(Guid Id, int Version);

public sealed record Aktionsauftrag(Positionsaktion Aktion, IReadOnlyList<Positionsversion>? Positionen, Guid? Person = null, string? Grund = null, string? Text = null, int? Kalkulation = null);

public sealed record Indexauftrag(string? Index);

/// <summary>Zeichnung zu einem Teil ohne Zeichnung; ein leerer Index wird als Rückfrage angelegt.</summary>
public sealed record Zeichnungsauftrag(string? Zeichnungsnummer, string? Index = null);

/// <summary>Was beim Entfernen am Stamm geschieht; geprüft wird beim Entfernen noch einmal.</summary>
/// <param name="Text">Klartext: „Der Vorartikel 5000… wird mit entfernt.“ oder warum er bleibt.</param>
public sealed record Entfernungsfolge(int Position, string Artikel, bool Entfaellt, string Text);

public sealed record Abschlussauftrag(int Version, Anfragestatus Status, string? Grund = null, string? Text = null);

/// <param name="Vertrieb">Darf Anfragen pflegen; <paramref name="Kalkulation"/>: darf kalkulieren.</param>
public sealed record Zustaendiger(Guid Id, string Name, bool Vertrieb, bool Kalkulation);

/// <summary>Auswahllisten und Vorbelegung einer neuen Anfrage: Mengen, Preiseinheit und Schema der letzten Anfrage dieses Kunden.</summary>
/// <param name="Aus">Nummer dieser Anfrage oder null.</param>
public sealed record Anfragevorgaben(Vorgabeangabe Vorgabe, int? Aus, IReadOnlyList<int> Preiseinheiten, IReadOnlyList<Grund> Rueckfragegruende, IReadOnlyList<Grund> Ablehnungsgruende, IReadOnlyList<Grund> Abschlussgruende,
    IReadOnlyList<string> Verfahren);

/// <summary>Anfragemappe unter <c>/api/kalkulation/anfragen</c> (KA21–KA23). Jede Änderung antwortet mit der ganzen Mappe.</summary>
internal static class AnfrageEndpunkte
{
    private const string Was = "Die Anfrage";

    public static void MapAnfragen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/anfragen");
        g.MapGet("", Liste).Seitenweise<AnfrageUebersicht>(Sortierung).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/{nummer:int}", Lesen).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/{nummer:int}/staffel", Staffel).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/{nummer:int}/staffel.csv", StaffelCsv).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/vorgaben", Vorgaben).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/gleiche-referenz", GleicheReferenz).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/zustaendige", Zustaendige).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);
        g.MapGet("/{id:guid}/positionen/{position:guid}/aenderungen", Positionsaenderungen).Berechtigung(KalkulationBerechtigungen.AnfrageSehen);

        g.MapPost("/einlesen", (Einleseauftrag e) => Results.Ok(Tabelleneinlesen.Lesen(e.Text, e.Zuordnung, e.MitKopf))).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        g.MapAnfragetext();
        g.MapPost("/pruefen", Pruefen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        // Vorartikel und Nummernkreise brauchen eine zweite Verbindung; der Dienst des Moduls Material begrenzt sie selbst.
        g.MapPost("", Anlegen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern).ZweiVerbindungen(eigeneGrenze: true);
        g.MapPost("/{id:guid}/positionen", Uebernehmen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern).ZweiVerbindungen(eigeneGrenze: true);
        g.MapPut("/{id:guid}", Aendern).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        g.MapDelete("/{id:guid}", Loeschen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        // Ein neuer Index entsteht am Artikel, über dieselbe zweite Verbindung wie beim Erfassen.
        g.MapPut("/{id:guid}/positionen/{position:guid}", PositionAendern).Berechtigung(KalkulationBerechtigungen.AnfrageAendern).ZweiVerbindungen(eigeneGrenze: true);
        g.MapPost("/{id:guid}/positionen/{position:guid}/index", IndexNachreichen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        g.MapPost("/{id:guid}/positionen/{position:guid}/zeichnung", ZeichnungNachreichen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        // Stand und Übernehmen gehören der Kalkulation, Zuweisen, Antworten und Entfernen dem Vertrieb.
        g.MapPost("/{id:guid}/positionen/aktion", Aktion).Berechtigung(KalkulationBerechtigungen.AnfrageSehen).PrueftSelbst(KalkulationBerechtigungen.AnfrageAendern).PrueftSelbst(KalkulationBerechtigungen.Aendern).ZweiVerbindungen(eigeneGrenze: true);
        g.MapPost("/{id:guid}/positionen/entfernen/vorschau", EntfernenVorschau).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);
        g.MapSammelaenderung();
        g.MapNachkalkulation();
        g.MapPost("/{id:guid}/abschluss", Abschliessen).Berechtigung(KalkulationBerechtigungen.AnfrageAendern);

        api.MapGet("/bekannt", Bekannt).Berechtigung(KalkulationBerechtigungen.Sehen);
    }

    // ---------- Lesen ----------

    private static readonly Listensortierung<AnfrageEintrag> Sortierung = new Listensortierung<AnfrageEintrag>("-nummer", a => a.Id)
        .Mit("nummer", a => a.Nummer)
        .Mit("kunde", a => a.Kunde)
        .Mit("eingang", a => a.Eingang)
        .Mit("angebotsfrist", a => a.Angebotsfrist, a => a.Angebotsfrist == null)
        .Mit("geaendertAm", a => a.GeaendertAm);

    /// <summary>Anfragen seitenweise; ohne Wunsch die mit der nächsten Frist zuerst.</summary>
    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, Anfragestatus? status, bool? nurMeine, Faelligkeit? faellig, string? bei, KalkulationDbContext db, IAktuellerBenutzer benutzer, TimeProvider zeit, CancellationToken ct)
    {
        var ich = benutzer.Id ?? Guid.Empty;
        var alle = db.Anfragen.AsNoTracking();
        var offen = alle.Where(a => a.Status == Anfragestatus.Offen);
        var meine = offen.Where(a => a.VertriebId == ich || a.KalkulatorId == ich || db.Anfragepositionen.Any(p => p.AnfrageId == a.Id && p.BearbeiterId == ich));
        var (anzahlOffen, anzahlMeine) = (await offen.CountAsync(ct), await meine.CountAsync(ct));
        var ansicht = anfrage.NurNummern.Count > 0 ? alle.Where(a => Nummern(anfrage.NurNummern).Contains(a.Nummer)) : nurMeine == true ? meine : status is { } s ? alle.Where(a => a.Status == s) : alle;
        var gefiltert = Anfragefristen.Bei(Anfragefristen.ImZeitraum(ansicht, faellig, Zeitgrenzen.Zu(zeit.GetUtcNow())), db, bei);
        var treffer = Suchtext.Woerter(anfrage.Suche).Aggregate(gefiltert, (q, wort) => q.Where(Suchfilter.InSpalte<AnfrageEintrag>(wort, a => a.Suche)));
        var seite = await treffer.SeiteAsync(ansicht, anfrage, Sortierung, q => q.Select(a => new AnfrageUebersicht(a.Id, a.Nummer, a.Kunde, a.Kundenreferenz, a.Eingang, a.Angebotsfrist, a.Vertrieb, a.Kalkulator, a.Status,
            db.Anfragepositionen.Count(p => p.AnfrageId == a.Id),
            db.Anfragepositionen.Count(p => p.AnfrageId == a.Id && !p.RueckfrageOffen && (p.Stand == Positionsstand.Kalkuliert || p.Stand == Positionsstand.Freigegeben)),
            db.Anfragepositionen.Count(p => p.AnfrageId == a.Id && p.RueckfrageOffen && p.Stand != Positionsstand.NichtMachbar),
            db.Anfragepositionen.Count(p => p.AnfrageId == a.Id && p.Stand == Positionsstand.NichtMachbar),
            db.Anfragepositionen.Count(p => p.AnfrageId == a.Id && p.BearbeiterId == ich && (p.Stand == Positionsstand.Offen || p.Stand == Positionsstand.InArbeit)),
            a.GeaendertAm)), ct, status == Anfragestatus.Offen || nurMeine == true ? q => q.OrderBy(a => a.Angebotsfrist == null).ThenBy(a => a.Angebotsfrist).ThenByDescending(a => a.Nummer) : null);
        return Results.Ok(new Anfrageliste(seite) { Offen = anzahlOffen, Meine = anzahlMeine });
    }

    private static List<int> Nummern(IEnumerable<string> texte) => Kalkulationsaufgaben.Nummern(texte);

    private static async Task<IResult> Lesen(int nummer, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        await AnfrageLeser.MappeAsync(db, a => a.Nummer == nummer, dienste, ct) is { } m ? Results.Ok(m) : AnfrageAntworten.NichtGefunden($"Anfrage {nummer}");

    private static async Task<IResult> Mappe(KalkulationDbContext db, Guid id, IServiceProvider dienste, CancellationToken ct) =>
        await AnfrageLeser.MappeAsync(db, a => a.Id == id, dienste, ct) is { } m ? Results.Ok(m) : AnfrageAntworten.NichtGefunden(Was);

    private static async Task<IResult> Staffel(int nummer, KalkulationDbContext db, CancellationToken ct) =>
        await AnfrageLeser.StaffelAsync(db, nummer, ct) is { } u ? Results.Ok(u) : AnfrageAntworten.NichtGefunden($"Anfrage {nummer}");

    private static async Task<IResult> StaffelCsv(int nummer, KalkulationDbContext db, CancellationToken ct) =>
        await AnfrageLeser.StaffelAsync(db, nummer, ct) is { } u
            ? Results.File(AnfrageLeser.Csv(u), "text/csv; charset=utf-8", $"Anfrage-{nummer}-Staffelpreise.csv")
            : AnfrageAntworten.NichtGefunden($"Anfrage {nummer}");

    private static async Task<IResult> Vorgaben(string? kunde, KalkulationDbContext db, CancellationToken ct)
    {
        var k = Materialstamm.Leer(kunde);
        var letzte = k is null ? null : await db.Anfragen.AsNoTracking().Where(a => a.Kunde == k).OrderByDescending(a => a.Nummer).FirstOrDefaultAsync(ct);
        return Results.Ok(new Anfragevorgaben(letzte is null ? new([1], 1, 1, null) : new(AnfrageEintrag.Mengen(letzte.Staffelmengen), letzte.Hauptmenge, letzte.Preiseinheit, null), letzte?.Nummer,
            Rechenkern.Preiseinheiten, Positionsregeln.Rueckfragegruende, Positionsregeln.Ablehnungsgruende, Positionsregeln.Abschlussgruende, Verfahrensvorschlag.Alle));
    }

    /// <summary>
    /// Anfragen desselben Kunden mit derselben Kundenreferenz, die neuesten zuerst; Groß-/Kleinschreibung und Leerzeichen zählen nicht. Nur ein Hinweis: Dieselbe Referenz darf mehrfach vorkommen.
    /// </summary>
    private static async Task<IResult> GleicheReferenz(string? kunde, string? partner, string? referenz, Guid? ausser, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var gesucht = string.Concat((referenz ?? "").Where(z => !char.IsWhiteSpace(z)));
        var (name, nummer) = (Materialstamm.Leer(kunde), Materialstamm.Leer(partner));
        if (gesucht.Length == 0 || (name is null && nummer is null))
        {
            return Results.Ok(Array.Empty<Referenztreffer>());
        }
        List<string> nummern = nummer is null ? [] : dienste.GetService<IKundenAuskunft>() is { } stamm && await stamm.LesenAsync(nummer, ct) is { } k ? [nummer, k.Nummer, .. k.FruehereNummern] : [nummer];
        // ILIKE ohne Platzhalter: gleich bis auf Groß- und Kleinschreibung.
        static string Woertlich(string text) => Suchtext.Muster(text)[1..^1];
        var (referenzmuster, namensmuster) = (Woertlich(gesucht), Woertlich(name ?? ""));
        // Mit Partnernummer zählt der Name nur bei Anfragen, die noch keinem Partner zugeordnet sind.
        return Results.Ok(await db.Anfragen.AsNoTracking()
            .Where(a => a.Id != ausser && a.Kundenreferenz != null && EF.Functions.ILike(a.Kundenreferenz.Replace(" ", "").Replace("\u00a0", ""), referenzmuster, "\\")
                && ((a.Partner != null && nummern.Contains(a.Partner)) || ((a.Partner == null || nummern.Count == 0) && name != null && EF.Functions.ILike(a.Kunde, namensmuster, "\\"))))
            .OrderByDescending(a => a.Nummer).Take(3).Select(a => new Referenztreffer(a.Nummer, a.Kundenreferenz!, a.Eingang, a.Status)).ToListAsync(ct));
    }

    private static async Task<IResult> Zustaendige(IServiceProvider dienste, CancellationToken ct) => Results.Ok((await PersonenAsync(dienste, ct)).Where(p => p.Vertrieb || p.Kalkulation));

    internal static async Task<IReadOnlyList<Zustaendiger>> PersonenAsync(IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IBenutzerverzeichnis>() is not { } verzeichnis)
        {
            return [];
        }
        var rollen = (await verzeichnis.RollenAsync(ct)).ToDictionary(r => r.Name, r => r.Schluessel);
        return [.. (await verzeichnis.PersonenAsync(ct)).Select(p =>
        {
            bool Hat(string recht) => p.Rollen.Any(r => rollen.TryGetValue(r, out var s) && s.Contains(recht));
            return new Zustaendiger(p.Id, p.Name, Hat(KalkulationBerechtigungen.AnfrageAendern), Hat(KalkulationBerechtigungen.Aendern));
        })];
    }

    /// <summary>Verlauf der ganzen Mappe: Kopf und alle Positionen, auch entfernte. Kosten stehen in keiner von beiden.</summary>
    private static async Task<IResult> Aenderungen(Guid id, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Anfragen.Where(a => a.Id == id).Select(a => (int?)a.Nummer).FirstOrDefaultAsync(ct) is { } nummer
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Anfrage", AnfrageAntworten.Nr(nummer), Anzahl: 1000, Teilart: "Anfrageposition"), rechte, ct))
            : AnfrageAntworten.NichtGefunden(Was);

    private static async Task<IResult> Positionsaenderungen(Guid id, Guid position, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Anfragepositionen.Where(p => p.Id == position && p.AnfrageId == id).Select(p => p.Kennung).FirstOrDefaultAsync(ct) is { } kennung
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Anfrageposition", kennung), rechte, ct))
            : AnfrageAntworten.NichtGefunden("Die Position");

    /// <summary>„Schon kalkuliert“ zu Artikeln: Nummer, Index, Alter und Verkaufspreis, für MM05 und die Anfrage.</summary>
    private static async Task<IResult> Bekannt(string[]? artikel, KalkulationDbContext db, CancellationToken ct) =>
        Results.Ok((await Kalkulationsbezug.LetzteAsync(db, [.. (artikel ?? []).Distinct().Take(Listenanfrage.Hoechstgroesse)], ct)).Values);

    // ---------- Kopf ----------

    private static async Task<IResult> Pruefen(Pruefauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var uebernahme = new Listenuebernahme(db, dienste);
        if (await uebernahme.HindernisAsync(ct) is { } hindernis)
        {
            return hindernis;
        }
        if (Listengrenze(e.Zeilen) is { } grenze)
        {
            return grenze;
        }
        var (kunde, partner) = (e.Kunde, Materialstamm.Leer(e.Partner));
        if (e.Anfrage is { } id)
        {
            if (await db.Anfragen.Where(a => a.Id == id).Select(a => new { a.Kunde, a.Partner }).FirstOrDefaultAsync(ct) is not { } kopf)
            {
                return AnfrageAntworten.NichtGefunden(Was);
            }
            (kunde, partner) = (kopf.Kunde, kopf.Partner);
        }
        return Results.Ok(await uebernahme.PruefenAsync(e.Anfrage, kunde ?? "", partner, e.Zeilen ?? [], ct));
    }

    private static IResult? Listengrenze(IReadOnlyList<Positionszeile>? zeilen) =>
        zeilen?.Count > Tabelleneinlesen.MaxZeilen ? AnfrageAntworten.Ungueltig("zeilen", $"Höchstens {Tabelleneinlesen.MaxZeilen} Zeilen auf einmal.")
        : zeilen?.Any(z => z is null) == true ? AnfrageAntworten.Ungueltig("zeilen", "Eine Zeile ist leer.") : null;

    private static async Task<IResult> Anlegen(Anfrageanlage e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var uebernahme = new Listenuebernahme(db, dienste);
        var zeilen = e.Zeilen ?? [];
        if (((zeilen.Count > 0 ? await uebernahme.HindernisAsync(ct) : null) ?? Listengrenze(e.Zeilen) ?? Dateigrenze(zeilen, e.Dateien)) is { } hindernis)
        {
            return hindernis;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var a = new AnfrageEintrag { Id = Guid.CreateVersion7(), Status = Anfragestatus.Offen, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        var fehler = await KopfAsync(a, e.Kopf, neu: true, mitPositionen: false, db, dienste, ct);
        if (fehler.Count > 0)
        {
            return AnfrageAntworten.Ungueltig(fehler, "Anfrage nicht gesichert");
        }
        // Erst prüfen, dann die Nummer ziehen: eine abgelehnte Liste verbraucht keine.
        if (zeilen.Count == 0 || (await uebernahme.PruefenAsync(null, a.Kunde, a.Partner, zeilen, ct)).Fehler == 0)
        {
            a.Nummer = checked((int)(await dienste.GetRequiredService<INummernkreise>().NaechsteAsync(AnfrageNummernbestand.Kreis, ct)).Laufnummer);
        }
        var (ergebnis, problem) = await uebernahme.AusfuehrenAsync(a, neu: true, zeilen, ct);
        return problem ?? Results.Created($"/api/kalkulation/anfragen/{a.Nummer}", await AntwortAsync(uebernahme, a, ergebnis!, zeilen, e.Dateien, db, dienste, ct));
    }

    private static async Task<IResult> Uebernehmen(Guid id, Zeilenauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var uebernahme = new Listenuebernahme(db, dienste);
        if ((await uebernahme.HindernisAsync(ct) ?? Listengrenze(e.Zeilen) ?? Dateigrenze(e.Zeilen ?? [], e.Dateien)) is { } hindernis)
        {
            return hindernis;
        }
        var (a, offen) = await OffeneAsync(db, id, ct);
        if (offen is not null)
        {
            return offen;
        }
        var (ergebnis, problem) = await uebernahme.AusfuehrenAsync(a!, neu: false, e.Zeilen ?? [], ct);
        return problem ?? Results.Ok(await AntwortAsync(uebernahme, a!, ergebnis!, e.Zeilen ?? [], e.Dateien, db, dienste, ct));
    }

    private static async Task<Uebernahme> AntwortAsync(Listenuebernahme uebernahme, AnfrageEintrag a, Listenergebnis e, IReadOnlyList<Positionszeile> zeilen, IReadOnlyList<Zeilendatei>? dateien, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (abgelegt, offen) = await uebernahme.DateienAsync(a, e, zeilen, dateien ?? [], ct);
        return new((await AnfrageLeser.MappeAsync(db, x => x.Id == a.Id, dienste, ct))!, e.Angelegt, e.Nachgereicht, e.Uebersprungen, e.Hinweise, abgelegt, offen);
    }

    private static IResult? Dateigrenze(IReadOnlyList<Positionszeile> zeilen, IReadOnlyList<Zeilendatei>? dateien) =>
        dateien?.Count > Tabelleneinlesen.MaxZeilen ? AnfrageAntworten.Ungueltig("dateien", $"Höchstens {Tabelleneinlesen.MaxZeilen} Dateien auf einmal.")
        : dateien?.Any(d => d is null || d.Zeile < 0 || d.Zeile >= zeilen.Count) == true ? AnfrageAntworten.Ungueltig("dateien", "Eine Datei gehört zu keiner Zeile.")
        // Mit einer Datei gibt es eine Zeichnung, also auch ihre Nummer; „ohne Zeichnung“ ist nur ein Teil ohne Datei.
        : dateien?.FirstOrDefault(d => Positionsleser.Saeubern(zeilen[d.Zeile]?.Zeichnungsnummer).Length == 0) is { } ohne ? AnfrageAntworten.Ungueltig($"zeilen[{ohne.Zeile}].zeichnungsnummer", $"Zeile {ohne.Zeile + 1}: Die Zeichnungsnummer fehlt.")
        : null;

    internal static async Task<(AnfrageEintrag? Anfrage, IResult? Problem)> OffeneAsync(KalkulationDbContext db, Guid id, CancellationToken ct) =>
        await db.Anfragen.FirstOrDefaultAsync(a => a.Id == id, ct) switch
        {
            null => (null, AnfrageAntworten.NichtGefunden(Was)),
            { Status: not Anfragestatus.Offen } a => (null, AnfrageAntworten.Gesperrt($"Anfrage {a.Nummer} ist abgeschlossen; für Änderungen erst wieder öffnen.")),
            var a => (a, null),
        };

    /// <summary>Kopf prüfen und übernehmen; Meldungen je Feld. Nichts ist geändert, wenn eine kommt.</summary>
    private static async Task<Dictionary<string, string>> KopfAsync(AnfrageEintrag a, Anfragekopf? k, bool neu, bool mitPositionen, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (k is null)
        {
            fehler["kunde"] = "Der Kunde fehlt.";
            return fehler;
        }
        string? Text(string feld, string was, string? text, int laenge)
        {
            var t = Materialstamm.Leer(text);
            if (t?.Length > laenge)
            {
                fehler[feld] = $"{was} darf höchstens {laenge} Zeichen haben.";
            }
            return t;
        }
        var kunde = Text("kunde", "Der Kunde", k.Kunde, AnfrageEintrag.KundeMaxLaenge);
        string? partner = null;
        if (Materialstamm.Leer(k.Partner) is { } nummer && dienste.GetService<IKundenAuskunft>() is { } kunden)
        {
            if (nummer == a.Partner && string.Equals(kunde, a.Kunde, StringComparison.Ordinal))
            {
                partner = nummer;
            }
            else if (await kunden.LesenAsync(nummer, ct) is { } info)
            {
                (partner, kunde) = (info.Nummer, info.Kurzname);
            }
            else
            {
                fehler["kunde"] = $"Den Partner {nummer} gibt es als Kunden nicht.";
            }
        }
        else if (kunde is not null && !string.Equals(kunde, a.Kunde, StringComparison.Ordinal) && dienste.GetService<IKundenAuskunft>() is { } stamm
            && await stamm.LesenAsync(kunde, ct) is { } gemeint)
        {
            // Die Nummer eines gesperrten oder ersetzten Kunden ist kein Name: Als freier Text wäre die Sperre umgangen und der Grund weg.
            if (gemeint.ErsetztFuer is not null)
            {
                fehler["kunde"] = $"Der Kunde {kunde} ist gesperrt und durch {gemeint.Nummer} {gemeint.Kurzname} ersetzt; diesen wählen.";
            }
            else if (await stamm.PruefeAsync(kunde, Vorhaben.Angebot, ct) is { Zulaessigkeit: Zulaessigkeit.Gesperrt } befund)
            {
                fehler["kunde"] = $"Kunde {kunde} {gemeint.Kurzname}: {befund.Meldung ?? "gesperrt."} Einen anderen Kunden wählen oder den Namen eintragen.";
            }
        }
        if (kunde is null)
        {
            fehler.TryAdd("kunde", "Der Kunde fehlt.");
        }
        // Der Kunde gehört zum Schlüssel jedes Vorartikels: Mit Positionen darf sich nur die Zuordnung zum Partner ändern.
        else if (mitPositionen && !string.Equals(string.Join(' ', kunde.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), string.Join(' ', a.Kunde.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), StringComparison.OrdinalIgnoreCase))
        {
            fehler["kunde"] = $"Die Teile sind schon für „{a.Kunde}“ angelegt. Für einen anderen Kunden eine neue Anfrage erfassen.";
        }
        var referenz = Text("kundenreferenz", "Die Kundenreferenz", k.Kundenreferenz, AnfrageEintrag.ReferenzMaxLaenge);
        var bemerkung = Text("bemerkung", "Die Bemerkung", k.Bemerkung, AnfrageEintrag.BemerkungMaxLaenge);
        // Wer das Feld nicht sieht, schickt es leer zurück; das ist keine Änderung.
        var ansprechpartner = await dienste.GetRequiredService<IBerechtigungen>().HatAsync(PartnerFeldrechte.AnsprechpartnerSehen, ct)
            ? Text("ansprechpartner", "Der Ansprechpartner", k.Ansprechpartner, AnfrageEintrag.AnsprechpartnerMaxLaenge) : a.Ansprechpartner;
        var eingang = k.Eingang ?? (neu ? Materialstamm.Heute() : a.Eingang);
        if (k.Angebotsfrist < eingang)
        {
            fehler["angebotsfrist"] = "Die Angebotsfrist liegt vor dem Eingang.";
        }
        if (k.Wunschtermin < eingang)
        {
            fehler["wunschtermin"] = "Der Wunschtermin liegt vor dem Eingang.";
        }
        var haupt = k.Hauptmenge ?? (k.Staffelmengen is { Count: > 0 } s ? s.Min() : 1);
        await MengenAsync(new(k.Staffelmengen, haupt, k.Preiseinheit ?? 1, k.Kalkulationsschema), a.Schema, fehler, db, ct);

        var ich = dienste.GetRequiredService<IAktuellerBenutzer>();
        var personen = await PersonenAsync(dienste, ct);
        (Guid?, string?) Person(Guid? id, string feld, Func<Zustaendiger, bool> darf, Guid? bisher, string? bisherName)
        {
            if (id is null)
            {
                return (null, null);
            }
            if (personen.FirstOrDefault(p => p.Id == id && darf(p)) is { } p)
            {
                return (p.Id, p.Name);
            }
            if (id == bisher || id == ich.Id)
            {
                return (id, id == bisher ? bisherName : ich.Name);
            }
            fehler[feld] = "Diese Person kann hier nicht zuständig sein.";
            return (null, null);
        }
        var vertrieb = Person(k.VertriebId, "vertriebId", p => p.Vertrieb, a.VertriebId, a.Vertrieb);
        var kalkulator = Person(k.KalkulatorId, "kalkulatorId", p => p.Kalkulation, a.KalkulatorId, a.Kalkulator);
        if (fehler.Count > 0)
        {
            return fehler;
        }
        (a.Kunde, a.Partner, a.Kundenreferenz, a.Eingang, a.Angebotsfrist, a.Wunschtermin, a.Bemerkung) = (kunde!, partner, referenz, eingang, k.Angebotsfrist, k.Wunschtermin, bemerkung);
        a.Ansprechpartner = ansprechpartner;
        (a.VertriebId, a.Vertrieb) = vertrieb;
        (a.KalkulatorId, a.Kalkulator) = kalkulator;
        a.Staffelmengen = AnfrageEintrag.MengenText(Staffelregeln.Mengen(haupt, k.Staffelmengen));
        (a.Hauptmenge, a.Preiseinheit, a.SchemaKennung, a.SchemaVersion) = (haupt, k.Preiseinheit ?? 1, k.Kalkulationsschema?.Kennung, k.Kalkulationsschema?.Version);
        return fehler;
    }

    internal static async Task MengenAsync(Vorgabeangabe v, Schemabezug? bisher, Dictionary<string, string> fehler, KalkulationDbContext db, CancellationToken ct)
    {
        if (v.Hauptmenge is <= 0 or > Rechenkern.Grenzen.Menge)
        {
            fehler["hauptmenge"] = "Die Hauptmenge muss größer 0 sein.";
        }
        else if (v.Staffelmengen is { Count: > 0 } s && Staffelregeln.Pruefe(v.Hauptmenge ?? s[0], [.. s]) is { } staffel)
        {
            fehler["staffelmengen"] = staffel;
        }
        if (v.Preiseinheit is { } pe && !Rechenkern.Preiseinheiten.Contains(pe))
        {
            fehler["preiseinheit"] = $"Preiseinheit {string.Join(", ", Rechenkern.Preiseinheiten)}.";
        }
        if (v.Kalkulationsschema is { } schema && (await Schemabestand.FuerSichernAsync(db, schema, bisher, ct)).Fehler is { } meldung)
        {
            fehler["kalkulationsschema"] = meldung;
        }
    }

    private static async Task<IResult> Aendern(Guid id, Anfrageaenderung e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (a, problem) = await OffeneAsync(db, id, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (a!.Version != e.Version)
        {
            return AnfrageAntworten.Konflikt(Was);
        }
        var fehler = await KopfAsync(a, e.Kopf, neu: false, await db.Anfragepositionen.AnyAsync(p => p.AnfrageId == id, ct), db, dienste, ct);
        if (fehler.Count > 0)
        {
            return AnfrageAntworten.Ungueltig(fehler, "Anfrage nicht gesichert");
        }
        a.Version++;
        a.GeaendertAm = DateTimeOffset.UtcNow;
        foreach (var p in (await db.Anfragepositionen.Where(p => p.AnfrageId == id && p.Nachkalkulation == Nachkalkulationsstand.Angefragt).ToListAsync(ct)).Where(p => Nachkalkulationen.Erledigt(p, a)))
        {
            p.Geaendert(db);
        }
        return await SichernAsync(db, id, dienste, Was, ct);
    }

    /// <summary>Löschen nur bei einem Irrtum: ohne Positionen. Sonst abschließen.</summary>
    private static async Task<IResult> Loeschen(Guid id, int? version, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Anfragen.FirstOrDefaultAsync(a => a.Id == id, ct) is not { } a)
        {
            return AnfrageAntworten.NichtGefunden(Was);
        }
        if (version is { } v && v != a.Version)
        {
            return AnfrageAntworten.Konflikt(Was);
        }
        if (await db.Anfragepositionen.AnyAsync(p => p.AnfrageId == id, ct))
        {
            return AnfrageAntworten.Gesperrt($"Anfrage {a.Nummer} hat Positionen. Abschließen statt löschen, oder die Positionen erst entfernen.");
        }
        db.Anfragen.Remove(a);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt(Was);
        }
        if (dienste.GetService<IDokumentablage>() is { } ablage)
        {
            await ablage.ObjektGeloeschtAsync(new Objektbezug(KalkulationModule.Kennung, AnfrageDokumente.Art, AnfrageAntworten.Nr(a.Nummer)), $"Anfrage {a.Nummer} gelöscht", ct);
        }
        return Results.NoContent();
    }

    private static async Task<IResult> Abschliessen(Guid id, Abschlussauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Anfragen.FirstOrDefaultAsync(a => a.Id == id, ct) is not { } a)
        {
            return AnfrageAntworten.NichtGefunden(Was);
        }
        if (a.Version != e.Version)
        {
            return AnfrageAntworten.Konflikt(Was);
        }
        if (!Positionsregeln.DarfAbschliessen(a.Status, e.Status))
        {
            return AnfrageAntworten.Ungueltig("status", "Dieser Wechsel ist hier nicht möglich.");
        }
        if (e.Status is Anfragestatus.Verloren or Anfragestatus.Abgelehnt && Positionsregeln.Grundfehler(Positionsregeln.Abschlussgruende, e.Grund, e.Text) is { Count: > 0 } fehler)
        {
            return AnfrageAntworten.Ungueltig(fehler, "Anfrage nicht abgeschlossen");
        }
        if (e.Status == Anfragestatus.Angeboten && !await db.Anfragepositionen.AnyAsync(p => p.AnfrageId == id && p.Stand == Positionsstand.Freigegeben, ct))
        {
            return AnfrageAntworten.Ungueltig("status", "Noch keine Position ist freigegeben; angeboten werden nur freigegebene Preise.");
        }
        var offen = e.Status == Anfragestatus.Offen;
        (a.Status, a.Abschlussgrund, a.Abschlusstext, a.AbgeschlossenAm) = (e.Status, offen ? null : Materialstamm.Leer(e.Grund), offen ? null : Materialstamm.Leer(e.Text), offen ? null : DateTimeOffset.UtcNow);
        a.Version++;
        a.GeaendertAm = DateTimeOffset.UtcNow;
        return await SichernAsync(db, id, dienste, Was, ct);
    }

    private static async Task<IResult> SichernAsync(KalkulationDbContext db, Guid id, IServiceProvider dienste, string was, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt(was);
        }
        return await Mappe(db, id, dienste, ct);
    }

    // ---------- Positionen ----------

    private static async Task<IResult> PositionAendern(Guid id, Guid position, Positionsaenderung e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (a, problem) = await OffeneAsync(db, id, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (await db.Anfragepositionen.FirstOrDefaultAsync(x => x.Id == position && x.AnfrageId == id, ct) is not { } p)
        {
            return AnfrageAntworten.NichtGefunden("Die Position");
        }
        if (p.Version != e.Version)
        {
            return AnfrageAntworten.Konflikt($"Position {p.Position}");
        }
        // Dieselben Längen und Meldungen wie beim Einlesen.
        var gelesen = Positionsleser.Lesen(new(p.Zeichnungsnummer, p.Zeichnungsindex, e.Bezeichnung, e.Werkstoff, e.Oberflaeche, KundenSachnummer: e.KundenSachnummer, Bemerkung: e.Bemerkung), Materialstamm.Heute());
        var fehler = new Dictionary<string, string>(gelesen.Fehler);
        if (gelesen.Angabe.Bezeichnung.Length == 0)
        {
            fehler["bezeichnung"] = "Die Bezeichnung fehlt.";
        }
        if (e.GewichtKg is <= 0 or > Positionsleser.GewichtMaxKg)
        {
            fehler["gewichtKg"] = "Das Gewicht muss größer 0 sein.";
        }
        if (e.LieferzeitAt is < 0 or > 999)
        {
            fehler["lieferzeitAt"] = "Die Lieferzeit liegt zwischen 0 und 999 Arbeitstagen.";
        }
        if (e.Wunschtermin < a!.Eingang)
        {
            fehler["wunschtermin"] = "Der Wunschtermin liegt vor dem Eingang.";
        }
        var eigen = e.Eigen ?? new(null, null, null, null);
        await MengenAsync(eigen, p.Schema, fehler, db, ct);
        if (fehler.Count > 0)
        {
            return AnfrageAntworten.Ungueltig(fehler, $"Position {p.Position} nicht gesichert");
        }
        var g = gelesen.Angabe;
        await Nachkalkulationen.GrundlageSichernAsync(db, p, ct);
        var ohneZeichnung = Zeichnungsindex.IstOhne(p.Zeichnungsindex);
        if (ohneZeichnung)
        {
            if (Materialstamm.Leer(e.Zeichnungsnummer) is { } zeichnung && zeichnung != p.Zeichnungsnummer)
            {
                if (await ZeichnungEintragenAsync(p, zeichnung, e.Index, db, dienste, ct) is { } unmoeglich)
                {
                    return unmoeglich;
                }
            }
            else if (Materialstamm.Leer(e.Index) is { } i && !Zeichnungsindex.IstOhne(i))
            {
                return AnfrageAntworten.Ungueltig("zeichnungsnummer", "Ein Index gehört zu einer Zeichnung: Die Zeichnungsnummer fehlt.");
            }
        }
        else if (Materialstamm.Leer(e.Zeichnungsnummer) is { } nummer && nummer != p.Zeichnungsnummer && await NummerBerichtigenAsync(p, nummer, db, dienste, ct) is { } hindernis)
        {
            return hindernis;
        }
        if (!ohneZeichnung && Materialstamm.Leer(e.Index) is { } index && !string.Equals(index, p.Zeichnungsindex, StringComparison.OrdinalIgnoreCase))
        {
            var (neuer, unpassend) = await NeuerIndexAsync(a, p, index, db, dienste, ct);
            if (unpassend is not null)
            {
                return unpassend;
            }
            (p.Zeichnungsindex, p.Angelegt) = (neuer.Index, p.Angelegt == Stammanteil.Artikel ? p.Angelegt : neuer.Anteil);
        }
        p.Beigestellt = e.Beigestellt ?? p.Beigestellt;
        (p.Bezeichnung, p.Werkstoff, p.Oberflaeche, p.GewichtKg, p.KundenSachnummer, p.Bemerkung, p.Wunschtermin, p.LieferzeitAt) =
            (g.Bezeichnung, g.Werkstoff, g.Oberflaeche, e.GewichtKg, g.KundenSachnummer, g.Bemerkung, e.Wunschtermin, e.LieferzeitAt);
        p.Staffelmengen = eigen.Staffelmengen is { Count: > 0 } s ? AnfrageEintrag.MengenText(s) : null;
        (p.Hauptmenge, p.Preiseinheit, p.SchemaKennung, p.SchemaVersion) = (eigen.Hauptmenge, eigen.Preiseinheit, eigen.Kalkulationsschema?.Kennung, eigen.Kalkulationsschema?.Version);
        Nachkalkulationen.Erledigt(p, a);
        p.Geaendert(db, e.Version);
        return await SichernAsync(db, id, dienste, $"Position {p.Position}", ct);
    }

    /// <summary>Der Kunde schickt einen neuen Zeichnungsstand zu einer erfassten Position: Der Index kommt am Artikel dazu, falls er fehlt.</summary>
    private static async Task<((string Index, Stammanteil? Anteil) Neuer, IResult? Problem)> NeuerIndexAsync(AnfrageEintrag a, AnfragepositionEintrag p, string index, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        static ((string, Stammanteil?), IResult?) Schlecht(string meldung) => (default, AnfrageAntworten.Ungueltig("index", meldung));
        if (Zeichnungsindex.IstOffen(p.Zeichnungsindex))
        {
            return Schlecht("Der Index ist noch offen; ihn unter „Index nachreichen“ eintragen.");
        }
        if (Zeichnungsindex.IstOffen(index) || Zeichnungsindex.IstOhne(index) || Positionsleser.Lesen(new(p.Zeichnungsnummer, index, p.Bezeichnung), Materialstamm.Heute()).Fehler.ContainsKey("index"))
        {
            return Schlecht("Diesen Index gibt es so nicht; bitte wie auf der Zeichnung eintragen.");
        }
        if (await new Listenuebernahme(db, dienste).HindernisAsync(ct) is { } hindernis)
        {
            return (default, hindernis);
        }
        if (await db.Anfragepositionen.Where(x => x.AnfrageId == a.Id && x.Id != p.Id && x.Artikel == p.Artikel).Select(x => new { x.Position, x.Zeichnungsindex }).ToListAsync(ct) is { Count: > 0 } andere
            && andere.FirstOrDefault(x => string.Equals(x.Zeichnungsindex, index, StringComparison.OrdinalIgnoreCase)) is { } gleiche)
        {
            return Schlecht($"Index {index} steht schon als Position {gleiche.Position} in dieser Anfrage.");
        }
        var e = await dienste.GetRequiredService<IVorartikel>().AnlegenOderFindenAsync(new(a.Kunde, p.Zeichnungsnummer, index, p.Bezeichnung, p.Verfahren, p.Werkstoff, p.KundenSachnummer) { Partner = a.Partner }, ct);
        return e.Befund == Vorartikelbefund.Abgelehnt ? Schlecht(string.Join(" ", e.Fehler.Values))
            : e.Artikel != p.Artikel ? Schlecht($"Die Zeichnung gehört inzwischen zu Artikel {e.Artikel}; den Index dort oder in MM02 anlegen.")
            : ((e.Index ?? index, Listenuebernahme.Anteil(e)), null);
    }

    /// <summary>
    /// Verschriebene Zeichnungsnummer in der Zeile berichtigen: dasselbe wie „Berichtigen“ in MM05, auch an den übrigen offenen Positionen dieses Artikels. Die eigene
    /// sichert der Aufrufer.
    /// </summary>
    private static async Task<IResult?> NummerBerichtigenAsync(AnfragepositionEintrag p, string nummer, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (p.Kalkulation is not null)
        {
            return AnfrageAntworten.Ungueltig("zeichnungsnummer", $"Position {p.Position} ist schon kalkuliert; die Zeichnungsnummer berichtigen Kalkulation und Arbeitsvorbereitung in MM05.");
        }
        var gelesen = Positionsleser.Lesen(new(nummer, p.Zeichnungsindex, p.Bezeichnung), Materialstamm.Heute());
        if (gelesen.Fehler.GetValueOrDefault("zeichnungsnummer") is { } unlesbar)
        {
            return AnfrageAntworten.Ungueltig("zeichnungsnummer", unlesbar);
        }
        if (await new Listenuebernahme(db, dienste).HindernisAsync(ct) is { } hindernis)
        {
            return hindernis;
        }
        nummer = gelesen.Angabe.Zeichnungsnummer;
        if (await dienste.GetRequiredService<IVorartikel>().ZeichnungsnummerBerichtigenAsync(p.Artikel, nummer, ct) is { } fehler)
        {
            return AnfrageAntworten.Ungueltig("zeichnungsnummer", fehler);
        }
        foreach (var andere in await db.Anfragepositionen.Where(x => x.Artikel == p.Artikel && x.Id != p.Id && db.Anfragen.Any(a => a.Id == x.AnfrageId && a.Status == Anfragestatus.Offen)).ToListAsync(ct))
        {
            andere.Zeichnungsnummer = nummer;
            andere.Geaendert(db);
        }
        p.Zeichnungsnummer = nummer;
        return null;
    }

    /// <summary>Was mit den Vorartikeln geschieht, wenn diese Positionen entfernt werden; die Oberfläche fragt damit nach.</summary>
    private static async Task<IResult> EntfernenVorschau(Guid id, Aktionsauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var ids = (e.Positionen ?? []).Where(p => p is not null).Select(p => p.Id).Distinct().ToList();
        if (ids.Count is 0 or > Positionsregeln.PositionenMax)
        {
            return AnfrageAntworten.Ungueltig("positionen", "Mindestens eine Position wählen.");
        }
        var positionen = await db.Anfragepositionen.AsNoTracking().Where(p => p.AnfrageId == id && ids.Contains(p.Id)).OrderBy(p => p.Position).ToListAsync(ct);
        var verwurf = Verwurf(positionen);
        var gruende = verwurf.Count > 0 && dienste.GetService<IVorartikel>() is { } vorartikel ? await vorartikel.VerwerfenPruefenAsync(verwurf, ct) : [];
        var je = verwurf.Zip(gruende).ToDictionary(x => (x.First.Artikel, x.First.Index), x => x.Second);
        return Results.Ok(positionen.ConvertAll(p =>
            p.Angelegt is null || p.Kalkulation is not null || !je.TryGetValue((p.Artikel, p.Zeichnungsindex), out var grund) ? new Entfernungsfolge(p.Position, p.Artikel, false, $"Der Artikel {p.Artikel} bleibt: Es gab ihn schon vor dieser Position.")
            : (p.Angelegt, grund) switch
            {
                (Stammanteil.Artikel, null) => new Entfernungsfolge(p.Position, p.Artikel, true, $"Der Vorartikel {p.Artikel} wird mit entfernt."),
                (Stammanteil.Artikel, _) => new(p.Position, p.Artikel, false, $"Der Vorartikel {p.Artikel} bleibt: {grund}"),
                (_, null) => new(p.Position, p.Artikel, true, $"Index {p.Zeichnungsindex} am Artikel {p.Artikel} wird mit entfernt, der Artikel bleibt."),
                _ => new(p.Position, p.Artikel, false, $"Index {p.Zeichnungsindex} am Artikel {p.Artikel} bleibt: {grund}"),
            }));
    }

    /// <summary>Was mit diesen Positionen am Stamm entfallen soll; je Artikel und Index einmal.</summary>
    private static List<Vorartikelverwurf> Verwurf(IReadOnlyCollection<AnfragepositionEintrag> positionen)
    {
        List<string> eigene = [.. positionen.Select(p => $"Anfrage {p.Kennung}")];
        return [.. positionen.Where(p => p is { Angelegt: not null, Kalkulation: null }).Select(p => new Vorartikelverwurf(p.Artikel, p.Zeichnungsindex, p.Angelegt == Stammanteil.Index, eigene))];
    }

    /// <summary>Der Kunde hat den Index genannt: Er ersetzt „Index offen“ am Artikel, an der Position und in der Kalkulation; die Rückfrage danach ist beantwortet.</summary>
    private static async Task<IResult> IndexNachreichen(Guid id, Guid position, Indexauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await new Listenuebernahme(db, dienste).HindernisAsync(ct) is { } hindernis)
        {
            return hindernis;
        }
        var (_, problem) = await OffeneAsync(db, id, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (await db.Anfragepositionen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == position && x.AnfrageId == id, ct) is not { } p)
        {
            return AnfrageAntworten.NichtGefunden("Die Position");
        }
        if (!Zeichnungsindex.IstOffen(p.Zeichnungsindex))
        {
            return AnfrageAntworten.Gesperrt($"Position {p.Position} hat schon Index {p.Zeichnungsindex}.");
        }
        if (await dienste.GetRequiredService<IVorartikel>().IndexNachreichenAsync(p.Artikel, e.Index ?? "", ct) is { } fehler)
        {
            return AnfrageAntworten.Ungueltig("index", fehler);
        }
        var artikel = (await Materialstamm.ArtikelAsync(dienste, [p.Artikel], ct)).GetValueOrDefault(p.Artikel);
        var index = artikel?.Indizes?.FirstOrDefault(i => string.Equals(i.Index, e.Index!.Trim(), StringComparison.OrdinalIgnoreCase))?.Index ?? e.Index!.Trim();
        await Kalkulationsbezug.IndexEintragenAsync(db, p.Artikel, index, (await Kalkulationsbezug.IchAsync(dienste, ct)).Name, ct);
        var antwort = await SichernAsync(db, id, dienste, $"Position {p.Position}", ct);
        await KommentierenAsync(dienste, p.Anfrage, $"Pos. {p.Position}: Index {index}", ct);
        return antwort;
    }

    /// <summary>Zu einem Teil ohne Zeichnung kam die Zeichnung: Ihre Nummer ersetzt die Ersatzkennung am Artikel, an der Position und in der Kalkulation in Arbeit; kein zweiter Artikel.</summary>
    private static async Task<IResult> ZeichnungNachreichen(Guid id, Guid position, Zeichnungsauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (_, problem) = await OffeneAsync(db, id, ct);
        if (problem is not null)
        {
            return problem;
        }
        if (await db.Anfragepositionen.FirstOrDefaultAsync(x => x.Id == position && x.AnfrageId == id, ct) is not { } p)
        {
            return AnfrageAntworten.NichtGefunden("Die Position");
        }
        if (!Zeichnungsindex.IstOhne(p.Zeichnungsindex))
        {
            return AnfrageAntworten.Gesperrt($"Position {p.Position} hat schon die Zeichnung {p.Zeichnungsnummer}.");
        }
        await Nachkalkulationen.GrundlageSichernAsync(db, p, ct);
        if (await ZeichnungEintragenAsync(p, e.Zeichnungsnummer ?? "", e.Index, db, dienste, ct) is { } hindernis)
        {
            return hindernis;
        }
        var antwort = await SichernAsync(db, id, dienste, $"Position {p.Position}", ct);
        await KommentierenAsync(dienste, p.Anfrage, $"Pos. {p.Position}: Zeichnung {p.Zeichnungsnummer}, Index {p.Zeichnungsindex}", ct);
        return antwort;
    }

    /// <summary>Zeichnung am Artikel eintragen und in allen Positionen nachziehen (nicht gesichert).</summary>
    private static async Task<IResult?> ZeichnungEintragenAsync(AnfragepositionEintrag p, string nummer, string? index, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await new Listenuebernahme(db, dienste).HindernisAsync(ct) is { } hindernis)
        {
            return hindernis;
        }
        // Ohne Bezeichnung gelesen, damit eine leere Nummer hier fehlt und nicht wieder „ohne Zeichnung“ heißt.
        var gelesen = Positionsleser.Lesen(new(nummer, index), Materialstamm.Heute());
        if (gelesen.Fehler.Count > 0)
        {
            return AnfrageAntworten.Ungueltig(new Dictionary<string, string>(gelesen.Fehler), $"Position {p.Position} nicht gesichert");
        }
        var fehler = await dienste.GetRequiredService<IVorartikel>().ZeichnungNachreichenAsync(p.Artikel, gelesen.Angabe.Zeichnungsnummer, gelesen.Angabe.Index, ct);
        if (fehler.Count > 0)
        {
            return AnfrageAntworten.Ungueltig(new Dictionary<string, string>(fehler), $"Position {p.Position} nicht gesichert");
        }
        await Kalkulationsbezug.IndexEintragenAsync(db, p.Artikel, gelesen.Angabe.Index, (await Kalkulationsbezug.IchAsync(dienste, ct)).Name, ct, gelesen.Angabe.Zeichnungsnummer);
        return null;
    }

    /// <summary>Die Antwort steht auch am Vorgang, der beim Vertrieb liegt (F14). Ein Fehler dort macht die gesicherte Antwort nicht ungültig: Das Modul kann fehlen.</summary>
    private static async Task KommentierenAsync(IServiceProvider dienste, int anfrage, string text, CancellationToken ct)
    {
        if (dienste.GetService<IAufgaben>() is { } aufgaben)
        {
            await aufgaben.KommentierenAsync(Rueckfrageaufgabe.Vorgangstyp.Kennung, AnfrageAntworten.Nr(anfrage), text, ct);
        }
    }

    private static async Task<IResult> Aktion(Guid id, Aktionsauftrag e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var rechte = dienste.GetRequiredService<IBerechtigungen>();
        var noetig = e.Aktion is Positionsaktion.Zuweisen or Positionsaktion.Antwort or Positionsaktion.Entfernen ? KalkulationBerechtigungen.AnfrageAendern : KalkulationBerechtigungen.Aendern;
        if (!await rechte.HatAsync(noetig, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, noetig);
        }
        var (_, problem) = await OffeneAsync(db, id, ct);
        if (problem is not null)
        {
            return problem;
        }
        var gewaehlt = (e.Positionen ?? []).Where(p => p is not null).DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Version);
        if (gewaehlt.Count is 0 or > Positionsregeln.PositionenMax)
        {
            return AnfrageAntworten.Ungueltig("positionen", "Mindestens eine Position wählen.");
        }
        var ids = gewaehlt.Keys.ToList();
        var positionen = await db.Anfragepositionen.Where(p => p.AnfrageId == id && ids.Contains(p.Id)).OrderBy(p => p.Position).ToListAsync(ct);
        if (positionen.Count != gewaehlt.Count)
        {
            return AnfrageAntworten.Konflikt(Was);
        }
        if (positionen.FirstOrDefault(p => p.Version != gewaehlt[p.Id]) is { } geaendert)
        {
            return AnfrageAntworten.Konflikt($"Position {geaendert.Position}");
        }
        var ich = await Kalkulationsbezug.IchAsync(dienste, ct);
        Zustaendiger? person = null;
        if (e.Aktion == Positionsaktion.Zuweisen && e.Person is { } wer && (person = (await PersonenAsync(dienste, ct)).FirstOrDefault(p => p.Id == wer && p.Kalkulation)) is null)
        {
            return AnfrageAntworten.Ungueltig("person", "Diese Person darf nicht kalkulieren.");
        }
        var fehler = e.Aktion switch
        {
            Positionsaktion.Rueckfrage => Positionsregeln.Grundfehler(Positionsregeln.Rueckfragegruende, e.Grund, e.Text),
            Positionsaktion.NichtMachbar => Positionsregeln.Grundfehler(Positionsregeln.Ablehnungsgruende, e.Grund, e.Text),
            Positionsaktion.Antwort when string.IsNullOrWhiteSpace(e.Text) => new() { ["text"] = "Die Antwort fehlt." },
            Positionsaktion.Antwort when e.Text.Trim().Length > Positionsregeln.TextMaxLaenge => new() { ["text"] = $"Höchstens {Positionsregeln.TextMaxLaenge} Zeichen." },
            _ => [],
        };
        if (fehler.Count > 0)
        {
            return AnfrageAntworten.Ungueltig(fehler, "Nicht gesichert");
        }
        foreach (var p in positionen)
        {
            // Fremde Positionen ändert nur, wer sie bewusst übernimmt; fragen und antworten darf jeder.
            if (e.Aktion is Positionsaktion.NichtMachbar or Positionsaktion.Kalkuliert or Positionsaktion.Oeffnen or Positionsaktion.KalkulationVerwenden && Kalkulationsbezug.Fremd(p, dienste))
            {
                return AnfrageAntworten.Gesperrt(Kalkulationsbezug.FremdText(p));
            }
            if (await AnwendenAsync(e, p, ich, person, db, ct) is { } grund)
            {
                return AnfrageAntworten.Gesperrt(grund);
            }
            if (e.Aktion != Positionsaktion.Entfernen)
            {
                p.Geaendert(db, gewaehlt[p.Id]);
            }
        }
        var was = positionen.Count == 1 ? $"Position {positionen[0].Position}" : Was;
        if (e.Aktion == Positionsaktion.Entfernen)
        {
            return await EntferntAsync(db, id, positionen, was, dienste, ct);
        }
        var antwort = await SichernAsync(db, id, dienste, was, ct);
        if (e.Aktion == Positionsaktion.Antwort && antwort is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK })
        {
            await KommentierenAsync(dienste, positionen[0].Anfrage, $"Antwort zu Pos. {string.Join(", ", positionen.Select(p => p.Position))}: {e.Text!.Trim()}", ct);
        }
        return antwort;
    }

    /// <summary>
    /// Erst die Positionen, dann ihre Vorartikel: Bricht es dazwischen ab, bleibt höchstens ein Vorartikel ohne Beleg stehen, nie eine Position ohne Artikel. Dokumente
    /// am Index wandern zu den Unterlagen der Anfrage.
    /// </summary>
    private static async Task<IResult> EntferntAsync(KalkulationDbContext db, Guid id, List<AnfragepositionEintrag> positionen, string was, IServiceProvider dienste, CancellationToken ct)
    {
        var (verwurf, anfrage) = (Verwurf(positionen), positionen[0].Anfrage);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return AnfrageAntworten.Konflikt(was);
        }
        if (verwurf.Count > 0 && dienste.GetService<IVorartikel>() is { } vorartikel)
        {
            await vorartikel.VerwerfenAsync(verwurf, new Objektbezug(KalkulationModule.Kennung, AnfrageDokumente.Art, AnfrageAntworten.Nr(anfrage)), ct);
        }
        return await Mappe(db, id, dienste, ct);
    }

    /// <summary>Eine Aktion auf eine Position anwenden; Ergebnis ist der Grund, warum es nicht geht.</summary>
    private static async Task<string?> AnwendenAsync(Aktionsauftrag e, AnfragepositionEintrag p, (Guid? Id, string Name) ich, Zustaendiger? person, KalkulationDbContext db, CancellationToken ct)
    {
        switch (e.Aktion)
        {
            case Positionsaktion.Uebernehmen:
                (p.BearbeiterId, p.Bearbeiter) = (ich.Id, ich.Name);
                return null;
            case Positionsaktion.Zuweisen:
                (p.BearbeiterId, p.Bearbeiter) = (person?.Id, person?.Name);
                return null;
            case Positionsaktion.Rueckfrage:
                if (p.RueckfrageOffen)
                {
                    return $"Zu Position {p.Position} ist schon eine Rückfrage offen.";
                }
                if (p.Stand == Positionsstand.NichtMachbar)
                {
                    return $"Position {p.Position} ist als nicht machbar gekennzeichnet; erst wieder öffnen.";
                }
                (p.RueckfrageOffen, p.Rueckfragegrund, p.Rueckfrage, p.RueckfrageAm, p.RueckfrageVon, p.RueckfrageVonId) = (true, e.Grund, Materialstamm.Leer(e.Text), DateTimeOffset.UtcNow, ich.Name, ich.Id);
                (p.Antwort, p.AntwortAm, p.AntwortVon, p.AntwortNeu) = (null, null, null, false);
                return null;
            case Positionsaktion.Antwort:
                if (!p.RueckfrageOffen)
                {
                    return $"Zu Position {p.Position} ist keine Rückfrage offen.";
                }
                if (p.Rueckfragegrund == Positionsregeln.IndexOffen && Zeichnungsindex.IstOffen(p.Zeichnungsindex))
                {
                    return $"Zu Position {p.Position} fehlt der Index; ihn unter „Index nachreichen“ eintragen.";
                }
                (p.RueckfrageOffen, p.Antwort, p.AntwortAm, p.AntwortVon, p.AntwortNeu) = (false, e.Text!.Trim(), DateTimeOffset.UtcNow, ich.Name, true);
                return null;
            case Positionsaktion.Gesehen:
                p.AntwortNeu = false;
                return null;
            case Positionsaktion.NichtMachbar:
                if (p.Stand == Positionsstand.Freigegeben)
                {
                    return $"Position {p.Position} ist freigegeben; erst in der Kalkulation eine neue Version beginnen.";
                }
                (p.Stand, p.Ablehnungsgrund, p.Ablehnungstext, p.RueckfrageOffen, p.AntwortNeu) = (Positionsstand.NichtMachbar, e.Grund, Materialstamm.Leer(e.Text), false, false);
                Nachkalkulationen.Vergessen(p);
                return null;
            case Positionsaktion.Kalkuliert:
                if (p.Kalkulation is null || p.Stand is Positionsstand.NichtMachbar or Positionsstand.Offen)
                {
                    return $"Position {p.Position} hat noch keine Kalkulation.";
                }
                p.Stand = p.Stand == Positionsstand.Freigegeben ? p.Stand : Positionsstand.Kalkuliert;
                p.AntwortNeu = false;
                return null;
            case Positionsaktion.Oeffnen:
                if (p.Stand is not (Positionsstand.NichtMachbar or Positionsstand.Kalkuliert))
                {
                    return $"Position {p.Position} ist nicht abgeschlossen.";
                }
                (p.Ablehnungsgrund, p.Ablehnungstext) = (null, null);
                p.Stand = p.Kalkulation is { } n ? await AusVersionenAsync(db, n, ct) : Positionsstand.Offen;
                return null;
            case Positionsaktion.KalkulationVerwenden:
                if (p.Kalkulation is not null || p.Stand == Positionsstand.NichtMachbar)
                {
                    return $"Position {p.Position} hat schon eine Kalkulation oder ist abgeschlossen.";
                }
                var k = await db.Kalkulationen.AsNoTracking().Where(x => x.Nummer == e.Kalkulation && (x.Status == Versionsstatus.InArbeit || x.Status == Versionsstatus.Freigegeben))
                    .Select(x => new { x.Artikel, x.Zeichnungsindex }).ToListAsync(ct);
                if (k.Count == 0 || k.Any(x => x.Artikel != p.Artikel) || k.All(x => !string.Equals(x.Zeichnungsindex, p.Zeichnungsindex, StringComparison.OrdinalIgnoreCase)))
                {
                    return $"Kalkulation {e.Kalkulation} gilt nicht für Artikel {p.Artikel} Index {p.Zeichnungsindex}; für den anderen Index eine neue Version beginnen.";
                }
                p.Kalkulation = e.Kalkulation;
                p.Grundlage = p.Angefragt(await db.Anfragen.FirstAsync(a => a.Id == p.AnfrageId, ct));
                p.Stand = await AusVersionenAsync(db, e.Kalkulation!.Value, ct);
                (p.BearbeiterId, p.Bearbeiter) = (ich.Id, ich.Name);
                return null;
            default:
                if (p.Kalkulation is not null)
                {
                    return $"Position {p.Position} ist schon kalkuliert; als „nicht machbar“ kennzeichnen statt entfernen.";
                }
                db.Anfragepositionen.Remove(p);
                return null;
        }
    }

    private static async Task<Positionsstand> AusVersionenAsync(KalkulationDbContext db, int nummer, CancellationToken ct)
    {
        var status = await db.Kalkulationen.AsNoTracking().Where(k => k.Nummer == nummer).Select(k => k.Status).ToListAsync(ct);
        return Positionsregeln.AusVersionen(Positionsstand.Offen, status.Contains(Versionsstatus.InArbeit), status.Contains(Versionsstatus.Freigegeben));
    }
}
