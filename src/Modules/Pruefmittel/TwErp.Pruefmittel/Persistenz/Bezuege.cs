using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Vertrag <see cref="IPruefmittelAuskunft"/>.</summary>
internal sealed class PruefmittelAuskunft(PruefmittelDbContext db, Pruefmitteldienst dienst) : IPruefmittelAuskunft
{
    public async Task<PruefmittelInfo?> LesenAsync(string nummer, DateOnly? stichtag = null, CancellationToken ct = default) =>
        await db.Pruefmittel.AsNoTracking().FirstOrDefaultAsync(p => p.Nummer == nummer, ct) is { } p ? await dienst.InfoAsync(p, stichtag, ct) : null;

    public async Task<IReadOnlyList<PruefmittelInfo>> FuerArbeitsplatzAsync(string arbeitsplatz, DateOnly? stichtag = null, CancellationToken ct = default)
    {
        List<PruefmittelInfo> liste = [];
        foreach (var p in await db.Pruefmittel.AsNoTracking().Where(p => p.Arbeitsplatz == arbeitsplatz && p.Status != Pruefmittelstatus.Ausgemustert).OrderBy(p => p.Nummer).ToListAsync(ct))
        {
            liste.Add(await dienst.InfoAsync(p, stichtag, ct));
        }
        return liste;
    }
}

/// <summary>Vertrag <see cref="IPruefmittelsperre"/>.</summary>
internal sealed class Pruefmittelsperre(Pruefmitteldienst dienst) : IPruefmittelsperre
{
    public async Task<bool> SperrenAsync(Sperrauftrag auftrag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        var text = Pruefmittelregeln.Leer(auftrag.Text) is { } t ? t[..Math.Min(t.Length, Pruefmittelregeln.GrundMaxLaenge)] : null;
        var (problem, _) = await dienst.SchreibenAsync(auftrag.Nummer, null, a =>
        {
            if (a.Mittel.Status == Pruefmittelstatus.Ausgemustert)
            {
                return PruefmittelEndpunkte.Geht("Ausgemustert.");
            }
            dienst.Melden(a, auftrag.Grund, text, $"{auftrag.Bezug.Modul}/{auftrag.Bezug.Objektart}/{auftrag.Bezug.Schluessel}");
            return null;
        }, ct);
        return problem is null;
    }
}

/// <summary>Höchste vergebene Nummern für <c>SNRO</c>.</summary>
internal sealed class Pruefmittelnummernbestand(PruefmittelDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Pruefmittelregeln.Nummernkreis, Pruefmittelregeln.Vorgangskreis, Versandregeln.Sendungskreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        var (format, nummern) = kreis switch
        {
            Pruefmittelregeln.Vorgangskreis => (Pruefmittelregeln.Vorgangsformat, db.Vorgaenge.AsNoTracking().Select(v => v.Nummer)),
            Versandregeln.Sendungskreis => (Versandregeln.Sendungsformat, db.Sendungen.AsNoTracking().Select(s => s.Nummer)),
            _ => (Pruefmittelregeln.Nummernformat, db.Pruefmittel.AsNoTracking().Select(p => p.Nummer)),
        };
        var anfang = Nummernformat.Anfang(format, jahr ?? 0);
        // Fünfstellig aufgefüllt: Die längste und darin größte ist die höchste.
        var hoechste = await nummern.Where(n => n.StartsWith(anfang)).OrderByDescending(n => n.Length).ThenByDescending(n => n).FirstOrDefaultAsync(ct);
        return hoechste is null ? 0 : Nummernformat.Laufnummer(format, jahr ?? 0, hoechste) ?? 0;
    }
}

/// <summary>Befehlsfeld: Nummer oder gescanntes Etikett öffnet das Prüfmittel, eine Vorgangsnummer den Vorgang, eine Sendungsnummer die Sendung.</summary>
internal sealed class Pruefmittelnummernsuche(PruefmittelDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(PruefmittelBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var gesucht = Scancode.Lies(nummer) is { Art: Scancode.Pruefmittel } code ? code.Schluessel : nummer;
        string[] schreibweisen = [gesucht, gesucht.ToUpperInvariant()];
        var transaktion = await TransaktionAsync(ct);
        List<Nummerntreffer> treffer = [.. (await db.Pruefmittel.AsNoTracking().Where(p => schreibweisen.Contains(p.Nummer)).Select(p => new { p.Nummer, p.Bezeichnung }).ToListAsync(ct)).Select(p => new Nummerntreffer("Prüfmittel", $"{p.Nummer} {p.Bezeichnung}", $"{transaktion} {p.Nummer}"))];
        treffer.AddRange((await db.Vorgaenge.AsNoTracking().Where(v => schreibweisen.Contains(v.Nummer)).Select(v => v.Nummer).ToListAsync(ct)).Select(n => new Nummerntreffer("Kalibrierung", n, $"PM13 {n}")));
        treffer.AddRange((await db.Sendungen.AsNoTracking().Where(s => schreibweisen.Contains(s.Nummer)).Select(s => new { s.Nummer, s.Labor }).ToListAsync(ct)).Select(s => new Nummerntreffer("Prüfmittelsendung", $"{s.Nummer} {s.Labor}".TrimEnd(), $"PM31 {s.Nummer}")));
        return treffer;
    }

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(PruefmittelBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var transaktion = await TransaktionAsync(ct);
        return [.. (await Pruefmittelliste.Gesucht(db.Pruefmittel.AsNoTracking(), text).OrderBy(p => p.Nummer).Take(INummernsuche.HoechstensTreffer).Select(p => new { p.Nummer, p.Bezeichnung }).ToListAsync(ct))
            .Select(p => new Nummerntreffer("Prüfmittel", $"{p.Nummer} {p.Bezeichnung}", $"{transaktion} {p.Nummer}"))];
    }

    /// <summary>Wer nur sperren darf, landet nach dem Scan dort, wo der Knopf dafür steht.</summary>
    private async Task<string> TransaktionAsync(CancellationToken ct) => await rechte.HatAsync(PruefmittelBerechtigungen.Aendern, ct) || await rechte.HatAsync(PruefmittelBerechtigungen.Sperren, ct) ? "PM02" : "PM03";
}

/// <summary>Anzeigename in Aufgaben und Ereignissen.</summary>
internal sealed class Pruefmittelaufloeser(PruefmittelDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => PruefmittelModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(PruefmittelBerechtigungen.Sehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        return objektart switch
        {
            PruefmittelEintrag.Objektart => await db.Pruefmittel.AsNoTracking().Where(p => schluessel.Contains(p.Nummer)).ToDictionaryAsync(p => p.Nummer, p => new Objektanzeige($"{p.Nummer} {p.Bezeichnung}", $"PM02 {p.Nummer}"), ct),
            KalibriervorgangEintrag.Objektart => await db.Vorgaenge.AsNoTracking().Where(v => schluessel.Contains(v.Nummer)).Join(db.Pruefmittel, v => v.PruefmittelId, p => p.Id, (v, p) => new { v.Nummer, p.Bezeichnung })
                .ToDictionaryAsync(v => v.Nummer, v => new Objektanzeige($"{v.Nummer} {v.Bezeichnung}", $"PM13 {v.Nummer}"), ct),
            SendungEintrag.Objektart => await db.Sendungen.AsNoTracking().Where(s => schluessel.Contains(s.Nummer)).ToDictionaryAsync(s => s.Nummer, s => new Objektanzeige(s.Labor == null ? s.Nummer : $"{s.Nummer} {s.Labor}", $"PM31 {s.Nummer}"), ct),
            _ => new Dictionary<string, Objektanzeige>(),
        };
    }
}

/// <summary>Anleitung, Foto und Zeugnisse am Prüfmittel.</summary>
internal sealed class PruefmittelDokumente(PruefmittelDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => PruefmittelModule.Kennung;

    public string Objektart => PruefmittelEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Pruefmittel.AsNoTracking().Where(p => p.Nummer == schluessel).Select(p => p.Bezeichnung).FirstOrDefaultAsync(ct) is { } bezeichnung
            ? new(schluessel, $"Prüfmittel {schluessel} {bezeichnung}", await rechte.HatAsync(PruefmittelBerechtigungen.Sehen, ct), await rechte.HatAsync(PruefmittelBerechtigungen.Aendern, ct)) : null;
}

/// <summary>Zeugnis am Kalibriervorgang. Auch an einem abgeschlossenen: Das Papier kommt oft später.</summary>
internal sealed class KalibrierungDokumente(PruefmittelDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public string Modul => PruefmittelModule.Kennung;

    public string Objektart => KalibriervorgangEintrag.Objektart;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        await db.Vorgaenge.AsNoTracking().AnyAsync(v => v.Nummer == schluessel, ct)
            ? new(schluessel, $"Kalibrierung {schluessel}", await rechte.HatAsync(PruefmittelBerechtigungen.Sehen, ct), await rechte.HatAsync(PruefmittelBerechtigungen.Erfassen, ct)) : null;
}

/// <summary>Kunden, denen Prüfmittel gehören, für Löschschutz und Zuordnungsliste des Moduls Partner.</summary>
internal sealed class Partnerbezug(PruefmittelDbContext db) : IPartnerbezug
{
    public string Modul => PruefmittelModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Pruefmittel.AsNoTracking().Where(p => p.Partner != null && partnernummern.Contains(p.Partner)).GroupBy(p => p.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Prüfmittel", "Prüfmittel")));

    public async Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) =>
        [.. Partnerzuordnungen.Freitexte((await db.Pruefmittel.AsNoTracking().Where(p => p.Kunde != null && p.Partner == null).Select(p => new { p.Kunde, p.Nummer }).ToListAsync(ct)).Select(p => (p.Kunde!, p.Nummer)), "Prüfmittel")];

    /// <summary>Prüfmittel hängen nicht am Kunden als Schlüssel: kein Konflikt möglich.</summary>
    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Partnerzuordnungen.ZuordnenAsync(db, db.Pruefmittel, zuordnungen, ct);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Partnerzuordnungen.ZuruecknehmenAsync(db, db.Pruefmittel, lauf, ct);
}

/// <summary>Fest zugeordnete Prüfmittel am Arbeitsplatz.</summary>
internal sealed class Arbeitsplatzverwendung(PruefmittelDbContext db) : IArbeitsplatzverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default) =>
        [.. (await db.Pruefmittel.AsNoTracking().Where(p => p.Arbeitsplatz == arbeitsplatznummer && p.Status != Pruefmittelstatus.Ausgemustert).OrderBy(p => p.Nummer).Select(p => p.Nummer).Take(20).ToListAsync(ct)).Select(n => $"Prüfmittel {n}")];
}
