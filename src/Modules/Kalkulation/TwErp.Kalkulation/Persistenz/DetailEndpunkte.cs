using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Ressourcen.Contracts;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Live rechnen ohne Speichern; <paramref name="Arbeitsplatz"/> liefert die Maschinenparameter.</summary>
public sealed record DetailBerechnung(string? Arbeitsplatz, Detailauftrag? Detail);

/// <summary>Detail eines Arbeitsgangs einer gespeicherten Kalkulation, neu gerechnet mit aktuellem Stamm und Tabelle.</summary>
/// <param name="Abweichung">Zeiten kommen aus dem Detail (nicht übersteuert), die Neuberechnung ergibt aber andere tr/te.</param>
public sealed record ArbeitsgangDetail(
    string Arbeitsgang,
    string Bezeichnung,
    string? Arbeitsplatz,
    decimal RuestzeitMin,
    decimal StueckzeitMin,
    bool ZeitenUebersteuert,
    int Version,
    Detailauftrag? Detail,
    Detailergebnis? Ergebnis,
    bool Abweichung);

/// <summary>Detail eines Arbeitsgangs speichern; mit <paramref name="Uebernehmen"/> gehen tr/te in den Arbeitsgang.</summary>
public sealed record DetailSpeichern(int Version, Detailauftrag? Detail, bool Uebernehmen = true);

/// <summary>Zeile der Schnittwerttabelle für Pflegeseite und API.</summary>
public sealed record SchnittwertZeile(
    Guid Id,
    string Werkstoffgruppe,
    string Bearbeitung,
    string BearbeitungBezeichnung,
    string Technologie,
    string Schneidstoff,
    decimal VcMMin,
    decimal? FMmU,
    decimal? ApMm,
    decimal? FzMm,
    int? Zaehne,
    decimal? AeProzent,
    string Herkunft,
    string? Hinweis,
    int Version,
    DateTimeOffset GeaendertAm);

/// <summary>Eigene Werte für eine Zeile; die Herkunft wird „Firma“.</summary>
public sealed record SchnittwertAenderung(decimal? VcMMin, decimal? FMmU, decimal? ApMm, decimal? FzMm, int? Zaehne, decimal? AeProzent, string? Hinweis, int Version);

public sealed record Bausteinvorlage(Guid Id, string Name, IReadOnlyList<Elementeingabe> Elemente, int Version);

public sealed record BausteinvorlageEingabe(string? Name, IReadOnlyList<Elementeingabe>? Elemente);

/// <summary>Stammlisten der Zerspanung (Schnittwerttabelle, KA11): Werkstoffgruppen, Schneidstoffe, Bearbeitungen.</summary>
/// <param name="Elementtypen">Sicht auf die Technologie Drehen; veraltet, ersetzt durch <c>/detail/technologien</c>.</param>
/// <param name="Regelwerk">Regelwerk des Drehens; veraltet wie <paramref name="Elementtypen"/>.</param>
public sealed record DetailStamm(
    IReadOnlyList<Werkstoffgruppe> Werkstoffgruppen,
    IReadOnlyList<string> Schneidstoffe,
    IReadOnlyList<Bearbeitung> Bearbeitungen,
    IReadOnlyList<Elementtypinfo> Elementtypen,
    int Regelwerk);

/// <summary>Zeile einer Richtwerttabelle für Pflegeseite und API; Spalten und Überschriften stehen in <c>/detail/technologien</c>.</summary>
public sealed record RichtwertAusgabe(
    Guid Id,
    string Technologie,
    string Tabelle,
    IReadOnlyList<string> Schluessel,
    IReadOnlyDictionary<string, decimal> Werte,
    string Herkunft,
    string? Hinweis,
    int Version,
    DateTimeOffset GeaendertAm);

/// <summary>Eigene Werte für eine Richtwertzeile (alle Spalten der Tabelle); die Herkunft wird „Firma“.</summary>
public sealed record RichtwertAenderung(IReadOnlyDictionary<string, decimal?>? Werte, string? Hinweis, int Version);

/// <summary>
/// Detailkalkulation unter <c>/api/kalkulation</c>: Technologien, Stammlisten und Rechnen ohne Datenbank; Detail je Arbeitsgang,
/// Schnittwert- und Richtwerttabellen und Bausteinbibliothek mit Datenbank (sonst 503).
/// </summary>
internal static class DetailEndpunkte
{
    public static void MapDetailkalkulation(this RouteGroupBuilder api)
    {
        // Katalog der Technologien; mit Baustein samt Kopffeldern, Gliederung, Elementen und Tabellen (daraus zeichnet die Oberfläche).
        api.MapGet("/detail/technologien", (Detailtechnologien technologien) => Results.Ok(technologien.Beschreibungen())).Berechtigung(KalkulationBerechtigungen.Sehen);
        api.MapGet("/detail/stamm", (Detailtechnologien technologien) =>
            Results.Ok(new DetailStamm(Schnittwerte.Werkstoffgruppen, Schnittwerte.Schneidstoffe, Schnittwerte.Bearbeitungen, Drehelemente(technologien), Drehtechnologie.Formelstand)))
            .Berechtigung(KalkulationBerechtigungen.Sehen);
        // Bleibt eine Version lang als Sicht auf Drehen bestehen.
        api.MapGet("/detail/elementtypen", (Detailtechnologien technologien) => Results.Ok(Drehelemente(technologien))).Berechtigung(KalkulationBerechtigungen.Sehen);
        api.MapPost("/detail/berechnen", Berechnen).Berechtigung(KalkulationBerechtigungen.Sehen);

        var db = api.MapGroup("").ErfordertDatenbankUndMandant();
        db.MapGet("/{id:guid}/arbeitsgaenge/{nummer}/detail", Lesen).Berechtigung(KalkulationBerechtigungen.Sehen);
        db.MapPut("/{id:guid}/arbeitsgaenge/{nummer}/detail", Speichern).Berechtigung(KalkulationBerechtigungen.Aendern);
        db.MapGet("/schnittwerte", SchnittwerteListe).Berechtigung(KalkulationBerechtigungen.SchnittwerteSehen);
        db.MapPut("/schnittwerte/{id:guid}", SchnittwertAendern).Berechtigung(KalkulationBerechtigungen.SchnittwerteAendern);
        db.MapGet("/richtwerte", RichtwerteListe).Berechtigung(KalkulationBerechtigungen.SchnittwerteSehen);
        db.MapPut("/richtwerte/{id:guid}", RichtwertAendern).Berechtigung(KalkulationBerechtigungen.SchnittwerteAendern);
        db.MapPost("/schnittwerte/richtwerte", RichtwerteUebernehmen).Berechtigung(KalkulationBerechtigungen.SchnittwerteAendern);
        db.MapGet("/detail/vorlagen", Vorlagen).Berechtigung(KalkulationBerechtigungen.VorlagenSehen);
        db.MapPost("/detail/vorlagen", VorlageAnlegen).Berechtigung(KalkulationBerechtigungen.VorlagenAendern);
        db.MapDelete("/detail/vorlagen/{id:guid}", VorlageLoeschen).Berechtigung(KalkulationBerechtigungen.VorlagenAendern);
    }

    private static IReadOnlyList<Elementtypinfo> Drehelemente(Detailtechnologien technologien) => technologien.Finde(Drehtechnologie.Schluessel)?.Elemente.Beschreibungen() ?? [];

    private static IResult Ungueltig(string grund) =>
        Results.Problem(title: "Detailkalkulation nicht möglich", detail: grund, statusCode: StatusCodes.Status400BadRequest);

    private static async Task<IResult> Berechnen(DetailBerechnung? anfrage, HttpContext http, Detailtechnologien technologien, CancellationToken ct)
    {
        if (anfrage?.Detail is not { } detail)
        {
            return Ungueltig("Die Detailkalkulation fehlt.");
        }
        if (Detailrechner.PruefeFormal(detail, technologien) is { } grund)
        {
            return Ungueltig(grund);
        }
        var (maschine, quelle) = await QuellenAsync(http, anfrage.Arbeitsplatz, ct);
        return Results.Ok(Detailrechner.Berechne(detail, maschine, quelle, technologien));
    }

    /// <summary>Maschinenparameter und Technologien (über den Vertrag des Moduls Ressourcen), Schnitt- und Richtwerte des Mandanten; ohne Datenbank Richtwerte.</summary>
    internal static async Task<(Maschinendaten Maschine, IRichtwertquelle Quelle)> QuellenAsync(HttpContext http, string? arbeitsplatz, CancellationToken ct)
    {
        var dienste = http.RequestServices;
        var technologien = dienste.GetRequiredService<Detailtechnologien>().Alle;
        if (!dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert || await PersistenzFilter.PruefeAsync(http) is not null)
        {
            return (Maschinendaten.Keine, new Richtwertbestand(Schnittwerte.Richtwertquelle, technologien: technologien));
        }
        var db = dienste.GetRequiredService<KalkulationDbContext>();
        var zeilen = await db.Schnittwerte.AsNoTracking().ToListAsync(ct);
        var richtwerte = await db.Richtwerte.AsNoTracking().ToListAsync(ct);
        var quelle = new Richtwertbestand(new Schnittwerttabelle(zeilen.Select(z => z.ZuDomain()), Schnittwerte.Richtwertquelle), richtwerte.Select(r => r.ZuDomain()), technologien);
        var maschine = Maschinendaten.Keine;
        var nummer = arbeitsplatz?.Trim();
        if (!string.IsNullOrEmpty(nummer) && dienste.GetService<IArbeitsplatzAuskunft>() is { } auskunft
            && (await auskunft.LesenAsync([nummer], ct)).TryGetValue(nummer, out var platz))
        {
            var v = platz.Vorgaben;
            maschine = new Maschinendaten(platz.DrehzahlMax, platz.AntriebsleistungKw, platz.WerkzeugwechselS, $"Arbeitsplatz {platz.Nummer}",
                v is null ? null : new Arbeitsplatzvorgaben(v.VerteilzeitProzent, v.GrundruestzeitMin, v.RuestzeitJeWerkzeugMin, v.WerkstueckwechselS, v.NebenzeitJeSchnittS, v.Kalibrierfaktor),
                platz.Technologien, platz.Arbeitsraum?.VorschubMaxMmMin,
                platz.Arbeitsraum is { } raum ? new Arbeitsraum(raum.VerfahrwegXMm, raum.VerfahrwegYMm, raum.VerfahrwegZMm, raum.VakuumLaengeMm, raum.VakuumBreiteMm) : null);
        }
        return (maschine, quelle);
    }

    private static async Task<IResult> Lesen(Guid id, string nummer, HttpContext http, KalkulationDbContext db, Detailtechnologien technologien, CancellationToken ct)
    {
        var eintrag = await KalkulationEndpunkte.Laden(db, id, ct);
        if (eintrag is null)
        {
            return KalkulationEndpunkte.NichtGefunden(id);
        }
        var ag = eintrag.ZuAuftrag().Arbeitsgaenge.FirstOrDefault(a => a.Nummer == nummer);
        if (ag is null)
        {
            return AgFehlt(nummer);
        }
        Detailergebnis? ergebnis = null;
        if (ag.Detail is { } detail)
        {
            var (maschine, quelle) = await QuellenAsync(http, ag.Arbeitsplatz, ct);
            ergebnis = Detailrechner.Berechne(detail, maschine, quelle, technologien);
        }
        var abweichung = ergebnis is { Rechenbar: true } && !ag.ZeitenUebersteuert && (ergebnis.TeMin != ag.StueckzeitMin || ergebnis.TrMin != ag.RuestzeitMin);
        return Results.Ok(new ArbeitsgangDetail(ag.Nummer, ag.Bezeichnung, ag.Arbeitsplatz, ag.RuestzeitMin, ag.StueckzeitMin, ag.ZeitenUebersteuert, eintrag.Version, ag.Detail, ergebnis, abweichung));
    }

    private static async Task<IResult> Speichern(Guid id, string nummer, DetailSpeichern? eingabe, HttpContext http, KalkulationDbContext db, Detailtechnologien technologien, CancellationToken ct)
    {
        if (eingabe is null)
        {
            return Ungueltig("Version und Detail fehlen.");
        }
        if (Detailrechner.PruefeFormal(eingabe.Detail, technologien) is { } grund)
        {
            return Ungueltig(grund);
        }
        var eintrag = await KalkulationEndpunkte.Laden(db, id, ct, verfolgen: true);
        if (eintrag is null)
        {
            return KalkulationEndpunkte.NichtGefunden(id);
        }
        if (eintrag.Version != eingabe.Version)
        {
            return KalkulationEndpunkte.Konflikt(eintrag.Version);
        }
        var auftrag = eintrag.ZuAuftrag();
        var index = auftrag.Arbeitsgaenge.ToList().FindIndex(a => a.Nummer == nummer);
        if (index < 0)
        {
            return AgFehlt(nummer);
        }

        var ag = auftrag.Arbeitsgaenge[index];
        Domain.Arbeitsgang neu;
        if (eingabe.Detail is not { } detail)
        {
            neu = ag with { Detail = null, ZeitenUebersteuert = false };
        }
        else if (eingabe.Uebernehmen)
        {
            var (maschine, quelle) = await QuellenAsync(http, ag.Arbeitsplatz, ct);
            var ergebnis = Detailrechner.Berechne(detail, maschine, quelle, technologien);
            if (!ergebnis.Rechenbar)
            {
                return Ungueltig($"Nicht übernommen: {string.Join(" ", ergebnis.Meldungen.Where(m => m.Schwere == Schwere.Fehler).Select(m => m.Position is { } p ? $"Element {p}: {m.Text}" : m.Text))}");
            }
            // Bedienanteil nur, wenn die Technologie Maschinen- und Personenzeit trennt; sonst bleibt der des Arbeitsgangs.
            neu = ag with
            {
                Detail = detail with { Regelwerk = ergebnis.Regelwerk },
                RuestzeitMin = ergebnis.TrMin,
                StueckzeitMin = ergebnis.TeMin,
                Bedienanteil = ergebnis.Bedienanteil ?? ag.Bedienanteil,
                ZeitenUebersteuert = false,
            };
        }
        else
        {
            neu = ag with { Detail = detail };
        }
        var liste = auftrag.Arbeitsgaenge.ToList();
        liste[index] = neu;
        return await KalkulationEndpunkte.Speichern(eintrag, eingabe.Version, auftrag with { Arbeitsgaenge = liste }, db, http.RequestServices, ct);
    }

    private static IResult AgFehlt(string nummer) =>
        Results.Problem(title: "Arbeitsgang nicht gefunden", detail: $"Die Kalkulation hat keinen Arbeitsgang {nummer}.", statusCode: StatusCodes.Status404NotFound);

    // ---------- Schnittwerttabelle ----------

    private static SchnittwertZeile Zeile(SchnittwertEintrag s)
    {
        var b = Schnittwerte.FindeBearbeitung(s.Bearbeitung);
        return new(s.Id, s.Werkstoffgruppe, s.Bearbeitung, b?.Bezeichnung ?? s.Bearbeitung, b?.Technologie ?? "", s.Schneidstoff,
            s.VcMMin, s.FMmU, s.ApMm, s.FzMm, s.Zaehne, s.AeProzent, s.Herkunft, s.Hinweis, s.Version, s.GeaendertAm);
    }

    private static async Task<IResult> SchnittwerteListe(string? werkstoffgruppe, string? schneidstoff, KalkulationDbContext db, CancellationToken ct)
    {
        var abfrage = db.Schnittwerte.AsNoTracking();
        // Gespeichert werden Großbuchstaben (P, HM); die Abfrage darf klein schreiben.
        var gruppe = werkstoffgruppe?.Trim().ToUpperInvariant();
        var stoff = schneidstoff?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(gruppe))
        {
            abfrage = abfrage.Where(s => s.Werkstoffgruppe == gruppe);
        }
        if (!string.IsNullOrEmpty(stoff))
        {
            abfrage = abfrage.Where(s => s.Schneidstoff == stoff);
        }
        var reihenfolge = Schnittwerte.Bearbeitungen.Select((b, i) => (b.Kennung, i)).ToDictionary(x => x.Kennung, x => x.i);
        var zeilen = (await abfrage.ToListAsync(ct))
            .OrderBy(s => s.Werkstoffgruppe, StringComparer.Ordinal)
            .ThenBy(s => s.Schneidstoff, StringComparer.Ordinal)
            .ThenBy(s => reihenfolge.GetValueOrDefault(s.Bearbeitung, 99))
            .Select(Zeile);
        return Results.Ok(zeilen.ToList());
    }

    private static async Task<IResult> SchnittwertAendern(Guid id, SchnittwertAenderung? e, KalkulationDbContext db, CancellationToken ct)
    {
        var s = await db.Schnittwerte.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Results.Problem(title: "Schnittwert nicht gefunden", detail: $"Schnittwert {id} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);
        }
        if (e is null)
        {
            return Ungueltig("Die Werte fehlen.");
        }
        if (s.Version != e.Version)
        {
            return KalkulationEndpunkte.Konflikt(s.Version);
        }
        var fehler = new Dictionary<string, string[]>();
        void Pruefe(string feld, decimal? wert, decimal min, decimal max, string text, bool pflicht = false)
        {
            if ((pflicht && wert is null) || wert is { } w && (w < min || w > max))
            {
                fehler[feld] = [text];
            }
        }
        Pruefe("vcMMin", e.VcMMin, 1m, 2000m, "vc muss zwischen 1 und 2.000 m/min liegen.", pflicht: true);
        Pruefe("fMmU", e.FMmU, 0.001m, 5m, "f muss zwischen 0,001 und 5 mm liegen (oder leer).");
        Pruefe("apMm", e.ApMm, 0.01m, 50m, "ap muss zwischen 0,01 und 50 mm liegen (oder leer).");
        Pruefe("fzMm", e.FzMm, 0.001m, 2m, "fz muss zwischen 0,001 und 2 mm liegen (oder leer).");
        Pruefe("zaehne", e.Zaehne, 1m, 100m, "z muss zwischen 1 und 100 liegen (oder leer).");
        Pruefe("aeProzent", e.AeProzent, 1m, 100m, "ae muss zwischen 1 und 100 % liegen (oder leer).");
        if (e.Hinweis?.Length > 200)
        {
            fehler["hinweis"] = ["Der Hinweis hat höchstens 200 Zeichen."];
        }
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler, detail: string.Join(" ", fehler.Values.Select(v => v[0])), title: "Schnittwert ungültig");
        }

        db.Entry(s).Property(x => x.Version).OriginalValue = e.Version;
        s.VcMMin = e.VcMMin!.Value;
        s.FMmU = e.FMmU;
        s.ApMm = e.ApMm;
        s.FzMm = e.FzMm;
        s.Zaehne = e.Zaehne;
        s.AeProzent = e.AeProzent;
        s.Hinweis = string.IsNullOrWhiteSpace(e.Hinweis) ? null : e.Hinweis.Trim();
        s.Herkunft = Schnittwerte.HerkunftFirma;
        s.GeaendertAm = DateTimeOffset.UtcNow;
        s.Version = e.Version + 1;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return KalkulationEndpunkte.Konflikt(null);
        }
        return Results.Ok(Zeile(s));
    }

    private static async Task<IResult> RichtwerteUebernehmen(KalkulationDbContext db, Detailtechnologien technologien, CancellationToken ct)
    {
        var (schnitt, schnittVorhanden) = await KalkulationDemodaten.SchnittwerteAsync(db, db.MandantNummer, ct);
        var (richt, richtVorhanden) = await KalkulationDemodaten.RichtwerteAsync(db, technologien, db.MandantNummer, ct);
        return Results.Ok(new { angelegt = schnitt + richt, vorhanden = schnittVorhanden + richtVorhanden, schnittwerte = schnitt + schnittVorhanden });
    }

    // ---------- Richtwerttabellen der Technologien ----------

    private static RichtwertAusgabe Zeile(RichtwertEintrag r)
    {
        var d = r.ZuDomain();
        return new(r.Id, d.Technologie, d.Tabelle, d.Schluessel, d.Werte, d.Herkunft, d.Hinweis, r.Version, r.GeaendertAm);
    }

    private static async Task<IResult> RichtwerteListe(string? technologie, string? tabelle, KalkulationDbContext db, Detailtechnologien technologien, CancellationToken ct)
    {
        var zeilen = await db.Richtwerte.AsNoTracking()
            .Where(r => (technologie == null || r.Technologie == technologie) && (tabelle == null || r.Tabelle == tabelle))
            .OrderBy(r => r.Technologie).ThenBy(r => r.Tabelle).ThenBy(r => r.Schluessel1).ThenBy(r => r.Schluessel2).ThenBy(r => r.Schluessel3).ThenBy(r => r.Schluessel4)
            .ToListAsync(ct);
        // Fachliche Reihenfolge der Definition („bis 3 mm“ vor „bis 10 mm“); eigene Zeilen dahinter.
        var reihenfolge = Richtwertbestand.Mitgeliefert(technologien.Alle).Select((z, i) => (Schluessel: Richtwertbestand.Schluessel(z), i)).ToDictionary(x => x.Schluessel, x => x.i, StringComparer.OrdinalIgnoreCase);
        return Results.Ok(zeilen.OrderBy(r => reihenfolge.GetValueOrDefault(Richtwertbestand.Schluessel(r.ZuDomain()), int.MaxValue)).Select(Zeile).ToList());
    }

    /// <summary>Grenzen und Spalten kommen aus der Definition der Technologie; Feldfehler heißen wie die Spalte.</summary>
    private static async Task<IResult> RichtwertAendern(Guid id, RichtwertAenderung? e, KalkulationDbContext db, Detailtechnologien technologien, CancellationToken ct)
    {
        var r = await db.Richtwerte.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return Results.Problem(title: "Richtwert nicht gefunden", detail: $"Richtwert {id} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);
        }
        if (e?.Werte is not { } werte)
        {
            return Ungueltig("Die Werte fehlen.");
        }
        if (r.Version != e.Version)
        {
            return KalkulationEndpunkte.Konflikt(r.Version);
        }
        if (technologien.Finde(r.Technologie)?.Tabellen.FirstOrDefault(t => t.Kennung == r.Tabelle) is not { } tabelle)
        {
            return Ungueltig(Detailtechnologien.OhneBaustein(r.Technologie));
        }
        var fehler = new Dictionary<string, string[]>();
        foreach (var s in tabelle.Spalten.Where(s => !werte.TryGetValue(s.Name, out var w) || w is not { } x || x < s.Min || x > s.Max || decimal.Round(x, s.Stellen) != x))
        {
            fehler[s.Name] = [$"{s.Bezeichnung} muss zwischen {Elementrechnung.Z(s.Min, 4)} und {Elementrechnung.Z(s.Max, 4)}{(s.Einheit is null ? "" : " " + s.Einheit)} liegen (höchstens {s.Stellen} Nachkommastellen)."];
        }
        if (e.Hinweis?.Length > 200)
        {
            fehler["hinweis"] = ["Der Hinweis hat höchstens 200 Zeichen."];
        }
        if (fehler.Count > 0)
        {
            return Results.ValidationProblem(fehler, detail: string.Join(" ", fehler.Values.Select(v => v[0])), title: "Richtwert ungültig");
        }

        db.Entry(r).Property(x => x.Version).OriginalValue = e.Version;
        r.SetzeWerte(tabelle.Spalten.ToDictionary(s => s.Name, s => werte[s.Name]!.Value));
        r.Hinweis = string.IsNullOrWhiteSpace(e.Hinweis) ? null : e.Hinweis.Trim();
        r.Herkunft = Schnittwerte.HerkunftFirma;
        r.GeaendertAm = DateTimeOffset.UtcNow;
        r.Version = e.Version + 1;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return KalkulationEndpunkte.Konflikt(null);
        }
        return Results.Ok(Zeile(r));
    }

    // ---------- Bausteinbibliothek ----------

    private static async Task<IResult> Vorlagen(KalkulationDbContext db, CancellationToken ct)
    {
        var liste = await db.Bausteinvorlagen.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct);
        return Results.Ok(liste.Select(b => new Bausteinvorlage(b.Id, b.Name, DetailJson.LeseElemente(b.Elemente), b.Version)).Where(b => !KostenbausteinEndpunkte.IstVorlage(b.Elemente)).ToList());
    }

    private static async Task<IResult> VorlageAnlegen(BausteinvorlageEingabe? e, KalkulationDbContext db, Detailtechnologien technologien, CancellationToken ct)
    {
        if (e?.Elemente is not { Count: > 0 } elemente)
        {
            return Ungueltig("Ein Baustein braucht mindestens ein Element.");
        }
        if (Detailrechner.PruefeElemente(elemente, technologien.FindeElement) is { } grund)
        {
            return Ungueltig(grund);
        }
        var (b, problem) = await VorlageSichernAsync(e.Name, elemente, db, ct);
        return problem ?? Results.Created($"/api/kalkulation/detail/vorlagen/{b!.Id}", new Bausteinvorlage(b.Id, b.Name, elemente, b.Version));
    }

    internal static async Task<(BausteinvorlageEintrag? Vorlage, IResult? Problem)> VorlageSichernAsync(string? gewuenscht, IReadOnlyList<Elementeingabe> elemente, KalkulationDbContext db, CancellationToken ct)
    {
        IResult Namensfehler(string text) => Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [text] }, detail: text, title: "Baustein ungültig");
        var name = gewuenscht?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > BausteinvorlageEintrag.NameMaxLaenge)
        {
            return (null, Namensfehler($"Der Name fehlt oder hat mehr als {BausteinvorlageEintrag.NameMaxLaenge} Zeichen."));
        }
        var b = new BausteinvorlageEintrag { Id = Guid.CreateVersion7(), Name = name, Elemente = DetailJson.SchreibeElemente(elemente), GeaendertAm = DateTimeOffset.UtcNow, Version = 1 };
        db.Bausteinvorlagen.Add(b);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return (null, Namensfehler($"Einen Baustein „{name}“ gibt es schon."));
        }
        return (b, null);
    }

    private static async Task<IResult> VorlageLoeschen(Guid id, KalkulationDbContext db, CancellationToken ct)
    {
        var anzahl = await db.Bausteinvorlagen.Where(b => b.Id == id).ExecuteDeleteAsync(ct);
        return anzahl == 0
            ? Results.Problem(title: "Baustein nicht gefunden", detail: $"Baustein {id} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound)
            : Results.NoContent();
    }
}
