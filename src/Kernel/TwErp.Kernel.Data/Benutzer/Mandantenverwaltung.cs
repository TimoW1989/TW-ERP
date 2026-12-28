using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

/// <summary>Neuer Mandant (Nummer fest) bzw. Änderung (Name, Sperre).</summary>
public sealed record MandantEingabe(string? Nummer, string? Name, bool Gesperrt = false);

/// <summary>Anmeldeereignis für SU01 und das Anmeldeprotokoll.</summary>
public sealed record AnmeldeereignisAusgabe(Guid Id, DateTimeOffset Zeit, string Art, string Anmeldename, string? Mandant, string? Ip, bool Erfolg);

/// <summary>
/// Mandantenverwaltung (SCC4) nur für Systemverwalter: anlegen, umbenennen, sperren. Der anlegende Systemverwalter wird
/// Administrator im neuen Mandanten. Dazu die Protokolle (<c>system.protokoll.sehen</c>).
/// </summary>
public sealed class Mandantenverwaltung(IHttpContextAccessor zugriff, KernDbContext kern, BenutzerDbContext db, IMandantKontext aktiv, BerechtigungsCache cache)
{
    public static void Map(RouteGroupBuilder system)
    {
        ArgumentNullException.ThrowIfNull(system);
        // Systemverwalter ist ein Kennzeichen am Benutzer, keine Rolle: Prüfung im Endpunkt (403 sonst).
        var m = system.MapGroup("/mandantenverwaltung").ErfordertDatenbankUndMandant();
        m.MapGet("", (Mandantenverwaltung v, CancellationToken ct) => v.ListeAsync(ct)).NurAngemeldet();
        m.MapPost("", (MandantEingabe? e, Mandantenverwaltung v, CancellationToken ct) => v.AnlegenAsync(e, ct)).NurAngemeldet();
        m.MapPut("/{nummer}", (string nummer, MandantEingabe? e, Mandantenverwaltung v, CancellationToken ct) => v.AendernAsync(nummer, e, ct)).NurAngemeldet();

        system.MapGet("/protokoll", (string? modul, string? objektart, string? schluessel, string? benutzer, DateTimeOffset? von, DateTimeOffset? bis, IEnumerable<IAenderungsleser> leser, CancellationToken ct) =>
            ProtokollAsync(leser, modul, new AenderungFilter(objektart, schluessel, benutzer, von, bis), ct))
            .Berechtigung(Kernberechtigungen.ProtokollSehen).ErfordertDatenbankUndMandant();
        system.MapGet("/anmeldeprotokoll", (Guid? benutzer, Mandantenverwaltung v, CancellationToken ct) => v.AnmeldeprotokollAsync(benutzer, ct))
            .Berechtigung(Kernberechtigungen.ProtokollSehen).ErfordertDatenbankUndMandant();
    }

    private static async Task<IResult> ProtokollAsync(IEnumerable<IAenderungsleser> leser, string? modul, AenderungFilter filter, CancellationToken ct)
    {
        var alle = new List<AenderungAusgabe>();
        foreach (var l in leser.Where(l => string.IsNullOrEmpty(modul) || l.Modul == modul))
        {
            alle.AddRange(await l.LesenAsync(filter, ct));
        }
        return Results.Ok(alle.OrderByDescending(a => a.Zeit).ThenByDescending(a => a.Id).Take(filter.Anzahl).ToList());
    }

    /// <summary>Anmeldeereignisse, neueste zuerst; ohne Systemverwalter nur Benutzer des aktiven Mandanten bzw. Ereignisse dort.</summary>
    public async Task<IResult> AnmeldeprotokollAsync(Guid? benutzer, CancellationToken ct)
    {
        var abfrage = db.Anmeldeereignisse.AsNoTracking();
        if (benutzer is { } id)
        {
            abfrage = abfrage.Where(e => e.BenutzerId == id);
        }
        if (await IchAsync(ct) is not { Systemverwalter: true, Demo: false })
        {
            var mandant = aktiv.Nummer;
            var eigene = db.BenutzerMandanten.Where(x => x.MandantNummer == mandant).Select(x => x.BenutzerId);
            abfrage = abfrage.Where(e => e.MandantNummer == mandant || (e.BenutzerId != null && eigene.Contains(e.BenutzerId.Value)));
        }
        var liste = await abfrage.OrderByDescending(e => e.Zeit).Take(200)
            .Select(e => new AnmeldeereignisAusgabe(e.Id, e.Zeit, e.Art, e.Anmeldename, e.MandantNummer, e.Ip, e.Erfolg))
            .ToListAsync(ct);
        return Results.Ok(liste);
    }

    public async Task<IResult> ListeAsync(CancellationToken ct)
    {
        if (await IchAsync(ct) is not { Systemverwalter: true } ich)
        {
            return NurSystemverwalter();
        }
        var alle = await kern.Mandanten.AsNoTracking().Where(m => m.IstDemo || !ich.Demo).OrderBy(m => m.Nummer).ToListAsync(ct);
        return Results.Ok(alle.Select(m => new MandantInfo(m.Nummer, m.Name, m.IstDemo, m.Gesperrt)).ToList());
    }

    public async Task<IResult> AnlegenAsync(MandantEingabe? e, CancellationToken ct)
    {
        if (await HindernisAsync(ct) is { } hindernis)
        {
            return hindernis;
        }
        var nummer = e?.Nummer?.Trim() ?? "";
        var fehler = Pruefe(e);
        if (!MandantKontext.IstGueltig(nummer))
        {
            fehler["nummer"] = "Nummer: 1 bis 10 Ziffern oder Buchstaben.";
        }
        else if (await kern.Mandanten.AnyAsync(m => m.Nummer == nummer, ct))
        {
            fehler["nummer"] = $"Den Mandanten {nummer} gibt es schon.";
        }
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder("Mandant ungültig", fehler);
        }
        var eintrag = new MandantEintrag { Nummer = nummer, Name = e!.Name!.Trim(), Gesperrt = e.Gesperrt };
        kern.Mandanten.Add(eintrag);
        await kern.SaveChangesAsync(ct);

        // Der anlegende Systemverwalter wird Administrator im neuen Mandanten, damit er dorthin wechseln kann.
        var ich = await IchAsync(ct);
        var admin = await db.Rollen.SingleAsync(r => r.Mitgeliefert && r.Name == Systemrollen.Administrator, ct);
        ich!.Mandanten.Add(new BenutzerMandant { BenutzerId = ich.Id, MandantNummer = nummer });
        ich.Rollen.Add(new BenutzerRolle { BenutzerId = ich.Id, MandantNummer = nummer, RolleId = admin.Id, Rolle = admin });
        await db.SaveChangesAsync(ct);
        cache.Leeren();
        return Results.Created($"/api/system/mandantenverwaltung/{nummer}", new MandantInfo(eintrag.Nummer, eintrag.Name, eintrag.IstDemo, eintrag.Gesperrt));
    }

    public async Task<IResult> AendernAsync(string nummer, MandantEingabe? e, CancellationToken ct)
    {
        if (await HindernisAsync(ct) is { } hindernis)
        {
            return hindernis;
        }
        var eintrag = await kern.Mandanten.FirstOrDefaultAsync(m => m.Nummer == nummer, ct);
        if (eintrag is null)
        {
            return Results.Problem(title: "Mandant unbekannt", detail: $"Mandant {nummer} ist nicht angelegt.", statusCode: StatusCodes.Status404NotFound);
        }
        var fehler = Pruefe(e);
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder("Mandant ungültig", fehler);
        }
        if (e!.Gesperrt && nummer == aktiv.Nummer)
        {
            return Results.Problem(title: "Nicht erlaubt", detail: "Den Mandanten, in dem Sie gerade arbeiten, können Sie nicht sperren. Erst in einen anderen Mandanten wechseln.", statusCode: StatusCodes.Status409Conflict);
        }
        eintrag.Name = e.Name!.Trim();
        eintrag.Gesperrt = e.Gesperrt;
        await kern.SaveChangesAsync(ct);
        cache.Leeren();
        return Results.Ok(new MandantInfo(eintrag.Nummer, eintrag.Name, eintrag.IstDemo, eintrag.Gesperrt));
    }

    private static Dictionary<string, string> Pruefe(MandantEingabe? e)
    {
        var fehler = new Dictionary<string, string>();
        var name = e?.Name?.Trim() ?? "";
        if (name.Length is 0 or > 200)
        {
            fehler["name"] = "Name angeben (bis 200 Zeichen).";
        }
        return fehler;
    }

    private async Task<BenutzerEintrag?> IchAsync(CancellationToken ct) =>
        Guid.TryParse(zugriff.HttpContext?.User.FindFirst(TwClaims.Benutzer)?.Value, out var id) && zugriff.HttpContext?.User.Identity?.AuthenticationType == Anmeldeschemas.Cookie
            ? await db.Benutzer.Include(b => b.Mandanten).Include(b => b.Rollen).FirstOrDefaultAsync(b => b.Id == id && b.Aktiv, ct)
            : null;

    /// <summary>Warum der Angemeldete keine Mandanten ändert; null = er darf.</summary>
    private async Task<IResult?> HindernisAsync(CancellationToken ct) => await IchAsync(ct) switch
    {
        { Systemverwalter: true, Demo: false } => null,
        { Systemverwalter: true } => Results.Problem(title: "Keine Berechtigung", detail: Demobenutzer.Sperre, statusCode: StatusCodes.Status403Forbidden),
        _ => NurSystemverwalter(),
    };

    private static IResult NurSystemverwalter() => Results.Problem(
        title: "Keine Berechtigung",
        detail: "Mandanten verwaltet nur ein Systemverwalter.",
        statusCode: StatusCodes.Status403Forbidden,
        extensions: new Dictionary<string, object?> { ["berechtigung"] = "systemverwalter" });
}
