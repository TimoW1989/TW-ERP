using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Was sich am Fertigungsauftrag fragen und melden lässt. Störung und Halt haben eigene Wege und stehen deshalb nicht hier.</summary>
internal static class Fertigungsfragen
{
    public static Vorgangstyp Werkstatt { get; } = new("fertigung.werkstatt.frage", "Frage aus der Werkstatt", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Sehen, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 2,
        EskalationStunden = 0,
        ErledigtSichSobald = "geantwortet ist",
        Rueckfrage = new()
        {
            AmTerminal = true,
            // Der Meister weiß Bescheid, aufgehalten wird die Frage bei ihm nicht.
            ZurKenntnis = Systemrollen.Meister,
            Stichworte = ["Zeichnung unklar", "Maß fehlt", "Toleranz nicht zu halten", "Aufspannung", "Anderes Material möglich?"],
        },
    };

    public static Vorgangstyp Zeichnung { get; } = new("fertigung.zeichnung.klaerung", "Rückfrage zur Zeichnung", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Sehen, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "geantwortet ist",
        Rueckfrage = new(),
    };

    public static Vorgangstyp Verzoegerung { get; } = new("fertigung.verzoegerung.melden", "Verzögerung melden", FertigungsauftragEintrag.Objektart, FertigungBerechtigungen.Sehen, Systemrollen.Vertrieb)
    {
        FristStunden = 4,
        EskalationStunden = 0,
        ErledigtSichSobald = "entschieden ist",
        Rueckfrage = new()
        {
            Datumsfeld = "Neuer Termin",
            Optionen = [new("informiert", "Kunde ist informiert"), new("bleibt", "Termin muss bleiben") { BrauchtText = true }],
        },
    };

    public static IReadOnlyList<Vorgangstyp> Typen { get; } = [Werkstatt, Zeichnung, Verzoegerung];
}

/// <summary>Fertigungsaufträge, an denen nichts mehr zu klären ist, und die Zeichnung zum Anhängen.</summary>
internal sealed class FertigungRueckfragen(FertigungDbContext db, IServiceProvider dienste) : IRueckfragenobjekt
{
    public string Modul => FertigungModule.Kennung;

    public async Task<IReadOnlyDictionary<string, string>> AbgeschlosseneAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != FertigungsauftragEintrag.Objektart)
        {
            return new Dictionary<string, string>();
        }
        var stand = await db.Fertigungsauftraege.AsNoTracking().Where(a => schluessel.Contains(a.Nummer)).ToDictionaryAsync(a => a.Nummer, a => a.Status, ct);
        return schluessel.Where(s => !stand.TryGetValue(s, out var status) || status is Fertigungsstatus.Abgeschlossen or Fertigungsstatus.Abgebrochen).ToDictionary(s => s, s => stand.TryGetValue(s, out var status)
            ? status == Fertigungsstatus.Abgebrochen ? "Der Fertigungsauftrag ist abgebrochen." : "Der Fertigungsauftrag ist abgeschlossen." : "Den Fertigungsauftrag gibt es nicht mehr.");
    }

    /// <summary>Fürs Lager ohne Kundenauftrag gibt es keinen Kunden, dem jemand eine Verzögerung sagen müsste.</summary>
    public async Task<IReadOnlyList<string>> UnpassendeAsync(string objektart, string schluessel, CancellationToken ct = default) =>
        objektart == FertigungsauftragEintrag.Objektart && await db.Fertigungsauftraege.AnyAsync(a => a.Nummer == schluessel && a.Art == Fertigungsart.Lager && a.Auftrag == null && a.Partner == null, ct) ? [Fertigungsfragen.Verzoegerung.Kennung] : [];

    public async Task<IReadOnlyList<Rueckfragebeleg>> BelegeAsync(string objektart, string schluessel, CancellationToken ct = default) =>
        objektart == FertigungsauftragEintrag.Objektart && dienste.GetService<IDokumente>() is { } dokumente
        && await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == schluessel).Select(a => new { a.Artikel, a.ArtikelIndex }).FirstOrDefaultAsync(ct) is { } a
        && await dokumente.ZeichnungAsync(a.Artikel, a.ArtikelIndex, ct) is var (id, v) ? [new(id, v.Nummer, v.Dateiname)] : [];
}
