using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Katalog der Zahlungs- und Lieferbedingungen (OBB8) unter <c>/api/partner/bedingungen</c>.</summary>
internal static class BedingungEndpunkte
{
    private const string Was = "Bedingung";

    public static void MapBedingungen(this RouteGroupBuilder api)
    {
        api.MapGet("/bedingungen", async (PartnerDbContext db, CancellationToken ct) => Results.Ok(await AlleAsync(db, ct))).Berechtigung(PartnerBerechtigungen.KonditionenSehen);
        api.MapPost("/bedingungen", (BedingungEingabe e, PartnerDbContext db, CancellationToken ct) => SichernAsync(null, e, db, ct)).Berechtigung(PartnerBerechtigungen.BedingungAendern);
        api.MapPut("/bedingungen/{id:guid}", (Guid id, BedingungEingabe e, PartnerDbContext db, CancellationToken ct) => SichernAsync(id, e, db, ct)).Berechtigung(PartnerBerechtigungen.BedingungAendern);
        api.MapDelete("/bedingungen/{id:guid}", Loeschen).Berechtigung(PartnerBerechtigungen.BedingungAendern);
        api.MapGet("/bedingungen/{id:guid}/aenderungen", Aenderungen).Berechtigung(PartnerBerechtigungen.KonditionenSehen);
    }

    private static async Task<IReadOnlyList<BedingungAusgabe>> AlleAsync(PartnerDbContext db, CancellationToken ct)
    {
        var zahlung = await db.Partner.SelectMany(p => p.Rollen).Where(r => r.Zahlungsbedingung != null).GroupBy(r => r.Zahlungsbedingung!).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        var lieferung = await db.Partner.SelectMany(p => p.Rollen).Where(r => r.Lieferbedingung != null).GroupBy(r => r.Lieferbedingung!).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        return [.. (await db.Bedingungen.AsNoTracking().OrderByDescending(b => b.Art).ThenBy(b => b.Schluessel).ToListAsync(ct)).Select(b => new BedingungAusgabe(b.Id, b.Art, b.Schluessel, b.Bezeichnung, b.TageNetto, b.SkontoProzent,
            b.SkontoTage, b.Ort, b.Belegtext, b.BelegtextEn, b.Vorgabe, b.Gesperrt, (b.Art == BedingungEintrag.Zahlung ? zahlung : lieferung).GetValueOrDefault(b.Schluessel), b.Version))];
    }

    private static async Task<IResult> SichernAsync(Guid? id, BedingungEingabe e, PartnerDbContext db, CancellationToken ct)
    {
        var b = id is { } gesucht ? await db.Bedingungen.FirstOrDefaultAsync(x => x.Id == gesucht, ct) : null;
        if (b is null && id is { } fehlt)
        {
            return Antworten.NichtGefunden(Was, fehlt);
        }
        if (b is not null && b.Version != e.Version)
        {
            return Antworten.Konflikt(Was, b.Version);
        }
        var art = b?.Art ?? e.Art;
        var schluessel = b?.Schluessel ?? Partnerregeln.Leer(e.Schluessel)?.ToUpperInvariant();
        var fehler = Pruefe(e, art, schluessel);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var jetzt = DateTimeOffset.UtcNow;
        if (e.Vorgabe && await db.Bedingungen.FirstOrDefaultAsync(x => x.Art == art && x.Vorgabe && x.Id != id, ct) is { } bisher)
        {
            bisher.Vorgabe = false;
            bisher.GeaendertAm = jetzt;
            Antworten.NaechsteVersion(db, bisher, bisher.Version);
            if (await Antworten.SichernAsync(db, Was, ct) is { } konflikt)
            {
                return konflikt;
            }
        }
        if (b is null)
        {
            b = new BedingungEintrag { Id = Guid.CreateVersion7(), Art = art!, Schluessel = schluessel!, ErstelltAm = jetzt, Version = 1 };
            db.Bedingungen.Add(b);
        }
        else
        {
            Antworten.NaechsteVersion(db, b, e.Version);
        }
        var zahlung = art == BedingungEintrag.Zahlung;
        b.Bezeichnung = e.Bezeichnung!.Trim();
        b.TageNetto = zahlung ? e.TageNetto : null;
        b.SkontoProzent = zahlung ? e.SkontoProzent : null;
        b.SkontoTage = zahlung ? e.SkontoTage : null;
        b.Ort = zahlung ? null : Partnerregeln.Leer(e.Ort);
        b.Belegtext = Partnerregeln.Leer(e.Belegtext);
        b.BelegtextEn = Partnerregeln.Leer(e.BelegtextEn);
        b.Vorgabe = e.Vorgabe;
        b.Gesperrt = e.Gesperrt;
        b.GeaendertAm = jetzt;
        if (await Antworten.SichernAsync(db, Was, "schluessel", $"Den Schlüssel {b.Schluessel} gibt es schon.", ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok((await AlleAsync(db, ct)).Single(x => x.Id == b.Id));
    }

    private static Dictionary<string, string> Pruefe(BedingungEingabe e, string? art, string? schluessel)
    {
        var fehler = new Dictionary<string, string>();
        if (art is not (BedingungEintrag.Zahlung or BedingungEintrag.Lieferung))
        {
            fehler["art"] = "Zahlung oder Lieferung angeben.";
        }
        if (schluessel is null || schluessel.Length > Partnerregeln.SchluesselMaxLaenge || !schluessel.All(char.IsAsciiLetterOrDigit))
        {
            fehler["schluessel"] = $"Ein Schlüssel aus 1 bis {Partnerregeln.SchluesselMaxLaenge} Buchstaben und Ziffern.";
        }
        if (Partnerregeln.Leer(e.Bezeichnung) is not { Length: <= Partnerregeln.NameMaxLaenge })
        {
            fehler["bezeichnung"] = $"Die Bezeichnung fehlt oder hat mehr als {Partnerregeln.NameMaxLaenge} Zeichen.";
        }
        if (art == BedingungEintrag.Zahlung)
        {
            if (e.TageNetto is not (>= 0 and <= 365))
            {
                fehler["tageNetto"] = "Zahlungsziel von 0 bis 365 Tagen angeben.";
            }
            if ((e.SkontoProzent is null) != (e.SkontoTage is null))
            {
                fehler[e.SkontoProzent is null ? "skontoProzent" : "skontoTage"] = "Skonto braucht Prozentsatz und Tage.";
            }
            else if (e.SkontoProzent is <= 0m or > 20m)
            {
                fehler["skontoProzent"] = "Skonto von über 0 bis 20 %.";
            }
            else if (e.SkontoTage is < 0 || e.SkontoTage > e.TageNetto)
            {
                fehler["skontoTage"] = "Die Skontofrist liegt innerhalb des Zahlungsziels.";
            }
        }
        if (e.Ort?.Trim().Length > Partnerregeln.OrtMaxLaenge)
        {
            fehler["ort"] = $"Höchstens {Partnerregeln.OrtMaxLaenge} Zeichen.";
        }
        foreach (var (feld, text) in new[] { ("belegtext", e.Belegtext), ("belegtextEn", e.BelegtextEn) })
        {
            if (text?.Trim().Length > Partnerregeln.HinweisMaxLaenge)
            {
                fehler[feld] = $"Höchstens {Partnerregeln.HinweisMaxLaenge} Zeichen.";
            }
        }
        if (e is { Vorgabe: true, Gesperrt: true })
        {
            fehler["vorgabe"] = "Eine gesperrte Bedingung kann nicht die Vorgabe sein.";
        }
        return fehler;
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, PartnerDbContext db, CancellationToken ct)
    {
        var b = await db.Bedingungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (b is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != b.Version)
        {
            return Antworten.Konflikt(Was, b.Version);
        }
        var zahlung = b.Art == BedingungEintrag.Zahlung;
        var anzahl = await db.Partner.CountAsync(p => p.Rollen.Any(r => (zahlung ? r.Zahlungsbedingung : r.Lieferbedingung) == b.Schluessel), ct);
        if (anzahl > 0)
        {
            return Antworten.InVerwendung(Was, $"{b.Schluessel} steht bei {anzahl} {(anzahl == 1 ? "Partner" : "Partnern")}. Stattdessen sperren: dann wählt sie niemand mehr neu.");
        }
        db.Bedingungen.Remove(b);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, PartnerDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var b = await db.Bedingungen.Where(x => x.Id == id).Select(x => new { x.Art, x.Schluessel, x.ErstelltAm }).FirstOrDefaultAsync(ct);
        return b is null ? Antworten.NichtGefunden(Was, id) : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, $"{b.Art}/{b.Schluessel}", Von: b.ErstelltAm), rechte, ct));
    }
}
