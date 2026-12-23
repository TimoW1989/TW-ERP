using Microsoft.EntityFrameworkCore;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;
using TwErp.Kernel.Data;

namespace TwErp.Dms.Persistenz;

/// <summary>
/// Gelernte Lage eines Feldes auf den Zeichnungen eines Kunden (<see cref="Schriftfeldlage"/>). Der Kunde ist ein Text wie am Vorgang, kein
/// Verweis (Leitplanke T5). Kein fachlicher Stammsatz, sondern eine Zählung aus Bestätigungen: Sie ändert kein Objekt und steht deshalb nicht
/// im Änderungsprotokoll; verwerfen lässt sie sich je Kunde.
/// </summary>
internal sealed class SchriftfeldvorlageEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Kunde { get; set; } = "";

    public Zeichnungsfeld Feld { get; set; }

    public Blattecke Ecke { get; set; }

    /// <summary>Abstand von der Ecke in mm.</summary>
    public decimal X { get; set; }

    public decimal Y { get; set; }

    public int Bestaetigt { get; set; }

    public DateTimeOffset ZuletztAm { get; set; }
}

/// <summary>Dokumentversion, aus der für den Kunden schon gelernt wurde; jede zählt einmal.</summary>
internal sealed class SchriftfeldbestaetigungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Kunde { get; set; } = "";

    public Guid DokumentId { get; set; }

    public int Version { get; set; }

    public DateTimeOffset Am { get; set; }
}

internal static class Schriftfeldmodell
{
    public const int KundeMaxLaenge = 100;

    public static void MitSchriftfeldvorlagen(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SchriftfeldvorlageEintrag>(v =>
        {
            v.ToTable("schriftfeldvorlage");
            v.HasKey(x => x.Id);
            v.Property(x => x.Kunde).HasMaxLength(KundeMaxLaenge).IsRequired();
            v.Property(x => x.Feld).HasConversion<string>().HasMaxLength(20);
            v.Property(x => x.Ecke).HasConversion<string>().HasMaxLength(12);
            v.Property(x => x.X).HasPrecision(7, 1);
            v.Property(x => x.Y).HasPrecision(7, 1);
            v.HasIndex(x => new { x.MandantNummer, x.Kunde });
        });
        modelBuilder.Entity<SchriftfeldbestaetigungEintrag>(b =>
        {
            b.ToTable("schriftfeldbestaetigung");
            b.HasKey(x => x.Id);
            b.Property(x => x.Kunde).HasMaxLength(KundeMaxLaenge).IsRequired();
            b.HasIndex(x => new { x.MandantNummer, x.Kunde, x.DokumentId, x.Version }).IsUnique();
        });
    }
}

/// <summary>Liest und lernt Vorlagen je Kunde.</summary>
internal sealed class Schriftfeldvorlagen(DmsDbContext db, TimeProvider zeit)
{
    /// <param name="kunde">Aus <see cref="Vorlagenregeln.Kundenschluessel"/>.</param>
    public async Task<IReadOnlyList<Schriftfeldlage>> ZuAsync(string kunde, CancellationToken ct) =>
        [.. (await db.Schriftfeldvorlagen.AsNoTracking().Where(v => v.Kunde == kunde).ToListAsync(ct)).Select(Lage)];

    private static Schriftfeldlage Lage(SchriftfeldvorlageEintrag v) => new(v.Feld, v.Ecke, (double)v.X, (double)v.Y, v.Bestaetigt);

    public async Task LernenAsync(string kunde, Dokumentverweis dokument, IReadOnlyList<Schriftfeldlage> beobachtet, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zwei Bestätigungen zum selben Kunden nacheinander, damit keine Zählung verloren geht.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "schriftfeld", kunde)}, 0))", ct);
        if (await db.Schriftfeldbestaetigungen.AnyAsync(b => b.Kunde == kunde && b.DokumentId == dokument.Dokument && b.Version == dokument.Version, ct))
        {
            return;
        }
        var jetzt = zeit.GetUtcNow();
        var eintraege = await db.Schriftfeldvorlagen.Where(v => v.Kunde == kunde).ToListAsync(ct);
        var vorher = eintraege.Select(e => (Eintrag: e, Lage: Lage(e))).ToList();
        IReadOnlyList<Schriftfeldlage> lagen = [.. vorher.Select(v => v.Lage)];
        foreach (var neu in beobachtet)
        {
            lagen = Vorlagenregeln.Lernen(lagen, neu);
        }
        // Unveränderte Zeilen bleiben, geänderte ersetzen ihre Vorgängerin.
        foreach (var (eintrag, lage) in vorher.Where(v => !lagen.Contains(v.Lage)))
        {
            db.Schriftfeldvorlagen.Remove(eintrag);
        }
        foreach (var lage in lagen.Where(l => !vorher.Any(v => v.Lage == l)))
        {
            db.Schriftfeldvorlagen.Add(new() { Kunde = kunde, Feld = lage.Feld, Ecke = lage.Ecke, X = (decimal)lage.X, Y = (decimal)lage.Y, Bestaetigt = lage.Bestaetigt, ZuletztAm = jetzt });
        }
        db.Schriftfeldbestaetigungen.Add(new() { Kunde = kunde, DokumentId = dokument.Dokument, Version = dokument.Version, Am = jetzt });
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
    }

    public async Task VergessenAsync(string kunde, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.Schriftfeldvorlagen.Where(v => v.Kunde == kunde).ExecuteDeleteAsync(ct);
        await db.Schriftfeldbestaetigungen.Where(b => b.Kunde == kunde).ExecuteDeleteAsync(ct);
        await transaktion.CommitAsync(ct);
    }
}
