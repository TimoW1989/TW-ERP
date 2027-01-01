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

    public static IReadOnlyList<AutomatikDefinition> Definitionen { get; } = [Freigabeaufgabe.Definition, Kundenaenderungsaufgabe.Definition, Stoerungsaufgabe.Definition, Sperraufgabe.Definition, Indexaufgabe.Definition, Abgleichaufgabe.Definition, Fehlmengenaufgabe.Definition];

    /// <summary>Aufgaben zu Einstellungen; ein Auftrag stößt sie nicht an.</summary>
    public static IReadOnlyList<AutomatikDefinition> Einstellungen { get; } = [Uebergangsaufgabe.Definition];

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
        // Ohne Bedarf: Die Maschine steht jetzt, also ordnet sich die Aufgabe nach ihrer Frist und nicht nach dem Endtermin.
        // Unterbrochenes gibt es wenig; die jüngste geltende Meldung sagt, ob es eine Störung ist.
        var gaenge = await db.Fertigungsauftraege.AsNoTracking().Zu(schluessel).Where(a => a.Status == Fertigungsstatus.InArbeit)
            .SelectMany(a => a.Arbeitsgaenge.Where(g => g.Status == Gangstatus.Unterbrochen), (a, g) => new { a.Nummer, g.Id, Gang = g.Nummer, g.Bezeichnung, g.Arbeitsplatz }).ToListAsync(ct);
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
            return new Aufgabensoll(g.Nummer, $"stoerung:{r.Id:N}", Fertigungsaufgaben.Kurz($"{gruende.GetValueOrDefault(r.Grund ?? "", "Störung")}: Arbeitsgang {g.Gang} {g.Bezeichnung}{(g.Arbeitsplatz is { } p ? $" an {p}" : "")}. {r.Bemerkung}"));
        })];
    }
}

/// <summary>Automatik „Gesperrtes Material und gesperrte Zeichnungen melden“. Der Halt selbst ist eine feste Sperre und lässt sich nicht abschalten, nur die Aufgabe dazu.</summary>
internal sealed class Sperraufgabe(FertigungDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.sperre.melden", "Gesperrtes Material und gesperrte Zeichnungen melden",
        "Legt der Arbeitsvorbereitung eine Aufgabe an, wenn ein Fertigungsauftrag steht, weil eine eingesetzte Charge oder sein Zeichnungsindex gesperrt ist.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; der Auftrag steht weiter, und in CO05 zeigt ihn der Filter „Halt“.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.sperre.offen", "Gesperrten Auftrag klären", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 4,
        EskalationStunden = 0,
        ErledigtSichSobald = "Charge und Zeichnungsindex wieder frei sind, die Charge getauscht oder der Auftrag umgestellt oder abgebrochen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Halte).Zu(schluessel).Where(a => a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen && a.Halte.Any(h => h.Modul == Sperrabgleich.Modul)).ToListAsync(ct))
            .Select(a => new Aufgabensoll(a.Nummer, "sperre", Fertigungsaufgaben.Kurz($"{string.Join(" ", a.Halte.Where(h => h.Modul == Sperrabgleich.Modul).OrderBy(h => h.Seit).ThenBy(h => h.Schluessel, StringComparer.Ordinal).Select(h => h.Grund))} {Fertigungsaufgaben.Teil(a)}"), Bedarf: a.Endtermin))];
}

/// <summary>Automatik „Neuen Zeichnungsindex vorlegen“.</summary>
internal sealed class Indexaufgabe(FertigungDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.index.melden", "Neuen Zeichnungsindex vorlegen",
        "Legt der Arbeitsvorbereitung je laufendem Fertigungsauftrag eine Aufgabe an, wenn es zu seinem Teil einen neuen Zeichnungsindex gibt. Ob er umgestellt wird, entscheidet ein Mensch.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; am Fertigungsauftrag und in CO05 steht der neue Index weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.index.offen", "Neuen Zeichnungsindex entscheiden", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Aendern, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 4,
        EskalationStunden = 0,
        ErledigtSichSobald = "der Auftrag umgestellt ist oder beim bisherigen Index bleibt",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Zu(schluessel).Where(a => a.NeuerIndex != null && a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen).ToListAsync(ct))
            .Select(a => new Aufgabensoll(a.Nummer, $"index:{a.NeuerIndex}", Fertigungsaufgaben.Kurz($"Index {a.NeuerIndex} ist da. {Fertigungsaufgaben.Teil(a)}"), Bedarf: a.Endtermin))];
}

/// <summary>Automatik „Lücken in der Rückverfolgung melden“: Fertigungslos oder Reststück kam nicht ins Modul Material. Gilt auch für abgeschlossene und abgebrochene Aufträge, denn dort fehlt der Nachweis genauso.</summary>
internal sealed class Abgleichaufgabe(FertigungDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.abgleich.melden", "Lücken in der Rückverfolgung melden",
        "Legt der Arbeitsvorbereitung eine Aufgabe an, wenn sich Fertigungslos oder Reststück eines Auftrags nicht als Charge anlegen oder ändern lässt. Der Abgleich läuft weiter, bis es geht.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; am Fertigungsauftrag steht der Hinweis weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.abgleich.offen", "Rückverfolgung klären", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "Fertigungslos und Reststücke des Auftrags als Chargen angelegt sind",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Zu(schluessel).Where(a => a.AbgleichOffen && a.Abgleichhindernis != null).ToListAsync(ct))
            .Select(a => new Aufgabensoll(a.Nummer, "abgleich", Fertigungsaufgaben.Kurz($"{a.Abgleichhindernis} {Fertigungsaufgaben.Teil(a)}")))];
}

/// <summary>Automatik „Fehlmengen melden“. Nach dem Abschluss steht die Lücke in CO05 unter „Ohne Fertigungsauftrag“.</summary>
internal sealed class Fehlmengenaufgabe(FertigungDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("fertigung.fehlmenge.melden", "Fehlmengen melden",
        "Legt der Arbeitsvorbereitung eine Aufgabe an, wenn ein Arbeitsgang mit weniger guten Stück fertig gemeldet ist, als der Auftrag braucht. Was der Kunde als Unterlieferung annimmt, gilt nicht als Fehlmenge.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; am Fertigungsauftrag steht die Fehlmenge weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.fehlmenge.offen", "Fehlmenge entscheiden", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Aendern, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "die Menge stimmt, nachgefertigt wird oder der Auftrag abgeschlossen oder abgebrochen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Arbeitsgaenge).Zu(schluessel)
                .Where(a => a.Status != Fertigungsstatus.Abgeschlossen && a.Status != Fertigungsstatus.Abgebrochen && a.Arbeitsgaenge.Any(g => g.Status == Gangstatus.Fertig && g.Gut < a.Menge)).ToListAsync(ct))
            .Where(a => a.Fehlmenge > 0).Select(a => new Aufgabensoll(a.Nummer, "fehlmenge", Fertigungsaufgaben.Kurz($"{Text(a)} {Fertigungsaufgaben.Teil(a)}"), Bedarf: a.Endtermin))];

    private static string Text(FertigungsauftragEintrag a)
    {
        var unklar = a.Arbeitsgaenge.Where(g => g.Status != Gangstatus.Entfallen).Sum(g => g.Mengen.Nacharbeit + g.Mengen.Klaerung);
        return $"{a.Fehlmenge} von {a.Menge} Stück fehlen{(unklar > 0 ? $", noch in Nacharbeit oder Klärung: {unklar}" : "")}. Nachfertigen oder den Kunden fragen.";
    }
}

/// <summary>Automatik „An das Ende des Meldens ohne Charge erinnern“. Danach weist das Gerät Stück ohne Charge ab; bis dahin muss an jedem Material ein Aufkleber kleben.</summary>
internal sealed class Uebergangsaufgabe(Fertigungsdienst dienst) : IAufgabenquelle
{
    /// <summary>Objektart und Schlüssel der Aufgabe: Es gibt je Mandant nur eine Einstellung.</summary>
    public const string Objektart = "Einstellung";

    public const string Schluessel = "OCO1";

    /// <summary>Zeit genug, das Material im Lager als Charge anzulegen und zu bekleben.</summary>
    private const int VorlaufTage = 30;

    public static AutomatikDefinition Definition { get; } = new("fertigung.uebergang.melden", "An das Ende des Meldens ohne Charge erinnern",
        $"Legt der Arbeitsvorbereitung {VorlaufTage} Tage vor dem Tag, bis zu dem sich ohne Charge melden lässt (OCO1), eine Aufgabe an.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offene Aufgabe zurück; die Frist gilt weiter und steht in OCO1 und CO05.");

    public static Vorgangstyp Vorgangstyp { get; } = new("fertigung.uebergang.offen", "Material bekleben, bevor die Frist endet", Objektart, FertigungBerechtigungen.EinstellungAendern, Systemrollen.Arbeitsvorbereitung)
    {
        FristAmObjekt = true,
        EskalationStunden = 0,
        ErledigtSichSobald = "die Frist geleert, verlängert oder abgelaufen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        schluessel?.Contains(Schluessel) != false && await dienst.UebergangAsync(ct) is { } bis && bis <= dienst.Heute.AddDays(VorlaufTage)
            ? [new(Schluessel, string.Create(CultureInfo.InvariantCulture, $"frist:{bis:yyyy-MM-dd}"),
                string.Create(CultureInfo.InvariantCulture, $"Nach dem {bis:dd.MM.yyyy} lassen sich keine Stück mehr ohne Charge melden. Bitte vorher chargenpflichtiges Material in MSC1 anlegen und bekleben, sonst die Frist in OCO1 verlängern."), bis)]
            : [];
}
