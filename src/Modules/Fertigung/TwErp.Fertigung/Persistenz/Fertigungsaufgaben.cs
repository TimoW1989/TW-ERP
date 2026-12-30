using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Gemeinsames der Aufgaben zum Fertigungsauftrag. Kein Text nennt Kunde oder Melder: Lesen kann ihn jeder, der den Auftrag sieht.</summary>
internal static class Fertigungsaufgaben
{
    private const int TextMax = 500;

    public static IReadOnlyList<AutomatikDefinition> Definitionen { get; } = [Freigabeaufgabe.Definition, Kundenaenderungsaufgabe.Definition, Stoerungsaufgabe.Definition];

    public static string Teil(FertigungsauftragEintrag a) => $"{a.Bezeichnung}{(a.ArtikelIndex is { } i ? $", Index {i}" : "")}, {a.Menge} Stück.";

    public static string Kurz(string text) => Fertigungsdienst.Kurz(text.Trim(), TextMax);

    public static IQueryable<FertigungsauftragEintrag> Zu(this IQueryable<FertigungsauftragEintrag> abfrage, IReadOnlyCollection<string>? nummern) => nummern is null ? abfrage : abfrage.Where(a => nummern.Contains(a.Nummer));
}

/// <summary>Automatik „Fertigungsaufträge zur Freigabe melden“.</summary>
internal sealed class Freigabeaufgabe(FertigungDbContext db, Fertigungsdienst dienst) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.freigabe.melden", "Fertigungsaufträge zur Freigabe melden",
        "Legt der Arbeitsvorbereitung je angelegtem Fertigungsauftrag eine Aufgabe an und nennt, was vor der Freigabe noch fehlt.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; in CO05 zeigt der Filter „Angelegt“ die Aufträge weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.freigabe.offen", "Fertigungsauftrag freigeben", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Freigeben, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "der Fertigungsauftrag freigegeben oder abgebrochen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var auftraege = await db.Voll.AsNoTracking().Zu(schluessel).Where(a => a.Status == Fertigungsstatus.Angelegt).ToListAsync(ct);
        var pruefung = await dienst.PruefenAsync(auftraege, ct);
        return [.. auftraege.Select(a => new Aufgabensoll(a.Nummer, "freigeben", Fertigungsaufgaben.Kurz($"{Fertigungsaufgaben.Teil(a)} {string.Join(" ", pruefung[a.Id].Select(p => p.Text).OfType<string>())}"), Bedarf: a.Endtermin))];
    }
}

/// <summary>Automatik „Änderungen am Kundenauftrag melden“.</summary>
internal sealed class Kundenaenderungsaufgabe(FertigungDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.kundenaenderung.melden", "Änderungen am Kundenauftrag melden",
        "Legt der Arbeitsvorbereitung eine Aufgabe an, wenn ein Kundenauftrag eine andere Menge oder einen anderen Index verlangt oder storniert ist und sich das nicht von selbst übernehmen lässt. Was in der Halle geschieht, entscheidet ein Mensch.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; am Fertigungsauftrag und in CO05 steht die Änderung weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.kundenaenderung.offen", "Kundenänderung entscheiden", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Aendern, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 4,
        EskalationStunden = 0,
        ErledigtSichSobald = "die Änderung übernommen oder abgelehnt ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Zu(schluessel).Where(a => a.Wunsch != null && a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen).ToListAsync(ct))
            .Select(a => new Aufgabensoll(a.Nummer, "aenderung", Fertigungsaufgaben.Kurz($"{Fertigungsaufgaben.Teil(a)} Der Kunde {Text(a.Offen!)}."), Bedarf: a.Endtermin))];

    private static string Stueck(decimal menge) => menge.ToString("0.###", CultureInfo.GetCultureInfo("de-DE"));

    public static string Text(Kundenwunsch w)
    {
        if (w.Storno)
        {
            return "hat storniert";
        }
        if (w.Menge == 0)
        {
            return w.Bestellt is { } alles ? $"hat {Stueck(alles)} Stück bestellt; hier ist davon nichts mehr nötig" : "braucht davon nichts mehr";
        }
        List<string> teile = [];
        if (w.Menge is { } menge)
        {
            teile.Add(w.Bestellt is { } bestellt && bestellt != menge ? $"{Stueck(bestellt)} Stück, davon hier {menge}," : $"{menge} Stück");
        }
        if (w.Index is { } index)
        {
            teile.Add($"Index {index}");
        }
        else if (w.Artikel is { } artikel)
        {
            teile.Add($"Artikel {artikel}");
        }
        return $"verlangt jetzt {(teile.Count == 0 ? "ein anderes Teil" : string.Join(" und ", teile).TrimEnd(','))}";
    }
}

/// <summary>Automatik „Störungen melden“: Eine gemeldete Störung ist eine Aufgabe des Meisters, bis der Arbeitsgang weiterläuft.</summary>
internal sealed class Stoerungsaufgabe(FertigungDbContext db, Fertigungsdienst dienst) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.stoerung.melden", "Störungen melden",
        "Legt dem Meister eine Aufgabe an, wenn an einem Arbeitsgang eine Störung gemeldet ist.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; am Fertigungsauftrag steht der Arbeitsgang weiter als unterbrochen.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.stoerung.offen", "Störung beheben", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Sehen, Systemrollen.Meister)
    {
        FristStunden = 1,
        EskalationStunden = 0,
        ErledigtSichSobald = "der Arbeitsgang weiterläuft oder fertig ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        // Unterbrochenes gibt es wenig; die jüngste geltende Meldung sagt, ob es eine Störung ist.
        var gaenge = await db.Fertigungsauftraege.AsNoTracking().Zu(schluessel).Where(a => a.Status == Fertigungsstatus.InArbeit)
            .SelectMany(a => a.Arbeitsgaenge.Where(g => g.Status == Gangstatus.Unterbrochen), (a, g) => new { a.Nummer, a.Endtermin, g.Id, Gang = g.Nummer, g.Bezeichnung, g.Arbeitsplatz }).ToListAsync(ct);
        if (gaenge.Count == 0)
        {
            return [];
        }
        var ids = gaenge.ConvertAll(g => g.Id);
        var letzte = (await db.Rueckmeldungen.AsNoTracking().Where(r => ids.Contains(r.ArbeitsgangId) && r.Art != Meldungsart.Storno && r.Art != Meldungsart.Klaerung && !db.Rueckmeldungen.Any(s => s.Storniert == r.Id))
            .Select(r => new { r.ArbeitsgangId, r.Stand, r.Art, r.Id, r.Grund, r.Bemerkung }).ToListAsync(ct)).GroupBy(r => r.ArbeitsgangId).ToDictionary(g => g.Key, g => g.MaxBy(r => r.Stand)!);
        var gruende = (await dienst.GruendeAsync(ct)).ToDictionary(g => g.Schluessel, g => g.Bezeichnung, StringComparer.Ordinal);
        return [.. gaenge.Where(g => letzte.TryGetValue(g.Id, out var r) && r.Art == Meldungsart.Stoerung).Select(g =>
        {
            var r = letzte[g.Id];
            return new Aufgabensoll(g.Nummer, $"stoerung:{r.Id:N}", Fertigungsaufgaben.Kurz($"{gruende.GetValueOrDefault(r.Grund ?? "", "Störung")}: Arbeitsgang {g.Gang} {g.Bezeichnung}{(g.Arbeitsplatz is { } p ? $" an {p}" : "")}. {r.Bemerkung}"), Bedarf: g.Endtermin);
        })];
    }
}
