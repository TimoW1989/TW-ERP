using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Gemeinsames der Aufgaben; kein Text nennt Kosten.</summary>
internal static class Pruefmittelaufgaben
{
    private const int TextMax = 500;

    /// <summary>Aufgaben am Prüfmittel; die am Rücktermin hängt an der Sendung.</summary>
    public static IReadOnlyList<AutomatikDefinition> JePruefmittel { get; } = [Fristaufgabe.Definition, Meldungsaufgabe.Definition, Bewertungsaufgabe.Definition];

    public static IReadOnlyList<AutomatikDefinition> Definitionen { get; } = [.. JePruefmittel, Ruecklaufaufgabe.Definition];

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
            .Select(p => new
            {
                p.Nummer,
                p.Status,
                p.Klasse,
                p.Sperrtext,
                Meldung = db.Meldungen.Where(m => m.PruefmittelId == p.Id && m.ErledigtDurch == null && m.FreigegebenAm == null).OrderBy(m => m.Zeit).Select(m => (Guid?)m.Id).FirstOrDefault(),
                Sendung = db.Positionen.Where(x => x.PruefmittelId == p.Id && x.Stand == Positionsstand.Zurueck).OrderByDescending(x => x.ZurueckAm).Select(x => x.Sendung!.Nummer).FirstOrDefault(),
                Erfasst = db.Vorgaenge.Any(v => v.PruefmittelId == p.Id && v.Status == Vorgangsstatus.Erfasst)
            }).ToListAsync(ct);
        // Aus dem Labor zurück ist kein Schaden: Es fehlt nur das Zeugnis. Ist es eingetragen, erinnert schon die Aufgabe zum Bewerten.
        var ruecklauf = offen.Where(p => p.Sendung is not null && p.Sperrtext == Versandregeln.Ruecklaufsperre(p.Sendung)).ToList();
        return [.. ruecklauf.Where(p => !p.Erfasst).Select(p => new Aufgabensoll(p.Nummer, $"sendung:{p.Sendung}", $"Zurück aus {p.Sendung}. Zeugnis eintragen und bewerten (PM31); bis dahin bleibt das Prüfmittel gesperrt.")), .. offen.Except(ruecklauf).Select(p => new Aufgabensoll(p.Nummer, p.Meldung is { } m ? $"meldung:{m:N}" : "kalibrierung",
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

/// <summary>Automatik „An den Rücklauf aus dem Labor erinnern“. Ein neuer Rücktermin ist ein neuer Anlass.</summary>
internal sealed class Ruecklaufaufgabe(PruefmittelDbContext db, Pruefmitteldienst dienst) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("pruefmittel.sendung.erinnern", "An den Rücklauf aus dem Labor erinnern",
        "Legt eine Aufgabe an, wenn Prüfmittel nach dem Rücktermin noch beim Labor sind.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; PM31 zeigt überfällige Sendungen weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("pruefmittel.sendung.ueberfaellig", "Beim Labor nachfragen", SendungEintrag.Objektart, PruefmittelBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristAmObjekt = true,
        EskalationStunden = 16,
        ErledigtSichSobald = "alles zurück ist oder ein neuer Rücktermin in PM31 steht",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var heute = dienst.Heute;
        var offen = await db.Sendungen.AsNoTracking().Where(s => (schluessel == null || schluessel.Contains(s.Nummer)) && s.VersendetAm != null && s.StorniertAm == null && s.Ruecktermin < heute)
            .Select(s => new { s.Nummer, s.Labor, s.Ruecktermin, Fehlen = s.Positionen.Where(p => p.Stand == Positionsstand.Unterwegs).OrderBy(p => p.Pruefmittel).Select(p => p.Pruefmittel).ToList() }).Where(s => s.Fehlen.Count > 0).ToListAsync(ct);
        return [.. offen.Select(s => new Aufgabensoll(s.Nummer, string.Create(CultureInfo.InvariantCulture, $"ruecktermin:{s.Ruecktermin:yyyy-MM-dd}"),
            Pruefmittelaufgaben.Kurz($"Seit {Versandregeln.Tag(s.Ruecktermin)} bei {s.Labor} überfällig: {string.Join(", ", s.Fehlen)}. Nachfragen und in PM31 den neuen Rücktermin eintragen."), s.Ruecktermin))];
    }
}
