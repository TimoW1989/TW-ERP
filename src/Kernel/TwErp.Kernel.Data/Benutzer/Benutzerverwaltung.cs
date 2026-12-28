using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

public sealed record RolleKurz(Guid Id, string Name);

public sealed record MandantZuordnung(string Nummer, IReadOnlyList<RolleKurz> Rollen);

/// <summary>Benutzer in SU01 (Liste und Einzelsatz).</summary>
public sealed record BenutzerAntwort(
    Guid Id,
    string Anmeldename,
    string Name,
    string? Email,
    bool Aktiv,
    bool Gesperrt,
    DateTimeOffset? GesperrtBis,
    bool Systemverwalter,
    bool Demo,
    bool PasswortWechselNoetig,
    DateTimeOffset? LetzteAnmeldung,
    string? StandardMandant,
    IReadOnlyList<MandantZuordnung> Mandanten,
    int Version,
    string? Telefon);

public sealed record MandantRollenEingabe(string? Nummer, IReadOnlyList<Guid>? Rollen);

/// <summary>Anlegen (mit Startpasswort) und Ändern; <paramref name="Version"/> ist die zuletzt gelesene.</summary>
public sealed record BenutzerEingabe(
    string? Anmeldename,
    string? Name,
    string? Email,
    string? Startpasswort,
    bool Aktiv = true,
    bool Systemverwalter = false,
    string? StandardMandant = null,
    IReadOnlyList<MandantRollenEingabe>? Mandanten = null,
    int Version = 0,
    string? Telefon = null);

public sealed record PasswortSetzen(string? Passwort);

public sealed record RolleZuordnung(Guid BenutzerId, string Anmeldename, string Name, string Mandant);

/// <summary>Rolle in PFCG; <see cref="Unbekannt"/> sind gespeicherte Schlüssel, die kein installiertes Modul mehr kennt.</summary>
public sealed record RolleAntwort(
    Guid Id,
    string Name,
    string Beschreibung,
    bool Mitgeliefert,
    IReadOnlyList<string> Berechtigungen,
    IReadOnlyList<string> Unbekannt,
    int Verwendungen,
    IReadOnlyList<RolleZuordnung>? Zuordnungen,
    int Version);

public sealed record RolleEingabe(string? Name, string? Beschreibung, IReadOnlyList<string>? Berechtigungen, int Version = 0);

/// <summary>
/// SU01 (Benutzer) und PFCG (Rollen) unter <c>/api/system</c>. Systemverwalter verwalten alle Benutzer; wer nur im
/// Mandanten Benutzer verwalten darf, sieht und pflegt nur Benutzer, die ausschließlich seinen Mandanten zugeordnet sind.
/// Schutzregeln: letzter Systemverwalter bzw. letzter Administrator eines Mandanten, niemand deaktiviert sich selbst.
/// </summary>
public sealed class Benutzerverwaltung(
    IHttpContextAccessor zugriff,
    BenutzerDbContext db,
    UserManager<BenutzerEintrag> benutzer,
    IMandantVerzeichnis mandanten,
    IMandantKontext aktiv,
    Berechtigungskatalog katalog,
    BerechtigungsCache cache,
    Sitzungsaenderungen sitzungen,
    TimeProvider zeit)
{
    private const string Was = "Benutzer";

    private sealed record Akteur(Guid Id, bool Systemverwalter, IReadOnlySet<string> Mandanten);

    public static void Map(RouteGroupBuilder system)
    {
        ArgumentNullException.ThrowIfNull(system);
        var b = system.MapGroup("/benutzer").ErfordertDatenbankUndMandant();
        b.MapGet("", (Benutzerverwaltung v, CancellationToken ct) => v.ListeAsync(ct)).Berechtigung(Kernberechtigungen.BenutzerSehen);
        b.MapGet("/{id:guid}", (Guid id, Benutzerverwaltung v, CancellationToken ct) => v.LesenAsync(id, ct)).Berechtigung(Kernberechtigungen.BenutzerSehen);
        b.MapPost("", (BenutzerEingabe? e, Benutzerverwaltung v, CancellationToken ct) => v.AnlegenAsync(e, ct)).Berechtigung(Kernberechtigungen.BenutzerAnlegen);
        b.MapPut("/{id:guid}", (Guid id, BenutzerEingabe? e, Benutzerverwaltung v, CancellationToken ct) => v.AendernAsync(id, e, ct)).Berechtigung(Kernberechtigungen.BenutzerAendern);
        b.MapDelete("/{id:guid}", (Guid id, int? version, Benutzerverwaltung v, CancellationToken ct) => v.LoeschenAsync(id, version, ct)).Berechtigung(Kernberechtigungen.BenutzerLoeschen);
        b.MapPost("/{id:guid}/passwort", (Guid id, PasswortSetzen? e, Benutzerverwaltung v, CancellationToken ct) => v.PasswortSetzenAsync(id, e, ct)).Berechtigung(Kernberechtigungen.BenutzerAendern);
        b.MapPost("/{id:guid}/entsperren", (Guid id, Benutzerverwaltung v, CancellationToken ct) => v.EntsperrenAsync(id, ct)).Berechtigung(Kernberechtigungen.BenutzerAendern);

        // Mandanten, denen der Verwalter Benutzer zuordnen darf (Auswahl in SU01).
        system.MapGet("/mandanten", (Benutzerverwaltung v, CancellationToken ct) => v.MandantenAsync(ct))
            .Berechtigung(Kernberechtigungen.BenutzerSehen).ErfordertDatenbankUndMandant();

        var r = system.MapGroup("/rollen").ErfordertDatenbankUndMandant();
        r.MapGet("", (Benutzerverwaltung v, CancellationToken ct) => v.RollenAsync(ct)).Berechtigung(Kernberechtigungen.RollenSehen);
        r.MapGet("/{id:guid}", (Guid id, Benutzerverwaltung v, CancellationToken ct) => v.RolleLesenAsync(id, ct)).Berechtigung(Kernberechtigungen.RollenSehen);
        r.MapPost("", (RolleEingabe? e, Benutzerverwaltung v, CancellationToken ct) => v.RolleAnlegenAsync(e, ct)).Berechtigung(Kernberechtigungen.RollenAendern);
        r.MapPut("/{id:guid}", (Guid id, RolleEingabe? e, Benutzerverwaltung v, CancellationToken ct) => v.RolleAendernAsync(id, e, ct)).Berechtigung(Kernberechtigungen.RollenAendern);
        r.MapDelete("/{id:guid}", (Guid id, int? version, Benutzerverwaltung v, CancellationToken ct) => v.RolleLoeschenAsync(id, version, ct)).Berechtigung(Kernberechtigungen.RollenAendern);
    }

    // ---------- Benutzer ----------

    public async Task<IResult> ListeAsync(CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var alle = await Laden().AsNoTracking().OrderBy(x => x.UserName).ToListAsync(ct);
        return Results.Ok(alle.Where(x => Sieht(a, x)).Select(Antwort).ToList());
    }

    public async Task<IResult> LesenAsync(Guid id, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var eintrag = await Laden().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return eintrag is null || !Sieht(a, eintrag) ? NichtGefunden(id) : Results.Ok(Antwort(eintrag));
    }

    public async Task<IResult> MandantenAsync(CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var alle = await mandanten.AlleAsync(ct);
        return Results.Ok(alle.Where(m => a.Systemverwalter || a.Mandanten.Contains(m.Nummer)).Select(m => new MandantInfo(m.Nummer, m.Name, m.IstDemo, m.Gesperrt)).ToList());
    }

    public async Task<IResult> AnlegenAsync(BenutzerEingabe? e, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        e ??= new BenutzerEingabe(null, null, null, null);
        var zuordnung = e.Mandanten is { Count: > 0 } ? e.Mandanten : [new MandantRollenEingabe(aktiv.Nummer, [])];
        var (fehler, soll) = await PruefeAsync(e with { Mandanten = zuordnung }, neu: true, ct);
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder($"{Was} ungültig", fehler);
        }
        if (Verboten(a, e, soll, vorher: null) is { } verboten)
        {
            return verboten;
        }

        var eintrag = new BenutzerEintrag
        {
            Id = Guid.NewGuid(),
            UserName = e.Anmeldename!.Trim(),
            Name = e.Name!.Trim(),
            Email = Leer(e.Email),
            Telefon = Leer(e.Telefon),
            Aktiv = e.Aktiv,
            Systemverwalter = e.Systemverwalter,
            PasswortWechselNoetig = true,
            StandardMandant = StandardMandant(e.StandardMandant, soll),
            Version = 1,
        };
        foreach (var (m, rollen) in soll)
        {
            eintrag.Mandanten.Add(new BenutzerMandant { BenutzerId = eintrag.Id, MandantNummer = m });
            eintrag.Rollen.AddRange(rollen.Select(r => new BenutzerRolle { BenutzerId = eintrag.Id, MandantNummer = m, RolleId = r }));
        }
        var ergebnis = await benutzer.CreateAsync(eintrag, e.Startpasswort ?? "");
        if (!ergebnis.Succeeded)
        {
            return Anmeldedienst.Felder($"{Was} ungültig", Anmeldedienst.IdentityFelder(ergebnis, "startpasswort"));
        }
        cache.Leeren();
        var gespeichert = await Laden().AsNoTracking().FirstAsync(x => x.Id == eintrag.Id, ct);
        return Results.Created($"/api/system/benutzer/{eintrag.Id}", Antwort(gespeichert));
    }

    public async Task<IResult> AendernAsync(Guid id, BenutzerEingabe? e, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var eintrag = await Laden().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (eintrag is null || !Sieht(a, eintrag))
        {
            return NichtGefunden(id);
        }
        e ??= new BenutzerEingabe(null, null, null, null);
        if (e.Version != eintrag.Version)
        {
            return Konflikt(Was, eintrag.Version);
        }
        var (fehler, soll) = await PruefeAsync(e with { Anmeldename = eintrag.UserName }, neu: false, ct);
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder($"{Was} ungültig", fehler);
        }
        if (Verboten(a, e, soll, eintrag) is { } verboten)
        {
            return verboten;
        }
        if (await SchutzAsync(a, eintrag, e.Aktiv, e.Systemverwalter, soll, loeschen: false, ct) is { } schutz)
        {
            return schutz;
        }

        if (eintrag.Aktiv && !e.Aktiv)
        {
            eintrag.SecurityStamp = Guid.NewGuid().ToString("N"); // beendet laufende Sitzungen endgültig, auch wenn das Konto gleich wieder aktiv wird
        }
        eintrag.Name = e.Name!.Trim();
        eintrag.Email = Leer(e.Email);
        eintrag.Telefon = Leer(e.Telefon);
        eintrag.Aktiv = e.Aktiv;
        eintrag.Systemverwalter = e.Systemverwalter;
        eintrag.StandardMandant = StandardMandant(e.StandardMandant, soll);
        eintrag.Mandanten.RemoveAll(m => !soll.ContainsKey(m.MandantNummer));
        foreach (var m in soll.Keys.Where(m => eintrag.Mandanten.All(x => x.MandantNummer != m)))
        {
            eintrag.Mandanten.Add(new BenutzerMandant { BenutzerId = eintrag.Id, MandantNummer = m });
        }
        eintrag.Rollen.RemoveAll(r => !soll.TryGetValue(r.MandantNummer, out var rollen) || !rollen.Contains(r.RolleId));
        foreach (var (m, rollen) in soll)
        {
            foreach (var rolle in rollen.Where(r => !eintrag.Rollen.Any(x => x.MandantNummer == m && x.RolleId == r)))
            {
                eintrag.Rollen.Add(new BenutzerRolle { BenutzerId = eintrag.Id, MandantNummer = m, RolleId = rolle });
            }
        }
        eintrag.Version++;
        var ergebnis = await benutzer.UpdateAsync(eintrag);
        cache.Leeren();
        sitzungen.Melde(id);
        if (!ergebnis.Succeeded)
        {
            return ergebnis.Errors.Any(x => x.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? Konflikt(Was, null)
                : Anmeldedienst.Felder($"{Was} ungültig", Anmeldedienst.IdentityFelder(ergebnis, "name"));
        }
        return Results.Ok(Antwort(await Laden().AsNoTracking().FirstAsync(x => x.Id == id, ct)));
    }

    public async Task<IResult> LoeschenAsync(Guid id, int? version, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var eintrag = await Laden().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (eintrag is null || !Sieht(a, eintrag))
        {
            return NichtGefunden(id);
        }
        if (version is { } v && v != eintrag.Version)
        {
            return Konflikt(Was, eintrag.Version);
        }
        if (await SchutzAsync(a, eintrag, false, false, [], loeschen: true, ct) is { } schutz)
        {
            return schutz;
        }
        if (eintrag.LetzteAnmeldung is not null || await db.Anmeldeereignisse.AnyAsync(x => x.BenutzerId == id && x.Erfolg && (x.Art == "Anmeldung" || x.Art == "Einrichtung"), ct))
        {
            return Results.Problem(
                title: $"{Was} wird nicht gelöscht",
                detail: $"{eintrag.UserName} hat sich schon angemeldet; die Anmeldungen bleiben nachvollziehbar. Bitte deaktivieren statt löschen.",
                statusCode: StatusCodes.Status409Conflict);
        }
        await benutzer.DeleteAsync(eintrag);
        cache.Leeren();
        sitzungen.Melde(id);
        return Results.NoContent();
    }

    public async Task<IResult> PasswortSetzenAsync(Guid id, PasswortSetzen? e, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var eintrag = await Laden().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (eintrag is null || !Sieht(a, eintrag))
        {
            return NichtGefunden(id);
        }
        var passwort = e?.Passwort ?? "";
        var fehler = new List<IdentityError>();
        foreach (var regel in benutzer.PasswordValidators)
        {
            fehler.AddRange((await regel.ValidateAsync(benutzer, eintrag, passwort)).Errors);
        }
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder("Passwort ungültig", new() { ["passwort"] = string.Join(" ", fehler.Select(x => x.Description)) });
        }
        eintrag.PasswordHash = benutzer.PasswordHasher.HashPassword(eintrag, passwort);
        eintrag.SecurityStamp = Guid.NewGuid().ToString("N");
        eintrag.PasswortWechselNoetig = true;
        eintrag.LockoutEnd = null;
        eintrag.AccessFailedCount = 0;
        eintrag.Version++;
        await benutzer.UpdateAsync(eintrag);
        await EreignisAsync("Passwort gesetzt", eintrag, ct);
        cache.Leeren();
        sitzungen.Melde(id);
        return Results.Ok(Antwort(eintrag));
    }

    public async Task<IResult> EntsperrenAsync(Guid id, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        var eintrag = await Laden().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (eintrag is null || !Sieht(a, eintrag))
        {
            return NichtGefunden(id);
        }
        eintrag.LockoutEnd = null;
        eintrag.AccessFailedCount = 0;
        eintrag.Version++;
        await benutzer.UpdateAsync(eintrag);
        await EreignisAsync("Entsperrt", eintrag, ct);
        return Results.Ok(Antwort(eintrag));
    }

    // ---------- Rollen ----------

    public async Task<IResult> RollenAsync(CancellationToken ct)
    {
        var rollen = await db.Rollen.AsNoTracking().Include(r => r.Berechtigungen).OrderByDescending(r => r.Mitgeliefert).ThenBy(r => r.Name).ToListAsync(ct);
        var verwendet = await db.BenutzerRollen.AsNoTracking().GroupBy(r => r.RolleId).Select(g => new { g.Key, Anzahl = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        var reihenfolge = Systemrollen.Alle.ToList();
        return Results.Ok(rollen
            .OrderBy(r => r.Mitgeliefert ? reihenfolge.IndexOf(r.Name) : int.MaxValue).ThenBy(r => r.Name, StringComparer.CurrentCulture)
            .Select(r => RolleAntwortFuer(r, verwendet.GetValueOrDefault(r.Id), null)).ToList());
    }

    public async Task<IResult> RolleLesenAsync(Guid id, CancellationToken ct)
    {
        var rolle = await db.Rollen.AsNoTracking().Include(r => r.Berechtigungen).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rolle is null)
        {
            return RolleNichtGefunden(id);
        }
        var a = await AkteurAsync(ct);
        var zuordnungen = await db.BenutzerRollen.AsNoTracking().Where(r => r.RolleId == id)
            .Join(db.Benutzer, r => r.BenutzerId, b => b.Id, (r, b) => new { b.Id, b.UserName, b.Name, r.MandantNummer })
            .OrderBy(z => z.UserName).ThenBy(z => z.MandantNummer)
            .Select(z => new RolleZuordnung(z.Id, z.UserName!, z.Name, z.MandantNummer)).ToListAsync(ct);
        return Results.Ok(RolleAntwortFuer(rolle, zuordnungen.Count, [.. zuordnungen.Where(z => a.Systemverwalter || a.Mandanten.Contains(z.Mandant))]));
    }

    public async Task<IResult> RolleAnlegenAsync(RolleEingabe? e, CancellationToken ct)
    {
        var (fehler, name, schluessel) = await PruefeRolleAsync(e, null, ct);
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder("Rolle ungültig", fehler);
        }
        var rolle = new RolleEintrag { Id = Guid.NewGuid(), Name = name, Beschreibung = e?.Beschreibung?.Trim() ?? "", Version = 1 };
        rolle.Berechtigungen.AddRange(schluessel.Select(s => new RolleBerechtigung { RolleId = rolle.Id, Schluessel = s }));
        db.Rollen.Add(rolle);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/system/rollen/{rolle.Id}", RolleAntwortFuer(rolle, 0, []));
    }

    public async Task<IResult> RolleAendernAsync(Guid id, RolleEingabe? e, CancellationToken ct)
    {
        var rolle = await db.Rollen.Include(r => r.Berechtigungen).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rolle is null)
        {
            return RolleNichtGefunden(id);
        }
        if (rolle.Mitgeliefert)
        {
            return Mitgeliefert(rolle.Name);
        }
        if ((e?.Version ?? 0) != rolle.Version)
        {
            return Konflikt("Rolle", rolle.Version);
        }
        if (await FremdeZuordnungAsync(id, ct) is { } fremd)
        {
            return fremd;
        }
        var (fehler, name, schluessel) = await PruefeRolleAsync(e, id, ct);
        if (fehler.Count > 0)
        {
            return Anmeldedienst.Felder("Rolle ungültig", fehler);
        }
        rolle.Name = name;
        rolle.Beschreibung = e?.Beschreibung?.Trim() ?? "";
        rolle.Berechtigungen.RemoveAll(b => !schluessel.Contains(b.Schluessel));
        rolle.Berechtigungen.AddRange(schluessel.Where(s => rolle.Berechtigungen.All(b => b.Schluessel != s)).Select(s => new RolleBerechtigung { RolleId = id, Schluessel = s }));
        rolle.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Konflikt("Rolle", null);
        }
        cache.Leeren();
        return await RolleLesenAsync(id, ct);
    }

    public async Task<IResult> RolleLoeschenAsync(Guid id, int? version, CancellationToken ct)
    {
        var rolle = await db.Rollen.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rolle is null)
        {
            return RolleNichtGefunden(id);
        }
        if (rolle.Mitgeliefert)
        {
            return Mitgeliefert(rolle.Name);
        }
        if (version is { } v && v != rolle.Version)
        {
            return Konflikt("Rolle", rolle.Version);
        }
        var anzahl = await db.BenutzerRollen.CountAsync(r => r.RolleId == id, ct);
        if (anzahl > 0)
        {
            return Results.Problem(title: "Rolle wird noch verwendet", detail: $"Die Rolle {rolle.Name} ist noch {anzahl}-mal zugeordnet. Erst die Zuordnungen entfernen.", statusCode: StatusCodes.Status409Conflict);
        }
        db.Rollen.Remove(rolle);
        await db.SaveChangesAsync(ct);
        cache.Leeren();
        return Results.NoContent();
    }

    // ---------- Hilfen ----------

    private HttpContext Http => zugriff.HttpContext ?? throw new InvalidOperationException("Benutzerverwaltung nur innerhalb einer Anfrage.");

    private IQueryable<BenutzerEintrag> Laden() => db.Benutzer.Include(x => x.Mandanten).Include(x => x.Rollen).ThenInclude(r => r.Rolle).AsSplitQuery();

    /// <summary>Wer verwaltet: Systemverwalter oder Mandanten, in denen er Benutzer sehen darf (Administrator oder eigene Rolle mit <c>system.benutzer.sehen</c>).</summary>
    private async Task<Akteur> AkteurAsync(CancellationToken ct)
    {
        var p = Http.User;
        var id = Guid.TryParse(p.FindFirst(TwClaims.Benutzer)?.Value, out var g) ? g : Guid.Empty;
        if (BenutzerEndpunkte.OhneDatenbankbenutzer(p))
        {
            return new Akteur(id, true, new HashSet<string>());
        }
        var sv = await db.Benutzer.AsNoTracking().Where(b => b.Id == id).Select(b => b.Systemverwalter && !b.Demo).FirstOrDefaultAsync(ct);
        var verwaltet = await db.BenutzerRollen.AsNoTracking()
            .Where(r => r.BenutzerId == id && ((r.Rolle!.Mitgeliefert && r.Rolle.Name == Systemrollen.Administrator)
                || r.Rolle.Berechtigungen.Any(b => b.Schluessel == Kernberechtigungen.BenutzerSehen)))
            .Select(r => r.MandantNummer).Distinct().ToListAsync(ct);
        return new Akteur(id, sv, verwaltet.ToHashSet(StringComparer.Ordinal));
    }

    private static bool Sieht(Akteur a, BenutzerEintrag b) =>
        a.Systemverwalter || (!b.Systemverwalter && b.Mandanten.Count > 0 && b.Mandanten.All(m => a.Mandanten.Contains(m.MandantNummer)));

    private static IResult? Verboten(Akteur a, BenutzerEingabe e, Dictionary<string, HashSet<Guid>> soll, BenutzerEintrag? vorher)
    {
        if (a.Systemverwalter)
        {
            return null;
        }
        if (e.Systemverwalter != (vorher?.Systemverwalter ?? false))
        {
            return Results.Problem(title: "Keine Berechtigung", detail: "Nur ein Systemverwalter vergibt oder entzieht Systemverwalterrechte.", statusCode: StatusCodes.Status403Forbidden);
        }
        if (soll.Count == 0 || soll.Keys.Any(m => !a.Mandanten.Contains(m)))
        {
            return Results.Problem(title: "Keine Berechtigung", detail: "Benutzer nur Mandanten zuordnen, in denen Sie selbst Benutzer verwalten.", statusCode: StatusCodes.Status403Forbidden);
        }
        return null;
    }

    private async Task<(Dictionary<string, string> Fehler, Dictionary<string, HashSet<Guid>> Soll)> PruefeAsync(BenutzerEingabe e, bool neu, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(e.Anmeldename))
        {
            fehler["anmeldename"] = "Anmeldename angeben.";
        }
        if (string.IsNullOrWhiteSpace(e.Name))
        {
            fehler["name"] = "Name angeben.";
        }
        if (Leer(e.Telefon)?.Length > 40)
        {
            fehler["telefon"] = "Höchstens 40 Zeichen.";
        }
        if (neu && string.IsNullOrEmpty(e.Startpasswort))
        {
            fehler["startpasswort"] = "Startpasswort angeben; der Benutzer ändert es bei der ersten Anmeldung.";
        }

        var soll = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
        var rollen = await db.Rollen.AsNoTracking().Select(r => r.Id).ToListAsync(ct);
        foreach (var z in e.Mandanten ?? [])
        {
            var nummer = z.Nummer?.Trim() ?? "";
            if (!MandantKontext.IstGueltig(nummer) || await mandanten.FindeAsync(nummer, ct) is null)
            {
                fehler["mandanten"] = $"Mandant {nummer} gibt es nicht.";
                continue;
            }
            var menge = soll.TryGetValue(nummer, out var vorhanden) ? vorhanden : soll[nummer] = [];
            foreach (var r in z.Rollen ?? [])
            {
                if (!rollen.Contains(r))
                {
                    fehler["mandanten"] = "Unbekannte Rolle.";
                }
                menge.Add(r);
            }
        }
        if (e.StandardMandant is { Length: > 0 } standard && !soll.ContainsKey(standard))
        {
            fehler["standardMandant"] = "Der Standardmandant muss dem Benutzer zugeordnet sein.";
        }
        return (fehler, soll);
    }

    /// <summary>Letzter Systemverwalter, letzter Administrator je Mandant, Selbstschutz → 409 mit Klartext.</summary>
    private async Task<IResult?> SchutzAsync(Akteur a, BenutzerEintrag ziel, bool aktivNeu, bool svNeu, Dictionary<string, HashSet<Guid>> soll, bool loeschen, CancellationToken ct)
    {
        var admin = await db.Rollen.AsNoTracking().Where(r => r.Mitgeliefert && r.Name == Systemrollen.Administrator).Select(r => r.Id).SingleAsync(ct);
        var jetzt = zeit.GetUtcNow();
        var selbst = ziel.Id == a.Id;
        var vorherAdmin = ziel.Rollen.Where(r => r.RolleId == admin).Select(r => r.MandantNummer).ToHashSet();
        var nachherAdmin = loeschen || !aktivNeu ? [] : soll.Where(s => s.Value.Contains(admin)).Select(s => s.Key).ToHashSet();

        if (selbst && (loeschen || !aktivNeu))
        {
            return Schutz("Sie können sich nicht selbst deaktivieren oder löschen.");
        }
        if (selbst && vorherAdmin.Except(nachherAdmin).FirstOrDefault() is { } eigen)
        {
            return Schutz($"Sie können sich die Administratorrolle im Mandanten {eigen} nicht selbst entziehen.");
        }

        var zaehlt = ziel.Aktiv && !(ziel.LockoutEnd > jetzt);
        if (zaehlt && ziel is { Systemverwalter: true, Demo: false } && (loeschen || !aktivNeu || !svNeu)
            && !await db.Benutzer.AnyAsync(b => b.Id != ziel.Id && b.Systemverwalter && !b.Demo && b.Aktiv && !(b.LockoutEnd > jetzt), ct))
        {
            return Schutz("Das ist der letzte aktive Systemverwalter; er kann weder gelöscht, deaktiviert noch herabgestuft werden.");
        }
        if (zaehlt)
        {
            foreach (var m in vorherAdmin.Except(nachherAdmin))
            {
                var andere = await db.BenutzerRollen.AnyAsync(r => r.MandantNummer == m && r.RolleId == admin && r.BenutzerId != ziel.Id
                    && db.Benutzer.Any(b => b.Id == r.BenutzerId && b.Aktiv && !(b.LockoutEnd > jetzt)), ct);
                if (!andere)
                {
                    return Schutz($"{ziel.UserName} ist der letzte Administrator des Mandanten {m}.");
                }
            }
        }
        return null;
    }

    /// <summary>Eine Rolle ist installationsweit; ohne Systemverwalterrecht nur ändern, wenn sie nur in eigenen Mandanten zugeordnet ist.</summary>
    private async Task<IResult?> FremdeZuordnungAsync(Guid rolle, CancellationToken ct)
    {
        var a = await AkteurAsync(ct);
        if (a.Systemverwalter)
        {
            return null;
        }
        var verwendet = await db.BenutzerRollen.AsNoTracking().Where(r => r.RolleId == rolle).Select(r => r.MandantNummer).Distinct().ToListAsync(ct);
        return verwendet.Any(m => !a.Mandanten.Contains(m))
            ? Results.Problem(title: "Keine Berechtigung", detail: "Die Rolle wird auch in Mandanten verwendet, die Sie nicht verwalten; ändern kann sie nur ein Systemverwalter.", statusCode: StatusCodes.Status403Forbidden)
            : null;
    }

    private async Task<(Dictionary<string, string> Fehler, string Name, IReadOnlySet<string> Schluessel)> PruefeRolleAsync(RolleEingabe? e, Guid? id, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        var name = e?.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            fehler["name"] = "Name angeben.";
        }
        else if (name.Length > 100)
        {
            fehler["name"] = "Höchstens 100 Zeichen.";
        }
        else
        {
            var namen = await db.Rollen.AsNoTracking().Where(r => r.Id != id).Select(r => r.Name).ToListAsync(ct);
            if (namen.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                fehler["name"] = $"Eine Rolle {name} gibt es schon.";
            }
        }
        var schluessel = (e?.Berechtigungen ?? []).Select(s => s.Trim()).Where(s => s.Length is > 0 and <= 100).ToList();
        // Voraussetzungen werden automatisch mit angehakt; unbekannte Schlüssel (Modul deinstalliert) bleiben gespeichert.
        return (fehler, name, katalog.MitVoraussetzungen(schluessel));
    }

    private RolleAntwort RolleAntwortFuer(RolleEintrag r, int verwendungen, IReadOnlyList<RolleZuordnung>? zuordnungen)
    {
        var alle = r.Berechtigungen.Select(b => b.Schluessel).Order(StringComparer.Ordinal).ToList();
        return new RolleAntwort(r.Id, r.Name, r.Beschreibung, r.Mitgeliefert, [.. alle.Where(katalog.Enthaelt)], [.. alle.Where(s => !katalog.Enthaelt(s))], verwendungen, zuordnungen, r.Version);
    }

    private BenutzerAntwort Antwort(BenutzerEintrag b) => new(
        b.Id, b.UserName ?? "", b.Name, b.Email, b.Aktiv, b.LockoutEnd > zeit.GetUtcNow(), b.LockoutEnd, b.Systemverwalter, b.Demo,
        b.PasswortWechselNoetig, b.LetzteAnmeldung, b.StandardMandant,
        [.. b.Mandanten.OrderBy(m => m.MandantNummer, StringComparer.Ordinal).Select(m => new MandantZuordnung(m.MandantNummer,
            [.. b.Rollen.Where(r => r.MandantNummer == m.MandantNummer).Select(r => new RolleKurz(r.RolleId, r.Rolle?.Name ?? "")).OrderBy(r => r.Name, StringComparer.CurrentCulture)]))],
        b.Version, b.Telefon);

    private async Task EreignisAsync(string art, BenutzerEintrag b, CancellationToken ct)
    {
        db.Anmeldeereignisse.Add(new Anmeldeereignis
        {
            Id = Guid.NewGuid(),
            Zeit = zeit.GetUtcNow(),
            Art = art,
            Anmeldename = b.UserName ?? "",
            BenutzerId = b.Id,
            MandantNummer = aktiv.Nummer,
            Ip = Http.Connection.RemoteIpAddress?.ToString(),
            Erfolg = true,
        });
        await db.SaveChangesAsync(ct);
    }

    private static string? StandardMandant(string? gewuenscht, Dictionary<string, HashSet<Guid>> soll) =>
        gewuenscht is { Length: > 0 } && soll.ContainsKey(gewuenscht) ? gewuenscht : soll.Keys.Order(StringComparer.Ordinal).FirstOrDefault();

    private static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static IResult NichtGefunden(Guid id) =>
        Results.Problem(title: $"{Was} nicht gefunden", detail: $"{Was} {id} gibt es nicht oder Sie dürfen ihn nicht verwalten.", statusCode: StatusCodes.Status404NotFound);

    private static IResult RolleNichtGefunden(Guid id) =>
        Results.Problem(title: "Rolle nicht gefunden", detail: $"Rolle {id} gibt es nicht.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Mitgeliefert(string name) =>
        Results.Problem(title: "Mitgelieferte Rolle", detail: $"Die Rolle {name} wird mit TW-ERP ausgeliefert und ist nicht änderbar. Mit „Kopieren“ eine eigene Rolle anlegen.", statusCode: StatusCodes.Status409Conflict);

    private static IResult Schutz(string grund) =>
        Results.Problem(title: "Nicht erlaubt", detail: grund, statusCode: StatusCodes.Status409Conflict);

    private static IResult Konflikt(string was, int? aktuelleVersion) =>
        Results.Problem(
            title: $"{was} wurde inzwischen geändert",
            detail: aktuelleVersion is { } v
                ? $"{was} wurde inzwischen von jemand anderem geändert (aktuelle Version {v}). Neu laden und die Änderung erneut vornehmen."
                : $"{was} wurde gleichzeitig geändert oder gelöscht. Neu laden und die Änderung erneut vornehmen.",
            statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = aktuelleVersion });
}
