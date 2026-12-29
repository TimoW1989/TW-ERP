using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Automatik „Ans Nachbestellen erinnern“. Bestellt wird nie selbsttätig.</summary>
internal sealed class Nachbestellaufgabe(WerkzeugeDbContext db) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("werkzeuge.bestand.erinnern", "Ans Nachbestellen von Werkzeugen erinnern",
        "Legt eine Aufgabe an, wenn von einer Komponente nur noch der Meldebestand oder weniger neu im Schrank liegt. Bestellt wird nichts.", Automatikstufe.Selbsttaetig,
        "Ausschalten zieht die offenen Aufgaben zurück; WZ51 zeigt die Vorschläge weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("werkzeuge.bestand.nachbestellen", "Werkzeug nachbestellen", KomponenteEintrag.Objektart, WerkzeugeBerechtigungen.Vorschlagen, Systemrollen.Werkzeugverwalter)
    {
        FristStunden = 24,
        EskalationStunden = 24,
        ErledigtSichSobald = "das Werkzeug bestellt oder wieder genug da ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    /// <summary>Der Anlass bleibt gleich, solange der Bestand unter dem Meldebestand liegt: Jede weitere Entnahme ändert nur den Text.</summary>
    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var abfrage = Komponentenliste.Nachbestellen(db.Komponenten.AsNoTracking());
        var offen = await (schluessel is null ? abfrage : abfrage.Where(k => schluessel.Contains(k.Nummer))).ToListAsync(ct);
        return [.. offen.Select(k => new Aufgabensoll(k.Nummer, "meldebestand", string.Create(CultureInfo.InvariantCulture,
            $"Noch {k.BestandNeu} neu da, Meldebestand {k.Meldebestand}{(k.Bestellt > 0 ? $", bestellt {k.Bestellt}" : "")}. Vorschlag: {Werkzeugdienst.Vorschlag(k)} Stück{(k.Lieferant is { } l ? $" bei {l}" : "")} (WZ51).")))];
    }
}
