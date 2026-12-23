using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>
/// Gemeinsames der Aufgaben zu Anfragen: je Mappe und Anlass höchstens eine offene Aufgabe, gleich wie viele Positionen betroffen sind. Der Text nennt
/// die Positionen und zieht mit, statt neue Aufgaben anzulegen.
/// </summary>
internal abstract class Anfrageaufgabe(KalkulationDbContext db) : IAufgabenquelle
{
    public const string Objektart = AnfrageDokumente.Art;

    protected const string Ruecknahme = "Ausschalten zieht die offenen Aufgaben zurück; an der Anfrage ändert die Automatik nie etwas.";

    protected KalkulationDbContext Db => db;

    public abstract string Automatik { get; }

    public abstract string Typ { get; }

    public static IReadOnlyList<AutomatikDefinition> Definitionen { get; } = [Rueckfrageaufgabe.Definition, Antwortaufgabe.Definition, Fristaufgabe.Definition, Fertigaufgabe.Definition, Nachkalkulationsaufgabe.Definition, Fassungsaufgabe.Definition];

    public static IReadOnlyList<Vorgangstyp> Typen { get; } = [Rueckfrageaufgabe.Vorgangstyp, Antwortaufgabe.Vorgangstyp, Fristaufgabe.Vorgangstyp, Fertigaufgabe.Vorgangstyp, Nachkalkulationsaufgabe.Vorgangstyp, Fassungsaufgabe.Vorgangstyp];

    public abstract Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default);

    /// <summary>Offene Anfragen, auf Wunsch nur die genannten.</summary>
    protected IQueryable<AnfrageEintrag> Offene(IReadOnlyCollection<string>? schluessel)
    {
        var offene = db.Anfragen.AsNoTracking().Where(a => a.Status == Anfragestatus.Offen);
        if (schluessel is null)
        {
            return offene;
        }
        var nummern = Kalkulationsaufgaben.Nummern(schluessel);
        return offene.Where(a => nummern.Contains(a.Nummer));
    }

    protected static string Kurz(string text) => text.Length <= 500 ? text : text[..499] + "…";

    protected static string Nr(int nummer) => nummer.ToString(CultureInfo.InvariantCulture);

    /// <summary>„Pos. 3, 7 und 4 weitere“.</summary>
    protected static string Liste(IReadOnlyCollection<int> positionen) =>
        $"Pos. {string.Join(", ", positionen.Order().Take(8))}{(positionen.Count > 8 ? $" und {positionen.Count - 8} weitere" : "")}";
}

/// <summary>Rückfragen an den Vertrieb: Aufgabe für den zuständigen Vertrieb, bis alle beantwortet sind; die Antworten stehen im Verlauf.</summary>
internal sealed class Rueckfrageaufgabe(KalkulationDbContext db) : Anfrageaufgabe(db)
{
    public override string Automatik => Definition.Kennung;

    public override string Typ => Vorgangstyp.Kennung;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.anfrage.rueckfrage", "Rückfragen zu Anfragen melden",
        "Legt dem Vertrieb eine Aufgabe je Anfrage an, solange zu einer Position eine Rückfrage offen ist, z. B. ein fehlender Index.", Automatikstufe.Selbsttaetig, Ruecknahme);

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.anfrage.rueckfrage", "Rückfrage beantworten", Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 16,
        ErledigtSichSobald = "alle Rückfragen der Anfrage beantwortet sind",
    };

    public override async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var fragen = await Offene(schluessel).Join(Db.Anfragepositionen.Where(p => p.RueckfrageOffen && p.Stand != Positionsstand.NichtMachbar), a => a.Id, p => p.AnfrageId,
            (a, p) => new { a.Nummer, a.Kunde, a.VertriebId, p.Position, p.Rueckfragegrund, p.Rueckfrage, p.RueckfrageAm }).ToListAsync(ct);
        return [.. fragen.GroupBy(f => (f.Nummer, f.Kunde, f.VertriebId)).Select(g =>
        {
            // Der Anlass ist die älteste offene Frage: Weitere ändern nur den Text, und nach dem Beantworten aller beginnt die nächste neu.
            var erste = g.Min(f => f.RueckfrageAm) ?? default;
            var texte = g.OrderBy(f => f.Position).GroupBy(f => Positionsregeln.Grundtext(Positionsregeln.Rueckfragegruende, f.Rueckfragegrund, f.Rueckfrage)).Select(t => $"{Liste([.. t.Select(f => f.Position)])}: {t.Key}");
            return new Aufgabensoll(Nr(g.Key.Nummer), $"rueckfrage:{erste.UtcDateTime:yyyyMMddHHmmss}", Kurz($"{g.Key.Kunde}: {string.Join("; ", texte)}"), null, g.Key.VertriebId);
        })];
    }
}

/// <summary>Antworten des Vertriebs: Wer kalkuliert, muss nicht nachsehen, ob schon etwas da ist.</summary>
internal sealed class Antwortaufgabe(KalkulationDbContext db) : Anfrageaufgabe(db)
{
    public override string Automatik => Definition.Kennung;

    public override string Typ => Vorgangstyp.Kennung;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.anfrage.antwort", "Antworten auf Rückfragen melden",
        "Meldet der Kalkulation je Anfrage, dass Rückfragen beantwortet sind und die Positionen weiterbearbeitet werden können.", Automatikstufe.Selbsttaetig, Ruecknahme);

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.anfrage.antwort", "Position weiterkalkulieren", Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Kalkulator)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "die beantworteten Positionen weiterbearbeitet oder zur Kenntnis genommen sind",
    };

    public override async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var antworten = await Offene(schluessel).Join(Db.Anfragepositionen.Where(p => p.AntwortNeu && !p.RueckfrageOffen), a => a.Id, p => p.AnfrageId,
            (a, p) => new { a.Nummer, a.Kunde, Person = p.BearbeiterId ?? p.RueckfrageVonId ?? a.KalkulatorId, p.Position, p.AntwortAm }).ToListAsync(ct);
        return [.. antworten.GroupBy(f => (f.Nummer, f.Kunde)).Select(g => new Aufgabensoll(Nr(g.Key.Nummer), $"antwort:{(g.Min(f => f.AntwortAm) ?? default).UtcDateTime:yyyyMMddHHmmss}",
            $"{g.Key.Kunde}: Die Antwort liegt vor zu {Liste([.. g.Select(f => f.Position)])}.", null, g.Select(f => f.Person).Distinct().Count() == 1 ? g.First().Person : null))];
    }
}

/// <summary>Angebotsfrist naht und noch ist nicht alles entschieden: Aufgabe für die Kalkulation.</summary>
internal sealed class Fristaufgabe(KalkulationDbContext db, TimeProvider zeit, IServiceProvider dienste) : Anfrageaufgabe(db)
{
    public override string Automatik => Definition.Kennung;

    public override string Typ => Vorgangstyp.Kennung;

    /// <summary>So viele Arbeitstage vor der Frist (Annahme).</summary>
    public const int VorlaufTage = 2;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.anfrage.frist", "Nahende Angebotsfrist melden",
        $"Legt der Kalkulation {VorlaufTage} Arbeitstage vor der Angebotsfrist eine Aufgabe je Anfrage an, wenn noch Positionen offen sind.", Automatikstufe.Selbsttaetig, Ruecknahme);

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.anfrage.frist", "Anfrage zur Frist fertig kalkulieren", Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Kalkulator)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "alle Positionen freigegeben oder nicht machbar sind oder die Frist verschoben ist",
    };

    public override async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var heute = DateOnly.FromDateTime(zeit.GetLocalNow().DateTime);
        var bis = dienste.GetService(typeof(IBetriebskalender)) is IBetriebskalender kalender ? await kalender.ArbeitstagAsync(heute, VorlaufTage, ct) : heute.AddDays(VorlaufTage);
        var faellig = await Offene(schluessel).Where(a => a.Angebotsfrist != null && a.Angebotsfrist <= bis).Select(a => new
        {
            a.Nummer,
            a.Kunde,
            Frist = a.Angebotsfrist!.Value,
            a.KalkulatorId,
            Offen = Db.Anfragepositionen.Where(p => p.AnfrageId == a.Id && p.Stand != Positionsstand.Freigegeben && p.Stand != Positionsstand.NichtMachbar).Select(p => p.Position).ToList(),
        }).ToListAsync(ct);
        return [.. faellig.Where(a => a.Offen.Count > 0).Select(a => new Aufgabensoll(Nr(a.Nummer), $"frist:{a.Frist:yyyy-MM-dd}",
            $"{a.Kunde}: Angebot bis {a.Frist:dd.MM.yyyy}, noch nicht freigegeben: {Liste(a.Offen)}.", a.Frist, a.KalkulatorId))];
    }
}

/// <summary>Alles entschieden: Der Vertrieb kann anbieten.</summary>
internal sealed class Fertigaufgabe(KalkulationDbContext db) : Anfrageaufgabe(db)
{
    public override string Automatik => Definition.Kennung;

    public override string Typ => Vorgangstyp.Kennung;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.anfrage.fertig", "Fertig kalkulierte Anfrage melden",
        "Legt dem Vertrieb eine Aufgabe an, sobald jede Position freigegeben oder als nicht machbar begründet ist. Einzelne Freigaben aus einer Anfrage meldet das System dann nicht zusätzlich.", Automatikstufe.Selbsttaetig, Ruecknahme);

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.anfrage.fertig", "Anfrage anbieten", Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Vertrieb)
    {
        FristStunden = 16,
        EskalationStunden = 16,
        ErledigtSichSobald = "die Anfrage als angeboten, verloren oder abgelehnt abgeschlossen ist",
    };

    public override async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var fertig = await Offene(schluessel)
            .Where(a => Db.Anfragepositionen.Any(p => p.AnfrageId == a.Id) && !Db.Anfragepositionen.Any(p => p.AnfrageId == a.Id && p.Stand != Positionsstand.Freigegeben && p.Stand != Positionsstand.NichtMachbar))
            .Select(a => new
            {
                a.Nummer,
                a.Kunde,
                a.Angebotsfrist,
                a.VertriebId,
                Gesamt = Db.Anfragepositionen.Count(p => p.AnfrageId == a.Id),
                Ohne = Db.Anfragepositionen.Count(p => p.AnfrageId == a.Id && p.Stand == Positionsstand.NichtMachbar),
            }).ToListAsync(ct);
        return [.. fertig.Select(a => new Aufgabensoll(Nr(a.Nummer), "fertig",
            $"{a.Kunde}: {a.Gesamt - a.Ohne} von {a.Gesamt} Positionen sind freigegeben{(a.Ohne > 0 ? $", {a.Ohne} nicht machbar" : "")}. Die Staffelübersicht ist bereit.", a.Angebotsfrist, a.VertriebId))];
    }
}

/// <summary>
/// Der Vertrieb lässt nachkalkulieren: Aufgabe für den Kalkulator, bis die neue Fassung frei ist. Betrifft sie eine Position, führt sie gleich dorthin, sonst zur Anfrage.
/// </summary>
internal sealed class Nachkalkulationsaufgabe(KalkulationDbContext db) : Anfrageaufgabe(db)
{
    public override string Automatik => Definition.Kennung;

    public override string Typ => Vorgangstyp.Kennung;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.anfrage.nachkalkulation", "Nachkalkulation melden",
        "Legt dem Kalkulator eine Aufgabe je Anfrage an, wenn der Vertrieb nach geänderten Mengen oder Angaben nachkalkulieren lässt.", Automatikstufe.Selbsttaetig, Ruecknahme);

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.anfrage.nachkalkulation", "Nachkalkulieren", Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Kalkulator)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "die neue Fassung freigegeben oder die Nachkalkulation zurückgenommen ist",
    };

    public override async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var offen = await Db.Anfragepositionen.AsNoTracking().Where(p => (p.Nachkalkulation == Nachkalkulationsstand.Angefragt || p.Nachkalkulation == Nachkalkulationsstand.Begonnen) && p.NachkalkulationVonId != null
            && p.Stand != Positionsstand.NichtMachbar).Join(Db.Anfragen.AsNoTracking().Where(a => a.Status == Anfragestatus.Offen), p => p.AnfrageId, a => a.Id, (p, a) => new { Position = p, Kopf = a }).ToListAsync(ct);
        return [.. offen.GroupBy(x => x.Kopf.Nummer).Select(g =>
        {
            var positionen = g.OrderBy(x => x.Position.Position).ToList();
            var kopf = positionen[0].Kopf;
            var texte = positionen.Take(8).Select(x => $"Pos. {x.Position.Position}: {string.Join(", ", Nachkalkulationen.Aenderungen(x.Position, x.Kopf, null).Select(a => a.Text))}");
            var person = positionen.Select(x => x.Position.BearbeiterId).Distinct().ToList();
            return new Aufgabensoll(positionen.Count == 1 ? positionen[0].Position.Kennung : Nr(kopf.Nummer), $"nachkalkulation:{positionen.Min(x => x.Position.NachkalkulationAm)?.UtcDateTime:yyyyMMddHHmmss}",
                Kurz($"{kopf.Kunde}: {string.Join("; ", texte)}{(positionen.Count > 8 ? $" und {positionen.Count - 8} weitere" : "")}"), positionen.Min(x => x.Position.NachkalkulationBis), person.Count == 1 ? person[0] : null);
        }).Where(s => schluessel is null || schluessel.Contains(s.Schluessel))];
    }
}

/// <summary>Die neue Fassung ist frei: Wer sie verlangt hat, erfährt es, ohne nachzusehen.</summary>
internal sealed class Fassungsaufgabe(KalkulationDbContext db, TimeProvider zeit) : Anfrageaufgabe(db)
{
    public override string Automatik => Definition.Kennung;

    public override string Typ => Vorgangstyp.Kennung;

    public static AutomatikDefinition Definition { get; } = new("kalkulation.anfrage.fassung", "Neue Fassung einer Kalkulation melden",
        $"Legt dem Vertrieb eine Aufgabe je Anfrage an, sobald eine Position nach geänderten Angaben neu kalkuliert und freigegeben ist. Nach {Kalkulationsaufgaben.MeldeTage} Tagen ohne Reaktion verschwindet sie.", Automatikstufe.Selbsttaetig, Ruecknahme);

    public static Vorgangstyp Vorgangstyp { get; } = new("kalkulation.anfrage.fassung", "Neue Preise anbieten", Objektart, KalkulationBerechtigungen.AnfrageSehen, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
    };

    public override async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var seit = zeit.GetUtcNow().AddDays(-Kalkulationsaufgaben.MeldeTage);
        var frei = await Offene(schluessel).Join(Db.Anfragepositionen.Where(p => p.Nachkalkulation == Nachkalkulationsstand.Freigegeben && p.Stand == Positionsstand.Freigegeben && p.NachkalkulationAm >= seit), a => a.Id, p => p.AnfrageId,
            (a, p) => new { a.Nummer, a.Kunde, p.Position, p.NachkalkulationAm, p.Kalkulation, p.NachkalkulationVersion, Person = p.NachkalkulationVonId ?? a.VertriebId }).ToListAsync(ct);
        return [.. frei.GroupBy(f => (f.Nummer, f.Kunde)).Select(g => new Aufgabensoll(Nr(g.Key.Nummer), $"fassung:{g.Max(f => f.NachkalkulationAm)?.UtcDateTime:yyyyMMddHHmmss}",
            Kurz($"{g.Key.Kunde}: Neu kalkuliert und freigegeben: {string.Join(", ", g.OrderBy(f => f.Position).Take(8).Select(f => $"Pos. {f.Position} (Kalkulation {f.Kalkulation}/{f.NachkalkulationVersion})"))}{(g.Count() > 8 ? $" und {g.Count() - 8} weitere" : "")}."),
            null, g.Select(f => f.Person).Distinct().Count() == 1 ? g.First().Person : null))];
    }
}

/// <summary>Kreis <c>kalkulation.anfrage</c>.</summary>
internal sealed class AnfrageNummernbestand(KalkulationDbContext db) : INummernkreisBestand
{
    public const string Kreis = "kalkulation.anfrage";

    public static NummernkreisDefinition Definition { get; } = new(Kreis, "Anfragen", "{N}", 1_000_001, 9_999_999);

    public IReadOnlyList<string> Kreise { get; } = [Kreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default) =>
        await db.Anfragen.AsNoTracking().MaxAsync(a => (int?)a.Nummer, ct) ?? 0;
}

/// <summary>Dokumente an der Anfrage selbst (Anschreiben, E-Mail), Schlüssel = Anfragenummer. Zeichnungen hängen am Artikelindex.</summary>
internal sealed class AnfrageDokumente(KalkulationDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public const string Art = "Anfrage";

    public string Modul => KalkulationModule.Kennung;

    public string Objektart => Art;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default) =>
        int.TryParse(schluessel, NumberStyles.None, CultureInfo.InvariantCulture, out var nummer) && await db.Anfragen.AnyAsync(a => a.Nummer == nummer, ct)
            ? new(AnfrageAntworten.Nr(nummer), $"Anfrage {nummer}", await rechte.HatAsync(KalkulationBerechtigungen.AnfrageSehen, ct), await rechte.HatAsync(KalkulationBerechtigungen.AnfrageAendern, ct))
            : null;
}
