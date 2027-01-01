using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Gemeinsames der Aufgaben; kein Text nennt Kunden, Lieferanten oder Kosten, denn er ist für alle sichtbar, die den Befund sehen.</summary>
internal static class Qualitaetsaufgaben
{
    private const int TextMax = 500;

    public static IReadOnlyList<string> JeBefund { get; } = [Entscheidaufgabe.Definition.Kennung, Freigabeaufgabe.Definition.Kennung];

    public static IReadOnlyList<string> JeReklamation { get; } = [Reklamationsaufgabe.Definition.Kennung, Massnahmenaufgabe.Definition.Kennung, Wirksamkeitsaufgabe.Definition.Kennung];

    public static IReadOnlyList<AutomatikDefinition> Definitionen { get; } = [Entscheidaufgabe.Definition, Freigabeaufgabe.Definition, Reklamationsaufgabe.Definition, Massnahmenaufgabe.Definition, Wirksamkeitsaufgabe.Definition];

    public static string Kurz(string text) => Qualitaetsregeln.Kurz(text.ReplaceLineEndings(" "), TextMax);

    public static string Tag(DateOnly tag) => tag.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>Automatik „Befunde zum Entscheiden melden“: Stück in Klärung und Meldungen vom Störknopf.</summary>
internal sealed class Entscheidaufgabe(QualitaetDbContext db, Katalogdienst katalog) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("qualitaet.befund.melden", "Befunde zum Entscheiden melden",
        "Legt dem Meister eine Aufgabe an, wenn Teile in Klärung liegen oder jemand an der Maschine ein schlechtes Teil meldet.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; die Teile bleiben in Klärung, und QM05 zeigt die Befunde weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("qualitaet.befund.entscheiden", "Befund entscheiden", BefundEintrag.Objektart, QualitaetBerechtigungen.Sehen, Systemrollen.Meister)
    {
        FristStunden = 8,
        EskalationStunden = 8,
        ErledigtSichSobald = "über alle Stück entschieden ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        // Was der Kunde beanstandet oder ein Lieferant geschickt hat, führt die Aufgabe zur Reklamation.
        var offen = await db.Befunde.AsNoTracking().Include(b => b.Entscheide).Where(b => (schluessel == null || schluessel.Contains(b.Nummer)) && b.Status == Befundstatus.Offen && b.Herkunft != Befundherkunft.Kunde && b.Herkunft != Befundherkunft.Wareneingang).ToListAsync(ct);
        var texte = offen.Count > 0 ? await katalog.TexteAsync(ct) : new Dictionary<string, string>();
        return [.. offen.Select(b => new Aufgabensoll(b.Nummer, "entscheid", Qualitaetsaufgaben.Kurz(Text(b, texte.GetValueOrDefault(b.Fehlerart, b.Fehlerart)))))];
    }

    private static string Text(BefundEintrag b, string fehler)
    {
        var wo = b.Fertigungsauftrag is { } auftrag ? $" an Fertigungsauftrag {auftrag}{(b.Arbeitsgangnummer is { } gang ? $", Arbeitsgang {gang}" : "")}" : b.Artikel is { } artikel ? $" an Artikel {artikel}" : "";
        var menge = b.OffeneMenge > 0 ? $"{Befunddienst.Zahl(b.OffeneMenge)} Stück. " : "";
        return $"{fehler}{wo}. {menge}Entscheiden: in Ordnung, Nacharbeit, Ausschuss oder Sonderfreigabe.";
    }
}

/// <summary>Automatik „Anträge auf Sonderfreigabe melden“. Jeder Antrag ist ein eigener Anlass.</summary>
internal sealed class Freigabeaufgabe(QualitaetDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("qualitaet.sonderfreigabe.melden", "Anträge auf Sonderfreigabe melden",
        "Legt der Qualität eine Aufgabe an, wenn jemand Teile trotz Abweichung weiterverwenden will.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; die Teile bleiben in Klärung, und QM05 zeigt die Anträge unter „Freigabe beantragt“.");

    public static Vorgangstyp Vorgangstyp { get; } = new("qualitaet.sonderfreigabe.pruefen", "Sonderfreigabe prüfen", BefundEintrag.Objektart, QualitaetBerechtigungen.Sehen, Systemrollen.Qualitaet)
    {
        FristStunden = 8,
        EskalationStunden = 8,
        ErledigtSichSobald = "sie erteilt oder abgelehnt ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Entscheide.AsNoTracking().Where(e => e.Stand == Entscheidstand.Beantragt).Join(db.Befunde.Where(b => schluessel == null || schluessel.Contains(b.Nummer)), e => e.BefundId, b => b.Id, (e, b) => new { b.Nummer, e.Id, e.Menge, e.Auflage }).ToListAsync(ct))
            .Select(e => new Aufgabensoll(e.Nummer, $"antrag:{e.Id:N}", Qualitaetsaufgaben.Kurz($"{(e.Menge is { } menge ? $"{Befunddienst.Zahl(menge)} Stück: " : "")}{e.Auflage}")))];
}

/// <summary>Automatik „An Reklamationen erinnern“; fällig, wenn die andere Seite eine Antwort erwartet. Eine neue Frist ist ein neuer Anlass.</summary>
internal sealed class Reklamationsaufgabe(QualitaetDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("qualitaet.reklamation.erinnern", "An Reklamationen erinnern",
        "Legt der Qualität zu jeder offenen Reklamation eine Aufgabe an, fällig zur Antwortfrist.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; QM05 zeigt die Fristen weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("qualitaet.reklamation.bearbeiten", "Reklamation bearbeiten", ReklamationEintrag.Objektart, QualitaetBerechtigungen.Sehen, Systemrollen.Qualitaet)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "die Reklamation abgeschlossen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Reklamationen.AsNoTracking().Where(r => (schluessel == null || schluessel.Contains(r.Nummer)) && r.Status == Reklamationsstatus.Offen).Select(r => new { r.Nummer, r.Richtung, r.Frist }).ToListAsync(ct))
            .Select(r => new Aufgabensoll(r.Nummer, $"frist:{Qualitaetsaufgaben.Tag(r.Frist)}", $"Reklamation {Qualitaetsregeln.Text(r.Richtung)}: Ursache und Maßnahmen klären, 8D-Bericht ausgeben, abschließen.", r.Frist))];
}

/// <summary>Automatik „Maßnahmen zuteilen“: Jede offene Maßnahme liegt bei der verantwortlichen Person.</summary>
internal sealed class Massnahmenaufgabe(QualitaetDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("qualitaet.massnahme.zuteilen", "Maßnahmen zuteilen",
        "Legt der verantwortlichen Person zu jeder offenen Maßnahme eine Aufgabe an, fällig zur Frist.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; QM05 zeigt die Maßnahmen weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("qualitaet.massnahme.erledigen", "Maßnahme erledigen", ReklamationEintrag.Objektart, QualitaetBerechtigungen.Sehen, Systemrollen.Qualitaet)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "sie als erledigt gemeldet ist oder entfällt",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Massnahmen.AsNoTracking().Where(m => m.ErledigtAm == null && !m.Entfallen && m.Reklamation!.Status == Reklamationsstatus.Offen && (schluessel == null || schluessel.Contains(m.Reklamation.Nummer)))
            .Select(m => new { m.Reklamation!.Nummer, m.Nr, m.Text, m.Frist, m.PersonId }).ToListAsync(ct))
            // Wechselt die Person, ist es für die neue eine neue Aufgabe.
            .Select(m => new Aufgabensoll(m.Nummer, $"massnahme:{m.Nr}:{Qualitaetsaufgaben.Tag(m.Frist)}:{m.PersonId:N}", Qualitaetsaufgaben.Kurz($"Maßnahme {m.Nr}: {m.Text}"), m.Frist, m.PersonId))];
}

/// <summary>Automatik „An die Wirksamkeitsprüfung erinnern“.</summary>
internal sealed class Wirksamkeitsaufgabe(QualitaetDbContext db, Befunddienst dienst) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("qualitaet.wirksamkeit.erinnern", "An die Wirksamkeitsprüfung erinnern",
        "Legt der Qualität eine Aufgabe an, wenn eine erledigte Maßnahme lange genug gelaufen ist, um ihre Wirkung zu beurteilen.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; QM05 zeigt die Maßnahmen weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("qualitaet.massnahme.pruefen", "Wirksamkeit prüfen", ReklamationEintrag.Objektart, QualitaetBerechtigungen.Sehen, Systemrollen.Qualitaet)
    {
        FristStunden = 24,
        EskalationStunden = 16,
        ErledigtSichSobald = "das Ergebnis eingetragen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var heute = dienst.Heute;
        return [.. (await db.Massnahmen.AsNoTracking().Where(m => m.ErledigtAm != null && m.PruefenAm <= heute && m.Wirksam == null && !m.Entfallen && m.Reklamation!.Status == Reklamationsstatus.Offen && (schluessel == null || schluessel.Contains(m.Reklamation.Nummer)))
            .Select(m => new { m.Reklamation!.Nummer, m.Nr, m.Text }).ToListAsync(ct)).Select(m => new Aufgabensoll(m.Nummer, $"wirksam:{m.Nr}", Qualitaetsaufgaben.Kurz($"Hat Maßnahme {m.Nr} gewirkt? {m.Text}")))];
    }
}

/// <summary>Was sich am Befund fragen lässt.</summary>
internal static class Qualitaetsfragen
{
    public static Vorgangstyp Kunde { get; } = new("qualitaet.befund.kundefragen", "Nimmt der Kunde das ab?", BefundEintrag.Objektart, QualitaetBerechtigungen.Sehen, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "geantwortet ist",
        Rueckfrage = new() { Optionen = [new("ja", "Ja"), new("auflage", "Ja, mit Auflage") { BrauchtText = true }, new("nein", "Nein")] },
    };
}

/// <summary>An einem entschiedenen Befund ist nichts mehr zu fragen.</summary>
internal sealed class QualitaetRueckfragen(QualitaetDbContext db) : IRueckfragenobjekt
{
    public string Modul => QualitaetModule.Kennung;

    public async Task<IReadOnlyDictionary<string, string>> AbgeschlosseneAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        switch (objektart)
        {
            case BefundEintrag.Objektart:
                var befunde = await db.Befunde.AsNoTracking().Where(b => schluessel.Contains(b.Nummer)).ToDictionaryAsync(b => b.Nummer, b => b.Status, ct);
                return schluessel.Distinct().Where(s => !befunde.TryGetValue(s, out var status) || status is Befundstatus.Entschieden or Befundstatus.Zurueckgenommen)
                    .ToDictionary(s => s, s => !befunde.TryGetValue(s, out var status) ? "Den Befund gibt es nicht mehr." : status == Befundstatus.Entschieden ? "Der Befund ist entschieden." : "Die Meldung zum Befund ist zurückgenommen.");
            case ReklamationEintrag.Objektart:
                var reklamationen = await db.Reklamationen.AsNoTracking().Where(r => schluessel.Contains(r.Nummer)).ToDictionaryAsync(r => r.Nummer, r => r.Status, ct);
                return schluessel.Distinct().Where(s => !reklamationen.TryGetValue(s, out var status) || status == Reklamationsstatus.Abgeschlossen)
                    .ToDictionary(s => s, s => reklamationen.ContainsKey(s) ? "Die Reklamation ist abgeschlossen." : "Die Reklamation gibt es nicht mehr.");
            default:
                return new Dictionary<string, string>();
        }
    }
}
