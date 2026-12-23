using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Zuschlagsregeln (OVK1) unter <c>/api/preise/regeln</c>.</summary>
internal static class RegelEndpunkte
{
    private const string Was = "Zuschlagsregel";
    private const string Doppelt = "Für denselben Kunden, dieselbe Preisgruppe und denselben Beginn gibt es diese Art schon.";

    public static void MapRegeln(this RouteGroupBuilder api)
    {
        var regeln = api.MapGroup("/regeln");
        regeln.MapGet("", async (PreiseDbContext db, CancellationToken ct) => Results.Ok(await AlleAsync(db, ct))).Berechtigung(PreiseBerechtigungen.ListeSehen);
        regeln.MapPost("", (RegelEingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) => SichernAsync(null, e, db, dienste, ct)).Berechtigung(PreiseBerechtigungen.RegelAendern);
        regeln.MapPut("/{id:guid}", (Guid id, RegelEingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) => SichernAsync(id, e, db, dienste, ct)).Berechtigung(PreiseBerechtigungen.RegelAendern);
        regeln.MapDelete("/{id:guid}", Loeschen).Berechtigung(PreiseBerechtigungen.RegelAendern);
        regeln.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(PreiseBerechtigungen.ListeSehen);
    }

    private static async Task<IReadOnlyList<RegelAusgabe>> AlleAsync(PreiseDbContext db, CancellationToken ct) =>
        [.. (await db.Regeln.AsNoTracking().ToListAsync(ct)).OrderBy(r => r.Art).ThenBy(r => r.Kunde is not null).ThenBy(r => r.Kunde, StringComparer.Ordinal)
            .ThenBy(r => r.Werkstoff, StringComparer.Ordinal).ThenBy(r => r.Sorte, StringComparer.Ordinal).ThenBy(r => r.DickeVon).ThenBy(r => r.GueltigAb).Select(Ausgabe)];

    private static RegelAusgabe Ausgabe(RegelEintrag r) => new(r.Id, r.Art, r.Bezug, r.Wert, r.Kunde, r.Kundenname, r.Werkstoff, r.Sorte, r.Form, r.Farbe, r.Oberflaeche, r.DickeVon, r.DickeBis, r.GueltigAb, r.GueltigBis,
        r.ImBeleg, r.Belegtext, r.Bemerkung, r.GeaendertAm, r.Version);

    private static async Task<IResult> SichernAsync(Guid? id, RegelEingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var satz = id is { } gesucht ? await db.Regeln.FirstOrDefaultAsync(r => r.Id == gesucht, ct) : null;
        if (id is { } fehlend && satz is null)
        {
            return Antworten.NichtGefunden(Was, fehlend);
        }
        if (satz is not null && satz.Version != e.Version)
        {
            return Antworten.Konflikt(Was, satz.Version);
        }
        var (regel, fehler) = Lesen(e);
        var bemerkung = Listenregeln.Leer(e.Bemerkung);
        if (bemerkung?.Length > Zuschlagsregeln.BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {Zuschlagsregeln.BemerkungMaxLaenge} Zeichen.";
        }
        var kundenname = satz?.Kundenname;
        // Wie bei den Listen: Geprüft wird nur, was neu ist, damit alte Regeln bearbeitbar bleiben.
        if (regel.Kunde is { } nummer && nummer != satz?.Kunde)
        {
            if (dienste.GetService<IKundenAuskunft>() is not { } stamm || await stamm.LesenAsync(nummer, ct) is not { } kunde)
            {
                fehler["kunde"] = $"Den Kunden {nummer} gibt es nicht.";
            }
            else
            {
                (regel, kundenname) = (regel with { Kunde = kunde.Nummer }, kunde.Kurzname);
            }
        }
        if (regel.Bereich is { Werkstoff.Length: > 0 } b && b.Werkstoff != satz?.Werkstoff && dienste.GetService<IWerkstoffAuskunft>() is { } werkstoffe
            && await werkstoffe.LesenAsync([b.Werkstoff], ct) is [])
        {
            fehler.TryAdd("werkstoff", $"Den Werkstoff {b.Werkstoff} gibt es nicht.");
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var jetzt = DateTimeOffset.UtcNow;
        if (satz is null)
        {
            satz = new RegelEintrag { Id = Guid.CreateVersion7(), ErstelltAm = jetzt, Version = 1 };
            db.Regeln.Add(satz);
        }
        else
        {
            Antworten.NaechsteVersion(db, satz, e.Version);
        }
        satz.Uebernehmen(regel, regel.Kunde is null ? null : kundenname, bemerkung);
        satz.GeaendertAm = jetzt;
        return await Antworten.SichernAsync(db, Was, "gueltigAb", Doppelt, ct) ?? (id is null ? Results.Created($"/api/preise/regeln/{satz.Id}", Ausgabe(satz)) : Results.Ok(Ausgabe(satz)));
    }

    private static (Zuschlagsregel Regel, Dictionary<string, string> Fehler) Lesen(RegelEingabe e)
    {
        var bereich = new Geltungsbereich(Listenregeln.Leer(e.Werkstoff) ?? "", Listenregeln.Leer(e.Sorte), Listenregeln.Leer(e.Form), Listenregeln.Leer(e.Farbe), Listenregeln.Leer(e.Oberflaeche), Kurz(e.DickeVon), Kurz(e.DickeBis));
        var regel = new Zuschlagsregel(e.Art ?? default, e.Bezug ?? default, e.Wert ?? 0m, Listenregeln.Leer(e.Kunde), bereich == new Geltungsbereich("") ? null : bereich, e.GueltigAb ?? default, e.GueltigBis,
            e.ImBeleg ?? true, Listenregeln.Leer(e.Belegtext));
        var fehler = Zuschlagsregeln.Pruefe(regel);
        if (e.Art is null)
        {
            fehler["art"] = "Bitte aus der Liste wählen.";
        }
        if (e.Bezug is null)
        {
            fehler["bezug"] = "Bitte aus der Liste wählen.";
        }
        if (e.Wert is null)
        {
            fehler["wert"] = "Der Wert fehlt; 0 = kein Zuschlag.";
        }
        if (e.GueltigAb is null)
        {
            fehler["gueltigAb"] = "„Gültig ab“ fehlt.";
        }
        return (regel, fehler);
        static decimal? Kurz(decimal? wert) => wert is { } w ? Listenregeln.Kurz(w) : null;
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, PreiseDbContext db, CancellationToken ct)
    {
        if (await db.Regeln.FirstOrDefaultAsync(r => r.Id == id, ct) is not { } satz)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != satz.Version)
        {
            return Antworten.Konflikt(Was, satz.Version);
        }
        db.Regeln.Remove(satz);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, PreiseDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Regeln.AnyAsync(r => r.Id == id, ct) ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, id.ToString()), rechte, ct)) : Antworten.NichtGefunden(Was, id);
}
