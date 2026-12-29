using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Vorschlag für den Versandtag und Zusagen (Konzept Auftrag, 6). Rechnet mit dem Betriebskalender, ohne ihn Montag bis Freitag.</summary>
internal sealed class Termindienst(AuftragDbContext db, IServiceProvider dienste)
{
    private EinstellungEintrag? _einstellung;

    private IBetriebskalender? Kalender => dienste.GetService<IBetriebskalender>();

    public async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => _einstellung ??= await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    /// <summary>Wer die Freigabegrenzen zuletzt geändert hat, aus dem Änderungsprotokoll; null = sie stehen wie ab Werk.</summary>
    public async Task<Grenzenstand?> GrenzenstandAsync(CancellationToken ct)
    {
        var mandant = db.MandantNummer;
        var zeilen = await db.Aenderungen.AsNoTracking().Where(x => x.MandantNummer == mandant && x.Objektart == "Auftragseinstellung").OrderByDescending(x => x.Zeit).ThenByDescending(x => x.Id)
            .Select(x => new { x.BenutzerName, x.Zeit, x.Aenderungen }).Take(200).ToListAsync(ct);
        return zeilen.FirstOrDefault(x => (Auftragsjson.Lies<List<AenderungFeld>>(x.Aenderungen) ?? []).Exists(Grenze)) is { } z ? new(z.BenutzerName, z.Zeit) : null;

        // Beim ersten Sichern stehen alle Werte im Protokoll, auch die ab Werk.
        static bool Grenze(AenderungFeld f) => f.Feld switch
        {
            nameof(EinstellungEintrag.FreigabeProzent) => f.Alt is not null || !Gleich(f.Neu, Freigabegrenzen.AbWerk.Prozent),
            nameof(EinstellungEintrag.FreigabeFreiEuro) => f.Alt is not null || !Gleich(f.Neu, Freigabegrenzen.AbWerk.FreiEuro),
            _ => false,
        };
        static bool Gleich(string? text, decimal wert) => decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var w) && w == wert;
    }

    public async Task<bool> ArbeitstagAsync(DateOnly tag, CancellationToken ct) => Kalender is { } k ? await k.IstArbeitstagAsync(tag, ct) : Terminregel.MontagBisFreitag(tag, 0) == tag;

    /// <summary>Lieferzeit in Arbeitstagen: eigene oder Vorgabe, dazu die Tage einer Fremdleistung; null = keine bekannt.</summary>
    public async Task<int?> LieferzeitAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct) =>
        (p.LieferzeitAt ?? (await EinstellungAsync(ct)).Lieferzeit(p.Art)) + (a.Klaerung(p, Klaerungsart.Fremdleistung)?.Tage ?? 0);

    /// <summary>Frühester Versandtag, wenn der Auftrag an diesem Tag bestätigt wird; null, solange Lieferzeit oder beigestelltes Material fehlt.</summary>
    public async Task<DateOnly?> FruehesterAsync(AuftragEintrag a, PositionEintrag p, DateOnly bestaetigung, CancellationToken ct)
    {
        if (await LieferzeitAsync(a, p, ct) is not { } tage || Terminregel.Starttag(bestaetigung, p.Beistellung, p.Materialeingang ?? a.Klaerung(p, Klaerungsart.Beistellung)?.Tag) is not { } ab)
        {
            return null;
        }
        return Kalender is { } k ? await k.ArbeitstagAsync(ab, tage, ct) : Terminregel.MontagBisFreitag(ab, tage);
    }

    /// <summary>Lieferzeit zählt ab Eingang des beigestellten Materials, das noch fehlt: Dann nennt der Beleg Arbeitstage statt eines Datums.</summary>
    public static bool NachMaterialeingang(PositionEintrag p) => p is { Beistellung: true, Materialeingang: null, LieferzeitAt: not null };

    /// <summary>Tag, an dem der Vertrieb mit der Bestätigung selbst zusagt; null, wenn die Arbeitsvorbereitung zusagen muss.</summary>
    public async Task<DateOnly?> SelbstzusageAsync(AuftragEintrag a, PositionEintrag p, EinteilungEintrag t, DateOnly heute, CancellationToken ct)
    {
        if (!(await EinstellungAsync(ct)).Selbst(p.Art) || await FruehesterAsync(a, p, heute, ct) is not { } fruehester)
        {
            return null;
        }
        return await VorschlagAsync(fruehester, t.Wunschtermin, ct);
    }

    /// <summary>Wunsch des Kunden, aber nie früher als möglich und immer ein Arbeitstag: Ein Wunsch am Samstag wird der nächste Arbeitstag.</summary>
    public async Task<DateOnly> VorschlagAsync(DateOnly fruehester, DateOnly? wunsch, CancellationToken ct)
    {
        var tag = Terminregel.Selbstzusage(fruehester, wunsch);
        return Kalender is { } k ? await k.ArbeitstagAsync(tag, 0, ct) : Terminregel.MontagBisFreitag(tag, 0);
    }

    /// <summary>Setzt oder löscht den zugesagten Termin und hält den Wechsel in der Terminhistorie fest.</summary>
    public static void Setzen(AuftragEintrag a, EinteilungEintrag t, DateOnly? termin, string? grund, string von)
    {
        var jetzt = DateTimeOffset.UtcNow;
        a.Terminhistorie.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, EinteilungId = t.Id, Art = Terminart.Bestaetigt, Alt = t.BestaetigterTermin, Neu = termin, Grund = grund, Von = von, Am = jetzt });
        t.HinfaelligerTermin = termin is null ? t.HinfaelligerTermin : null;
        (t.BestaetigterTermin, t.ZugesagtVon, t.ZugesagtAm) = (termin, termin is null ? null : von, termin is null ? null : jetzt);
    }

    /// <summary>Der letzte Arbeitstag bis heute: Was davor zugesagt war und offen ist, ist überfällig (<see cref="Rueckstandsregel"/>).</summary>
    public async Task<DateOnly> StichtagAsync(DateOnly heute, CancellationToken ct)
    {
        if (Kalender is { } k)
        {
            return await k.ArbeitstagAsync(heute.AddDays(1), -1, ct);
        }
        while (Terminregel.MontagBisFreitag(heute, 0) != heute)
        {
            heute = heute.AddDays(-1);
        }
        return heute;
    }

    public async Task<DateOnly> ArbeitstagAsync(DateOnly ab, int tage, CancellationToken ct) => Kalender is { } k ? await k.ArbeitstagAsync(ab, tage, ct) : Terminregel.MontagBisFreitag(ab, tage);

    /// <summary>Verzug in Arbeitstagen je zugesagtem Tag; 0, wenn er noch nicht überschritten ist.</summary>
    public async Task<IReadOnlyDictionary<DateOnly, int>> VerzugAsync(IEnumerable<DateOnly> termine, DateOnly heute, CancellationToken ct)
    {
        var vorbei = termine.Where(t => t < heute).Distinct().ToList();
        return vorbei.Count == 0 ? new Dictionary<DateOnly, int>() : Kalender is { } k ? await k.ArbeitstageNachAsync(vorbei, heute, ct) : vorbei.ToDictionary(t => t, t => Terminregel.ArbeitstageMontagBisFreitag(t.AddDays(1), heute));
    }

    /// <summary>Zugesagte, noch nicht erledigte Lieferungen je Kalenderwoche: ein Anhaltspunkt, keine Auslastung.</summary>
    public async Task<IReadOnlyList<Wochenlast>> LastAsync(DateOnly ab, int wochen, CancellationToken ct)
    {
        var montag = ab.AddDays(-(((int)ab.DayOfWeek + 6) % 7));
        var bis = montag.AddDays(7 * wochen);
        var tage = await db.Einteilungen.AsNoTracking().Where(t => !t.Erledigt && t.BestaetigterTermin >= montag && t.BestaetigterTermin < bis).GroupBy(t => t.BestaetigterTermin!.Value).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct);
        return [.. Enumerable.Range(0, wochen).Select(i => montag.AddDays(7 * i)).Select(m => new Wochenlast(System.Globalization.ISOWeek.GetWeekOfYear(m.ToDateTime(TimeOnly.MinValue)), m, tage.Where(t => t.Key >= m && t.Key < m.AddDays(7)).Sum(t => t.Anzahl)))];
    }
}
