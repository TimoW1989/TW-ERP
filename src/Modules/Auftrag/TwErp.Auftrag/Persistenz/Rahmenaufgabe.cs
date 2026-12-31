using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Automatik „Auslaufende Rahmen melden“: Der Betreuer spricht mit dem Kunden über die restliche Menge, bevor die Laufzeit vorbei ist.</summary>
internal sealed class Rahmenaufgabe(AuftragDbContext db, Rahmendienst rahmen) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("auftrag.rahmen.melden", "Auslaufende Rahmen melden",
        $"Legt dem Betreuer eine Aufgabe an, wenn ein Rahmen in {Rahmenregel.ErinnernTage} Tagen oder früher endet oder gerade geendet hat und noch Menge übrig ist. Verlängert oder beendet wird immer von einem Menschen.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; VA05 zeigt Laufzeit und Restmenge jedes Rahmens weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("auftrag.rahmen.laeuftaus", "Rahmen läuft aus", AuftragEintrag.Objektart, AuftragBerechtigungen.Aendern, Systemrollen.Vertrieb)
    {
        FristStunden = 40,
        EskalationStunden = 0,
        ErledigtSichSobald = $"der Rahmen verlängert oder ganz abgerufen ist, spätestens {Rahmenregel.ErinnernTage} Tage nach seinem Ende",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var heute = Auftragsdienst.Heute();
        var (von, bis) = (heute.AddDays(-Rahmenregel.ErinnernTage), heute.AddDays(Rahmenregel.ErinnernTage));
        var bald = db.Auftraege.AsNoTracking().Include(a => a.Positionen).Where(a => a.Art == Auftragsart.Rahmen && a.Status == Auftragsstatus.Bestaetigt && a.LaufzeitBis >= von && a.LaufzeitBis <= bis);
        var auftraege = await (schluessel is null ? bald : bald.Where(a => schluessel.Contains(a.Nummer))).OrderBy(a => a.Nummer).ToListAsync(ct);
        var staende = await rahmen.StaendeAsync(auftraege, ct);
        return [.. auftraege.Select(a => (Auftrag: a, Stand: staende[a.Nummer])).Where(x => Rahmenregel.LaeuftAus(x.Stand.Status, x.Stand.Bis, heute))
            .Select(x => new Aufgabensoll(x.Auftrag.Nummer, $"laeuftaus:{x.Stand.Bis:yyyy-MM-dd}",
                Auftragsaufgaben.Kurz($"{x.Auftrag.Kunde}. Der Rahmen {(x.Stand.Bis < heute ? "ist" : "läuft")} am {Auftragsregeln.Tag(x.Stand.Bis)} {(x.Stand.Bis < heute ? "ausgelaufen" : "aus")}. Noch übrig: {string.Join("; ", x.Stand.Positionen.Where(p => p is { Storniert: false, Rest: > 0 }).Select(p => $"{Auftragsregeln.Zahl(p.Rest)} von {Auftragsregeln.Zahl(p.Menge)} {p.EinheitText} {p.Bezeichnung}"))}. Bitte mit dem Kunden klären: verlängern, Rest abrufen oder enden lassen."),
                Person: x.Auftrag.BetreuerId, Bedarf: x.Stand.Bis))];
    }
}
