using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Benutzer;

public sealed record AnmeldeEingabe(string? Anmeldename, string? Passwort, string? Mandant);

/// <summary>Ersteinrichtung; Mandantennummer und -name nur nötig, solange es noch keinen Mandanten gibt.</summary>
public sealed record EinrichtungEingabe(string? Code, string? Anmeldename, string? Name, string? Passwort, string? MandantNummer = null, string? MandantName = null);

public sealed record PasswortWechsel(string? Alt, string? Neu);

public sealed record MandantWahl(string? Nummer);

public sealed record IchBenutzer(Guid Id, string Anmeldename, string Name, bool Demo, bool Systemverwalter, bool PasswortWechselNoetig);

public sealed record MandantInfo(string Nummer, string Name, bool IstDemo, bool Gesperrt = false);

public sealed record ModulInfo(string Id, string Name, string Version, IReadOnlyList<string> DependsOn);

/// <summary>Transaktionscode aus dem Manifest mit Bereich (Modulname, Kern: „System“), für die Pfadanzeige der Oberfläche.</summary>
public sealed record TransaktionInfo(string Code, string Bezeichnung, string Bereich);

/// <summary>Antwort von <c>GET /api/system/ich</c>: wer, wo, was darf er.</summary>
public sealed record IchAntwort(
    IchBenutzer Benutzer,
    MandantInfo Mandant,
    IReadOnlyList<MandantInfo> Mandanten,
    string Art,
    IReadOnlyList<string> Berechtigungen,
    IReadOnlyList<ModulInfo> Module,
    IReadOnlyList<TransaktionInfo> Transaktionen,
    DateTimeOffset? SitzungEndet);

/// <summary>Anmeldung, Abmeldung, eigene Sitzung und Ersteinrichtung unter <c>/api/system</c>.</summary>
public sealed class Anmeldedienst(
    IHttpContextAccessor zugriff,
    BenutzerDbContext db,
    UserManager<BenutzerEintrag> benutzer,
    IMandantVerzeichnis mandanten,
    IBerechtigungen berechtigungen,
    ModuleCatalog module,
    DatenbankOptionen datenbank,
    AnmeldeOptionen optionen,
    BenutzerStart start,
    BerechtigungsCache cache,
    Sitzungsaenderungen sitzungen,
    TimeProvider zeit)
{
    private BenutzerEintrag? _eigener;

    private HttpContext http => zugriff.HttpContext ?? throw new InvalidOperationException("Anmeldedienst nur innerhalb einer Anfrage.");

    public static IResult AnmeldungNichtMoeglich() => Results.Problem(
        title: "Anmeldung nicht möglich",
        detail: "Anmeldename oder Passwort falsch, oder das Konto ist gesperrt bzw. deaktiviert.",
        statusCode: StatusCodes.Status401Unauthorized);

    public static IResult KeineDatenbank() => Results.Problem(
        title: "Keine Datenbank konfiguriert",
        detail: "Anmeldung und Benutzerverwaltung brauchen die Datenbank (siehe docs/ENTWICKLUNG.md, Abschnitt Datenbank).",
        statusCode: StatusCodes.Status503ServiceUnavailable);

    public async Task<IResult> AnmeldenAsync(AnmeldeEingabe? eingabe, CancellationToken ct)
    {
        if (!datenbank.IstKonfiguriert)
        {
            return KeineDatenbank();
        }
        var name = eingabe?.Anmeldename?.Trim() ?? "";
        var eintrag = name.Length > 0 ? await benutzer.FindByNameAsync(name) : null;
        if (eintrag is null || !eintrag.Aktiv || eintrag.PasswordHash is null)
        {
            await EreignisAsync("Fehlversuch", name, eintrag?.Id, null, false, ct);
            return AnmeldungNichtMoeglich();
        }
        var warGesperrt = await benutzer.IsLockedOutAsync(eintrag);
        var pruefung = await PasswortPruefenAsync(eintrag, eingabe?.Passwort ?? "", ct);
        if (!pruefung.Succeeded)
        {
            // „Sperre“ nur in dem Moment, in dem die Sperre eintritt; Versuche während der Sperre sind Fehlversuche.
            await EreignisAsync(pruefung.IsLockedOut && !warGesperrt ? "Sperre" : "Fehlversuch", name, eintrag.Id, null, false, ct);
            return AnmeldungNichtMoeglich();
        }

        var zugeordnet = await OffeneMandantenAsync(eintrag.Id, ct);
        var wunsch = eingabe?.Mandant?.Trim();
        var ziel = wunsch is { Length: > 0 } ? wunsch : zugeordnet.Contains(eintrag.StandardMandant ?? "") ? eintrag.StandardMandant : zugeordnet.FirstOrDefault();
        if (ziel is null || !zugeordnet.Contains(ziel) || await mandanten.FindeAsync(ziel, ct) is null)
        {
            await EreignisAsync("Fehlversuch", name, eintrag.Id, ziel, false, ct);
            return NichtZugeordnet(ziel);
        }

        var jetzt = zeit.GetUtcNow();
        // Ohne Concurrency-Stempel: gleichzeitige Anmeldungen desselben Benutzers (mehrere Tabs/Geräte) sollen nicht scheitern.
        await db.Benutzer.Where(b => b.Id == eintrag.Id).ExecuteUpdateAsync(s => s.SetProperty(b => b.LetzteAnmeldung, jetzt), ct);
        var letzte = db.Entry(eintrag).Property(b => b.LetzteAnmeldung);
        letzte.CurrentValue = jetzt;
        letzte.IsModified = false;
        await SitzungAusstellenAsync(eintrag, ziel, jetzt);
        await EreignisAsync("Anmeldung", name, eintrag.Id, ziel, true, ct);
        return Results.Ok(await IchAsync(ct));
    }

    /// <summary>
    /// Passwort und Sperre prüfen wie <c>SignInManager.CheckPasswordSignInAsync</c>, aber fest gegen gleichzeitige
    /// Anmeldungen desselben Benutzers: scheitert das Schreiben des Fehlversuchszählers am Concurrency-Stempel, wird mit
    /// frischem Stand wiederholt. Sonst gälte ein richtiges Passwort als falsch (Zurücksetzen des Zählers scheitert) und
    /// gleichzeitige Fehlversuche zählten nicht alle.
    /// </summary>
    private async Task<SignInResult> PasswortPruefenAsync(BenutzerEintrag eintrag, string passwort, CancellationToken ct)
    {
        const int Versuche = 20;
        bool? richtig = null;
        for (var versuch = 1; ; versuch++)
        {
            if (await benutzer.IsLockedOutAsync(eintrag))
            {
                return SignInResult.LockedOut;
            }
            richtig ??= await benutzer.CheckPasswordAsync(eintrag, passwort);
            var geschrieben = richtig.Value
                ? await benutzer.ResetAccessFailedCountAsync(eintrag)
                : await benutzer.AccessFailedAsync(eintrag);
            if (geschrieben.Succeeded || versuch >= Versuche)
            {
                return richtig.Value ? SignInResult.Success
                    : await benutzer.IsLockedOutAsync(eintrag) ? SignInResult.LockedOut : SignInResult.Failed;
            }
            var geprueft = eintrag.PasswordHash;
            await db.Entry(eintrag).ReloadAsync(ct);
            if (!eintrag.Aktiv)
            {
                return SignInResult.Failed;
            }
            if (eintrag.PasswordHash != geprueft)
            {
                // Passwort inzwischen geändert: gegen das neue prüfen.
                richtig = null;
            }
        }
    }

    public async Task<IResult> AbmeldenAsync(CancellationToken ct)
    {
        if (http.User.Identity?.AuthenticationType == Anmeldeschemas.Cookie)
        {
            await EreignisAsync("Abmeldung", http.User.FindFirst(TwClaims.Anmeldename)?.Value ?? "", BenutzerId(), http.User.FindFirst(TwClaims.Mandant)?.Value, true, ct);
            await http.SignOutAsync(Anmeldeschemas.Cookie);
        }
        return Results.NoContent();
    }

    public async Task<IResult> EinrichtenAsync(EinrichtungEingabe? eingabe, CancellationToken ct)
    {
        if (!datenbank.IstKonfiguriert)
        {
            return KeineDatenbank();
        }
        if (!await BenutzerStart.EinrichtungNoetigAsync(db, ct))
        {
            return Results.Problem(title: "Bereits eingerichtet", detail: "Es gibt schon einen Systemverwalter. Bitte anmelden.", statusCode: StatusCodes.Status409Conflict);
        }
        var gespeichert = await db.Einstellungen.FindAsync([BenutzerStart.EinrichtungscodeSchluessel], ct);
        var code = eingabe?.Code ?? "";
        if (gespeichert is null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(gespeichert.Wert), Encoding.ASCII.GetBytes(BenutzerStart.Hash(code))))
        {
            return Felder("Einrichtung nicht möglich", new() { ["code"] = "Einrichtungscode falsch. Er steht im Log des Servers und in einrichtung.txt." });
        }
        var fehler = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(eingabe?.Anmeldename))
        {
            fehler["anmeldename"] = "Anmeldename angeben.";
        }
        if (string.IsNullOrWhiteSpace(eingabe?.Name))
        {
            fehler["name"] = "Name angeben.";
        }
        var kern = http.RequestServices.GetRequiredService<KernDbContext>();
        var ohneMandant = !await kern.Mandanten.AnyAsync(ct);
        var mandantNummer = eingabe?.MandantNummer?.Trim() ?? "";
        var mandantName = eingabe?.MandantName?.Trim() ?? "";
        if (ohneMandant && !MandantKontext.IstGueltig(mandantNummer))
        {
            fehler["mandantNummer"] = "Es gibt noch keinen Mandanten: Nummer angeben (1 bis 10 Ziffern oder Buchstaben, z. B. 100).";
        }
        if (ohneMandant && mandantName.Length is 0 or > 200)
        {
            fehler["mandantName"] = "Name des ersten Mandanten angeben (Firmenname, bis 200 Zeichen).";
        }
        if (fehler.Count > 0)
        {
            return Felder("Einrichtung nicht möglich", fehler);
        }
        if (ohneMandant)
        {
            kern.Mandanten.Add(new MandantEintrag { Nummer = mandantNummer, Name = mandantName });
            await kern.SaveChangesAsync(ct);
        }
        var eintrag = new BenutzerEintrag { Id = Guid.NewGuid(), UserName = eingabe!.Anmeldename!.Trim(), Name = eingabe.Name!.Trim(), Systemverwalter = true };
        var ergebnis = await benutzer.CreateAsync(eintrag, eingabe.Passwort ?? "");
        if (!ergebnis.Succeeded)
        {
            return Felder("Einrichtung nicht möglich", IdentityFelder(ergebnis, "passwort"));
        }
        await start.AdministratorInAllenMandantenAsync(eintrag, ct);
        db.Einstellungen.Remove(gespeichert);
        await db.SaveChangesAsync(ct);
        try
        {
            File.Delete(optionen.Einrichtungsdatei);
        }
        catch (IOException)
        {
            // Datei bleibt stehen; der Code darin gilt nicht mehr.
        }
        catch (UnauthorizedAccessException)
        {
            // dito
        }

        var zugeordnet = await OffeneMandantenAsync(eintrag.Id, ct);
        var ziel = zugeordnet.Contains(eintrag.StandardMandant ?? "") ? eintrag.StandardMandant : zugeordnet.FirstOrDefault();
        await EreignisAsync("Einrichtung", eintrag.UserName, eintrag.Id, ziel, true, ct);
        if (ziel is null)
        {
            return Results.Problem(title: "Eingerichtet, aber kein Mandant", detail: "Der Systemverwalter ist angelegt; es gibt noch keinen Mandanten zum Anmelden.", statusCode: StatusCodes.Status409Conflict);
        }
        var jetzt = zeit.GetUtcNow();
        // Die Einrichtung meldet gleich an: Sonst stünde in SU01 „nie angemeldet“.
        await db.Benutzer.Where(b => b.Id == eintrag.Id).ExecuteUpdateAsync(s => s.SetProperty(b => b.LetzteAnmeldung, jetzt), ct);
        await SitzungAusstellenAsync(eintrag, ziel, jetzt);
        return Results.Ok(await IchAsync(ct));
    }

    public async Task<IResult> PasswortAendernAsync(PasswortWechsel? eingabe, CancellationToken ct)
    {
        if (await EigenerBenutzerAsync() is not { } eintrag)
        {
            return Results.Problem(title: "Nicht möglich", detail: "Nur ein angemeldeter Benutzer kann sein Passwort ändern.", statusCode: StatusCodes.Status400BadRequest);
        }
        var ergebnis = await benutzer.ChangePasswordAsync(eintrag, eingabe?.Alt ?? "", eingabe?.Neu ?? "");
        if (!ergebnis.Succeeded)
        {
            var fehler = ergebnis.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                ? new Dictionary<string, string> { ["alt"] = "Das bisherige Passwort ist falsch." }
                : IdentityFelder(ergebnis, "neu");
            await EreignisAsync("Passwort geändert", eintrag.UserName ?? "", eintrag.Id, null, false, ct);
            return Felder("Passwort nicht geändert", fehler);
        }
        eintrag.PasswortWechselNoetig = false;
        eintrag.Version++;
        await benutzer.UpdateAsync(eintrag);
        cache.Leeren();
        // Neuer Stempel: andere Sitzungen enden mit ihrer nächsten Anfrage, diese wird neu ausgestellt.
        sitzungen.Melde(eintrag.Id);
        await SitzungAusstellenAsync(eintrag, http.User.FindFirst(TwClaims.Mandant)?.Value ?? "", Sitzung.Beginn(http.User) ?? zeit.GetUtcNow());
        await EreignisAsync("Passwort geändert", eintrag.UserName ?? "", eintrag.Id, null, true, ct);
        return Results.Ok(await IchAsync(ct));
    }

    public async Task<IResult> MandantWechselnAsync(MandantWahl? wahl, CancellationToken ct)
    {
        if (await EigenerBenutzerAsync() is not { } eintrag)
        {
            return Results.Problem(title: "Nicht möglich", detail: "Ohne Anmeldung gibt es keinen Mandantenwechsel.", statusCode: StatusCodes.Status400BadRequest);
        }
        var nummer = wahl?.Nummer?.Trim() ?? "";
        if (!(await OffeneMandantenAsync(eintrag.Id, ct)).Contains(nummer))
        {
            return NichtZugeordnet(nummer);
        }
        await SitzungAusstellenAsync(eintrag, nummer, Sitzung.Beginn(http.User) ?? zeit.GetUtcNow());
        return Results.Ok(await IchAsync(ct));
    }

    /// <summary>Die eigene Sitzung; mit Cookie aus der Datenbank, mit Gast/Test aus den Claims.</summary>
    public async Task<IResult> IchErgebnisAsync(CancellationToken ct)
    {
        if (http.User.Identity?.AuthenticationType == Anmeldeschemas.Cookie && await EigenerBenutzerAsync() is null)
        {
            await http.SignOutAsync(Anmeldeschemas.Cookie);
            return Results.Problem(title: "Nicht angemeldet", detail: "Bitte anmelden.", statusCode: StatusCodes.Status401Unauthorized);
        }
        return Results.Ok(await IchAsync(ct));
    }

    public async Task<IchAntwort> IchAsync(CancellationToken ct)
    {
        var p = http.User;
        var nummer = p.FindFirst(TwClaims.Mandant)?.Value ?? "";
        var art = p.FindFirst(TwClaims.Art)?.Value ?? Sitzungsarten.Buero;
        var modulliste = module.Modules.Select(m => new ModulInfo(m.Manifest.Id, m.Manifest.Name, m.Manifest.Version, m.Manifest.DependsOn)).ToList();
        var transaktionen = Kernberechtigungen.Transaktionscodes.Select(t => new TransaktionInfo(t.Code, t.Bezeichnung, "System"))
            .Concat(module.Modules.SelectMany(m => m.Manifest.Transaktionscodes.Select(t => new TransaktionInfo(t.Code, t.Bezeichnung, m.Manifest.Name)))).ToList();
        var rechte = (await berechtigungen.SchluesselAsync(ct)).Order(StringComparer.Ordinal).ToList();

        var mandant = await MandantAsync(nummer, ct);
        if (p.Identity?.AuthenticationType != Anmeldeschemas.Cookie || await EigenerBenutzerAsync() is not { } eintrag)
        {
            var gast = new IchBenutzer(Guid.TryParse(p.FindFirst(TwClaims.Benutzer)?.Value, out var id) ? id : Guid.Empty,
                p.FindFirst(TwClaims.Anmeldename)?.Value ?? "", p.FindFirst(TwClaims.Name)?.Value ?? "", true, false, false);
            return new IchAntwort(gast, mandant, [mandant], art, rechte, modulliste, transaktionen, null);
        }

        var zugeordnet = await OffeneMandantenAsync(eintrag.Id, ct);
        var liste = new List<MandantInfo>();
        foreach (var m in zugeordnet)
        {
            liste.Add(await MandantAsync(m, ct));
        }
        return new IchAntwort(
            new IchBenutzer(eintrag.Id, eintrag.UserName ?? "", eintrag.Name, eintrag.Demo, eintrag.Systemverwalter, eintrag.PasswortWechselNoetig),
            mandant, liste, art, rechte, modulliste, transaktionen,
            Sitzung.Beginn(p) is { } beginn ? beginn + AnmeldeOptionen.SitzungHoechstens : null);
    }

    private async Task<MandantInfo> MandantAsync(string nummer, CancellationToken ct)
    {
        if (datenbank.IstKonfiguriert && MandantKontext.IstGueltig(nummer) && await mandanten.FindeAsync(nummer, ct) is { } m)
        {
            return new MandantInfo(m.Nummer, m.Name, m.IstDemo, m.Gesperrt);
        }
        return nummer == Mandant.DemoNummer ? new MandantInfo(Mandant.Demo.Nummer, Mandant.Demo.Name, true) : new MandantInfo(nummer, nummer, false);
    }

    /// <summary>
    /// Verlangt das Passwort des angemeldeten Benutzers noch einmal, bevor etwas Weitreichendes geschieht. Fehlversuche zählen wie
    /// bei der Anmeldung für die Kontosperre und stehen im Anmeldeprotokoll.
    /// </summary>
    public async Task<bool> PasswortBestaetigenAsync(string? passwort, CancellationToken ct)
    {
        if (await EigenerBenutzerAsync() is not { PasswordHash: not null } eintrag)
        {
            return false;
        }
        var warGesperrt = await benutzer.IsLockedOutAsync(eintrag);
        var pruefung = await PasswortPruefenAsync(eintrag, passwort ?? "", ct);
        await EreignisAsync(pruefung.Succeeded ? "Passwort bestätigt" : pruefung.IsLockedOut && !warGesperrt ? "Sperre" : "Fehlversuch",
            eintrag.UserName ?? "", eintrag.Id, http.User.FindFirst(TwClaims.Mandant)?.Value, pruefung.Succeeded, ct);
        return pruefung.Succeeded;
    }

    /// <summary>Kennzeichen am Benutzer aus der Datenbank, nicht aus der Sitzung.</summary>
    public async Task<bool> IstSystemverwalterAsync() => (await EigenerBenutzerAsync())?.Systemverwalter == true;

    public async Task<bool> IstDemobenutzerAsync() => (await EigenerBenutzerAsync())?.Demo == true;

    private Guid? BenutzerId() => Guid.TryParse(http.User.FindFirst(TwClaims.Benutzer)?.Value, out var id) ? id : null;

    private async Task<BenutzerEintrag?> EigenerBenutzerAsync()
    {
        if (_eigener is null && http.User.Identity?.AuthenticationType == Anmeldeschemas.Cookie && datenbank.IstKonfiguriert && BenutzerId() is { } id)
        {
            _eigener = await benutzer.FindByIdAsync(id.ToString());
        }
        return _eigener is { Aktiv: true } ? _eigener : null;
    }

    /// <summary>Zugeordnete Mandanten, die es gibt und die nicht gesperrt sind (Anmeldung, Wechsel, Auswahl im Benutzermenü).</summary>
    private async Task<List<string>> OffeneMandantenAsync(Guid id, CancellationToken ct)
    {
        var offen = (await mandanten.AlleAsync(ct)).Where(m => !m.Gesperrt).Select(m => m.Nummer).ToHashSet(StringComparer.Ordinal);
        return [.. (await ZugeordneteMandantenAsync(id, ct)).Where(offen.Contains)];
    }

    private async Task<List<string>> ZugeordneteMandantenAsync(Guid id, CancellationToken ct) =>
        await db.BenutzerMandanten.AsNoTracking().Where(m => m.BenutzerId == id).OrderBy(m => m.MandantNummer).Select(m => m.MandantNummer).ToListAsync(ct);

    private async Task SitzungAusstellenAsync(BenutzerEintrag eintrag, string mandant, DateTimeOffset beginn)
    {
        var principal = Sitzung.Erzeuge(eintrag, mandant, beginn, zeit.GetUtcNow());
        await http.SignInAsync(Anmeldeschemas.Cookie, principal, new AuthenticationProperties { IsPersistent = false });
        http.User = principal;
        _eigener = eintrag;
    }

    private async Task EreignisAsync(string art, string anmeldename, Guid? benutzerId, string? mandant, bool erfolg, CancellationToken ct)
    {
        // Ist Identitys Zähler-Update an einem gleichzeitigen Versuch gescheitert (ConcurrencyFailure), bleibt der Benutzer
        // geändert im Kontext stehen; das Ereignis soll ihn nicht erneut (und dann mit Ausnahme) speichern.
        foreach (var e in db.ChangeTracker.Entries<BenutzerEintrag>().Where(e => e.State == EntityState.Modified).ToList())
        {
            e.State = EntityState.Detached;
        }
        db.Anmeldeereignisse.Add(new Anmeldeereignis
        {
            Id = Guid.NewGuid(),
            Zeit = zeit.GetUtcNow(),
            Art = art,
            Anmeldename = anmeldename.Length > 100 ? anmeldename[..100] : anmeldename,
            BenutzerId = benutzerId,
            MandantNummer = mandant is { Length: <= 10 } ? mandant : null,
            Ip = http.Connection.RemoteIpAddress?.ToString(),
            Erfolg = erfolg,
        });
        await db.SaveChangesAsync(ct);
    }

    private static IResult NichtZugeordnet(string? mandant) => Results.Problem(
        title: "Keine Berechtigung",
        detail: string.IsNullOrEmpty(mandant) ? "Sie sind keinem Mandanten zugeordnet." : $"Sie sind dem Mandanten {mandant} nicht zugeordnet.",
        statusCode: StatusCodes.Status403Forbidden);

    internal static IResult Felder(string titel, Dictionary<string, string> fehler) =>
        Results.ValidationProblem(fehler.ToDictionary(f => f.Key, f => new[] { f.Value }), detail: string.Join(" ", fehler.Values), title: titel);

    /// <summary>Identity-Fehler den Feldern zuordnen: Anmeldename-Fehler an <c>anmeldename</c>, der Rest an das Passwortfeld.</summary>
    internal static Dictionary<string, string> IdentityFelder(IdentityResult ergebnis, string passwortfeld)
    {
        var fehler = new Dictionary<string, string>();
        foreach (var e in ergebnis.Errors)
        {
            var feld = e.Code.Contains("UserName", StringComparison.Ordinal) ? "anmeldename" : passwortfeld;
            fehler[feld] = fehler.TryGetValue(feld, out var schon) ? $"{schon} {e.Description}" : e.Description;
        }
        return fehler;
    }
}

/// <summary>Einbindung im Host: <c>app.MapBenutzerverwaltung()</c>.</summary>
public static class BenutzerEndpunkte
{
    public static IEndpointRouteBuilder MapBenutzerverwaltung(this IEndpointRouteBuilder app)
    {
        var system = app.MapGroup("/api/system").WithTags("System");

        system.MapPost("/einrichtung", (EinrichtungEingabe? e, Anmeldedienst d, CancellationToken ct) => d.EinrichtenAsync(e, ct))
            .Anonym().RequireRateLimiting(BenutzerDienste.Ratenpolitik);
        system.MapPost("/anmeldung", (AnmeldeEingabe? e, Anmeldedienst d, CancellationToken ct) => d.AnmeldenAsync(e, ct))
            .Anonym().RequireRateLimiting(BenutzerDienste.Ratenpolitik);
        system.MapPost("/abmeldung", (Anmeldedienst d, CancellationToken ct) => d.AbmeldenAsync(ct)).NurAngemeldet();
        system.MapGet("/ich", (Anmeldedienst d, CancellationToken ct) => d.IchErgebnisAsync(ct)).NurAngemeldet();
        system.MapPost("/ich/passwort", (PasswortWechsel? e, Anmeldedienst d, CancellationToken ct) => d.PasswortAendernAsync(e, ct)).NurAngemeldet();
        system.MapPost("/ich/mandant", (MandantWahl? e, Anmeldedienst d, CancellationToken ct) => d.MandantWechselnAsync(e, ct)).NurAngemeldet();

        system.MapGet("/berechtigungen", (ModuleCatalog module) =>
        {
            var namen = module.Modules.ToDictionary(m => m.Manifest.Id, m => m.Manifest.Name);
            namen[Kernberechtigungen.Kennung] = "System";
            return Results.Ok(module.Berechtigungen.Alle.Select(b => new
            {
                b.Schluessel,
                b.Bezeichnung,
                b.Gruppe,
                b.Modul,
                ModulName = namen.GetValueOrDefault(b.Modul, b.Modul),
                Feld = b.IstFeld,
                Terminal = b.AmTerminal,
                Voraussetzt = b.Voraussetzt ?? [],
            }));
        }).Berechtigung(Kernberechtigungen.RollenSehen);

        Benutzerverwaltung.Map(system);
        Mandantenverwaltung.Map(system);
        Kern.Mengeneinheiten.Map(system);
        Kern.Nummernkreispflege.Map(system);
        Kern.Automatikpflege.Map(system);
        Suche.Nummernauskunft.Map(system);
        return app;
    }

    /// <summary>Der Principal kommt aus einem Schema ohne Datenbankbenutzer (Test, Gast).</summary>
    internal static bool OhneDatenbankbenutzer(ClaimsPrincipal p) => Anmeldeschemas.BringtBerechtigungenMit(p.Identity?.AuthenticationType);
}
