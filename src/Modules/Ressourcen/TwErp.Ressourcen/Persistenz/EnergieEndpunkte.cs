using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Umwandlung zwischen gespeichertem Energiebedarf, API und Domain sowie die Rechnung je Arbeitsplatz.</summary>
internal static class Energierechnung
{
    public static EnergiebedarfAngabe ZuAngabe(EnergiebedarfDaten d) => new(d.Energieart, d.Einheit, d.Anschlussleistung, d.LeistungBetrieb, d.LeistungBereitschaft);

    public static Energiebedarf ZuDomain(EnergiebedarfDaten d) => new(
        Enum.Parse<Energieart>(d.Energieart),
        new Menge(d.Anschlussleistung, d.Einheit),
        d.LeistungBetrieb is { } b ? new Menge(b, d.Einheit) : null,
        d.LeistungBereitschaft is { } r ? new Menge(r, d.Einheit) : null);

    /// <summary>Prüft die Eingabe; null = Energiebedarf unverändert lassen (Eingabe ohne das Feld).</summary>
    public static Dictionary<string, string> Pruefe(IReadOnlyList<EnergiebedarfAngabe>? bedarf) =>
        bedarf is null ? [] : Energieregeln.PruefeBedarf([.. bedarf.Select(b => (b?.Energieart, b?.Einheit?.Trim().ToUpperInvariant(), b?.Anschlussleistung, b?.LeistungBetrieb, b?.LeistungBereitschaft))]);

    public static List<EnergiebedarfDaten> ZuDaten(IReadOnlyList<EnergiebedarfAngabe> bedarf) =>
    [
        .. bedarf
            .Select(b => new EnergiebedarfDaten
            {
                Energieart = b.Energieart!,
                Einheit = Einheiten.Finde(b.Einheit)!.Kennung,
                Anschlussleistung = b.Anschlussleistung!.Value,
                LeistungBetrieb = b.LeistungBetrieb,
                LeistungBereitschaft = b.LeistungBereitschaft,
            })
            .OrderBy(d => Enum.Parse<Energieart>(d.Energieart)),
    ];

    public static async Task<List<Energiepreisstand>> PreiseAsync(RessourcenDbContext db, CancellationToken ct) =>
        [.. (await db.Energiepreise.AsNoTracking().ToListAsync(ct)).Select(Stand)];

    public static Energiepreisstand Stand(EnergiepreisEintrag p) =>
        new(Enum.Parse<Energieart>(p.Energieart), p.GueltigAb, new Preis(p.EnergiepreisEuro, p.Preismenge, p.Preiseinheit));

    public static Energiekostenergebnis Rechnen(ArbeitsplatzEintrag a, IEnumerable<Energiepreisstand> preise, DateOnly stichtag) =>
        Energiekosten.JeStunde(a.Energiebedarf.Select(ZuDomain), preise, stichtag);

    public static ArbeitsplatzEnergieAusgabe Ausgabe(ArbeitsplatzEintrag a, Energiekostenergebnis e) => new(
        a.Nummer,
        e.Stichtag,
        [.. a.Energiebedarf.Select(ZuAngabe)],
        new EnergiekostenAusgabe(
            [.. e.Zeilen.Select(z => new EnergiekostenzeileAusgabe(z.Art.ToString(), z.Preis?.GueltigAb, z.BetriebEuroJeStunde, z.BereitschaftEuroJeStunde, z.Rechenweg))],
            e.BetriebEuroJeStunde,
            e.BereitschaftEuroJeStunde),
        e.Hinweise);
}

/// <summary>Energiepreise je Energieart mit Gültigkeit unter <c>/api/ressourcen/energiepreise</c> (OP4E).</summary>
internal static class EnergieEndpunkte
{
    private const string Was = "Energiepreis";

    public static void MapEnergie(this RouteGroupBuilder api)
    {
        api.MapGet("/energiepreise", Liste).Berechtigung(RessourcenBerechtigungen.StammdatenSehen);
        api.MapPost("/energiepreise", Anlegen).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        api.MapPut("/energiepreise/{id:guid}", Aendern).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        api.MapDelete("/energiepreise/{id:guid}", Loeschen).Berechtigung(RessourcenBerechtigungen.StammdatenAendern);
        // Verlauf der Energieart des Eintrags (Schlüssel im Protokoll ist die Energieart); Preise nur mit saetze.sehen.
        api.MapGet("/energiepreise/{id:guid}/aenderungen", Aenderungen).Berechtigung(RessourcenBerechtigungen.StammdatenSehen);
        api.MapGet("/arbeitsplaetze/{id:guid}/energie", ArbeitsplatzEnergie).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
    }

    private static DateOnly Heute() => Betriebsuhr.Heute();

    private static async Task<IResult> Liste(string? energieart, RessourcenDbContext db, CancellationToken ct)
    {
        var alle = await db.Energiepreise.AsNoTracking().ToListAsync(ct);
        var heute = Heute();
        var aktuell = alle.GroupBy(p => p.Energieart)
            .Select(g => g.Where(p => p.GueltigAb <= heute).MaxBy(p => p.GueltigAb)?.Id)
            .ToHashSet();
        return Results.Ok(alle
            .Where(p => string.IsNullOrEmpty(energieart) || p.Energieart == energieart)
            .OrderBy(p => Enum.Parse<Energieart>(p.Energieart)).ThenByDescending(p => p.GueltigAb)
            .Select(p => Ausgabe(p, aktuell.Contains(p.Id))));
    }

    private static EnergiepreisAusgabe Ausgabe(EnergiepreisEintrag p, bool aktuell) =>
        new(p.Id, p.Energieart, p.GueltigAb, p.EnergiepreisEuro, p.Preismenge, p.Preiseinheit, Einheiten.Anzeige(p.Preiseinheit), aktuell, p.Version, p.GeaendertAm);

    private static async Task<bool> IstAktuellAsync(RessourcenDbContext db, EnergiepreisEintrag p, CancellationToken ct)
    {
        var heute = Heute();
        return p.GueltigAb <= heute && !await db.Energiepreise.AnyAsync(x => x.Energieart == p.Energieart && x.GueltigAb > p.GueltigAb && x.GueltigAb <= heute, ct);
    }

    /// <summary>Preise pflegt nur, wer sie sehen darf (Feldrecht); sonst 403 mit dem fehlenden Schlüssel.</summary>
    private static async Task<IResult?> OhnePreisrechtAsync(IBerechtigungen rechte, CancellationToken ct) =>
        await rechte.HatAsync(RessourcenBerechtigungen.SaetzeSehen, ct)
            ? null
            : Results.Problem(
                title: "Keine Berechtigung",
                detail: $"Energiepreise pflegen braucht zusätzlich das Feldrecht {RessourcenBerechtigungen.SaetzeSehen} (Preise sehen).",
                statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["berechtigung"] = RessourcenBerechtigungen.SaetzeSehen });

    private static async Task<IResult?> PruefeAsync(RessourcenDbContext db, EnergiepreisEingabe e, Guid? id, CancellationToken ct)
    {
        var fehler = Energieregeln.PruefePreis(e.Energieart, e.GueltigAb, e.EnergiepreisEuro, e.Preismenge, e.Preiseinheit?.Trim());
        if (fehler.Count == 0 && await db.Energiepreise.AnyAsync(p => p.Energieart == e.Energieart && p.GueltigAb == e.GueltigAb && p.Id != id, ct))
        {
            fehler["gueltigAb"] = Doppelt(e);
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null;
    }

    private static string Doppelt(EnergiepreisEingabe e) =>
        $"Für {e.Energieart} gibt es ab {e.GueltigAb:dd.MM.yyyy} schon einen Preis; diesen ändern oder ein anderes Datum wählen.";

    private static void Uebernehmen(EnergiepreisEintrag p, EnergiepreisEingabe e, DateTimeOffset jetzt)
    {
        p.Energieart = e.Energieart!;
        p.GueltigAb = e.GueltigAb!.Value;
        p.EnergiepreisEuro = e.EnergiepreisEuro!.Value;
        p.Preismenge = e.Preismenge!.Value;
        p.Preiseinheit = Einheiten.Finde(e.Preiseinheit)!.Kennung;
        p.GeaendertAm = jetzt;
    }

    private static async Task<IResult> Anlegen(EnergiepreisEingabe eingabe, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await OhnePreisrechtAsync(rechte, ct) is { } verboten)
        {
            return verboten;
        }
        if (await PruefeAsync(db, eingabe, null, ct) is { } fehler)
        {
            return fehler;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var p = new EnergiepreisEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(p, eingabe, jetzt);
        db.Energiepreise.Add(p);
        return await Antworten.SichernAsync(db, Was, "gueltigAb", Doppelt(eingabe), ct)
            ?? Results.Created($"/api/ressourcen/energiepreise/{p.Id}", Ausgabe(p, await IstAktuellAsync(db, p, ct)));
    }

    private static async Task<IResult> Aendern(Guid id, EnergiepreisEingabe eingabe, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await OhnePreisrechtAsync(rechte, ct) is { } verboten)
        {
            return verboten;
        }
        var p = await db.Energiepreise.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (p.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, p.Version);
        }
        if (eingabe.Energieart != p.Energieart)
        {
            return Antworten.Ungueltig(Was, "energieart", $"Die Energieart eines Preises lässt sich nicht ändern ({p.Energieart}); einen neuen Preis anlegen.");
        }
        if (await PruefeAsync(db, eingabe, id, ct) is { } fehler)
        {
            return fehler;
        }
        Uebernehmen(p, eingabe, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, p, eingabe.Version);
        return await Antworten.SichernAsync(db, Was, "gueltigAb", Doppelt(eingabe), ct)
            ?? Results.Ok(Ausgabe(p, await IstAktuellAsync(db, p, ct)));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await OhnePreisrechtAsync(rechte, ct) is { } verboten)
        {
            return verboten;
        }
        var p = await db.Energiepreise.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != p.Version)
        {
            return Antworten.Konflikt(Was, p.Version);
        }
        // Gesicherte Kalkulationen halten ihren Satz selbst (Leitplanke B7); ein Preis ist daher nie „in Verwendung“.
        db.Energiepreise.Remove(p);
        return await Antworten.SichernAsync(db, Was, "gueltigAb", "", ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var art = await db.Energiepreise.Where(p => p.Id == id).Select(p => p.Energieart).FirstOrDefaultAsync(ct);
        return art is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Energiepreis", art), rechte, ct));
    }

    private static async Task<IResult> ArbeitsplatzEnergie(Guid id, DateOnly? stichtag, RessourcenDbContext db, CancellationToken ct)
    {
        var a = await db.Arbeitsplaetze.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden("Arbeitsplatz", id);
        }
        var tag = stichtag ?? Heute();
        return Results.Ok(Energierechnung.Ausgabe(a, Energierechnung.Rechnen(a, await Energierechnung.PreiseAsync(db, ct), tag)));
    }
}

/// <summary>Vertrag <see cref="IEnergieAuskunft"/> für andere Module (Kalkulation, später Rechenkern und Nachkalkulation).</summary>
internal sealed class EnergieAuskunft(RessourcenDbContext db) : IEnergieAuskunft
{
    public async Task<EnergiepreisInfo?> PreisAsync(Energieart energieart, DateOnly stichtag, CancellationToken ct = default)
    {
        var art = energieart.ToString();
        var p = await db.Energiepreise.AsNoTracking()
            .Where(x => x.Energieart == art && x.GueltigAb <= stichtag)
            .OrderByDescending(x => x.GueltigAb)
            .FirstOrDefaultAsync(ct);
        return p is null ? null : new EnergiepreisInfo(energieart, p.GueltigAb, p.EnergiepreisEuro, p.Preismenge, p.Preiseinheit);
    }

    public async Task<IReadOnlyDictionary<string, EnergieInfo>> FuerArbeitsplaetzeAsync(IEnumerable<string> nummern, DateOnly stichtag, CancellationToken ct = default)
    {
        var liste = nummern.Distinct().ToList();
        var plaetze = await db.Arbeitsplaetze.AsNoTracking().Where(a => liste.Contains(a.Nummer)).ToListAsync(ct);
        var preise = await Energierechnung.PreiseAsync(db, ct);
        return plaetze.ToDictionary(a => a.Nummer, a =>
        {
            var e = Energierechnung.Rechnen(a, preise, stichtag);
            var bedarf = a.Energiebedarf.Select(Energierechnung.ZuDomain)
                .Select(b => new EnergiebedarfInfo(b.Art, b.Anschlussleistung, b.Betrieb, b.Bereitschaft))
                .ToList();
            return new EnergieInfo(a.Nummer, stichtag, bedarf, e.BetriebEuroJeStunde, e.BereitschaftEuroJeStunde, e.Hinweise);
        });
    }
}
