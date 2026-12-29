using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Gemeinsames der Aufgaben; kein Text nennt Kosten.</summary>
internal static class Pruefmittelaufgaben
{
    private const int TextMax = 500;

    public static IReadOnlyList<AutomatikDefinition> Definitionen { get; } = [Fristaufgabe.Definition, Meldungsaufgabe.Definition, Bewertungsaufgabe.Definition];

    public static string Kurz(string text) => text.Length <= TextMax ? text : text[..(TextMax - 1)] + "…";

    public static IQueryable<PruefmittelEintrag> Zu(this IQueryable<PruefmittelEintrag> abfrage, IReadOnlyCollection<string>? nummern) => nummern is null ? abfrage : abfrage.Where(p => nummern.Contains(p.Nummer));
}

/// <summary>Automatik „An Kalibrierungen erinnern“. Jede Frist ist ein eigener Anlass; mit dem Abschluss erledigt sich die Aufgabe.</summary>
internal sealed class Fristaufgabe(PruefmittelDbContext db, Pruefmitteldienst dienst) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("pruefmittel.frist.erinnern", "An Kalibrierungen erinnern",
        "Legt eine Aufgabe an, wenn ein Prüfmittel bald zur Kalibrierung muss oder schon überfällig ist. Wie viele Tage vorher, steht in OPM1.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; PM05 zeigt die Fristen weiter, und überfällige Prüfmittel bleiben gesperrt.");

    /// <summary>Bleibt bei der Rolle, die bisher an die Prüfung der Messmittel erinnert worden ist.</summary>
    public static Vorgangstyp Vorgangstyp { get; } = new("pruefmittel.kalibrierung.faellig", "Kalibrierung veranlassen", PruefmittelEintrag.Objektart, PruefmittelBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "die Kalibrierung abgeschlossen oder das Prüfmittel ausgemustert ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var bis = dienst.Heute.AddDays((await dienst.EinstellungAsync(ct)).VorlaufTage);
        var faellig = await db.Pruefmittel.AsNoTracking().Zu(schluessel).Where(p => p.FaelligAm <= bis && p.Status != Pruefmittelstatus.Ausgemustert && p.Status != Pruefmittelstatus.Verloren)
            .Select(p => new { p.Nummer, p.Weg, p.Labor, Tag = p.FaelligAm!.Value }).ToListAsync(ct);
        return [.. faellig.Select(p => new Aufgabensoll(p.Nummer, string.Create(CultureInfo.InvariantCulture, $"frist:{p.Tag:yyyy-MM-dd}"),
            string.Create(CultureInfo.InvariantCulture, $"Bis {p.Tag:dd.MM.yyyy} kalibrieren, {Text(p.Weg)}{(p.Labor is { } l ? $" ({l})" : "")}. Danach ist das Prüfmittel nicht mehr einsetzbar."), p.Tag))];
    }

    private static string Text(Kalibrierweg w) => w switch
    {
        Kalibrierweg.Intern => "im Haus",
        Kalibrierweg.Extern => "extern",
        Kalibrierweg.ExternAkkreditiert => "in einem akkreditierten Labor",
        _ => "mit einer Zwischenprüfung",
    };
}

/// <summary>Automatik „Gesperrte Prüfmittel melden“.</summary>
internal sealed class Meldungsaufgabe(PruefmittelDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("pruefmittel.meldung.melden", "Gesperrte Prüfmittel melden",
        "Legt dem Prüfmittelbeauftragten eine Aufgabe an, wenn jemand ein Prüfmittel sperrt oder als verloren meldet.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; gesperrte Prüfmittel bleiben gesperrt und stehen in PM05.");

    public static Vorgangstyp Vorgangstyp { get; } = new("pruefmittel.meldung.pruefen", "Gesperrtes Prüfmittel prüfen", PruefmittelEintrag.Objektart, PruefmittelBerechtigungen.Sehen, Systemrollen.Pruefmittelbeauftragter)
    {
        FristStunden = 16,
        EskalationStunden = 8,
        ErledigtSichSobald = "es wieder frei oder ausgemustert ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var offen = await db.Pruefmittel.AsNoTracking().Zu(schluessel).Where(p => p.Status == Pruefmittelstatus.Gesperrt || p.Status == Pruefmittelstatus.Verloren)
            .Select(p => new { p.Nummer, p.Status, p.Klasse, p.Sperrtext, Meldung = db.Meldungen.Where(m => m.PruefmittelId == p.Id && m.ErledigtDurch == null && m.FreigegebenAm == null).OrderBy(m => m.Zeit).Select(m => (Guid?)m.Id).FirstOrDefault() }).ToListAsync(ct);
        return [.. offen.Select(p => new Aufgabensoll(p.Nummer, p.Meldung is { } m ? $"meldung:{m:N}" : "kalibrierung",
            Pruefmittelaufgaben.Kurz($"{p.Sperrtext}. {(p.Status == Pruefmittelstatus.Verloren ? "Suchen; bleibt es weg, ausmustern." : p.Klasse == Pruefmittelklasse.Hilfsmittel ? "Ansehen, dann freigeben oder ausmustern." : "Außerplanmäßig kalibrieren oder ausmustern.")}")))];
    }
}

/// <summary>Automatik „Kalibrierungen zur Bewertung melden“.</summary>
internal sealed class Bewertungsaufgabe(PruefmittelDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("pruefmittel.bewertung.melden", "Kalibrierungen zur Bewertung melden",
        "Legt dem Prüfmittelbeauftragten eine Aufgabe an, wenn jemand eine Kalibrierung einträgt, die er nicht selbst abschließen darf.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; PM05 zeigt die Prüfmittel weiter unter „Zu bewerten“.");

    public static Vorgangstyp Vorgangstyp { get; } = new("pruefmittel.kalibrierung.bewerten", "Kalibrierung bewerten", PruefmittelEintrag.Objektart, PruefmittelBerechtigungen.Sehen, Systemrollen.Pruefmittelbeauftragter)
    {
        FristStunden = 16,
        EskalationStunden = 8,
        ErledigtSichSobald = "die Kalibrierung abgeschlossen oder storniert ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await db.Vorgaenge.AsNoTracking().Where(v => v.Status == Vorgangsstatus.Erfasst).Join(db.Pruefmittel.Zu(schluessel), v => v.PruefmittelId, p => p.Id, (v, p) => new { p.Nummer, Vorgang = v.Nummer, v.Datum }).ToListAsync(ct))
            .Select(v => new Aufgabensoll(v.Nummer, $"vorgang:{v.Vorgang}", string.Create(CultureInfo.InvariantCulture, $"{v.Vorgang} vom {v.Datum:dd.MM.yyyy} ansehen und abschließen (PM13). Bis dahin gilt die alte Frist.")))];
}
