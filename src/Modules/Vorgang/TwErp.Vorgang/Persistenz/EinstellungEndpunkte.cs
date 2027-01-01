using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Aufgabentyp mit wirksamer Einstellung. <paramref name="Rollen"/>: wählbare, die Aufgabe und Objekt sehen dürfen.</summary>
public sealed record Typausgabe(string Typ, string Bezeichnung, string Modul, string Rolle, int FristStunden, int EskalationStunden, bool Uebersteuert, bool FristAmObjekt, IReadOnlyList<string> Rollen);

/// <summary>Glied der Eskalationskette; <paramref name="Naechste"/> null = niemand.</summary>
public sealed record Eskalationsglied(string Rolle, string? Naechste);

public sealed record EinstellungAusgabe(TimeOnly Arbeitsbeginn, TimeOnly Arbeitsende, IReadOnlyList<Typausgabe> Typen, IReadOnlyList<Eskalationsglied> Eskalation,
    DateTimeOffset? LetzterLauf, string? Lauffehler, int Version);

public sealed record Typeingabe(string? Typ, string? Rolle, int FristStunden, int EskalationStunden);

public sealed record EinstellungEingabe(TimeOnly? Arbeitsbeginn, TimeOnly? Arbeitsende, IReadOnlyList<Typeingabe>? Typen, IReadOnlyList<Eskalationsglied>? Eskalation, int Version);

/// <summary>Zuständigkeit, Fristen, Arbeitszeit und Eskalation je Mandant unter <c>/api/vorgang/einstellungen</c> (Teil von SM36).</summary>
internal static class EinstellungEndpunkte
{
    private const string Was = "Einstellung";
    public const int HoechsteStunden = 2000;

    public static void MapEinstellungen(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellungen", Lesen).Berechtigung(VorgangBerechtigungen.EinstellungAendern);
        api.MapPut("/einstellungen", Aendern).Berechtigung(VorgangBerechtigungen.EinstellungAendern);
        api.MapGet("/einstellungen/aenderungen", async (VorgangDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
            Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Aufgabeneinstellung", db.MandantFuerFilter), rechte, ct))).Berechtigung(VorgangBerechtigungen.EinstellungAendern);
    }

    private static async Task<IResult> Lesen(VorgangDbContext db, ModuleCatalog katalog, IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        var e = await db.Einstellungen.AsNoTracking().Include(x => x.Typen).Include(x => x.Eskalationen).AsSplitQuery().FirstOrDefaultAsync(ct) ?? new EinstellungEintrag();
        var lauf = await db.Waechterlaeufe.AsNoTracking().FirstOrDefaultAsync(ct);
        var rollen = await verzeichnis.RollenAsync(ct);
        return Results.Ok(new EinstellungAusgabe(e.Arbeitsbeginn, e.Arbeitsende,
            [.. katalog.Modules.SelectMany(m => m.Manifest.Vorgangstypen.Select(t =>
            {
                var eigen = e.Typen.FirstOrDefault(x => x.Typ == t.Kennung);
                return new Typausgabe(t.Kennung, t.Bezeichnung, m.Manifest.Name, eigen?.Rolle ?? t.Rolle, eigen?.FristStunden ?? t.FristStunden, eigen?.EskalationStunden ?? t.EskalationStunden,
                    eigen is not null, t.FristAmObjekt, [.. rollen.Where(r => AufgabenEndpunkte.Geeignet(r, t)).Select(r => r.Name)]);
            }))],
            [.. rollen.Where(r => r.Schluessel.Contains(VorgangBerechtigungen.AufgabeSehen)).Select(r => new Eskalationsglied(r.Name, Naechste(e, r.Name)))],
            lauf?.LetzterLauf, lauf?.Fehler, e.Version));
    }

    private static string? Naechste(EinstellungEintrag e, string rolle) =>
        e.Eskalationen.FirstOrDefault(x => x.Rolle == rolle) is { } eigen ? eigen.NaechsteRolle : rolle == Systemrollen.Administrator ? null : Systemrollen.Administrator;

    private static async Task<IResult> Aendern(EinstellungEingabe eingabe, VorgangDbContext db, ModuleCatalog katalog, IBenutzerverzeichnis verzeichnis, Aufgabendienst dienst, CancellationToken ct)
    {
        var rollen = await verzeichnis.RollenAsync(ct);
        var fehler = Pruefe(eingabe, katalog, rollen);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var e = await db.Einstellungen.Include(x => x.Typen).Include(x => x.Eskalationen).AsSplitQuery().FirstOrDefaultAsync(ct);
        if ((e?.Version ?? 0) != eingabe.Version)
        {
            return Antworten.Konflikt("Die Einstellung", e?.Version);
        }
        if (e is null)
        {
            e = new EinstellungEintrag { MandantNummer = db.MandantFuerFilter };
            db.Einstellungen.Add(e);
        }
        (e.Arbeitsbeginn, e.Arbeitsende, e.GeaendertAm, e.Version) = (eingabe.Arbeitsbeginn ?? e.Arbeitsbeginn, eingabe.Arbeitsende ?? e.Arbeitsende, DateTimeOffset.UtcNow, eingabe.Version + 1);
        var umgezogen = new List<(string Typ, string Von, string Nach)>();
        foreach (var t in eingabe.Typen ?? [])
        {
            var vorgabe = katalog.Vorgangstypen[t.Typ!];
            var eigen = e.Typen.FirstOrDefault(x => x.Typ == t.Typ);
            if ((eigen?.Rolle ?? vorgabe.Rolle) is var bisher && bisher != t.Rolle)
            {
                umgezogen.Add((t.Typ!, bisher, t.Rolle!));
            }
            // Gleich der Vorgabe des Moduls = nicht übersteuert, dann folgt der Mandant späteren Vorgaben.
            if (t.Rolle == vorgabe.Rolle && t.FristStunden == vorgabe.FristStunden && t.EskalationStunden == vorgabe.EskalationStunden)
            {
                if (eigen is not null)
                {
                    e.Typen.Remove(eigen);
                }
                continue;
            }
            if (eigen is null)
            {
                eigen = new TypEinstellungEintrag { MandantNummer = e.MandantNummer, Typ = t.Typ! };
                e.Typen.Add(eigen);
            }
            (eigen.Rolle, eigen.FristStunden, eigen.EskalationStunden) = (t.Rolle!, t.FristStunden, t.EskalationStunden);
        }
        foreach (var k in eingabe.Eskalation ?? [])
        {
            if (e.Eskalationen.FirstOrDefault(x => x.Rolle == k.Rolle) is { } eigen)
            {
                eigen.NaechsteRolle = k.Naechste;
            }
            else if (k.Naechste != Naechste(e, k.Rolle))
            {
                e.Eskalationen.Add(new EskalationEintrag { MandantNummer = e.MandantNummer, Rolle = k.Rolle, NaechsteRolle = k.Naechste });
            }
        }
        foreach (var (typ, von, nach) in umgezogen)
        {
            await dienst.RolleUmziehenAsync(typ, von, nach, ct);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Antworten.Konflikt("Die Einstellung", null);
        }
        db.ChangeTracker.Clear();
        return await Lesen(db, katalog, verzeichnis, ct);
    }

    private static Dictionary<string, string> Pruefe(EinstellungEingabe e, ModuleCatalog katalog, IReadOnlyList<Rolleninfo> rollen)
    {
        var fehler = new Dictionary<string, string>();
        if (e.Arbeitsbeginn is not { } beginn || e.Arbeitsende is not { } ende)
        {
            fehler["arbeitsende"] = "Arbeitsbeginn und Arbeitsende angeben.";
        }
        else if (new Arbeitszeitfenster(beginn, ende).Fehler() is { } text)
        {
            fehler["arbeitsende"] = text;
        }
        foreach (var t in e.Typen ?? [])
        {
            if (t.Typ is null || !katalog.Vorgangstypen.TryGetValue(t.Typ, out var typ))
            {
                fehler["typen"] = $"Den Aufgabentyp „{t.Typ}“ gibt es nicht.";
                continue;
            }
            if (rollen.FirstOrDefault(r => r.Name == t.Rolle) is not { } rolle || !AufgabenEndpunkte.Geeignet(rolle, typ))
            {
                fehler[$"{t.Typ}.rolle"] = $"{typ.Bezeichnung}: Die Rolle „{t.Rolle}“ darf Aufgaben nicht bearbeiten{(typ.Rueckfrage?.Antwortrecht is null ? " oder das Objekt nicht sehen" : ", das Objekt nicht sehen oder das nicht entscheiden")}.";
            }
            if (t.FristStunden is < 1 or > HoechsteStunden)
            {
                fehler[$"{t.Typ}.fristStunden"] = $"{typ.Bezeichnung}: Die Frist liegt zwischen 1 und {HoechsteStunden} Arbeitsstunden.";
            }
            if (t.EskalationStunden is < 0 or > HoechsteStunden)
            {
                fehler[$"{t.Typ}.eskalationStunden"] = $"{typ.Bezeichnung}: Die Eskalation liegt zwischen 0 (nie) und {HoechsteStunden} Arbeitsstunden.";
            }
        }
        var bekannt = rollen.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var k in e.Eskalation ?? [])
        {
            if (!bekannt.Contains(k.Rolle) || (k.Naechste is not null && !bekannt.Contains(k.Naechste)))
            {
                fehler["eskalation"] = $"Die Rolle „{(bekannt.Contains(k.Rolle) ? k.Naechste : k.Rolle)}“ gibt es nicht.";
            }
            else if (k.Naechste == k.Rolle)
            {
                fehler["eskalation"] = $"„{k.Rolle}“ kann nicht an sich selbst eskalieren.";
            }
        }
        return fehler;
    }
}
