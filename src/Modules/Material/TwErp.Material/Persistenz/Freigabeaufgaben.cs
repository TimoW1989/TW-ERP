using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Automatik „Offene Freigaben melden“: Aufgabe für die Arbeitsvorbereitung, wenn an einem Artikel nur noch die Freigabe fehlt. Zwei
/// Fälle: ein Vorartikel mit allen Angaben und ein freigegebener Artikel mit neuem Index in Arbeit. Vorartikel, denen noch Werkstoff
/// oder Gewicht fehlt, meldet sie nicht: die meisten Anfragen werden kein Auftrag, und die Arbeitsliste (MM05) zeigt sie ohnehin.
/// Verlangt schon die Aufgabe zu einem Auftrag die Freigabe (<see cref="IFreigabeuebernahme"/>), entsteht keine zweite.
/// </summary>
internal sealed class Freigabeaufgaben(MaterialDbContext db, TimeProvider zeit, IEnumerable<IFreigabeuebernahme> uebernahmen) : IAufgabenquelle
{
    public const string Objektart = "Artikel";

    public static AutomatikDefinition Definition { get; } = new("material.freigabe.melden", "Offene Freigaben melden",
        "Legt der Arbeitsvorbereitung eine Aufgabe an, sobald einem Vorartikel nur noch die Freigabe fehlt oder ein freigegebener Artikel einen neuen Index in Arbeit hat. Wartet schon ein Auftrag darauf, steht die Freigabe in dessen Aufgabe. Mit der Freigabe erledigt sich die Aufgabe selbst.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; am Artikel ändert die Automatik nie etwas.");

    public static Vorgangstyp Vorgangstyp { get; } = new("material.freigabe.offen", "Artikel freigeben", Objektart, MaterialBerechtigungen.ArtikelSehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 16,
        EskalationStunden = 16,
        ErledigtSichSobald = "Artikel und Index freigegeben sind",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var artikel = db.Artikel.AsNoTracking().Where(a => !a.Gesperrt);
        if (schluessel is not null)
        {
            artikel = artikel.Where(a => schluessel.Contains(a.Nummer));
        }
        var soll = new List<Aufgabensoll>();

        // Wer zum Archivieren vorgeschlagen ist, wartet auf keine Freigabe mehr. Ohne Umrechnung gibt es kein Stückgewicht: gar nicht erst laden.
        var monate = await db.Einstellungen.AsNoTracking().Select(e => (int?)e.ArchivfristMonate).FirstOrDefaultAsync(ct) ?? Vorartikelregeln.ArchivfristMonate;
        var grenze = Vorartikelregeln.Archivgrenze(zeit.GetUtcNow(), monate);
        var vorartikel = await artikel
            .Where(a => a.Status == nameof(Artikelstatus.Vorartikel) && a.Einheiten.Any() && (a.GeaendertAm >= grenze || a.AngefragtAm >= grenze))
            .Include(a => a.Einheiten).Include(a => a.Indizes).AsSplitQuery().ToListAsync(ct);
        var werkstoffe = vorartikel.Count == 0 ? [] : await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        foreach (var a in vorartikel)
        {
            var fehlt = VorartikelEndpunkte.Fehlend(a, a.WerkstoffId is { } id ? werkstoffe.GetValueOrDefault(id) : null);
            var offen = a.Indizes.Where(i => i.Status == Indexstatus.InArbeit && !Zeichnungsindex.IstOffen(i.Index)).OrderByDescending(i => i.ErstelltAm).ThenByDescending(i => i.Index, StringComparer.Ordinal).FirstOrDefault();
            if (fehlt.Count == 0)
            {
                soll.Add(new(a.Nummer, "freigabe", "Alle Angaben sind da und der Index ist frei. Der Vorartikel wartet auf die Freigabe zum Auftrag."));
            }
            else if (offen is not null && fehlt.Keys.All(k => k == "index"))
            {
                soll.Add(new(a.Nummer, "freigabe", $"Alle Angaben sind da. Es fehlt die Freigabe von Index {offen.Index} und Vorartikel."));
            }
        }

        var indizes = await artikel.Where(a => a.Status == nameof(Artikelstatus.Freigegeben))
            .SelectMany(a => a.Indizes.Where(i => i.Status == Indexstatus.InArbeit && i.Index != Zeichnungsindex.Offen), (a, i) => new { a.Nummer, a.Zeichnungsindex, i.Index }).ToListAsync(ct);
        soll.AddRange(indizes.Select(i => new Aufgabensoll(i.Nummer, $"index:{i.Index}",
            $"Index {i.Index} ist in Arbeit.{(i.Zeichnungsindex is { } aktuell ? $" Bis zur Freigabe gilt Index {aktuell}." : "")}")));
        if (soll.Count == 0)
        {
            return soll;
        }
        List<Uebernommenefreigabe> uebernommen = [];
        foreach (var u in uebernahmen)
        {
            uebernommen.AddRange(await u.UebernommenAsync(ct));
        }
        // Der Vorartikel wird als Ganzes freigegeben; bei einem neuen Index zählt nur der bestellte.
        return [.. soll.Where(s => !uebernommen.Exists(u => u.Artikel == s.Schluessel && (s.Anlass == "freigabe" || string.Equals(s.Anlass, $"index:{u.Index}", StringComparison.OrdinalIgnoreCase))))];
    }
}

/// <summary>Artikel für Aufgaben und Verweise anderer Module; geöffnet wird die Seite, auf der dieser Benutzer weiterarbeiten kann.</summary>
internal sealed class Objektaufloeser(MaterialDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => MaterialModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != Freigabeaufgaben.Objektart || !await rechte.HatAsync(MaterialBerechtigungen.ArtikelSehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        var freigeben = await rechte.HatAsync(MaterialBerechtigungen.ArtikelFreigeben, ct);
        var aendern = await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct);
        var artikel = await db.Artikel.AsNoTracking().Where(a => schluessel.Contains(a.Nummer)).Select(a => new { a.Nummer, a.Bezeichnung, a.Status }).ToListAsync(ct);
        return artikel.ToDictionary(a => a.Nummer, a => new Objektanzeige($"{a.Nummer} {a.Bezeichnung}",
            $"{(freigeben && a.Status == nameof(Artikelstatus.Vorartikel) ? "MM05" : aendern ? "MM02" : "MM03")} {a.Nummer}"));
    }
}
