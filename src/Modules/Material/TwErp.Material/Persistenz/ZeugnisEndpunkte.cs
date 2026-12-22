using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Zeugnis mit zugeordneten Chargennummern; <paramref name="Dokument"/> ist ein Platzhalter bis zum DMS.</summary>
public sealed record ZeugnisEingabe(Zeugnisart? Art, string? Nummer, string? Aussteller, DateOnly? Datum = null, string? Dokument = null,
    IReadOnlyList<string>? Chargen = null, int Version = 0);

public sealed record ZeugnisAusgabe(Guid Id, string Art, string ArtText, string Nummer, string Aussteller, DateOnly? Datum, string? Dokument,
    IReadOnlyList<string> Chargen, int Version, DateTimeOffset GeaendertAm);

/// <summary>Zeugnisse unter <c>/api/material/zeugnisse</c>: anlegen mit Zuordnung zu Chargen, ändern, löschen.</summary>
internal static class ZeugnisEndpunkte
{
    private const string Was = "Zeugnis";

    public static void MapZeugnisse(this RouteGroupBuilder api)
    {
        api.MapGet("/zeugnisse", Liste).Seitenweise<ZeugnisAusgabe>(Sortierung).Berechtigung(MaterialBerechtigungen.ZeugnisSehen);
        api.MapGet("/zeugnisse/{id:guid}", Lesen).Berechtigung(MaterialBerechtigungen.ZeugnisSehen);
        api.MapGet("/zeugnisse/{id:guid}/aenderungen", Aenderungen).Berechtigung(MaterialBerechtigungen.ZeugnisSehen);
        api.MapPost("/zeugnisse", Anlegen).Berechtigung(MaterialBerechtigungen.ZeugnisAendern);
        api.MapPut("/zeugnisse/{id:guid}", Aendern).Berechtigung(MaterialBerechtigungen.ZeugnisAendern);
        api.MapDelete("/zeugnisse/{id:guid}", Loeschen).Berechtigung(MaterialBerechtigungen.ZeugnisAendern);
    }

    private static readonly Listensortierung<ZeugnisEintrag> Sortierung = new Listensortierung<ZeugnisEintrag>("-datum", z => z.Id)
        .Mit("datum", z => z.Datum, z => z.Datum == null)
        .Mit("nummer", z => z.Nummer);

    /// <summary>Zeugnisse seitenweise, das jüngste zuerst; Suche in Nummer und Aussteller, Filter Charge.</summary>
    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, string? charge, MaterialDbContext db, CancellationToken ct)
    {
        IQueryable<ZeugnisEintrag> alle = db.Zeugnisse.AsNoTracking();
        if (anfrage.NurNummern is { Count: > 0 } nummern)
        {
            alle = alle.Where(z => nummern.Contains(z.Nummer));
        }
        var abfrage = alle.Suche(anfrage.Suche, z => z.Nummer, z => z.Aussteller);
        if (!string.IsNullOrWhiteSpace(charge))
        {
            abfrage = abfrage.Where(z => z.Chargen.Any(c => c.ChargeNummer == charge.Trim()));
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q.Include(z => z.Chargen), ct);
        return Results.Ok(seite.Mit<ZeugnisAusgabe>([.. seite.Zeilen.Select(Ausgabe)]));
    }

    private static async Task<IResult> Lesen(Guid id, MaterialDbContext db, CancellationToken ct) =>
        await db.Zeugnisse.AsNoTracking().Include(z => z.Chargen).FirstOrDefaultAsync(z => z.Id == id, ct) is { } z ? Results.Ok(Ausgabe(z)) : Antworten.NichtGefunden(Was, id);

    private static async Task<IResult> Aenderungen(Guid id, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var z = await db.Zeugnisse.Where(z => z.Id == id).Select(z => new { z.Nummer, z.ErstelltAm }).FirstOrDefaultAsync(ct);
        return z is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Zeugnis", z.Nummer, Von: z.ErstelltAm), rechte, ct));
    }

    private static async Task<IResult> Anlegen(ZeugnisEingabe eingabe, MaterialDbContext db, CancellationToken ct)
    {
        var (fehler, chargen) = await PruefeAsync(db, eingabe, null, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        var z = new ZeugnisEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(z, eingabe, chargen, jetzt);
        db.Zeugnisse.Add(z);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(z), ct) ?? Results.Created($"/api/material/zeugnisse/{z.Id}", Ausgabe(z));
    }

    private static async Task<IResult> Aendern(Guid id, ZeugnisEingabe eingabe, MaterialDbContext db, CancellationToken ct)
    {
        var z = await db.Zeugnisse.Include(x => x.Chargen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (z.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, z.Version);
        }
        var (fehler, chargen) = await PruefeAsync(db, eingabe, z, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        Uebernehmen(z, eingabe, chargen, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, z, eingabe.Version);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(z), ct) ?? Results.Ok(Ausgabe(z));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, MaterialDbContext db, CancellationToken ct)
    {
        var z = await db.Zeugnisse.Include(x => x.Chargen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != z.Version)
        {
            return Antworten.Konflikt(Was, z.Version);
        }
        db.Zeugnisse.Remove(z);
        return await Antworten.SichernAsync(db, Was, "nummer", "", ct) ?? Results.NoContent();
    }

    private static string Doppelt(ZeugnisEintrag z) => $"Zeugnis {z.Nummer} von {z.Aussteller} gibt es schon.";

    private static async Task<(Dictionary<string, string> Fehler, List<ChargeEintrag> Chargen)> PruefeAsync(MaterialDbContext db, ZeugnisEingabe e, ZeugnisEintrag? vorhanden, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (e.Art is null)
        {
            fehler["art"] = "Die Zeugnisart fehlt (z. B. 3.1).";
        }
        Chargenregeln.Text(fehler, "nummer", "Die Zeugnisnummer", e.Nummer, Chargenregeln.KurzMaxLaenge, pflicht: true);
        Chargenregeln.Text(fehler, "aussteller", "Der Aussteller", e.Aussteller, Chargenregeln.TextMaxLaenge, pflicht: true);
        Chargenregeln.Text(fehler, "dokument", "Der Dokumentverweis", e.Dokument, Chargenregeln.DokumentMaxLaenge);
        if (!fehler.ContainsKey("nummer") && !fehler.ContainsKey("aussteller"))
        {
            var (nummer, aussteller) = (e.Nummer!.Trim(), e.Aussteller!.Trim());
            if (await db.Zeugnisse.AnyAsync(z => z.Nummer == nummer && z.Aussteller == aussteller && z.Id != (vorhanden == null ? Guid.Empty : vorhanden.Id), ct))
            {
                fehler["nummer"] = $"Zeugnis {nummer} von {aussteller} gibt es schon.";
            }
        }
        var nummern = (e.Chargen ?? []).Select(n => n?.Trim()).OfType<string>().Where(n => n.Length > 0).Distinct().ToList();
        var chargen = await db.Chargen.AsNoTracking().Where(c => nummern.Contains(c.Nummer)).ToListAsync(ct);
        var fehlend = nummern.Except(chargen.Select(c => c.Nummer)).ToList();
        if (fehlend.Count > 0)
        {
            fehler["chargen"] = $"Charge {string.Join(", ", fehlend)} gibt es für diesen Mandanten nicht.";
        }
        else if (nummern.Count == 0)
        {
            fehler["chargen"] = "Ein Zeugnis gehört zu mindestens einer Charge.";
        }
        return (fehler, chargen);
    }

    private static void Uebernehmen(ZeugnisEintrag z, ZeugnisEingabe e, List<ChargeEintrag> chargen, DateTimeOffset jetzt)
    {
        z.Art = e.Art!.Value.ToString();
        z.Nummer = e.Nummer!.Trim();
        z.Aussteller = e.Aussteller!.Trim();
        z.Datum = e.Datum;
        z.Dokument = WerkstoffEndpunkte.Leer(e.Dokument);
        z.GeaendertAm = jetzt;
        foreach (var alt in z.Chargen.Where(x => chargen.All(c => c.Id != x.ChargeId)).ToList())
        {
            z.Chargen.Remove(alt);
        }
        foreach (var c in chargen.Where(c => z.Chargen.All(x => x.ChargeId != c.Id)))
        {
            z.Chargen.Add(new ZeugnisChargeEintrag { ChargeId = c.Id, ChargeNummer = c.Nummer });
        }
    }

    internal static ZeugnisAusgabe Ausgabe(ZeugnisEintrag z) => new(z.Id, z.Art, Chargentexte.Zeugnis(Enum.Parse<Zeugnisart>(z.Art)), z.Nummer, z.Aussteller, z.Datum, z.Dokument,
        [.. z.Chargen.Select(c => c.ChargeNummer).Order(StringComparer.Ordinal)], z.Version, z.GeaendertAm);
}
