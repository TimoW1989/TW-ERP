using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Verpasste und gefährdete Versandtage eines Auftrags.</summary>
/// <param name="Aeltester">Frühester betroffener Tag.</param>
/// <param name="Juengster">Spätester betroffener Tag; ein weiterer verpasster Tag ist ein neuer Fall.</param>
/// <param name="Hindernis">Halbsatz, woran es liegt, oder null.</param>
internal sealed record Verzugslage(string Auftrag, string Kunde, Guid? BetreuerId, Terminstelle Stelle, bool Ueberschritten, IReadOnlyList<int> Positionen, DateOnly Aeltester, DateOnly Juengster, string? Hindernis);

/// <summary>
/// Entscheidet je Auftrag, wer sich um einen Versandtag kümmert (<see cref="Rueckstandsregel.Stelle"/>). Beide Automatiken fragen hier, deshalb liegt nie an zwei Stellen eine Aufgabe zum selben Verzug. Liegt eine offene Änderung schon
/// bei jemandem, gibt es keine zweite Aufgabe: Mit ihr ändert sich der Termin.
/// </summary>
internal sealed class Terminwaechter(AuftragDbContext db, Termindienst termine, Terminuebersicht uebersicht)
{
    public async Task<IReadOnlyList<Verzugslage>> LagenAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var stichtag = await termine.StichtagAsync(heute, ct);
        var warntBis = await termine.ArbeitstagAsync(heute, Rueckstandsregel.WarntVorher, ct);
        var offene = uebersicht.Offene().Where(x => x.Teil.BestaetigterTermin <= warntBis);
        if (schluessel is not null)
        {
            offene = offene.Where(x => schluessel.Contains(x.Auftrag.Nummer));
        }
        var zeilen = await offene.Select(x => new
        {
            x.Auftrag.Id,
            x.Auftrag.Nummer,
            x.Auftrag.Kunde,
            x.Auftrag.BetreuerId,
            Position = x.Position.Nummer,
            Termin = x.Teil.BestaetigterTermin!.Value,
            Halt = x.Auftrag.Halt || x.Position.Halt,
            Sperre = x.Auftrag.Pruefzeilen.Any(p => p.PositionId == x.Position.Id && p.Anlass == Pruefanlass.Kundensperre && p.Entscheidung == null),
            Antrag = x.Auftrag.Antraege.Any(y => y.Status == AenderungsantragEintrag.Offen),
        }).Where(x => x.Termin < stichtag || x.Halt || x.Sperre || x.Antrag).ToListAsync(ct);
        if (zeilen.Count == 0)
        {
            return [];
        }
        var mitAntrag = zeilen.Where(z => z.Antrag).Select(z => z.Id).Distinct().ToList();
        var antraege = mitAntrag.Count == 0 ? [] : await db.Antraege.AsNoTracking().Where(x => x.Status == AenderungsantragEintrag.Offen && mitAntrag.Contains(x.AuftragId)).ToDictionaryAsync(x => x.AuftragId, ct);
        var verzug = await termine.VerzugAsync(zeilen.Select(z => z.Termin), heute, ct);
        List<Verzugslage> l = [];
        foreach (var a in zeilen.GroupBy(z => z.Id))
        {
            var erste = a.First();
            // Ein Antrag, den der Vertrieb gerade erst eingetragen hat, ist noch niemandes Aufgabe.
            var andere = antraege.GetValueOrDefault(a.Key) is { } x && (x.WartetAuf != Wartestelle.Vertrieb || (x.StandVon ?? x.FreigabeVon) is not null);
            var vorbei = a.Where(z => z.Termin < stichtag).ToList();
            var betroffen = vorbei.Count > 0 ? vorbei : [.. a];
            var hindernis = a.Any(z => z.Halt) ? "Der Auftrag steht auf Halt." : a.Any(z => z.Sperre) ? "Der Kunde ist gesperrt." : a.Any(z => z.Antrag) ? "Eine Änderung ist noch nicht bestätigt." : null;
            var stelle = Rueckstandsregel.Stelle(vorbei.Count == 0 ? 0 : vorbei.Max(z => verzug.GetValueOrDefault(z.Termin)), hindernis is not null, andere);
            if (stelle != Terminstelle.Keine)
            {
                l.Add(new(erste.Nummer, erste.Kunde, erste.BetreuerId, stelle, vorbei.Count > 0, [.. betroffen.Select(z => z.Position).Distinct().Order()], betroffen.Min(z => z.Termin), betroffen.Max(z => z.Termin), hindernis));
            }
        }
        return l;
    }

    /// <summary>„Position 1 und 3, zugesagt zum 12.03.2027.“ Kein Verzug in Tagen: Der Text wäre morgen falsch.</summary>
    public static string Was(Verzugslage t) =>
        $"{t.Kunde}. Position {string.Join(", ", t.Positionen)}, zugesagt {(t.Aeltester == t.Juengster ? $"zum {Auftragsregeln.Tag(t.Aeltester)}" : $"ab {Auftragsregeln.Tag(t.Aeltester)}")}";
}

/// <summary>Automatik „Nach fehlenden Liefermeldungen fragen“: Am ersten Arbeitstag nach dem zugesagten Tag ist die Ware meist hinaus und nur nicht gemeldet.</summary>
internal sealed class Lieferaufgabe(Terminwaechter waechter) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("auftrag.lieferung.erinnern", "Nach fehlenden Liefermeldungen fragen",
        "Legt der Arbeitsvorbereitung am ersten Arbeitstag nach dem zugesagten Versandtag eine Aufgabe an, wenn keine Lieferung gemeldet ist.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; VA06 zeigt die Lieferungen weiter als überfällig.");

    public static Vorgangstyp Vorgangstyp { get; } = new("auftrag.lieferung.fehlt", "Lieferung melden", AuftragEintrag.Objektart, AuftragBerechtigungen.LieferungMelden, Systemrollen.Arbeitsvorbereitung)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "die Lieferung gemeldet, der Termin neu vereinbart oder der Vertrieb dran ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await waechter.LagenAsync(schluessel, ct)).Where(t => t.Stelle == Terminstelle.Lieferung).Select(t => new Aufgabensoll(t.Auftrag, $"lieferung:{t.Juengster:yyyy-MM-dd}",
            Auftragsaufgaben.Kurz($"{Terminwaechter.Was(t)}, ist nicht als geliefert gemeldet. Ist die Ware hinaus, bitte melden. Sonst geht die Aufgabe am nächsten Arbeitstag an den Vertrieb."), Bedarf: t.Aeltester))];
}

/// <summary>Automatik „Überschrittene Termine melden“: Der Betreuer spricht mit dem Kunden, bevor der anruft.</summary>
internal sealed class Terminaufgabe(Terminwaechter waechter) : IAufgabenquelle
{
    public static AutomatikDefinition Definition { get; } = new("auftrag.termin.melden", "Überschrittene Termine melden",
        "Legt dem Betreuer eine Aufgabe an, wenn ein zugesagter Versandtag seit zwei Arbeitstagen überschritten ist oder in den nächsten drei Arbeitstagen an Halt, Kundensperre oder einer offenen Änderung scheitert.",
        Automatikstufe.Selbsttaetig, "Ausschalten zieht die offenen Aufgaben zurück; VA06 zeigt die Lieferungen weiter als überfällig.");

    public static Vorgangstyp Vorgangstyp { get; } = new("auftrag.termin.ueberschritten", "Termin überschritten", AuftragEintrag.Objektart, AuftragBerechtigungen.Aendern, Systemrollen.Vertrieb)
    {
        FristStunden = 8,
        EskalationStunden = 0,
        ErledigtSichSobald = "geliefert oder ein neuer Termin bestätigt ist",
    };

    public string Automatik => Definition.Kennung;

    public string Typ => Vorgangstyp.Kennung;

    public async Task<IReadOnlyList<Aufgabensoll>> SollAsync(IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        [.. (await waechter.LagenAsync(schluessel, ct)).Where(t => t.Stelle == Terminstelle.Kunde).Select(t => t.Ueberschritten
            ? new Aufgabensoll(t.Auftrag, $"ueberschritten:{t.Juengster:yyyy-MM-dd}", Auftragsaufgaben.Kurz($"{Terminwaechter.Was(t)}, ist nicht vollständig geliefert.{(t.Hindernis is { } h ? $" {h}" : "")} Bitte mit dem Kunden einen neuen Termin vereinbaren."),
                Person: t.BetreuerId, Bedarf: t.Aeltester)
            : new Aufgabensoll(t.Auftrag, $"droht:{t.Aeltester:yyyy-MM-dd}", Auftragsaufgaben.Kurz($"{Terminwaechter.Was(t)}, ist so nicht zu halten. {t.Hindernis} Bitte klären oder mit dem Kunden einen neuen Termin vereinbaren."),
                Person: t.BetreuerId, Titel: "Termin in Gefahr", Bedarf: t.Aeltester))];
}
