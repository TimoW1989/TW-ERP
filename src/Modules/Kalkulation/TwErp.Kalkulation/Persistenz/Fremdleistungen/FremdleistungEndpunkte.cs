using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Kalkulation.Persistenz.Fremdleistungen;

/// <summary>Preis in KA12. <paramref name="Alt"/>: Stand älter als <see cref="Standregeln.PreisAltTage"/> Tage; <paramref name="Gueltig"/>: heute anwendbar.</summary>
public sealed record Fremdpreiszeile(
    Guid Id, int Version, string? Lieferant, string? Lieferantennummer, Abrechnungsbasis Basis, IReadOnlyList<Preisstufe> Staffel, decimal MindestpreisEuro, decimal TransportEuro, int? LieferzeitAt,
    DateOnly Stand, DateOnly? GueltigAb, DateOnly? GueltigBis, string? Bemerkung, bool Gueltig, bool Alt);

public sealed record Fremdleistungsart(string Kennung, int Version, string Bezeichnung, IReadOnlyList<string> Suchbegriffe, bool Gesperrt, IReadOnlyList<Fremdpreiszeile> Preise);

public sealed record FremdartEingabe(string? Bezeichnung, IReadOnlyList<string>? Suchbegriffe, bool Gesperrt = false, int Version = 0);

/// <param name="Stand">Leer = heute.</param>
public sealed record FremdpreisEingabe(
    string? Lieferant, string? Lieferantennummer, Abrechnungsbasis Basis, IReadOnlyList<Preisstufe>? Staffel, decimal MindestpreisEuro = 0m, decimal TransportEuro = 0m, int? LieferzeitAt = null,
    DateOnly? Stand = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null, string? Bemerkung = null, int Version = 0);

/// <summary>Bedarf, zu dem ein Preis gesucht wird; <paramref name="Staffelmengen"/>: weitere Mengen, bei denen ein anderer Lieferant günstiger sein kann.</summary>
public sealed record Fremdpreisanfrage(string? Art, int Losgroesse, int Einstellteile = 0, decimal AusschussProzent = 0m, decimal? FertiggewichtKg = null, decimal? OberflaecheM2 = null, IReadOnlyList<int>? Staffelmengen = null);

/// <param name="Fremd">Werte für den Fremdarbeitsgang; null, wenn ausgeschlossen.</param>
public sealed record Fremdpreisangebot(string? Lieferant, Fremdbezug? Fremd, decimal? KostenJeLos, bool MindestpreisGreift, bool Alt, string? Ausschluss);

/// <param name="Angebote">Wählbare zuerst, vom günstigsten an; das erste ist der Vorschlag.</param>
/// <param name="Kostenweg">Begründung mit Beträgen (Feldrecht Kosten).</param>
/// <param name="AndereMengen">Staffelmengen, bei denen ein anderer Preis günstiger ist, als Klartext ohne Beträge.</param>
public sealed record Fremdvorschlag(string Art, string Bezeichnung, IReadOnlyList<Fremdpreisangebot> Angebote, string Kostenweg, IReadOnlyList<string> AndereMengen);

/// <summary>Fremdleistungsart, die zur Oberfläche laut Zeichnung passt.</summary>
public sealed record Oberflaechenvorschlag(string Art, string Bezeichnung, string Begriff, string Oberflaeche);

/// <param name="Angenommen">false = „nicht nötig“.</param>
public sealed record Oberflaechenentscheidung(string? Artikel, string? Index, string? Oberflaeche, string? Art, bool Angenommen);

/// <summary>Preise für Fremdleistungen (KA12) unter <c>/api/kalkulation/fremdleistungen</c>: Arten, Preise je Lieferant, Vorschlag für den Fremdarbeitsgang.</summary>
internal static class FremdleistungEndpunkte
{
    public const decimal BetragMax = 1_000_000m;

    /// <summary>Automatik „Fremdleistung aus der Zeichnung vorschlagen“, je Mandant abschaltbar (SM36).</summary>
    public static AutomatikDefinition Automatik { get; } = new("kalkulation.fremdleistung.vorschlagen", "Fremdleistung aus der Zeichnung vorschlagen",
        "Erkennt in der Oberfläche laut Zeichnung („verzinkt“, „eloxiert“) eine in KA12 gepflegte Fremdleistung und bietet den Fremdarbeitsgang mit dem günstigsten gültigen Preis an. Übernommen wird nur auf Knopfdruck.",
        Automatikstufe.Vorschlagen);

    private const string Was = "Die Fremdleistung";
    private const string Preis = "Der Preis";

    public static void MapFremdleistungen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/fremdleistungen");
        g.MapGet("", Liste).Berechtigung(KalkulationBerechtigungen.FremdleistungSehen);
        g.MapGet("/{kennung}/aenderungen", Aenderungen).Berechtigung(KalkulationBerechtigungen.FremdleistungSehen);
        g.MapGet("/preise/{id:guid}/aenderungen", Preisaenderungen).Berechtigung(KalkulationBerechtigungen.FremdleistungSehen);
        g.MapPost("", Anlegen).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        g.MapPost("/uebliche", Uebliche).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        g.MapPut("/{kennung}", Aendern).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        g.MapDelete("/{kennung}", Loeschen).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        g.MapPost("/{kennung}/preise", PreisAnlegen).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        g.MapPut("/preise/{id:guid}", PreisAendern).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        g.MapDelete("/preise/{id:guid}", PreisLoeschen).Berechtigung(KalkulationBerechtigungen.FremdleistungAendern);
        // Beim Kalkulieren: rechnet nur, sichert nichts.
        g.MapPost("/vorschlag", Vorschlagen).Berechtigung(KalkulationBerechtigungen.FremdleistungSehen);
        g.MapGet("/oberflaeche", Erkennen).Berechtigung(KalkulationBerechtigungen.FremdleistungSehen);
        g.MapPost("/oberflaeche", Entscheiden).Berechtigung(KalkulationBerechtigungen.Aendern);
    }

    // ---------- Lesen ----------

    private static async Task<IResult> Liste(KalkulationDbContext db, CancellationToken ct) => Results.Ok(await ArtenAsync(db, null, ct));

    private static async Task<List<Fremdleistungsart>> ArtenAsync(KalkulationDbContext db, string? nur, CancellationToken ct)
    {
        var arten = await db.Fremdleistungsarten.AsNoTracking().Where(a => nur == null || a.Kennung == nur).OrderBy(a => a.Bezeichnung).ToListAsync(ct);
        var preise = await db.Fremdleistungspreise.AsNoTracking().Include(p => p.Staffel).Where(p => nur == null || p.Art == nur).ToListAsync(ct);
        return arten.ConvertAll(a => Ausgabe(a, preise.Where(p => p.Art == a.Kennung)));
    }

    private static Fremdleistungsart Ausgabe(FremdleistungsartEintrag a, IEnumerable<FremdleistungspreisEintrag> preise)
    {
        var heute = Materialstamm.Heute();
        return new(a.Kennung, a.Version, a.Bezeichnung, Begriffe(a), a.Gesperrt,
            [.. preise.OrderBy(p => p.Lieferant is null).ThenBy(p => p.Lieferant, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(p => p.Stand).ThenBy(p => p.Id).Select(p => new Fremdpreiszeile(p.Id, p.Version, p.Lieferant, p.Lieferantennummer, p.Basis,
                p.Stufen, p.MindestpreisEuro, p.TransportEuro, p.LieferzeitAt, p.Stand, p.GueltigAb, p.GueltigBis, p.Bemerkung, !(p.GueltigAb > heute) && !(p.GueltigBis < heute), Standregeln.Veraltet(p.Stand, heute)))]);
    }

    private static string[] Begriffe(FremdleistungsartEintrag a) => a.Suchbegriffe.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static async Task<IResult> Aenderungen(string kennung, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Fremdleistung", kennung), rechte, ct));

    private static async Task<IResult> Preisaenderungen(Guid id, KalkulationDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Fremdleistungspreis", id.ToString()), rechte, ct));

    // ---------- Arten ----------

    private static async Task<IResult> Anlegen(FremdartEingabe? e, KalkulationDbContext db, CancellationToken ct)
    {
        var a = new FremdleistungsartEintrag { Id = Guid.CreateVersion7(), MandantNummer = db.MandantNummer, GeaendertAm = DateTimeOffset.UtcNow, Version = 1 };
        if (Uebernehmen(a, e) is { Count: > 0 } fehler)
        {
            return Ungueltig(fehler);
        }
        a.Kennung = Kennung(a.Bezeichnung);
        if (a.Kennung.Length == 0)
        {
            return Ungueltig(new() { ["bezeichnung"] = "Die Bezeichnung braucht Buchstaben oder Ziffern." });
        }
        db.Fremdleistungsarten.Add(a);
        return await SichernAsync(db, a.Kennung, neu: true, $"„{a.Bezeichnung}“ gibt es schon.", ct);
    }

    /// <summary>Übliche Oberflächen- und Wärmebehandlungen mit Suchbegriffen, ohne Preise; vorhandene bleiben unverändert.</summary>
    private static async Task<IResult> Uebliche(KalkulationDbContext db, CancellationToken ct)
    {
        await UeblicheAsync(db, db.MandantNummer, ct);
        return Results.Ok(await ArtenAsync(db, null, ct));
    }

    public static async Task UeblicheAsync(KalkulationDbContext db, string mandant, CancellationToken ct)
    {
        var vorhanden = (await db.Fremdleistungsarten.IgnoreQueryFilters().Where(a => a.MandantNummer == mandant).Select(a => a.Kennung).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var jetzt = DateTimeOffset.UtcNow;
        foreach (var (bezeichnung, begriffe) in Uebliches.Where(u => !vorhanden.Contains(Kennung(u.Bezeichnung))))
        {
            db.Fremdleistungsarten.Add(new() { Id = Guid.CreateVersion7(), MandantNummer = mandant, Kennung = Kennung(bezeichnung), Bezeichnung = bezeichnung, Suchbegriffe = begriffe, GeaendertAm = jetzt, Version = 1 });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Wörter, wie sie auf deutschen und englischen Zeichnungen stehen; je Mandant änderbar.</summary>
    internal static IReadOnlyList<(string Bezeichnung, string Suchbegriffe)> Uebliches { get; } =
    [
        ("Verzinken", "verzink, galvanisch verzinkt, feuerverzinkt, galv. verz, Fe/Zn, zinc plated, galvanized, galvanised"),
        ("Eloxieren", "elox, harteloxiert, anodis, anodiz, E6/EV1"),
        ("Brünieren", "brünier, bruenier, black oxide, blackened"),
        ("Phosphatieren", "phosphat, bonder"),
        ("Pulverbeschichten", "pulverbeschicht, gepulvert, powder coat"),
        ("Härten", "gehärtet, härten, einsatzgehärtet, induktiv gehärtet, vergütet, nitriert, hardened"),
    ];

    private static async Task<IResult> Aendern(string kennung, FremdartEingabe? e, KalkulationDbContext db, CancellationToken ct)
    {
        if (await db.Fremdleistungsarten.FirstOrDefaultAsync(a => a.Kennung == kennung, ct) is not { } a)
        {
            return NichtGefunden(Was);
        }
        if (a.Version != e?.Version)
        {
            return Konflikt(Was, a.Version);
        }
        if (Uebernehmen(a, e) is { Count: > 0 } fehler)
        {
            return Ungueltig(fehler);
        }
        a.Version++;
        a.GeaendertAm = DateTimeOffset.UtcNow;
        return await SichernAsync(db, kennung, neu: false, "", ct);
    }

    private static Dictionary<string, string> Uebernehmen(FremdleistungsartEintrag a, FremdartEingabe? e)
    {
        var fehler = new Dictionary<string, string>();
        var bezeichnung = Materialstamm.Leer(e?.Bezeichnung);
        if (bezeichnung is null || bezeichnung.Length > FremdleistungsartEintrag.BezeichnungMaxLaenge)
        {
            fehler["bezeichnung"] = bezeichnung is null ? "Die Bezeichnung fehlt." : $"Höchstens {FremdleistungsartEintrag.BezeichnungMaxLaenge} Zeichen.";
        }
        var begriffe = string.Join(", ", (e?.Suchbegriffe ?? []).SelectMany(b => (b ?? "").Split(',')).Select(b => b.Trim()).Where(b => b.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        if (begriffe.Length > FremdleistungsartEintrag.SuchbegriffeMaxLaenge)
        {
            fehler["suchbegriffe"] = $"Zusammen höchstens {FremdleistungsartEintrag.SuchbegriffeMaxLaenge} Zeichen.";
        }
        if (fehler.Count == 0)
        {
            (a.Bezeichnung, a.Suchbegriffe, a.Gesperrt) = (bezeichnung!, begriffe, e!.Gesperrt);
        }
        return fehler;
    }

    /// <summary>„Brünieren“ → BRUENIEREN; Zeichen außer Buchstaben und Ziffern werden Bindestriche.</summary>
    internal static string Kennung(string bezeichnung)
    {
        var s = new StringBuilder();
        foreach (var c in bezeichnung.Normalize(NormalizationForm.FormC).ToUpperInvariant())
        {
            _ = c switch
            {
                'Ä' => s.Append("AE"),
                'Ö' => s.Append("OE"),
                'Ü' => s.Append("UE"),
                'ß' or 'ẞ' => s.Append("SS"),
                _ => s.Append(char.IsAsciiLetterOrDigit(c) ? c : '-'),
            };
        }
        var kurz = string.Join('-', s.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        return kurz[..Math.Min(kurz.Length, FremdleistungsartEintrag.KennungMaxLaenge)].TrimEnd('-');
    }

    private static async Task<IResult> Loeschen(string kennung, int? version, KalkulationDbContext db, CancellationToken ct)
    {
        if (await db.Fremdleistungsarten.FirstOrDefaultAsync(a => a.Kennung == kennung, ct) is not { } a)
        {
            return NichtGefunden(Was);
        }
        if (version is { } v && v != a.Version)
        {
            return Konflikt(Was, a.Version);
        }
        var kalkulationen = await db.Kalkulationen.CountAsync(k => k.Arbeitsgaenge.Any(x => x.FremdArt == kennung), ct);
        var folgen = await db.Arbeitsgangfolgen.CountAsync(f => f.Zeilen.Any(z => z.FremdArt == kennung), ct);
        if (kalkulationen + folgen > 0)
        {
            return Results.Problem(title: "Fremdleistung wird verwendet", detail: $"{a.Bezeichnung} steht in {kalkulationen} Kalkulationen und {folgen} Arbeitsgangfolgen. Sperren statt löschen.", statusCode: StatusCodes.Status409Conflict);
        }
        db.Fremdleistungsarten.Remove(a);
        return await EntfernenAsync(db, Was, ct);
    }

    // ---------- Preise ----------

    private static async Task<IResult> PreisAnlegen(string kennung, FremdpreisEingabe? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (!await db.Fremdleistungsarten.AnyAsync(a => a.Kennung == kennung, ct))
        {
            return NichtGefunden(Was);
        }
        var p = new FremdleistungspreisEintrag { Id = Guid.CreateVersion7(), MandantNummer = db.MandantNummer, Art = kennung, Version = 1 };
        if (await UebernehmenAsync(p, e, dienste, ct) is { Count: > 0 } fehler)
        {
            return Ungueltig(fehler);
        }
        db.Fremdleistungspreise.Add(p);
        return await SichernAsync(db, kennung, neu: true, "", ct);
    }

    private static async Task<IResult> PreisAendern(Guid id, FremdpreisEingabe? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Fremdleistungspreise.Include(p => p.Staffel).FirstOrDefaultAsync(p => p.Id == id, ct) is not { } p)
        {
            return NichtGefunden(Preis);
        }
        if (p.Version != e?.Version)
        {
            return Konflikt(Preis, p.Version);
        }
        if (await UebernehmenAsync(p, e, dienste, ct) is { Count: > 0 } fehler)
        {
            return Ungueltig(fehler);
        }
        p.Version++;
        return await SichernAsync(db, p.Art, neu: false, "", ct);
    }

    private static async Task<IResult> PreisLoeschen(Guid id, int? version, KalkulationDbContext db, CancellationToken ct)
    {
        // Kalkulationen behalten ihren Stand von damals und melden, dass es den Preis nicht mehr gibt.
        if (await db.Fremdleistungspreise.FirstOrDefaultAsync(p => p.Id == id, ct) is not { } p)
        {
            return NichtGefunden(Preis);
        }
        if (version is { } v && v != p.Version)
        {
            return Konflikt(Preis, p.Version);
        }
        db.Fremdleistungspreise.Remove(p);
        return await EntfernenAsync(db, Preis, ct);
    }

    private static async Task<Dictionary<string, string>> UebernehmenAsync(FremdleistungspreisEintrag p, FremdpreisEingabe? e, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (e is null)
        {
            fehler["staffel"] = "Der Preis fehlt.";
            return fehler;
        }
        var heute = Materialstamm.Heute();
        var staffel = e.Staffel?.Where(s => s is not null).OrderBy(s => s.AbMenge).ToList();
        if (!Enum.IsDefined(e.Basis))
        {
            fehler["basis"] = "Die Abrechnung fehlt.";
        }
        if (Fremdstaffel.Pruefe(e.Basis, staffel) is { } falsch)
        {
            fehler["staffel"] = falsch;
        }
        else if (staffel!.Any(s => s.PreisEuro > BetragMax || decimal.Round(s.PreisEuro, 6) != s.PreisEuro || decimal.Round(s.AbMenge, 6) != s.AbMenge))
        {
            fehler["staffel"] = "Preise und Mengen höchstens 1.000.000 mit 6 Nachkommastellen.";
        }
        if (e.MindestpreisEuro is < 0 or > BetragMax)
        {
            fehler["mindestpreisEuro"] = "Der Mindestpreis liegt zwischen 0 und 1.000.000 €.";
        }
        if (e.TransportEuro is < 0 or > BetragMax)
        {
            fehler["transportEuro"] = "Der Transport liegt zwischen 0 und 1.000.000 €.";
        }
        if (e.LieferzeitAt is < 0 or > 999)
        {
            fehler["lieferzeitAt"] = "Die Lieferzeit liegt zwischen 0 und 999 Arbeitstagen.";
        }
        if (e.Stand > heute)
        {
            fehler["stand"] = "Der Stand liegt in der Zukunft.";
        }
        if (e.GueltigBis < e.GueltigAb)
        {
            fehler["gueltigBis"] = "Das Ende liegt vor dem Beginn.";
        }
        var (lieferant, bemerkung, nummer) = (Materialstamm.Leer(e.Lieferant), Materialstamm.Leer(e.Bemerkung), Materialstamm.Leer(e.Lieferantennummer));
        if (lieferant?.Length > FremdleistungspreisEintrag.LieferantMaxLaenge)
        {
            fehler["lieferant"] = $"Höchstens {FremdleistungspreisEintrag.LieferantMaxLaenge} Zeichen.";
        }
        if (bemerkung?.Length > FremdleistungspreisEintrag.BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {FremdleistungspreisEintrag.BemerkungMaxLaenge} Zeichen.";
        }
        if (nummer is not null && nummer != p.Lieferantennummer && dienste.GetService<ILieferantenAuskunft>() is { } auskunft)
        {
            if (await auskunft.LesenAsync(nummer, ct) is { } info)
            {
                (nummer, lieferant) = (info.Nummer, info.Kurzname);
            }
            else
            {
                fehler["lieferant"] = $"Den Partner {nummer} gibt es als Lieferanten oder Fremdbearbeiter nicht.";
            }
        }
        if (fehler.Count > 0)
        {
            return fehler;
        }
        if (nummer != p.Lieferantennummer)
        {
            p.LieferantLauf = null;
        }
        (p.Lieferant, p.Lieferantennummer, p.Basis, p.MindestpreisEuro, p.TransportEuro, p.LieferzeitAt, p.Stand, p.GueltigAb, p.GueltigBis, p.Bemerkung, p.GeaendertAm) =
            (lieferant, nummer, e.Basis, e.MindestpreisEuro, e.TransportEuro, e.LieferzeitAt, e.Stand ?? heute, e.GueltigAb, e.GueltigBis, bemerkung, DateTimeOffset.UtcNow);
        foreach (var weg in p.Staffel.Where(s => staffel!.All(n => n.AbMenge != s.AbMenge)).ToList())
        {
            p.Staffel.Remove(weg);
        }
        foreach (var neu in staffel!)
        {
            if (p.Staffel.FirstOrDefault(s => s.AbMenge == neu.AbMenge) is { } alt)
            {
                alt.PreisEuro = neu.PreisEuro;
            }
            else
            {
                p.Staffel.Add(new() { AbMenge = neu.AbMenge, PreisEuro = neu.PreisEuro });
            }
        }
        return fehler;
    }

    // ---------- Beim Kalkulieren ----------

    private static async Task<IResult> Vorschlagen(Fremdpreisanfrage? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (e is null || e.Losgroesse is <= 0 or > Rechenkern.Grenzen.Menge || e.Einstellteile is < 0 or > Rechenkern.Grenzen.Einstellteile || e.AusschussProzent is < 0 or >= 100
            || e.FertiggewichtKg > Rechenkern.Grenzen.GewichtOderFlaeche || e.OberflaecheM2 > Rechenkern.Grenzen.GewichtOderFlaeche)
        {
            return Ungueltig(new() { ["losgroesse"] = "Für den Preis zuerst die Losgröße und gültige Angaben zum Teil eintragen." });
        }
        if (await db.Fremdleistungsarten.AsNoTracking().FirstOrDefaultAsync(a => a.Kennung == e.Art, ct) is not { } art)
        {
            return NichtGefunden(Was);
        }
        var eintraege = await db.Fremdleistungspreise.AsNoTracking().Include(p => p.Staffel).Where(p => p.Art == art.Kennung).ToListAsync(ct);
        var gesperrt = await Fremdpreisstamm.GesperrteAsync(dienste, eintraege.Select(p => p.Lieferantennummer), ct);
        var heute = Materialstamm.Heute();
        var bedarf = new Fremdbedarf(e.Losgroesse, e.Einstellteile, e.AusschussProzent, e.FertiggewichtKg, e.OberflaecheM2);
        var preise = eintraege.ConvertAll(p => p.ZuDomain());
        var v = Fremdpreiswahl.Waehle(preise, bedarf, heute, gesperrt);
        var andere = (e.Staffelmengen ?? []).Where(m => m is > 0 and <= Rechenkern.Grenzen.Menge && m != e.Losgroesse).Distinct().Order().Take(10)
            .Select(m => (Menge: m, Fremdpreiswahl.Waehle(preise, bedarf with { Losgroesse = m }, heute, gesperrt).Bestes)).Where(x => x.Bestes is not null && x.Bestes.Preis.Id != v.Bestes?.Preis.Id)
            .Select(x => $"Bei {x.Menge.ToString("N0", CultureInfo.GetCultureInfo("de-DE"))} Stk ist {x.Bestes!.Preis.Lieferant ?? "der Richtwert ohne Lieferant"} günstiger.");
        return Results.Ok(new Fremdvorschlag(art.Kennung, art.Bezeichnung,
            [.. v.Angebote.Select(a => new Fremdpreisangebot(a.Preis.Lieferant, a.Ausschluss is null ? Fremdpreisstamm.Bezug(eintraege.First(p => p.Id == a.Preis.Id)) with { PreisEuro = a.PreisEuro!.Value } : null,
                a.KostenJeLos, a.MindestpreisGreift, Standregeln.Veraltet(a.Preis.Stand, heute), a.Ausschluss is { } grund ? Fremdpreiswahl.Text(grund) : null))],
            v.Begruendung, [.. andere]));
    }

    private static async Task<Oberflaechenvorschlag?> FindeAsync(string? oberflaeche, KalkulationDbContext db, CancellationToken ct)
    {
        if (Materialstamm.Leer(oberflaeche) is not { Length: <= 500 } text)
        {
            return null;
        }
        var arten = await db.Fremdleistungsarten.AsNoTracking().Where(a => !a.Gesperrt).ToListAsync(ct);
        return Oberflaechenerkennung.Finde(text, arten.Select(a => new Erkennungsart(a.Kennung, Begriffe(a)))) is { } treffer
            ? new(treffer.Kennung, arten.First(a => a.Kennung == treffer.Kennung).Bezeichnung, treffer.Begriff, text) : null;
    }

    private static async Task<IResult> Erkennen(string? text, KalkulationDbContext db, IAutomatiken automatiken, CancellationToken ct) =>
        await automatiken.IstAktivAsync(Automatik.Kennung, ct) && await FindeAsync(text, db, ct) is { } v ? Results.Ok(v) : Results.NoContent();

    /// <summary>Was aus dem Vorschlag wurde (SM36 zählt mit). Der Vorschlag selbst wird erst mit der Entscheidung festgehalten: Ansehen ändert nichts.</summary>
    private static async Task<IResult> Entscheiden(Oberflaechenentscheidung? e, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (Materialstamm.Leer(e?.Artikel) is { Length: <= KalkulationEintrag.ArtikelMaxLaenge } artikel && dienste.GetService<IVorschlaege>() is { } speicher && await FindeAsync(e!.Oberflaeche, db, ct) is { } v)
        {
            var bezug = new Objektbezug("material", "Artikelindex", $"{artikel}/{Materialstamm.Leer(e.Index)}");
            if (await speicher.VorschlagenAsync(new(Automatik.Kennung, bezug, "fremdleistung", v.Art, $"Oberfläche laut Zeichnung: {v.Oberflaeche[..Math.Min(v.Oberflaeche.Length, 200)]}"), ct) is { } stand)
            {
                await speicher.EntscheidenAsync(stand.Id, e.Angenommen ? e.Art ?? v.Art : null, ct);
            }
        }
        return Results.NoContent();
    }

    // ---------- Antworten ----------

    private static async Task<IResult> SichernAsync(KalkulationDbContext db, string kennung, bool neu, string doppelt, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return doppelt.Length > 0 && ex is not DbUpdateConcurrencyException ? Ungueltig(new() { ["bezeichnung"] = doppelt }) : Konflikt(Was, null);
        }
        var stand = (await ArtenAsync(db, kennung, ct)).FirstOrDefault();
        return stand is null ? NichtGefunden(Was) : neu ? Results.Created($"/api/kalkulation/fremdleistungen/{kennung}", stand) : Results.Ok(stand);
    }

    private static async Task<IResult> EntfernenAsync(KalkulationDbContext db, string was, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt(was, null);
        }
        return Results.NoContent();
    }

    private static IResult Ungueltig(Dictionary<string, string> fehler) =>
        Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), title: "Nicht gesichert", detail: string.Join(" ", fehler.Values));

    private static IResult NichtGefunden(string was) => Results.Problem(title: $"{was} wurde nicht gefunden", detail: $"{was} gibt es in diesem Mandanten nicht (mehr).", statusCode: StatusCodes.Status404NotFound);

    private static IResult Konflikt(string was, int? aktuelle) => Results.Problem(title: $"{was} wurde inzwischen geändert", detail: $"{was} hat gerade jemand anderes geändert. Bitte neu laden und erneut eingeben.",
        statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelle });
}
