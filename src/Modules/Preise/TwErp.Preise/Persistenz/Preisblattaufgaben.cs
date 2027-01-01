using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Preise.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Preise.Persistenz;

/// <summary>
/// Automatik „An ablaufende Preisblätter erinnern“: Aufgabe ab der eingestellten Vorwarnzeit vor dem Ende, auch wenn es schon vorbei ist. Maßgeblich ist die höchste freigegebene Version:
/// Eine neue Version oder das Zurückziehen erledigt die Aufgabe. Der Text nennt nie Preise.
/// </summary>
internal sealed class Preisblattaufgaben(PreiseDbContext db, IServiceProvider dienste, TimeProvider zeit) : IAufgabenquelle
{
    public const string Objektart = "Preisliste";

    public static AutomatikDefinition Definition { get; } = new("preise.ablauf.erinnern", "An ablaufende Preisblätter erinnern",
        "Legt eine Aufgabe an, wenn eine Preisliste oder ein Kundenpreisblatt bald endet oder schon abgelaufen ist und keine neuere Version freigegeben ist. Die Vorwarnzeit steht in OVK1.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; an den Preislisten ändert die Automatik nie etwas.");

    public static Vorgangstyp Vorgangstyp { get; } = new("preise.ablauf.faellig", "Preisblatt läuft ab", Objektart, PreiseBerechtigungen.ListeSehen, Systemrollen.Vertrieb)
    {
        FristAmObjekt = true,
        EskalationStunden = 8,
        ErledigtSichSobald = "eine neue Version freigegeben oder das Blatt zurückgezogen ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var heute = Betriebsuhr.Heute(zeit);
        var vorwarnzeit = (await EinstellungEndpunkte.LesenAsync(db, ct)).VorwarnzeitTage;
        var frei = db.Preislisten.AsNoTracking().Where(l => l.Status == Listenstatus.Freigegeben);
        var abfrage = frei.Where(l => l.GueltigBis != null && !frei.Any(n => n.Nummer == l.Nummer && n.Versionsnummer > l.Versionsnummer));
        if (schluessel is not null)
        {
            abfrage = abfrage.Where(l => schluessel.Contains(l.Nummer));
        }
        var listen = (await abfrage.Select(l => new { l.Nummer, l.Versionsnummer, l.Kunde, l.Kundenname, l.GueltigBis }).ToListAsync(ct)).Where(l => Preisblattfrist.Faellig(l.GueltigBis, heute, vorwarnzeit)).ToList();
        var betreuer = new Dictionary<string, Guid?>();
        if (dienste.GetService<IKundenAuskunft>() is { } kunden)
        {
            foreach (var k in listen.Select(l => l.Kunde).OfType<string>().Distinct())
            {
                betreuer[k] = (await kunden.LesenAsync(k, ct))?.BetreuerId;
            }
        }
        return [.. listen.Select(l => new Aufgabensoll(l.Nummer, string.Create(CultureInfo.InvariantCulture, $"ablauf:{l.Versionsnummer}:{l.GueltigBis:yyyy-MM-dd}"), Text(l.Kunde, l.Kundenname, l.GueltigBis!.Value), l.GueltigBis,
            l.Kunde is { } nummer ? betreuer.GetValueOrDefault(nummer) : null))];
    }

    private static string Text(string? kunde, string? name, DateOnly bis) =>
        $"{(kunde is null ? "Die Preisliste" : $"Das Preisblatt für {kunde} {name}")} gilt bis {Preistext.Tag(bis)}. Neue Version anlegen und freigeben lassen, oder zurückziehen.";
}

/// <summary>Preislisten und Vereinbarungen für Aufgaben und Verweise anderer Module.</summary>
internal sealed class Preislistenaufloeser(PreiseDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => PreiseModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart is not (Preisblattaufgaben.Objektart or Vereinbarungsfreigabeaufgabe.Objektart) || !await rechte.HatAsync(PreiseBerechtigungen.ListeSehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        if (objektart == Vereinbarungsfreigabeaufgabe.Objektart)
        {
            return await db.Vereinbarungen.AsNoTracking().Where(v => schluessel.Contains(v.Nummer)).ToDictionaryAsync(v => v.Nummer, v => new Objektanzeige($"{v.Nummer} {v.Kundenname}, {v.Artikel}", $"VK19 {v.Nummer}"), StringComparer.Ordinal, ct);
        }
        var code = await rechte.HatAsync(PreiseBerechtigungen.ListeAendern, ct) ? "VK12" : "VK13";
        var listen = await db.Preislisten.AsNoTracking().Where(l => schluessel.Contains(l.Nummer)).Select(l => new { l.Nummer, l.Versionsnummer, l.Bezeichnung }).ToListAsync(ct);
        return listen.GroupBy(l => l.Nummer, StringComparer.Ordinal).ToDictionary(g => g.Key, g => new Objektanzeige($"{g.Key} {g.MaxBy(l => l.Versionsnummer)!.Bezeichnung}", $"{code} {g.Key}"), StringComparer.Ordinal);
    }
}
