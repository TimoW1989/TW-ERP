using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Sendungen ans Labor (PM31) unter <c>/api/pruefmittel/sendungen</c>: zusammenstellen, versenden, zurückbuchen, Kosten.</summary>
internal static class SendungEndpunkte
{
    public const string Was = "Sendung";

    public static readonly Listensortierung<SendungEintrag> Sortierung = new Listensortierung<SendungEintrag>("-nummer", s => s.Id)
        .Mit("nummer", s => s.Nummer)
        .Mit("labor", s => s.Labor, s => s.Labor == null, q => q.ThenByDescending(s => s.Nummer))
        .Mit("ruecktermin", s => s.Ruecktermin, gleichstand: q => q.ThenBy(s => s.Nummer));

    public static readonly Listensortierung<PruefmittelEintrag> Kostensortierung = new Listensortierung<PruefmittelEintrag>("nummer", p => p.Id)
        .Mit("nummer", p => p.Nummer)
        .Mit("bezeichnung", p => p.Bezeichnung, gleichstand: q => q.ThenBy(p => p.Nummer));

    public static void MapSendungen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/sendungen");
        g.MapGet("", Suchen).Seitenweise<Sendungszeile>(Sortierung).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten);
        g.MapGet("/vorschlag", Vorschlag).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten);
        g.MapPost("/ruecklauf", Ruecklauf).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten);
        g.MapGet("/{nummer}", Lesen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten);
        g.MapPost("/{nummer}/versenden", Versenden).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten);
        g.MapPost("/{nummer}/storno", Stornieren).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten).PrueftSelbst(PruefmittelBerechtigungen.Abschliessen);
        g.MapPut("/{nummer}/kosten", Kosten).Berechtigung(PruefmittelBerechtigungen.SendungBearbeiten).Berechtigung(PruefmittelFeldrechte.KostenSehen);
        g.MapGet("/{nummer}/begleitschein.pdf", Begleitschein.Drucken).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        api.MapGet("/kosten", Kostenliste).Seitenweise<Kostenzeile>(Kostensortierung).Berechtigung(PruefmittelBerechtigungen.Sehen).Berechtigung(PruefmittelFeldrechte.KostenSehen);
    }

    // ---- Lesen ----

    /// <param name="alle">Auch erledigte und stornierte; sonst nur, wo noch etwas zu tun ist.</param>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, bool? alle, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var gesamt = db.Sendungen.AsNoTracking();
        var bestand = alle == true ? gesamt : gesamt.Where(s => s.StorniertAm == null && (s.VersendetAm == null || s.Positionen.Any(p => p.Stand == Positionsstand.Unterwegs
            || (p.Stand == Positionsstand.Zurueck && !db.Vorgaenge.Any(v => v.PruefmittelId == p.PruefmittelId && v.Sendung == s.Nummer && v.Status == Vorgangsstatus.Abgeschlossen)))));
        var nummern = anfrage.NurNummern;
        var gesucht = nummern.Count > 0 ? bestand.Where(s => nummern.Contains(s.Nummer)) : bestand;
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            var dabei = db.Positionen.AsNoTracking().Where(Suchfilter.Passt<PositionEintrag>(wort, p => p.Pruefmittel, p => p.Bezeichnung)).Select(p => p.SendungId);
            gesucht = gesucht.Where(Suchfilter.Passt<SendungEintrag>(wort, s => s.Nummer, s => s.Labor).Oder(s => dabei.Contains(s.Id)));
        }
        var seite = await gesucht.SeiteAsync(bestand, anfrage, Sortierung, q => q.Include(s => s.Positionen), ct);
        var bewertet = await BewertetAsync(db, [.. seite.Zeilen.Select(s => s.Nummer)], ct);
        return Results.Ok(new Listenseite<Sendungszeile>([.. seite.Zeilen.Select(s =>
        {
            var dabei = s.Positionen.Where(p => s.StorniertAm is not null || p.Stand != Positionsstand.Storniert).ToList();
            return new Sendungszeile(s.Nummer, s.Labor, s.Status, s.Versandtag, s.Ruecktermin, Ueberfaellig(s, dienst.Heute), dabei.Count, dabei.Count(p => p.Stand == Positionsstand.Unterwegs),
                dabei.Count(p => p.Stand == Positionsstand.Zurueck && !bewertet.Contains((s.Nummer, p.PruefmittelId))), Summe(s));
        })], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    private static async Task<HashSet<(string Sendung, Guid Pruefmittel)>> BewertetAsync(PruefmittelDbContext db, IReadOnlyList<string> sendungen, CancellationToken ct) =>
        [.. (await db.Vorgaenge.AsNoTracking().Where(v => v.Sendung != null && sendungen.Contains(v.Sendung) && v.Status == Vorgangsstatus.Abgeschlossen).Select(v => new { v.Sendung, v.PruefmittelId }).ToListAsync(ct)).Select(v => (v.Sendung!, v.PruefmittelId))];

    private static bool Ueberfaellig(SendungEintrag s, DateOnly heute) => s.Status == Sendungsstatus.Unterwegs && s.Ruecktermin < heute;

    private static decimal? Summe(SendungEintrag s) => s.Positionen.FindAll(p => p.Stand != Positionsstand.Storniert && p.KostenEuro is not null) is { Count: > 0 } bezahlt ? bezahlt.Sum(p => p.KostenEuro) : null;

    private static async Task<IResult> Lesen(string nummer, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct) =>
        await AusgabeAsync(nummer, db, dienst, ct) is { } s ? Results.Ok(s) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Aenderungen(string nummer, PruefmittelDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Sendungen.AsNoTracking().Where(s => s.Nummer == nummer).Select(s => (DateTimeOffset?)s.ErstelltAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(SendungEintrag.Objektart, nummer, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<Sendungsausgabe?> AusgabeAsync(string nummer, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (await db.Sendungen.AsNoTracking().Include(x => x.Positionen).FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } s)
        {
            return null;
        }
        var ids = s.Positionen.Select(p => p.PruefmittelId).ToList();
        var mittel = await db.Pruefmittel.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var vorgaenge = (await db.Vorgaenge.AsNoTracking().Where(v => v.Sendung == nummer && v.Status != Vorgangsstatus.Storniert).Select(v => new { v.PruefmittelId, v.Nummer, v.Status, v.Hinterlassen, v.ErfasstAm }).ToListAsync(ct))
            .GroupBy(v => v.PruefmittelId).ToDictionary(g => g.Key, g => g.MaxBy(v => v.ErfasstAm)!);
        var hinweise = s.Status == Sendungsstatus.Entwurf ? await HinweiseAsync(db, dienst, [.. mittel.Values], ct) : [];
        return new(s.Nummer, s.Version, s.Status, s.Labor, s.Anschrift, s.Ruecktermin, Ueberfaellig(s, dienst.Heute), s.Bemerkung, s.Versandtag, s.VersendetVon, s.Stornogrund, s.StorniertVon, s.ErstelltVon, Summe(s),
            [.. s.Positionen.OrderBy(p => p.Pruefmittel, StringComparer.Ordinal).Select(x =>
            {
                var p = mittel[x.PruefmittelId];
                var v = vorgaenge.GetValueOrDefault(x.PruefmittelId);
                return new Positionszeile(p.Nummer, p.Bezeichnung, p.Seriennummer, x.Weg, x.Justieren, x.Stand, p.FaelligAm, p.Status, Pruefmittelregeln.Hindernis(p.Stand, dienst.Heute), hinweise.GetValueOrDefault(p.Id), x.ZurueckAm, x.ZurueckVon, v?.Nummer, v?.Status, v?.Status == Vorgangsstatus.Abgeschlossen ? v.Hinterlassen : null, x.KostenEuro);
            })]);
    }

    /// <summary>Wer das Prüfmittel gerade hat und welcher Arbeitsplatz danach ohne ein brauchbares dieser Art dasteht.</summary>
    private static async Task<Dictionary<Guid, string>> HinweiseAsync(PruefmittelDbContext db, Pruefmitteldienst dienst, IReadOnlyList<PruefmittelEintrag> dabei, CancellationToken ct)
    {
        var ids = dabei.Select(p => p.Id).ToList();
        var ausgegeben = await db.Ausleihen.AsNoTracking().Where(a => ids.Contains(a.PruefmittelId) && a.ZurueckAm == null).ToDictionaryAsync(a => a.PruefmittelId, ct);
        var plaetze = dabei.Select(p => p.Arbeitsplatz).OfType<string>().Distinct().ToList();
        var bleibt = plaetze.Count == 0 ? [] : (await db.Pruefmittel.AsNoTracking().Where(p => p.Arbeitsplatz != null && plaetze.Contains(p.Arbeitsplatz) && p.Status == Pruefmittelstatus.Frei && !ids.Contains(p.Id)).ToListAsync(ct))
            .Where(p => Pruefmittelregeln.Hindernis(p.Stand, dienst.Heute) is null).Select(p => (p.Arbeitsplatz, p.Typ)).ToHashSet();
        var hinweise = new Dictionary<Guid, string>();
        foreach (var p in dabei)
        {
            List<string> texte = [];
            if (ausgegeben.TryGetValue(p.Id, out var a))
            {
                texte.Add($"Hat gerade {a.An}.");
            }
            // Was ohnehin niemand benutzen darf, fehlt durch den Versand nicht.
            if (p.Arbeitsplatz is { } platz && Pruefmittelregeln.Hindernis(p.Stand, dienst.Heute) is null && !bleibt.Contains((platz, p.Typ)))
            {
                texte.Add($"Platz {platz} hat dann keinen Ersatz.");
            }
            if (texte.Count > 0)
            {
                hinweise[p.Id] = string.Join(' ', texte);
            }
        }
        return hinweise;
    }

    // ---- Zusammenstellen ----

    /// <summary>Was ans Labor muss und nicht schon in einer Sendung steckt: fällig bis zum Rücktermin oder im Vorlauf, gesperrt oder noch nie geprüft. Was zurück ist und nur auf die Bewertung wartet, gehört nicht dazu.</summary>
    private static async Task<List<(string Nummer, string? Labor)>> FaelligeAsync(PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var bis = dienst.Heute.AddDays(Math.Max(Versandregeln.RuecklaufTage, (await dienst.EinstellungAsync(ct)).VorlaufTage));
        var zeilen = await db.Pruefmittel.AsNoTracking()
            .Where(p => (p.Weg == Kalibrierweg.Extern || p.Weg == Kalibrierweg.ExternAkkreditiert) && p.Klasse != Pruefmittelklasse.Hilfsmittel)
            .Where(p => p.Status == Pruefmittelstatus.Gesperrt || p.Status == Pruefmittelstatus.Ungeprueft || (p.Status == Pruefmittelstatus.Frei && p.FaelligAm <= bis))
            .Where(p => !db.Positionen.Any(x => x.PruefmittelId == p.Id && (x.Stand == Positionsstand.Vorgesehen || (x.Stand == Positionsstand.Zurueck
                && !db.Vorgaenge.Any(v => v.PruefmittelId == p.Id && v.Status == Vorgangsstatus.Abgeschlossen && v.Datum >= x.Sendung!.Versandtag && v.ErfasstAm > x.Sendung.VersendetAm)))))
            .Where(p => !db.Vorgaenge.Any(v => v.PruefmittelId == p.Id && v.Status == Vorgangsstatus.Erfasst))
            .OrderBy(p => p.Nummer).Select(p => new { p.Nummer, p.Labor }).ToListAsync(ct);
        return [.. zeilen.Select(p => (p.Nummer, p.Labor))];
    }

    private static async Task<IResult> Vorschlag(PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct) =>
        Results.Ok((await FaelligeAsync(db, dienst, ct)).GroupBy(p => p.Labor ?? "", StringComparer.Ordinal).OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => new Laborvorschlag(g.Key, [.. g.Select(p => p.Nummer).Take(Versandregeln.PositionenMax)])));

    private static async Task<IResult> Anlegen(Sendungsanlage e, PruefmittelDbContext db, Pruefmitteldienst dienst, INummernkreise nummern, CancellationToken ct)
    {
        var labor = Pruefmittelregeln.Leer(e.Labor);
        IReadOnlyList<string> gewaehlt = [.. (e.Nummern ?? []).Select(Pruefmittelregeln.Leer).OfType<string>().Distinct(StringComparer.Ordinal)];
        if (gewaehlt.Count == 0 && labor is not null)
        {
            gewaehlt = [.. (await FaelligeAsync(db, dienst, ct)).Where(p => p.Labor == labor).Select(p => p.Nummer).Take(Versandregeln.PositionenMax)];
        }
        if (gewaehlt.Count > Versandregeln.PositionenMax || labor?.Length > Pruefmittelregeln.TextMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "positionen", $"Höchstens {Versandregeln.PositionenMax} Prüfmittel und {Pruefmittelregeln.TextMaxLaenge} Zeichen für das Labor.");
        }
        var mittel = await db.Pruefmittel.AsNoTracking().Where(p => gewaehlt.Contains(p.Nummer)).ToListAsync(ct);
        if (await EinwandAsync(db, gewaehlt, mittel, null, ct) is { } einwand)
        {
            return einwand;
        }
        if (labor is null && mittel.Select(p => p.Labor).OfType<string>().Distinct(StringComparer.Ordinal).ToList() is { Count: > 0 } labore)
        {
            if (labore.Count > 1)
            {
                return Antworten.InVerwendung(Was, $"Die Prüfmittel gehen an verschiedene Labore: {string.Join(", ", labore.Order(StringComparer.Ordinal))}. Bitte je Labor eine Sendung anlegen.", "geht nur an ein Labor");
            }
            labor = labore[0];
        }
        var s = new SendungEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = (await nummern.NaechsteAsync(Versandregeln.Sendungskreis, ct)).Text,
            Labor = labor,
            Anschrift = await AnschriftAsync(db, labor, ct),
            Ruecktermin = dienst.Heute.AddDays(Versandregeln.RuecklaufTage),
            ErstelltVon = dienst.Benutzer,
            ErstelltAm = dienst.Jetzt,
            Version = 1,
        };
        s.Positionen.AddRange(mittel.OrderBy(p => p.Nummer, StringComparer.Ordinal).Select(p => Neu(p, null)));
        // Erst sperren, dann noch einmal prüfen: Legen zwei dieselben Prüfmittel zugleich in zwei Sendungen, wartet der zweite und erfährt, in welcher sie sind.
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.AlleSperrenAsync(gewaehlt, ct);
        if (await EinwandAsync(db, gewaehlt, await db.Pruefmittel.AsNoTracking().Where(p => gewaehlt.Contains(p.Nummer)).ToListAsync(ct), null, ct) is { } inzwischen)
        {
            return inzwischen;
        }
        db.Sendungen.Add(s);
        if (await SichernAsync(db, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Created($"/api/pruefmittel/sendungen/{s.Nummer}", await AusgabeAsync(s.Nummer, db, dienst, ct));
    }

    /// <summary>Wer zweimal an dasselbe Labor schickt, tippt die Anschrift nur einmal.</summary>
    private static Task<string?> AnschriftAsync(PruefmittelDbContext db, string? labor, CancellationToken ct) =>
        db.Sendungen.AsNoTracking().Where(s => s.Labor == labor && s.Anschrift != null).OrderByDescending(s => s.ErstelltAm).Select(s => s.Anschrift).FirstOrDefaultAsync(ct);

    private static PositionEintrag Neu(PruefmittelEintrag p, Positionseingabe? e) => new()
    {
        PruefmittelId = p.Id,
        Pruefmittel = p.Nummer,
        Bezeichnung = p.Bezeichnung,
        Weg = e?.Weg ?? (p.Weg == Kalibrierweg.ExternAkkreditiert ? p.Weg : Kalibrierweg.Extern),
        Justieren = e?.Justieren ?? true,
    };

    /// <param name="eigene">Die Sendung, die gerade geändert wird; ihre Positionen stehen nicht im Weg.</param>
    private static async Task<IResult?> EinwandAsync(PruefmittelDbContext db, IReadOnlyList<string> nummern, IReadOnlyList<PruefmittelEintrag> mittel, Guid? eigene, CancellationToken ct)
    {
        if (nummern.FirstOrDefault(n => mittel.All(p => p.Nummer != n)) is { } fehlt)
        {
            return Antworten.NichtGefunden(Pruefmitteldienst.Was, fehlt);
        }
        var ids = mittel.Select(p => p.Id).ToList();
        if (await db.Positionen.AsNoTracking().Where(x => ids.Contains(x.PruefmittelId) && x.SendungId != eigene && (x.Stand == Positionsstand.Vorgesehen || x.Stand == Positionsstand.Unterwegs)).Select(x => new { x.Pruefmittel, x.Sendung!.Nummer }).FirstOrDefaultAsync(ct) is { } schon)
        {
            return Antworten.InVerwendung(Pruefmitteldienst.Was, $"{schon.Pruefmittel} ist schon in {schon.Nummer}.", "ist schon in einer Sendung");
        }
        return Versandeinwand(mittel);
    }

    private static IResult? Versandeinwand(IEnumerable<PruefmittelEintrag> mittel) =>
        mittel.OrderBy(p => p.Nummer, StringComparer.Ordinal).Select(p => (p.Nummer, Text: Versandregeln.Versandhindernis(p.Stand))).FirstOrDefault(x => x.Text is not null) is { Text: { } text } nein
            ? Antworten.InVerwendung(Pruefmitteldienst.Was, $"{nein.Nummer}: {text}", "kann nicht mit") : null;

    /// <summary>Zwei legen dasselbe Prüfmittel zugleich in zwei Sendungen: Eine davon bekommt den Konflikt.</summary>
    private static async Task<IResult?> SichernAsync(PruefmittelDbContext db, CancellationToken ct)
    {
        try
        {
            return await Antworten.SichernAsync(db, Was, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Antworten.InVerwendung(Pruefmitteldienst.Was, "Eines der Prüfmittel ist gerade in eine andere Sendung gekommen. Bitte neu laden.", "ist schon in einer Sendung");
        }
    }

    /// <summary>Im Entwurf alles; danach nur noch der Rücktermin: Was auf dem Begleitschein steht, liegt schon im Paket.</summary>
    private static async Task<IResult> Aendern(string nummer, Sendungseingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.SendungSperrenAsync(nummer, ct) is null)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        await db.AlleSperrenAsync([.. (e.Positionen ?? []).Select(p => Pruefmittelregeln.Leer(p.Pruefmittel)).OfType<string>().Take(Versandregeln.PositionenMax)], ct);
        var s = await db.Sendungen.Include(x => x.Positionen).FirstAsync(x => x.Nummer == nummer, ct);
        if (s.Version != e.Version)
        {
            return Antworten.Konflikt(Was, s.Version);
        }
        if (s.Status is Sendungsstatus.Erledigt or Sendungsstatus.Storniert)
        {
            return Antworten.InVerwendung(Was, s.Status == Sendungsstatus.Storniert ? "Sie ist storniert." : "Es ist nichts mehr unterwegs.", "lässt sich nicht mehr ändern");
        }
        if (Pruefen(e, s.Versandtag ?? dienst.Heute, dienst.Heute) is { Count: > 0 } fehler)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        s.Ruecktermin = e.Ruecktermin!.Value;
        if (s.VersendetAm is null)
        {
            var labor = Pruefmittelregeln.Leer(e.Labor);
            var anschrift = Zeilen(e.Anschrift);
            // Ein anderes Labor bringt seine Anschrift mit, solange niemand eine neue getippt hat.
            s.Anschrift = labor != s.Labor && anschrift == s.Anschrift ? await AnschriftAsync(db, labor, ct) : anschrift;
            s.Labor = labor;
            s.Bemerkung = Pruefmittelregeln.Leer(e.Bemerkung);
            if (e.Positionen is { } neu && await PositionenAsync(s, neu, db, ct) is { } einwand)
            {
                return einwand;
            }
        }
        Antworten.NaechsteVersion(db, s, e.Version);
        if (await SichernAsync(db, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await AusgabeAsync(nummer, db, dienst, ct));
    }

    private static string? Zeilen(string? text) => Pruefmittelregeln.Leer(string.Join('\n', (text ?? "").Split('\n').Select(z => z.Trim()).Where(z => z.Length > 0)));

    private static Dictionary<string, string> Pruefen(Sendungseingabe e, DateOnly ab, DateOnly heute)
    {
        var f = new Dictionary<string, string>();
        Stammpruefung.Text(f, "labor", e.Labor);
        Stammpruefung.Text(f, "bemerkung", e.Bemerkung, Pruefmittelregeln.BemerkungMaxLaenge);
        if (Zeilen(e.Anschrift) is { } anschrift && (anschrift.Length > Versandregeln.AnschriftMaxLaenge || anschrift.Split('\n').Length > Versandregeln.AnschriftMaxZeilen))
        {
            f["anschrift"] = $"Höchstens {Versandregeln.AnschriftMaxZeilen} Zeilen und {Versandregeln.AnschriftMaxLaenge} Zeichen.";
        }
        if (e.Ruecktermin is not { } tag || tag < ab || tag > heute.AddDays(Versandregeln.RuecklaufMaxTage))
        {
            f["ruecktermin"] = "Bitte einen Tag ab dem Versand und höchstens ein Jahr voraus eintragen.";
        }
        if (e.Positionen is { } positionen && (positionen.Count > Versandregeln.PositionenMax || positionen.Any(p => p.Weg is { } w && w is not (Kalibrierweg.Extern or Kalibrierweg.ExternAkkreditiert))))
        {
            f["positionen"] = $"Höchstens {Versandregeln.PositionenMax} Prüfmittel, jedes mit Werkszeugnis oder akkreditiert.";
        }
        return f;
    }

    private static async Task<IResult?> PositionenAsync(SendungEintrag s, IReadOnlyList<Positionseingabe> neu, PruefmittelDbContext db, CancellationToken ct)
    {
        var soll = neu.Where(p => Pruefmittelregeln.Leer(p.Pruefmittel) is not null).DistinctBy(p => p.Pruefmittel!.Trim(), StringComparer.Ordinal).ToDictionary(p => p.Pruefmittel!.Trim(), StringComparer.Ordinal);
        s.Positionen.RemoveAll(p => !soll.ContainsKey(p.Pruefmittel));
        foreach (var p in s.Positionen)
        {
            (p.Weg, p.Justieren) = (soll[p.Pruefmittel].Weg ?? p.Weg, soll[p.Pruefmittel].Justieren);
        }
        List<string> dazu = [.. soll.Keys.Where(n => s.Positionen.TrueForAll(p => p.Pruefmittel != n))];
        var mittel = await db.Pruefmittel.AsNoTracking().Where(p => dazu.Contains(p.Nummer)).ToListAsync(ct);
        if (await EinwandAsync(db, dazu, mittel, s.Id, ct) is { } einwand)
        {
            return einwand;
        }
        s.Positionen.AddRange(mittel.Select(p => Neu(p, soll[p.Nummer])));
        return null;
    }

    // ---- Versand, Rücklauf, Storno ----

    private static async Task<IResult> Versenden(string nummer, Versandeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var tag = e.Versandtag ?? dienst.Heute;
        var typen = (await dienst.TypenAsync(ct)).ToDictionary(t => t.Schluessel, t => t.Bezeichnung, StringComparer.Ordinal);
        var problem = await dienst.SendungSchreibenAsync(nummer, e.Version, (s, akten) =>
        {
            if (s.Status != Sendungsstatus.Entwurf)
            {
                return Antworten.InVerwendung(Was, "Sie ist schon versendet oder storniert.", "lässt sich nicht noch einmal versenden");
            }
            var fehler = new Dictionary<string, string>();
            if (s.Labor is null)
            {
                fehler["labor"] = "Bitte das Labor eintragen.";
            }
            if (s.Positionen.Count == 0)
            {
                fehler["positionen"] = "Die Sendung ist leer. Bitte zuerst Prüfmittel scannen.";
            }
            if (tag > dienst.Heute || tag < dienst.Heute.AddDays(-Versandregeln.RuecklaufMaxTage))
            {
                fehler["versandtag"] = "Bitte einen Tag bis heute eintragen.";
            }
            if (s.Ruecktermin < tag)
            {
                fehler["ruecktermin"] = "Der Rücktermin liegt vor dem Versand.";
            }
            if (fehler.Count > 0)
            {
                return Antworten.Ungueltig(Was, fehler);
            }
            if (Versandeinwand(akten.Values.Select(a => a.Mittel)) is { } einwand)
            {
                return einwand;
            }
            (s.VersendetAm, s.Versandtag, s.VersendetVon) = (dienst.Jetzt, tag, dienst.Benutzer);
            foreach (var p in s.Positionen)
            {
                var a = akten[p.Pruefmittel];
                (p.Stand, p.Bezeichnung, p.Angaben) = (Positionsstand.Unterwegs, a.Mittel.Bezeichnung, Begleitschein.Angaben(a.Mittel, p, typen));
                if (a.Ausleihe is { } x)
                {
                    (x.ZurueckAm, x.ZurueckVon, x.Rueckgabe) = (dienst.Jetzt, dienst.Benutzer, Rueckgabeart.Versendet);
                }
                Pruefmitteldienst.NeuRechnen(a);
            }
            return null;
        }, ct);
        return problem ?? Results.Ok(await AusgabeAsync(nummer, db, dienst, ct));
    }

    /// <summary>
    /// Bucht ein gescanntes Prüfmittel zurück, gleich zu welcher Sendung es gehört. Frei wird es davon nicht: Das macht erst die bestandene Kalibrierung. Taucht ein beim Versand verlorenes wieder auf, gilt wie bei „Wieder da“:
    /// Es bleibt gesperrt, bis es danach kalibriert ist.
    /// </summary>
    private static async Task<IResult> Ruecklauf(Ruecklaufeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (Pruefmittelregeln.Leer(e.Pruefmittel) is not { } nummer)
        {
            return Antworten.Ungueltig(Was, "pruefmittel", "Bitte das Prüfmittel scannen.");
        }
        // Schon zurück ist keine Störung: Das zweite Gerät bekommt denselben Stand, ohne dass etwas doppelt gebucht wird.
        if (await db.Pruefmittel.AsNoTracking().Include(p => p.Messpunkte).FirstOrDefaultAsync(p => p.Nummer == nummer, ct) is not { } mittel)
        {
            return Antworten.NichtGefunden(Pruefmitteldienst.Was, nummer);
        }
        var sendung = "";
        var schon = false;
        var (problem, akte) = await dienst.SchreibenAsync(mittel.Nummer, null, a =>
        {
            var verloren = a.Mittel.Status == Pruefmittelstatus.Verloren;
            var position = a.Unterwegs ?? (verloren ? a.Positionen.Where(x => x.Stand == Positionsstand.NichtZurueck).MaxBy(x => x.Sendung!.VersendetAm) : null);
            if (position is null)
            {
                var letzte = a.Positionen.Where(x => x.Stand == Positionsstand.Zurueck).MaxBy(x => x.ZurueckAm);
                if (letzte is null || a.Mittel.Status == Pruefmittelstatus.Ausgemustert)
                {
                    return Antworten.InVerwendung(Pruefmitteldienst.Was, $"{a.Mittel.Nummer} ist in keiner Sendung unterwegs.{(a.Mittel.Status is Pruefmittelstatus.AusserHaus or Pruefmittelstatus.Verloren ? " Bitte das Prüfmittel öffnen und „Wieder da“ wählen." : "")}", "ist nicht unterwegs");
                }
                (sendung, schon) = (letzte.Sendung!.Nummer, true);
                return Results.Ok();
            }
            sendung = position.Sendung!.Nummer;
            (position.Stand, position.ZurueckAm, position.ZurueckVon) = (Positionsstand.Zurueck, dienst.Jetzt, dienst.Benutzer);
            if (verloren)
            {
                dienst.WiederDa(a);
                dienst.Melden(a, Sperrgrund.Sonstiges, "Wieder da, erst kalibrieren", null);
            }
            Pruefmitteldienst.NeuRechnen(a, zurueck: true);
            return null;
        }, ct);
        if (problem is not null && !schon)
        {
            return problem;
        }
        // Neu lesen: Der Stand von oben ist der von vor dem anderen Gerät.
        akte ??= await dienst.AkteAsync(await db.Pruefmittel.AsNoTracking().Include(p => p.Messpunkte).FirstAsync(p => p.Id == mittel.Id, ct), ct);
        return Results.Ok(new Ruecklaufausgabe(sendung, schon, await dienst.AusgabeAsync(akte, ct)));
    }

    /// <summary>
    /// Nimmt eine Sendung oder ein einzelnes Prüfmittel daraus zurück; der Stand folgt wieder aus dem Verlauf davor. Nach dem Versand darf das nur, wer auch Kalibrierungen storniert: Sonst käme ein Prüfmittel am Rücklauf
    /// und seiner Bewertung vorbei.
    /// </summary>
    private static async Task<IResult> Stornieren(string nummer, Sendungsstorno e, PruefmittelDbContext db, Pruefmitteldienst dienst, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var entwurf = await db.Sendungen.AsNoTracking().Where(s => s.Nummer == nummer).Select(s => (bool?)(s.VersendetAm == null)).FirstOrDefaultAsync(ct);
        if (entwurf == false && !await rechte.HatAsync(PruefmittelBerechtigungen.Abschliessen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, PruefmittelBerechtigungen.Abschliessen, "Nach dem Versand storniert nur der Prüfmittelbeauftragte. Ist das Prüfmittel zurück, bitte den Rücklauf buchen.");
        }
        var grund = Pruefmittelregeln.Leer(e.Grund);
        if (grund?.Length > Pruefmittelregeln.GrundMaxLaenge || (grund is null && entwurf == false))
        {
            return Antworten.Ungueltig(Was, "grund", "Bitte kurz angeben, was an der Sendung falsch ist.");
        }
        var nur = Pruefmittelregeln.Leer(e.Pruefmittel);
        var problem = await dienst.SendungSchreibenAsync(nummer, e.Version, (s, akten) =>
        {
            var offen = s.Positionen.FindAll(p => p.Stand is Positionsstand.Vorgesehen or Positionsstand.Unterwegs && (nur is null || p.Pruefmittel == nur));
            if (s.StorniertAm is not null || (offen.Count == 0 && (nur is not null || s.VersendetAm is not null)))
            {
                return Antworten.InVerwendung(Was, s.StorniertAm is not null ? "Sie ist schon storniert." : "Was zurück ist, lässt sich nicht mehr stornieren. Eine falsche Kalibrierung bitte dort stornieren.", "lässt sich nicht stornieren");
            }
            if (s.VersendetAm is not null != (entwurf == false))
            {
                return Antworten.Konflikt(Was, s.Version);
            }
            foreach (var p in offen)
            {
                p.Stand = Positionsstand.Storniert;
                Pruefmitteldienst.NeuRechnen(akten[p.Pruefmittel], zurueck: true);
                Aenderungsprotokoll.Hinweis(db, PruefmittelEintrag.Objektart, p.Pruefmittel, $"{nummer} storniert{(grund is null ? "" : $": {grund}")}");
            }
            // Was bezahlt ist, bleibt bezahlt: Der Anteil geht an die, die wirklich dabei waren.
            var dabei = s.Positionen.Where(p => p.Stand != Positionsstand.Storniert).OrderBy(p => p.Pruefmittel, StringComparer.Ordinal).ToList();
            if (dabei.Count > 0 && offen.Sum(p => p.KostenEuro) is > 0m and var anteil)
            {
                offen.ForEach(p => p.KostenEuro = null);
                foreach (var (p, betrag) in dabei.Zip(Versandregeln.Verteilen(anteil, dabei.Count)))
                {
                    p.KostenEuro = (p.KostenEuro ?? 0m) + betrag;
                }
            }
            if (s.Positionen.TrueForAll(p => p.Stand == Positionsstand.Storniert))
            {
                (s.StorniertAm, s.StorniertVon, s.Stornogrund) = (dienst.Jetzt, dienst.Benutzer, grund);
            }
            else if (grund is not null)
            {
                Aenderungsprotokoll.Hinweis(db, SendungEintrag.Objektart, nummer, $"{nur ?? "Rest"} storniert: {grund}");
            }
            return null;
        }, ct);
        return problem ?? Results.Ok(await AusgabeAsync(nummer, db, dienst, ct));
    }

    // ---- Kosten ----

    /// <summary>Rechnung zur Sendung: ein Betrag für alles, gleichmäßig verteilt, oder je Prüfmittel. Geht auch, wenn die Kalibrierungen längst abgeschlossen sind.</summary>
    private static async Task<IResult> Kosten(string nummer, Kosteneingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        static bool Falsch(decimal? betrag) => betrag is < 0m or > Pruefmittelregeln.WertMax || (betrag is { } b && decimal.Round(b, 2) != b);
        if (Falsch(e.KostenEuro) || (e.Positionen ?? []).Any(p => Falsch(p.KostenEuro)))
        {
            return Antworten.Ungueltig(Was, "kostenEuro", "Ein Betrag von 0 bis 99.999.999,99 €.");
        }
        var problem = await dienst.SendungSchreibenAsync(nummer, e.Version, (s, _) =>
        {
            var zahlend = s.Positionen.Where(p => p.Stand != Positionsstand.Storniert).OrderBy(p => p.Pruefmittel, StringComparer.Ordinal).ToList();
            if (s.VersendetAm is null || zahlend.Count == 0)
            {
                return Antworten.InVerwendung(Was, "Kosten gibt es erst nach dem Versand.", "hat noch keine Kosten");
            }
            if (e.KostenEuro is { } gesamt)
            {
                foreach (var (position, betrag) in zahlend.Zip(Versandregeln.Verteilen(gesamt, zahlend.Count)))
                {
                    position.KostenEuro = betrag;
                }
                return null;
            }
            foreach (var k in e.Positionen ?? [])
            {
                if (zahlend.Find(p => p.Pruefmittel == k.Pruefmittel) is not { } position)
                {
                    return Antworten.Ungueltig(Was, "positionen", $"{k.Pruefmittel} gehört nicht zu dieser Sendung.");
                }
                position.KostenEuro = k.KostenEuro;
            }
            return null;
        }, ct);
        return problem ?? Results.Ok(await AusgabeAsync(nummer, db, dienst, ct));
    }

    /// <summary>Kosten je Prüfmittel; ausgemusterte zählen mit, ihr Geld ist auch ausgegeben. Gezeigt ist nur, wo etwas eingetragen ist.</summary>
    private static async Task<IResult> Kostenliste([AsParameters] Listenanfrage anfrage, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var seit = dienst.Heute.AddYears(-1);
        var vorgaenge = db.Vorgaenge.AsNoTracking().Where(v => v.Sendung == null && v.Status != Vorgangsstatus.Storniert && v.KostenEuro != null).Select(v => new { v.PruefmittelId, Tag = v.Datum, Euro = v.KostenEuro!.Value });
        var versand = db.Positionen.AsNoTracking().Where(x => x.Stand != Positionsstand.Storniert && x.KostenEuro != null).Select(x => new { x.PruefmittelId, Tag = x.Sendung!.Versandtag!.Value, Euro = x.KostenEuro!.Value });
        var bestand = db.Pruefmittel.AsNoTracking().Where(p => vorgaenge.Any(v => v.PruefmittelId == p.Id) || versand.Any(v => v.PruefmittelId == p.Id));
        var nummern = anfrage.NurNummern;
        var gesucht = Pruefmittelliste.Gesucht(nummern.Count > 0 ? bestand.Where(p => nummern.Contains(p.Nummer)) : bestand, anfrage.Suche);
        var seite = await gesucht.SeiteAsync(bestand, anfrage, Kostensortierung, q => q, ct);
        var ids = seite.Zeilen.Select(p => p.Id).ToList();
        List<(Guid Id, DateOnly Tag, decimal Euro)> betraege = [.. (await vorgaenge.Where(v => ids.Contains(v.PruefmittelId)).ToListAsync(ct)).Select(v => (v.PruefmittelId, v.Tag, v.Euro)), .. (await versand.Where(v => ids.Contains(v.PruefmittelId)).ToListAsync(ct)).Select(v => (v.PruefmittelId, v.Tag, v.Euro))];
        var kalibriert = await db.Vorgaenge.AsNoTracking().Where(v => ids.Contains(v.PruefmittelId) && v.Status == Vorgangsstatus.Abgeschlossen).GroupBy(v => v.PruefmittelId).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        var jeMittel = betraege.ToLookup(b => b.Id);
        async Task<decimal> Alles(DateOnly? ab) => (await vorgaenge.Where(v => ab == null || v.Tag > ab).SumAsync(v => (decimal?)v.Euro, ct) ?? 0m) + (await versand.Where(v => ab == null || v.Tag > ab).SumAsync(v => (decimal?)v.Euro, ct) ?? 0m);
        return Results.Ok(new Kostenseite([.. seite.Zeilen.Select(p => new Kostenzeile(p.Nummer, p.Bezeichnung, p.Labor, p.AnschaffungswertEuro, kalibriert.GetValueOrDefault(p.Id), jeMittel[p.Id].Sum(b => b.Euro), jeMittel[p.Id].Where(b => b.Tag > seit).Sum(b => b.Euro)))],
            seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse, await Alles(null), await Alles(seit)));
    }
}
