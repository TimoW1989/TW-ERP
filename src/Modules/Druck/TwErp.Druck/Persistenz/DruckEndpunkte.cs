using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Druck.Persistenz;

/// <summary>Pflege von Briefkopf und Textbausteinen (OVT1) unter <c>/api/druck</c>; alles mit <see cref="DruckBerechtigungen.VorlageAendern"/>.</summary>
internal static class DruckEndpunkte
{
    private const string WasKopf = "Briefkopf";
    private const string WasLogo = "Logo";
    private const string WasText = "Textbaustein";

    public static void MapDruck(this RouteGroupBuilder api)
    {
        const string recht = DruckBerechtigungen.VorlageAendern;
        api.MapGet("/briefkopf", async (DruckDbContext db, CancellationToken ct) => Results.Ok(await BriefkopfAsync(db, ct))).Berechtigung(recht);
        api.MapPut("/briefkopf", BriefkopfSichern).Berechtigung(recht);
        api.MapGet("/briefkopf/aenderungen", KopfAenderungen).Berechtigung(recht);
        api.MapGet("/briefkopf/logo", LogoLesen).Berechtigung(recht);
        // Base64 macht aus 3 Byte 4 Zeichen, dazu die Angaben.
        api.MapPut("/briefkopf/logo", LogoSichern).Berechtigung(recht).WithMetadata(new RequestSizeLimitAttribute((Logoleser.MaxBytes * 4 / 3) + 4096));
        api.MapDelete("/briefkopf/logo", LogoLoeschen).Berechtigung(recht);
        api.MapGet("/textbausteine", async (DruckDbContext db, IServiceProvider dienste, CancellationToken ct) => Results.Ok(await TexteAsync(db, dienste, ct))).Berechtigung(recht);
        api.MapPost("/textbausteine", (TextbausteinEingabe e, DruckDbContext db, IServiceProvider dienste, CancellationToken ct) => TextSichernAsync(null, e, db, dienste, ct)).Berechtigung(recht);
        api.MapPut("/textbausteine/{id:guid}", (Guid id, TextbausteinEingabe e, DruckDbContext db, IServiceProvider dienste, CancellationToken ct) => TextSichernAsync(id, e, db, dienste, ct)).Berechtigung(recht);
        api.MapDelete("/textbausteine/{id:guid}", TextLoeschen).Berechtigung(recht);
        api.MapGet("/textbausteine/{id:guid}/aenderungen", TextAenderungen).Berechtigung(recht);
        api.MapGet("/muster", Muster).Berechtigung(recht);
    }

    /// <summary>Feste Auswahllisten, ohne Datenbank.</summary>
    public static object Stamm() => new
    {
        Belegarten = Enum.GetValues<Belegart>().Select(a => new { Wert = a.ToString(), Text = Belegaufbau.Art(a, Belegsprache.De) }),
        Rechtsformen = Rechtsformregel.Alle.Select(r => new
        {
            Wert = r.Form,
            r.Text,
            r.Grundlage,
            r.Hinweis,
            r.Register,
            r.MitKomplementaerin,
            r.Funktionen,
            Pflichtfelder = Pruefliste.Punkte.Where(p => p is { Stufe: Pruefstufe.Pflicht, Belegarten: null, Feld: not null } && p.Rechtsformen?.Invoke(r) != false).Select(p => p.Feld).Distinct(),
        }),
        Funktionen = Enum.GetValues<Funktion>().Select(f => new { Wert = f, Text = f.Text() }),
        Platzhalter = Platzhalter.Alle,
        // Was der Beleg ohne eigenen Textbaustein sagt; null = nichts, der Betrieb muss es hinterlegen.
        Saetze = Belegsaetze.Alle.Select(s => new { s.Platz, s.De, s.En }),
        Logo = new { Logoleser.MaxBytes, Logoleser.MaxKante },
    };

    // ---- Briefkopf ----

    /// <summary>Noch nicht gepflegt: leere Felder mit Version 0.</summary>
    private static async Task<BriefkopfAusgabe> BriefkopfAsync(DruckDbContext db, CancellationToken ct)
    {
        var b = await db.Briefkoepfe.AsNoTracking().FirstOrDefaultAsync(ct);
        var logo = await db.Logos.AsNoTracking().Select(l => new LogoAusgabe(l.Dateiname, l.Breite, l.Hoehe, l.Pruefsumme, l.Version)).FirstOrDefaultAsync(ct);
        return new(b?.Absenderzeile, b?.Kopfzeilen, b?.Zusatz, b?.ZusatzEn, b?.ZusatzPruefen ?? false, logo, b?.Version ?? 0);
    }

    private static async Task<IResult> BriefkopfSichern(BriefkopfEingabe e, DruckDbContext db, CancellationToken ct)
    {
        var fehler = Pruefe(e);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(WasKopf, fehler);
        }
        var b = await db.Briefkoepfe.FirstOrDefaultAsync(ct);
        if ((b?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(WasKopf, b?.Version);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (b is null)
        {
            b = new BriefkopfEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
            db.Briefkoepfe.Add(b);
        }
        else
        {
            Antworten.NaechsteVersion(db, b, e.Version);
        }
        b.Absenderzeile = Briefkopfregeln.Leer(e.Absenderzeile);
        b.Kopfzeilen = Briefkopfregeln.Leer(e.Kopfzeilen);
        b.Zusatz = Briefkopfregeln.Leer(e.Zusatz);
        b.ZusatzEn = Briefkopfregeln.Leer(e.ZusatzEn);
        // Der Hinweis entsteht nur bei der Übernahme alter Freitexte; hier lässt er sich nur erledigen.
        b.ZusatzPruefen = b.ZusatzPruefen && e.ZusatzPruefen;
        b.GeaendertAm = jetzt;
        return await SichernAsync(db, WasKopf, ct) ?? Results.Ok(await BriefkopfAsync(db, ct));
    }

    private static Dictionary<string, string> Pruefe(BriefkopfEingabe e)
    {
        var fehler = new Dictionary<string, string>();
        void Feld(string name, string? meldung)
        {
            if (meldung is not null)
            {
                fehler[name] = meldung;
            }
        }
        Feld("absenderzeile", Briefkopfregeln.Pruefe(e.Absenderzeile, Briefkopfregeln.AbsenderMaxLaenge, 1));
        Feld("kopfzeilen", Briefkopfregeln.Pruefe(e.Kopfzeilen, Briefkopfregeln.KopfMaxLaenge, Briefkopfregeln.KopfMaxZeilen));
        Feld("zusatz", Briefkopfregeln.Pruefe(e.Zusatz, Briefkopfregeln.ZusatzMaxLaenge, Briefkopfregeln.ZusatzMaxZeilen));
        Feld("zusatzEn", Briefkopfregeln.Pruefe(e.ZusatzEn, Briefkopfregeln.ZusatzMaxLaenge, Briefkopfregeln.ZusatzMaxZeilen));
        return fehler;
    }

    /// <summary>Zwei legen gleichzeitig den ersten Satz an: der zweite bekommt den üblichen Konflikt.</summary>
    public static async Task<IResult?> SichernAsync(DruckDbContext db, string was, CancellationToken ct)
    {
        try
        {
            return await Antworten.SichernAsync(db, was, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Antworten.Konflikt(was, null);
        }
    }

    /// <summary>Briefkopf und Logo zusammen, Neuestes zuerst.</summary>
    private static async Task<IResult> KopfAenderungen(DruckDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var kopf = await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(WasKopf, BriefkopfEintrag.Schluesselwort), rechte, ct);
        var logo = await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(WasLogo, BriefkopfEintrag.Schluesselwort), rechte, ct);
        return Results.Ok(kopf.Concat(logo).OrderByDescending(a => a.Zeit).Take(200));
    }

    // ---- Logo ----

    private static async Task<IResult> LogoLesen(DruckDbContext db, CancellationToken ct) =>
        await db.Logos.AsNoTracking().FirstOrDefaultAsync(ct) is { } l
            ? new Dateiantwort(l.Inhalt, l.Png ? "image/png" : "image/jpeg", l.Png ? "Logo.png" : "Logo.jpg")
            : Results.Problem(title: "Logo nicht gefunden", detail: "Es ist kein Logo hinterlegt.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> LogoSichern(LogoEingabe e, DruckDbContext db, CancellationToken ct)
    {
        var datei = new byte[((e.Inhalt?.Length ?? 0) * 3 / 4) + 3];
        if (string.IsNullOrEmpty(e.Inhalt) || !Convert.TryFromBase64String(e.Inhalt, datei, out var laenge))
        {
            return Antworten.Ungueltig(WasLogo, new Dictionary<string, string> { ["logo"] = "Die Datei fehlt oder ist unvollständig übertragen." });
        }
        var (logo, fehler) = Logoleser.Lesen(datei[..laenge]);
        if (logo is null)
        {
            return Antworten.Ungueltig(WasLogo, new Dictionary<string, string> { ["logo"] = fehler! });
        }
        var l = await db.Logos.FirstOrDefaultAsync(ct);
        if ((l?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(WasLogo, l?.Version);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (l is null)
        {
            l = new LogoEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
            db.Logos.Add(l);
        }
        else
        {
            Antworten.NaechsteVersion(db, l, e.Version);
        }
        LogoSetzen(l, logo, Dateiname(e.Dateiname), jetzt);
        return await SichernAsync(db, WasLogo, ct) ?? Results.Ok(await BriefkopfAsync(db, ct));
    }

    public static void LogoSetzen(LogoEintrag l, Logo logo, string dateiname, DateTimeOffset jetzt)
    {
        (l.Inhalt, l.Png, l.Breite, l.Hoehe) = (logo.Inhalt, logo.Png, logo.Breite, logo.Hoehe);
        l.Dateiname = dateiname;
        l.Pruefsumme = Convert.ToHexStringLower(SHA256.HashData(logo.Inhalt));
        l.GeaendertAm = jetzt;
    }

    /// <summary>Nur zur Anzeige: letzter Teil des Pfads ohne Steuerzeichen.</summary>
    private static string Dateiname(string? name)
    {
        var rein = string.Concat((name ?? "").Split('/', '\\')[^1].Where(z => !char.IsControl(z) && !char.IsSurrogate(z))).Trim();
        return rein.Length == 0 ? "Logo" : rein[..Math.Min(rein.Length, Textregeln.BezeichnungMaxLaenge)];
    }

    private static async Task<IResult> LogoLoeschen(int? version, DruckDbContext db, CancellationToken ct)
    {
        if (await db.Logos.FirstOrDefaultAsync(ct) is not { } l)
        {
            return Results.NoContent();
        }
        if (version is { } v && v != l.Version)
        {
            return Antworten.Konflikt(WasLogo, l.Version);
        }
        db.Logos.Remove(l);
        return await Antworten.SichernAsync(db, WasLogo, ct) ?? Results.NoContent();
    }

    // ---- Textbausteine ----

    private static async Task<IReadOnlyList<TextbausteinAusgabe>> TexteAsync(DruckDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var alle = await db.Textbausteine.AsNoTracking().ToListAsync(ct);
        var namen = new Dictionary<string, string>(StringComparer.Ordinal);
        if (dienste.GetService(typeof(IPartnerverzeichnis)) is IPartnerverzeichnis verzeichnis)
        {
            foreach (var nummer in alle.Select(t => t.Partner).OfType<string>().Distinct())
            {
                if (await verzeichnis.LesenAsync(nummer, Partnerbezugsart.Kunde, ct) is { } p)
                {
                    namen[nummer] = p.Name;
                }
            }
        }
        return [.. alle.OrderBy(t => t.Belegart).ThenBy(t => t.Platz).ThenBy(t => t.Kennung, StringComparer.Ordinal).ThenBy(t => t.Sprache)
            .Select(t => new TextbausteinAusgabe(t.Id, t.Kennung, t.Belegart, t.Platz, t.Sprache, t.Bezeichnung, t.Text, t.Partner, t.Partner is { } n ? namen.GetValueOrDefault(n) : null, t.Vorgabe, t.Version))];
    }

    private static async Task<IResult> TextSichernAsync(Guid? id, TextbausteinEingabe e, DruckDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var t = id is { } gesucht ? await db.Textbausteine.FirstOrDefaultAsync(x => x.Id == gesucht, ct) : null;
        if (t is null && id is { } fehlt)
        {
            return Antworten.NichtGefunden(WasText, fehlt);
        }
        if (t is not null && t.Version != e.Version)
        {
            return Antworten.Konflikt(WasText, t.Version);
        }
        // Kennung, Belegart, Platz und Sprache liegen nach dem Anlegen fest: sonst wechselte still die Vorgabe eines anderen Platzes.
        var kennung = t?.Kennung ?? Briefkopfregeln.Leer(e.Kennung)?.ToUpperInvariant();
        var (art, platz, sprache) = t is null ? (e.Belegart, e.Platz, e.Sprache) : (t.Belegart, t.Platz, t.Sprache);
        var fehler = Textregeln.Pruefe(kennung, e.Bezeichnung, e.Text, platz, e.Vorgabe);
        if (!Enum.IsDefined(art) || !Enum.IsDefined(platz) || !Enum.IsDefined(sprache))
        {
            fehler["belegart"] = "Belegart, Platz oder Sprache gibt es nicht.";
        }
        var partner = Briefkopfregeln.Leer(e.Partner);
        if (partner is not null && partner != t?.Partner)
        {
            var satz = dienste.GetService(typeof(IPartnerverzeichnis)) is IPartnerverzeichnis v && partner.Length <= Partnerangabe.NummerMaxLaenge ? await v.LesenAsync(partner, Partnerbezugsart.Kunde, ct) : null;
            if (satz is null)
            {
                fehler["partner"] = $"Einen Kunden mit der Nummer {partner[..Math.Min(partner.Length, Partnerangabe.NummerMaxLaenge)]} gibt es nicht.";
            }
            partner = satz?.Nummer;
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(WasText, fehler);
        }

        try
        {
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            var jetzt = DateTimeOffset.UtcNow;
            // Eine neue Vorgabe löst die bisherige ab; zuerst sichern, weil der Index je Platz nur eine zulässt.
            if (e.Vorgabe && await db.Textbausteine.FirstOrDefaultAsync(x => x.Vorgabe && x.Id != id && x.Belegart == art && x.Platz == platz && x.Sprache == sprache && x.Partner == partner, ct) is { } bisher)
            {
                bisher.Vorgabe = false;
                bisher.GeaendertAm = jetzt;
                Antworten.NaechsteVersion(db, bisher, bisher.Version);
                if (await Antworten.SichernAsync(db, WasText, ct) is { } konflikt)
                {
                    return konflikt;
                }
            }
            if (t is null)
            {
                t = new TextbausteinEintrag { Id = Guid.CreateVersion7(), Kennung = kennung!, Belegart = art, Platz = platz, Sprache = sprache, ErstelltAm = jetzt, Version = 1 };
                db.Textbausteine.Add(t);
            }
            else
            {
                Antworten.NaechsteVersion(db, t, e.Version);
            }
            t.Bezeichnung = e.Bezeichnung!.Trim();
            t.Text = Briefkopfregeln.Leer(e.Text)!;
            t.Partner = partner;
            t.Vorgabe = e.Vorgabe;
            t.GeaendertAm = jetzt;
            if (await Antworten.SichernAsync(db, WasText, ct) is { } problem)
            {
                return problem;
            }
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is { } index)
        {
            return index == DruckDbContext.IndexVorgabe
                ? Antworten.Konflikt(WasText, null)
                : Antworten.Ungueltig(WasText, new Dictionary<string, string> { ["kennung"] = $"Die Kennung {kennung} gibt es in dieser Sprache schon." });
        }
        return Results.Ok((await TexteAsync(db, dienste, ct)).Single(x => x.Id == t.Id));
    }

    private static async Task<IResult> TextLoeschen(Guid id, int? version, DruckDbContext db, CancellationToken ct)
    {
        var t = await db.Textbausteine.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null)
        {
            return Antworten.NichtGefunden(WasText, id);
        }
        if (version is { } v && v != t.Version)
        {
            return Antworten.Konflikt(WasText, t.Version);
        }
        db.Textbausteine.Remove(t);
        return await Antworten.SichernAsync(db, WasText, ct) ?? Results.NoContent();
    }

    private static async Task<IResult> TextAenderungen(Guid id, DruckDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var t = await db.Textbausteine.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is null ? Antworten.NichtGefunden(WasText, id) : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(WasText, t.Protokollschluessel, Von: t.ErstelltAm), rechte, ct));
    }

    // ---- Muster ----

    /// <summary>Muster mit den gesicherten Firmendaten und den Vorgabetexten; wird nie abgelegt.</summary>
    private static async Task<IResult> Muster(Belegsprache? sprache, Musterumfang? umfang, Belegart? belegart, IBelegdruck druck, IBelegtexte texte, CancellationToken ct)
    {
        var s = sprache ?? Belegsprache.De;
        var art = belegart ?? Belegart.Angebot;
        if (!Enum.IsDefined(art) || !Enum.IsDefined(s) || umfang is { } u && !Enum.IsDefined(u))
        {
            return Antworten.Ungueltig("Muster", new Dictionary<string, string> { ["belegart"] = "Belegart, Sprache oder Umfang gibt es nicht." });
        }
        async Task<string?> Vorgabe(Textplatz platz) => (await texte.PassendeAsync(art, platz, s, null, Musterbeleg.Werte, ct)).FirstOrDefault(t => t.Vorgabe)?.Text;
        var ergebnis = await druck.ErzeugenAsync(Musterbeleg.Erzeugen(umfang ?? Musterumfang.Kurz, s, await Vorgabe(Textplatz.Kopf), await Vorgabe(Textplatz.Fuss), art), ct);
        return ergebnis.Pdf is { } pdf
            ? new Dateiantwort(pdf, "application/pdf", ergebnis.Dateiname!)
            : Results.Problem(title: "Muster nicht möglich", detail: string.Join(" ", ergebnis.Fehler), statusCode: StatusCodes.Status400BadRequest);
    }
}

/// <summary>Datei zur Ansicht im Browser: fester Inhaltstyp ohne Raten, nichts lädt nach, nichts bleibt im Zwischenspeicher.</summary>
internal sealed class Dateiantwort(byte[] inhalt, string inhaltstyp, string dateiname) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var antwort = httpContext.Response;
        antwort.ContentType = inhaltstyp;
        antwort.ContentLength = inhalt.Length;
        antwort.Headers.ContentDisposition = $"inline; filename=\"{dateiname}\"";
        antwort.Headers.XContentTypeOptions = "nosniff";
        antwort.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'self'";
        antwort.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        antwort.Headers["Referrer-Policy"] = "no-referrer";
        antwort.Headers.CacheControl = "no-store";
        await antwort.Body.WriteAsync(inhalt, httpContext.RequestAborted);
    }
}

internal sealed record BriefkopfEingabe(string? Absenderzeile, string? Kopfzeilen, string? Zusatz, string? ZusatzEn, bool ZusatzPruefen, int Version);

/// <param name="ZusatzPruefen">Der Zusatz stammt aus dem früheren freien Seitenfuß und wurde noch nicht geprüft.</param>
internal sealed record BriefkopfAusgabe(string? Absenderzeile, string? Kopfzeilen, string? Zusatz, string? ZusatzEn, bool ZusatzPruefen, LogoAusgabe? Logo, int Version);

internal sealed record LogoAusgabe(string Dateiname, int Breite, int Hoehe, string Pruefsumme, int Version);

/// <param name="Inhalt">Base64.</param>
internal sealed record LogoEingabe(string? Dateiname, string? Inhalt, int Version);

internal sealed record TextbausteinEingabe(string? Kennung, Belegart Belegart, Textplatz Platz, Belegsprache Sprache, string? Bezeichnung, string? Text, string? Partner, bool Vorgabe, int Version);

internal sealed record TextbausteinAusgabe(Guid Id, string Kennung, Belegart Belegart, Textplatz Platz, Belegsprache Sprache, string Bezeichnung, string Text, string? Partner, string? Partnername, bool Vorgabe, int Version);
