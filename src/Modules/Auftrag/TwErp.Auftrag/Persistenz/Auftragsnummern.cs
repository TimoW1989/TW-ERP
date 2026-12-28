using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Höchste vergebene Nummer für <c>SNRO</c>. Rahmen und Abrufe zählen später im selben Kreis.</summary>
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
        await rechte.HatAsync(AuftragBerechtigungen.Sehen, ct) && await db.Auftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => a.Kunde).FirstOrDefaultAsync(ct) is { } kunde
            ? [new("Auftrag", $"{nummer} {kunde}", $"{(await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct) ? "VA02" : "VA03")} {nummer}")]
            : [];

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(AuftragBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var transaktion = await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct) ? "VA02" : "VA03";
        return [.. (await Auftragsliste.Gesucht(db.Auftraege.AsNoTracking(), db, text, besteller: false).OrderByDescending(a => a.Nummer).Take(INummernsuche.HoechstensTreffer)
            .Select(a => new { a.Nummer, a.Kunde, a.Bestellnummer }).ToListAsync(ct)).Select(a => new Nummerntreffer("Auftrag", string.Join(", ", new[] { $"{a.Nummer} {a.Kunde}", a.Bestellnummer }.OfType<string>()), $"{transaktion} {a.Nummer}"))];
    }
}

