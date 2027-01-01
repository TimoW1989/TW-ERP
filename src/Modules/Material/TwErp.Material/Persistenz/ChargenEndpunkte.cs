using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Bezug auf eine Eltern-Charge: verwendete Teilmenge (in einer Einheit der Eltern-Charge), Masse optional;
/// <paramref name="Ueberbuchungsgrund"/> nur, wenn mehr verwendet wird, als von der Eltern-Charge übrig ist.
/// </summary>
public sealed record BezugEingabe(string? Charge, Bezugsart? Art, decimal Menge, string? Einheit, decimal? MasseKg = null, string? Ueberbuchungsgrund = null);

public sealed record ChargeEingabe(
    string? Nummer, string? Artikel, Chargenstufe? Stufe, decimal Menge, string? Einheit,
    string? ArtikelIndex = null, decimal? LaengeMm = null, decimal? BreiteMm = null, decimal? DickeMm = null, decimal? MasseKg = null,
    decimal? RezyklatAnteilProzent = null, DateOnly? EntstandenAm = null, DateOnly? HaltbarBis = null,
    string? Lieferant = null, string? LieferantenCharge = null, string? Schmelze = null,
    Chargenstatus? Status = null, string? Sperrgrund = null, string? Herkunftsbeleg = null,
    IReadOnlyList<BezugEingabe>? Eltern = null, int Version = 0);

/// <summary>
/// Charge in Listen und Bäumen. <paramref name="NichtVerwendetKg"/> = Entstehung − Verwendung (kein Lagerbestand, negativ =
/// überbucht), <paramref name="NichtVerwendeteMenge"/> dasselbe in der Einheit der Charge.
/// </summary>
public sealed record ChargeKurz(Guid Id, string Nummer, string Artikel, string ArtikelBezeichnung, string ArtikelRezyklat, string? ArtikelIndex,
    string Stufe, string StufeText, string Herkunft, decimal Menge, string Einheit, string EinheitAnzeige, decimal MasseKg,
    decimal RezyklatAnteilProzent, string Status, DateOnly EntstandenAm, string? Schmelze, int AnzahlEltern, int AnzahlKinder,
    string? Werkstoff, string? WerkstoffBezeichnung, string? LieferantenCharge, decimal VerwendetKg, decimal NichtVerwendetKg, decimal NichtVerwendeteMenge);

/// <summary>Bezug zu einer Eltern- bzw. Kind-Charge mit der verwendeten Teilmenge.</summary>
public sealed record BezugAusgabe(ChargeKurz Charge, string Art, decimal Menge, string Einheit, string EinheitAnzeige, decimal MasseKg, string? Ueberbuchungsgrund);

/// <summary>Zeugnis an der Charge selbst oder an einem Vorfahren (<paramref name="Charge"/> = Charge, an der es hängt).</summary>
public sealed record ChargenzeugnisAusgabe(ZeugnisAusgabe Zeugnis, string Charge, bool VonVorfahre);

public sealed record ChargeAusgabe(
    Guid Id, string Nummer, string Artikel, string ArtikelBezeichnung, string ArtikelRezyklat, string? ArtikelSorte, bool Chargenpflichtig, bool Zeichnungsteil,
    string? ArtikelIndex, string Stufe, string StufeText, string Herkunft, decimal Menge, string Einheit, string EinheitAnzeige,
    decimal? LaengeMm, decimal? BreiteMm, decimal? DickeMm, decimal MasseKg, string MasseHerkunft, string MasseRechenweg,
    decimal RezyklatAnteilProzent, decimal? RezyklatEingabe, Rezyklatweg Rezyklatweg,
    DateOnly EntstandenAm, DateOnly? HaltbarBis, string? Lieferant, string? LieferantenCharge, string? Schmelze,
    string Status, string? Sperrgrund, string? Herkunftsbeleg,
    IReadOnlyList<BezugAusgabe> Eltern, IReadOnlyList<BezugAusgabe> Kinder, decimal VerwendetKg, IReadOnlyList<string> GesperrteVorfahren,
    IReadOnlyList<ChargenzeugnisAusgabe> Zeugnisse, int Version, DateTimeOffset GeaendertAm,
    decimal NichtVerwendetKg, decimal NichtVerwendeteMenge, IReadOnlyList<string> Hinweise, string? Fuehrung);

/// <summary>Rest einer Eltern-Charge ohne die Bezüge der bearbeiteten Charge; <paramref name="BezugKg"/> fehlt, solange er nicht rechenbar ist.</summary>
public sealed record ElternRest(string Charge, Bezugsart Art, decimal NichtVerwendetKg, decimal NichtVerwendeteMenge, string Einheit, string EinheitAnzeige, decimal? BezugKg, bool Ueberbucht);

/// <summary>Vorschau beim Bearbeiten (MSC1/MSC2): Masse, eingesetzte Masse, Reste der Eltern-Chargen, Hinweise und Feldfehler wie beim Sichern.</summary>
public sealed record ChargeVorschau(IReadOnlyDictionary<string, string> Fehler, decimal? MasseKg, decimal EinsatzKg, IReadOnlyList<ElternRest> Eltern, IReadOnlyList<string> Hinweise);

/// <summary>Knoten im Verwendungsnachweis (MB56) mit Pfad als Chargennummern ab der Startcharge.</summary>
public sealed record VerwendungKnoten(int Ebene, ChargeKurz Charge, string Ueber, decimal Menge, string Einheit, string EinheitAnzeige, decimal MasseKg, IReadOnlyList<string> Pfad);

/// <summary>Verwendungsnachweis: Richtung rückwärts (woraus?) oder vorwärts (wohin?), gesperrte Chargen und Rezyklatquellen im Baum.</summary>
public sealed record VerwendungAusgabe(ChargeKurz Charge, string Richtung, IReadOnlyList<VerwendungKnoten> Knoten, bool Abgeschnitten,
    IReadOnlyList<string> Gesperrte, IReadOnlyList<string> RezyklatQuellen);

/// <summary>Chargen unter <c>/api/material/chargen</c> (MSC1–MSC3) mit Bezügen, Rezyklatanteil und Verwendungsnachweis (MB56).</summary>
internal static class ChargenEndpunkte
{
    private const string Was = "Charge";

    public static void MapChargen(this RouteGroupBuilder api)
    {
        api.MapGet("/chargen", Liste).Seitenweise<ChargeKurz>(Sortierung).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapGet("/chargen/vorschlag", Vorschlag).Berechtigung(MaterialBerechtigungen.ChargeAnlegen);
        api.MapGet("/chargen/{id:guid}", Lesen).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapGet("/chargen/{id:guid}/verwendung", Verwendung).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapGet("/chargen/{id:guid}/aenderungen", Aenderungen).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapGet("/chargen/{id:guid}/aufkleber", ChargenDrucke.Aufkleber).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapGet("/chargen/{id:guid}/sperrkarte", ChargenDrucke.Sperrkarte).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapPost("/chargen/vorschau", Vorschau).Berechtigung(MaterialBerechtigungen.ChargeSehen);
        api.MapPost("/chargen", Anlegen).Berechtigung(MaterialBerechtigungen.ChargeAnlegen).ZweiVerbindungen();
        api.MapPut("/chargen/{id:guid}", Aendern).Berechtigung(MaterialBerechtigungen.ChargeAendern);
        api.MapDelete("/chargen/{id:guid}", Loeschen).Berechtigung(MaterialBerechtigungen.ChargeLoeschen);
    }

    /// <summary>So viele passende Artikel gehen als Liste in die Chargensuche (dann mit Index), darüber als Unterabfrage.</summary>
    private const int ArtikelAlsListe = 1000;

    private static readonly Listensortierung<ChargeEintrag> Sortierung = new Listensortierung<ChargeEintrag>("-nummer", c => c.Id)
        .Mit("nummer", c => c.Nummer)
        .Mit("artikel", c => c.ArtikelNummer)
        .Mit("masseKg", c => c.MasseKg)
        .Mit("rezyklatAnteilProzent", c => c.RezyklatAnteilProzent)
        .Mit("entstandenAm", c => c.EntstandenAm);

    /// <summary>
    /// Chargen seitenweise, neueste zuerst. Suche (<see cref="Suchtext"/>, Wörter einzeln) in Chargennummer, Artikel, Werkstoff,
    /// Lieferantencharge, Schmelze und Herkunftsbeleg; Filter Artikel, Stufe, Status.
    /// </summary>
    private static async Task<IResult> Liste([AsParameters] Listenanfrage anfrage, string? nummer, string? artikel, Chargenstufe? stufe, Chargenstatus? status, MaterialDbContext db, CancellationToken ct)
    {
        IQueryable<ChargeEintrag> alle = db.Chargen.AsNoTracking();
        var nummern = string.IsNullOrWhiteSpace(nummer) ? anfrage.NurNummern : [nummer.Trim()];
        if (nummern.Count > 0)
        {
            alle = alle.Where(c => nummern.Contains(c.Nummer));
        }
        var abfrage = alle;
        if (!string.IsNullOrWhiteSpace(artikel))
        {
            abfrage = abfrage.Where(c => c.ArtikelNummer == artikel.Trim());
        }
        if (stufe is { } s)
        {
            var text = s.ToString();
            abfrage = abfrage.Where(c => c.Stufe == text);
        }
        if (status is { } st)
        {
            var text = st.ToString();
            abfrage = abfrage.Where(c => c.Status == text);
        }
        var woerter = Suchtext.Woerter(anfrage.Suche);
        var werkstoffe = woerter.Count == 0 ? [] : await db.Werkstoffe.AsNoTracking().ToListAsync(ct);
        foreach (var wort in woerter)
        {
            var passend = db.Artikel.AsNoTracking().Where(ArtikelEndpunkte.Passt(werkstoffe, wort)).Select(a => a.Id);
            var ids = await passend.Take(ArtikelAlsListe + 1).ToListAsync(ct);
            var eigene = Suchfilter.InSpalte<ChargeEintrag>(wort, c => c.Suche);
            abfrage = abfrage.Where(ids.Count switch
            {
                0 => eigene,
                <= ArtikelAlsListe => eigene.Oder(c => ids.Contains(c.ArtikelId)),
                _ => eigene.Oder(c => passend.Contains(c.ArtikelId)),
            });
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q, ct);
        return Results.Ok(seite.Mit(await KurzAsync(db, seite.Zeilen, ct)));
    }

    /// <summary>Vorschau aus dem Nummernkreis <c>material.charge</c>, ohne die Nummer zu verbrauchen.</summary>
    private static async Task<IResult> Vorschlag(INummernkreise nummern, CancellationToken ct) =>
        Results.Ok(new { Nummer = await nummern.VorschauAsync(Chargenregeln.Nummernkreis, ct) });

    private static async Task<IResult> Lesen(Guid id, MaterialDbContext db, CancellationToken ct) =>
        await AusgabeAsync(db, id, ct) is { } a ? Results.Ok(a) : Antworten.NichtGefunden(Was, id);

    private static async Task<IResult> Verwendung(Guid id, string? richtung, MaterialDbContext db, CancellationToken ct)
    {
        var start = await db.Chargen.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (start is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var vorwaerts = string.Equals(richtung, "vorwaerts", StringComparison.OrdinalIgnoreCase);
        if (!vorwaerts && richtung is not null && !string.Equals(richtung, "rueckwaerts", StringComparison.OrdinalIgnoreCase))
        {
            return Antworten.Ungueltig("Verwendungsnachweis", "richtung", "Richtung „rueckwaerts“ (woraus?) oder „vorwaerts“ (wohin?).");
        }
        var kette = vorwaerts ? await Chargenkette.VorwaertsAsync(db, id, ct) : await Chargenkette.RueckwaertsAsync(db, id, ct);
        var ids = kette.Chargen.Append(id).ToHashSet();
        var chargen = await db.Chargen.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        var kurz = (await KurzAsync(db, chargen, ct)).ToDictionary(k => k.Id);
        var nr = chargen.ToDictionary(c => c.Id, c => c.Nummer);
        var knoten = kette.Knoten
            .Select(k => new VerwendungKnoten(k.Ebene, kurz[k.Charge], nr[k.Ueber], k.Menge, k.Einheit, Einheiten.Anzeige(k.Einheit), k.MasseKg, [.. k.Pfad.Select(p => nr[p])]))
            .OrderBy(k => string.Join('\u0001', k.Pfad), StringComparer.Ordinal)
            .ToList();
        var artikel = await ArtikelAsync(db, chargen.Select(c => c.ArtikelId), ct);
        var eltern = await db.Chargenbezuege.AsNoTracking().Where(b => ids.Contains(b.KindId)).Select(b => b.KindId).Distinct().ToListAsync(ct);
        var quellen = chargen.Where(c => c.Id != id || !vorwaerts)
            .Where(c => Knoten(c, artikel, eltern.Contains(c.Id)) is var k && (k.Stufe == Chargenstufe.Mahlgut || k.Artikel == Rezyklatart.Mahlgut || (!k.HatEltern && (k.AnteilProzent > 0m || k.Artikel == Rezyklatart.Rezyklat))))
            .Select(c => c.Nummer).Order(StringComparer.Ordinal).ToList();
        return Results.Ok(new VerwendungAusgabe(kurz[id], vorwaerts ? "vorwaerts" : "rueckwaerts", knoten, kette.Abgeschnitten,
            [.. chargen.Where(c => c.Id != id && c.Status == nameof(Chargenstatus.Gesperrt)).Select(c => c.Nummer).Order(StringComparer.Ordinal)],
            vorwaerts ? [] : quellen));
    }

    private static async Task<IResult> Aenderungen(Guid id, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var c = await db.Chargen.Where(c => c.Id == id).Select(c => new { c.Nummer, c.ErstelltAm }).FirstOrDefaultAsync(ct);
        return c is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Charge", c.Nummer, Von: c.ErstelltAm), rechte, ct));
    }

    /// <summary>Rechnet wie beim Sichern, ohne zu sichern; mit <paramref name="id"/> wie beim Ändern dieser Charge.</summary>
    private static async Task<IResult> Vorschau(ChargeEingabe eingabe, Guid? id, MaterialDbContext db, IZaehleinheiten zaehleinheiten, CancellationToken ct)
    {
        var vorhanden = id is { } i ? await db.Chargen.AsNoTracking().Include(x => x.Eltern).FirstOrDefaultAsync(x => x.Id == i, ct) : null;
        var stand = new Pruefstand();
        var (fehler, _) = await PruefeAsync(db, zaehleinheiten, eingabe, vorhanden, ct, stand);
        var hinweis = stand.MasseKg is { } masse && stand.Eltern.All(e => e.BezugKg is not null)
            ? Chargenverwendung.SchwererAlsEinsatz(masse, stand.EinsatzKg, stand.Eltern.Count > 0)
            : null;
        return Results.Ok(new ChargeVorschau(fehler, stand.MasseKg, stand.EinsatzKg, stand.Eltern, hinweis is null ? [] : [hinweis]));
    }

    /// <summary>
    /// Sperrt die Zeilen der Eltern-Chargen (und der geänderten Charge) bis zum Ende der Transaktion: gleichzeitige
    /// Verwendungen derselben Charge warten aufeinander und sehen den Rest danach. Feste Reihenfolge verhindert Verklemmungen.
    /// </summary>
    private static Task SperrenAsync(MaterialDbContext db, ChargeEingabe eingabe, Guid? eigene, CancellationToken ct) =>
        SperrenAsync(db, [.. (eingabe.Eltern ?? []).Select(b => Leer(b.Charge)).OfType<string>().Distinct()], eigene, ct);

    internal static async Task SperrenAsync(MaterialDbContext db, string[] nummern, Guid? eigene, CancellationToken ct)
    {
        if (nummern.Length == 0 && eigene is null)
        {
            return;
        }
        var sql = $"SELECT 1 FROM \"{db.Schema}\".charge WHERE mandant_nummer = {{0}} AND (nummer = ANY({{1}}) OR id = {{2}}) ORDER BY id FOR UPDATE";
        await db.Database.ExecuteSqlRawAsync(sql, [db.MandantNummer, nummern, eigene ?? Guid.Empty], ct);
    }

    private static async Task<IResult> Anlegen(ChargeEingabe eingabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, INummernkreise nummern, TimeProvider zeit, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperrenAsync(db, eingabe, null, ct);
        var (fehler, plan) = await PruefeAsync(db, zaehleinheiten, eingabe, null, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = zeit.GetUtcNow();
        var c = new ChargeEintrag { Id = Guid.CreateVersion7(), Nummer = await NummerAsync(db, nummern, plan!.Nummer, ct), ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(c, plan, jetzt);
        db.Chargen.Add(c);
        if (await Antworten.SichernAsync(db, Was, "nummer", Doppelt(c.Nummer), ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Created($"/api/material/chargen/{c.Id}", await AusgabeAsync(db, c.Id, ct));
    }

    /// <summary>
    /// Nummer einer neuen Charge: leer → nächste aus dem Kreis <c>material.charge</c> (von Hand belegte überspringen);
    /// von Hand im Kreisformat → Kreis nachziehen, damit die nächste automatische Nummer dahinter liegt.
    /// </summary>
    internal static async Task<string> NummerAsync(MaterialDbContext db, INummernkreise nummern, string? nummer, CancellationToken ct)
    {
        if (nummer is not null)
        {
            await nummern.NachziehenAsync(Chargenregeln.Nummernkreis, nummer, ct);
            return nummer;
        }
        for (var versuch = 0; ; versuch++)
        {
            var neu = (await nummern.NaechsteAsync(Chargenregeln.Nummernkreis, ct)).Text;
            if (versuch >= 100 || !await db.Chargen.AnyAsync(c => c.Nummer == neu, ct))
            {
                return neu;
            }
        }
    }

    private static async Task<IResult> Aendern(Guid id, ChargeEingabe eingabe, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IEnumerable<IChargenverwendung> verwendung, ModuleCatalog module, CancellationToken ct)
    {
        var c = await db.Chargen.Include(x => x.Eltern).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (c.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, c.Version);
        }
        // Was ein Befund gesperrt hat, gibt nur er wieder frei, auch nicht auf dem Umweg über einen anderen Grund. Gibt es sein Modul nicht mehr, könnte das niemand: Dann gilt die Sperre wie von Hand.
        if (c.Sperrbezug is { } bezug && module.Modules.Any(m => bezug.StartsWith($"{m.Manifest.Id}/", StringComparison.Ordinal)) && (eingabe.Status != Chargenstatus.Gesperrt || Leer(eingabe.Sperrgrund) != c.Sperrgrund))
        {
            return Antworten.InVerwendung(Was, $"Gesperrt hat sie {c.Sperrgrund} Bitte dort freigeben.", "ist wegen eines Befunds gesperrt");
        }
        // Vor der Transaktion: So hält die Anfrage nie zwei Verbindungen.
        var belege = await BelegeAsync(verwendung, c.Nummer, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperrenAsync(db, eingabe, id, ct);
        var gesperrt = c.Status == nameof(Chargenstatus.Gesperrt);
        var (fehler, plan) = await PruefeAsync(db, zaehleinheiten, eingabe, c, ct);
        if (c.Fuehrung is { } beleg)
        {
            // Sperren muss immer gehen, auch wenn der Artikel inzwischen gesperrt ist oder die Masse sich heute anders rechnete: Hier zählen nur die Felder, die hier änderbar sind.
            var texte = fehler.Where(f => Texte.Contains(f.Key)).ToDictionary(f => f.Key, f => f.Value);
            if (texte.Count > 0)
            {
                return Antworten.Ungueltig(Was, texte);
            }
            if (Weicht(c, eingabe))
            {
                return Antworten.InVerwendung(Was, $"Charge {c.Nummer} führt {beleg}: Artikel, Menge, Maße und Eltern kommen von dort. Status und Texte bleiben änderbar.", "kommt aus der Fertigung");
            }
            Texteintrag(c, eingabe, DateTimeOffset.UtcNow);
            return await AbschliessenAsync();
        }
        // Regel 3: Eltern mit Kindern behalten Menge, Masse und Anteil, damit gespeicherte Werte der Kinder nie veralten.
        var kinder = await db.Chargenbezuege.AsNoTracking().Where(b => b.ElternId == id).Join(db.Chargen, b => b.KindId, k => k.Id, (b, k) => k.Nummer).Distinct().ToListAsync(ct);
        if (kinder.Count + belege.Count > 0 && !fehler.Keys.Any(Texte.Contains) && (plan is null || KernGeaendert(c, plan)) && !Weicht(c, eingabe) && !AngabeWeicht(c, eingabe))
        {
            // Niemand hat Festes geändert, nur der Artikel ist inzwischen ein anderer (gesperrt, Gewicht berichtigt): Sperren muss trotzdem gehen, gerechnet bleibt, was gespeichert ist.
            Texteintrag(c, eingabe, DateTimeOffset.UtcNow);
            return await AbschliessenAsync();
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if (kinder.Count > 0 && KernGeaendert(c, plan!))
        {
            return Antworten.InVerwendung(Was,
                $"Charge {c.Nummer} ist schon in {string.Join(", ", kinder.Order(StringComparer.Ordinal))} eingegangen: Artikel, Stufe, Menge, Maße, Masse, Eltern und Regeneratanteil sind fest. Status und Texte bleiben änderbar.");
        }
        if (belege.Count > 0 && KernGeaendert(c, plan!))
        {
            return Antworten.InVerwendung(Was, $"Charge {c.Nummer} ist schon eingesetzt ({string.Join(", ", belege)}): Artikel, Menge, Maße, Masse, Eltern und Regeneratanteil sind fest. Status und Texte bleiben änderbar.");
        }
        Uebernehmen(c, plan!, DateTimeOffset.UtcNow);
        return await AbschliessenAsync();

        async Task<IResult> AbschliessenAsync()
        {
            if (gesperrt != (c.Status == nameof(Chargenstatus.Gesperrt)))
            {
                // Ausgangsbuch: in derselben Transaktion wie die Sperre. Laufende Aufträge halten an oder gehen weiter.
                if (gesperrt)
                {
                    db.Veroeffentlichen(new ChargeFreigegeben(c.Nummer, c.ArtikelNummer));
                }
                else
                {
                    db.Veroeffentlichen(new ChargeGesperrt(c.Nummer, c.ArtikelNummer));
                }
            }
            Antworten.NaechsteVersion(db, c, eingabe.Version);
            if (await Antworten.SichernAsync(db, Was, "nummer", Doppelt(c.Nummer), ct) is { } problem)
            {
                return problem;
            }
            await transaktion.CommitAsync(ct);
            return Results.Ok(await AusgabeAsync(db, c.Id, ct));
        }
    }

    /// <summary>Felder, die auch an einer geführten Charge hier geändert werden.</summary>
    private static readonly HashSet<string> Texte = ["nummer", "lieferant", "lieferantenCharge", "schmelze", "herkunftsbeleg", "sperrgrund", "haltbarBis"];

    /// <summary>Will die Eingabe etwas ändern, das der führende Beleg bestimmt? Die Masse rechnet niemand nach.</summary>
    private static bool Weicht(ChargeEintrag c, ChargeEingabe e)
    {
        var eltern = e.Eltern ?? [];
        return Leer(e.Artikel) != c.ArtikelNummer || (Leer(e.ArtikelIndex) is { } index && index != c.ArtikelIndex) || e.Stufe?.ToString() != c.Stufe || e.Menge != c.Menge || Kennung(e.Einheit) != c.Einheit
            || e.LaengeMm != c.LaengeMm || e.BreiteMm != c.BreiteMm || e.DickeMm != c.DickeMm || (e.MasseKg is { } kg && kg != c.MasseKg)
            || eltern.Count != c.Eltern.Count || eltern.Any(b => !c.Eltern.Any(x => x.ElternNummer == Leer(b.Charge) && x.Art == b.Art?.ToString() && x.Menge == b.Menge && x.Einheit == Kennung(b.Einheit ?? x.Einheit)));
    }

    /// <summary>Von Hand angegebene Masse oder Regeneratanteil geändert oder geleert.</summary>
    private static bool AngabeWeicht(ChargeEintrag c, ChargeEingabe e) =>
        (e.MasseKg is null && c.MasseHerkunft == "Eingegeben") || e.RezyklatAnteilProzent != c.RezyklatEingabe;

    private static async Task<List<string>> BelegeAsync(IEnumerable<IChargenverwendung> verwendung, string charge, CancellationToken ct)
    {
        List<string> belege = [];
        foreach (var v in verwendung)
        {
            belege.AddRange(await v.BelegeAsync(charge, ct));
        }
        return belege;
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, MaterialDbContext db, IEnumerable<IChargenverwendung> verwendung, CancellationToken ct)
    {
        var c = await db.Chargen.Include(x => x.Eltern).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != c.Version)
        {
            return Antworten.Konflikt(Was, c.Version);
        }
        var kinder = await db.Chargenbezuege.AsNoTracking().Where(b => b.ElternId == id).Join(db.Chargen, b => b.KindId, k => k.Id, (b, k) => k.Nummer).Distinct().ToListAsync(ct);
        if (kinder.Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Charge {c.Nummer} ist in {string.Join(", ", kinder.Order(StringComparer.Ordinal))} eingegangen und lässt sich nicht löschen; sperren statt löschen.");
        }
        if (c.Fuehrung is { } fuehrung)
        {
            return Antworten.InVerwendung(Was, $"Charge {c.Nummer} führt {fuehrung}; ein Reststück nimmt man dort zurück, ein Fertigungslos bleibt.");
        }
        if (await BelegeAsync(verwendung, c.Nummer, ct) is { Count: > 0 } belege)
        {
            return Antworten.InVerwendung(Was, $"Charge {c.Nummer} ist eingesetzt ({string.Join(", ", belege)}) und lässt sich nicht löschen; sperren statt löschen.");
        }
        db.Chargen.Remove(c);
        return await Antworten.SichernAsync(db, Was, "nummer", "", ct) ?? Results.NoContent();
    }

    private static string Doppelt(string nummer) => $"Die Charge {nummer} gibt es schon.";

    /// <summary>Geprüfte Eingabe mit gerechneter Masse, gerechnetem Anteil und aufgelösten Eltern.</summary>
    internal sealed record Plan(
        string? Nummer, ArtikelEintrag Artikel, string? Index, Chargenstufe Stufe, decimal Menge, string Einheit,
        decimal? Laenge, decimal? Breite, decimal? Dicke, Chargenmasse Masse, Rezyklatweg Anteil, decimal? Eingabe,
        ChargeEingabe Werte, IReadOnlyList<(ChargeEintrag Eltern, Bezugsart Art, decimal Menge, string Einheit, decimal MasseKg, string? Grund)> Bezuege);

    /// <summary>Zwischenstände der Prüfung für die Vorschau, auch wenn noch Felder fehlen.</summary>
    internal sealed class Pruefstand
    {
        public decimal? MasseKg { get; set; }

        public decimal EinsatzKg => Eltern.Sum(e => e.BezugKg ?? 0m);

        public List<ElternRest> Eltern { get; } = [];
    }

    private static string? Leer(string? s) => WerkstoffEndpunkte.Leer(s);

    internal static string Kennung(string? k) => Einheiten.Finde(k)?.Kennung ?? k?.Trim().ToUpperInvariant() ?? "";

    /// <summary>Feldregeln, Artikel, Index, Masse, Eltern (kein Ring, kein Selbstbezug, nicht überbucht), Rezyklatanteil (F10) und eindeutige Nummer.</summary>
    internal static async Task<(Dictionary<string, string> Fehler, Plan? Plan)> PruefeAsync(
        MaterialDbContext db, IZaehleinheiten zaehleinheiten, ChargeEingabe e, ChargeEintrag? vorhanden, CancellationToken ct, Pruefstand? stand = null)
    {
        var fehler = new Dictionary<string, string>();
        var nummer = Leer(e.Nummer);
        // Neue Charge ohne Nummer: die Nummer kommt erst beim Sichern aus dem Nummernkreis (keine Lücke bei Feldfehlern).
        var automatisch = vorhanden is null && nummer is null;
        if (!automatisch && Chargenregeln.NummerFehler(nummer) is { } nf)
        {
            fehler["nummer"] = nf;
        }
        else if (vorhanden is not null && nummer != vorhanden.Nummer)
        {
            fehler["nummer"] = $"Die Nummer einer Charge lässt sich nicht ändern ({vorhanden.Nummer}). Eine neue Charge anlegen.";
        }
        else if (vorhanden is null && nummer is not null && await db.Chargen.AnyAsync(c => c.Nummer == nummer, ct))
        {
            fehler["nummer"] = Doppelt(nummer!);
        }
        Chargenregeln.Text(fehler, "lieferant", "Der Lieferant", e.Lieferant, Chargenregeln.TextMaxLaenge);
        Chargenregeln.Text(fehler, "lieferantenCharge", "Die Lieferantencharge", e.LieferantenCharge, Chargenregeln.KurzMaxLaenge);
        Chargenregeln.Text(fehler, "schmelze", "Die Schmelze", e.Schmelze, Chargenregeln.KurzMaxLaenge);
        Chargenregeln.Text(fehler, "herkunftsbeleg", "Der Herkunftsbeleg", e.Herkunftsbeleg, Chargenregeln.TextMaxLaenge);
        Chargenregeln.Text(fehler, "sperrgrund", "Der Sperrgrund", e.Sperrgrund, Chargenregeln.TextMaxLaenge, pflicht: e.Status == Chargenstatus.Gesperrt);
        if (e.Status == Chargenstatus.Gesperrt && !fehler.ContainsKey("sperrgrund") && Leer(e.Sperrgrund) is null)
        {
            fehler["sperrgrund"] = "Zum Sperren einen Grund angeben.";
        }
        if (e.EntstandenAm is { } am && e.HaltbarBis is { } bis && bis < am)
        {
            fehler["haltbarBis"] = "Haltbar bis liegt vor dem Entstehungsdatum.";
        }
        if (e.Stufe is null)
        {
            fehler["stufe"] = "Die Stufe fehlt.";
        }

        // Artikel und Index
        ArtikelEintrag? artikel = null;
        var artikelnummer = Leer(e.Artikel);
        if (artikelnummer is null)
        {
            fehler["artikel"] = "Der Artikel fehlt.";
        }
        else
        {
            artikel = await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).FirstOrDefaultAsync(a => a.Nummer == artikelnummer, ct);
            if (artikel is null)
            {
                fehler["artikel"] = $"Den Artikel {artikelnummer} gibt es für diesen Mandanten nicht.";
            }
            else if (vorhanden?.ArtikelId != artikel.Id && Artikelpruefung.Unverwendbar(artikel) is { } grund)
            {
                fehler["artikel"] = grund;
            }
            else if (!artikel.Chargenpflichtig && vorhanden?.ArtikelId != artikel.Id)
            {
                // Chargen nur bei Bedarf (F12): ohne Schalter am Artikel keine Chargen.
                fehler["artikel"] = $"Artikel {artikelnummer} ist nicht chargenpflichtig; Chargen gibt es nur mit dem Schalter „Chargenpflichtig“ am Artikel.";
            }
        }
        string? index = null;
        if (artikel is not null)
        {
            index = Leer(e.ArtikelIndex);
            if (!artikel.Zeichnungsteil)
            {
                if (index is not null)
                {
                    fehler["artikelIndex"] = $"Artikel {artikel.Nummer} ist kein Zeichnungsteil und hat keinen Index.";
                }
            }
            else
            {
                index ??= artikel.Zeichnungsindex;
                var zeile = artikel.Indizes.FirstOrDefault(i => i.Index == index);
                if (zeile is null)
                {
                    fehler["artikelIndex"] = $"Den Index {index} gibt es an Artikel {artikel.Nummer} nicht.";
                }
                else if (zeile.Status != Indexstatus.Freigegeben && !(vorhanden is not null && vorhanden.ArtikelIndex == index && vorhanden.ArtikelId == artikel.Id))
                {
                    fehler["artikelIndex"] = $"Index {index} ist nicht freigegeben ({(zeile.Status == Indexstatus.Gesperrt ? "gesperrt" : "in Arbeit")}).";
                }
            }
        }

        // Einheit und Masse
        var einheit = Kennung(e.Einheit);
        if (string.IsNullOrWhiteSpace(e.Einheit))
        {
            fehler["einheit"] = "Die Einheit fehlt.";
        }
        else if (!Einheiten.IstFest(einheit) && (await zaehleinheiten.AlleAsync(ct)).All(z => !string.Equals(z.Kennung, einheit, StringComparison.OrdinalIgnoreCase)))
        {
            fehler["einheit"] = $"Die Einheit „{e.Einheit}“ gibt es nicht.";
        }
        Chargenmasse? masse = null;
        if (artikel is not null && !fehler.ContainsKey("einheit"))
        {
            var werkstoff = artikel.WerkstoffId is { } wid ? await db.Werkstoffe.AsNoTracking().FirstOrDefaultAsync(w => w.Id == wid, ct) : null;
            var dichte = artikel.DichteGcm3 ?? werkstoff?.DichteGcm3 ?? 0m;
            var form = Enum.Parse<Halbzeugform>(artikel.Form);
            var rechenmasse = Artikelpruefung.Rechenmasse(artikel);
            // Unveränderte Maße bestehender Chargen bleiben gültig (die Regel gilt erst seit den Artikelarten).
            if (vorhanden is null || (vorhanden.ArtikelId, vorhanden.LaengeMm, vorhanden.BreiteMm, vorhanden.DickeMm) != (artikel.Id, e.LaengeMm, e.BreiteMm, e.DickeMm))
            {
                foreach (var (feld, meldung) in Chargenregeln.Masspruefung(form, artikel.Art == nameof(Artikelart.Standardzuschnitt), e.Stufe, einheit == "STK",
                    e.LaengeMm, e.BreiteMm, e.DickeMm, rechenmasse.Mass1))
                {
                    fehler[feld] = meldung;
                }
            }
            var m = Chargenmassen.Rechne(form, rechenmasse, dichte,
                ArtikelEndpunkte.Umrechnung(artikel), new Menge(e.Menge, einheit), e.LaengeMm, e.BreiteMm, e.DickeMm, e.MasseKg);
            if (m.Ok)
            {
                masse = m.Wert with { MasseKg = Chargenverwendung.Gerundet(m.Wert.MasseKg) };
                if (stand is not null)
                {
                    stand.MasseKg = masse.MasseKg;
                }
            }
            else
            {
                fehler.TryAdd(e.Menge <= 0m ? "menge" : m.Fehler!.StartsWith("Maße", StringComparison.Ordinal) ? "laengeMm" : "masseKg", m.Fehler!);
            }
        }

        // Eltern
        var bezuege = new List<(ChargeEintrag Eltern, Bezugsart Art, decimal Menge, string Einheit, decimal MasseKg, string? Grund)>();
        var elternanteile = new List<Elternanteil>();
        var liste = e.Eltern ?? [];
        if (e.Stufe == Chargenstufe.Zukauf && liste.Count > 0)
        {
            fehler["eltern"] = "Ein Zukauf (Zugang) hat keine Eltern-Charge; für eigene Ware eine andere Stufe wählen.";
        }
        var nachfahren = vorhanden is null ? new HashSet<Guid>() : (await Chargenkette.VorwaertsAsync(db, vorhanden.Id, ct, int.MaxValue)).Chargen;
        var nummern = liste.Select(b => Leer(b.Charge)).OfType<string>().Distinct().ToList();
        var elternChargen = await db.Chargen.AsNoTracking().Where(c => nummern.Contains(c.Nummer)).ToDictionaryAsync(c => c.Nummer, ct);
        var elternArtikel = await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Where(a => elternChargen.Values.Select(c => c.ArtikelId).Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var elternMitEltern = await db.Chargenbezuege.AsNoTracking().Where(b => elternChargen.Values.Select(c => c.Id).Contains(b.KindId)).Select(b => b.KindId).Distinct().ToListAsync(ct);
        // Verwendung der Eltern-Chargen in allen anderen Folgechargen (die eigenen Bezüge kommen aus der Eingabe).
        var elternIds = elternChargen.Values.Select(c => c.Id).ToList();
        var eigeneId = vorhanden?.Id ?? Guid.Empty;
        var andere = await db.Chargenbezuege.AsNoTracking().Where(b => elternIds.Contains(b.ElternId) && b.KindId != eigeneId)
            .GroupBy(b => b.ElternId).Select(g => new { g.Key, Kg = g.Sum(x => x.MasseKg) }).ToDictionaryAsync(x => x.Key, x => x.Kg, ct);
        foreach (var (b, i) in liste.Select((b, i) => (b, i)))
        {
            var feld = $"eltern[{i}]";
            var nr = Leer(b.Charge);
            if (nr is null)
            {
                fehler[feld] = $"Zeile {i + 1}: Die Eltern-Charge fehlt.";
                continue;
            }
            if (!elternChargen.TryGetValue(nr, out var eltern))
            {
                fehler[feld] = $"Die Charge {nr} gibt es für diesen Mandanten nicht.";
                continue;
            }
            if (eltern.Nummer == nummer || eltern.Id == vorhanden?.Id)
            {
                fehler[feld] = $"Charge {nr} kann nicht ihre eigene Eltern-Charge sein.";
                continue;
            }
            if (nachfahren.Contains(eltern.Id))
            {
                fehler[feld] = $"Charge {nr} ist schon aus {nummer} entstanden; der Bezug würde einen Ring bilden.";
                continue;
            }
            if (b.Art is not { } art)
            {
                fehler[feld] = $"Zeile {i + 1}: Die Art des Bezugs fehlt (Einsatz oder Teilung).";
                continue;
            }
            if (bezuege.Any(x => x.Eltern.Id == eltern.Id && x.Art == art))
            {
                fehler[feld] = $"Charge {nr} steht zweimal als {art} in der Liste.";
                continue;
            }
            var bezugEinheit = string.IsNullOrWhiteSpace(b.Einheit) ? eltern.Einheit : Kennung(b.Einheit);
            // Unveränderter Bezug ohne neue Masse behält die gespeicherte (sie kann von Hand eingetragen sein).
            var bisher = vorhanden?.Eltern.FirstOrDefault(x => x.ElternId == eltern.Id && x.Art == art.ToString());
            var masseEingabe = b.MasseKg ?? (bisher is not null && bisher.Menge == b.Menge && bisher.Einheit == bezugEinheit ? bisher.MasseKg : null);
            var kg = Chargenmassen.Bezug(new Menge(b.Menge, bezugEinheit), new Menge(eltern.Menge, eltern.Einheit), eltern.MasseKg,
                ArtikelEndpunkte.Umrechnung(elternArtikel[eltern.ArtikelId]), masseEingabe);
            // Schon verwendet: andere Folgechargen und frühere Zeilen dieser Eingabe (Einsatz und Teilung derselben Charge).
            var belegt = andere.GetValueOrDefault(eltern.Id) + bezuege.Where(x => x.Eltern.Id == eltern.Id).Sum(x => x.MasseKg);
            var rest = new Chargenrest(eltern.Menge, eltern.MasseKg, belegt);
            var befund = kg.Ok
                ? Chargenverwendung.Pruefe(nr, eltern.MasseKg, belegt, kg.Wert, b.Ueberbuchungsgrund, bisher?.MasseKg, bisher?.Ueberbuchungsgrund)
                : default;
            stand?.Eltern.Add(new ElternRest(nr, art, rest.NichtVerwendetKg, rest.NichtVerwendeteMenge, eltern.Einheit, Einheiten.Anzeige(eltern.Einheit),
                kg.Ok ? Chargenverwendung.Gerundet(kg.Wert) : null, kg.Ok && (!befund.Ok || befund.Wert.Ueberbucht)));
            if (!kg.Ok)
            {
                fehler[feld] = $"Charge {nr}: {kg.Fehler}";
                continue;
            }
            if (!befund.Ok)
            {
                fehler[$"{feld}.ueberbuchungsgrund"] = befund.Fehler!;
                continue;
            }
            bezuege.Add((eltern, art, b.Menge, bezugEinheit, befund.Wert.MasseKg, befund.Wert.Grund));
            elternanteile.Add(new Elternanteil(eltern.Nummer, Enum.Parse<Chargenstufe>(eltern.Stufe), befund.Wert.MasseKg, eltern.RezyklatAnteilProzent));
        }

        // Rezyklatanteil (F10)
        Rezyklatweg? anteil = null;
        if (artikel is not null && e.Stufe is { } stufe && !fehler.Keys.Any(k => k.StartsWith("eltern", StringComparison.Ordinal)))
        {
            var r = Rezyklatrechnung.Rechne(stufe, Enum.Parse<Rezyklatart>(artikel.Rezyklat), elternanteile, e.RezyklatAnteilProzent);
            if (r.Ok)
            {
                anteil = r.Wert;
            }
            else
            {
                fehler[e.RezyklatAnteilProzent is not null ? "rezyklatAnteilProzent" : "eltern"] = r.Fehler!.Replace("Der Artikel", $"Artikel {artikel.Nummer}", StringComparison.Ordinal);
            }
        }
        if (fehler.Count > 0)
        {
            return (fehler, null);
        }
        return (fehler, new Plan(nummer, artikel!, index, e.Stufe!.Value, e.Menge, einheit, e.LaengeMm, e.BreiteMm, e.DickeMm ?? DickeVomArtikel(artikel!, e),
            masse!, anteil!, e.RezyklatAnteilProzent, e, bezuege));
    }

    /// <summary>Platten und Bleche ohne eigene Dicke an der Charge: Dicke des Artikels (für Anzeige und Rechenweg).</summary>
    private static decimal? DickeVomArtikel(ArtikelEintrag a, ChargeEingabe e) =>
        e.LaengeMm is not null && e.BreiteMm is not null && a.Form is nameof(Halbzeugform.Platte) or nameof(Halbzeugform.Blech) ? Artikelpruefung.Rechenmasse(a).Mass1 : null;

    private static bool KernGeaendert(ChargeEintrag c, Plan p) =>
        c.ArtikelId != p.Artikel.Id || c.Stufe != p.Stufe.ToString() || c.Menge != p.Menge || c.Einheit != p.Einheit
        || c.LaengeMm != p.Laenge || c.BreiteMm != p.Breite || c.DickeMm != p.Dicke || c.MasseKg != p.Masse.MasseKg
        || c.RezyklatAnteilProzent != Math.Round(p.Anteil.AnteilProzent, 10, MidpointRounding.AwayFromZero) || c.RezyklatEingabe != p.Eingabe
        || c.Eltern.Count != p.Bezuege.Count
        || p.Bezuege.Any(b => !c.Eltern.Any(x => x.ElternId == b.Eltern.Id && x.Art == b.Art.ToString() && x.Menge == b.Menge && x.Einheit == b.Einheit && x.MasseKg == b.MasseKg));

    private static void Texteintrag(ChargeEintrag c, ChargeEingabe e, DateTimeOffset jetzt)
    {
        c.EntstandenAm = e.EntstandenAm ?? (c.EntstandenAm == default ? Betriebsuhr.Tag(jetzt) : c.EntstandenAm);
        c.HaltbarBis = e.HaltbarBis;
        c.Lieferant = Leer(e.Lieferant);
        c.LieferantenCharge = Leer(e.LieferantenCharge);
        c.Schmelze = Leer(e.Schmelze);
        c.GesperrtAm = e.Status != Chargenstatus.Gesperrt ? null : c.Status == nameof(Chargenstatus.Gesperrt) ? c.GesperrtAm : jetzt;
        // Ein anderer Grund macht daraus eine Sperre von Hand; solange das sperrende Modul da ist, lehnt Aendern ihn ab.
        c.Sperrbezug = e.Status == Chargenstatus.Gesperrt && Leer(e.Sperrgrund) == c.Sperrgrund ? c.Sperrbezug : null;
        c.Status = (e.Status ?? Chargenstatus.Frei).ToString();
        c.Sperrgrund = e.Status == Chargenstatus.Gesperrt ? Leer(e.Sperrgrund) : null;
        c.Herkunftsbeleg = Leer(e.Herkunftsbeleg);
        c.GeaendertAm = jetzt;
    }

    internal static void Uebernehmen(ChargeEintrag c, Plan p, DateTimeOffset jetzt)
    {
        var e = p.Werte;
        c.ArtikelId = p.Artikel.Id;
        c.ArtikelNummer = p.Artikel.Nummer;
        c.ArtikelIndex = p.Index;
        c.Stufe = p.Stufe.ToString();
        c.Menge = p.Menge;
        c.Einheit = p.Einheit;
        (c.LaengeMm, c.BreiteMm, c.DickeMm) = (p.Laenge, p.Breite, p.Dicke);
        c.MasseKg = p.Masse.MasseKg;
        c.MasseHerkunft = p.Masse.Herkunft;
        c.MasseRechenweg = p.Masse.Rechenweg.Length > Chargenregeln.RechenwegMaxLaenge ? p.Masse.Rechenweg[..Chargenregeln.RechenwegMaxLaenge] : p.Masse.Rechenweg;
        c.RezyklatAnteilProzent = p.Anteil.AnteilProzent;
        c.RezyklatEingabe = p.Eingabe;
        Texteintrag(c, e, jetzt);
        // Bezüge an Ort und Stelle abgleichen (eindeutiger Index Kind/Eltern/Art: erst löschen, dann anlegen wäre riskant).
        foreach (var alt in c.Eltern.Where(x => !p.Bezuege.Any(b => b.Eltern.Id == x.ElternId && b.Art.ToString() == x.Art)).ToList())
        {
            c.Eltern.Remove(alt);
        }
        foreach (var b in p.Bezuege)
        {
            var zeile = c.Eltern.FirstOrDefault(x => x.ElternId == b.Eltern.Id && x.Art == b.Art.ToString());
            if (zeile is null)
            {
                zeile = new ChargenbezugEintrag { ElternId = b.Eltern.Id, ElternNummer = b.Eltern.Nummer, Art = b.Art.ToString() };
                c.Eltern.Add(zeile);
            }
            (zeile.Menge, zeile.Einheit, zeile.MasseKg, zeile.Ueberbuchungsgrund) = (b.Menge, b.Einheit, b.MasseKg, b.Grund);
        }
    }

    internal static async Task<Dictionary<Guid, ArtikelEintrag>> ArtikelAsync(MaterialDbContext db, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var liste = ids.Distinct().ToList();
        return await db.Artikel.AsNoTracking().Where(a => liste.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
    }

    internal static Rezyklatknoten Knoten(ChargeEintrag c, IReadOnlyDictionary<Guid, ArtikelEintrag> artikel, bool hatEltern) =>
        new(c.Nummer, Enum.Parse<Chargenstufe>(c.Stufe), Enum.Parse<Rezyklatart>(artikel[c.ArtikelId].Rezyklat), c.RezyklatAnteilProzent, hatEltern);

    /// <summary>Kurzform mit Artikel, Werkstoff, Verwendung und Anzahl der Eltern und Kinder (eine Abfrage je Art, nicht je Charge).</summary>
    internal static async Task<IReadOnlyList<ChargeKurz>> KurzAsync(MaterialDbContext db, IReadOnlyCollection<ChargeEintrag> chargen, CancellationToken ct)
    {
        var ids = chargen.Select(c => c.Id).ToList();
        var artikel = await ArtikelAsync(db, chargen.Select(c => c.ArtikelId), ct);
        var eltern = await db.Chargenbezuege.AsNoTracking().Where(b => ids.Contains(b.KindId)).GroupBy(b => b.KindId).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Anzahl, ct);
        var kinder = await db.Chargenbezuege.AsNoTracking().Where(b => ids.Contains(b.ElternId)).GroupBy(b => b.ElternId)
            .Select(g => new { g.Key, Anzahl = g.Count(), Kg = g.Sum(x => x.MasseKg) }).ToDictionaryAsync(x => x.Key, x => (x.Anzahl, x.Kg), ct);
        var werkstoffIds = artikel.Values.Select(a => a.WerkstoffId).OfType<Guid>().Distinct().ToList();
        var werkstoffe = await db.Werkstoffe.AsNoTracking().Where(w => werkstoffIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, ct);
        return [.. chargen.Select(c =>
        {
            var a = artikel[c.ArtikelId];
            return Kurz(c, a, a.WerkstoffId is { } w ? werkstoffe.GetValueOrDefault(w) : null, eltern.GetValueOrDefault(c.Id), kinder.GetValueOrDefault(c.Id));
        })];
    }

    private static ChargeKurz Kurz(ChargeEintrag c, ArtikelEintrag a, WerkstoffEintrag? w, int eltern, (int Anzahl, decimal Kg) kinder)
    {
        var rest = new Chargenrest(c.Menge, c.MasseKg, kinder.Kg);
        var stufe = Enum.Parse<Chargenstufe>(c.Stufe);
        return new(c.Id, c.Nummer, a.Nummer, a.Bezeichnung, a.Rezyklat, c.ArtikelIndex, c.Stufe, Chargentexte.Stufe(stufe), Chargentexte.Herkunft(stufe).ToString(),
            c.Menge, c.Einheit, Einheiten.Anzeige(c.Einheit), c.MasseKg, c.RezyklatAnteilProzent, c.Status, c.EntstandenAm, c.Schmelze, eltern, kinder.Anzahl,
            w?.Nummer, w?.Bezeichnung, c.LieferantenCharge, rest.VerwendetKg, rest.NichtVerwendetKg, rest.NichtVerwendeteMenge);
    }

    /// <summary>Vollständige Ausgabe mit Eltern, Kindern, Rechenweg des Anteils, gesperrten Vorfahren und Zeugnissen (eigene und geerbte).</summary>
    internal static async Task<ChargeAusgabe?> AusgabeAsync(MaterialDbContext db, Guid id, CancellationToken ct)
    {
        var c = await db.Chargen.AsNoTracking().Include(x => x.Eltern).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
        {
            return null;
        }
        var a = await db.Artikel.AsNoTracking().FirstAsync(x => x.Id == c.ArtikelId, ct);
        var kinderBezuege = await db.Chargenbezuege.AsNoTracking().Where(b => b.ElternId == id).ToListAsync(ct);
        var vorfahren = await Chargenkette.RueckwaertsAsync(db, id, ct);
        var nahe = c.Eltern.Select(b => b.ElternId).Concat(kinderBezuege.Select(b => b.KindId)).Concat(vorfahren.Chargen).Distinct().ToList();
        var verwandte = await db.Chargen.AsNoTracking().Where(x => nahe.Contains(x.Id)).ToListAsync(ct);
        var kurz = (await KurzAsync(db, verwandte, ct)).ToDictionary(k => k.Id);
        var stufe = Enum.Parse<Chargenstufe>(c.Stufe);
        var anteile = c.Eltern.Select(b => new Elternanteil(b.ElternNummer, Enum.Parse<Chargenstufe>(kurz[b.ElternId].Stufe), b.MasseKg, kurz[b.ElternId].RezyklatAnteilProzent)).ToList();
        var weg = Rezyklatrechnung.Rechne(stufe, Enum.Parse<Rezyklatart>(a.Rezyklat), anteile, c.RezyklatEingabe);
        // Gespeicherter Anteil gilt; der Rechenweg wird aus den (festen) Eltern neu aufgebaut.
        var rechenweg = weg.Ok ? weg.Wert : new Rezyklatweg("Gespeichert", [], 0m, 0m, c.RezyklatAnteilProzent, $"Gespeicherter Anteil {Chargentexte.Z(c.RezyklatAnteilProzent)} %: {weg.Fehler}");

        var zeugnisChargen = vorfahren.Chargen.Append(id).ToList();
        var zeugnisse = await db.Zeugnisse.AsNoTracking().Include(z => z.Chargen).Where(z => z.Chargen.Any(x => zeugnisChargen.Contains(x.ChargeId))).ToListAsync(ct);
        var nr = verwandte.ToDictionary(x => x.Id, x => x.Nummer);
        nr[id] = c.Nummer;
        var ebene = vorfahren.Knoten.GroupBy(k => k.Charge).ToDictionary(g => g.Key, g => g.Min(k => k.Ebene));
        var zeugnisAusgaben = zeugnisse
            .SelectMany(z => z.Chargen.Where(x => zeugnisChargen.Contains(x.ChargeId)).Select(x => (z, x.ChargeId)))
            .OrderBy(t => t.ChargeId == id ? 0 : ebene.GetValueOrDefault(t.ChargeId)).ThenBy(t => t.z.Art, StringComparer.Ordinal).ThenBy(t => t.z.Nummer, StringComparer.Ordinal)
            .Select(t => new ChargenzeugnisAusgabe(ZeugnisEndpunkte.Ausgabe(t.z), nr[t.ChargeId], t.ChargeId != id))
            .ToList();

        var rest = new Chargenrest(c.Menge, c.MasseKg, kinderBezuege.Sum(b => b.MasseKg));
        var schwerer = Chargenverwendung.SchwererAlsEinsatz(c.MasseKg, c.Eltern.Sum(b => b.MasseKg), c.Eltern.Count > 0);
        return new ChargeAusgabe(
            c.Id, c.Nummer, a.Nummer, a.Bezeichnung, a.Rezyklat, a.Sorte, a.Chargenpflichtig, a.Zeichnungsteil, c.ArtikelIndex,
            c.Stufe, Chargentexte.Stufe(stufe), Chargentexte.Herkunft(stufe).ToString(), c.Menge, c.Einheit, Einheiten.Anzeige(c.Einheit),
            c.LaengeMm, c.BreiteMm, c.DickeMm, c.MasseKg, c.MasseHerkunft, c.MasseRechenweg,
            c.RezyklatAnteilProzent, c.RezyklatEingabe, rechenweg,
            c.EntstandenAm, c.HaltbarBis, c.Lieferant, c.LieferantenCharge, c.Schmelze, c.Status, c.Sperrgrund, c.Herkunftsbeleg,
            [.. c.Eltern.OrderBy(b => b.ElternNummer, StringComparer.Ordinal).Select(b => new BezugAusgabe(kurz[b.ElternId], b.Art, b.Menge, b.Einheit, Einheiten.Anzeige(b.Einheit), b.MasseKg, b.Ueberbuchungsgrund))],
            [.. kinderBezuege.OrderBy(b => kurz[b.KindId].Nummer, StringComparer.Ordinal).Select(b => new BezugAusgabe(kurz[b.KindId], b.Art, b.Menge, b.Einheit, Einheiten.Anzeige(b.Einheit), b.MasseKg, b.Ueberbuchungsgrund))],
            rest.VerwendetKg,
            [.. verwandte.Where(x => vorfahren.Chargen.Contains(x.Id) && x.Status == nameof(Chargenstatus.Gesperrt)).Select(x => x.Nummer).Order(StringComparer.Ordinal)],
            zeugnisAusgaben, c.Version, c.GeaendertAm, rest.NichtVerwendetKg, rest.NichtVerwendeteMenge, schwerer is null ? [] : [schwerer], c.Fuehrung);
    }
}
