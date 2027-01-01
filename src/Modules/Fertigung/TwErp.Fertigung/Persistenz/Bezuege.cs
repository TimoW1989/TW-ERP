using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Werkzeuge.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Vertrag <see cref="IFertigungsauftragAuskunft"/>.</summary>
internal sealed class FertigungsauftragAuskunft(FertigungDbContext db) : IFertigungsauftragAuskunft
{
    public async Task<FertigungsauftragInfo?> LesenAsync(string nummer, CancellationToken ct = default) => await db.Voll.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is { } a ? Info(a) : null;

    public async Task<IReadOnlyList<FertigungsauftragInfo>> ZuAuftragAsync(string auftrag, CancellationToken ct = default) =>
        [.. (await db.Voll.AsNoTracking().Where(a => a.Auftrag == auftrag).OrderBy(a => a.Nummer).ToListAsync(ct)).Select(Info)];

    private static FertigungsauftragInfo Info(FertigungsauftragEintrag a) => new(a.Nummer, a.Art, a.Status, a.Artikel, a.ArtikelIndex, a.Bezeichnung, a.Menge, a.Fertigungsmenge, a.Endtermin, a.Auftrag, a.Auftragsposition, a.Einteilung,
        [.. a.Halte.Select(h => h.Grund)], Fertigungsjson.Lies<List<Kundenforderung>>(a.Forderungen) ?? [],
        [.. a.Folge.Select(g => new ArbeitsgangInfo(g.Id, g.Nummer, g.Bezeichnung, g.Arbeitsplatz, g.Fremd, g.Status, a.Fertigungsmenge, g.Mengen, g.Kalkulationszeile is null ? null : a.Kalkulation, g.Kalkulationszeile is null ? null : a.Kalkulationsversion, g.Kalkulationszeile,
            g.Programm, g.Werkzeugliste, g.Werkzeuglistenversion, g.Pruefmitteltyp, g.RuestzeitMin, Zeitrechnung.Soll(g.RuestzeitMin, g.StueckzeitMin, a.Fertigungsmenge, g.TeileJeEinheit), g.IstRuestenMin, g.IstFertigenMin, g.IstUngetrenntMin))]);
}

/// <summary>Sagt dem Vertrieb, was zu seinem Auftrag schon geschehen ist, bevor er ihn ändert.</summary>
internal sealed class Auftragsbindungen(FertigungDbContext db, IBerechtigungen rechte) : IAuftragsbindung
{
    public async Task<IReadOnlyList<Auftragsbindung>> StandAsync(string auftrag, CancellationToken ct = default)
    {
        var auftraege = await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Arbeitsgaenge).Where(a => a.Auftrag == auftrag && a.Status != Fertigungsstatus.Abgebrochen).OrderBy(a => a.Nummer).ToListAsync(ct);
        var oeffnen = await rechte.HatAsync(FertigungBerechtigungen.Sehen, ct);
        return [.. auftraege.Select(a => new Auftragsbindung(a.Auftragsposition ?? 0, Text(a), oeffnen ? $"CO03 {a.Nummer}" : null, a.Status is not (Fertigungsstatus.Angelegt or Fertigungsstatus.Freigegeben)))];
    }

    internal static string Text(FertigungsauftragEintrag a) => a.Status switch
    {
        Fertigungsstatus.Angelegt => $"{a.Menge} Stück eingeplant, noch nicht zur Fertigung freigegeben",
        Fertigungsstatus.Freigegeben => $"{a.Menge} Stück zur Fertigung freigegeben, noch nicht begonnen",
        _ when a.Letzter is { Gut: > 0 } g => $"{g.Gut} von {a.Menge} gefertigt",
        _ => $"0 von {a.Menge} gefertigt, in Arbeit",
    };
}

/// <summary>Höchste vergebene Nummer für <c>SNRO</c>.</summary>
internal sealed class Fertigungsnummernbestand(FertigungDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Fertigungsregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        // Alle Nummern haben sieben Stellen, Text und Zahl ordnen also gleich.
        var hoechste = await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer.Length == 7).MaxAsync(a => a.Nummer, ct);
        return long.TryParse(hoechste, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}

/// <summary>Befehlsfeld: Nummer oder gescannte Karte öffnet den Auftrag.</summary>
internal sealed class Fertigungsnummernsuche(FertigungDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        var code = Scancode.Lies(nummer) is { Art: Scancode.Fertigungsauftrag } c ? c : null;
        var gesucht = code?.Schluessel ?? nummer;
        if (!await rechte.HatAsync(FertigungBerechtigungen.Sehen, ct)
            || await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == gesucht).Select(a => a.Bezeichnung).FirstOrDefaultAsync(ct) is not { } bezeichnung)
        {
            return [];
        }
        var melden = code is not null && await rechte.HatAsync(FertigungBerechtigungen.Melden, ct);
        return [new("Fertigungsauftrag", $"{gesucht} {bezeichnung}", melden ? $"CO11 {code!.Text}" : $"{await TransaktionAsync(ct)} {gesucht}")];
    }

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(FertigungBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var transaktion = await TransaktionAsync(ct);
        return [.. (await Auftragsliste.Gesucht(db.Fertigungsauftraege.AsNoTracking(), text, await rechte.HatAsync(FertigungFeldrechte.KundeSehen, ct)).OrderByDescending(a => a.Nummer).Take(INummernsuche.HoechstensTreffer)
            .Select(a => new { a.Nummer, a.Bezeichnung }).ToListAsync(ct)).Select(a => new Nummerntreffer("Fertigungsauftrag", $"{a.Nummer} {a.Bezeichnung}", $"{transaktion} {a.Nummer}"))];
    }

    private async Task<string> TransaktionAsync(CancellationToken ct) => await rechte.HatAsync(FertigungBerechtigungen.Aendern, ct) ? "CO02" : "CO03";
}

/// <summary>Anzeigename in Aufgaben und Ereignissen.</summary>
internal sealed class Fertigungsaufloeser(FertigungDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => FertigungModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default) =>
        objektart == Uebergangsaufgabe.Objektart ? schluessel.Contains(Uebergangsaufgabe.Schluessel) && await rechte.HatAsync(FertigungBerechtigungen.Sehen, ct)
            ? new Dictionary<string, Objektanzeige> { [Uebergangsaufgabe.Schluessel] = new("Melden ohne Charge", Uebergangsaufgabe.Schluessel) } : new Dictionary<string, Objektanzeige>()
        : objektart == Ruestauftraege.Objektart ? await rechte.HatAsync(FertigungBerechtigungen.Sehen, ct) ? await GaengeAsync(schluessel, ct) : new Dictionary<string, Objektanzeige>()
        : objektart != FertigungsauftragEintrag.Objektart || !await rechte.HatAsync(FertigungBerechtigungen.Sehen, ct) ? new Dictionary<string, Objektanzeige>()
            : await db.Fertigungsauftraege.AsNoTracking().Where(a => schluessel.Contains(a.Nummer)).ToDictionaryAsync(a => a.Nummer, a => new Objektanzeige($"{a.Nummer} {a.Bezeichnung}", $"CO02 {a.Nummer}"), ct);

    private async Task<Dictionary<string, Objektanzeige>> GaengeAsync(IReadOnlyCollection<string> schluessel, CancellationToken ct)
    {
        var auftraege = schluessel.Select(s => s.Split('/')[0]).Distinct().ToList();
        return (await db.Fertigungsauftraege.AsNoTracking().Where(a => auftraege.Contains(a.Nummer)).SelectMany(a => a.Arbeitsgaenge, (a, g) => new { a.Nummer, Gang = g.Nummer, g.Bezeichnung }).ToListAsync(ct))
            .Where(x => schluessel.Contains(Ruestauftraege.Schluessel(x.Nummer, x.Gang))).ToDictionary(x => Ruestauftraege.Schluessel(x.Nummer, x.Gang), x => new Objektanzeige($"{x.Nummer}, Arbeitsgang {x.Gang} {x.Bezeichnung}", $"CO03 {x.Nummer}"), StringComparer.Ordinal);
    }
}

/// <summary>Kunden der Fertigungsaufträge für den Löschschutz des Moduls Partner.</summary>
internal sealed class Partnerbezug(FertigungDbContext db) : IPartnerbezug
{
    public string Modul => FertigungModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        Partnerzuordnungen.Verwendung((await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Partner != null && partnernummern.Contains(a.Partner)).GroupBy(a => a.Partner!)
            .Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Anzahl, "Fertigungsauftrag", "Fertigungsaufträge")));

    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}

/// <summary>Artikel in Fertigungsaufträgen, als Teil und als Material: Ein offener hindert das Archivieren, jeder das Löschen.</summary>
internal sealed class Artikelverwendung(FertigungDbContext db) : IArtikelverwendung, IIndexverwendung
{
    private IQueryable<FertigungsauftragEintrag> Laufende => db.Fertigungsauftraege.AsNoTracking().Where(a => a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => LesenAsync(Laufende, artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> BelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) => LesenAsync(db.Fertigungsauftraege.AsNoTracking(), artikelnummern, ct);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> RechnendeBelegeAsync(IReadOnlyCollection<string> artikelnummern, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(new Dictionary<string, IReadOnlyList<string>>());

    public async Task<IReadOnlyList<Indexverwendung>> OffeneAsync(string artikel, CancellationToken ct = default) =>
        [.. (await Laufende.Where(a => a.Artikel == artikel && a.ArtikelIndex != null).OrderBy(a => a.Nummer).Select(a => new { a.Nummer, a.Status, Index = a.ArtikelIndex!, a.NeuerIndex }).ToListAsync(ct))
            .Select(a => new Indexverwendung($"Fertigungsauftrag {a.Nummer}", a.Index, $"{Fertigungsregeln.Text(a.Status)}{(a.NeuerIndex is { } neu ? $", über Index {neu} noch zu entscheiden" : "")}", $"CO02 {a.Nummer}"))];

    public async Task<IReadOnlyList<string>> BelegeAsync(string artikel, string index, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Artikel == artikel && a.ArtikelIndex == index).Select(a => a.Nummer).OrderBy(n => n).ToListAsync(ct)).Select(n => $"Fertigungsauftrag {n}")];

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LesenAsync(IQueryable<FertigungsauftragEintrag> auftraege, IReadOnlyCollection<string> artikelnummern, CancellationToken ct)
    {
        if (artikelnummern.Count == 0)
        {
            return new Dictionary<string, IReadOnlyList<string>>();
        }
        var teile = await auftraege.Where(a => a.Artikel != null && artikelnummern.Contains(a.Artikel)).Select(a => new { Artikel = a.Artikel!, a.Nummer }).ToListAsync(ct);
        var material = await auftraege.SelectMany(a => a.Material.Where(m => m.Artikel != null && artikelnummern.Contains(m.Artikel)), (a, m) => new { Artikel = m.Artikel!, a.Nummer }).ToListAsync(ct);
        return teile.Union(material).GroupBy(x => x.Artikel, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(x => x.Nummer).Order(StringComparer.Ordinal).Select(n => $"Fertigungsauftrag {n}")], StringComparer.Ordinal);
    }
}

/// <summary>Arbeitsgänge am Arbeitsplatz.</summary>
internal sealed class Arbeitsplatzverwendung(FertigungDbContext db) : IArbeitsplatzverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Arbeitsgaenge.Any(g => g.Arbeitsplatz == arbeitsplatznummer)).OrderByDescending(a => a.Nummer).Select(a => a.Nummer).Take(20).ToListAsync(ct)).Select(n => $"Fertigungsauftrag {n}")];
}

/// <summary>Arbeitsgänge laufender Aufträge, die eine Werkzeugliste nennen.</summary>
internal sealed class Listenverwendung(FertigungDbContext db) : IWerkzeuglistenverwendung
{
    public async Task<IReadOnlyList<Werkzeuglistenverwendung>> OffeneAsync(string werkzeugliste, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen)
            .SelectMany(a => a.Arbeitsgaenge.Where(g => g.Werkzeugliste == werkzeugliste && g.Status != Gangstatus.Fertig && g.Status != Gangstatus.Entfallen), (a, g) => new { a.Nummer, Gang = g.Nummer })
            .OrderBy(x => x.Nummer).ThenBy(x => x.Gang).Take(20).ToListAsync(ct)).Select(x => new Werkzeuglistenverwendung($"Fertigungsauftrag {x.Nummer}, Arbeitsgang {x.Gang}", $"CO03 {x.Nummer}"))];
}

/// <summary>Arbeitsgänge für das Rüsten: Das Modul Werkzeuge erfährt, was an einer Maschine dran ist, aber weder Kunde noch Vorgabezeit.</summary>
internal sealed class Ruestauftraege(FertigungDbContext db, IBerechtigungen rechte) : IRuestauftraege
{
    public const string Objektart = "Arbeitsgang";

    /// <summary>Auftrag und Nummer des Arbeitsgangs, z. B. „4000123/0020“; beide ändern sich nie.</summary>
    public static string Schluessel(string auftrag, string gang) => $"{auftrag}/{gang}";

    public async Task<Ruestauftrag?> FindeAsync(string code, string? arbeitsplatz, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        var gelesen = Scancode.Lies(code);
        if (gelesen is { Art: not Scancode.Fertigungsauftrag })
        {
            return null;
        }
        var teile = (gelesen?.Schluessel ?? code.Trim()).Split('/');
        var nummer = teile[0];
        if (await db.Voll.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } a)
        {
            return null;
        }
        var platz = Fertigungsregeln.Leer(arbeitsplatz);
        ArbeitsgangEintrag? gang;
        string? hinweis = null;
        if (teile.Length == 2)
        {
            gang = a.Folge.FirstOrDefault(g => g.Nummer == teile[1]);
        }
        else
        {
            (gang, hinweis) = RueckmeldungEndpunkte.Naechster(a, platz);
            gang ??= a.Folge.LastOrDefault(g => g.Arbeitsplatz == platz) ?? (a.Folge.Count > 0 ? a.Folge[^1] : null);
        }
        return gang is null ? null : Auftrag(a, gang, a.Status == Fertigungsstatus.Angelegt ? "Der Auftrag ist noch nicht freigegeben." : hinweis, gelesen?.Text ?? nummer, await MitGrundAsync(ct));
    }

    public async Task<IReadOnlyList<Ruestauftrag>> WartendeAsync(string arbeitsplatz, int hoechstens, CancellationToken ct = default)
    {
        var ids = await (from g in db.Arbeitsgaenge.AsNoTracking()
                         where g.Arbeitsplatz == arbeitsplatz && (g.Status == Gangstatus.Offen || g.Status == Gangstatus.Laeuft || g.Status == Gangstatus.Unterbrochen)
                         join a in db.Fertigungsauftraege.AsNoTracking().Where(a => a.Status == Fertigungsstatus.Freigegeben || a.Status == Fertigungsstatus.InArbeit) on g.FertigungsauftragId equals a.Id
                         orderby g.Status != Gangstatus.Laeuft, g.Status == Gangstatus.Offen, a.Endtermin == null, a.Endtermin, a.Nummer, g.Folge
                         select g.Id).Take(hoechstens).ToListAsync(ct);
        var auftraege = await db.Voll.AsNoTracking().Where(a => a.Arbeitsgaenge.Any(g => ids.Contains(g.Id))).ToListAsync(ct);
        var mitGrund = await MitGrundAsync(ct);
        var gaenge = auftraege.SelectMany(a => a.Arbeitsgaenge.Where(g => ids.Contains(g.Id)).Select(g => (g.Id, Auftrag: Auftrag(a, g, null, a.Nummer, mitGrund)))).ToDictionary(x => x.Id, x => x.Auftrag);
        return [.. ids.Where(gaenge.ContainsKey).Select(id => gaenge[id])];
    }

    /// <summary>Ein Haltegrund nennt auch Kunden oder Reklamationen: Wer nur Werkzeuge verwaltet, erfährt, dass der Auftrag steht, aber nicht warum.</summary>
    private Task<bool> MitGrundAsync(CancellationToken ct) => rechte.HatAsync(FertigungBerechtigungen.Sehen, ct);

    private static Ruestauftrag Auftrag(FertigungsauftragEintrag a, ArbeitsgangEintrag g, string? hinweis, string meldecode, bool mitGrund) => new(new(FertigungModule.Kennung, Objektart, Schluessel(a.Nummer, g.Nummer)), $"Fertigungsauftrag {a.Nummer}, Arbeitsgang {g.Nummer} {g.Bezeichnung}",
        a.Nummer, $"{g.Nummer} {g.Bezeichnung}", a.Bezeichnung, a.Artikel, a.ArtikelIndex, g.Arbeitsplatz, Math.Max(0, a.Eingang(g) - g.Mengen.Summe), a.Endtermin, g.Programm, g.Werkzeugliste, g.Werkzeuglistenversion, g.Status == Gangstatus.Laeuft,
        a.Halte.Count == 0 ? null : mitGrund ? $"Der Auftrag ist angehalten: {string.Join("; ", a.Halte.Select(h => h.Grund))}" : "Der Auftrag ist auf Halt.", hinweis, meldecode)
    {
        Beendet = g.Status is Gangstatus.Fertig or Gangstatus.Entfallen || a.Status is Fertigungsstatus.Abgeschlossen or Fertigungsstatus.Abgebrochen,
    };
}
