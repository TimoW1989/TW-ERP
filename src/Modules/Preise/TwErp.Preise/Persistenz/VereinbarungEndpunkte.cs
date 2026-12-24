using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Von Hand erfasste Vereinbarung; Belege anderer Module kommen über <see cref="IPreisvereinbarung"/>.</summary>
/// <param name="Beleg">Worin der Preis vereinbart ist, z. B. „Bestellung 4711“.</param>
internal sealed record VereinbarungEingabe(string? Kunde = null, string? Artikel = null, string? Index = null, string? Waehrung = null, string? Einheit = null, decimal? Preismenge = null,
    IReadOnlyList<Staffelstufe>? Stufen = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null, string? Belegart = null, string? Belegnummer = null, string? Bemerkung = null);

/// <param name="LetzterTag">Letzter Tag, an dem sie gilt, frühestens heute; null zieht sie ganz zurück.</param>
internal sealed record Beendeneingabe(int Version, DateOnly? LetzterTag = null, string? Grund = null);

/// <param name="AbgeloestDurch">Nummer der neueren Vereinbarung, nach der der Kunde heute zahlt.</param>
/// <param name="Transaktion">Öffnet den Herkunftsbeleg, z. B. „VA23 2000001“; null, wenn ihn niemand auflöst oder der Benutzer ihn nicht sehen darf.</param>
internal sealed record VereinbarungZeile(Guid Id, string Nummer, string Kunde, string Kundenname, string Artikel, string? Index, string? ArtikelBezeichnung, string Waehrung, string Einheit, decimal Preismenge,
    IReadOnlyList<Staffelstufe> Stufen, DateOnly GueltigAb, DateOnly? GueltigBis, Listenstand Stand, string? AbgeloestDurch, string Beleg, Objektbezug? Objekt, string? Transaktion, string? Bemerkung, string? Endegrund, string ErstelltVon,
    DateTimeOffset GeaendertAm, int Version);

/// <summary>Preise am Kunden (Partnerseite): seine Blätter und die Vereinbarungen, die gelten oder noch kommen.</summary>
/// <param name="Vereinbarungen">Höchstens fünf, die zuletzt begonnenen zuerst; alle stehen in VK19.</param>
internal sealed record Kundenpreise(IReadOnlyList<KundenlisteInfo> Listen, IReadOnlyList<VereinbarungZeile> Vereinbarungen, int AnzahlVereinbarungen);

/// <summary>Vereinbarte Preise (VK19) unter <c>/api/preise/vereinbarungen</c>.</summary>
internal static class VereinbarungEndpunkte
{
    private const string Was = "Preisvereinbarung";
    private const int AmKunden = 5;

    public static void MapVereinbarungen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/vereinbarungen");
        g.MapGet("", Suchen).Seitenweise<VereinbarungZeile>(Sortierung).Berechtigung(PreiseBerechtigungen.ListeSehen);
        g.MapPost("", Anlegen).Berechtigung(PreiseBerechtigungen.VereinbarungAendern);
        g.MapPost("/pruefen", async (VereinbarungEingabe e, IPreisvereinbarung dienst, CancellationToken ct) => Antwort((await dienst.VorschlagenAsync([Wunsch(e)], ct))[0])).Berechtigung(PreiseBerechtigungen.VereinbarungAendern);
        g.MapPost("/{id:guid}/beenden", Beenden).Berechtigung(PreiseBerechtigungen.VereinbarungAendern);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(PreiseBerechtigungen.ListeSehen);
    }

    public static void MapKundenpreise(this RouteGroupBuilder api) =>
        api.MapGet("/kunden/{nummer}", async (string nummer, IPreisAuskunft auskunft, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        {
            var heute = ListenEndpunkte.Heute();
            var kunden = await ListenEndpunkte.KundennummernAsync(nummer, dienste, ct);
            var gelten = db.Vereinbarungen.AsNoTracking().Where(v => kunden.Contains(v.Kunde) && !v.Zurueckgezogen && (v.GueltigBis == null || v.GueltigBis >= heute));
            var erste = await gelten.OrderByDescending(v => v.GueltigAb).ThenByDescending(v => v.Nummer).Take(AmKunden).ToListAsync(ct);
            return Results.Ok(new Kundenpreise(await auskunft.ListenZuKundeAsync(nummer, ct), await ZeilenAsync(db, erste, dienste, ct), await gelten.CountAsync(ct)));
        }).Berechtigung(PreiseBerechtigungen.ListeSehen);

    private static readonly Listensortierung<VereinbarungEintrag> Sortierung = new Listensortierung<VereinbarungEintrag>("-gueltigAb", v => v.Id)
        .Mit("nummer", v => v.Nummer)
        .Mit("kundenname", v => v.Kundenname)
        .Mit("artikel", v => v.Artikel)
        .Mit("gueltigAb", v => v.GueltigAb)
        .Mit("gueltigBis", v => v.GueltigBis, v => v.GueltigBis == null);

    /// <summary>Ohne <paramref name="stand"/> die, die gelten oder noch kommen; Abgelaufenes und Zurückgezogenes auf Wunsch.</summary>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Listenstand? stand, string? kunde, string? artikel, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = ListenEndpunkte.Heute();
        var alle = db.Vereinbarungen.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var abgeloest = nummern.Count == 0 && stand is Listenstand.Gueltig or Listenstand.Abgeloest ? [.. (await AbgeloesteAsync(db, null, ct)).Keys] : Array.Empty<Guid>();
        var abfrage = nummern.Count > 0 ? alle.Where(v => nummern.Contains(v.Nummer)) : stand switch
        {
            Listenstand.Zurueckgezogen => alle.Where(v => v.Zurueckgezogen),
            Listenstand.Abgelaufen => alle.Where(v => !v.Zurueckgezogen && v.GueltigBis < heute),
            Listenstand.Kuenftig => alle.Where(v => !v.Zurueckgezogen && v.GueltigAb > heute),
            Listenstand.Gueltig => alle.Where(v => !v.Zurueckgezogen && v.GueltigAb <= heute && (v.GueltigBis == null || v.GueltigBis >= heute) && !abgeloest.Contains(v.Id)),
            Listenstand.Abgeloest => alle.Where(v => abgeloest.Contains(v.Id)),
            _ => alle.Where(v => !v.Zurueckgezogen && (v.GueltigBis == null || v.GueltigBis >= heute)),
        };
        if (Listenregeln.Leer(kunde) is { } k)
        {
            var kunden = await ListenEndpunkte.KundennummernAsync(k, dienste, ct);
            abfrage = abfrage.Where(v => kunden.Contains(v.Kunde));
        }
        if (Listenregeln.Leer(artikel) is { } a)
        {
            abfrage = abfrage.Where(v => v.Artikel == a);
        }
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            abfrage = abfrage.Where(Suchfilter.InSpalte<VereinbarungEintrag>(wort, v => v.Suche));
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q, ct);
        return Results.Ok(seite.Mit<VereinbarungZeile>(await ZeilenAsync(db, seite.Zeilen, dienste, ct)));
    }

    /// <summary>
    /// Vereinbarungen, die heute gälten, wenn es keine neuere für denselben Kunden, Artikel und Index gäbe, mit deren Nummer. Dieselbe Reihenfolge wie in der Preisfindung;
    /// gilt die neuere erst ab einer größeren Menge, gelten beide.
    /// </summary>
    /// <param name="nur">Nur diese; null = alle des Mandanten.</param>
    private static async Task<Dictionary<Guid, string>> AbgeloesteAsync(PreiseDbContext db, IReadOnlyCollection<Guid>? nur, CancellationToken ct)
    {
        var heute = ListenEndpunkte.Heute();
        var gelten = db.Vereinbarungen.AsNoTracking().Where(v => !v.Zurueckgezogen && v.GueltigAb <= heute && (v.GueltigBis == null || v.GueltigBis >= heute));
        var satz = await gelten.Where(v => gelten.Any(n => n.Id != v.Id && n.Kunde == v.Kunde && n.Artikel == v.Artikel && n.ArtikelIndex == v.ArtikelIndex && (nur == null || nur.Contains(n.Id) || nur.Contains(v.Id)))).ToListAsync(ct);
        var ergebnis = new Dictionary<Guid, string>();
        foreach (var g in satz.GroupBy(v => (v.Kunde, v.Artikel, v.ArtikelIndex)))
        {
            var folge = g.OrderByDescending(v => v.GueltigAb).ThenByDescending(v => v.Nummer, StringComparer.Ordinal).ToList();
            for (var i = 1; i < folge.Count; i++)
            {
                if (folge.Take(i).FirstOrDefault(n => n.Stufen[0].AbMenge == 0 || (n.Basis == folge[i].Basis && n.Stufen[0].AbMenge <= folge[i].Stufen[0].AbMenge)) is { } neuere)
                {
                    ergebnis[folge[i].Id] = neuere.Nummer;
                }
            }
        }
        return ergebnis;
    }

    private static async Task<IReadOnlyList<VereinbarungZeile>> ZeilenAsync(PreiseDbContext db, IReadOnlyList<VereinbarungEintrag> satz, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = ListenEndpunkte.Heute();
        var artikel = satz.Select(v => v.Artikel).Distinct().ToList();
        var namen = artikel.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } stamm ? (await stamm.LesenAsync(artikel, ct)).ToDictionary(a => a.Nummer, a => a.Bezeichnung) : [];
        var anzeigen = new Dictionary<(string, string, string), Objektanzeige>();
        foreach (var g in satz.Where(v => v.Objektmodul is not null).GroupBy(v => (Modul: v.Objektmodul!, Art: v.Objektart!)))
        {
            if (dienste.GetServices<IObjektbezugAufloeser>().FirstOrDefault(a => a.Modul == g.Key.Modul) is { } aufloeser)
            {
                foreach (var (schluessel, anzeige) in await aufloeser.AufloesenAsync(g.Key.Art, [.. g.Select(v => v.Objektschluessel!).Distinct()], ct))
                {
                    anzeigen[(g.Key.Modul, g.Key.Art, schluessel)] = anzeige;
                }
            }
        }
        var abgeloest = satz.Count == 0 ? [] : await AbgeloesteAsync(db, [.. satz.Select(v => v.Id)], ct);
        return [.. satz.Select(v => new VereinbarungZeile(v.Id, v.Nummer, v.Kunde, v.Kundenname, v.Artikel, v.ArtikelIndex, namen.GetValueOrDefault(v.Artikel), v.Waehrung, v.Basis, v.Preismenge, v.Stufen, v.GueltigAb, v.GueltigBis,
            Listenregeln.Stand(v.Zurueckgezogen ? Listenstatus.Zurueckgezogen : Listenstatus.Freigegeben, v.GueltigAb, v.GueltigBis, abgeloest.ContainsKey(v.Id), heute), abgeloest.GetValueOrDefault(v.Id), v.Beleg,
            v.Objektmodul is null ? null : new Objektbezug(v.Objektmodul, v.Objektart!, v.Objektschluessel!),
            v.Objektmodul is null ? null : anzeigen.GetValueOrDefault((v.Objektmodul, v.Objektart!, v.Objektschluessel!))?.Transaktion, v.Bemerkung, v.Endegrund, v.ErstelltVon, v.GeaendertAm, v.Version))];
    }

    private static Vereinbarungswunsch Wunsch(VereinbarungEingabe e) =>
        new(e.Kunde ?? "", e.Artikel ?? "", e.Index, e.Einheit ?? "", e.Preismenge ?? 1m, [.. (e.Stufen ?? []).OfType<Staffelstufe>().Select(s => new Vereinbarungsstufe(s.AbMenge, s.Preis))], e.GueltigAb ?? default, e.GueltigBis,
            new(e.Belegart ?? "", e.Belegnummer ?? ""))
        { Waehrung = e.Waehrung, Bemerkung = e.Bemerkung };

    private static IResult Antwort(Vereinbarungsergebnis e) => e.Befund == Vereinbarungsbefund.Ungueltig ? Antworten.Ungueltig(Was, e.Fehler) : Results.Ok(e);

    private static async Task<IResult> Anlegen(VereinbarungEingabe e, IPreisvereinbarung dienst, CancellationToken ct)
    {
        var ergebnis = (await dienst.AnlegenAsync([Wunsch(e)], ct))[0];
        return ergebnis.Befund == Vereinbarungsbefund.Angelegt ? Results.Created($"/api/preise/vereinbarungen?nummern={ergebnis.Vereinbarung!.Nummer}", ergebnis) : Antwort(ergebnis);
    }

    private static async Task<IResult> Beenden(Guid id, Beendeneingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Vereinbarungen.FirstOrDefaultAsync(v => v.Id == id, ct) is not { } v)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (v.Version != e.Version)
        {
            return Antworten.Konflikt(Was, v.Version);
        }
        if (v.Zurueckgezogen)
        {
            return Antworten.InVerwendung(Was, $"{v.Nummer} ist schon zurückgezogen.", "gilt nicht mehr");
        }
        var fehler = new Dictionary<string, string>();
        if (Listenregeln.Leer(e.Grund) is not { Length: <= Listenregeln.GrundMaxLaenge } grund)
        {
            fehler["grund"] = Listenregeln.Leer(e.Grund) is null ? "Bitte den Grund angeben." : $"Höchstens {Listenregeln.GrundMaxLaenge} Zeichen.";
            grund = "";
        }
        if (e.LetzterTag is { } tag)
        {
            var heute = ListenEndpunkte.Heute();
            if (tag < heute)
            {
                fehler["letzterTag"] = "Frühestens heute: Für vergangene Tage bleibt der Preis, wie er war.";
            }
            else if (tag < v.GueltigAb)
            {
                fehler["letzterTag"] = $"Sie beginnt erst am {Preistext.Tag(v.GueltigAb)}. Soll sie nie gelten, zurückziehen.";
            }
            else if (tag >= v.GueltigBis)
            {
                fehler["letzterTag"] = $"Sie endet schon am {Preistext.Tag(v.GueltigBis.Value)}. Für länger eine neue Vereinbarung anlegen.";
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        (v.Endegrund, v.GeaendertAm) = (grund, DateTimeOffset.UtcNow);
        if (e.LetzterTag is { } ende)
        {
            v.GueltigBis = ende;
        }
        else
        {
            v.Zurueckgezogen = true;
        }
        Antworten.NaechsteVersion(db, v, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok((await ZeilenAsync(db, [v], dienste, ct))[0]);
    }

    private static async Task<IResult> Aenderungen(Guid id, PreiseDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Vereinbarungen.Where(v => v.Id == id).Select(v => new { v.Nummer, v.ErstelltAm }).FirstOrDefaultAsync(ct) is { } v
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, v.Nummer, Von: v.ErstelltAm), rechte, ct))
            : Antworten.NichtGefunden(Was, id);
}
