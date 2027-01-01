using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Gemeinsames der Aufgaben zum Angebot. Schlüssel ist die Kennung mit Version: Nachgefasst wird die versendete, auch wenn die nächste schon Entwurf ist.</summary>
internal static class Angebotsaufgaben
{
    public const string Objektart = AngebotEintrag.Art;

    public static IQueryable<AngebotEintrag> Nur(this IQueryable<AngebotEintrag> abfrage, IReadOnlyCollection<string>? schluessel)
    {
        if (schluessel is null)
        {
            return abfrage;
        }
        var nummern = schluessel.Select(s => s.Split('/')[0]).Distinct().ToList();
        return abfrage.Where(a => nummern.Contains(a.Nummer));
    }

    public static bool Gefragt(IReadOnlyCollection<string>? schluessel, string kennung) => schluessel is null || schluessel.Contains(kennung);
}

/// <summary>Automatik „Angebote zur Freigabe vorlegen“: Aufgabe für die Freigeber, solange die Freigabe angefordert ist. Freigegeben wird nie selbsttätig.</summary>
internal sealed class Freigabeaufgabe(AngebotDbContext db, IBenutzerverzeichnis verzeichnis) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("angebot.freigabe.melden", "Angebote zur Freigabe vorlegen",
        "Legt den Freigebern eine Aufgabe an, wenn jemand die Freigabe eines Angebots anfordert, und meldet die Entscheidung zurück. Entschieden wird immer von einem Menschen.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; angeforderte Freigaben stehen weiter in VA25.");

    public static Vorgangstyp Vorgangstyp { get; } = new("angebot.freigabe.offen", "Angebot freigeben", Angebotsaufgaben.Objektart, AngebotBerechtigungen.Freigeben, Systemrollen.Administrator)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "jemand entschieden hat oder keine Freigabe mehr nötig ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    /// <summary>
    /// Die Aufgabe liegt bei der Rolle. Darf jemand daraus wegen der Vier Augen nicht entscheiden oder gibt es Freigeber in einer anderen Rolle, geht sie stattdessen einzeln an alle, die dürfen; gibt es keinen,
    /// entsteht keine, und das Angebot sagt, was zu tun ist (<see cref="Freigeber.Niemand"/>).
    /// </summary>
    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var offene = (await db.Angebote.AsNoTracking().Nur(schluessel).Where(a => a.Status == Angebotsstatus.Entwurf && a.Freigabe == Freigabestatus.Angefordert)
            .Select(a => new { a.Nummer, a.Versionsnummer, a.Kunde, a.Bearbeiter, a.FreigabeAngefordertVon, a.FreigabeAngefordertAm }).ToListAsync(ct))
            .Where(a => Angebotsaufgaben.Gefragt(schluessel, Angebotsregeln.Kennung(a.Nummer, a.Versionsnummer))).ToList();
        if (offene.Count == 0)
        {
            return [];
        }
        var vierAugen = (await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new()).VierAugen;
        var freigeber = await Freigeber.LesenAsync(verzeichnis, ct);
        var soll = new List<Aufgabensoll>();
        foreach (var a in offene)
        {
            var anlass = string.Create(CultureInfo.InvariantCulture, $"freigabe:{a.FreigabeAngefordertAm?.ToUnixTimeMilliseconds()}");
            var s = new Aufgabensoll(Angebotsregeln.Kennung(a.Nummer, a.Versionsnummer), anlass, $"{a.FreigabeAngefordertVon} bittet um die Freigabe des Angebots für {a.Kunde}. Die Gründe stehen am Angebot.");
            var frei = freigeber.Where(p => !(vierAugen && Freigaberegel.Mitgearbeitet(p.Anmeldename, a.Bearbeiter, a.FreigabeAngefordertVon))).ToList();
            soll.AddRange(frei.Count == freigeber.Count && frei.TrueForAll(p => p.Rollen.Contains(Systemrollen.Administrator)) ? [s] : frei.Select(p => s with { Anlass = $"{anlass}:{p.Id:N}", Person = p.Id }));
        }
        return soll;
    }
}

/// <summary>Wer im Mandanten Angebote freigeben darf.</summary>
internal static class Freigeber
{
    public const string Niemand = "Außer den Beteiligten darf niemand freigeben. In SU01 einem weiteren Benutzer das Recht zum Freigeben von Angeboten geben oder in OVA2 „Wer am Angebot mitgearbeitet hat, gibt es nicht frei“ abschalten.";

    public static async Task<IReadOnlyList<Personeninfo>> LesenAsync(IBenutzerverzeichnis verzeichnis, CancellationToken ct)
    {
        var rollen = (await verzeichnis.RollenAsync(ct)).Where(r => r.Schluessel.Contains(AngebotBerechtigungen.Freigeben)).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        return [.. (await verzeichnis.PersonenAsync(ct)).Where(p => p.Rollen.Any(rollen.Contains))];
    }
}

/// <summary>Zweite Aufgabe derselben Automatik: Freigegeben, wer gefragt hat, gibt das Angebot aus.</summary>
internal sealed class Freigabeerteilung(AngebotDbContext db) : IAufgabenquelle
{
    public static Vorgangstyp Vorgangstyp { get; } = new("angebot.freigabe.erteilt", "Freigegebenes Angebot ausgeben", Angebotsaufgaben.Objektart, AngebotBerechtigungen.Ausgeben, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "das Angebot ausgegeben, verworfen oder neu vorgelegt ist",
    };

    public string Automatik => Freigabeaufgabe.Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) => Freigaberueckmeldung.EntschiedenAsync(db, Freigabestatus.Erteilt, schluessel, ct);
}

/// <summary>Dritte Aufgabe derselben Automatik: Zurückgegeben, wer gefragt hat, überarbeitet das Angebot.</summary>
internal sealed class Freigaberueckmeldung(AngebotDbContext db) : IAufgabenquelle
{
    public static Vorgangstyp Vorgangstyp { get; } = new("angebot.freigabe.entschieden", "Zurückgegebenes Angebot überarbeiten", Angebotsaufgaben.Objektart, AngebotBerechtigungen.Ausgeben, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "das Angebot ausgegeben, verworfen oder neu vorgelegt ist",
    };

    public string Automatik => Freigabeaufgabe.Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) => EntschiedenAsync(db, Freigabestatus.Abgelehnt, schluessel, ct);

    internal static async Task<IReadOnlyList<Aufgabensoll>> EntschiedenAsync(AngebotDbContext db, Freigabestatus entscheidung, IReadOnlyCollection<string>? schluessel, CancellationToken ct) =>
        [.. (await db.Angebote.AsNoTracking().Nur(schluessel).Where(a => a.Status == Angebotsstatus.Entwurf && a.Freigabe == entscheidung)
            .Select(a => new { a.Nummer, a.Versionsnummer, a.Kunde, a.Freigabe, a.FreigabeText, a.FreigabeAm, a.FreigabeAngefordertVonId }).ToListAsync(ct))
            .Select(a => new Aufgabensoll(Angebotsregeln.Kennung(a.Nummer, a.Versionsnummer), string.Create(CultureInfo.InvariantCulture, $"entschieden:{a.FreigabeAm?.ToUnixTimeMilliseconds()}"),
                a.Freigabe == Freigabestatus.Erteilt ? $"Das Angebot für {a.Kunde} ist freigegeben und lässt sich ausgeben." : $"Das Angebot für {a.Kunde} kam zurück: {a.FreigabeText}", Person: a.FreigabeAngefordertVonId))
            .Where(s => Angebotsaufgaben.Gefragt(schluessel, s.Schluessel))];
}

/// <summary>Automatik „An offene Angebote erinnern“: einmal einige Arbeitstage nach dem Versand, ein zweites Mal kurz vor dem Ablauf (entschieden 23.12.2026). Eine Notiz am Angebot erledigt sie.</summary>
internal sealed class Nachfassaufgabe(AngebotDbContext db, TimeProvider zeit) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("angebot.nachfassen.erinnern", "An offene Angebote erinnern",
        "Legt dem Betreuer eine Aufgabe an, wenn ein versendetes Angebot oder der offene Rest einer Bestellung einige Arbeitstage ohne Antwort ist, und noch eine kurz vor dem Ablauf. Die Fristen stehen in OVA2.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; die Termine stehen weiter in VA25.");

    public static Vorgangstyp Vorgangstyp { get; } = new("angebot.nachfassen.faellig", "Angebot nachfassen", Angebotsaufgaben.Objektart, AngebotBerechtigungen.Abschliessen, Systemrollen.Vertrieb)
    {
        FristAmObjekt = true,
        EskalationStunden = 0,
        ErledigtSichSobald = "das Gespräch notiert, das Angebot angenommen, abgesagt oder abgelöst ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    /// <summary>Dieselbe Bedingung wie <see cref="Nachfassregel.Faellig"/>, für die Liste VA25 und die Aufgaben.</summary>
    public static IQueryable<AngebotEintrag> Faellige(IQueryable<AngebotEintrag> abfrage, DateOnly heute) =>
        abfrage.Where(a => (a.Status == Angebotsstatus.Versendet || (a.RestOffen && a.GueltigBis >= heute)) && (a.NachfassenAm <= heute || (a.ErinnernAb <= heute && !a.Nachfassungen.Any(n => n.Tag >= a.ErinnernAb))));

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default)
    {
        var heute = Betriebsuhr.Heute(zeit);
        var angebote = await Faellige(db.Angebote.AsNoTracking().Nur(schluessel), heute)
            .Select(a => new { a.Nummer, a.Versionsnummer, a.Kunde, a.BetreuerId, a.GueltigBis, a.NachfassenAm, a.ErinnernAb, a.RestOffen, Zuletzt = a.Nachfassungen.Max(n => (DateOnly?)n.Tag) }).ToListAsync(ct);
        var soll = new List<Aufgabensoll>();
        foreach (var a in angebote)
        {
            var kennung = Angebotsregeln.Kennung(a.Nummer, a.Versionsnummer);
            if (Angebotsaufgaben.Gefragt(schluessel, kennung) && Nachfassregel.Faellig(heute, a.NachfassenAm, a.ErinnernAb, a.Zuletzt) is { } f)
            {
                soll.Add(new(kennung, string.Create(CultureInfo.InvariantCulture, $"{f.Anlass}:{f.Tag:yyyy-MM-dd}"),
                    a.RestOffen ? $"Beim Kunden {a.Kunde} nach dem offenen Rest des Angebots fragen; es gilt bis {Angebotstext.Tag(a.GueltigBis)}."
                    : f.Anlass == Nachfassregel.Ablauf ? $"Das Angebot für {a.Kunde} gilt nur bis {Angebotstext.Tag(a.GueltigBis)}. Beim Kunden nachfragen." : $"Beim Kunden {a.Kunde} nachfragen, ob das Angebot passt.", f.Tag, a.BetreuerId));
            }
        }
        return soll;
    }
}

/// <summary>Angebote für Aufgaben und Verweise anderer Module; der Schlüssel darf die Version nennen.</summary>
internal sealed class Angebotsaufloeser(AngebotDbContext db, IBerechtigungen rechte) : IObjektbezugAufloeser
{
    public string Modul => AngebotModule.Kennung;

    public async Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default)
    {
        if (objektart != Angebotsaufgaben.Objektart || !await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct))
        {
            return new Dictionary<string, Objektanzeige>();
        }
        var angebote = (await db.Angebote.AsNoTracking().Nur(schluessel).Select(a => new { a.Nummer, a.Versionsnummer, a.Kunde }).ToListAsync(ct)).ToLookup(a => a.Nummer, StringComparer.Ordinal);
        var ergebnis = new Dictionary<string, Objektanzeige>(StringComparer.Ordinal);
        foreach (var s in schluessel.Distinct())
        {
            var version = s.Split('/') is [_, var v] ? v : null;
            if (angebote[s.Split('/')[0]].Where(a => version is null || a.Versionsnummer.ToString(CultureInfo.InvariantCulture) == version).MaxBy(a => a.Versionsnummer) is { } a)
            {
                ergebnis[s] = new($"{s} {a.Kunde}", $"VA22 {s}");
            }
        }
        return ergebnis;
    }
}
