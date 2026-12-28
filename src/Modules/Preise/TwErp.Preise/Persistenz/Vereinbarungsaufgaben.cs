using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Domain;
using TwErp.Vorgang.Contracts;

namespace TwErp.Preise.Persistenz;

/// <summary>Wer im Mandanten Verkaufspreise freigeben darf.</summary>
internal static class Preisfreigeber
{
    public const string Niemand = "Außer den Beteiligten darf niemand freigeben. In SU01 einem weiteren Benutzer die Rolle Vertriebsleitung oder das Recht zum Freigeben von Preisen geben.";

    public static async Task<IReadOnlyList<Personeninfo>> LesenAsync(IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        var rollen = (await verzeichnis.RollenAsync(ct)).Where(r => r.Schluessel.Contains(PreiseBerechtigungen.ListeFreigeben)).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        return [.. (await verzeichnis.PersonenAsync(ct)).Where(p => p.Rollen.Any(rollen.Contains))];
    }
}

/// <summary>Automatik „Vereinbarte Preise zur Freigabe vorlegen“: Aufgabe für alle, die entscheiden dürfen, solange die Vereinbarung wartet. Freigegeben wird nie selbsttätig, und kein Text nennt einen Preis.</summary>
internal sealed class Vereinbarungsfreigabeaufgabe(PreiseDbContext db, IBenutzerverzeichnis verzeichnis) : IAufgabenquelle
{
    public const string Objektart = "Preisvereinbarung";

    public static AutomatikDefinition Definition { get; } = new("preise.vereinbarung.melden", "Vereinbarte Preise zur Freigabe vorlegen",
        "Legt den Freigebern eine Aufgabe an, wenn ein vereinbarter Preis weiter unter dem Standardpreis liegt, als OVK1 erlaubt, und meldet eine Rückgabe zurück. Entschieden wird immer von einem Menschen.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; in VK19 zeigt der Filter „Wartet auf Freigabe“ die Vereinbarungen weiter.");

    public static Vorgangstyp Vorgangstyp { get; } = new("preise.vereinbarung.offen", "Vereinbarten Preis freigeben", Objektart, PreiseBerechtigungen.ListeFreigeben, Systemrollen.Administrator)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "jemand entschieden hat oder keine Freigabe mehr nötig ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    /// <summary>
    /// Dürfen alle Freigeber entscheiden und sind sie Administratoren, liegt die Aufgabe bei deren Rolle; sonst einzeln bei jedem, der entscheiden darf, damit auch eine andere Rolle sie sieht. Gibt es
    /// keinen, entsteht keine, und VK19 sagt, was zu tun ist (<see cref="Preisfreigeber.Niemand"/>).
    /// </summary>
    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var offene = await Nur(db, Vereinbarungsfreigabe.Wartet, schluessel).ToListAsync(ct);
        if (offene.Count == 0)
        {
            return [];
        }
        var freigeber = await Preisfreigeber.LesenAsync(verzeichnis, ct);
        var soll = new List<Aufgabensoll>();
        foreach (var v in offene)
        {
            // Eine geänderte Vereinbarung ist ein neuer Fall.
            var s = new Aufgabensoll(v.Nummer, string.Create(CultureInfo.InvariantCulture, $"freigabe:{v.Version}"),
                $"{v.Bearbeiter.LastOrDefault() ?? v.ErstelltVon} hat mit {v.Kunde} {v.Kundenname} einen Preis für Artikel {v.Artikel} vereinbart, der eine zweite Person braucht. Bis dahin gilt der bisherige Preis.", Bedarf: v.GueltigAb);
            var frei = freigeber.Where(p => !v.HatBearbeitet(p.Anmeldename)).ToList();
            soll.AddRange(frei.Count > 0 && frei.Count == freigeber.Count && frei.TrueForAll(p => p.Rollen.Contains(Systemrollen.Administrator)) ? [s] : frei.Select(p => s with { Anlass = $"{s.Anlass}:{p.Id:N}", Person = p.Id }));
        }
        return soll;
    }

    internal static IQueryable<VereinbarungEintrag> Nur(PreiseDbContext db, Vereinbarungsfreigabe stand, IReadOnlyCollection<string>? schluessel)
    {
        var abfrage = db.Vereinbarungen.AsNoTracking().Where(v => v.Freigabe == stand && !v.Zurueckgezogen);
        return schluessel is null ? abfrage : abfrage.Where(v => schluessel.Contains(v.Nummer));
    }
}

/// <summary>Zweite Aufgabe derselben Automatik: Zurückgegeben, wer die Vereinbarung zuletzt bearbeitet hat, ändert sie oder zieht sie zurück.</summary>
internal sealed class Vereinbarungsrueckgabe(PreiseDbContext db, IBenutzerverzeichnis verzeichnis) : IAufgabenquelle
{
    public static Vorgangstyp Vorgangstyp { get; } = new("preise.vereinbarung.zurueck", "Zurückgegebenen Preis überarbeiten", Vereinbarungsfreigabeaufgabe.Objektart, PreiseBerechtigungen.VereinbarungAendern, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "die Vereinbarung geändert oder zurückgezogen ist",
    };

    public string Automatik => Vereinbarungsfreigabeaufgabe.Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var satz = await Vereinbarungsfreigabeaufgabe.Nur(db, Vereinbarungsfreigabe.Zurueckgegeben, schluessel).ToListAsync(ct);
        if (satz.Count == 0)
        {
            return [];
        }
        var personen = (await verzeichnis.PersonenAsync(ct)).ToLookup(p => p.Anmeldename, p => p.Id, StringComparer.OrdinalIgnoreCase);
        return [.. satz.Select(v => new Aufgabensoll(v.Nummer, string.Create(CultureInfo.InvariantCulture, $"zurueck:{v.Version}"),
            $"{v.FreigabeVon} hat den vereinbarten Preis für {v.Kunde} {v.Kundenname}, Artikel {v.Artikel}, zurückgegeben. Der Grund steht in VK19.",
            Person: personen[v.Bearbeiter.LastOrDefault() ?? v.ErstelltVon].Select(id => (Guid?)id).FirstOrDefault()))];
    }
}
