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
    IReadOnlyList<Staffelstufe>? Stufen = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null, string? Belegart = null, string? Belegnummer = null, string? Bemerkung = null, int Version = 0);

/// <param name="LetzterTag">Letzter Tag, an dem sie gilt, frühestens heute; null zieht sie ganz zurück.</param>
internal sealed record Beendeneingabe(int Version, DateOnly? LetzterTag = null, string? Grund = null);

/// <param name="AbgeloestDurch">Nummer der neueren Vereinbarung, nach der der Kunde heute zahlt.</param>
/// <param name="Transaktion">Öffnet den Herkunftsbeleg, z. B. „VA23 2000001“; null, wenn ihn niemand auflöst oder der Benutzer ihn nicht sehen darf.</param>
internal sealed record VereinbarungZeile(Guid Id, string Nummer, string Kunde, string Kundenname, string Artikel, string? Index, string? ArtikelBezeichnung, string Waehrung, string Einheit, decimal Preismenge,
    IReadOnlyList<Staffelstufe> Stufen, DateOnly GueltigAb, DateOnly? GueltigBis, Listenstand Stand, string? AbgeloestDurch, string Beleg, Objektbezug? Objekt, string? Transaktion, string? Bemerkung, string? Endegrund, string ErstelltVon,
    DateTimeOffset GeaendertAm, int Version)
{
    public Vereinbarungsfreigabe Freigabe { get; init; }

    public string? FreigabeVon { get; init; }

    public DateTimeOffset? FreigabeAm { get; init; }

    public string? Rueckgabegrund { get; init; }

    public DateTimeOffset ErstelltAm { get; init; }

    /// <summary>Wer sie zuletzt geändert hat, wenn das nicht der Ersteller war.</summary>
    public string? GeaendertVon { get; init; }
}

/// <param name="Grund">Pflicht beim Zurückgeben.</param>
internal sealed record Entscheidungseingabe(int Version, string? Grund = null);

/// <summary>Alles, was für die Entscheidung über einen vereinbarten Preis nötig ist.</summary>
/// <param name="Stufen">Solange sie wartet, von jetzt; danach, wie es bei der Entscheidung war. Leer im Bestand.</param>
/// <param name="Hinweis">Warum sie eine zweite Person braucht.</param>
/// <param name="Entscheiden">Der angemeldete Benutzer darf freigeben und zurückgeben.</param>
/// <param name="WarumNicht">Warum er es nicht darf, obwohl sie wartet.</param>
/// <param name="Grenze">Erlaubte Abweichung in Prozent.</param>
internal sealed record Freigabeansicht(VereinbarungZeile Vereinbarung, IReadOnlyList<Preisvergleich> Stufen, string? Hinweis, bool Entscheiden, string? WarumNicht, decimal Grenze);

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
        g.MapPut("/{id:guid}", Aendern).Berechtigung(PreiseBerechtigungen.VereinbarungAendern);
        g.MapGet("/{id:guid}/freigabe", Freigabe).Berechtigung(PreiseBerechtigungen.ListeSehen);
        g.MapPost("/{id:guid}/freigeben", (Guid id, Entscheidungseingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) => EntscheidenAsync(id, e, true, db, dienste, ct)).Berechtigung(PreiseBerechtigungen.ListeFreigeben);
        g.MapPost("/{id:guid}/zurueckgeben", (Guid id, Entscheidungseingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) => EntscheidenAsync(id, e, false, db, dienste, ct)).Berechtigung(PreiseBerechtigungen.ListeFreigeben);
        g.MapPost("/{id:guid}/beenden", Beenden).Berechtigung(PreiseBerechtigungen.VereinbarungAendern);
        g.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(PreiseBerechtigungen.ListeSehen);
    }

    public static void MapKundenpreise(this RouteGroupBuilder api) =>
        api.MapGet("/kunden/{nummer}", async (string nummer, IPreisAuskunft auskunft, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        {
            var heute = ListenEndpunkte.Heute();
            var kunden = await ListenEndpunkte.KundennummernAsync(nummer, dienste, ct);
            var gelten = Geltende(db).Where(v => kunden.Contains(v.Kunde) && (v.GueltigBis == null || v.GueltigBis >= heute));
            var erste = await gelten.OrderByDescending(v => v.GueltigAb).ThenByDescending(v => v.Nummer).Take(AmKunden).ToListAsync(ct);
            return Results.Ok(new Kundenpreise(await auskunft.ListenZuKundeAsync(nummer, ct), await ZeilenAsync(db, erste, dienste, ct), await gelten.CountAsync(ct)));
        }).Berechtigung(PreiseBerechtigungen.ListeSehen);

    /// <summary>Weder zurückgezogen noch ohne Freigabe; ob sie heute gelten, sagt das Datum.</summary>
    private static IQueryable<VereinbarungEintrag> Geltende(PreiseDbContext db) =>
        db.Vereinbarungen.AsNoTracking().Where(v => !v.Zurueckgezogen && v.Freigabe != Vereinbarungsfreigabe.Wartet && v.Freigabe != Vereinbarungsfreigabe.Zurueckgegeben);

    private static readonly Listensortierung<VereinbarungEintrag> Sortierung = new Listensortierung<VereinbarungEintrag>("-gueltigAb", v => v.Id)
        .Mit("nummer", v => v.Nummer)
        .Mit("kundenname", v => v.Kundenname)
        .Mit("artikel", v => v.Artikel)
        .Mit("gueltigAb", v => v.GueltigAb)
        .Mit("gueltigBis", v => v.GueltigBis, v => v.GueltigBis == null);

    /// <summary>Ohne <paramref name="stand"/> die, die gelten, noch kommen oder auf eine Freigabe warten; Abgelaufenes und Zurückgezogenes auf Wunsch.</summary>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Listenstand? stand, string? kunde, string? artikel, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = ListenEndpunkte.Heute();
        var alle = db.Vereinbarungen.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var abgeloest = nummern.Count == 0 && stand is Listenstand.Gueltig or Listenstand.Abgeloest ? [.. (await AbgeloesteAsync(db, null, ct)).Keys] : Array.Empty<Guid>();
        var abfrage = nummern.Count > 0 ? alle.Where(v => nummern.Contains(v.Nummer)) : stand switch
        {
            Listenstand.Zurueckgezogen => alle.Where(v => v.Zurueckgezogen),
            Listenstand.WartetAufFreigabe => alle.Where(v => !v.Zurueckgezogen && v.Freigabe == Vereinbarungsfreigabe.Wartet),
            Listenstand.Zurueckgegeben => alle.Where(v => !v.Zurueckgezogen && v.Freigabe == Vereinbarungsfreigabe.Zurueckgegeben),
            Listenstand.Abgelaufen => Geltende(db).Where(v => v.GueltigBis < heute),
            Listenstand.Kuenftig => Geltende(db).Where(v => v.GueltigAb > heute),
            Listenstand.Gueltig => Geltende(db).Where(v => v.GueltigAb <= heute && (v.GueltigBis == null || v.GueltigBis >= heute) && !abgeloest.Contains(v.Id)),
            Listenstand.Abgeloest => alle.Where(v => abgeloest.Contains(v.Id)),
            // Was auf eine Entscheidung wartet, bleibt sichtbar, auch wenn sein Zeitraum darüber vorbei ist.
            _ => alle.Where(v => !v.Zurueckgezogen && (v.GueltigBis == null || v.GueltigBis >= heute || v.Freigabe == Vereinbarungsfreigabe.Wartet || v.Freigabe == Vereinbarungsfreigabe.Zurueckgegeben)),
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
        var gelten = Geltende(db).Where(v => v.GueltigAb <= heute && (v.GueltigBis == null || v.GueltigBis >= heute));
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
            v.Zurueckgezogen ? Listenstand.Zurueckgezogen : v.Freigabe == Vereinbarungsfreigabe.Wartet ? Listenstand.WartetAufFreigabe : v.Freigabe == Vereinbarungsfreigabe.Zurueckgegeben ? Listenstand.Zurueckgegeben
                : Listenregeln.Stand(v.Zurueckgezogen ? Listenstatus.Zurueckgezogen : Listenstatus.Freigegeben, v.GueltigAb, v.GueltigBis, abgeloest.ContainsKey(v.Id), heute), abgeloest.GetValueOrDefault(v.Id), v.Beleg,
            v.Objektmodul is null ? null : new Objektbezug(v.Objektmodul, v.Objektart!, v.Objektschluessel!),
            v.Objektmodul is null ? null : anzeigen.GetValueOrDefault((v.Objektmodul, v.Objektart!, v.Objektschluessel!))?.Transaktion, v.Bemerkung, v.Endegrund, v.ErstelltVon, v.GeaendertAm, v.Version)
        {
            Freigabe = v.Freigabe,
            FreigabeVon = v.FreigabeVon,
            FreigabeAm = v.FreigabeAm,
            Rueckgabegrund = v.Rueckgabegrund,
            ErstelltAm = v.ErstelltAm,
            GeaendertVon = v.Bearbeiter.LastOrDefault() is { } letzter && letzter != v.ErstelltVon ? letzter : null,
        })];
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

    /// <summary>Nur solange sie nicht gilt. Eine geltende ändert niemand: Eine neue daneben löst sie ab, sobald sie selbst gilt.</summary>
    private static async Task<IResult> Aendern(Guid id, VereinbarungEingabe e, PreiseDbContext db, Vereinbarungsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var v = await db.Vereinbarungen.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (v is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (v.Version != e.Version)
        {
            return Antworten.Konflikt(Was, v.Version);
        }
        if (v.Zurueckgezogen || !v.Offen)
        {
            return Antworten.InVerwendung(Was, v.Zurueckgezogen ? $"{v.Nummer} ist zurückgezogen." : $"{v.Nummer} gilt schon und bleibt, wie sie ist. Für einen anderen Preis eine neue Vereinbarung anlegen; die bisherige gilt, bis die neue gilt.", "lässt sich nicht mehr ändern");
        }
        // Aus einem Beleg: Sein Bezug bleibt, die Eingabe nennt ihn nicht noch einmal.
        var ergebnis = await dienst.AendernAsync(v, Wunsch(v.Belegschluessel is null ? e : e with { Belegart = "Beleg", Belegnummer = "1" }), ct);
        if (ergebnis.Befund != Vereinbarungsbefund.Angelegt)
        {
            return Antwort(ergebnis);
        }
        Antworten.NaechsteVersion(db, v, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(ergebnis);
    }

    private static async Task<IResult> Freigabe(Guid id, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        await db.Vereinbarungen.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, ct) is { } v ? Results.Ok(await AnsichtAsync(v, db, dienste, ct)) : Antworten.NichtGefunden(Was, id);

    private static async Task<Freigabeansicht> AnsichtAsync(VereinbarungEintrag v, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var wartet = v is { Freigabe: Vereinbarungsfreigabe.Wartet, Zurueckgezogen: false };
        var stufen = wartet ? await dienste.GetRequiredService<PreisAuskunft>().VergleichAsync(v, mitBisher: true, ct) : v.Vergleichsstufen;
        // Ist der Standardpreis seitdem gesunken, liegt sie vielleicht schon in der Grenze; entschieden wird trotzdem.
        var hinweis = !v.Offen ? null : Preisfreigabe.Stand(stufen) == Vereinbarungsfreigabe.Wartet ? Preisfreigabe.Hinweis(stufen, v.Waehrung, v.Basis) : "Am heutigen Standardpreis gemessen liegt der Preis innerhalb der Grenze.";
        var warumNicht = !wartet ? null : await GesperrtAsync(v, dienste, ct);
        return new((await ZeilenAsync(db, [v], dienste, ct))[0], stufen, hinweis, wartet && warumNicht is null, warumNicht, (await EinstellungEndpunkte.LesenAsync(db, ct)).FreigabeProzent);
    }

    /// <summary>Warum der angemeldete Benutzer nicht entscheiden darf; null = er darf.</summary>
    private static async Task<string?> GesperrtAsync(VereinbarungEintrag v, IServiceProvider dienste, CancellationToken ct)
    {
        var niemand = async () => (await Preisfreigeber.LesenAsync(dienste.GetRequiredService<IBenutzerverzeichnis>(), ct)).All(p => v.HatBearbeitet(p.Anmeldename)) ? $" {Preisfreigeber.Niemand}" : "";
        return v.HatBearbeitet(dienste.GetRequiredService<IAktuellerBenutzer>().Name) ? $"{Selbst}{await niemand()}"
            : await dienste.GetRequiredService<IBerechtigungen>().HatAsync(PreiseBerechtigungen.ListeFreigeben, ct) ? null : $"Entscheiden darf, wer Preise freigeben darf.{await niemand()}";
    }

    private const string Selbst = "Entscheiden muss jemand, der die Vereinbarung weder angelegt noch geändert hat.";

    /// <summary>Immer eine zweite Person, auch unter Administratoren; die Version schützt davor, etwas anderes freizugeben, als man gesehen hat.</summary>
    private static async Task<IResult> EntscheidenAsync(Guid id, Entscheidungseingabe e, bool frei, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Vereinbarungen.FirstOrDefaultAsync(v => v.Id == id, ct) is not { } v)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (v.Version != e.Version)
        {
            return Antworten.Konflikt(Was, v.Version);
        }
        if (v.Zurueckgezogen || v.Freigabe != Vereinbarungsfreigabe.Wartet)
        {
            return Antworten.InVerwendung(Was, $"{v.Nummer} wartet auf keine Freigabe.", "ist schon entschieden");
        }
        var ich = dienste.GetRequiredService<IAktuellerBenutzer>().Name;
        if (v.HatBearbeitet(ich))
        {
            return Antworten.InVerwendung(Was, Selbst, "wird von einer zweiten Person freigegeben");
        }
        var grund = Listenregeln.Leer(e.Grund);
        if (!frei && grund is null || grund?.Length > Listenregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", grund is null ? "Bitte den Grund angeben." : $"Höchstens {Listenregeln.GrundMaxLaenge} Zeichen.");
        }
        // Festhalten, was bei der Entscheidung galt.
        v.Vergleich = VereinbarungEintrag.AlsJson(await dienste.GetRequiredService<PreisAuskunft>().VergleichAsync(v, mitBisher: true, ct));
        var jetzt = DateTimeOffset.UtcNow;
        (v.Freigabe, v.FreigabeVon, v.FreigabeAm, v.Rueckgabegrund, v.GeaendertAm) = (frei ? Vereinbarungsfreigabe.Erteilt : Vereinbarungsfreigabe.Zurueckgegeben, ich, jetzt, frei ? null : grund, jetzt);
        Antworten.NaechsteVersion(db, v, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(await AnsichtAsync(v, db, dienste, ct));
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
            if (v.Offen)
            {
                v.Bearbeiter = Vereinbarungsdienst.MitBearbeiter(v, dienste.GetRequiredService<IAktuellerBenutzer>().Name);
            }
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
