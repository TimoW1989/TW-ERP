using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

/// <summary><see cref="IBenutzerverzeichnis"/> aus dem Schema <c>benutzer</c>.</summary>
internal sealed class Benutzerverzeichnis(BenutzerDbContext db, IMandantKontext mandant, IHttpContextAccessor http, Berechtigungskatalog katalog) : IBenutzerverzeichnis
{
    public async Task<IReadOnlyList<string>> MeineRollenAsync(CancellationToken ct = default)
    {
        var principal = http.HttpContext?.User;
        if (principal?.Identity is not { IsAuthenticated: true } identitaet)
        {
            return [];
        }
        if (Anmeldeschemas.BringtBerechtigungenMit(identitaet.AuthenticationType))
        {
            return [.. principal.FindAll(TwClaims.Rolle).Select(c => c.Value)];
        }
        if (!Guid.TryParse(principal.FindFirst(TwClaims.Benutzer)?.Value, out var id))
        {
            return [];
        }
        var nummer = mandant.Nummer;
        return await db.BenutzerRollen.AsNoTracking().Where(r => r.BenutzerId == id && r.MandantNummer == nummer).Select(r => r.Rolle!.Name).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Rolleninfo>> RollenAsync(CancellationToken ct = default)
    {
        var rollen = await db.Rollen.AsNoTracking().OrderBy(r => r.Name)
            .Select(r => new { r.Name, r.Mitgeliefert, Schluessel = r.Berechtigungen.Select(b => b.Schluessel).ToList() }).ToListAsync(ct);
        return [.. rollen.Select(r => new Rolleninfo(r.Name,
            r.Mitgeliefert && r.Name == Systemrollen.Administrator ? katalog.Rolle(r.Name) : r.Schluessel.Where(katalog.Enthaelt).ToHashSet(StringComparer.Ordinal)))];
    }

    public async Task<IReadOnlyList<Personeninfo>> PersonenAsync(CancellationToken ct = default)
    {
        var nummer = mandant.Nummer;
        var personen = await db.Benutzer.AsNoTracking().Where(b => b.Aktiv && b.Mandanten.Any(m => m.MandantNummer == nummer)).OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new { b.Id, b.Name, b.UserName, b.Telefon, b.Email, Rollen = b.Rollen.Where(r => r.MandantNummer == nummer).Select(r => r.Rolle!.Name).ToList() }).ToListAsync(ct);
        return [.. personen.Select(p => new Personeninfo(p.Id, p.Name, p.Rollen) { Anmeldename = p.UserName ?? "", Telefon = p.Telefon, EMail = p.Email })];
    }
}
