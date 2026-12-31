using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Chargen am Auftrag: zuordnen, Rest zurück, Aufkleber und Sperrkarte, Verfolgung einer Charge.</summary>
internal static class MaterialEndpunkte
{
    public static void MapMaterial(this RouteGroupBuilder api)
    {
        api.MapPost("/auftraege/{nummer}/material", Zuordnen).Berechtigung(FertigungBerechtigungen.Melden).ZweiVerbindungen();
        api.MapPost("/auftraege/{nummer}/rest", Rest).Berechtigung(FertigungBerechtigungen.Melden).ZweiVerbindungen();
        api.MapGet("/auftraege/{nummer}/sperrkarte.pdf", Sperrkarte).Berechtigung(FertigungBerechtigungen.HaltSetzen);
        api.MapPost("/materialbuchungen/{id:guid}/storno", Zuruecknehmen).Berechtigung(FertigungBerechtigungen.Melden).ZweiVerbindungen();
        api.MapGet("/materialbuchungen/{id:guid}/aufkleber.pdf", Aufkleber).Berechtigung(FertigungBerechtigungen.Melden);
        api.MapPost("/materialbuchungen/{id:guid}/gedruckt", Gedruckt).Berechtigung(FertigungBerechtigungen.Melden);
        api.MapGet("/chargen/{nummer}/verfolgung", Chargenverfolgung.Lesen).Berechtigung(FertigungBerechtigungen.Sehen);
    }

    private static async Task<IResult> Zuordnen(string nummer, Zuordnungseingabe e, Materialdienst dienst, CancellationToken ct) => Antwort(await dienst.ZuordnenAsync(nummer, e, ct));

    private static async Task<IResult> Rest(string nummer, Resteingabe e, Materialdienst dienst, CancellationToken ct) => Antwort(await dienst.RestAsync(nummer, e, ct));

    private static async Task<IResult> Zuruecknehmen(Guid id, Ruecknahmeeingabe e, Materialdienst dienst, CancellationToken ct) => Antwort(await dienst.ZuruecknehmenAsync(id, e, ct));

    private static async Task<IResult> Gedruckt(Guid id, Materialdienst dienst, CancellationToken ct) =>
        await dienst.GedrucktAsync(id, ct) ? Results.NoContent() : Results.Problem(title: "Nicht gefunden", detail: "Diesen Rest gibt es nicht.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Antwort(Rueckmeldeergebnis e) => e.Befund switch
    {
        Meldebefund.Gebucht or Meldebefund.Schongebucht => Results.Ok(new { Buchung = e.Meldung, e.Text, Schongebucht = e.Befund == Meldebefund.Schongebucht }),
        Meldebefund.NichtGefunden => Results.Problem(title: "Nicht gefunden", detail: e.Text, statusCode: StatusCodes.Status404NotFound),
        Meldebefund.Ungueltig => Antworten.Ungueltig("Material", e.Fehler),
        _ => Results.Problem(title: "Zuordnung nicht möglich", detail: e.Text, statusCode: StatusCodes.Status409Conflict),
    };

    /// <summary>Aufkleber eines zurückgelegten Rests. Ändert nichts und lässt sich beliebig wiederholen; „gedruckt“ meldet die Oberfläche danach.</summary>
    private static async Task<IResult> Aufkleber(Guid id, FertigungDbContext db, Fertigungsdienst dienst, IServiceProvider dienste, TimeProvider zeit, CancellationToken ct)
    {
        if (await db.GebuchteEinsaetze.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.Art == Materialbuchung.Rest, ct) is not { } e)
        {
            return Results.Problem(title: "Nicht gefunden", detail: "Diesen Rest gibt es nicht.", statusCode: StatusCodes.Status404NotFound);
        }
        if (dienste.GetService<IAufkleberdruck>() is not { } druck)
        {
            return OhneDruck();
        }
        var nummer = await db.Fertigungsauftraege.Where(a => a.Id == e.FertigungsauftragId).Select(a => a.Nummer).FirstAsync(ct);
        // Die Quelle, nicht das Reststück: Sie gibt es immer schon, auch wenn der Abgleich noch läuft.
        var lage = e.Charge is { } c && dienste.GetService<IChargen>() is { } chargen ? await chargen.LageAsync(c, ct) : null;
        var artikel = await dienst.ArtikelAsync(lage?.Charge.Artikel, ct);
        var code = e.Restcharge is { } r && new Scancode(Scancode.Charge, r).Text is var t && Scancode.Lies(t)?.Schluessel == r ? t : null;
        var datei = await druck.ErzeugenAsync([new("Reststück", e.Restcharge ?? e.Material, code, lage?.Charge.Artikel ?? (e.Restcharge is null ? null : e.Material), lage?.Bezeichnung, e.Masse,
            $"{Chargenverfolgung.Zahl(e.Menge)} {Einheiten.Anzeige(e.Einheit)}", lage?.Charge.Schmelze is { } s ? $"Schmelze {s}" : lage?.LieferantenCharge is { } l ? $"Lieferantencharge {l}" : null,
            lage?.Charge.RezyklatAnteilProzent > 0m ? $"Regenerat {Chargenverfolgung.Zahl(Math.Round(lage.Charge.RezyklatAnteilProzent, 1, MidpointRounding.AwayFromZero))} %" : artikel?.Rezyklat == "Neuware" ? "Neuware" : null,
            $"aus {(e.Charge is { } q ? $"Charge {q}, " : "")}{Losabgleich.Fuehrung(nummer)}", Zeitgrenzen.Zu(zeit.GetUtcNow()).Heute, lage is not null && Sperrabgleich.Sperrtext(lage) is not null)], ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }

    /// <summary>Sperrkarte zum angehaltenen Auftrag, mit allen Gründen.</summary>
    private static async Task<IResult> Sperrkarte(string nummer, FertigungDbContext db, IServiceProvider dienste, TimeProvider zeit, CancellationToken ct)
    {
        if (await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Halte).FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } a)
        {
            return Antworten.NichtGefunden(FertigungsauftragEintrag.Objektart, nummer);
        }
        if (a.Halte.Count == 0)
        {
            return Antworten.InVerwendung(FertigungsauftragEintrag.Objektart, $"Fertigungsauftrag {nummer} ist nicht angehalten.", "ist frei");
        }
        if (dienste.GetService<IAufkleberdruck>() is not { } druck)
        {
            return OhneDruck();
        }
        var datei = await druck.SperrkarteAsync(new(Losabgleich.Fuehrung(nummer), new Scancode(Scancode.Fertigungsauftrag, nummer).Text, a.Artikel, a.ArtikelIndex, a.Bezeichnung,
            string.Join(" ", a.Halte.OrderBy(h => h.Seit).Select(h => h.Grund)), Zeitgrenzen.Zu(a.Halte.Min(h => h.Seit)).Heute, Zeitgrenzen.Zu(zeit.GetUtcNow()).Heute), ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }

    private static IResult OhneDruck() => Results.Problem(title: "Kein Druck eingerichtet", detail: "Das Modul Belegdruck fehlt.", statusCode: StatusCodes.Status409Conflict);
}
