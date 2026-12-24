using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Ressourcen.Contracts;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Domain.Kostenbausteine;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kalkulation.Persistenz.Baugruppen;
using TwErp.Kalkulation.Persistenz.Folgen;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Kernel.Tenancy;
using TwErp.Partner.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Zeile der Kalkulationsliste zur gespeicherten Losgröße: Herstellkosten und Verkaufspreis je Stück (exakt, für die
/// Sortierung), Belegwert je Preiseinheit und Positionswert. Altbestand mit Regelwerk 1 zeigt den Schnappschuss.
/// </summary>
public sealed record KalkulationUebersicht(
    Guid Id,
    int Nummer,
    string Bezeichnung,
    int Losgroesse,
    decimal HerstellkostenJeStueck,
    decimal VerkaufspreisJeStueck,
    int Version,
    DateTimeOffset ErstelltAm,
    DateTimeOffset GeaendertAm,
    int Preiseinheit = 1,
    decimal PreisJePreiseinheit = 0m,
    decimal Positionswert = 0m,
    int Regelwerk = Rechenkern.Regelwerk,
    string? Kalkulationsschema = null,
    int Versionsnummer = 1,
    Versionsstatus Status = Versionsstatus.InArbeit,
    int? FreigegebeneVersion = null,
    string? Artikel = null,
    string? Index = null,
    string? Zeichnungsnummer = null,
    string? Kunde = null);

/// <summary>Kalkulationsliste mit Zählern je Status (neueste Version jeder Kalkulation, ohne Suche und Filter).</summary>
public sealed record Kalkulationsliste : Listenseite<KalkulationUebersicht>
{
    public Kalkulationsliste(Listenseite<KalkulationUebersicht> seite)
        : base(seite)
    {
    }

    public required int InArbeit { get; init; }

    public required int Freigegeben { get; init; }
}

/// <summary>
/// Arbeitsplatz zur Auswahl im Arbeitsgang: Stammsätze einzeln, Energie am Stichtag (nur mit Schalter „Energie getrennt“) und
/// die Technologien (erste = Haupttechnologie, leer = fehlt).
/// </summary>
public sealed record ArbeitsplatzAuswahl(
    string Nummer,
    string Bezeichnung,
    string Gruppe,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal StundensatzEuro,
    bool Gesperrt,
    int? DrehzahlMax,
    decimal? AntriebsleistungKw,
    decimal? WerkzeugwechselS,
    Zeitvorgaben? Vorgaben,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal MaschinenstundensatzEuro,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal LohnstundensatzEuro,
    bool EnergieGetrennt,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal EnergieBetriebEuro,
    [property: Feldrecht(RessourcenFeldrechte.SaetzeSehen)] decimal EnergieBereitschaftEuro,
    IReadOnlyList<Technologie> Technologien);

/// <summary>
/// Version einer gespeicherten Kalkulation mit Ergebnis und Abgleich mit Arbeitsplatzstamm, Artikel und Richtpreisen. Das Ergebnis ist der beim Sichern
/// geschriebene Schnappschuss (Konzept 5, Regel 1); nur der Altbestand (Regelwerk 1) bringt seinen Schnappschuss „Stand
/// von damals“ und als Ergebnis die Neuberechnung mit Regelwerk 2.
/// </summary>
public sealed record GespeicherteKalkulation(
    Guid Id,
    int Nummer,
    string Mandant,
    int Version,
    DateTimeOffset ErstelltAm,
    DateTimeOffset GeaendertAm,
    Kalkulationsauftrag Auftrag,
    Kalkulationsergebnis Ergebnis,
    IReadOnlyList<ArbeitsgangAbgleich> Abgleich,
    int Regelwerk = Rechenkern.Regelwerk,
    Schnappschuss? Schnappschuss = null,
    Versionsangaben? Fassung = null,
    Teilhinweis? Teilhinweis = null,
    IReadOnlyList<Materialabgleich>? Materialabgleich = null,
    IReadOnlyList<Fremdabgleich>? Fremdabgleich = null,
    IReadOnlyList<Unterteilabgleich>? Unterteilabgleich = null,
    IReadOnlyList<Baugruppenverwendung>? VerwendetIn = null);

/// <summary>Vorgaben einer neuen Kalkulation (KA01) und Auswahllisten; eine Tabelle je Vorgabe, leicht änderbar.</summary>
/// <param name="Schema">Vorgabeschema des Mandanten (ohne Datenbank STANDARD 1).</param>
public sealed record Kalkulationsvorgaben(
    IReadOnlyList<int> Preiseinheiten,
    IReadOnlyDictionary<Einmalkostenart, Verrechnung> Verrechnung,
    Schemabezug Schema,
    int Regelwerk);

/// <summary>Änderung einer gespeicherten Kalkulation; <paramref name="Version"/> ist die zuletzt gelesene.</summary>
public sealed record KalkulationAenderung(int Version, Kalkulationsauftrag Auftrag);

/// <summary>
/// CRUD für gespeicherte Kalkulationen unter <c>/api/kalkulation</c>. Mandant aus der Sitzung;
/// ohne Datenbank 503.
/// </summary>
internal static class KalkulationEndpunkte
{
    public static void MapGespeicherteKalkulationen(this RouteGroupBuilder api)
    {
        // Ohne Datenbank liefert die Auswahl eine leere Liste (Kalkulieren geht weiter, Sätze von Hand).
        api.MapGet("/arbeitsplaetze", Arbeitsplaetze).Berechtigung(KalkulationBerechtigungen.Sehen);
        // Vorgaben für die Oberfläche: Verrechnung je Einmalkostenart (Frage F2), zulässige Preiseinheiten (R3).
        api.MapGet("/vorgaben", Vorgaben).Berechtigung(KalkulationBerechtigungen.Sehen);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();

        // Sortieren nach Herstellkosten nur mit details.sehen (Listenschutz: gleiche Regel wie der Feldfilter der Ausgabe).
        gespeichert.MapGet("", Liste).Seitenweise<KalkulationUebersicht>(Sortierung).Berechtigung(KalkulationBerechtigungen.Sehen);
        gespeichert.MapGet("/{id:guid}", Lesen).Berechtigung(KalkulationBerechtigungen.Sehen);
        // Abweichende Zuschläge und Gewinn (Sätze der Schemazeilen) nur mit eigenem Recht, sonst 403.
        gespeichert.MapPost("", Anlegen).Berechtigung(KalkulationBerechtigungen.Anlegen).PrueftSelbst(KalkulationBerechtigungen.ZuschlaegeAendern);
        gespeichert.MapPut("/{id:guid}", Aendern).Berechtigung(KalkulationBerechtigungen.Aendern).PrueftSelbst(KalkulationBerechtigungen.ZuschlaegeAendern);
        gespeichert.MapDelete("/{id:guid}", Loeschen).Berechtigung(KalkulationBerechtigungen.Loeschen);
        gespeichert.MapVersionen();
        gespeichert.MapTeile();
        gespeichert.MapRichtpreise();
        gespeichert.MapFremdleistungen();
        gespeichert.MapArbeitsgangfolgen();
        gespeichert.MapAehnlichteile();
        gespeichert.MapBaugruppen();
        gespeichert.MapAnfragen();
        // Änderungen am Einzelsatz: wer die Kalkulation sehen darf; Sätze/Zuschläge nur mit details.sehen.
        gespeichert.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.Sehen);
        // Staffel einer gesicherten Kalkulation: auch ohne Sätze im Browser (Vertrieb), dann nur im Bereich ihrer Mengen; Kosten filtert der Feldfilter.
        gespeichert.MapGet("/{id:guid}/staffel", Staffel).Berechtigung(KalkulationBerechtigungen.Sehen);
    }

    /// <summary>Vorgaben für KA01: Verrechnung je Einmalkostenart (Frage F2), Preiseinheiten (R3), Vorgabeschema des Mandanten.</summary>
    private static async Task<IResult> Vorgaben(HttpContext http, CancellationToken ct)
    {
        var (schema, _) = await Schemabestand.FuerRechnenAsync(http, null, ct);
        return Results.Ok(new Kalkulationsvorgaben(Rechenkern.Preiseinheiten, Einmalkostenvorgaben.Verrechnung, (schema ?? Standardschema.Vorlage).Bezug, Rechenkern.Regelwerk));
    }

    private static readonly Listensortierung<KalkulationEintrag> Sortierung = new Listensortierung<KalkulationEintrag>("-nummer", k => k.Id)
        .Mit("nummer", k => k.Nummer)
        .Mit("bezeichnung", k => k.Bezeichnung)
        .Mit("artikel", k => k.Artikel, k => k.Artikel == null)
        .Mit("kunde", k => k.Kunde, k => k.Kunde == null)
        .Mit("losgroesse", k => k.Losgroesse)
        .Mit("herstellkostenJeStueck", k => k.HerstellkostenJeStueck, k => k.HerstellkostenJeStueck == null)
        .Mit("preisJePreiseinheit", k => k.PreisJePreiseinheit, k => k.PreisJePreiseinheit == null)
        .Mit("positionswert", k => k.Positionswert, k => k.Positionswert == null)
        .Mit("geaendertAm", k => k.GeaendertAm);

    /// <summary>
    /// Kalkulationsliste seitenweise, neueste zuerst, je Kalkulation die neueste Version; Suche in Nummer, Bezeichnung, Artikel, Zeichnung und Kunde. Die Kennzahlen stehen als Spalten in der Tabelle
    /// (berechnet aus dem Schnappschuss), Arbeitsgänge und Schnappschuss werden nicht geladen.
    /// </summary>
    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, int? nummer, Versionsstatus? status, string? artikel, KalkulationDbContext db, CancellationToken ct)
    {
        var alle = db.Kalkulationen.AsNoTracking().Where(k => !db.Kalkulationen.Any(j => j.Nummer == k.Nummer && j.Versionsnummer > k.Versionsnummer));
        var inArbeit = await alle.CountAsync(k => k.Status == Versionsstatus.InArbeit, ct);
        var freigegeben = await alle.CountAsync(k => k.Status == Versionsstatus.Freigegeben, ct);
        if (status is { } s)
        {
            alle = alle.Where(k => k.Status == s);
        }
        if (!string.IsNullOrWhiteSpace(artikel))
        {
            alle = alle.Where(k => k.Artikel == artikel.Trim());
        }
        if (nummer is not null || anfrage.NurNummern.Count > 0)
        {
            List<int> nummern = nummer is { } n ? [n] : [.. anfrage.NurNummern.Select(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var z) ? z : 0)];
            alle = alle.Where(k => nummern.Contains(k.Nummer));
        }
        var abfrage = Suchtext.Woerter(anfrage.Suche).Aggregate(alle, (q, wort) => q.Where(Suchfilter.InSpalte<KalkulationEintrag>(wort, k => k.Suche)));
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q.Select(k => new
        {
            k.Id,
            Zeile = k.Positionswert == null ? null : new KalkulationUebersicht(k.Id, k.Nummer, k.Bezeichnung, k.Losgroesse, k.HerstellkostenJeStueck!.Value, k.VerkaufspreisJeStueck!.Value,
                k.Version, k.ErstelltAm, k.GeaendertAm, k.Preiseinheit, k.PreisJePreiseinheit!.Value, k.Positionswert.Value, k.Regelwerk, k.SchemaKennung + " " + k.SchemaVersion,
                k.Versionsnummer, k.Status, db.Kalkulationen.Where(j => j.Nummer == k.Nummer && j.Status == Versionsstatus.Freigegeben).Select(j => (int?)j.Versionsnummer).FirstOrDefault(),
                k.Artikel, k.Zeichnungsindex, k.Zeichnungsnummer, k.Kunde),
        }), ct);
        // Nur wenn die Start-Aufgabe für den Altbestand nicht gelaufen ist: fehlende Schnappschüsse dieser Seite rechnen.
        var ohne = seite.Zeilen.Where(z => z.Zeile is null).Select(z => z.Id).ToList();
        var gerechnet = ohne.Count == 0 ? [] : await RechnenAsync(db, ohne, ct);
        return Results.Ok(new Kalkulationsliste(seite.Mit<KalkulationUebersicht>([.. seite.Zeilen.Select(z => z.Zeile ?? gerechnet[z.Id])])) { InArbeit = inArbeit, Freigegeben = freigegeben });
    }

    private static async Task<Dictionary<Guid, KalkulationUebersicht>> RechnenAsync(KalkulationDbContext db, List<Guid> ids, CancellationToken ct)
    {
        var schemata = await Schemabestand.AlleAsync(db, ct);
        var eintraege = await db.Kalkulationen.AsNoTracking().Where(k => ids.Contains(k.Id)).MitZeilen().ToListAsync(ct);
        return eintraege.ToDictionary(k => k.Id, k =>
        {
            var bezug = new Schemabezug(k.SchemaKennung, k.SchemaVersion);
            var s = Altstand(k) ?? Schnappschuss.Aus(Kalkulationsrechnung.Berechne(k.ZuAuftrag(), schemata.GetValueOrDefault(bezug)), bezug, k.GeaendertAm, null);
            return new KalkulationUebersicht(k.Id, k.Nummer, k.Bezeichnung, k.Losgroesse, s.HerstellkostenJeStueck, s.VerkaufspreisJeStueck,
                k.Version, k.ErstelltAm, k.GeaendertAm, s.Preiseinheit, s.PreisJePreiseinheit, s.Positionswert, s.Regelwerk, $"{k.SchemaKennung} {k.SchemaVersion}",
                k.Versionsnummer, k.Status, k.Status == Versionsstatus.Freigegeben ? k.Versionsnummer : null, k.Artikel, k.Zeichnungsindex, k.Zeichnungsnummer, k.Kunde);
        });
    }

    /// <summary>
    /// Auswahl für Arbeitsgänge: nicht gesperrte Arbeitsplätze mit Maschinen- und Lohnsatz; Energie Betrieb/Bereitschaft am
    /// Stichtag (Vorgabe heute, KA02: Anlagedatum der Kalkulation) nur mit Schalter „Energie getrennt“. Ohne Modul Ressourcen
    /// oder Datenbank leer.
    /// </summary>
    private static async Task<IResult> Arbeitsplaetze(HttpContext http, DateOnly? stichtag, CancellationToken ct)
    {
        var dienste = http.RequestServices;
        if (dienste.GetService<IArbeitsplatzAuskunft>() is not { } auskunft || !dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
        {
            return Results.Ok(Array.Empty<ArbeitsplatzAuswahl>());
        }
        if (await PersistenzFilter.PruefeAsync(http) is { } problem)
        {
            return problem;
        }
        var alle = (await auskunft.AlleAsync(ct)).Where(a => !a.Gesperrt).ToList();
        var energie = await Energie(dienste, alle.Where(a => a.EnergieGetrennt).Select(a => a.Nummer).ToList(), stichtag ?? Heute(), ct);
        return Results.Ok(alle.Select(a =>
        {
            var s = Stammsaetze.Aus(a, energie.GetValueOrDefault(a.Nummer));
            return new ArbeitsplatzAuswahl(a.Nummer, a.Bezeichnung, a.Gruppe, a.StundensatzEuro, a.Gesperrt, a.DrehzahlMax, a.AntriebsleistungKw,
                a.WerkzeugwechselS, a.Vorgaben, a.MaschinenstundensatzEuro, a.LohnstundensatzEuro, a.EnergieGetrennt, s.EnergieBetriebEuro, s.EnergieBereitschaftEuro,
                [.. (a.Technologien ?? []).Select(k => Technologie.Finde(k) ?? new Technologie(k, k))]);
        }).ToList());
    }

    internal static DateOnly Heute() => DateOnly.FromDateTime(DateTime.Today);

    internal static async Task<IReadOnlyDictionary<string, EnergieInfo>> Energie(IServiceProvider dienste, List<string> nummern, DateOnly stichtag, CancellationToken ct) =>
        nummern.Count == 0 || dienste.GetService<IEnergieAuskunft>() is not { } auskunft
            ? new Dictionary<string, EnergieInfo>()
            : await auskunft.FuerArbeitsplaetzeAsync(nummern, stichtag, ct);

    /// <summary>Schnappschuss des Altbestands (Regelwerk 1); fehlt er noch (Start-Aufgabe nicht gelaufen), rechnet das eingefrorene Regelwerk ihn aus den unveränderten Altdaten.</summary>
    internal static Schnappschuss? Altstand(KalkulationEintrag k) =>
        k.Regelwerk != Regelwerk1.Nummer ? null : k.LeseSchnappschuss() ?? Regelwerk1.Schnappschuss(k.ZuAuftrag(), k.GeaendertAm);

    private static async Task<IResult> Lesen(Guid id, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct);
        return eintrag is null ? NichtGefunden(id) : Results.Ok(await Detail(eintrag, dienste, ct));
    }

    /// <param name="anfrageposition">Position einer Anfrage, zu der die Kalkulation entsteht; beide werden zusammen gesichert.</param>
    private static async Task<IResult> Anlegen(Kalkulationsauftrag auftrag, Guid? anfrageposition, KalkulationDbContext db, IServiceProvider dienste, Detailtechnologien technologien, CancellationToken ct)
    {
        var (schema, schemafehler) = await Schemabestand.FuerSichernAsync(db, auftrag?.Schema, null, ct);
        if (schemafehler is not null)
        {
            return Schemabestand.Problem(schemafehler);
        }
        if (auftrag is null)
        {
            return Pruefe(null, technologien, schema)!;
        }
        var (ergaenzt, unvollstaendig) = await TeilUndMaterialAsync(auftrag, null, dienste, ct);
        if (unvollstaendig is not null)
        {
            return unvollstaendig;
        }
        auftrag = ergaenzt!;
        if (await FremdAsync(auftrag, null, db, dienste, ct) is { } lieferant)
        {
            return lieferant;
        }
        auftrag = await Fremdpreisstamm.HerkunftAsync(db, auftrag, null, ct);
        var (mitTeilen, teile) = await Unterteilbestand.VorbereitenAsync(db, auftrag, null, null, ct);
        if (teile is not null)
        {
            return teile;
        }
        auftrag = mitTeilen!;
        if (Pruefe(auftrag, technologien, schema) is { } fehler)
        {
            return fehler;
        }
        if (await ZuschlaegeGesperrtAsync(auftrag!, null, dienste, ct) is { } gesperrt)
        {
            return gesperrt;
        }
        var (vorbereitet, problem) = await Zuordnen(auftrag!, null, Heute(), dienste, ct);
        if (problem is not null)
        {
            return problem;
        }

        if (anfrageposition is { } vorab && (await Kalkulationsbezug.FuerNeueAsync(db, vorab, vorbereitet!.Teil?.Artikel, dienste, ct)).Problem is { } unpassend)
        {
            return unpassend;
        }

        var ich = anfrageposition is null ? default : await Kalkulationsbezug.IchAsync(dienste, ct);

        // Laufende Nummer je Mandant aus dem Nummernkreis; der eindeutige Index bleibt als Sicherung (z. B. Kreis zurückgesetzt).
        var nummern = dienste.GetRequiredService<INummernkreise>();
        for (var versuch = 1; ; versuch++)
        {
            var jetzt = DateTimeOffset.UtcNow;
            var naechste = checked((int)(await nummern.NaechsteAsync(KalkulationNummernbestand.Kreis, ct)).Laufnummer);
            var eintrag = new KalkulationEintrag { Id = Guid.CreateVersion7(), Nummer = naechste, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
            eintrag.Sichern(vorbereitet!, schema!, jetzt, Benutzer(dienste));
            db.Kalkulationen.Add(eintrag);
            if (anfrageposition is { } id)
            {
                var (position, inzwischen) = await Kalkulationsbezug.FuerNeueAsync(db, id, vorbereitet!.Teil?.Artikel, dienste, ct);
                if (inzwischen is not null)
                {
                    return inzwischen;
                }
                if (position!.Kalkulation is { } vorhanden)
                {
                    return AnfrageAntworten.Gesperrt($"Position {position.Position} hat inzwischen Kalkulation {vorhanden}. Bitte neu laden.");
                }
                await Kalkulationsbezug.AnhaengenAsync(db, position, naechste, ich, ct);
            }
            var (transaktion, veraltet) = await Unterteilbestand.SperrenAsync(db, vorbereitet!, null, naechste, ct);
            if (veraltet is not null)
            {
                return veraltet;
            }
            try
            {
                await using (transaktion)
                {
                    await db.SaveChangesAsync(ct);
                    await (transaktion?.CommitAsync(ct) ?? Task.CompletedTask);
                }
                return Results.Created($"/api/kalkulation/{eintrag.Id}", await Detail(eintrag, dienste, ct));
            }
            catch (DbUpdateConcurrencyException)
            {
                return AnfrageAntworten.Konflikt("Die Anfrageposition");
            }
            catch (DbUpdateException ex) when (versuch < 5 && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Nummer schon vergeben (Kreis zurückgesetzt oder Nummer außerhalb des Kreises entstanden): Kreis auf den Bestand ziehen.
                db.ChangeTracker.Clear();
                var hoechste = await db.Kalkulationen.MaxAsync(k => (int?)k.Nummer, ct) ?? 0;
                await nummern.NachziehenAsync(KalkulationNummernbestand.Kreis, hoechste.ToString(CultureInfo.InvariantCulture), ct);
            }
        }
    }

    private static async Task<IResult> Aendern(Guid id, KalkulationAenderung aenderung, KalkulationDbContext db, IServiceProvider dienste, Detailtechnologien technologien, CancellationToken ct)
    {
        if (aenderung?.Auftrag is null)
        {
            return Pruefe(null, technologien, null)!;
        }

        var eintrag = await Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (eintrag.Version != aenderung.Version)
        {
            return Konflikt(eintrag.Version);
        }
        return await Speichern(eintrag, aenderung.Version, aenderung.Auftrag, db, dienste, ct);
    }

    /// <summary>Gemeinsamer Teil von PUT und „Detail speichern“: Arbeitsplatzzuordnung, neue Version, Konflikterkennung.</summary>
    internal static async Task<IResult> Speichern(KalkulationEintrag eintrag, int gelesen, Kalkulationsauftrag auftrag, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (Versionsregeln.Aenderungshindernis(eintrag.Stand) is { } fest)
        {
            return VersionEndpunkte.Unveraenderlich(fest);
        }
        // Position einer Anfrage, die ein anderer bearbeitet: erst übernehmen, nie still überschreiben.
        if (await Kalkulationsbezug.BeimSichernAsync(db, eintrag.Nummer, dienste, ct) is { } fremd)
        {
            return fremd;
        }
        var (vorbereitet, schema, problem) = await VorbereitenAsync(eintrag, auftrag, db, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }

        var (transaktion, veraltet) = await Unterteilbestand.SperrenAsync(db, vorbereitet!, eintrag.ZuAuftrag(), eintrag.Nummer, ct);
        if (veraltet is not null)
        {
            return veraltet;
        }
        try
        {
            await using (transaktion)
            {
                // Die gelesene Version ist das Kriterium im UPDATE ... WHERE version = @alt.
                Uebernehmen(db, eintrag, gelesen, vorbereitet!, schema!, dienste);
                await db.SaveChangesAsync(ct);
                await (transaktion?.CommitAsync(ct) ?? Task.CompletedTask);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        return Results.Ok(await Detail(eintrag, dienste, ct));
    }

    internal static void Uebernehmen(KalkulationDbContext db, KalkulationEintrag eintrag, int gelesen, Kalkulationsauftrag auftrag, Kalkulationsschema schema, IServiceProvider dienste)
    {
        db.Entry(eintrag).Property(k => k.Version).OriginalValue = gelesen;
        var jetzt = DateTimeOffset.UtcNow;
        eintrag.Sichern(auftrag, schema, jetzt, Benutzer(dienste));
        eintrag.Version = gelesen + 1;
        eintrag.GeaendertAm = jetzt;
    }

    /// <summary>Geänderter Auftrag, wie er gesichert würde: Schema, Teil, Material, Rechte, Arbeitsplätze und Fremdpreise geprüft und ergänzt. Ändert nichts.</summary>
    internal static async Task<(Kalkulationsauftrag? Auftrag, Kalkulationsschema? Schema, IResult? Problem)> VorbereitenAsync(
        KalkulationEintrag eintrag, Kalkulationsauftrag auftrag, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        // Ohne Angabe bleibt die Kalkulation auf ihrer Schemaversion (auch wenn sie inzwischen abgelöst ist).
        var bisher = new Schemabezug(eintrag.SchemaKennung, eintrag.SchemaVersion);
        var (schema, schemafehler) = await Schemabestand.FuerSichernAsync(db, auftrag.Schema ?? bisher, bisher, ct);
        if (schemafehler is not null)
        {
            return (null, null, Schemabestand.Problem(schemafehler));
        }
        var (ergaenzt, unvollstaendig) = await TeilUndMaterialAsync(auftrag, eintrag.ZuAuftrag(), dienste, ct);
        if (unvollstaendig is not null)
        {
            return (null, null, unvollstaendig);
        }
        auftrag = ergaenzt!;
        if (await FremdAsync(auftrag, eintrag.ZuAuftrag(), db, dienste, ct) is { } fremdleistung)
        {
            return (null, null, fremdleistung);
        }
        auftrag = await Fremdpreisstamm.HerkunftAsync(db, auftrag, eintrag.ZuAuftrag(), ct);
        var (mitTeilen, teile) = await Unterteilbestand.VorbereitenAsync(db, auftrag, eintrag.ZuAuftrag(), eintrag.Nummer, ct);
        if (teile is not null)
        {
            return (null, null, teile);
        }
        auftrag = mitTeilen!;
        if (Pruefe(auftrag, dienste.GetRequiredService<Detailtechnologien>(), schema) is { } fehler)
        {
            return (null, null, fehler);
        }
        if (await ZuschlaegeGesperrtAsync(auftrag, eintrag.ZuAuftrag(), dienste, ct) is { } gesperrt)
        {
            return (null, null, gesperrt);
        }
        var (vorbereitet, problem) = await Zuordnen(auftrag, eintrag.ZuAuftrag(), Stichtag(eintrag), dienste, ct);
        return problem is null ? (vorbereitet, schema, null) : (null, null, problem);
    }

    /// <summary>Neue Verweise auf Lieferant und Fremdleistungsart müssen im Stamm stehen; was die Kalkulation schon hatte, bleibt gültig.</summary>
    private static async Task<IResult?> FremdAsync(Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var alt = (bisher?.Arbeitsgaenge ?? []).Select(a => a.Fremd).OfType<Fremdbezug>().ToList();
        foreach (var ag in (auftrag.Arbeitsgaenge ?? []).Where(a => a?.Fremd is not null))
        {
            var f = ag.Fremd!;
            if (f.Lieferantennummer is { } nr && alt.All(a => a.Lieferantennummer != nr)
                && (nr.Length > FremdleistungspreisEintrag.NummerMaxLaenge || (dienste.GetService<ILieferantenAuskunft>() is { } auskunft && await auskunft.LesenAsync(nr, ct) is null)))
            {
                return Schemabestand.Problem($"Arbeitsgang {ag.Nummer}: Den Lieferanten {nr} gibt es im Partnerstamm nicht.");
            }
            if (f.Art is { } art && alt.All(a => a.Art != art) && !await db.Fremdleistungsarten.AnyAsync(a => a.Kennung == art, ct))
            {
                return Schemabestand.Problem($"Arbeitsgang {ag.Nummer}: Die Fremdleistung {art} gibt es in KA12 nicht.");
            }
        }
        return null;
    }

    /// <summary>Artikel, Index und Kunde prüfen, Materialpositionen aus dem Stamm ergänzen; Meldungen stehen am Feld.</summary>
    private static async Task<(Kalkulationsauftrag? Auftrag, IResult? Problem)> TeilUndMaterialAsync(Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, IServiceProvider dienste, CancellationToken ct)
    {
        // Fehlt die Angabe beim Ändern ganz, bleibt der Bezug (Aufrufer aus der Zeit vor den Artikeln, „Detail speichern“).
        var (teil, fehler) = await Materialstamm.TeilAsync(auftrag.Teil ?? bisher?.Teil, bisher?.Teil, dienste, ct);
        if (fehler is not null)
        {
            return (null, Results.ValidationProblem(fehler, title: "Kalkulation nicht möglich", detail: string.Join(" ", fehler.Values.Select(v => v[0]))));
        }
        if (Staffelregeln.Pruefe(auftrag.Losgroesse, auftrag.Staffelmengen?.ToList()) is { } staffel)
        {
            return (null, Results.ValidationProblem(new Dictionary<string, string[]> { ["staffelmengen"] = [staffel] }, title: "Kalkulation nicht möglich", detail: staffel));
        }
        var (mitMaterial, material) = await Materialstamm.ErgaenzenAsync(auftrag with { Teil = teil }, bisher, sichern: true, dienste, ct);
        return material is null
            ? (mitMaterial, null)
            : (null, Results.ValidationProblem(new Dictionary<string, string[]> { ["materialpositionen"] = [material] }, title: "Kalkulation nicht möglich", detail: material));
    }

    /// <summary>403 mit Klartext, wenn Zuschläge, Gewinn oder Schema geändert sind und das Recht dafür fehlt; nichts wird still verworfen.</summary>
    private static async Task<IResult?> ZuschlaegeGesperrtAsync(Kalkulationsauftrag neu, Kalkulationsauftrag? bisher, IServiceProvider dienste, CancellationToken ct) =>
        Zuschlagsrecht.Aenderung(neu, bisher) is not { } was || await dienste.GetRequiredService<IBerechtigungen>().HatAsync(KalkulationBerechtigungen.ZuschlaegeAendern, ct)
            ? null
            : Endpunktschutz.KeineBerechtigung(dienste, KalkulationBerechtigungen.ZuschlaegeAendern,
                $"Nicht gesichert: {was}. Dafür fehlt das Recht „Zuschläge und Gewinn ändern“ ({KalkulationBerechtigungen.ZuschlaegeAendern}). Die Sätze auf den bisherigen Stand setzen und erneut sichern.");

    private static async Task<IResult> Loeschen(Guid id, int? version, KalkulationDbContext db, HttpContext http, CancellationToken ct)
    {
        var eintrag = await db.Kalkulationen.FirstOrDefaultAsync(k => k.Id == id, ct);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        if (version is { } v && v != eintrag.Version)
        {
            return Konflikt(eintrag.Version);
        }
        if (Versionsregeln.Loeschhindernis(eintrag.Stand) is { } fest)
        {
            return VersionEndpunkte.Unveraenderlich(fest);
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await Unterteilbestand.SperreAsync(db, ct);
        if (await Unterteilbestand.VerwendungAsync(db, eintrag.Nummer, eintrag.Versionsnummer, ct) is { Count: > 0 } verbaut)
        {
            return VersionEndpunkte.Unveraenderlich($"Version {eintrag.Versionsnummer} steckt in Baugruppe {string.Join(", ", verbaut.Select(b => $"{b.Nummer}/{b.Versionsnummer}"))}; erst dort entfernen.");
        }
        var uebrige = await db.Kalkulationen.Where(k => k.Nummer == eintrag.Nummer && k.Id != id).Select(k => k.Status).ToListAsync(ct);
        var letzte = uebrige.Count == 0;
        await Kalkulationsbezug.NachziehenAsync(db, eintrag.Nummer, uebrige, ct);

        db.Kalkulationen.Remove(eintrag);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        // Dokumente hängen an der Nummer und bleiben, solange es noch eine Version gibt.
        if (letzte)
        {
            await KalkulationDokumente.GeloeschtAsync(http.RequestServices, eintrag.Nummer, ct);
        }
        return Results.NoContent();
    }

    private static async Task<IResult> Staffel(Guid id, [FromQuery] int[] losgroessen, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var eintrag = await Laden(db, id, ct);
        if (eintrag is null)
        {
            return NichtGefunden(id);
        }
        try
        {
            var auftrag = eintrag.ZuAuftrag();
            if (!await rechte.HatAsync(KalkulationBerechtigungen.Details, ct) && Staffelregeln.PruefeAnsicht(auftrag.Losgroesse, auftrag.Staffelmengen, losgroessen) is { } grund)
            {
                return Results.Problem(title: "Menge nicht verfügbar", detail: grund, statusCode: StatusCodes.Status400BadRequest);
            }
            var schema = await Schemabestand.LadenAsync(db, auftrag.Schema!, ct);
            return Results.Ok(Kalkulationsrechnung.Staffel(auftrag, losgroessen, schema?.ZuSchema()));
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(title: "Kalkulation nicht möglich", detail: ex.Message.Split(" (Parameter")[0], statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private static async Task<IResult> Aenderungen(Guid id, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        // Nummern werden nach dem Löschen wieder vergeben: nur Einträge ab dem Anlegen der ersten vorhandenen Version.
        var k = await db.Kalkulationen.Where(k => k.Id == id).Select(k => new { k.Nummer, ErstelltAm = db.Kalkulationen.Where(j => j.Nummer == k.Nummer).Min(j => j.ErstelltAm) }).FirstOrDefaultAsync(ct);
        return k is null
            ? NichtGefunden(id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Kalkulation", k.Nummer.ToString(CultureInfo.InvariantCulture), Von: k.ErstelltAm), rechte, ct));
    }

    internal static Task<KalkulationEintrag?> Laden(KalkulationDbContext db, Guid id, CancellationToken ct, bool verfolgen = false)
    {
        var abfrage = db.Kalkulationen.MitZeilen();
        return (verfolgen ? abfrage : abfrage.AsNoTracking()).FirstOrDefaultAsync(k => k.Id == id, ct);
    }

    internal static async Task<GespeicherteKalkulation> Detail(KalkulationEintrag eintrag, IServiceProvider dienste, CancellationToken ct)
    {
        var auftrag = eintrag.ZuAuftrag();
        var nummern = Arbeitsplatzzuordnung.Nummern(auftrag);
        var stamm = await Stamm(dienste, nummern, ct);
        var energie = await Energie(dienste, [.. nummern.Where(n => stamm.TryGetValue(n, out var p) && p.EnergieGetrennt)], Stichtag(eintrag), ct);
        var schnappschuss = Altstand(eintrag) ?? eintrag.LeseSchnappschuss();
        var ergebnis = schnappschuss?.Ergebnis;
        if (ergebnis is null)
        {
            // Altbestand (Regelwerk 1) oder noch ohne Schnappschuss: mit dem Schema der Kalkulation neu rechnen.
            var db = dienste.GetRequiredService<KalkulationDbContext>();
            ergebnis = Kalkulationsrechnung.Berechne(auftrag, (await Schemabestand.LadenAsync(db, auftrag.Schema!, ct))?.ZuSchema());
        }
        var bestand = dienste.GetRequiredService<KalkulationDbContext>();
        return new(
            eintrag.Id, eintrag.Nummer, eintrag.MandantNummer, eintrag.Version, eintrag.ErstelltAm, eintrag.GeaendertAm,
            auftrag, ergebnis, Arbeitsplatzzuordnung.Abgleichen(auftrag, stamm, energie), eintrag.Regelwerk, schnappschuss,
            await VersionEndpunkte.AngabenAsync(eintrag, schnappschuss, dienste, ct), await VersionEndpunkte.TeilhinweisAsync(auftrag.Teil, dienste, ct),
            await VersionEndpunkte.MaterialabgleichAsync(auftrag, dienste, ct), await Fremdpreisstamm.AbgleichenAsync(bestand, auftrag, dienste, ct),
            await Unterteilbestand.AbgleichenAsync(bestand, auftrag, ct), await Unterteilbestand.VerwendungAsync(bestand, eintrag.Nummer, null, ct));
    }

    internal static string Benutzer(IServiceProvider dienste) => dienste.GetService<IAktuellerBenutzer>()?.Name ?? Systemkontext.Benutzername;

    /// <summary>Stichtag der Energiepreise einer Kalkulation: ihr Anlagedatum (Annahme, Konzept 3.4).</summary>
    private static DateOnly Stichtag(KalkulationEintrag eintrag) => DateOnly.FromDateTime(eintrag.ErstelltAm.UtcDateTime);

    internal static async Task<IReadOnlyDictionary<string, ArbeitsplatzInfo>> Stamm(IServiceProvider dienste, IReadOnlyList<string> nummern, CancellationToken ct) =>
        nummern.Count == 0 || dienste.GetService<IArbeitsplatzAuskunft>() is not { } auskunft
            ? new Dictionary<string, ArbeitsplatzInfo>()
            : await auskunft.LesenAsync(nummern, ct);

    /// <summary>Satzübernahme und Prüfung gegen den Arbeitsplatzstamm (siehe <see cref="Arbeitsplatzzuordnung.FuerSichern"/>).</summary>
    private static async Task<(Kalkulationsauftrag? Auftrag, IResult? Problem)> Zuordnen(Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, DateOnly stichtag, IServiceProvider dienste, CancellationToken ct)
    {
        var stamm = await Stamm(dienste, Arbeitsplatzzuordnung.Nummern(auftrag, bisher), ct);
        var energie = await Energie(dienste, [.. stamm.Values.Where(p => p.EnergieGetrennt).Select(p => p.Nummer)], stichtag, ct);
        var (vorbereitet, grund) = Arbeitsplatzzuordnung.FuerSichern(auftrag, bisher, stamm, energie);
        return grund is null
            ? (vorbereitet, null)
            : (null, Results.Problem(title: "Kalkulation nicht möglich", detail: grund, statusCode: StatusCodes.Status400BadRequest));
    }

    /// <summary>Formale Prüfung und Probeberechnung mit dem Schema: gespeichert wird nur, was sich rechnen lässt.</summary>
    internal static IResult? Pruefe(Kalkulationsauftrag? auftrag, Detailtechnologien technologien, Kalkulationsschema? schema)
    {
        string? grund = auftrag switch
        {
            null => "Der Kalkulationsauftrag fehlt.",
            { Bezeichnung: null or { Length: 0 } } => "Die Bezeichnung fehlt.",
            { Bezeichnung.Length: > KalkulationEintrag.BezeichnungMaxLaenge } => $"Die Bezeichnung ist länger als {KalkulationEintrag.BezeichnungMaxLaenge} Zeichen.",
            { Arbeitsgaenge: null } or { Einmalkosten: null } or { Saetze: null } => "Arbeitsgänge, Einmalkosten und Sätze müssen angegeben sein (Listen dürfen leer sein).",
            _ when auftrag.Arbeitsgaenge.Any(a => a is null || string.IsNullOrEmpty(a.Nummer) || a.Nummer.Length > 20 || string.IsNullOrEmpty(a.Bezeichnung) || a.Bezeichnung.Length > 200)
                => "Jeder Arbeitsgang braucht eine Nummer (bis 20 Zeichen) und eine Bezeichnung (bis 200 Zeichen).",
            _ when auftrag.Materialpositionen is { Count: > KalkulationEintrag.MaterialpositionenMax }
                => $"Höchstens {KalkulationEintrag.MaterialpositionenMax} Materialpositionen.",
            _ when auftrag.Materialpositionen?.Any(p => p is null || p.Bezeichnung?.Length > KalkulationEintrag.BezeichnungMaxLaenge || p.Gewichtsweg?.Length > 300) == true
                => $"Die Bezeichnung einer Materialposition darf höchstens {KalkulationEintrag.BezeichnungMaxLaenge} Zeichen haben.",
            _ when auftrag.Arbeitsgaenge.Any(a => a.Fremd?.Lieferant is { Length: > 200 })
                => "Der Lieferant eines Fremdarbeitsgangs darf höchstens 200 Zeichen lang sein.",
            _ when auftrag.Einmalkosten.Any(e => e is null || string.IsNullOrWhiteSpace(e.Bezeichnung) || e.Bezeichnung.Length > 200 || e.Betriebsmittel is { Length: > 200 })
                => "Jede Einmalkostenposition braucht eine Bezeichnung (bis 200 Zeichen).",
            _ when auftrag.Arbeitsgaenge.Select(a => Detailrechner.PruefeFormal(a.Detail, technologien)).FirstOrDefault(g => g is not null) is { } detail
                => detail,
            _ when auftrag.Arbeitsgaenge.Select(a => Kostenbausteine.PruefeFormal(a.Baustein) is { } g ? $"Arbeitsgang {a.Nummer}: {g}" : null).FirstOrDefault(g => g is not null) is { } baustein
                => baustein,
            _ => null,
        };

        if (grund is null)
        {
            try
            {
                Kalkulationsrechnung.Berechne(auftrag!, schema);
            }
            catch (ArgumentException ex)
            {
                grund = ex.Message.Split(" (Parameter")[0];
            }
        }

        return grund is null
            ? null
            : Results.Problem(title: "Kalkulation nicht möglich", detail: grund, statusCode: StatusCodes.Status400BadRequest);
    }

    internal static IResult NichtGefunden(Guid id) =>
        Results.Problem(title: "Kalkulation nicht gefunden", detail: $"Keine Kalkulation {id} für diesen Mandanten.", statusCode: StatusCodes.Status404NotFound);

    internal static IResult Konflikt(int? aktuelleVersion) =>
        Results.Problem(
            title: "Kalkulation wurde inzwischen geändert",
            detail: aktuelleVersion is { } v
                ? $"Aktuelle Version ist {v}. Bitte neu laden und die Änderung erneut vornehmen."
                : "Die Kalkulation wurde gleichzeitig geändert oder gelöscht. Bitte neu laden.",
            statusCode: StatusCodes.Status409Conflict);
}
