using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Pdf;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;

namespace TwErp.Druck.Persistenz;

/// <summary>Beleg mit dem Briefkopf des angemeldeten Mandanten; Rechnen und Schreiben ohne offene Verbindung.</summary>
internal sealed class Belegdruck(DruckDbContext db, IZaehleinheiten zaehleinheiten) : IBelegdruck
{
    public async Task<Druckergebnis> ErzeugenAsync(Beleg beleg, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(beleg);
        var kopf = await db.Briefkoepfe.AsNoTracking().FirstOrDefaultAsync(ct);
        var logo = await db.Logos.AsNoTracking().FirstOrDefaultAsync(ct);
        var einheiten = (await zaehleinheiten.AlleAsync(ct)).ToDictionary(z => z.Kennung, z => z.Bezeichnung, StringComparer.OrdinalIgnoreCase);
        return Erzeugen(beleg, kopf?.Fuer(beleg.Sprache, logo), einheiten);
    }

    /// <summary>Ohne Briefkopf gibt es keinen endgültigen Beleg; Entwurf und Muster zeigen die Lücke.</summary>
    internal static Druckergebnis Erzeugen(Beleg beleg, Briefkopf? kopf, IReadOnlyDictionary<string, string> zaehleinheiten)
    {
        var fehler = Belegpruefung.Pruefe(beleg);
        if (kopf is null && beleg.Zustand == Belegzustand.Endgueltig)
        {
            fehler = [.. fehler, "Der Briefkopf fehlt. Er wird unter OVT1 gepflegt."];
        }
        if (fehler.Count > 0)
        {
            return new(null, null, 0, [], fehler);
        }
        var (seiten, titel, hinweise) = Belegaufbau.Anordnen(beleg, kopf ?? new("[Briefkopf fehlt, OVT1]", null, null, [], null), zaehleinheiten);
        if (kopf is null)
        {
            hinweise = [.. hinweise, "Der Briefkopf fehlt. Er wird unter OVT1 gepflegt."];
        }
        var pdf = Belegschreiber.Schreiben(seiten, titel, kopf?.Logo);
        return new(pdf, Convert.ToHexStringLower(SHA256.HashData(pdf)), seiten.Count, hinweise, []);
    }
}

internal sealed class Belegtexte(DruckDbContext db) : IBelegtexte
{
    public async Task<IReadOnlyList<Belegtext>> PassendeAsync(Belegart art, Textplatz platz, Belegsprache sprache, string? partner, Belegtextwerte werte, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(werte);
        var alle = await db.Textbausteine.AsNoTracking()
            .Where(t => t.Belegart == art && t.Platz == platz && t.Sprache == sprache && (t.Partner == null || t.Partner == partner))
            .OrderBy(t => t.Kennung).ToListAsync(ct);
        var vorgabe = alle.Find(t => t.Vorgabe && t.Partner != null) ?? alle.Find(t => t.Vorgabe);
        return [.. alle.OrderByDescending(t => t == vorgabe).ThenByDescending(t => t.Partner != null).Select(t =>
        {
            var (text, fehlend) = Platzhalter.Fuellen(t.Text, werte, sprache);
            return new Belegtext(t.Kennung, t.Bezeichnung, text, t == vorgabe, fehlend);
        })];
    }
}

/// <summary>Textbausteine für einen Kunden sind eine Verwendung des Partners; Freitexte gibt es hier nicht.</summary>
internal sealed class DruckPartnerbezug(DruckDbContext db) : IPartnerbezug
{
    public string Modul => DruckModule.Kennung;

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> VerwendungAsync(IReadOnlyCollection<string> partnernummern, CancellationToken ct = default) =>
        (await db.Textbausteine.Where(t => t.Partner != null && partnernummern.Contains(t.Partner)).GroupBy(t => t.Partner!).Select(g => new { g.Key, Anzahl = g.Count() }).ToListAsync(ct))
        .ToDictionary(g => g.Key, IReadOnlyList<string> (g) => [g.Anzahl == 1 ? "1 Textbaustein" : $"{g.Anzahl} Textbausteine"], StringComparer.Ordinal);

    public Task<IReadOnlyList<Partnerfreitext>> FreitexteAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerfreitext>>([]);

    public Task<IReadOnlyList<Partnerkonflikt>> PruefenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Partnerkonflikt>>([]);

    public Task<int> ZuordnenAsync(IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct = default) => Task.FromResult(0);

    public Task<int> ZuruecknehmenAsync(Guid lauf, CancellationToken ct = default) => Task.FromResult(0);
}
