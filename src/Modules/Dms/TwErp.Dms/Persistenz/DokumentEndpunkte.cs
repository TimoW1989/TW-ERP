using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Dms.Persistenz;

/// <summary>Eine Version in der Ausgabe; <paramref name="Ansicht"/>: im Browser anzeigbar, sonst nur herunterladen.</summary>
internal sealed record VersionAusgabe(int Nummer, string Dateiname, long Groesse, bool Ansicht, DateTimeOffset AbgelegtAm, string AbgelegtVon, string? Grund);

internal sealed record EntferntAusgabe(DateTimeOffset Am, string Von, string? Grund);

/// <param name="Stand">Für Ändern, Entfernen und neue Version mitzusenden (Konflikterkennung).</param>
internal sealed record DokumentAusgabe(Guid Id, string Art, string Dateiname, int Stand, IReadOnlyList<VersionAusgabe> Versionen, EntferntAusgabe? Entfernt);

internal sealed record ArtEingabe(string? Art, int Stand, string? Grund);

internal sealed record EntfernenEingabe(int Stand, string? Grund);

/// <param name="Kunde">Nummer oder Name wie am Vorgang; damit zählen die gelernten Lagen dieses Kunden.</param>
internal sealed record Ausleseeingabe(string? Kunde);

/// <param name="Bestaetigt">Werte, die der Benutzer bestätigt hat; daraus lernt das Auslesen die Lage je Kunde.</param>
internal sealed record Uebernahmeeingabe(string? Modul, string? Objektart, string? Schluessel, string? Kunde, IReadOnlyDictionary<Zeichnungsfeld, string>? Bestaetigt);

/// <summary>
/// <c>/api/dms/dokumente</c>: auflisten, ablegen, ansehen, Art ändern, entfernen. Jeder Zugriff geht über das Objekt, auch der über die
/// Id eines Dokuments; ohne Recht am Objekt antwortet er wie bei einem unbekannten Dokument mit 404.
/// </summary>
internal static class DokumentEndpunkte
{
    public static void MapDokumente(this RouteGroupBuilder api)
    {
        api.MapGet("/dokumente", Liste).Berechtigung(DmsBerechtigungen.Sehen).PrueftSelbst(DmsBerechtigungen.Entfernen);
        api.MapPost("/dokumente", Ablegen).Berechtigung(DmsBerechtigungen.Ablegen).ZweiVerbindungen(eigeneGrenze: true);
        api.MapPut("/dokumente/{id:guid}", ArtAendern).Berechtigung(DmsBerechtigungen.Ablegen).ZweiVerbindungen();
        api.MapPost("/dokumente/{id:guid}/entfernen", Entfernen).Berechtigung(DmsBerechtigungen.Entfernen).ZweiVerbindungen();
        api.MapGet("/dokumente/{id:guid}/versionen/{nummer:int}/inhalt", Inhalt).Berechtigung(DmsBerechtigungen.Sehen).PrueftSelbst(DmsBerechtigungen.Entfernen);
        api.MapGet("/dokumente/{id:guid}/aenderungen", Aenderungen).Berechtigung(DmsBerechtigungen.Sehen);

        // Auslesen und Ansehen gehen wie der Inhalt über das Recht am Objekt; im Eingang hat es nur, wer die Datei hochgeladen hat.
        api.MapPost("/dokumente/{id:guid}/versionen/{nummer:int}/auslesen", async (Guid id, int nummer, Ausleseeingabe e, IZeichnungsauslesung auslesung, CancellationToken ct) =>
            await auslesung.AuslesenAsync(new(id, nummer), e.Kunde, ct) is var gelesen && gelesen.Stand == Auslesestand.NichtGefunden ? NichtGefunden() : Results.Ok(gelesen)).Berechtigung(DmsBerechtigungen.Sehen);
        api.MapGet("/dokumente/{id:guid}/versionen/{nummer:int}/seite/{seite:int}", Seite).Berechtigung(DmsBerechtigungen.Sehen);
        api.MapGet("/dokumente/{id:guid}/versionen/{nummer:int}/anhang/{anhang:int}", Anhang).Berechtigung(DmsBerechtigungen.Sehen);
        api.MapPost("/eingang/{eingang:guid}/uebernehmen", Uebernehmen).Berechtigung(DmsBerechtigungen.Ablegen).ZweiVerbindungen(eigeneGrenze: true);
        api.MapDelete("/eingang/{eingang:guid}", async (Guid eingang, Dokumenteingang dienst, CancellationToken ct) =>
        {
            await dienst.VerwerfenAsync(eingang, ct);
            return Results.NoContent();
        }).Berechtigung(DmsBerechtigungen.Ablegen);
    }

    private static async Task<IResult> Seite(Guid id, int nummer, int seite, Zeichnungsauslesung auslesung, HttpContext http, CancellationToken ct)
    {
        if (await auslesung.SeiteAsync(new(id, nummer), seite, ct) is not { } png)
        {
            return Results.Problem(title: "Kein Bild", detail: "Zu dieser Seite gibt es kein Bild. Bitte die Datei öffnen.", statusCode: StatusCodes.Status404NotFound);
        }
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(png, "image/png");
    }

    /// <summary>Anhang einer Mail zum Weiterreichen an die Ablage: immer als namenloser Download, nie zum Anzeigen. Typ und Name prüft das Ablegen.</summary>
    private static async Task<IResult> Anhang(Guid id, int nummer, int anhang, Zeichnungsauslesung auslesung, HttpContext http, CancellationToken ct)
    {
        if (await auslesung.AnhangAsync(new(id, nummer), anhang, ct) is not { } inhalt)
        {
            return Results.Problem(title: "Kein Anhang", detail: "Diesen Anhang gibt es nicht, oder er lässt sich nicht lesen. Bitte die Mail öffnen.", statusCode: StatusCodes.Status404NotFound);
        }
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(inhalt, "application/octet-stream", "anhang.bin");
    }

    private static async Task<IResult> Uebernehmen(Guid eingang, Uebernahmeeingabe e, IDokumenteingang dienst, CancellationToken ct) =>
        await dienst.UebernehmenAsync(eingang, new(e.Modul ?? "", e.Objektart ?? "", e.Schluessel ?? ""), e.Kunde, e.Bestaetigt, ct) is var ergebnis && ergebnis.Dokument is { } d
            ? Results.Ok(Ablageausgabe(ergebnis, d))
            : Problem(ergebnis);

    private static object Ablageausgabe(Ablageergebnis ergebnis, DokumentInfo d) =>
        new { Befund = ergebnis.Befund.ToString(), d.Id, Art = d.Art.ToString(), Version = d.Versionen[0].Nummer, d.Versionen[0].Dateiname };

    /// <summary>Dokumente am Objekt samt dem, was der Benutzer dort darf; <paramref name="entfernte"/> nur mit dem Recht zum Entfernen.</summary>
    private static async Task<IResult> Liste(string? modul, string? objektart, string? schluessel, bool? entfernte, DmsDbContext db, Dokumentzugriff zugriff, HttpContext http, CancellationToken ct)
    {
        if (await zugriff.FindeAsync(new(modul ?? "", objektart ?? "", schluessel ?? ""), ct) is not { } objekt)
        {
            return NichtGefunden();
        }
        var alle = entfernte == true;
        if (alle && !objekt.Rechte.Entfernen)
        {
            return Endpunktschutz.KeineBerechtigung(http.RequestServices, DmsBerechtigungen.Entfernen);
        }
        var dokumente = await db.Dokumente.AsNoTracking().Include(d => d.Versionen).AmObjekt(objekt.Bezug).Where(d => alle || d.EntferntAm == null)
            .OrderBy(d => d.ErstelltAm).ThenBy(d => d.Id).ToListAsync(ct);
        return Results.Ok(new
        {
            Objekt = new { objekt.Rechte.Bezeichnung, DarfAblegen = objekt.Rechte.Ablegen, DarfEntfernen = objekt.Rechte.Entfernen, objekt.Rechte.Festgeschrieben, DarfFestesAendern = objekt.Rechte.FestesAendern },
            Dokumente = dokumente.Select(Ausgabe),
        });
    }

    private static DokumentAusgabe Ausgabe(DokumentEintrag d) => new(d.Id, d.Art.ToString(), d.Dateiname, d.Version,
        [.. d.Versionen.OrderByDescending(v => v.Nummer).Select(v => new VersionAusgabe(v.Nummer, v.Dateiname, v.Groesse, Dateitypen.HatAnsicht(v.Inhaltstyp), v.ErstelltAm, v.ErstelltVon, v.Grund))],
        d.EntferntAm is { } am ? new(am, d.EntferntVon ?? "", d.Grund) : null);

    private static async Task<IResult> Ablegen(HttpContext http, IDokumentablage ablage, DmsOptionen optionen, CancellationToken ct)
    {
        if (!http.Request.HasJsonContentType())
        {
            return Results.Problem(title: "Nur JSON", detail: "Der Inhalt muss application/json sein.", statusCode: StatusCodes.Status415UnsupportedMediaType);
        }
        // Base64 macht aus 3 Byte 4 Zeichen; dazu die Angaben und Trennzeichen.
        var grenze = (optionen.MaxBytes * 4 / 3) + (1024 * 1024);
        if (http.Request.ContentLength > grenze)
        {
            return Problem(new(Ablagebefund.ZuGross, null, "datei", $"Die Datei ist größer als {optionen.MaxMegabyte} MB."));
        }
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } koerper)
        {
            koerper.MaxRequestBodySize = grenze;
        }
        try
        {
            var anfrage = new Ablageanfrage(http.Request.BodyReader);
            var kopf = await anfrage.KopfAsync(ct);
            if (!ArtLesen(kopf.Art, out var art))
            {
                return Problem(new(Ablagebefund.Ungueltig, null, "art", $"Die Dokumentart {kopf.Art} gibt es nicht."));
            }
            Guid? dokument = null;
            if (kopf.Dokument is { } d)
            {
                if (!Guid.TryParse(d, out var id))
                {
                    return NichtGefunden();
                }
                dokument = id;
            }
            var auftrag = new Ablageauftrag(new(kopf.Modul ?? "", kopf.Objektart ?? "", kopf.Schluessel ?? ""), kopf.Dateiname ?? "", art, dokument, kopf.Stand, kopf.Grund);
            await using var inhalt = anfrage.Inhalt();
            var ergebnis = await ablage.AblegenAsync(auftrag, inhalt, ct);
            return ergebnis.Dokument is { } neu
                ? Results.Json(Ablageausgabe(ergebnis, neu),
                    statusCode: ergebnis.Befund == Ablagebefund.Angelegt ? StatusCodes.Status201Created : StatusCodes.Status200OK)
                : Problem(ergebnis);
        }
        catch (JsonException)
        {
            return Results.Problem(title: "Ablage nicht lesbar", detail: "Die Übertragung war unvollständig oder nicht lesbar. Bitte noch einmal versuchen.", statusCode: StatusCodes.Status400BadRequest);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Results.Problem(title: "Zeit überschritten", detail: "Die Übertragung hat zu lange gedauert. Bitte noch einmal versuchen.", statusCode: StatusCodes.Status408RequestTimeout);
        }
    }

    /// <summary>Art aus der Anfrage; leer = Vorschlag des Systems. Belege legt nur ein Modul ab.</summary>
    private static bool ArtLesen(string? text, out Dokumentart? art)
    {
        art = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }
        var gefunden = Ablageregeln.Waehlbar.Where(a => a.ToString() == text).ToList();
        art = gefunden.Count == 1 ? gefunden[0] : null;
        return art is not null;
    }

    private static async Task<IResult> ArtAendern(Guid id, ArtEingabe e, DmsDbContext db, Dokumentzugriff zugriff, Dokumentablage ablage, CancellationToken ct)
    {
        if (!ArtLesen(e.Art, out var art) || art is not { } neu)
        {
            return Problem(new(Ablagebefund.Ungueltig, null, "art", "Bitte eine Dokumentart wählen."));
        }
        return await AendernAsync(id, e.Stand, db, zugriff, ablage, (dokument, rechte, bestand) =>
        {
            if (dokument.Art == neu)
            {
                return null;
            }
            if (Ablageregeln.PruefeArt(dokument.Bestand(), neu, e.Grund, rechte, bestand) is { } abgelehnt)
            {
                return abgelehnt;
            }
            dokument.Art = neu;
            dokument.Grund = string.IsNullOrWhiteSpace(e.Grund) ? null : e.Grund.Trim();
            dokument.Version++;
            return null;
        }, ct);
    }

    private static Task<IResult> Entfernen(Guid id, EntfernenEingabe e, DmsDbContext db, Dokumentzugriff zugriff, Dokumentablage ablage, CancellationToken ct) =>
        AendernAsync(id, e.Stand, db, zugriff, ablage, (dokument, rechte, _) =>
        {
            if (Ablageregeln.PruefeEntfernen(dokument.Bestand(), e.Grund, rechte) is { } abgelehnt)
            {
                return abgelehnt;
            }
            ablage.Entfernen(dokument, e.Grund!);
            return null;
        }, ct);

    /// <summary>Gemeinsamer Ablauf: Objekt sperren, Rechte und Stand prüfen, ändern, sichern.</summary>
    private static async Task<IResult> AendernAsync(Guid id, int stand, DmsDbContext db, Dokumentzugriff zugriff, Dokumentablage ablage,
        Func<DokumentEintrag, Objektrechte, IReadOnlyList<Bestand>, Entscheidung?> aendern, CancellationToken ct)
    {
        if (await BezugAsync(db, id, ct) is not { } bezug)
        {
            return NichtGefunden();
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await ablage.SperreObjektAsync(bezug, ct);
        if (await zugriff.FindeAsync(bezug, ct) is not { } objekt)
        {
            return NichtGefunden();
        }
        var dokumente = await ablage.LadenAsync(bezug, ct);
        if (dokumente.FirstOrDefault(d => d.Id == id) is not { } dokument)
        {
            return NichtGefunden();
        }
        if (dokument.Version != stand)
        {
            return Problem(new(Ablagebefund.Konflikt, null, Meldung: $"{dokument.Dateiname} wurde inzwischen von jemand anderem geändert. Bitte neu laden."));
        }
        if (aendern(dokument, objekt.Rechte, [.. dokumente.Select(d => d.Bestand())]) is { } abgelehnt)
        {
            return Problem(new(abgelehnt.Befund, null, abgelehnt.Feld, abgelehnt.Meldung));
        }
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
        return Results.Ok(Ausgabe(dokument));
    }

    private static async Task<Objektbezug?> BezugAsync(DmsDbContext db, Guid id, CancellationToken ct) =>
        await db.Dokumente.AsNoTracking().Where(d => d.Id == id).Select(d => new Objektbezug(d.Modul, d.Objektart, d.Schluessel)).FirstOrDefaultAsync(ct);

    private static async Task<IResult> Inhalt(Guid id, int nummer, bool? ansicht, DmsDbContext db, Dokumentzugriff zugriff, CancellationToken ct)
    {
        if (await BezugAsync(db, id, ct) is not { } bezug || await zugriff.FindeAsync(bezug, ct) is not { } objekt)
        {
            return NichtGefunden();
        }
        var entfernteAuch = objekt.Rechte.Entfernen;
        var version = await db.Dokumente.AsNoTracking().Where(d => d.Id == id && (d.EntferntAm == null || entfernteAuch))
            .SelectMany(d => d.Versionen).Where(v => v.Nummer == nummer).FirstOrDefaultAsync(ct);
        return version is null ? NichtGefunden() : new Dateiantwort(version, ansicht == true);
    }

    private static async Task<IResult> Aenderungen(Guid id, DmsDbContext db, Dokumentzugriff zugriff, IBerechtigungen rechte, CancellationToken ct) =>
        await BezugAsync(db, id, ct) is { } bezug && await zugriff.FindeAsync(bezug, ct) is not null
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Dokument", id.ToString()), rechte, ct))
            : NichtGefunden();

    private static IResult NichtGefunden() => Problem(new(Ablagebefund.NichtGefunden, null, Meldung: "Das Dokument oder sein Objekt gibt es nicht, oder Sie dürfen es nicht sehen."));

    private static IResult Problem(Ablageergebnis e)
    {
        var (titel, status) = e.Befund switch
        {
            Ablagebefund.NichtGefunden => ("Nicht gefunden", StatusCodes.Status404NotFound),
            Ablagebefund.KeinRecht => ("Keine Berechtigung", StatusCodes.Status403Forbidden),
            Ablagebefund.Konflikt => ("Dokument wurde inzwischen geändert", StatusCodes.Status409Conflict),
            Ablagebefund.ZuGross => ("Datei zu groß", StatusCodes.Status413PayloadTooLarge),
            _ => ("Dokument ungültig", StatusCodes.Status400BadRequest),
        };
        return Results.Problem(title: titel, detail: e.Meldung, statusCode: status,
            extensions: e.Feld is null ? null : new Dictionary<string, object?> { ["errors"] = new Dictionary<string, string[]> { [e.Feld] = [e.Meldung ?? ""] } });
    }
}

/// <summary>
/// Liefert eine Datei aus, blockweise aus der Datenbank. Dateien sind fremder Inhalt: fester Inhaltstyp ohne Raten, nur PDF und Bilder
/// im Browser, alles andere als Download, und eine Inhaltsrichtlinie, unter der nichts nachlädt oder ausgeführt wird.
/// </summary>
internal sealed class Dateiantwort(DokumentversionEintrag version, bool ansicht) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var ct = httpContext.RequestAborted;
        var antwort = httpContext.Response;
        var disposition = new ContentDispositionHeaderValue(ansicht && Dateitypen.HatAnsicht(version.Inhaltstyp) ? "inline" : "attachment");
        disposition.SetHttpFileName(version.Dateiname);
        antwort.ContentType = version.Inhaltstyp;
        antwort.ContentLength = version.Groesse;
        antwort.Headers.ContentDisposition = disposition.ToString();
        antwort.Headers.XContentTypeOptions = "nosniff";
        antwort.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'self'";
        antwort.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        antwort.Headers["Referrer-Policy"] = "no-referrer";
        // Rechte können sich ändern: nichts im Zwischenspeicher des Browsers lassen.
        antwort.Headers.CacheControl = "no-store";

        var db = httpContext.RequestServices.GetService(typeof(DmsDbContext)) as DmsDbContext ?? throw new InvalidOperationException("DmsDbContext fehlt.");
        // Je Block eine kurze Abfrage: ein langsamer Empfänger hält keine Datenbankverbindung.
        for (var nummer = 0; ; nummer++)
        {
            var daten = await db.Dateien.Where(d => d.Id == version.DateiId).Join(db.Bloecke, d => d.Id, b => b.DateiId, (d, b) => b)
                .Where(b => b.Nummer == nummer).Select(b => b.Daten).FirstOrDefaultAsync(ct);
            if (daten is null)
            {
                return;
            }
            await antwort.Body.WriteAsync(daten, ct);
        }
    }
}
