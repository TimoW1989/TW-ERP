using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Data.Kern;

/// <summary><see cref="IAutomatiken"/> aus <c>kern.automatik</c>; ohne Zeile gilt die Vorgabe des Manifests.</summary>
internal sealed class Automatikschalter(KernDbContext db, ModuleCatalog katalog) : IAutomatiken
{
    public async Task<bool> IstAktivAsync(string kennung, CancellationToken ct = default)
    {
        if (!katalog.Automatiken.TryGetValue(kennung, out var a))
        {
            throw new InvalidOperationException($"Automatik {kennung} ist in keinem Manifest angemeldet.");
        }
        return await db.Automatiken.AsNoTracking().Where(x => x.Kennung == kennung).Select(x => (bool?)x.Aktiv).FirstOrDefaultAsync(ct) ?? a.StandardAn;
    }
}

/// <summary><see cref="IVorschlaege"/> in <c>kern.vorschlag</c>.</summary>
internal sealed class Vorschlagsspeicher(KernDbContext db, IAutomatiken automatiken, IAktuellerBenutzer benutzer, TimeProvider zeit) : IVorschlaege
{
    public const int WertMaxLaenge = 2000;
    public const int QuelleMaxLaenge = 300;

    public async Task<Vorschlagsstand?> VorschlagenAsync(Vorschlag vorschlag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vorschlag);
        if (!await automatiken.IstAktivAsync(vorschlag.Automatik, ct))
        {
            return null;
        }
        for (var versuch = 1; ; versuch++)
        {
            var offen = await Offene(vorschlag.Objekt).FirstOrDefaultAsync(x => x.Feld == vorschlag.Feld && x.Automatik == vorschlag.Automatik, ct);
            if (offen?.Wert == vorschlag.Wert)
            {
                return Stand(offen);
            }
            var jetzt = zeit.GetUtcNow();
            var neu = new VorschlagEintrag
            {
                Id = Guid.CreateVersion7(),
                Automatik = vorschlag.Automatik,
                Modul = vorschlag.Objekt.Modul,
                Objektart = vorschlag.Objekt.Objektart,
                Objektschluessel = vorschlag.Objekt.Schluessel,
                Feld = vorschlag.Feld,
                Wert = vorschlag.Wert,
                Quelle = vorschlag.Quelle,
                Sicherheit = vorschlag.Sicherheit,
                ErstelltAm = jetzt,
            };
            try
            {
                await using var transaktion = await db.Database.BeginTransactionAsync(ct);
                if (offen is not null)
                {
                    // Erst ablösen, dann anlegen: sonst wären zwei offen. Nur, wenn ihn inzwischen niemand entschieden hat.
                    await db.Vorschlaege.Where(x => x.Id == offen.Id && x.Entscheidung == Vorschlagsentscheidung.Offen)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Entscheidung, Vorschlagsentscheidung.Ueberholt).SetProperty(x => x.EntschiedenAm, jetzt), ct);
                }
                db.Vorschlaege.Add(neu);
                await db.SaveChangesAsync(ct);
                await transaktion.CommitAsync(ct);
                return Stand(neu);
            }
            catch (DbUpdateException ex) when (versuch < 5 && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Gleichzeitig vorgeschlagen: mit dem neuen Stand noch einmal vergleichen.
                db.Entry(neu).State = EntityState.Detached;
            }
        }
    }

    public async Task<IReadOnlyList<Vorschlagsstand>> OffeneAsync(Objektbezug objekt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(objekt);
        return [.. (await Offene(objekt).OrderBy(x => x.Feld).ThenBy(x => x.ErstelltAm).ToListAsync(ct)).Select(Stand)];
    }

    public async Task<Vorschlagsstand?> EntscheidenAsync(Guid id, string? endwert, CancellationToken ct = default)
    {
        var jetzt = zeit.GetUtcNow();
        var wer = benutzer.Name;
        // Eine Anweisung: von zwei gleichzeitigen Entscheidungen zählt die erste.
        await db.Vorschlaege.Where(x => x.Id == id && x.Entscheidung == Vorschlagsentscheidung.Offen).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Entscheidung, x => endwert == null ? Vorschlagsentscheidung.Abgelehnt : x.Wert == endwert ? Vorschlagsentscheidung.Angenommen : Vorschlagsentscheidung.Geaendert)
            .SetProperty(x => x.Endwert, endwert)
            .SetProperty(x => x.EntschiedenVon, wer)
            .SetProperty(x => x.EntschiedenAm, jetzt), ct);
        return await db.Vorschlaege.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) is { } v ? Stand(v) : null;
    }

    private IQueryable<VorschlagEintrag> Offene(Objektbezug o) => db.Vorschlaege.AsNoTracking()
        .Where(x => x.Modul == o.Modul && x.Objektart == o.Objektart && x.Objektschluessel == o.Schluessel && x.Entscheidung == Vorschlagsentscheidung.Offen);

    private static Vorschlagsstand Stand(VorschlagEintrag v) => new(v.Id,
        new Vorschlag(v.Automatik, new Objektbezug(v.Modul, v.Objektart, v.Objektschluessel), v.Feld, v.Wert, v.Quelle, v.Sicherheit),
        v.ErstelltAm, v.Entscheidung, v.Endwert, v.EntschiedenVon, v.EntschiedenAm);
}

/// <summary>Was aus den Vorschlägen einer Automatik wurde; Grundlage, um ihren Nutzen zu beurteilen.</summary>
public sealed record Vorschlagszahlen(int Offen, int Angenommen, int Geaendert, int Abgelehnt);

/// <summary>Automatik in SM36: Beschreibung aus dem Manifest, Schalter des Mandanten; <paramref name="Vorschlaege"/> nur bei der Stufe Vorschlagen.</summary>
public sealed record AutomatikAusgabe(string Kennung, string Modul, string Bezeichnung, string Beschreibung, Automatikstufe Stufe, string? Ruecknahme,
    bool Aktiv, bool StandardAn, Vorschlagszahlen? Vorschlaege, int Version);

public sealed record AutomatikEingabe(bool? Aktiv, int Version);

/// <summary>Automatiken des Mandanten (SM36) unter <c>/api/system/automatiken</c>: was das System selbst tut, und der Schalter dazu.</summary>
public static class Automatikpflege
{
    private const string Was = "Automatik";

    public static void Map(RouteGroupBuilder system)
    {
        ArgumentNullException.ThrowIfNull(system);
        var g = system.MapGroup("/automatiken").ErfordertDatenbankUndMandant();
        g.MapGet("", Liste).Berechtigung(Kernberechtigungen.AutomatikSehen);
        g.MapPut("/{kennung}", Schalten).Berechtigung(Kernberechtigungen.AutomatikAendern);
        g.MapGet("/{kennung}/aenderungen", Aenderungen).Berechtigung(Kernberechtigungen.AutomatikSehen);
    }

    private static async Task<IResult> Liste(ModuleCatalog katalog, KernDbContext db, CancellationToken ct)
    {
        var schalter = await db.Automatiken.AsNoTracking().ToDictionaryAsync(a => a.Kennung, ct);
        var zahlen = (await db.Vorschlaege.AsNoTracking().GroupBy(v => new { v.Automatik, v.Entscheidung }).Select(g => new { g.Key.Automatik, g.Key.Entscheidung, Anzahl = g.Count() }).ToListAsync(ct))
            .ToDictionary(z => (z.Automatik, z.Entscheidung), z => z.Anzahl);
        int Zahl(string a, Vorschlagsentscheidung e) => zahlen.GetValueOrDefault((a, e));
        return Results.Ok(katalog.Modules.SelectMany(m => m.Manifest.Automatiken.Select(a => Ausgabe(m.Manifest.Name, a, schalter.GetValueOrDefault(a.Kennung),
            a.Stufe != Automatikstufe.Vorschlagen ? null : new Vorschlagszahlen(Zahl(a.Kennung, Vorschlagsentscheidung.Offen), Zahl(a.Kennung, Vorschlagsentscheidung.Angenommen),
                Zahl(a.Kennung, Vorschlagsentscheidung.Geaendert), Zahl(a.Kennung, Vorschlagsentscheidung.Abgelehnt))))));
    }

    private static AutomatikAusgabe Ausgabe(string modul, AutomatikDefinition a, AutomatikEintrag? zeile, Vorschlagszahlen? vorschlaege) =>
        new(a.Kennung, modul, a.Bezeichnung, a.Beschreibung, a.Stufe, a.Ruecknahme, zeile?.Aktiv ?? a.StandardAn, a.StandardAn, vorschlaege, zeile?.Version ?? 0);

    private static async Task<IResult> Schalten(string kennung, AutomatikEingabe? eingabe, KernDbContext db, ModuleCatalog katalog, IEnumerable<IAutomatikbeobachter> beobachter, CancellationToken ct)
    {
        if (!katalog.Automatiken.TryGetValue(kennung, out var definition))
        {
            return NichtGefunden(kennung);
        }
        if (eingabe?.Aktiv is not { } aktiv)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["aktiv"] = ["Ein oder aus angeben."] }, title: $"{Was} ungültig", detail: "Ein oder aus angeben.");
        }
        var zeile = await db.Automatiken.FirstOrDefaultAsync(a => a.Kennung == kennung, ct);
        if ((zeile?.Version ?? 0) != eingabe.Version)
        {
            return Konflikt(zeile?.Version);
        }
        if (zeile is null)
        {
            zeile = new AutomatikEintrag { Kennung = kennung };
            db.Automatiken.Add(zeile);
        }
        zeile.Aktiv = aktiv;
        zeile.GeaendertAm = DateTimeOffset.UtcNow;
        zeile.Version = eingabe.Version + 1;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Konflikt(null);
        }
        foreach (var b in beobachter)
        {
            b.Geschaltet(db.MandantFuerFilter, kennung);
        }
        return Results.Ok(Ausgabe(katalog.Modules.First(m => m.Manifest.Automatiken.Contains(definition)).Manifest.Name, definition, zeile, null));
    }

    private static async Task<IResult> Aenderungen(string kennung, KernDbContext db, ModuleCatalog katalog, IBerechtigungen rechte, CancellationToken ct) =>
        katalog.Automatiken.ContainsKey(kennung)
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, kennung), rechte, ct))
            : NichtGefunden(kennung);

    private static IResult NichtGefunden(string kennung) =>
        Results.Problem(title: $"{Was} nicht gefunden", detail: $"Die Automatik {kennung} gibt es nicht.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(int? aktuell) => Results.Problem(
        title: $"{Was} wurde inzwischen geändert",
        detail: $"Der Schalter wurde inzwischen von jemand anderem geändert{(aktuell is { } v ? $" (aktuelle Version {v.ToString(CultureInfo.InvariantCulture)})" : "")}. Neu laden und erneut schalten.",
        statusCode: StatusCodes.Status409Conflict,
        extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuell });
}
