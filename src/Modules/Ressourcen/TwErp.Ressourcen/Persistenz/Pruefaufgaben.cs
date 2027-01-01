using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>
/// Automatik „An Prüffristen erinnern“: Aufgabe ab <see cref="Betriebsmittelregeln.VorlaufTage"/> Tagen vor der Frist eines
/// Betriebsmittels, auch wenn sie schon vorbei ist. Jede Frist ist ein eigener Anlass; mit einem neuen Datum erledigt sich die Aufgabe.
/// </summary>
internal sealed class Pruefaufgaben(RessourcenDbContext db, TimeProvider zeit) : IAufgabenquelle
{
    public const string Objektart = "Betriebsmittel";

    public static AutomatikDefinition Definition { get; } = new("ressourcen.pruefung.erinnern", "An Prüffristen erinnern",
        $"Legt eine Aufgabe an, wenn die Prüfung oder Wartung eines Betriebsmittels in höchstens {Betriebsmittelregeln.VorlaufTage} Tagen fällig oder schon überfällig ist. Mit der neuen Frist nach der Prüfung erledigt sie sich selbst.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; am Betriebsmittel ändert die Automatik nie etwas.");

    /// <summary>Die Frist ist der Prüftermin selbst; die Arbeitsstunden gelten nur für die Eskalation danach.</summary>
    public static Vorgangstyp Vorgangstyp { get; } = new("ressourcen.pruefung.faellig", "Prüfung veranlassen", Objektart, RessourcenBerechtigungen.BetriebsmittelSehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "am Betriebsmittel die nächste Frist eingetragen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var bis = Betriebsuhr.Heute(zeit).AddDays(Betriebsmittelregeln.VorlaufTage);
        var abfrage = db.Betriebsmittel.AsNoTracking().Where(b => b.FaelligAm != null && b.FaelligAm <= bis && b.Status != nameof(Betriebsmittelstatus.Ausgemustert));
        if (schluessel is not null)
        {
            abfrage = abfrage.Where(b => schluessel.Contains(b.Nummer));
        }
        var faellig = await abfrage.Select(b => new { b.Nummer, b.Kunde, Tag = b.FaelligAm!.Value }).ToListAsync(ct);
        return [.. faellig.Select(b => new Aufgabensoll(b.Nummer, string.Create(CultureInfo.InvariantCulture, $"frist:{b.Tag:yyyy-MM-dd}"), Text(b.Kunde, b.Tag), b.Tag))];
    }

    /// <summary>Ohne „überfällig seit“: das zeigt die Frist, und der Text muss sich nicht täglich ändern.</summary>
    private static string Text(string? kunde, DateOnly tag) =>
        $"Prüfung oder Wartung bis {tag.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}, danach die nächste Frist eintragen."
        + (kunde is null ? "" : $" Eigentum von {kunde}.");
}

/// <summary>Betriebsmittel für Aufgaben und Verweise anderer Module.</summary>
internal sealed class Objektaufloeser(RessourcenDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => RessourcenModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != Pruefaufgaben.Objektart || !await rechte.HatAsync(RessourcenBerechtigungen.BetriebsmittelSehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        var code = await rechte.HatAsync(RessourcenBerechtigungen.BetriebsmittelAendern, ct) ? "CF02" : "CF03";
        // Erledigte Aufgaben zu umgezogenen Prüfmitteln führen auf deren neue Seite.
        var mittel = await db.AlleBetriebsmittel.AsNoTracking().Where(b => schluessel.Contains(b.Nummer)).Select(b => new { b.Nummer, b.Bezeichnung, Umgezogen = b.UebergebenAm != null }).ToListAsync(ct);
        return mittel.ToDictionary(b => b.Nummer, b => new Objektanzeige($"{b.Nummer} {b.Bezeichnung}", $"{(b.Umgezogen ? "PM03" : code)} {b.Nummer}"));
    }
}
