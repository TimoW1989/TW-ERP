using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Domain;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>CRUD für Arbeitsplatzgruppen, Schichtmodelle und den Betriebskalender des Mandanten.</summary>
internal static class StammdatenEndpunkte
{
    public static readonly string[] Kalenderarten = ["Feiertag", "Betriebsurlaub"];

    private const string Gruppe = "Arbeitsplatzgruppe";
    private const string Modell = "Schichtmodell";
    private const string Tag = "Kalendertag";

    public static void MapStammdaten(this RouteGroupBuilder api)
    {
        api.MapGet("/gruppen", GruppenListe).Berechtigung(RessourcenBerechtigungen.StammdatenSehen);
        api.MapPost("/gruppen", GruppeAnlegen).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        api.MapPut("/gruppen/{id:guid}", GruppeAendern).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        api.MapDelete("/gruppen/{id:guid}", GruppeLoeschen).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);

        api.MapGet("/schichtmodelle", SchichtmodellListe).Berechtigung(RessourcenBerechtigungen.StammdatenSehen);
        api.MapGet("/schichtmodelle/{id:guid}", SchichtmodellLesen).Berechtigung(RessourcenBerechtigungen.StammdatenSehen);
        api.MapPost("/schichtmodelle", SchichtmodellAnlegen).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        api.MapPut("/schichtmodelle/{id:guid}", SchichtmodellAendern).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        api.MapDelete("/schichtmodelle/{id:guid}", SchichtmodellLoeschen).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);

        api.MapGet("/kalender", KalenderListe).Berechtigung(RessourcenBerechtigungen.KalenderSehen);
        api.MapPost("/kalender", KalendertagAnlegen).Berechtigung(RessourcenBerechtigungen.KalenderAendern);
        api.MapPut("/kalender/{id:guid}", KalendertagAendern).Berechtigung(RessourcenBerechtigungen.KalenderAendern);
        api.MapDelete("/kalender/{id:guid}", KalendertagLoeschen).Berechtigung(RessourcenBerechtigungen.KalenderAendern);
        api.MapPost("/kalender/feiertage", FeiertageUebernehmen).Berechtigung(RessourcenBerechtigungen.KalenderAendern);
        api.MapPost("/kalender/zeitraum", ZeitraumEintragen).Berechtigung(RessourcenBerechtigungen.KalenderAendern);
    }

    private static string Plaetze(int anzahl) => anzahl == 1 ? "1 Arbeitsplatz" : $"{anzahl} Arbeitsplätze";

    // ---------- Arbeitsplatzgruppen ----------

    private static async Task<IResult> GruppenListe(RessourcenDbContext db, CancellationToken ct)
    {
        var anzahl = await db.Arbeitsplaetze.AsNoTracking().GroupBy(a => a.GruppeId).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        var gruppen = await db.Gruppen.AsNoTracking().OrderBy(g => g.Nummer).ToListAsync(ct);
        return Results.Ok(gruppen.Select(g => new Arbeitsplatzgruppe(g.Id, g.Nummer, g.Bezeichnung, anzahl.GetValueOrDefault(g.Id), g.Version, g.Technologie)));
    }

    private static async Task<IResult?> PruefeGruppe(RessourcenDbContext db, ArbeitsplatzgruppeEingabe e, Guid? eigeneId, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (ArbeitsplatzRegeln.PruefeNummer(e.Nummer, "Gruppennummer") is { } n)
        {
            fehler["nummer"] = n;
        }
        else if (await db.Gruppen.AnyAsync(g => g.Nummer == e.Nummer && g.Id != eigeneId, ct))
        {
            fehler["nummer"] = $"Die Arbeitsplatzgruppe {e.Nummer} gibt es schon.";
        }
        if (ArbeitsplatzRegeln.PruefeBezeichnung(e.Bezeichnung) is { } b)
        {
            fehler["bezeichnung"] = b;
        }
        if (Technologiezuordnung.PruefeGruppe(e.Technologie) is { } t)
        {
            fehler["technologie"] = t;
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Gruppe, fehler) : null;
    }

    private static async Task<IResult> GruppeAnlegen(ArbeitsplatzgruppeEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        if (await PruefeGruppe(db, eingabe, null, ct) is { } fehler)
        {
            return fehler;
        }
        var g = new ArbeitsplatzgruppeEintrag { Id = Guid.CreateVersion7(), Nummer = eingabe.Nummer!, Bezeichnung = eingabe.Bezeichnung!.Trim(), Technologie = Leer(eingabe.Technologie), Version = 1 };
        db.Gruppen.Add(g);
        return await Antworten.SichernAsync(db, Gruppe, "nummer", $"Die Arbeitsplatzgruppe {g.Nummer} gibt es schon.", ct)
            ?? Results.Created($"/api/ressourcen/gruppen/{g.Id}", new Arbeitsplatzgruppe(g.Id, g.Nummer, g.Bezeichnung, 0, g.Version, g.Technologie));
    }

    private static async Task<IResult> GruppeAendern(Guid id, ArbeitsplatzgruppeEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        var g = await db.Gruppen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null)
        {
            return Antworten.NichtGefunden(Gruppe, id);
        }
        if (g.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Gruppe, g.Version);
        }
        if (await PruefeGruppe(db, eingabe, id, ct) is { } fehler)
        {
            return fehler;
        }
        g.Nummer = eingabe.Nummer!;
        g.Bezeichnung = eingabe.Bezeichnung!.Trim();
        g.Technologie = Leer(eingabe.Technologie);
        Antworten.NaechsteVersion(db, g, eingabe.Version);
        var anzahl = await db.Arbeitsplaetze.CountAsync(a => a.GruppeId == id, ct);
        return await Antworten.SichernAsync(db, Gruppe, "nummer", $"Die Arbeitsplatzgruppe {g.Nummer} gibt es schon.", ct)
            ?? Results.Ok(new Arbeitsplatzgruppe(g.Id, g.Nummer, g.Bezeichnung, anzahl, g.Version, g.Technologie));
    }

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static async Task<IResult> GruppeLoeschen(Guid id, int? version, RessourcenDbContext db, CancellationToken ct)
    {
        var g = await db.Gruppen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null)
        {
            return Antworten.NichtGefunden(Gruppe, id);
        }
        if (version is { } v && v != g.Version)
        {
            return Antworten.Konflikt(Gruppe, g.Version);
        }
        var anzahl = await db.Arbeitsplaetze.CountAsync(a => a.GruppeId == id, ct);
        if (anzahl > 0)
        {
            return Antworten.InVerwendung(Gruppe, $"Die Arbeitsplatzgruppe {g.Nummer} wird noch von {Plaetze(anzahl)} verwendet. Diese zuerst einer anderen Gruppe zuordnen.");
        }
        db.Gruppen.Remove(g);
        return await Antworten.SichernAsync(db, Gruppe, "nummer", "", ct) ?? Results.NoContent();
    }

    // ---------- Schichtmodelle ----------

    private static async Task<IResult> SchichtmodellListe(RessourcenDbContext db, CancellationToken ct)
    {
        var anzahl = await db.Arbeitsplaetze.AsNoTracking().GroupBy(a => a.SchichtmodellId).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        var modelle = await db.Schichtmodelle.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        return Results.Ok(modelle.Select(m => Schichtumwandlung.ZuAusgabe(m, anzahl.GetValueOrDefault(m.Id))));
    }

    private static async Task<IResult> SchichtmodellLesen(Guid id, RessourcenDbContext db, CancellationToken ct) =>
        await db.Schichtmodelle.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) is { } s
            ? Results.Ok(Schichtumwandlung.ZuAusgabe(s, await db.Arbeitsplaetze.CountAsync(a => a.SchichtmodellId == id, ct)))
            : Antworten.NichtGefunden(Modell, id);

    private static async Task<(Schichtmodell? Modell, IResult? Fehler)> PruefeSchichtmodell(RessourcenDbContext db, SchichtmodellEingabe e, Guid? eigeneId, CancellationToken ct)
    {
        var (modell, fehler) = Schichtumwandlung.Lesen(e);
        if (fehler is not null)
        {
            return (null, Antworten.Ungueltig(Modell, string.IsNullOrWhiteSpace(e.Name) || e.Name.Length > Schichtmodell.NameMaxLaenge ? "name" : "schichten", fehler));
        }
        if (await db.Schichtmodelle.AnyAsync(s => s.Name == modell!.Name && s.Id != eigeneId, ct))
        {
            return (null, Antworten.Ungueltig(Modell, "name", $"Das Schichtmodell „{modell!.Name}“ gibt es schon."));
        }
        return (modell, null);
    }

    private static async Task<IResult> SchichtmodellAnlegen(SchichtmodellEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        var (modell, fehler) = await PruefeSchichtmodell(db, eingabe, null, ct);
        if (fehler is not null)
        {
            return fehler;
        }
        var s = new SchichtmodellEintrag { Id = Guid.CreateVersion7(), Name = modell!.Name, Schichten = Schichtumwandlung.ZuDaten(modell), Version = 1 };
        db.Schichtmodelle.Add(s);
        return await Antworten.SichernAsync(db, Modell, "name", $"Das Schichtmodell „{s.Name}“ gibt es schon.", ct)
            ?? Results.Created($"/api/ressourcen/schichtmodelle/{s.Id}", Schichtumwandlung.ZuAusgabe(s));
    }

    private static async Task<IResult> SchichtmodellAendern(Guid id, SchichtmodellEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        var s = await db.Schichtmodelle.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Antworten.NichtGefunden(Modell, id);
        }
        if (s.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Modell, s.Version);
        }
        var (modell, fehler) = await PruefeSchichtmodell(db, eingabe, id, ct);
        if (fehler is not null)
        {
            return fehler;
        }
        s.Name = modell!.Name;
        s.Schichten = Schichtumwandlung.ZuDaten(modell);
        Antworten.NaechsteVersion(db, s, eingabe.Version);
        var anzahl = await db.Arbeitsplaetze.CountAsync(a => a.SchichtmodellId == id, ct);
        return await Antworten.SichernAsync(db, Modell, "name", $"Das Schichtmodell „{s.Name}“ gibt es schon.", ct)
            ?? Results.Ok(Schichtumwandlung.ZuAusgabe(s, anzahl));
    }

    private static async Task<IResult> SchichtmodellLoeschen(Guid id, int? version, RessourcenDbContext db, CancellationToken ct)
    {
        var s = await db.Schichtmodelle.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null)
        {
            return Antworten.NichtGefunden(Modell, id);
        }
        if (version is { } v && v != s.Version)
        {
            return Antworten.Konflikt(Modell, s.Version);
        }
        var anzahl = await db.Arbeitsplaetze.CountAsync(a => a.SchichtmodellId == id, ct);
        if (anzahl > 0)
        {
            return Antworten.InVerwendung(Modell, $"Das Schichtmodell „{s.Name}“ wird noch von {Plaetze(anzahl)} verwendet. Diesen zuerst ein anderes Schichtmodell geben.");
        }
        db.Schichtmodelle.Remove(s);
        return await Antworten.SichernAsync(db, Modell, "name", "", ct) ?? Results.NoContent();
    }

    // ---------- Betriebskalender ----------

    private static KalendertagAusgabe Ausgabe(KalendertagEintrag k) => new(k.Id, k.Datum, k.Bezeichnung, k.Art, k.Version);

    private static async Task<IResult> KalenderListe(int? jahr, RessourcenDbContext db, CancellationToken ct)
    {
        var abfrage = db.Kalendertage.AsNoTracking();
        if (jahr is { } j)
        {
            if (j is < Feiertage.MinJahr or > Feiertage.MaxJahr)
            {
                return Antworten.Ungueltig("Kalender", "jahr", $"Das Jahr muss zwischen {Feiertage.MinJahr} und {Feiertage.MaxJahr} liegen.");
            }
            abfrage = abfrage.Where(k => k.Datum >= new DateOnly(j, 1, 1) && k.Datum <= new DateOnly(j, 12, 31));
        }
        var tage = await abfrage.OrderBy(k => k.Datum).ToListAsync(ct);
        return Results.Ok(tage.Select(Ausgabe));
    }

    private static async Task<IResult?> PruefeKalendertag(RessourcenDbContext db, KalendertagEingabe e, Guid? eigeneId, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (e.Datum is not { } datum)
        {
            fehler["datum"] = "Das Datum fehlt.";
        }
        else if (await db.Kalendertage.AnyAsync(k => k.Datum == datum && k.Id != eigeneId, ct))
        {
            fehler["datum"] = $"Für den {datum:dd.MM.yyyy} gibt es schon einen Eintrag im Betriebskalender.";
        }
        if (string.IsNullOrWhiteSpace(e.Bezeichnung) || e.Bezeichnung.Length > 100)
        {
            fehler["bezeichnung"] = "Die Bezeichnung fehlt oder ist länger als 100 Zeichen.";
        }
        if (!Kalenderarten.Contains(e.Art ?? "Feiertag"))
        {
            fehler["art"] = "Die Art muss „Feiertag“ oder „Betriebsurlaub“ sein.";
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Tag, fehler) : null;
    }

    private static async Task<IResult> KalendertagAnlegen(KalendertagEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        if (await PruefeKalendertag(db, eingabe, null, ct) is { } fehler)
        {
            return fehler;
        }
        var k = new KalendertagEintrag { Id = Guid.CreateVersion7(), Datum = eingabe.Datum!.Value, Bezeichnung = eingabe.Bezeichnung!.Trim(), Art = eingabe.Art ?? "Feiertag", Version = 1 };
        db.Kalendertage.Add(k);
        return await Antworten.SichernAsync(db, Tag, "datum", $"Für den {k.Datum:dd.MM.yyyy} gibt es schon einen Eintrag im Betriebskalender.", ct)
            ?? Results.Created($"/api/ressourcen/kalender/{k.Id}", Ausgabe(k));
    }

    private static async Task<IResult> KalendertagAendern(Guid id, KalendertagEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        var k = await db.Kalendertage.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null)
        {
            return Antworten.NichtGefunden(Tag, id);
        }
        if (k.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Tag, k.Version);
        }
        if (await PruefeKalendertag(db, eingabe, id, ct) is { } fehler)
        {
            return fehler;
        }
        k.Datum = eingabe.Datum!.Value;
        k.Bezeichnung = eingabe.Bezeichnung!.Trim();
        k.Art = eingabe.Art ?? "Feiertag";
        Antworten.NaechsteVersion(db, k, eingabe.Version);
        return await Antworten.SichernAsync(db, Tag, "datum", $"Für den {k.Datum:dd.MM.yyyy} gibt es schon einen Eintrag im Betriebskalender.", ct)
            ?? Results.Ok(Ausgabe(k));
    }

    private static async Task<IResult> KalendertagLoeschen(Guid id, int? version, RessourcenDbContext db, CancellationToken ct)
    {
        var k = await db.Kalendertage.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null)
        {
            return Antworten.NichtGefunden(Tag, id);
        }
        if (version is { } v && v != k.Version)
        {
            return Antworten.Konflikt(Tag, k.Version);
        }
        db.Kalendertage.Remove(k);
        return await Antworten.SichernAsync(db, Tag, "datum", "", ct) ?? Results.NoContent();
    }

    /// <summary>
    /// Legt die Feiertage des Jahres an (bundesweit, mit <c>bundesland</c> auch Landesfeiertage, mit
    /// <c>heiligabendSilvester</c> 24./31.12. als betriebsfrei), soweit für das Datum noch kein Eintrag besteht.
    /// </summary>
    private static async Task<IResult> FeiertageUebernehmen(int? jahr, string? bundesland, bool? heiligabendSilvester, RessourcenDbContext db, CancellationToken ct)
    {
        var (fehler, j) = FeiertagsParameter.Lesen(jahr, bundesland);
        if (fehler is not null)
        {
            return fehler;
        }
        var land = FeiertagsParameter.Land(bundesland);
        var hs = heiligabendSilvester ?? false;
        var angelegt = await FeiertageAnlegenAsync(db, j, mandant: null, land, hs, ct);
        return Results.Ok(new KalendertageAngelegt([.. angelegt.Select(Ausgabe)], Feiertage.Vorschlag(j, land, hs).Select(f => f.Datum).Distinct().Count() - angelegt.Count));
    }

    /// <summary>Betriebsurlaub o. Ä. von–bis: legt jeden Tag an, der noch keinen Eintrag hat (vorhandene Feiertage bleiben).</summary>
    private static async Task<IResult> ZeitraumEintragen(KalenderzeitraumEingabe eingabe, RessourcenDbContext db, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (eingabe.Von is not { } von)
        {
            fehler["von"] = "Das Datum „von“ fehlt.";
            von = default;
        }
        var bis = eingabe.Bis ?? von;
        if (eingabe.Von is not null && (bis < von || bis.DayNumber - von.DayNumber + 1 > Kapazitaetsrechnung.MaxTage))
        {
            fehler["bis"] = $"„Bis“ muss am oder nach „von“ liegen; höchstens {Kapazitaetsrechnung.MaxTage} Tage.";
        }
        if (string.IsNullOrWhiteSpace(eingabe.Bezeichnung) || eingabe.Bezeichnung.Length > 100)
        {
            fehler["bezeichnung"] = "Die Bezeichnung fehlt oder ist länger als 100 Zeichen.";
        }
        var art = eingabe.Art ?? "Betriebsurlaub";
        if (!Kalenderarten.Contains(art))
        {
            fehler["art"] = "Die Art muss „Feiertag“ oder „Betriebsurlaub“ sein.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Tag, fehler);
        }

        var vorhanden = (await db.Kalendertage.Where(k => k.Datum >= von && k.Datum <= bis).Select(k => k.Datum).ToListAsync(ct)).ToHashSet();
        var neu = new List<KalendertagEintrag>();
        for (var d = von; d <= bis; d = d.AddDays(1))
        {
            if (!vorhanden.Contains(d))
            {
                neu.Add(new KalendertagEintrag { Id = Guid.CreateVersion7(), Datum = d, Bezeichnung = eingabe.Bezeichnung!.Trim(), Art = art, Version = 1 });
            }
        }
        db.Kalendertage.AddRange(neu);
        return await Antworten.SichernAsync(db, Tag, "von", "Ein Tag des Zeitraums wurde gleichzeitig eingetragen. Neu laden.", ct)
            ?? Results.Ok(new KalendertageAngelegt([.. neu.Select(Ausgabe)], vorhanden.Count));
    }

    /// <summary>Fehlende bundesweite Feiertage anlegen; <paramref name="mandant"/> null = Mandant der Anfrage.</summary>
    internal static Task<List<KalendertagEintrag>> FeiertageAnlegenAsync(RessourcenDbContext db, int jahr, string? mandant, CancellationToken ct) =>
        FeiertageAnlegenAsync(db, jahr, mandant, land: null, heiligabendSilvester: false, ct);

    /// <summary>Fehlende Feiertage laut <see cref="Feiertage.Vorschlag"/> anlegen; <paramref name="mandant"/> null = Mandant der Anfrage.</summary>
    internal static async Task<List<KalendertagEintrag>> FeiertageAnlegenAsync(RessourcenDbContext db, int jahr, string? mandant, Bundesland? land, bool heiligabendSilvester, CancellationToken ct)
    {
        var von = new DateOnly(jahr, 1, 1);
        var bis = new DateOnly(jahr, 12, 31);
        var abfrage = mandant is null ? db.Kalendertage : db.Kalendertage.IgnoreQueryFilters().Where(k => k.MandantNummer == mandant);
        var vorhanden = (await abfrage.Where(k => k.Datum >= von && k.Datum <= bis).Select(k => k.Datum).ToListAsync(ct)).ToHashSet();

        var neu = new List<KalendertagEintrag>();
        foreach (var f in Feiertage.Vorschlag(jahr, land, heiligabendSilvester).Where(f => vorhanden.Add(f.Datum)))
        {
            neu.Add(new KalendertagEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant ?? "", Datum = f.Datum, Bezeichnung = f.Bezeichnung, Art = f.Art, Version = 1 });
        }
        db.Kalendertage.AddRange(neu);
        await db.SaveChangesAsync(ct);
        return neu;
    }
}
