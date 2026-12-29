using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Artikel, der statt eines gesperrten gilt.</summary>
public sealed record Nachfolger(string Nummer, string Bezeichnung);

/// <summary>Vorhandener Artikel, der derselbe sein kann.</summary>
/// <param name="Grund">Worin er übereinstimmt.</param>
/// <param name="NeuerIndex">Dieselbe Zeichnung in einem anderen Stand: dort einen neuen Index anlegen.</param>
/// <param name="Nachfolger">Der Treffer ist gesperrt und ersetzt; zu verwenden ist dieser.</param>
/// <param name="GleicherKunde">Beide nennen denselben Kunden.</param>
/// <param name="Kunde">Kunde des Treffers; null auch dann, wenn der Aufrufer Kundennamen nicht sehen darf.</param>
public sealed record Dublette(string Nummer, string Bezeichnung, string Status, bool Gesperrt, string Grund, Dublettenstufe Stufe, bool NeuerIndex, Nachfolger? Nachfolger, string? Kunde,
    string? Zeichnungsnummer, bool GleicherKunde)
{
    /// <summary>Hält das Anlegen an.</summary>
    public bool Sicher => Stufe == Dublettenstufe.Sicher;
}

/// <summary>
/// Sucht zu Merkmalen die vorhandenen Artikel (<see cref="Artikeldubletten"/>). Kandidaten liefert der Index über gemeinsame Schlüssel, das
/// Urteil spricht die Domänenregel. Archivierte und ersetzte Artikel warnen nur bzw. führen zum Nachfolger.
/// </summary>
internal static class Dublettensuche
{
    public const int Hoechstens = 5;
    public const int GrundspalteMaxLaenge = Artikelregeln.DublettengrundMaxLaenge + 80;

    /// <summary>Recht des Moduls Partner, Kunden zu sehen. Material kennt das Modul nicht; ohne das Recht bleibt der Name weg.</summary>
    public const string KundenRecht = "partner.stamm.sehen";

    public static Artikelmerkmale Merkmale(ArtikelEintrag a, WerkstoffEintrag? werkstoff = null)
    {
        var form = Enum.Parse<Halbzeugform>(a.Form);
        return new(Enum.Parse<Artikelart>(a.Art), a.Vorlage, a.Bezeichnung, form, Artikelpruefung.Masse(a), a.WerkstoffId?.ToString(), Namen(werkstoff), a.Sorte, a.Farbe,
            Enum.Parse<Rezyklatart>(a.Rezyklat), a.Oberflaeche is null ? null : Enum.Parse<Oberflaeche>(a.Oberflaeche), a.Endstaerke,
            form == Halbzeugform.Profil && a.Einheiten.FirstOrDefault(x => x.Einheit == "M") is { Zaehler: > 0 } m ? decimal.Round(m.Nenner / m.Zaehler, 6) : null,
            a.DickentoleranzMm, a.Kantenausfuehrung is null ? null : Enum.Parse<Kantenausfuehrung>(a.Kantenausfuehrung), a.Hersteller, a.HerstellerTeilenummer, Zeichnung(a), a.Partner, a.KundeSchluessel,
            [.. a.Indizes.Select(i => i.Index)], a.Zustand, a.Ausfuehrung);
    }

    /// <summary>Merkmale einer noch nicht gesicherten Eingabe, auch wenn Felder fehlen.</summary>
    public static Artikelmerkmale Merkmale(ArtikelEingabe e, Artikelart art, WerkstoffEintrag? werkstoff)
    {
        var form = e.Form ?? Halbzeugform.Teil;
        return new(art, e.Vorlage, e.Bezeichnung ?? "", form, Halbzeuggeometrie.Normieren(form, Artikelpruefung.Masse(e)), werkstoff?.Id.ToString(), Namen(werkstoff), e.Sorte, e.Farbe,
            e.Rezyklat ?? Rezyklatart.Neuware, form == Halbzeugform.Platte ? e.Oberflaeche : null, e.Endstaerke,
            form == Halbzeugform.Profil && e.Einheiten?.FirstOrDefault(b => Einheiten.Finde(b.Einheit)?.Kennung == "M") is { Zaehler: > 0 } m ? decimal.Round(m.Nenner / m.Zaehler, 6) : null,
            e.DickentoleranzMm, e.Kantenausfuehrung, e.Hersteller, e.HerstellerTeilenummer, e.Zeichnungsnummer, WerkstoffEndpunkte.Leer(e.Partner), Vorartikelregeln.Kundenschluessel(e.Kunde),
            WerkstoffEndpunkte.Leer(e.Zeichnungsindex) is { } index ? [index] : null, e.Zustand, e.Ausfuehrung);
    }

    private static IReadOnlyList<string>? Namen(WerkstoffEintrag? w) =>
        w is null ? null : [.. new[] { w.Nummer, w.Bezeichnung, w.Kurzname, w.Werkstoffnummer }.OfType<string>()];

    /// <summary>Artikel, die mindestens einen Schlüssel teilen, samt Umrechnungen und Indizes.</summary>
    public static async Task<List<ArtikelEintrag>> KandidatenAsync(MaterialDbContext db, IReadOnlyCollection<string> schluessel, CancellationToken ct)
    {
        string[] gesucht = [.. schluessel];
        // Je Schlüssel ein Griff in den Index: Mit „&&“ und vielen Schlüsseln schätzt der Planer zu viele Treffer und liest die ganze Tabelle.
        // Der Schemaname ist geprüft (nur a-z, 0-9, _), die Schlüssel sind ein Parameter.
        var tabelle = "\"" + db.Schema + "\".artikel";
        var sql = "SELECT * FROM " + tabelle + " WHERE id IN (SELECT t.id FROM unnest({0}) AS k(schluessel) CROSS JOIN LATERAL (SELECT id FROM "
            + tabelle + " WHERE dublettenschluessel @> ARRAY[k.schluessel]) AS t)";
        return gesucht.Length == 0 ? [] : await db.Artikel.FromSqlRaw(sql, (object)gesucht)
            .AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).AsSplitQuery().ToListAsync(ct);
    }

    /// <summary>
    /// Treffer zu einem Artikel, sichere zuerst. Was für zwei gespeicherte Artikel als „kein Duplikat“ entschieden ist, fehlt.
    /// </summary>
    /// <param name="eigener">Beim Ändern der Artikel selbst.</param>
    /// <param name="mitKunden">Darf der Aufrufer Kundennamen sehen?</param>
    public static async Task<IReadOnlyList<Dublette>> FindeAsync(MaterialDbContext db, Artikelmerkmale m, Guid? eigener, bool mitKunden, CancellationToken ct) =>
        (await FindeAlleAsync(db, [m], eigener, mitKunden, ct))[0];

    /// <summary>Wie <see cref="FindeAsync"/> für viele auf einmal (Teileliste): eine Abfrage für alle.</summary>
    public static async Task<IReadOnlyList<IReadOnlyList<Dublette>>> FindeAlleAsync(MaterialDbContext db, IReadOnlyList<Artikelmerkmale> gesucht, Guid? eigener, bool mitKunden, CancellationToken ct)
    {
        var kandidaten = await KandidatenAsync(db, gesucht.SelectMany(Artikeldubletten.Suchschluessel).ToHashSet(StringComparer.Ordinal), ct);
        kandidaten.RemoveAll(a => a.Id == eigener);
        if (kandidaten.Count == 0)
        {
            return [.. gesucht.Select(_ => (IReadOnlyList<Dublette>)[])];
        }
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        var entschieden = eigener is { } id ? await EntschiedeneAsync(db, id, Artikeldubletten.Abdruck(gesucht[0]), ct) : [];
        var merkmale = kandidaten.Where(a => !entschieden.Contains((a.Id, a.Dublettenabdruck))).Select(a => (Artikel: a, Merkmale: Merkmale(a, a.WerkstoffId is { } w ? werkstoffe.GetValueOrDefault(w) : null))).ToList();
        var treffer = gesucht.Select(m => merkmale.Select(k => (k.Artikel, Urteil: Artikeldubletten.Vergleiche(m, k.Merkmale), Kunde: Artikeldubletten.GleicherKunde(m, k.Merkmale)))
            .Where(x => x.Urteil is not null).Select(x => (x.Artikel, Urteil: x.Urteil!, x.Kunde)).ToList()).ToList();
        var nachfolger = await NachfolgerAsync(db, [.. treffer.SelectMany(t => t).Select(t => t.Artikel).Where(Partnerbezug.Ersetzt).DistinctBy(a => a.Id)], ct);
        var eigeneNummer = eigener is { } e ? await db.Artikel.AsNoTracking().Where(a => a.Id == e).Select(a => a.Nummer).FirstOrDefaultAsync(ct) : null;
        return [.. treffer.Select(t => (IReadOnlyList<Dublette>)[.. Ausgaben(t)])];

        IEnumerable<Dublette> Ausgaben(List<(ArtikelEintrag Artikel, Dublettenurteil Urteil, bool Kunde)> t)
        {
            var selbst = t.Select(x => x.Artikel.Nummer).ToHashSet(StringComparer.Ordinal);
            // Führt der ersetzte Artikel zu einem, der schon dasteht (oder zu diesem selbst), sagt er nichts Neues.
            return t.Where(x => !nachfolger.TryGetValue(x.Artikel.Id, out var n) || (!selbst.Contains(n.Nummer) && n.Nummer != eigeneNummer))
                .Select(x => Ausgabe(x.Artikel, x.Urteil, nachfolger.GetValueOrDefault(x.Artikel.Id), mitKunden, x.Kunde))
                .OrderByDescending(d => d.Stufe).ThenBy(d => d.Status == nameof(Artikelstatus.Archiviert)).ThenBy(d => d.Gesperrt).ThenBy(d => d.Nummer, StringComparer.Ordinal).Take(Hoechstens);
        }
    }

    private static Dublette Ausgabe(ArtikelEintrag a, Dublettenurteil u, Nachfolger? nachfolger, bool mitKunden, bool gleicherKunde)
    {
        var archiviert = a.Status == nameof(Artikelstatus.Archiviert);
        return new(a.Nummer, a.Bezeichnung, a.Status, a.Gesperrt, archiviert ? u.Grund + "; archiviert, lässt sich wieder aufnehmen" : u.Grund,
            archiviert ? Dublettenstufe.Wahrscheinlich : u.Stufe, u.NeuerIndex, nachfolger, mitKunden ? a.Kunde : null, Zeichnung(a), gleicherKunde);
    }

    /// <summary>Eine Ersatzkennung ist keine Zeichnung: „OZ-1000012-3“ und „OZ-1000012-4“ haben nichts gemeinsam, verglichen wird die Bezeichnung.</summary>
    private static string? Zeichnung(ArtikelEintrag a) => a.Indizes.Count > 0 && a.Indizes.All(i => Zeichnungsindex.IstOhne(i.Index)) ? null : a.Zeichnungsnummer;

    /// <summary>Je ersetztem Artikel das Ende der Kette; fehlt, wenn der Nachfolger selbst nicht verwendbar ist.</summary>
    private static async Task<Dictionary<Guid, Nachfolger>> NachfolgerAsync(MaterialDbContext db, IReadOnlyList<ArtikelEintrag> ersetzte, CancellationToken ct)
    {
        var ergebnis = new Dictionary<Guid, Nachfolger>();
        foreach (var a in ersetzte)
        {
            var gesehen = new HashSet<string>(StringComparer.Ordinal) { a.Nummer };
            for (var naechster = a.ErsetztDurch; naechster is not null && gesehen.Add(naechster);)
            {
                var nummer = naechster;
                var ziel = await db.Artikel.AsNoTracking().Where(x => x.Nummer == nummer).Select(x => new { x.Nummer, x.Bezeichnung, x.Status, x.Gesperrt, x.ErsetztDurch }).FirstOrDefaultAsync(ct);
                if (ziel is { Gesperrt: false } && ziel.Status != nameof(Artikelstatus.Archiviert))
                {
                    ergebnis[a.Id] = new(ziel.Nummer, ziel.Bezeichnung);
                }
                naechster = ziel is { Gesperrt: true } ? ziel.ErsetztDurch : null;
            }
        }
        return ergebnis;
    }

    /// <summary>Artikel mit gültigem „kein Duplikat“ zu diesem; der Abdruck beider muss noch passen.</summary>
    private static async Task<HashSet<(Guid Artikel, string Abdruck)>> EntschiedeneAsync(MaterialDbContext db, Guid id, string abdruck, CancellationToken ct) =>
        [.. (await db.Dublettenentscheide.AsNoTracking().Where(d => (d.ArtikelA == id && d.AbdruckA == abdruck) || (d.ArtikelB == id && d.AbdruckB == abdruck)).ToListAsync(ct))
            .Select(d => d.ArtikelA == id ? (d.ArtikelB, d.AbdruckB) : (d.ArtikelA, d.AbdruckA))];

    /// <summary>
    /// Sperrt die Schlüssel aller sicheren Treffer bis zum Ende der Transaktion, in fester Reihenfolge. Zwei gleichzeitige Anlagen derselben
    /// Sache teilen einen Schlüssel: Die zweite prüft erst, wenn die erste gesichert ist.
    /// </summary>
    public static async Task SperreAsync(MaterialDbContext db, Artikelmerkmale m, CancellationToken ct)
    {
        foreach (var k in Artikeldubletten.Sperrschluessel(m))
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, "dublette", db.MandantFuerFilter, k)}, 0))", ct);
        }
    }

    /// <summary>
    /// Letzte Prüfung vor dem Sichern, unter der Sperre. Sichere Treffer brauchen einen Grund; er gilt nur für die Artikel, die der Benutzer
    /// gesehen hat (<see cref="ArtikelEingabe.DublettenGesehen"/>).
    /// </summary>
    /// <param name="vorher">Merkmale vor der Änderung: Was schon damals sicher derselbe war, hält eine andere Änderung nicht auf.</param>
    /// <returns>Meldung zum Feld <c>dublettengrund</c> oder die Artikel, trotz derer gesichert wird.</returns>
    public static async Task<(string? Fehler, IReadOnlyList<ArtikelEintrag> Trotz)> PruefenAsync(MaterialDbContext db, Artikelmerkmale m, Artikelmerkmale? vorher, Guid? eigener, ArtikelEingabe e, CancellationToken ct)
    {
        var sichere = (await FindeAsync(db, m, eigener, mitKunden: false, ct)).Where(d => d.Sicher).ToList();
        List<string> nummern = [.. sichere.Select(d => d.Nummer)];
        var artikel = nummern.Count == 0 ? [] : await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => nummern.Contains(a.Nummer)).OrderBy(a => a.Nummer).ToListAsync(ct);
        if (vorher is not null)
        {
            artikel.RemoveAll(a => Artikeldubletten.Vergleiche(vorher, Merkmale(a))?.Stufe == Dublettenstufe.Sicher);
        }
        if (artikel.Count == 0)
        {
            return (null, []);
        }
        var grund = WerkstoffEndpunkte.Leer(e.Dublettengrund);
        if (grund?.Length > Artikelregeln.DublettengrundMaxLaenge)
        {
            return ($"Höchstens {Artikelregeln.DublettengrundMaxLaenge} Zeichen.", []);
        }
        if (grund is not null && (e.DublettenGesehen is null || artikel.All(a => e.DublettenGesehen.Contains(a.Nummer))))
        {
            return (null, artikel);
        }
        var neu = grund is null ? artikel : [.. artikel.Where(a => !e.DublettenGesehen!.Contains(a.Nummer))];
        var texte = neu.Select(a => sichere.First(d => d.Nummer == a.Nummer)).Select(d => $"{d.Nummer} {d.Bezeichnung} ({d.Grund}){(d.Nachfolger is { } n ? $", ersetzt durch {n.Nummer}" : "")}");
        return ($"Den Artikel gibt es schon: {string.Join("; ", texte)}. Den vorhandenen verwenden oder begründen, warum es ein eigener Artikel ist.", []);
    }

    /// <summary>Text am Artikel; der Grund gilt zugleich als „kein Duplikat“ für diese Paare.</summary>
    public static void Begruenden(MaterialDbContext db, ArtikelEintrag a, IReadOnlyList<ArtikelEintrag> trotz, string grund, string? wer)
    {
        a.Dublettengrund = $"Trotz {string.Join(", ", trotz.Select(t => t.Nummer))}: {grund}";
        foreach (var t in trotz)
        {
            db.Dublettenentscheide.Add(Dublettenbestand.Entscheid(a, Artikeldubletten.Abdruck(Merkmale(a)), t, t.Dublettenabdruck, grund, wer));
        }
    }
}
