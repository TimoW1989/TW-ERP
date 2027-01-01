using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Index einer Zeichnung am Artikel; <c>Aktuell</c> ist der Vorschlag für neue Vorgänge.</summary>
public sealed record IndexAusgabe(
    Guid Id, string Index, string Status, bool Aktuell, DateOnly? GueltigAb, string Aenderungsgrund, string? Aenderungsnotiz,
    string? Sperrgrund, DateTimeOffset? FreigegebenAm, DateTimeOffset ErstelltAm);

/// <summary>Neuer Index „in Arbeit“; <paramref name="Version"/> ist die Version des Artikels.</summary>
public sealed record IndexEingabe(string? Index, DateOnly? GueltigAb, string? Aenderungsgrund, string? Aenderungsnotiz, int Version);

/// <summary>Freigeben, als aktuell setzen, sperren (mit Grund): Version des Artikels.</summary>
public sealed record IndexAktion(int Version, string? Grund = null);

/// <summary>
/// Zeichnungsindizes unter <c>/api/material/artikel/{id}/indizes</c>: anlegen und löschen („in Arbeit“) mit
/// <c>material.artikel.aendern</c>; freigeben, aktuell setzen und sperren mit <c>material.index.freigeben</c>.
/// Jede Aktion erhöht die Version des Artikels und steht in seinem Änderungsprotokoll („Index B: Status …“).
/// </summary>
internal static class ArtikelindexEndpunkte
{
    private const string Was = "Artikel";

    public static void MapArtikelindex(this RouteGroupBuilder api)
    {
        // Änderungsdienst, Vorstufe (F6): offene Vorgänge anderer Module mit ihrem Index.
        api.MapGet("/artikel/{id:guid}/indizes/verwendung", Verwendung).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/artikel/{id:guid}/indizes", Anlegen).Berechtigung(MaterialBerechtigungen.ArtikelAendern);
        api.MapDelete("/artikel/{id:guid}/indizes/{indexId:guid}", Loeschen).Berechtigung(MaterialBerechtigungen.ArtikelAendern);
        api.MapPost("/artikel/{id:guid}/indizes/{indexId:guid}/freigeben", (Guid id, Guid indexId, IndexAktion e, MaterialDbContext db, TimeProvider zeit, CancellationToken ct) =>
            AktionAsync(id, indexId, e, db, zeit, (alle, z) => Indexregeln.Freigeben(alle, z), ct)).Berechtigung(MaterialBerechtigungen.IndexFreigeben);
        api.MapPost("/artikel/{id:guid}/indizes/{indexId:guid}/aktuell", (Guid id, Guid indexId, IndexAktion e, MaterialDbContext db, TimeProvider zeit, CancellationToken ct) =>
            AktionAsync(id, indexId, e, db, zeit, (alle, z) => Indexregeln.Aktuell(alle, z), ct)).Berechtigung(MaterialBerechtigungen.IndexFreigeben);
        api.MapPost("/artikel/{id:guid}/indizes/{indexId:guid}/sperren", (Guid id, Guid indexId, IndexAktion e, MaterialDbContext db, TimeProvider zeit, CancellationToken ct) =>
            AktionAsync(id, indexId, e, db, zeit, (_, z) => Indexregeln.Sperren(z, e.Grund), ct)).Berechtigung(MaterialBerechtigungen.IndexFreigeben);
    }

    private static async Task<IResult> Verwendung(Guid id, MaterialDbContext db, IEnumerable<IIndexverwendung> module, CancellationToken ct)
    {
        if (await db.Artikel.AsNoTracking().Where(a => a.Id == id).Select(a => a.Nummer).FirstOrDefaultAsync(ct) is not { } nummer)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var offen = new List<Indexverwendung>();
        foreach (var m in module)
        {
            offen.AddRange(await m.OffeneAsync(nummer, ct));
        }
        return Results.Ok(offen);
    }

    private static IResult? Archiviert(ArtikelEintrag a) => a.Status == nameof(Artikelstatus.Archiviert)
        ? Antworten.InVerwendung(Was, $"Artikel {a.Nummer} ist archiviert und nicht änderbar; erst wieder aufnehmen (MM05).", "ist archiviert")
        : null;

    /// <summary>Aktueller zuerst, dann die übrigen vom neuesten zum ältesten.</summary>
    internal static IReadOnlyList<IndexAusgabe> Ausgaben(ArtikelEintrag a) =>
        [.. a.Indizes.OrderByDescending(i => i.Aktuell).ThenByDescending(i => i.ErstelltAm).ThenByDescending(i => i.Index, StringComparer.Ordinal)
            .Select(i => new IndexAusgabe(i.Id, i.Index, i.Status.ToString(), i.Aktuell, i.GueltigAb, i.Aenderungsgrund, i.Aenderungsnotiz, i.Sperrgrund, i.FreigegebenAm, i.ErstelltAm))];

    private static async Task<ArtikelEintrag?> LadenAsync(MaterialDbContext db, Guid id, CancellationToken ct)
    {
        var a = await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is not null)
        {
            Markieren(a);
        }
        return a;
    }

    private static async Task<IResult> Anlegen(Guid id, IndexEingabe e, MaterialDbContext db, HttpContext http, CancellationToken ct)
    {
        var a = await LadenAsync(db, id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (Archiviert(a) is { } archiviert)
        {
            return archiviert;
        }
        var fehler = Indexregeln.PruefeNeu(e.Index, e.Aenderungsgrund, e.Aenderungsnotiz, a.Indizes.Select(i => i.Index));
        if (!a.Zeichnungsteil || a.Zeichnungsnummer is null)
        {
            fehler["index"] = $"Artikel {a.Nummer} ist kein Zeichnungsteil mit Zeichnungsnummer.";
        }
        else if (Zeichnungsindex.IstOhne(e.Index))
        {
            fehler["index"] = "„Ohne“ steht für ein Teil ohne Zeichnung; hier den Index der Zeichnung eintragen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (!Zeichnungsindex.IstOffen(e.Index) && a.Indizes.Any(i => Zeichnungsindex.IstOffen(i.Index)))
        {
            // Fehlte der Index bisher, ist das der nachgereichte: Er ersetzt das Kennzeichen, eine zweite Zeile entsteht nicht.
            Vorartikeldienst.IndexErsetzen(db, a, e.Index!.Trim(), e.Aenderungsgrund!.Trim(), WerkstoffEndpunkte.Leer(e.Aenderungsnotiz), e.GueltigAb);
            var ergebnis = await SichernAsync(db, a, e.Version, jetzt, ct);
            if (ergebnis is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK })
            {
                await ArtikelindexDokumente.NachgereichtAsync(http.RequestServices, a.Nummer, e.Index!.Trim(), ct);
            }
            return ergebnis;
        }
        a.Indizes.Add(new ArtikelIndexEintrag
        {
            Index = e.Index!.Trim(),
            Status = Indexstatus.InArbeit,
            GueltigAb = e.GueltigAb,
            Aenderungsgrund = e.Aenderungsgrund!.Trim(),
            Aenderungsnotiz = WerkstoffEndpunkte.Leer(e.Aenderungsnotiz),
            ErstelltAm = jetzt,
        });
        return await SichernAsync(db, a, e.Version, jetzt, ct);
    }

    private static async Task<IResult> Loeschen(Guid id, Guid indexId, int? version, MaterialDbContext db, HttpContext http, CancellationToken ct)
    {
        var a = await LadenAsync(db, id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is not { } v || v != a.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (a.Indizes.FirstOrDefault(i => i.Id == indexId) is not { } z)
        {
            return Antworten.NichtGefunden("Index", indexId);
        }
        if (Indexregeln.Loeschen(z) is { } fehler)
        {
            return Antworten.Ungueltig(Was, new Dictionary<string, string> { ["index"] = fehler });
        }
        a.Indizes.Remove(z);
        var antwort = await SichernAsync(db, a, v, DateTimeOffset.UtcNow, ct);
        if (antwort is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK })
        {
            await ArtikelindexDokumente.GeloeschtAsync(http.RequestServices, a.Nummer, [z.Index], ct);
        }
        return antwort;
    }

    private static async Task<IResult> AktionAsync(Guid id, Guid indexId, IndexAktion e, MaterialDbContext db, TimeProvider zeit,
        Func<IReadOnlyCollection<IIndexzeile>, IIndexzeile, string?> regel, CancellationToken ct)
    {
        var a = await LadenAsync(db, id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (a.Indizes.FirstOrDefault(i => i.Id == indexId) is not { } z)
        {
            return Antworten.NichtGefunden("Index", indexId);
        }
        if (Archiviert(a) is { } archiviert)
        {
            return archiviert;
        }
        var vorher = z.Status;
        if (regel([.. a.Indizes], z) is { } fehler)
        {
            return Antworten.Ungueltig(Was, new Dictionary<string, string> { ["index"] = fehler });
        }
        var jetzt = zeit.GetUtcNow();
        if (vorher != Indexstatus.Freigegeben && z.Status == Indexstatus.Freigegeben)
        {
            Freigegeben(db, a, z, jetzt);
        }
        else if (vorher == Indexstatus.Freigegeben && z.Status == Indexstatus.Gesperrt)
        {
            db.Veroeffentlichen(new ArtikelindexGesperrt(a.Nummer, z.Index));
        }
        return await SichernAsync(db, a, e.Version, jetzt, ct);
    }

    private static void Freigegeben(MaterialDbContext db, ArtikelEintrag a, ArtikelIndexEintrag z, DateTimeOffset jetzt)
    {
        z.FreigegebenAm ??= jetzt;
        z.GueltigAb ??= Betriebsuhr.Tag(jetzt);
        // Ausgangsbuch: gespeichert mit derselben Transaktion wie die Freigabe, zugestellt vom Zusteller des Hosts.
        db.Veroeffentlichen(new ArtikelindexFreigegeben(a.Nummer, z.Index, z.GueltigAb, z.Aktuell));
    }

    /// <summary>
    /// Index zusammen mit dem Artikel freigeben: den genannten, sonst den jüngsten in Arbeit. Gesperrte und schon freigegebene
    /// bleiben, wie sie sind; ob danach etwas fehlt, sagt die Freigabeprüfung.
    /// </summary>
    internal static void MitArtikelFreigeben(MaterialDbContext db, ArtikelEintrag a, string? index)
    {
        Markieren(a);
        var z = a.Indizes.Where(i => i.Status == Indexstatus.InArbeit && !Zeichnungsindex.IstOffen(i.Index) && (string.IsNullOrWhiteSpace(index) || string.Equals(i.Index, index.Trim(), StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(i => i.ErstelltAm).ThenByDescending(i => i.Index, StringComparer.Ordinal).FirstOrDefault();
        if (z is null)
        {
            return;
        }
        Indexregeln.Freigeben([.. a.Indizes], z);
        Freigegeben(db, a, z, DateTimeOffset.UtcNow);
        a.Zeichnungsindex = z.Index;
    }

    /// <summary>Kennzeichen „aktuell“ aus dem Artikel setzen (gespeichert ist es nur dort).</summary>
    internal static void Markieren(ArtikelEintrag a)
    {
        foreach (var i in a.Indizes)
        {
            i.Aktuell = string.Equals(i.Index, a.Zeichnungsindex, StringComparison.Ordinal);
        }
    }

    /// <summary>Aktuellen Index in den Artikel übernehmen, Version erhöhen, sichern.</summary>
    private static async Task<IResult> SichernAsync(MaterialDbContext db, ArtikelEintrag a, int version, DateTimeOffset jetzt, CancellationToken ct)
    {
        a.Zeichnungsindex = a.Indizes.FirstOrDefault(i => i.Aktuell)?.Index;
        a.GeaendertAm = jetzt;
        Antworten.NaechsteVersion(db, a, version);
        return await Antworten.SichernAsync(db, Was, "index", "Den Index gibt es an diesem Artikel schon.", ct)
            ?? Results.Ok(ArtikelEndpunkte.Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }
}
