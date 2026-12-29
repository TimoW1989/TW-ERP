using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Persistenz.Baugruppen;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Vertrag <see cref="IArbeitsplanAuskunft"/>: das Mengengerüst freigegebener Versionen, ohne einen einzigen Euro.</summary>
internal sealed class ArbeitsplanAuskunft(KalkulationDbContext db) : IArbeitsplanAuskunft
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public async Task<Arbeitsplan?> LesenAsync(int kalkulation, int version, CancellationToken ct = default) =>
        await db.Kalkulationen.AsNoTracking().MitZeilen().FirstOrDefaultAsync(k => k.Nummer == kalkulation && k.Versionsnummer == version
            && (k.Status == Versionsstatus.Freigegeben || k.Status == Versionsstatus.Abgeloest), ct) is { } k ? Plan(k) : null;

    public async Task<Arbeitsplan?> ZuArtikelAsync(string artikel, string? index, CancellationToken ct = default) =>
        await db.Kalkulationen.AsNoTracking().MitZeilen().Where(k => k.Status == Versionsstatus.Freigegeben && k.Artikel == artikel && (index == null || k.Zeichnungsindex == index))
            .OrderByDescending(k => k.FreigegebenAm).ThenByDescending(k => k.Nummer).FirstOrDefaultAsync(ct) is { } k ? Plan(k) : null;

    private static Arbeitsplan Plan(KalkulationEintrag k) => Plan(k.Nummer, k.Versionsnummer, k.ZuAuftrag());

    internal static Arbeitsplan Plan(int nummer, int version, Kalkulationsauftrag a)
    {
        var jeZuschnitt = Materialrechnung.TeileJeZuschnitt(a.Materialpositionen) ?? 1;
        return new(nummer, version, a.Bezeichnung, a.Teil?.Artikel, a.Teil?.Index, a.Teil?.Zeichnungsnummer, a.Einstellteile, a.AusschussProzent,
            [.. a.Arbeitsgaenge.Select((g, i) => Gang(g, i + 1, jeZuschnitt))],
            [.. (a.Materialpositionen ?? []).Select((m, i) => Material(m, i + 1))],
            [.. (a.Unterteile ?? []).Select(u => new Planunterteil(u.Nummer, u.Versionsnummer, u.Auftrag?.Bezeichnung ?? u.Kennung(), u.Auftrag?.Teil?.Artikel, u.Auftrag?.Teil?.Index, u.Menge))]);
    }

    private static Plangang Gang(Arbeitsgang g, int zeile, int jeZuschnitt) => g.Fremd is { } f
        ? new(zeile, g.Nummer, g.Bezeichnung, null, 0m, 0m, Planzeitbezug.JeTeil, 1, 0m, true, f.LieferzeitAt, [])
        : new(zeile, g.Nummer, g.Bezeichnung, g.Arbeitsplatz, g.RuestzeitMin, g.StueckzeitMin, g.Zeitbezug switch
        {
            Zeitbezug.JeZuschnitt => Planzeitbezug.JeZuschnitt,
            Zeitbezug.JeAufspannung => Planzeitbezug.JeAufspannung,
            _ => Planzeitbezug.JeTeil,
        }, g.Zeitbezug switch
        {
            Zeitbezug.JeZuschnitt => jeZuschnitt,
            Zeitbezug.JeAufspannung => g.TeileJeAufspannung ?? 1,
            _ => 1,
        }, g.Bedienanteil, false, null, [.. (g.Detail?.Aufspannungen ?? []).SelectMany(s => s.Elemente).Select(e => e.Werkzeug?.Trim()).Where(w => !string.IsNullOrEmpty(w)).Select(w => w!).Distinct(StringComparer.OrdinalIgnoreCase)]);

    private static Planmaterial Material(Materialposition m, int zeile)
    {
        var zuschnitt = m.Art == Materialart.Zuschnitt;
        List<decimal?> masse = m.IstFlach ? [m.Laenge, m.Breite, m.Mass1] : [m.Mass1, m.Mass2, m.Mass3, m.Laenge];
        var text = string.Join(" × ", masse.OfType<decimal>().Select(x => x.ToString("0.###", De)));
        return new(zeile, m.Bezeichnung, m.Artikel, m.Werkstoff, zuschnitt && text.Length > 0 ? $"{text} mm" : null, zuschnitt ? m.TeileJeZuschnitt : null, zuschnitt ? m.KgJeZuschnitt : null,
            zuschnitt ? 0m : m.MengeJeTeil, m.Einheit, m.VerschnittProzent, m.Beigestellt);
    }
}
