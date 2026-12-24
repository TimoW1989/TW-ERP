using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Persistenz;

/// <param name="Presse">Arbeitsplatznummer; leer = alle Pressen.</param>
public sealed record PresszeitEingabe(
    string? Werkstoff,
    string? Presse,
    decimal? DickeVonMm,
    decimal? DickeBisMm,
    decimal? VorbereitungMin,
    decimal? HeizenMin,
    decimal? HaltenMin,
    decimal? KuehlenMin,
    decimal? EntnahmeMin,
    string? Bemerkung = null,
    int Version = 0);

/// <summary>Zeit je Platte auf einer Presse; null, solange ihre Etagen fehlen.</summary>
public sealed record PlattenzeitAusgabe(string Presse, string Bezeichnung, int? Etagen, decimal? Minuten);

/// <param name="ZyklusMin">Abstand zwischen zwei Beladungen; die Vorbereitung läuft daneben.</param>
/// <param name="VorbereitungBestimmt">Die Vorbereitung dauert länger als die Belegung und bestimmt den Zyklus.</param>
/// <param name="JePlatte">Je Presse, für die die Zeile gilt.</param>
public sealed record PresszeitAusgabe(
    Guid Id,
    string Werkstoff,
    string? WerkstoffBezeichnung,
    string? Presse,
    string? PresseBezeichnung,
    decimal DickeVonMm,
    decimal DickeBisMm,
    decimal VorbereitungMin,
    decimal HeizenMin,
    decimal HaltenMin,
    decimal KuehlenMin,
    decimal EntnahmeMin,
    decimal ZyklusMin,
    bool VorbereitungBestimmt,
    IReadOnlyList<PlattenzeitAusgabe> JePlatte,
    string? Bemerkung,
    int Version,
    DateTimeOffset GeaendertAm);

/// <summary>Rohdicken, die die Presse kann, für die aber keine Zeit gepflegt ist. <c>Presse</c> null = es gibt noch keine Presse mit Dickenbereich.</summary>
public sealed record PresszeitLuecke(string Werkstoff, string? Presse, string? Bezeichnung, IReadOnlyList<Dickenbereich> Bereiche);

public sealed record PresszeitWerkstoff(string Nummer, string Bezeichnung);

public sealed record PresseAusgabe(string Nummer, string Bezeichnung, bool Gesperrt, int? Etagen, decimal? DickeVonMm, decimal? DickeBisMm);

public sealed record PresszeitenAusgabe(
    IReadOnlyList<PresszeitAusgabe> Zeilen,
    IReadOnlyList<PresszeitLuecke> Luecken,
    IReadOnlyList<PresszeitWerkstoff> Werkstoffe,
    IReadOnlyList<PresseAusgabe> Pressen,
    decimal HobelzugabeMm);

public sealed record PressformAusgabe(string Nummer, string Bezeichnung, int LaengeMm, int BreiteMm);

/// <param name="ZeitGiltFuerAlle">Die Zeit stammt aus einer Zeile für alle Pressen.</param>
public sealed record PressenurteilAusgabe(
    string Presse,
    string Bezeichnung,
    bool Geeignet,
    IReadOnlyList<string> Gruende,
    IReadOnlyList<PressformAusgabe> Formen,
    int? Etagen,
    decimal? ZyklusMin,
    decimal? JePlatteMin,
    decimal? VorbereitungMin,
    bool ZeitGiltFuerAlle,
    string? Bemerkung);

/// <param name="RohdickeBisMm">Pressblank: So dick darf die Platte höchstens werden; gehobelt null.</param>
public sealed record PressenauskunftAusgabe(decimal RohdickeMm, decimal? RohdickeBisMm, decimal? HobelzugabeMm, IReadOnlyList<PressenurteilAusgabe> Pressen);

/// <summary>Pressen und Pressformen des Mandanten für Presszeiten und Auskunft.</summary>
internal static class Pressenstamm
{
    public const string Technologiekennung = "plattenpressen";

    /// <summary>Arbeitsplätze mit der Technologie Plattenpressen (eigene oder aus der Gruppe), auch gesperrte.</summary>
    public static async Task<IReadOnlyList<Presse>> PressenAsync(RessourcenDbContext db, CancellationToken ct)
    {
        var plaetze = await (from a in db.Arbeitsplaetze.AsNoTracking()
                             join g in db.Gruppen.AsNoTracking() on a.GruppeId equals g.Id
                             orderby a.Nummer
                             select new { Platz = a, g.Technologie }).ToListAsync(ct);
        return [.. plaetze.Where(p => Technologiezuordnung.Wirksam(p.Platz.Technologien, p.Technologie).Contains(Technologiekennung))
            .Select(p => new Presse(p.Platz.Nummer, p.Platz.Bezeichnung, p.Platz.Gesperrt, p.Platz.PressEtagen, p.Platz.PressDickeVonMm, p.Platz.PressDickeBisMm))];
    }

    public static async Task<IReadOnlyList<Pressform>> FormenAsync(RessourcenDbContext db, CancellationToken ct) =>
        [.. (await db.Betriebsmittel.AsNoTracking().Where(b => b.Art == nameof(Betriebsmittelart.Pressform)).OrderBy(b => b.Nummer).ToListAsync(ct))
            .Where(b => b.FormatLaengeMm is not null && b.FormatBreiteMm is not null)
            .Select(b => new Pressform(b.Nummer, b.Bezeichnung, b.ArbeitsplatzNummer, b.FormatLaengeMm!.Value, b.FormatBreiteMm!.Value, Status(b.Status)))];

    private static string? Status(string status) => Enum.Parse<Betriebsmittelstatus>(status) switch
    {
        Betriebsmittelstatus.Verfuegbar => null,
        Betriebsmittelstatus.Wartung => "in Wartung",
        Betriebsmittelstatus.Extern => "außer Haus",
        Betriebsmittelstatus.Gesperrt => "gesperrt",
        _ => "ausgemustert",
    };
}

/// <summary>Presszeiten (OP4P) und die Auskunft „Welche Presse kann das?“ unter <c>/api/ressourcen/presszeiten</c>.</summary>
internal static class PresszeitEndpunkte
{
    private const string Was = "Presszeit";
    private const string Kunststoff = "Kunststoff";

    public static void MapPresszeiten(this RouteGroupBuilder api)
    {
        api.MapGet("/presszeiten", Liste).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
        api.MapGet("/presszeiten/auskunft", Auskunft).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
        api.MapPost("/presszeiten", Anlegen).Berechtigung(RessourcenBerechtigungen.PresszeitAendern);
        api.MapPut("/presszeiten/{id:guid}", Aendern).Berechtigung(RessourcenBerechtigungen.PresszeitAendern);
        api.MapDelete("/presszeiten/{id:guid}", Loeschen).Berechtigung(RessourcenBerechtigungen.PresszeitAendern);
        // Verlauf des Werkstoffs der Zeile (Schlüssel im Protokoll ist der Werkstoff).
        api.MapGet("/presszeiten/{id:guid}/aenderungen", Aenderungen).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
    }

    /// <summary>Alles für die Seite in einer Antwort: Zeilen, Lücken, Auswahl der Werkstoffe und Pressen.</summary>
    private static async Task<IResult> Liste(RessourcenDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var zeilen = await db.Presszeiten.AsNoTracking().ToListAsync(ct);
        var pressen = await Pressenstamm.PressenAsync(db, ct);
        var werkstoffe = await WerkstoffeAsync(dienste, ct) ?? [];
        var namen = werkstoffe.ToDictionary(w => w.Nummer, w => w.Bezeichnung);
        return Results.Ok(new PresszeitenAusgabe(
            [.. zeilen.OrderBy(z => z.Werkstoff, StringComparer.Ordinal).ThenBy(z => z.Presse is not null).ThenBy(z => z.Presse, StringComparer.Ordinal).ThenBy(z => z.DickeVonMm)
                .Select(z => Ausgabe(z, zeilen, pressen, namen))],
            [.. zeilen.GroupBy(z => z.Werkstoff).OrderBy(g => g.Key, StringComparer.Ordinal).SelectMany(g => Luecken(g.Key, [.. g], pressen))],
            [.. werkstoffe.Where(w => w.Art == Kunststoff && !w.Gesperrt).Select(w => new PresszeitWerkstoff(w.Nummer, w.Bezeichnung))],
            [.. pressen.Select(p => new PresseAusgabe(p.Nummer, p.Bezeichnung, p.Gesperrt, p.Etagen, p.DickeVonMm, p.DickeBisMm))],
            await HobelzugabeAsync(dienste, ct)));
    }

    private static async Task<IResult> Auskunft(string? werkstoff, decimal? dicke, bool? gehobelt, decimal? laenge, decimal? breite, RessourcenDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(werkstoff))
        {
            fehler["werkstoff"] = "Den Werkstoff wählen.";
        }
        if (!Presszeitregeln.Dicke(dicke))
        {
            fehler["dicke"] = "Die Fertigdicke fehlt oder liegt nicht zwischen 0,1 und 1.000 mm (höchstens eine Nachkommastelle).";
        }
        foreach (var (feld, wert, name) in new[] { ("laenge", laenge, "Länge"), ("breite", breite, "Breite") })
        {
            if (wert is <= 0 or > Betriebsmittelregeln.MaxFormatMm)
            {
                fehler[feld] = $"Die {name} muss größer als 0 und höchstens 50.000 mm sein.";
            }
        }
        if (laenge is null != breite is null)
        {
            fehler.TryAdd(laenge is null ? "laenge" : "breite", "Zum Format gehören Länge und Breite. Ohne Format beide Felder leer lassen.");
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig("Anfrage", fehler);
        }

        var zugabe = await HobelzugabeAsync(dienste, ct);
        var roh = Presszeitregeln.Rohdicke(dicke!.Value, gehobelt == true, zugabe);
        var zeiten = (await db.Presszeiten.AsNoTracking().Where(z => z.Werkstoff == werkstoff!.Trim()).ToListAsync(ct)).Select(Zeit).ToList();
        var urteile = Pressenwahl.Waehle(new(roh, laenge, breite, gehobelt == true ? null : roh + Presszeitregeln.PressblankPlusMm), await Pressenstamm.PressenAsync(db, ct), await Pressenstamm.FormenAsync(db, ct), zeiten);
        return Results.Ok(new PressenauskunftAusgabe(roh, gehobelt == true ? null : roh + Presszeitregeln.PressblankPlusMm, gehobelt == true ? zugabe : null,
        [
            .. urteile.Select(u => new PressenurteilAusgabe(u.Presse.Nummer, u.Presse.Bezeichnung, u.Geeignet, u.Gruende,
                [.. u.Formen.Select(f => new PressformAusgabe(f.Nummer, f.Bezeichnung, f.LaengeMm, f.BreiteMm))],
                u.Presse.Etagen, u.Zeit?.ZyklusMin, u.Zeit?.JePlatteMin(u.Presse.Etagen), u.Zeit?.VorbereitungMin, u.Zeit is { Presse: null }, u.Zeit?.Bemerkung)),
        ]));
    }

    private static async Task<IResult> Anlegen(PresszeitEingabe eingabe, RessourcenDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        eingabe = Bereinigt(eingabe);
        // Vor der Transaktion lesen, sonst belegt die Anfrage zwei Verbindungen.
        var werkstoffe = await WerkstoffeAsync(dienste, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        if (await PruefeAsync(db, werkstoffe, eingabe, null, ct) is { } fehler)
        {
            return fehler;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var z = new PresszeitEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(z, eingabe, jetzt);
        db.Presszeiten.Add(z);
        if (await Antworten.SichernAsync(db, Was, "dickeVonMm", Doppelt, ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        return Results.Created($"/api/ressourcen/presszeiten/{z.Id}", await EinzelnAsync(db, werkstoffe, z, ct));
    }

    private static async Task<IResult> Aendern(Guid id, PresszeitEingabe eingabe, RessourcenDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        eingabe = Bereinigt(eingabe);
        // Vor der Transaktion lesen, sonst belegt die Anfrage zwei Verbindungen.
        var werkstoffe = await WerkstoffeAsync(dienste, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        var z = await db.Presszeiten.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (z.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, z.Version);
        }
        if (await PruefeAsync(db, werkstoffe, eingabe, z, ct) is { } fehler)
        {
            return fehler;
        }
        Uebernehmen(z, eingabe, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, z, eingabe.Version);
        if (await Antworten.SichernAsync(db, Was, "dickeVonMm", Doppelt, ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await EinzelnAsync(db, werkstoffe, z, ct));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, RessourcenDbContext db, CancellationToken ct)
    {
        var z = await db.Presszeiten.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != z.Version)
        {
            return Antworten.Konflikt(Was, z.Version);
        }
        db.Presszeiten.Remove(z);
        return await Antworten.SichernAsync(db, Was, "dickeVonMm", "", ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var werkstoff = await db.Presszeiten.Where(z => z.Id == id).Select(z => z.Werkstoff).FirstOrDefaultAsync(ct);
        return werkstoff is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Presszeit", werkstoff), rechte, ct));
    }

    private const string Doppelt = "Für diesen Beginn gibt es schon eine Zeile.";

    /// <summary>Prüfen und Sichern hintereinander je Mandant: Zwei gleichzeitige Zeilen könnten sich sonst überlappen.</summary>
    internal static Task SperreAsync(RessourcenDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, "presszeit", db.MandantNummer)}, 0))", ct);

    private static PresszeitEingabe Bereinigt(PresszeitEingabe e)
    {
        static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        return e with { Werkstoff = T(e.Werkstoff), Presse = T(e.Presse), Bemerkung = T(e.Bemerkung) };
    }

    private static async Task<IResult?> PruefeAsync(RessourcenDbContext db, IReadOnlyList<WerkstoffInfo>? werkstoffe, PresszeitEingabe e, PresszeitEintrag? vorhanden, CancellationToken ct)
    {
        var fehler = Presszeitregeln.Pruefe(new(e.Werkstoff, e.DickeVonMm, e.DickeBisMm, e.VorbereitungMin, e.HeizenMin, e.HaltenMin, e.KuehlenMin, e.EntnahmeMin, e.Bemerkung));
        // Ein inzwischen gesperrter Werkstoff bleibt an seiner Zeile gültig; ohne das Modul Material zählt die Nummer, wie sie dasteht.
        if (!fehler.ContainsKey("werkstoff") && e.Werkstoff != vorhanden?.Werkstoff && werkstoffe is not null
            && !werkstoffe.Any(w => w.Nummer == e.Werkstoff && w is { Art: Kunststoff, Gesperrt: false }))
        {
            fehler["werkstoff"] = $"{e.Werkstoff} gibt es nicht als Kunststoff, oder der Werkstoff ist gesperrt.";
        }
        if (e.Presse is { } presse && presse != vorhanden?.Presse && !(await Pressenstamm.PressenAsync(db, ct)).Any(p => p.Nummer == presse))
        {
            fehler["presse"] = $"Der Arbeitsplatz {presse} ist keine Presse (Technologie Plattenpressen fehlt).";
        }
        if (e is { DickeVonMm: { } von, DickeBisMm: { } bis } && !fehler.Keys.Any(k => k is "werkstoff" or "dickeVonMm" or "dickeBisMm"))
        {
            var id = vorhanden?.Id;
            var andere = await db.Presszeiten.AsNoTracking().Where(z => z.Werkstoff == e.Werkstoff && z.Presse == e.Presse && z.Id != id).ToListAsync(ct);
            if (Presszeitregeln.Ueberlappung(new(von, bis), andere.Select(z => new Dickenbereich(z.DickeVonMm, z.DickeBisMm))) is { } ueberlappt)
            {
                fehler["dickeVonMm"] = ueberlappt;
            }
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null;
    }

    private static void Uebernehmen(PresszeitEintrag z, PresszeitEingabe e, DateTimeOffset jetzt)
    {
        z.Werkstoff = e.Werkstoff!;
        z.Presse = e.Presse;
        z.DickeVonMm = e.DickeVonMm!.Value;
        z.DickeBisMm = e.DickeBisMm!.Value;
        z.VorbereitungMin = e.VorbereitungMin!.Value;
        z.HeizenMin = e.HeizenMin!.Value;
        z.HaltenMin = e.HaltenMin!.Value;
        z.KuehlenMin = e.KuehlenMin!.Value;
        z.EntnahmeMin = e.EntnahmeMin!.Value;
        z.Bemerkung = e.Bemerkung;
        z.GeaendertAm = jetzt;
    }

    private static Presszeit Zeit(PresszeitEintrag z) =>
        new(z.Presse, z.DickeVonMm, z.DickeBisMm, z.VorbereitungMin, z.HeizenMin, z.HaltenMin, z.KuehlenMin, z.EntnahmeMin, z.Bemerkung);

    private static async Task<PresszeitAusgabe> EinzelnAsync(RessourcenDbContext db, IReadOnlyList<WerkstoffInfo>? werkstoffe, PresszeitEintrag z, CancellationToken ct) =>
        Ausgabe(z, await db.Presszeiten.AsNoTracking().Where(x => x.Werkstoff == z.Werkstoff).ToListAsync(ct), await Pressenstamm.PressenAsync(db, ct),
            (werkstoffe ?? []).ToDictionary(w => w.Nummer, w => w.Bezeichnung));

    private static PresszeitAusgabe Ausgabe(PresszeitEintrag z, IReadOnlyList<PresszeitEintrag> alle, IReadOnlyList<Presse> pressen, IReadOnlyDictionary<string, string> werkstoffe)
    {
        var zeit = Zeit(z);
        // Eine Zeile für alle Pressen gilt nur, wo der Dickenbereich der Presse sie berührt und keine eigene Zeile der Presse sie ganz ersetzt.
        var gilt = z.Presse is { } eigene
            ? pressen.Where(p => p.Nummer == eigene)
            : pressen.Where(p => !p.Gesperrt && p.Bereich is { } b && Wirksam(z, b, alle.Where(x => x.Werkstoff == z.Werkstoff && x.Presse == p.Nummer)));
        return new PresszeitAusgabe(z.Id, z.Werkstoff, werkstoffe.GetValueOrDefault(z.Werkstoff), z.Presse, pressen.FirstOrDefault(p => p.Nummer == z.Presse)?.Bezeichnung,
            z.DickeVonMm, z.DickeBisMm, z.VorbereitungMin, z.HeizenMin, z.HaltenMin, z.KuehlenMin, z.EntnahmeMin, zeit.ZyklusMin, zeit.VorbereitungBestimmt,
            [.. gilt.Select(p => new PlattenzeitAusgabe(p.Nummer, p.Bezeichnung, p.Etagen, zeit.JePlatteMin(p.Etagen)))], z.Bemerkung, z.Version, z.GeaendertAm);
    }

    private static bool Wirksam(PresszeitEintrag z, Dickenbereich presse, IEnumerable<PresszeitEintrag> eigene)
    {
        var (von, bis) = (Math.Max(z.DickeVonMm, presse.VonMm), Math.Min(z.DickeBisMm, presse.BisMm));
        return von <= bis && Presszeitregeln.Luecken(new(von, bis), eigene.Select(e => new Dickenbereich(e.DickeVonMm, e.DickeBisMm))).Count > 0;
    }

    private static IEnumerable<PresszeitLuecke> Luecken(string werkstoff, IReadOnlyList<PresszeitEintrag> zeilen, IReadOnlyList<Presse> pressen)
    {
        var mitBereich = pressen.Where(p => !p.Gesperrt && p.Bereich is not null).ToList();
        PresszeitLuecke Luecke(Presse? p, Dickenbereich gesamt) => new(werkstoff, p?.Nummer, p?.Bezeichnung, Presszeitregeln.Luecken(gesamt,
            zeilen.Where(z => p is null || z.Presse is null || z.Presse == p.Nummer).Select(z => new Dickenbereich(z.DickeVonMm, z.DickeBisMm))));
        return (mitBereich.Count > 0
                ? mitBereich.Select(p => Luecke(p, p.Bereich!))
                : [Luecke(null, new(zeilen.Min(z => z.DickeVonMm), zeilen.Max(z => z.DickeBisMm)))])
            .Where(l => l.Bereiche.Count > 0);
    }

    /// <summary>Alle Werkstoffe; null ohne das Modul Material.</summary>
    private static async Task<IReadOnlyList<WerkstoffInfo>?> WerkstoffeAsync(IServiceProvider dienste, CancellationToken ct) =>
        dienste.GetService<IWerkstoffAuskunft>() is { } auskunft ? await auskunft.AlleAsync(ct) : null;

    /// <summary>Hobelzugabe aus OMB2, mindestens 2 mm insgesamt.</summary>
    private static async Task<decimal> HobelzugabeAsync(IServiceProvider dienste, CancellationToken ct) =>
        Math.Max(Presszeitregeln.MinHobelzugabeMm, dienste.GetService<IZuschnittvorgaben>() is { } vorgaben ? (await vorgaben.LesenAsync(ct)).HobelzugabeMm : 0m);
}

/// <summary>Werkstoffe mit gepflegten Presszeiten lassen sich nicht löschen.</summary>
internal sealed class Presszeitverwendung(RessourcenDbContext db) : IWerkstoffverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string werkstoff, CancellationToken ct = default) =>
        await db.Presszeiten.AsNoTracking().AnyAsync(z => z.Werkstoff == werkstoff, ct) ? ["Presszeiten (OP4P)"] : [];
}
