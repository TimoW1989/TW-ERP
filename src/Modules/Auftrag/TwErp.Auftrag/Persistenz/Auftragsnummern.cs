using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Höchste vergebene Nummer für <c>SNRO</c>. Rahmen und Abrufe zählen im selben Kreis.</summary>
internal sealed class Auftragsnummernbestand(AuftragDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Auftragsregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        // Alle Nummern haben sieben Stellen, Text und Zahl ordnen also gleich.
        var hoechste = await db.Auftraege.AsNoTracking().Where(a => a.Nummer.Length == 7).MaxAsync(a => a.Nummer, ct);
        return long.TryParse(hoechste, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}

/// <summary>Befehlsfeld: Auftrag zur Nummer, sonst nach Bestellnummer, Zeichnung oder Bezeichnung.</summary>
internal sealed class Auftragsnummernsuche(AuftragDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default) =>
        await rechte.HatAsync(AuftragBerechtigungen.Sehen, ct) && await db.Auftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => new { a.Kunde, a.Art }).FirstOrDefaultAsync(ct) is { } a
            ? [new(Titel(a.Art), $"{nummer} {a.Kunde}", $"{Transaktion(a.Art, await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct))} {nummer}")]
            : [];

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(AuftragBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var aendern = await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct);
        return [.. (await Auftragsliste.Gesucht(db.Auftraege.AsNoTracking(), db, text, besteller: false).OrderByDescending(a => a.Nummer).Take(INummernsuche.HoechstensTreffer)
            .Select(a => new { a.Nummer, a.Kunde, a.Bestellnummer, a.Art }).ToListAsync(ct)).Select(a => new Nummerntreffer(Titel(a.Art), string.Join(", ", new[] { $"{a.Nummer} {a.Kunde}", a.Bestellnummer }.OfType<string>()), $"{Transaktion(a.Art, aendern)} {a.Nummer}"))];
    }

    private static string Titel(Auftragsart art) => art == Auftragsart.Rahmen ? "Rahmen" : "Auftrag";

    public static string Transaktion(Auftragsart art, bool aendern) => art == Auftragsart.Rahmen ? aendern ? "VA42" : "VA43" : aendern ? "VA02" : "VA03";
}

