using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Druck.Persistenz;

/// <summary>
/// Pflege der Firmendaten (OX02). Lesen und Sichern mit <see cref="DruckBerechtigungen.VorlageAendern"/>; eine Bankverbindung ändert nur, wer
/// zusätzlich <see cref="DruckBerechtigungen.BankverbindungAendern"/> hat.
/// </summary>
internal static class FirmenEndpunkte
{
    private const string WasFirma = "Firmendaten";
    private const string WasBank = "Bankverbindung";

    public static void MapFirmendaten(this RouteGroupBuilder api)
    {
        const string recht = DruckBerechtigungen.VorlageAendern;
        const string bankrecht = DruckBerechtigungen.BankverbindungAendern;
        api.MapGet("/firma", async (DruckDbContext db, CancellationToken ct) => Results.Ok(await FirmaAsync(db, ct))).Berechtigung(recht);
        api.MapPut("/firma", FirmaSichern).Berechtigung(recht);
        api.MapGet("/firma/aenderungen", async (DruckDbContext db, IBerechtigungen rechte, CancellationToken ct) => Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(WasFirma, FirmaEintrag.Schluesselwort), rechte, ct))).Berechtigung(recht);
        api.MapGet("/pruefliste", PrueflisteLesen).Berechtigung(recht);
        api.MapGet("/bankverbindungen", async (DruckDbContext db, CancellationToken ct) => Results.Ok(await BankenAsync(db, ct))).Berechtigung(recht);
        api.MapGet("/bankverbindungen/aenderungen", async (DruckDbContext db, IBerechtigungen rechte, CancellationToken ct) => Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(WasBank), rechte, ct))).Berechtigung(recht);
        api.MapPost("/bankverbindungen", (BankEingabe e, DruckDbContext db, CancellationToken ct) => BankSichernAsync(null, e, db, ct)).Berechtigung(bankrecht);
        api.MapPut("/bankverbindungen/{id:guid}", (Guid id, BankEingabe e, DruckDbContext db, CancellationToken ct) => BankSichernAsync(id, e, db, ct)).Berechtigung(bankrecht);
        api.MapDelete("/bankverbindungen/{id:guid}", BankLoeschen).Berechtigung(bankrecht);
    }

    // ---- Firma ----

    /// <summary>Noch nicht gepflegt: leere Felder mit Version 0, Rechtsform GmbH vorbelegt.</summary>
    private static async Task<FirmaAusgabe> FirmaAsync(DruckDbContext db, CancellationToken ct)
    {
        var f = await db.Firmen.AsNoTracking().Include(x => x.Vertretung).FirstOrDefaultAsync(ct);
        return new(f?.Daten() ?? Firmendaten.Leer, f?.Version ?? 0);
    }

    private static async Task<IResult> FirmaSichern(FirmaEingabe e, DruckDbContext db, CancellationToken ct)
    {
        if (e.Daten is not { } eingabe || !Enum.IsDefined(eingabe.Rechtsform) || eingabe.Vertretung is null || eingabe.Komplementaerin is null
            || eingabe.Vertretung.Any(v => v is null || v.Vorname is null || v.Nachname is null || !Enum.IsDefined(v.Funktion)))
        {
            return Antworten.Ungueltig(WasFirma, new Dictionary<string, string> { ["daten"] = "Die Angaben sind unvollständig übertragen." });
        }
        var daten = Firmenregeln.Bereinigen(eingabe);
        var fehler = Firmenregeln.Pruefe(daten);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(WasFirma, fehler);
        }
        var f = await db.Firmen.Include(x => x.Vertretung).FirstOrDefaultAsync(ct);
        if ((f?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(WasFirma, f?.Version);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (f is null)
        {
            f = new FirmaEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
            db.Firmen.Add(f);
        }
        else
        {
            Antworten.NaechsteVersion(db, f, e.Version);
        }
        f.Setzen(daten);
        f.GeaendertAm = jetzt;
        return await DruckEndpunkte.SichernAsync(db, WasFirma, ct) ?? Results.Ok(await FirmaAsync(db, ct));
    }

    // ---- Prüfliste ----

    /// <summary>Was je Belegart Pflicht ist und was davon mit den gesicherten Firmendaten heute fehlt.</summary>
    private static async Task<IResult> PrueflisteLesen(DruckDbContext db, CancellationToken ct)
    {
        var (firma, _) = await FirmaAsync(db, ct);
        var banken = (await db.Banken.AsNoTracking().ToListAsync(ct)).ConvertAll(b => b.Daten());
        var stoff = new Pruefstoff(firma, banken.Exists(b => b.Gilt(Betriebsuhr.Heute())), null);
        return Results.Ok(Enum.GetValues<Belegart>().Select(art => new PruefungAusgabe(
            art, Belegaufbau.Art(art, Belegsprache.De),
            [.. Pruefliste.Fuer(art, stoff.Regel).Select(p => new PruefpunktAusgabe(p.Text(stoff.Regel), p.Grundlage(stoff.Regel, art), p.Stufe, p.Feld, p.Feld is null ? null : p.Erfuellt(stoff)))])));
    }

    // ---- Bankverbindungen ----

    private static async Task<IReadOnlyList<BankAusgabe>> BankenAsync(DruckDbContext db, CancellationToken ct) =>
        [.. (await db.Banken.AsNoTracking().ToListAsync(ct)).OrderByDescending(b => b.Standard).ThenBy(b => b.Bank, StringComparer.Ordinal).ThenBy(b => b.Iban, StringComparer.Ordinal).Select(b => new BankAusgabe(b.Id, b.Daten(), b.Version))];

    /// <summary>Standard und Vorbelegung hängen an allen Bankverbindungen des Mandanten, deshalb nacheinander.</summary>
    private static Task<int> SperreAsync(DruckDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantNummer, "bankverbindung")}, 0))", ct);

    private static async Task<IResult> BankSichernAsync(Guid? id, BankEingabe e, DruckDbContext db, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        var alle = await db.Banken.ToListAsync(ct);
        var b = id is null ? null : alle.Find(x => x.Id == id);
        if (b is null && id is { } fehlt)
        {
            return Antworten.NichtGefunden(WasBank, fehlt);
        }
        if (b is not null && b.Version != e.Version)
        {
            return Antworten.Konflikt(WasBank, b.Version);
        }
        var andere = alle.Where(x => x != b).ToList();
        var daten = new Bank(
            Kennnummern.Kompakt(e.Iban) ?? "", Kennnummern.Kompakt(e.Bic), Briefkopfregeln.Leer(e.Bank) ?? "", Briefkopfregeln.Leer(e.Inhaber), Kennnummern.Kompakt(e.Waehrung) ?? "EUR",
            // Die erste ist der Standard, auch ohne Häkchen.
            e.Standard || andere.Count == 0, e.ImmerNennen, e.GueltigAb, e.GueltigBis, [.. (e.Belegarten ?? []).Where(Enum.IsDefined).Distinct().Order()]);
        var fehler = Bankregeln.Pruefe(daten, andere.ConvertAll(a => a.Daten()));
        if (b is { Standard: true } && !daten.Standard)
        {
            fehler["standard"] = "Eine Bankverbindung ist immer der Standard. Dazu eine andere zum Standard machen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(WasBank, fehler);
        }

        var jetzt = DateTimeOffset.UtcNow;
        // Zuerst den bisherigen Standard ablösen und sichern, weil der Index nur einen zulässt.
        if (daten.Standard && andere.Find(a => a.Standard) is { } bisher)
        {
            bisher.Standard = false;
            bisher.GeaendertAm = jetzt;
            Antworten.NaechsteVersion(db, bisher, bisher.Version);
            if (await Antworten.SichernAsync(db, WasBank, ct) is { } konflikt)
            {
                return konflikt;
            }
        }
        if (b is null)
        {
            b = new BankEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
            db.Banken.Add(b);
        }
        else
        {
            Antworten.NaechsteVersion(db, b, e.Version);
        }
        BankSetzen(b, daten, jetzt);
        if (await DruckEndpunkte.SichernAsync(db, WasBank, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(new BankAusgabe(b.Id, b.Daten(), b.Version));
    }

    public static void BankSetzen(BankEintrag b, Bank daten, DateTimeOffset jetzt)
    {
        (b.Iban, b.Bic, b.Bank, b.Inhaber, b.Waehrung) = (daten.Iban, daten.Bic, daten.Name, daten.Inhaber, daten.Waehrung);
        (b.Standard, b.ImmerNennen, b.GueltigAb, b.GueltigBis) = (daten.Standard, daten.ImmerNennen, daten.GueltigAb, daten.GueltigBis);
        b.Belegarten = daten.Belegarten.Count == 0 ? null : string.Join(',', daten.Belegarten);
        b.GeaendertAm = jetzt;
    }

    private static async Task<IResult> BankLoeschen(Guid id, int? version, DruckDbContext db, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await SperreAsync(db, ct);
        if (await db.Banken.FirstOrDefaultAsync(x => x.Id == id, ct) is not { } b)
        {
            return Antworten.NichtGefunden(WasBank, id);
        }
        if (version is { } v && v != b.Version)
        {
            return Antworten.Konflikt(WasBank, b.Version);
        }
        if (b.Standard && await db.Banken.AnyAsync(x => x.Id != id, ct))
        {
            return Antworten.Ungueltig(WasBank, new Dictionary<string, string> { ["standard"] = "Das ist der Standard. Zuerst eine andere Bankverbindung zum Standard machen." });
        }
        db.Banken.Remove(b);
        Aenderungsprotokoll.Hinweis(db, WasBank, b.Id.ToString(), $"Gelöscht: {b.Bank}, IBAN {b.Iban}, {b.Waehrung}");
        if (await Antworten.SichernAsync(db, WasBank, ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        return Results.NoContent();
    }
}

internal sealed record FirmaEingabe(Firmendaten? Daten, int Version);

internal sealed record FirmaAusgabe(Firmendaten Daten, int Version);

/// <param name="Feld">Feld in OX02; null, wenn die Angabe vom Beleg kommt.</param>
/// <param name="Erfuellt">null, wenn erst der Beleg es entscheidet.</param>
internal sealed record PruefpunktAusgabe(string Bezeichnung, string Grundlage, Pruefstufe Stufe, string? Feld, bool? Erfuellt);

internal sealed record PruefungAusgabe(Belegart Belegart, string Text, IReadOnlyList<PruefpunktAusgabe> Punkte);

internal sealed record BankEingabe(string? Iban, string? Bic, string? Bank, string? Inhaber, string? Waehrung, bool Standard, bool ImmerNennen, DateOnly? GueltigAb, DateOnly? GueltigBis, IReadOnlyList<Belegart>? Belegarten, int Version);

internal sealed record BankAusgabe(Guid Id, string Iban, string? Bic, string Bank, string? Inhaber, string Waehrung, bool Standard, bool ImmerNennen, DateOnly? GueltigAb, DateOnly? GueltigBis, IReadOnlyList<Belegart> Belegarten, int Version)
{
    public BankAusgabe(Guid id, Bank b, int version)
        : this(id, b.Iban, b.Bic, b.Name, b.Inhaber, b.Waehrung, b.Standard, b.ImmerNennen, b.GueltigAb, b.GueltigBis, b.Belegarten, version)
    {
    }
}
