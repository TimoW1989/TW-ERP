using Microsoft.EntityFrameworkCore;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Werkstoffangabe einer Anfrage: der Text der Zeichnung und, nur wenn er genau einen freien Werkstoff nennt, dieser Werkstoff. Sonst
/// bleibt die Zuordnung offen und es gibt Vorschläge; abgelehnt wird der Text nie.
/// </summary>
/// <param name="Text">null, wenn nichts angegeben oder die Nummer aus dem Stamm gewählt wurde.</param>
internal sealed record Werkstoffangabe(WerkstoffEintrag? Werkstoff, string? Text, IReadOnlyList<WerkstoffEintrag> Vorschlaege, string? Hinweis)
{
    public static IEnumerable<string?> Namen(WerkstoffEintrag w) => [w.Nummer, w.Werkstoffnummer, w.Bezeichnung, w.Kurzname];

    /// <summary>„C45 (1.0503)“ bzw. die Nummer allein, wenn die Bezeichnung sie schon enthält.</summary>
    public static string Klartext(WerkstoffEintrag w) => w.Bezeichnung.Contains(w.Nummer, StringComparison.OrdinalIgnoreCase) ? w.Bezeichnung : $"{w.Bezeichnung} ({w.Nummer})";

    public static async Task<Werkstoffangabe> ErkennenAsync(MaterialDbContext db, string? eingabe, CancellationToken ct)
    {
        if (WerkstoffEndpunkte.Leer(eingabe) is not { } text)
        {
            return new(null, null, [], null);
        }
        var (w, _) = await WerkstoffEndpunkte.FindeAsync(db, text, ct);
        return w is { Gesperrt: false }
            ? new(w, text == w.Nummer ? null : text, [], null)
            : new(null, text, await VorschlaegeAsync(db, text, ct), w is null ? null : $"Der Werkstoff {Klartext(w)} ist gesperrt und wird nicht zugeordnet.");
    }

    public static async Task<IReadOnlyList<WerkstoffEintrag>> VorschlaegeAsync(MaterialDbContext db, string? text, CancellationToken ct) =>
        Werkstofftext.Vorschlagen(text, await db.Werkstoffe.AsNoTracking().Where(w => !w.Gesperrt).OrderBy(w => w.Nummer).ToListAsync(ct), Namen);

    public static IReadOnlyList<Werkstoffvorschlag> Ausgabe(IEnumerable<WerkstoffEintrag> werkstoffe) => [.. werkstoffe.Select(w => new Werkstoffvorschlag(w.Nummer, w.Bezeichnung))];

    /// <summary>
    /// Meint die Angabe denselben Werkstoff im selben Zustand wie der Artikel? <paramref name="zugeordnet"/> ist der Werkstoff des
    /// Artikels, <paramref name="artikeltext"/> der Text seiner Zeichnung.
    /// </summary>
    public bool Entspricht(WerkstoffEintrag? zugeordnet, string? artikeltext)
    {
        if (zugeordnet is null)
        {
            return Werkstofftext.Gleich(Text ?? Werkstoff?.Nummer, artikeltext);
        }
        if (Werkstoff is not null && Werkstoff.Id != zugeordnet.Id)
        {
            return false;
        }
        var zustand = Text is null ? "" : Werkstofftext.Zustand(Text, Namen(zugeordnet));
        return zustand is not null && zustand == (Werkstofftext.Zustand(artikeltext, Namen(zugeordnet)) ?? "");
    }
}
