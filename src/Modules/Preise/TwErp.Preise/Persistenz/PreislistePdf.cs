using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>
/// Preisliste als PDF über den Belegdienst: Absender, Seitenfuß, Pflichtangaben und Demobeleg wie bei jedem Beleg. Internes (Bemerkungen, Bearbeiter, andere Listen) kommt nie hinein.
/// Abgelegt wird nichts; die Preise einer freigegebenen Version ändern sich nicht mehr.
/// </summary>
internal static class PreislistePdf
{
    private const string Nettosatz = "zuzüglich Umsatzsteuer. Mengenstufen gelten für die ganze Menge einer Position. Maßgeblich ist der Tag, an dem die Bestellung eingeht.";
    private const int AnschriftzeileMax = 200;

    /// <summary>Entwurf mit Aufdruck; gültige und künftige Versionen als endgültiger Beleg. Was nicht mehr gilt, soll nicht mehr zum Kunden.</summary>
    public static async Task<IResult> Erzeugen(Guid id, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Preislisten.AsNoTracking().Include(x => x.Zeilen).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } l)
        {
            return Antworten.NichtGefunden(ListenEndpunkte.Was, id);
        }
        var heute = ListenEndpunkte.Heute();
        var abgeloest = await ListenEndpunkte.Abgeloeste(db, db.Preislisten.AsNoTracking().Where(x => x.Id == id), heute).AnyAsync(ct);
        var grund = Listenregeln.Stand(l.Status, l.GueltigAb, l.GueltigBis, abgeloest, heute) switch
        {
            Listenstand.Zurueckgezogen => "ist zurückgezogen",
            Listenstand.Abgelaufen => $"galt nur bis {Preistext.Tag(l.GueltigBis!.Value)}",
            Listenstand.Abgeloest => "ist durch eine neuere Version ersetzt",
            _ => null,
        };
        if (grund is not null)
        {
            return Antworten.InVerwendung(ListenEndpunkte.Was, $"Version {l.Kennung} {grund}.", "gibt es nicht mehr als PDF");
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck)
        {
            return Antworten.InVerwendung(ListenEndpunkte.Was, "Der Belegdruck ist nicht installiert.", "gibt es nicht als PDF");
        }
        var kunde = l.Kunde is { } nummer && dienste.GetService<IKundenAuskunft>() is { } stamm ? await stamm.LesenAsync(nummer, ct) : null;
        var artikel = l.Zeilen.Select(z => z.Artikel).OfType<string>().Distinct().ToList();
        var namen = artikel.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } auskunft ? (await auskunft.LesenAsync(artikel, ct)).ToDictionary(a => a.Nummer, a => a.Bezeichnung) : [];
        var werte = new Belegtextwerte(GueltigBis: l.GueltigBis);
        async Task<string?> Baustein(Textplatz platz) => dienste.GetService<IBelegtexte>() is not { } texte ? null
            : (await texte.PassendeAsync(Belegart.Preisliste, platz, Belegsprache.De, l.Kunde, werte, ct)).FirstOrDefault(t => t.Vorgabe)?.Text;
        var beleg = Beleg(l, kunde, namen, heute) with { Kopftext = Absaetze(l.Bezeichnung, await Baustein(Textplatz.Kopf)) };
        var ergebnis = await druck.ErzeugenAsync(beleg with { Fusstext = Absaetze(beleg.Fusstext, await Baustein(Textplatz.Fuss)) }, ct);
        return ergebnis.Pdf is { } pdf ? new Pdfantwort(pdf, ergebnis.Dateiname ?? "Preisliste.pdf")
            : Results.Problem(title: "PDF nicht möglich", detail: string.Join(" ", ergebnis.Fehler), statusCode: StatusCodes.Status400BadRequest,
                extensions: new Dictionary<string, object?> { ["fehlend"] = ergebnis.Fehler.Select(f => new { Text = f, ergebnis.Fehlend.FirstOrDefault(x => f.Contains($"{x.Bezeichnung} ({x.Grundlage})", StringComparison.Ordinal))?.Sprungziel }) });
    }

    /// <param name="namen">Bezeichnung je Artikelnummer.</param>
    internal static Beleg Beleg(PreislisteEintrag l, KundeInfo? kunde, IReadOnlyDictionary<string, string> namen, DateOnly heute) => new(Belegart.Preisliste, l.Nummer, heute)
    {
        Version = l.Versionsnummer,
        Zustand = l.Status == Listenstatus.Entwurf ? Belegzustand.Entwurf : Belegzustand.Endgueltig,
        Waehrung = l.Waehrung,
        Anschrift = l.Kunde is null ? ["An unsere Kunden"] : Anschrift(kunde) is { Count: > 0 } anschrift ? anschrift : [l.Kundenname ?? $"Kunde {l.Kunde}"],
        Partner = kunde?.Nummer ?? l.Kunde,
        Bezug =
        [
            new("Gültig ab", Preistext.Tag(l.GueltigAb)),
            new("Gültig bis", l.GueltigBis is { } bis ? Preistext.Tag(bis) : "eine neue Preisliste erscheint"),
            .. l.Kunde is { } nummer ? [new Belegangabe("Kundennummer", kunde?.Nummer ?? nummer)] : Array.Empty<Belegangabe>(),
        ],
        Kopftext = l.Bezeichnung,
        Positionen = [.. l.Zeilen.OrderBy(z => z.Nr).Select((z, i) => new Belegposition((i + 1).ToString(CultureInfo.InvariantCulture), Titel(z, namen), Unterzeilen(z, l.Waehrung), [])
        {
            Preisstufen = [.. z.Stufen.Select(s => new Preisstufe(new(s.AbMenge, z.Basis), new(s.Preis, z.Preismenge, z.Basis)))],
        })],
        Konditionen = new() { Nettopreise = true },
        Fusstext = $"Alle Preise in {l.Waehrung} {Nettosatz}",
    };

    private static string Titel(PreiszeileEintrag z, IReadOnlyDictionary<string, string> namen) => z.Artikel is { } artikel
        ? namen.GetValueOrDefault(artikel) ?? $"Artikel {artikel}"
        : string.Join(' ', new[] { z.Werkstoff, z.Sorte, z.Form, z.Farbe }.OfType<string>());

    private static IReadOnlyList<string> Unterzeilen(PreiszeileEintrag z, string waehrung) =>
    [
        .. z.Artikel is { } artikel ? [$"Art.-Nr. {artikel}{(z.ArtikelIndex is { } index ? $", Index {index}" : "")}"] : new[] { string.Join(" · ", new[] { Oberflaeche(z.Oberflaeche), Dicke(z.DickeVon, z.DickeBis) }.OfType<string>()) },
        .. z.Mindestpreis is { } mindest ? [$"mindestens {Preistext.Geld(mindest, waehrung)} je Position"] : Array.Empty<string>(),
    ];

    private static string? Oberflaeche(string? wert) => wert switch { Zuschnittregeln.Gehobelt => "beidseitig gehobelt", Zuschnittregeln.Pressblank => "pressblank", _ => wert };

    private static string Dicke(decimal? von, decimal? bis) => (von, bis) switch
    {
        (null, null) => "alle Dicken",
        (null, { } b) => $"bis {Preistext.Zahl(b)} mm dick",
        ({ } v, null) => $"ab {Preistext.Zahl(v)} mm dick",
        ({ } v, { } b) => v == b ? $"{Preistext.Zahl(v)} mm dick" : $"{Preistext.Zahl(v)} bis {Preistext.Zahl(b)} mm dick",
    };

    /// <summary>Rechnungsadresse des Kunden; ohne Ort nur sein Name: Eine Preisliste muss sagen, für wen sie gilt, zugestellt werden muss sie nicht.</summary>
    private static IReadOnlyList<string> Anschrift(KundeInfo? k)
    {
        if (k?.Rechnungsadresse is not { } r || string.IsNullOrWhiteSpace(r.Ort))
        {
            return k is null ? [] : [.. new[] { k.Name, k.Name2 }.Select(Listenregeln.Leer).OfType<string>()];
        }
        var name = Listenregeln.Leer(r.Empfaenger);
        IEnumerable<string?> zeilen = [name ?? k.Name, name is null ? k.Name2 : null, r.Strasse, r.Zusatz, $"{r.Plz} {r.Ort}", r.Land == "DE" ? null : Land(r.Land)];
        return [.. zeilen.Select(Listenregeln.Leer).OfType<string>().Select(z => z.Length > AnschriftzeileMax ? z[..AnschriftzeileMax] : z)];
    }

    private static string Land(string kennung)
    {
        try
        {
            return new RegionInfo(kennung).EnglishName.ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            return kennung;
        }
    }

    private static string? Absaetze(params string?[] texte) => texte.Select(Listenregeln.Leer).OfType<string>().ToList() is { Count: > 0 } l ? string.Join("\n\n", l) : null;
}

/// <summary>PDF zur Ansicht im Browser: fester Inhaltstyp ohne Raten, nichts lädt nach, nichts bleibt im Zwischenspeicher.</summary>
internal sealed class Pdfantwort(byte[] pdf, string dateiname) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var antwort = httpContext.Response;
        antwort.ContentType = "application/pdf";
        antwort.ContentLength = pdf.Length;
        antwort.Headers.ContentDisposition = $"inline; filename=\"{dateiname}\"";
        antwort.Headers.XContentTypeOptions = "nosniff";
        antwort.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'self'";
        antwort.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        antwort.Headers["Referrer-Policy"] = "no-referrer";
        antwort.Headers.CacheControl = "no-store";
        await antwort.Body.WriteAsync(pdf, httpContext.RequestAborted);
    }
}
