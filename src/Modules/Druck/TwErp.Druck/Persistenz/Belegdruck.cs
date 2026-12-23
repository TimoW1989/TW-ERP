using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Druck.Pdf;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Tenancy;

namespace TwErp.Druck.Persistenz;

/// <summary>Was der Beleg vom Mandanten braucht.</summary>
internal sealed record Absender(Firmendaten Firma, IReadOnlyList<Bank> Banken, Vorlage Vorlage, Logo? Logo)
{
    public static Absender Leer { get; } = new(Firmendaten.Leer, [], new(), null);
}

/// <summary>Beleg mit den Firmendaten des angemeldeten Mandanten; Rechnen und Schreiben ohne offene Verbindung.</summary>
internal sealed class Belegdruck(DruckDbContext db, IZaehleinheiten zaehleinheiten, UmgebungOptionen umgebung, IMandantKontext mandant, IMandantVerzeichnis mandanten) : IBelegdruck
{
    public async Task<Druckergebnis> ErzeugenAsync(Beleg beleg, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(beleg);
        var firma = await db.Firmen.AsNoTracking().Include(f => f.Vertretung).FirstOrDefaultAsync(ct);
        var banken = await db.Banken.AsNoTracking().ToListAsync(ct);
        var kopf = await db.Briefkoepfe.AsNoTracking().FirstOrDefaultAsync(ct);
        var logo = await db.Logos.AsNoTracking().FirstOrDefaultAsync(ct);
        var einheiten = (await zaehleinheiten.AlleAsync(ct)).ToDictionary(z => z.Kennung, z => z.Bezeichnung, StringComparer.OrdinalIgnoreCase);
        var demo = Demobeleg.Gilt(umgebung, await mandanten.FindeAsync(mandant.Nummer, ct));
        return Erzeugen(beleg, new(firma?.Daten() ?? Firmendaten.Leer, banken.ConvertAll(b => b.Daten()), kopf?.Vorlage() ?? new(), logo?.Logo()), einheiten, demo);
    }

    /// <summary>Fehlen Pflichtangaben, gibt es keinen endgültigen Beleg; Entwurf und Muster gehen weiter und melden sie als Hinweis.</summary>
    internal static Druckergebnis Erzeugen(Beleg beleg, Absender absender, IReadOnlyDictionary<string, string> zaehleinheiten, bool demo)
    {
        var fehler = Belegpruefung.Pruefe(beleg);
        var stoff = new Pruefstoff(absender.Firma, absender.Banken.Any(b => b.Gilt(beleg.Datum)), beleg);
        var offen = Pruefliste.Offen(beleg.Art, stoff);
        IReadOnlyList<FehlendeAngabe> fehlend = [.. offen.Where(p => p.Stufe == Pruefstufe.Pflicht).Select(p => Pruefliste.AlsFehlend(p, stoff.Regel)), .. Pruefliste.OffeneZuschnitte(beleg)];
        IReadOnlyList<string> luecken = [.. fehlend.Select(f => $"Es fehlt: {f.Bezeichnung} ({f.Grundlage}){(f.Sprungziel is null ? "" : $", Pflege unter {Pruefliste.Tcode}")}.")];
        IReadOnlyList<string> empfehlungen = [.. offen.Where(p => p.Stufe == Pruefstufe.Hinweis).Select(p => $"Nicht angegeben: {p.Text(stoff.Regel)} ({p.Grundlage(stoff.Regel)})."),
            .. beleg.Positionen.Where(p => p.Zuschnitt is { } z && string.IsNullOrWhiteSpace(z.Kanten)).Take(1).Select(p => $"Nicht angegeben: Kanten des Zuschnitts in Position {p.Nummer}.")];
        if (beleg.Zustand == Belegzustand.Endgueltig)
        {
            fehler = [.. fehler, .. luecken];
        }
        else
        {
            empfehlungen = [.. luecken, .. empfehlungen];
        }
        if (fehler.Count > 0)
        {
            return new(null, null, 0, empfehlungen, fehler) { Demobeleg = demo, Fehlend = fehlend };
        }
        var kopf = Belegfuss.Briefkopf(absender.Firma, absender.Banken, absender.Vorlage, absender.Logo, beleg);
        var (seiten, titel, hinweise) = Belegaufbau.Anordnen(beleg, kopf, zaehleinheiten, demo);
        var pdf = Belegschreiber.Schreiben(seiten, titel, kopf.Logo, demo);
        return new(pdf, Convert.ToHexStringLower(SHA256.HashData(pdf)), seiten.Count, [.. hinweise, .. empfehlungen], []) { Demobeleg = demo, Dateiname = Demobeleg.Dateiname(beleg, demo), Fehlend = fehlend };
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
