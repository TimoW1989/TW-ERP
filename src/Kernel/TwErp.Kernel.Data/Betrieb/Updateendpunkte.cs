using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TwErp.Betrieb.Vertrag;
using TwErp.Kernel.Betrieb;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Data.Betrieb;

/// <summary>Update starten: Version, Vorlauf für angemeldete Benutzer und das eigene Passwort zur Bestätigung.</summary>
public sealed record UpdateEingabe(string? Version, int? VorlaufMinuten, string? Passwort);

public sealed record UpdateeinstellungEingabe(bool? TaeglichPruefen, int? VorlaufMinuten);

/// <summary>Eine Version zur Auswahl; <paramref name="Sperrgrund"/> in Klartext, wenn sie sich hier nicht einspielen lässt.</summary>
public sealed record UpdateversionAusgabe(string Version, DateTimeOffset? Datum, bool Kandidat, IReadOnlyList<string> Aenderungen, string? Sperrgrund);

public sealed record UpdatelaufAusgabe(
    Guid Id, string Von, string Auf, string Benutzer, DateTimeOffset AngelegtAm, DateTimeOffset FaelligAm, string Status, string? Schritt,
    DateTimeOffset? BeendetAm, string? Grund)
{
    internal static UpdatelaufAusgabe Aus(UpdatelaufEintrag l, string? schritt) =>
        new(l.Id, l.Von, l.Auf, l.Anmeldename, l.AngelegtAm, l.FaelligAm, l.Status, schritt, l.BeendetAm, l.Grund);
}

/// <summary>Nächtliche Sicherung dieser Umgebung.</summary>
/// <param name="Zuletzt">Letzte gute; null = noch keine.</param>
/// <param name="Warnung"><c>fehlt</c>, <c>gescheitert</c>, <c>zuAlt</c> oder null (<see cref="Nachtsicherung.Warnung"/>).</param>
public sealed record SicherungAusgabe(DateTimeOffset? Zuletzt, string? Warnung);

/// <summary>Öffentliches Zertifikat, mit dem Browser diese Umgebung erreichen.</summary>
/// <param name="Warnung"><c>ueberfaellig</c>, <c>abgelaufen</c> oder null (<see cref="Zertifikatstand.Warnung"/>).</param>
public sealed record ZertifikatAusgabe(DateTimeOffset GueltigBis, string? Warnung);

/// <summary>Seite „Update“ (SPAM).</summary>
/// <param name="Dienst"><c>bereit</c>, <c>antwortetNicht</c>, <c>fehlt</c>, <c>nichtUnterstuetzt</c> oder <c>keineInstallation</c>.</param>
/// <param name="Einrichtungsbefehl">Genauer Befehl für die einmalige Einrichtung (als Administrator), wenn der Dienst fehlt; unter Linux auch der zum Neustart, wenn er nicht antwortet.</param>
/// <param name="Sicherung">Null, wenn nichts bekannt ist: unter Windows, bei einem älteren oder stummen Betriebsdienst.</param>
/// <param name="Zertifikat">Null, wenn nichts bekannt ist oder es kein öffentliches gibt.</param>
/// <param name="Startsperre">Warum der angemeldete Benutzer generell kein Update starten kann; sonst null.</param>
public sealed record UpdateseiteAusgabe(
    DateTimeOffset Jetzt, string? Umgebung, string Installiert, string Dienst, string? Dienstversion, string? Stoerung, string? Einrichtungsbefehl, string? Startsperre,
    IReadOnlyList<Umgebungsstand> Umgebungen, DateTimeOffset? Geprueft, DateTimeOffset? Pruefversuch, string? Prueffehler, IReadOnlyList<UpdateversionAusgabe> Versionen,
    UpdatelaufAusgabe? Lauf, IReadOnlyList<UpdatelaufAusgabe> Protokoll, bool TaeglichPruefen, int VorlaufMinuten, SicherungAusgabe? Sicherung, ZertifikatAusgabe? Zertifikat);

/// <summary>Hinweis an alle angemeldeten Benutzer: nur was sie zum Sichern und Warten brauchen.</summary>
public sealed record UpdatehinweisLauf(string Status, string Auf, DateTimeOffset FaelligAm, string? Schritt);

/// <param name="Sicherung">Nur bei einer Warnung und nur für Benutzer, die auch die Seite „Update“ sehen dürfen.</param>
/// <param name="Zertifikat">Ebenso.</param>
public sealed record UpdatehinweisAusgabe(DateTimeOffset Jetzt, string Version, UpdatehinweisLauf? Lauf, SicherungAusgabe? Sicherung, ZertifikatAusgabe? Zertifikat);

/// <summary>Update über die Oberfläche unter <c>/api/system/update</c>.</summary>
public static class Updateendpunkte
{
    /// <summary>Regelmäßige Abfrage jedes angemeldeten Browsers; verlängert die Sitzung nicht.</summary>
    public const string Hinweispfad = "/api/system/update/hinweis";

    public static IServiceCollection AddUpdatesteuerung(this IServiceCollection services, string hostversion)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new Hostversion(hostversion));
        services.AddSingleton(sp => BetriebsdienstOptionen.Lesen(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<UmgebungOptionen>()));
        services.AddSingleton<IBetriebsdienstzugang, Betriebsdienstdateien>();
        services.AddSingleton<Updatestand>();
        services.AddScoped<Updatesteuerung>();
        services.AddHostedService<Updatewaechter>();
        return services;
    }

    public static IEndpointRouteBuilder MapUpdate(this IEndpointRouteBuilder app)
    {
        var u = app.MapGroup("/api/system/update").WithTags("System");
        // Aus dem Speicher, auch ohne Datenbank: jeder angemeldete Browser fragt regelmäßig.
        u.MapGet("/hinweis", async (Updatestand stand, IBetriebsdienstzugang dienst, Hostversion host, TimeProvider zeit, HttpContext http) =>
        {
            var lauf = stand.Offen;
            var sicherung = lauf is null && Sicherung(dienst.Zustand(), zeit) is { Warnung: not null } s ? s : null;
            var zertifikat = lauf is null && Zertifikat(dienst.Zustand(), zeit) is { Warnung: not null } z ? z : null;
            var zeigen = (sicherung is not null || zertifikat is not null) && await DarfSeiteAsync(http);
            return new UpdatehinweisAusgabe(zeit.GetUtcNow(), host.Version,
                lauf is null ? null : new UpdatehinweisLauf(lauf.Status, lauf.Auf, lauf.FaelligAm, Schritt(lauf, dienst.Zustand())),
                zeigen ? sicherung : null, zeigen ? zertifikat : null);
        }).NurAngemeldet();

        // Das Update betrifft alle Mandanten: Das Recht aus einer Rolle genügt nicht, der Benutzer muss Systemverwalter sein.
        var v = u.MapGroup("").ErfordertDatenbankUndMandant().AddEndpointFilter(async (kontext, weiter) =>
            await kontext.HttpContext.RequestServices.GetRequiredService<Anmeldedienst>().IstSystemverwalterAsync()
                ? await weiter(kontext)
                : Results.Problem(
                    title: "Keine Berechtigung",
                    detail: "Updates gelten für die ganze Installation; einspielen kann sie nur ein Systemverwalter.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["berechtigung"] = "systemverwalter" }));
        // Ansehen dürfen Demobenutzer die Seite, ändern nichts daran: auch nicht Prüfung, Vorlauf oder ein geplantes Update.
        v.AddEndpointFilter(async (kontext, weiter) =>
            !HttpMethods.IsGet(kontext.HttpContext.Request.Method) && await kontext.HttpContext.RequestServices.GetRequiredService<Anmeldedienst>().IstDemobenutzerAsync()
                ? Results.Problem(title: "Keine Berechtigung", detail: Demosperre, statusCode: StatusCodes.Status403Forbidden)
                : await weiter(kontext));
        v.MapGet("", SeiteAsync).Berechtigung(Kernberechtigungen.UpdateAusfuehren);
        v.MapPost("", StartenAsync).Berechtigung(Kernberechtigungen.UpdateAusfuehren);
        v.MapPost("/abbrechen", async (Updatesteuerung s, IAktuellerBenutzer ich, CancellationToken ct) =>
            await s.AbbrechenAsync(ich.Name, ct)
                ? Results.NoContent()
                : Konflikt("Nichts abzubrechen", "Es gibt kein geplantes Update, oder es hat gerade begonnen.")).Berechtigung(Kernberechtigungen.UpdateAusfuehren);
        v.MapPost("/pruefen", (Updatesteuerung s, IAktuellerBenutzer ich) =>
        {
            if (!s.Antwortet(s.Zustand))
            {
                return KeinDienst();
            }
            try
            {
                s.PruefungBeauftragen(ich.Name);
                return Results.Accepted();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Konflikt("Nicht möglich", $"Der Auftrag an den Betriebsdienst ließ sich nicht ablegen ({e.GetType().Name}).");
            }
        }).Berechtigung(Kernberechtigungen.UpdateAusfuehren);
        v.MapPut("/einstellungen", async (UpdateeinstellungEingabe? e, Updatesteuerung s, CancellationToken ct) =>
        {
            if (e?.TaeglichPruefen is not { } taeglich || e.VorlaufMinuten is not { } vorlauf || vorlauf is < 0 or > Updatesteuerung.VorlaufMax)
            {
                return Anmeldedienst.Felder("Einstellungen ungültig", new() { ["vorlaufMinuten"] = VorlaufRegel });
            }
            await s.EinstellungSpeichernAsync(taeglich, vorlauf, ct);
            return Results.NoContent();
        }).Berechtigung(Kernberechtigungen.UpdateAusfuehren);
        return app;
    }

    private const string VorlaufRegel = "Vorlauf zwischen 0 und 120 Minuten angeben.";

    private const string Demosperre = "Demobenutzer haben bekannte Passwörter und können deshalb keine Updates einspielen. Bitte mit einem eigenen Systemverwalter anmelden.";

    /// <summary>Dieselbe Regel wie für die Seite: das Recht und der Systemverwalter. Fragt die Datenbank, deshalb erst bei einer Warnung.</summary>
    private static async Task<bool> DarfSeiteAsync(HttpContext http) =>
        await http.RequestServices.GetRequiredService<IBerechtigungen>().HatAsync(Kernberechtigungen.UpdateAusfuehren, http.RequestAborted)
        && await http.RequestServices.GetRequiredService<Anmeldedienst>().IstSystemverwalterAsync();

    /// <summary>Schweigt der Betriebsdienst, ist sein letzter Stand kein Beleg: Gesichert wird auch ohne ihn.</summary>
    private static SicherungAusgabe? Sicherung(Betriebszustand? zustand, TimeProvider zeit) =>
        zustand?.Sicherung is { } s && Updatesteuerung.Antwortet(zustand, zeit) ? new SicherungAusgabe(s.Gut, s.Warnung(zeit.GetUtcNow())) : null;

    private static ZertifikatAusgabe? Zertifikat(Betriebszustand? zustand, TimeProvider zeit) =>
        zustand?.Zertifikat is { } z && Updatesteuerung.Antwortet(zustand, zeit) ? new ZertifikatAusgabe(z.Bis, z.Warnung(zeit.GetUtcNow())) : null;

    private static string? Schritt(UpdatelaufEintrag lauf, Betriebszustand? zustand) =>
        lauf.Status == Updatestatus.Beauftragt && zustand?.Lauf is { } l && l.Kennung == lauf.Id.ToString("N") ? l.Schritt : null;

    private static async Task<IResult> SeiteAsync(
        Updatesteuerung s, KernDbContext kern, BetriebsdienstOptionen optionen, Hostversion host, Anmeldedienst anmeldung, TimeProvider zeit, CancellationToken ct)
    {
        var zustand = s.Zustand;
        var dienst = !optionen.IstInstallation ? "keineInstallation"
            : zustand is null ? (optionen.Unterstuetzt ? "fehlt" : "nichtUnterstuetzt")
            : s.Antwortet(zustand) ? "bereit" : "antwortetNicht";
        var laeufe = await kern.Updatelaeufe.AsNoTracking().OrderByDescending(l => l.AngelegtAm).Take(20).ToListAsync(ct);
        var offen = laeufe.FirstOrDefault(l => Updatestatus.Offen(l.Status));
        var einstellung = await s.EinstellungAsync(ct);
        return Results.Ok(new UpdateseiteAusgabe(
            zeit.GetUtcNow(), optionen.Umgebung, host.Version, dienst, zustand?.Dienstversion, zustand?.Stoerung,
            optionen.Befehl(dienst),
            await anmeldung.IstDemobenutzerAsync() ? Demosperre : null,
            zustand?.Umgebungen ?? [],
            zustand?.Pruefung.Erfolg, zustand?.Pruefung.Versuch, zustand?.Pruefung.Fehler,
            [.. (zustand?.Pruefung.Versionen ?? []).Where(x => Versionsnummer.IstNeuer(x.Version, host.Version))
                .Select(x => new UpdateversionAusgabe(x.Version, x.Datum, x.Kandidat, x.Aenderungen, s.Sperrgrund(zustand!, x.Version)))],
            offen is null ? null : UpdatelaufAusgabe.Aus(offen, Schritt(offen, zustand)),
            [.. laeufe.Where(l => l != offen).Select(l => UpdatelaufAusgabe.Aus(l, null))],
            einstellung.TaeglichPruefen, einstellung.VorlaufMinuten, Sicherung(zustand, zeit), Zertifikat(zustand, zeit)));
    }

    private static async Task<IResult> StartenAsync(UpdateEingabe? e, Updatesteuerung s, Anmeldedienst anmeldung, IAktuellerBenutzer ich, CancellationToken ct)
    {
        var zustand = s.Zustand;
        if (!s.Antwortet(zustand))
        {
            return KeinDienst();
        }
        var version = e?.Version ?? "";
        if (s.Sperrgrund(zustand!, version) is { } grund)
        {
            return Konflikt("Update nicht möglich", grund);
        }
        if (e!.VorlaufMinuten is not { } vorlauf || vorlauf is < 0 or > Updatesteuerung.VorlaufMax)
        {
            return Anmeldedienst.Felder("Update nicht gestartet", new() { ["vorlaufMinuten"] = VorlaufRegel });
        }
        // Zuletzt und nur bei sonst gültiger Eingabe: jeder falsche Versuch zählt für die Kontosperre.
        if (!await anmeldung.PasswortBestaetigenAsync(e.Passwort, ct))
        {
            return Anmeldedienst.Felder("Update nicht gestartet", new() { ["passwort"] = "Passwort falsch, oder das Konto ist nach mehreren Fehlversuchen gesperrt." });
        }
        return await s.PlanenAsync(version, vorlauf, ich.Id ?? Guid.Empty, ich.Name, ct) is { } lauf
            ? Results.Accepted(value: UpdatelaufAusgabe.Aus(lauf, null))
            : Konflikt("Update läuft schon", "Es ist schon ein Update geplant oder in Arbeit.");
    }

    private static IResult Konflikt(string titel, string detail) => Results.Problem(title: titel, detail: detail, statusCode: StatusCodes.Status409Conflict);

    private static IResult KeinDienst() => Konflikt("Betriebsdienst antwortet nicht", $"Der {BetriebsdienstOptionen.Dienstbezeichnung} ist nicht eingerichtet oder läuft nicht.");
}
