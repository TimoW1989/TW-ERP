using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Vertrag <see cref="IWerkzeugAuskunft"/>.</summary>
internal sealed class WerkzeugAuskunft(WerkzeugeDbContext db, Werkzeugdienst dienst, Ruestdienst ruesten) : IWerkzeugAuskunft
{
    public async Task<KomponenteInfo?> KomponenteAsync(string nummer, CancellationToken ct = default)
    {
        if (await db.Komponenten.AsNoTracking().FirstOrDefaultAsync(k => k.Nummer == nummer, ct) is not { } k)
        {
            return null;
        }
        var klasse = await dienst.KlasseAsync(k.Klasse, ct);
        return new(k.Nummer, k.Bezeichnung, k.Klasse, klasse.Art, k.Schneidstoff, k.Schneiden, k.Hersteller, k.Bestellnummer, k.Lieferant, klasse.Standgroessenart, k.Standgroesse ?? klasse.Standgroesse, k.StandgroesseNachSchliff, k.HoechsteNachschliffe, k.Meldebestand, k.Gesperrt,
            [.. (await dienst.BestandAsync([k.Id], ct))[k.Id].Select(b => new BestandInfo(b.Lagerort, b.Zustand, b.Menge))], k.PreisEuro);
    }

    public async Task<KomplettwerkzeugInfo?> KomplettwerkzeugAsync(string nummer, CancellationToken ct = default)
    {
        if (await db.Komplettwerkzeuge.AsNoTracking().Include(t => t.Stueckliste).FirstOrDefaultAsync(t => t.Nummer == nummer, ct) is not { } t)
        {
            return null;
        }
        var klasse = await dienst.KlasseAsync(t.Klasse, ct);
        var ids = t.Stueckliste.ConvertAll(z => z.KomponenteId);
        var namen = await db.Komponenten.AsNoTracking().Where(k => ids.Contains(k.Id)).ToDictionaryAsync(k => k.Id, k => k.Bezeichnung, ct);
        return new(t.Nummer, t.Bezeichnung, t.Klasse, klasse.Art, t.LaengeMm, t.DurchmesserMm, t.AuskraglaengeMm, t.Schneiden, klasse.Standgroessenart, t.Standgroesse ?? klasse.Standgroesse, t.Aufnahme, t.Gesperrt,
            [.. t.Stueckliste.OrderBy(z => z.Reihenfolge).Select(z => new StuecklistenInfo(z.Komponente, namen[z.KomponenteId], z.Menge))]);
    }

    public async Task<WerkzeuglisteInfo?> WerkzeuglisteAsync(string arbeitsplatz, string programm, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(programm);
        var schluessel = ListenEndpunkte.Programmschluessel(programm);
        return await InfosAsync(db.Werkzeuglisten.Where(l => l.Arbeitsplatz == arbeitsplatz && l.Programmschluessel == schluessel), _ => true, ct) is [var liste, ..] ? liste : null;
    }

    public Task<IReadOnlyList<WerkzeuglisteInfo>> WerkzeuglistenZuArbeitsgangAsync(string artikel, string? index, string arbeitsgang, CancellationToken ct = default) =>
        InfosAsync(db.Werkzeuglisten.Where(l => db.Listenversionen.Any(v => v.WerkzeuglisteId == l.Id && v.Artikel == artikel)), v => v.Artikel == artikel && v.ArtikelIndex == index && v.Arbeitsgang == arbeitsgang, ct);

    /// <summary>Je Liste zählt nur ihre zuletzt freigegebene Version; passt sie nicht, gilt keine ältere.</summary>
    private async Task<IReadOnlyList<WerkzeuglisteInfo>> InfosAsync(IQueryable<WerkzeuglisteEintrag> listen, Func<ListenversionEintrag, bool> passt, CancellationToken ct)
    {
        var koepfe = await listen.AsNoTracking().Where(l => !l.Gesperrt).OrderBy(l => l.Nummer).Take(100).ToListAsync(ct);
        var ids = koepfe.ConvertAll(l => l.Id);
        var versionen = await db.Listenversionen.AsNoTracking().Include(v => v.Zeilen)
            .Where(v => ids.Contains(v.WerkzeuglisteId) && v.Status == Listenstatus.Freigegeben && !db.Listenversionen.Any(j => j.WerkzeuglisteId == v.WerkzeuglisteId && j.Status == Listenstatus.Freigegeben && j.Versionsnummer > v.Versionsnummer))
            .ToDictionaryAsync(v => v.WerkzeuglisteId, ct);
        var werkzeuge = versionen.Values.SelectMany(v => v.Zeilen).Select(z => z.KomplettwerkzeugId).OfType<Guid>().Distinct().ToList();
        var typen = await db.Komplettwerkzeuge.AsNoTracking().Where(t => werkzeuge.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        return [.. koepfe.Where(l => versionen.TryGetValue(l.Id, out var v) && passt(v)).Select(l =>
        {
            var v = versionen[l.Id];
            return new WerkzeuglisteInfo(l.Nummer, v.Versionsnummer, l.Arbeitsplatz, l.Programm, v.Artikel, v.ArtikelIndex, v.Arbeitsgang, [.. v.Zeilen.OrderBy(z => z.Zeile).Select(z =>
            {
                var t = z.KomplettwerkzeugId is { } id ? typen[id] : null;
                return new WerkzeuglistenzeileInfo(z.Platz, z.Komplettwerkzeug, z.Betriebsmittel, t?.Bezeichnung, z.EingriffJeTeil, t is null ? null : klassen.GetValueOrDefault(t.Klasse)?.Standgroessenart, z.Bemerkung);
            })]);
        })];
    }

    public async Task<IReadOnlyList<RuestbedarfInfo>> RuestbedarfAsync(string werkzeugliste, int versionsnummer, int stueck, CancellationToken ct = default)
    {
        var zeilen = await db.Listenversionen.AsNoTracking().Where(v => v.Nummer == werkzeugliste && v.Versionsnummer == versionsnummer).SelectMany(v => v.Zeilen).Where(z => z.KomplettwerkzeugId != null)
            .Join(db.Komplettwerkzeuge, z => z.KomplettwerkzeugId, t => (Guid?)t.Id, (z, t) => new { z.Zeile, z.EingriffJeTeil, t.Nummer, t.Bezeichnung, t.Klasse, t.Standgroesse }).ToListAsync(ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        // Dasselbe Werkzeug auf zwei Plätzen teilt sich die Arbeit; mindestens so viele, wie Plätze genannt sind.
        return [.. zeilen.GroupBy(z => z.Nummer, StringComparer.Ordinal).OrderBy(g => g.Min(z => z.Zeile)).Select(g =>
        {
            var z = g.First();
            var klasse = klassen.GetValueOrDefault(z.Klasse);
            var bedarf = g.Any(x => x.EingriffJeTeil is not null) ? g.Sum(x => x.EingriffJeTeil) * stueck : null;
            var standgroesse = z.Standgroesse ?? klasse?.Standgroesse;
            return new RuestbedarfInfo(z.Nummer, z.Bezeichnung, bedarf, klasse?.Standgroessenart, standgroesse, Math.Max(g.Count(), Werkzeugregeln.Anzahl(bedarf, standgroesse)));
        })];
    }

    public Task<RuestbedarfNettoInfo?> NettobedarfAsync(string arbeitsplatz, string werkzeugliste, int versionsnummer, int stueck, CancellationToken ct = default) => ruesten.NettobedarfAsync(arbeitsplatz, werkzeugliste, versionsnummer, stueck, ct);
}

/// <summary>Höchste vergebene Nummern für <c>SNRO</c>.</summary>
internal sealed class Werkzeugnummernbestand(WerkzeugeDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Werkzeugregeln.Komponentenkreis, .. Werkzeugregeln.Typkreise.Select(k => k.Kennung), Werkzeugregeln.Listenkreis, Halterregeln.Kreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        if (Werkzeugregeln.Typkreise.FirstOrDefault(k => k.Kennung == kreis) is { } typkreis)
        {
            // Alle Kreise teilen sich das Format: Es zählt nur, was im eigenen Bereich liegt. Fünfstellig ordnen Text und Zahl gleich.
            var (von, bis) = (Nummernformat.Formatieren(typkreis.Format, 0, typkreis.Von!.Value), Nummernformat.Formatieren(typkreis.Format, 0, typkreis.Bis!.Value));
#pragma warning disable CA1309 // Übersetzt sich in einen Vergleich der Datenbank.
            var typ = await db.Komplettwerkzeuge.AsNoTracking().Where(t => t.Nummer.Length == von.Length && string.Compare(t.Nummer, von) >= 0 && string.Compare(t.Nummer, bis) <= 0).MaxAsync(t => t.Nummer, ct);
#pragma warning restore CA1309
            return typ is null ? 0 : Nummernformat.Laufnummer(typkreis.Format, 0, typ) ?? 0;
        }
        if (kreis == Halterregeln.Kreis)
        {
            // Eigene, z. B. gravierte Kennzeichen stehen daneben und zählen nicht.
            var beginn = Halterregeln.Format[..Halterregeln.Format.IndexOf('{', StringComparison.Ordinal)];
            var eigene = await db.Exemplare.AsNoTracking().Where(h => h.Kennzeichen.StartsWith(beginn)).Select(h => h.Kennzeichen).ToListAsync(ct);
            return eigene.Select(k => Nummernformat.Laufnummer(Halterregeln.Format, 0, k) ?? 0).DefaultIfEmpty().Max();
        }
        var (format, nummern) = kreis == Werkzeugregeln.Listenkreis ? (Werkzeugregeln.Listenformat, db.Werkzeuglisten.AsNoTracking().Select(l => l.Nummer)) : (Werkzeugregeln.Komponentenformat, db.Komponenten.AsNoTracking().Select(k => k.Nummer));
        var hoechste = await nummern.OrderByDescending(n => n.Length).ThenByDescending(n => n).FirstOrDefaultAsync(ct);
        return hoechste is null ? 0 : Nummernformat.Laufnummer(format, jahr ?? 0, hoechste) ?? 0;
    }
}

/// <summary>Befehlsfeld: Nummer oder gescanntes Fachetikett öffnet die Komponente, sonst Werkzeug oder Liste.</summary>
internal sealed class Werkzeugnummernsuche(WerkzeugeDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(WerkzeugeBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var code = Scancode.Lies(nummer);
        if (code is { Art: Scancode.Werkzeughalter })
        {
            return await HalterAsync(db.Exemplare.Where(h => h.Kennzeichen == code.Schluessel), ct);
        }
        var gesucht = (code is { Art: Scancode.Werkzeugkomponente } ? code.Schluessel : nummer).Trim().ToUpperInvariant();
        if (await HalterAsync(db.Exemplare.Where(h => h.Kennzeichen == gesucht), ct) is { Count: > 0 } halter)
        {
            return halter;
        }
        return await TrefferAsync(db.Komponenten.Where(k => k.Nummer == gesucht), db.Komplettwerkzeuge.Where(t => t.Nummer == gesucht), db.Werkzeuglisten.Where(l => l.Nummer == gesucht), ct);
    }

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default) => !await rechte.HatAsync(WerkzeugeBerechtigungen.Sehen, ct) ? []
        : [.. (await TrefferAsync(Komponentenliste.Gesucht(db.Komponenten, text), KomplettwerkzeugEndpunkte.Gesucht(db.Komplettwerkzeuge, text), ListenEndpunkte.Gesucht(db, db.Werkzeuglisten, text), ct))
            .Concat(await HalterAsync(HalterEndpunkte.Gesucht(db.Exemplare, text), ct)).Take(INummernsuche.HoechstensTreffer)];

    /// <summary>WZ31 bucht; wer das nicht darf, sieht den Halter im Magazin oder in der Liste.</summary>
    private async Task<IReadOnlyList<Nummerntreffer>> HalterAsync(IQueryable<ExemplarEintrag> halter, CancellationToken ct) => !await rechte.HatAsync(WerkzeugeBerechtigungen.RuestenBuchen, ct) ? []
        : [.. (await halter.AsNoTracking().OrderBy(h => h.Kennzeichen).Take(INummernsuche.HoechstensTreffer).Select(h => new { h.Kennzeichen, h.Komplettwerkzeug }).ToListAsync(ct)).Select(h => new Nummerntreffer("Werkzeughalter", $"{h.Kennzeichen} {h.Komplettwerkzeug ?? "leer"}", $"WZ31 {h.Kennzeichen}"))];

    private async Task<IReadOnlyList<Nummerntreffer>> TrefferAsync(IQueryable<KomponenteEintrag> komponenten, IQueryable<KomplettwerkzeugEintrag> typen, IQueryable<WerkzeuglisteEintrag> listen, CancellationToken ct)
    {
        var max = INummernsuche.HoechstensTreffer;
        // Wer den Stamm nicht pflegt, bucht auf der Anzeige: WZ03 genügt.
        var aendern = await rechte.HatAsync(WerkzeugeBerechtigungen.StammAendern, ct);
        var liste = await rechte.HatAsync(WerkzeugeBerechtigungen.ListeAendern, ct);
        List<Nummerntreffer> treffer = [.. (await komponenten.AsNoTracking().OrderBy(k => k.Nummer).Take(max).Select(k => new { k.Nummer, k.Bezeichnung }).ToListAsync(ct)).Select(k => new Nummerntreffer("Werkzeugkomponente", $"{k.Nummer} {k.Bezeichnung}", $"{(aendern ? "WZ02" : "WZ03")} {k.Nummer}"))];
        treffer.AddRange((await typen.AsNoTracking().OrderBy(t => t.Nummer).Take(max).Select(t => new { t.Nummer, t.Bezeichnung }).ToListAsync(ct)).Select(t => new Nummerntreffer("Komplettwerkzeug", $"{t.Nummer} {t.Bezeichnung}", $"{(aendern ? "WZ12" : "WZ13")} {t.Nummer}")));
        treffer.AddRange((await listen.AsNoTracking().OrderBy(l => l.Nummer).Take(max).Select(l => new { l.Nummer, l.Arbeitsplatz, l.Programm }).ToListAsync(ct)).Select(l => new Nummerntreffer("Werkzeugliste", $"{l.Nummer} {l.Programm} ({l.Arbeitsplatz})", $"{(liste ? "WZ22" : "WZ23")} {l.Nummer}")));
        return [.. treffer.Take(max)];
    }
}

/// <summary>Anzeigename in Aufgaben und Ereignissen.</summary>
internal sealed class Werkzeugaufloeser(WerkzeugeDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => WerkzeugeModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(WerkzeugeBerechtigungen.Sehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        return objektart switch
        {
            KomponenteEintrag.Objektart => await db.Komponenten.AsNoTracking().Where(k => schluessel.Contains(k.Nummer)).ToDictionaryAsync(k => k.Nummer, k => new Objektanzeige($"{k.Nummer} {k.Bezeichnung}", $"WZ03 {k.Nummer}"), ct),
            KomplettwerkzeugEintrag.Objektart => await db.Komplettwerkzeuge.AsNoTracking().Where(t => schluessel.Contains(t.Nummer)).ToDictionaryAsync(t => t.Nummer, t => new Objektanzeige($"{t.Nummer} {t.Bezeichnung}", $"WZ13 {t.Nummer}"), ct),
            WerkzeuglisteEintrag.Objektart => await db.Werkzeuglisten.AsNoTracking().Where(l => schluessel.Contains(l.Nummer)).ToDictionaryAsync(l => l.Nummer, l => new Objektanzeige($"{l.Nummer} {l.Programm}", $"WZ23 {l.Nummer}"), ct),
            ExemplarEintrag.Objektart => await db.Exemplare.AsNoTracking().Where(h => schluessel.Contains(h.Kennzeichen)).ToDictionaryAsync(h => h.Kennzeichen, h => new Objektanzeige(h.Komplettwerkzeug == null ? h.Kennzeichen : $"{h.Kennzeichen} {h.Komplettwerkzeug}", $"WZ31 {h.Kennzeichen}"), ct),
            _ => new Dictionary<string, Objektanzeige>(),
        };
    }
}

/// <summary>Katalogblatt und Foto an der Komponente.</summary>
internal sealed class KomponentenDokumente(WerkzeugeDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => WerkzeugeModule.Kennung;

    public string Objektart => KomponenteEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Komponenten.AsNoTracking().Where(k => k.Nummer == schluessel).Select(k => k.Bezeichnung).FirstOrDefaultAsync(ct) is { } bezeichnung
            ? new(schluessel, $"Werkzeugkomponente {schluessel} {bezeichnung}", await rechte.HatAsync(WerkzeugeBerechtigungen.Sehen, ct), await rechte.HatAsync(WerkzeugeBerechtigungen.StammAendern, ct)) : null;
}

/// <summary>Zusammenbauskizze und Foto am Komplettwerkzeug.</summary>
internal sealed class KomplettwerkzeugDokumente(WerkzeugeDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => WerkzeugeModule.Kennung;

    public string Objektart => KomplettwerkzeugEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Komplettwerkzeuge.AsNoTracking().Where(t => t.Nummer == schluessel).Select(t => t.Bezeichnung).FirstOrDefaultAsync(ct) is { } bezeichnung
            ? new(schluessel, $"Komplettwerkzeug {schluessel} {bezeichnung}", await rechte.HatAsync(WerkzeugeBerechtigungen.Sehen, ct), await rechte.HatAsync(WerkzeugeBerechtigungen.StammAendern, ct)) : null;
}

/// <summary>Lieferanten der Komponenten für den Löschschutz des Moduls Partner.</summary>
internal sealed class Partnerbezug(WerkzeugeDbContext db) : IPartnerbezug
{
    public string Modul => WerkzeugeModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Komponenten.AsNoTracking().Where(k => k.Partner != null && partnernummern.Contains(k.Partner)).GroupBy(k => k.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Werkzeugkomponente", "Werkzeugkomponenten")));

    /// <summary>Die Zuordnungsliste gilt Kunden; ein Lieferant ohne Partnernummer bleibt Text.</summary>
    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>Werkzeuglisten, passende Werkzeuge und Lagerorte eines Arbeitsplatzes.</summary>
internal sealed class Arbeitsplatzverwendung(WerkzeugeDbContext db) : IArbeitsplatzverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default) =>
    [
        .. (await db.Werkzeuglisten.AsNoTracking().Where(l => l.Arbeitsplatz == arbeitsplatznummer && !l.Gesperrt).OrderBy(l => l.Nummer).Select(l => l.Nummer).Take(10).ToListAsync(ct)).Select(n => $"Werkzeugliste {n}"),
        .. (await db.Komplettwerkzeuge.AsNoTracking().Where(t => !t.Gesperrt && t.Maschinen.Any(m => m.Arbeitsplatz == arbeitsplatznummer)).OrderBy(t => t.Nummer).Select(t => t.Nummer).Take(10).ToListAsync(ct)).Select(n => $"Komplettwerkzeug {n}"),
        .. (await db.Lagerorte.AsNoTracking().Where(l => l.Arbeitsplatz == arbeitsplatznummer && !l.Gesperrt).OrderBy(l => l.Pfad).Select(l => l.Pfad).Take(10).ToListAsync(ct)).Select(p => $"Werkzeug-Lagerort {p}"),
        .. await db.Magazine.AsNoTracking().AnyAsync(m => m.Arbeitsplatz == arbeitsplatznummer, ct) ? (string[])["Werkzeugmagazin (WZ27)"] : [],
    ];
}

/// <summary>Artikel in Werkzeuglisten: kein Hindernis beim Archivieren, aber beim Löschen.</summary>
internal sealed class Artikelverwendung(WerkzeugeDbContext db) : IArtikelverwendung
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Keine = new Dictionary<string, IReadOnlyList<string>>();

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => Task.FromResult(Keine);

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        (await db.Listenversionen.AsNoTracking().Where(v => v.Artikel != null && artikelnummern.Contains(v.Artikel)).Select(v => new { Artikel = v.Artikel!, v.Nummer }).Distinct().ToListAsync(ct))
            .GroupBy(v => v.Artikel, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(v => v.Nummer).Order(StringComparer.Ordinal).Select(n => $"Werkzeugliste {n}")], StringComparer.Ordinal);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => Task.FromResult(Keine);
}
