using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Scannen und Rückmelden (CO11).</summary>
internal static class RueckmeldungEndpunkte
{
    /// <summary>So viele Arbeitsgänge zeigt der Vorrat; mehr liest an einem Terminal niemand.</summary>
    private const int VorratMax = 100;

    public static void MapRueckmeldungen(this RouteGroupBuilder api)
    {
        api.MapGet("/scan/{code}", Scan).Berechtigung(FertigungBerechtigungen.Melden);
        api.MapGet("/vorrat", LiesVorrat).Berechtigung(FertigungBerechtigungen.Melden);
        api.MapPost("/rueckmeldungen", Melden).Berechtigung(FertigungBerechtigungen.Melden).ZweiVerbindungen();
        api.MapPost("/rueckmeldungen/{id:guid}/storno", Storno).Berechtigung(FertigungBerechtigungen.Korrigieren).ZweiVerbindungen();
        api.MapPost("/arbeitsgaenge/{id:guid}/klaerung", Klaeren).Berechtigung(FertigungBerechtigungen.Korrigieren).ZweiVerbindungen();
    }

    /// <summary>Karte oder getippte Nummer; findet den Arbeitsgang, der jetzt dran ist.</summary>
    /// <param name="arbeitsplatz">An dem das Gerät steht; ohne Angabe zählt nur die Reihenfolge.</param>
    private static async Task<IResult> Scan(string code, string? arbeitsplatz, FertigungDbContext db, Ausgabedienst ausgabe, Rueckmeldedienst meldungen, CancellationToken ct)
    {
        var gelesen = Scancode.Lies(code);
        if (gelesen is { Art: not Scancode.Fertigungsauftrag })
        {
            return Results.Problem(title: "Keine Auftragskarte", detail: $"Das ist ein Code für „{Scancode.Arten[gelesen.Art]}“. Bitte die Karte des Auftrags scannen.", statusCode: StatusCodes.Status400BadRequest);
        }
        // „4000001/0020“, wie es die Werkzeugausgabe schreibt; in der Adresse bleibt der Schrägstrich maskiert.
        var teile = (gelesen?.Schluessel ?? code.Trim().Replace("%2F", "/", StringComparison.OrdinalIgnoreCase)).Split('/', 2, StringSplitOptions.TrimEntries);
        var nummer = teile[0];
        if (await db.Voll.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } a)
        {
            return Antworten.NichtGefunden(FertigungsauftragEintrag.Objektart, nummer);
        }
        var platz = Fertigungsregeln.Leer(arbeitsplatz);
        var (naechster, hinweis) = Naechster(a, platz);
        if (teile.Length == 2)
        {
            if (a.Folge.FirstOrDefault(g => g.Nummer == teile[1]) is not { } gang)
            {
                return Results.Problem(title: "Nicht gefunden", detail: $"Der Auftrag {nummer} hat keinen Arbeitsgang {teile[1]}.", statusCode: StatusCodes.Status404NotFound);
            }
            (naechster, hinweis) = gang.Status is Gangstatus.Fertig or Gangstatus.Entfallen
                ? (naechster, $"Arbeitsgang {gang.Nummer} {gang.Bezeichnung} ist {(gang.Status == Gangstatus.Fertig ? "schon fertig gemeldet" : "entfallen")}.")
                : (gang, Vorgaenger(a, gang));
        }
        return Results.Ok(new Scanausgabe(await ausgabe.AusgabeAsync(a, ct, amGeraet: true), gelesen?.Karte, gelesen?.Karte is { } karte ? Rueckmeldedienst.Kartenbefund(a, karte) : null, naechster?.Id, hinweis,
            naechster is null ? [] : await meldungen.MaskenfelderAsync(a, naechster, Meldungsart.Fertig, ct)));
    }

    internal static (ArbeitsgangEintrag? Gang, string? Hinweis) Naechster(FertigungsauftragEintrag a, string? platz)
    {
        static ArbeitsgangEintrag? Dran(IEnumerable<ArbeitsgangEintrag> gaenge)
        {
            var offen = gaenge.Where(g => g.Status is not (Gangstatus.Fertig or Gangstatus.Entfallen)).ToList();
            return offen.Find(g => g.Status == Gangstatus.Laeuft) ?? offen.Find(g => g.Status == Gangstatus.Unterbrochen) ?? offen.FirstOrDefault();
        }
        var hier = platz is null ? null : Dran(a.Folge.Where(g => g.Arbeitsplatz == platz));
        var sonst = hier ?? Dran(a.Folge);
        var hinweis = sonst is null ? "An diesem Auftrag ist nichts mehr offen."
            : hier is null && platz is not null ? $"An {platz} ist für diesen Auftrag nichts offen. Dran ist Arbeitsgang {sonst.Nummer} {sonst.Bezeichnung}{(sonst.Arbeitsplatz is { } p ? $" an {p}" : "")}."
            : Vorgaenger(a, sonst);
        return (sonst, hinweis);
    }

    private static string? Vorgaenger(FertigungsauftragEintrag a, ArbeitsgangEintrag g) =>
        a.Vorher(g) is { Status: not Gangstatus.Fertig } vorher ? $"Arbeitsgang {vorher.Nummer} {vorher.Bezeichnung} ist noch nicht fertig gemeldet." : null;

    /// <summary>Was an einem Arbeitsplatz zu tun ist, nach Endtermin; ohne Arbeitsplatz nur die Auswahl.</summary>
    private static async Task<IResult> LiesVorrat(string? arbeitsplatz, FertigungDbContext db, Fertigungsdienst dienst, CancellationToken ct)
    {
        var offen = db.Arbeitsgaenge.AsNoTracking().Where(g => g.Status == Gangstatus.Offen || g.Status == Gangstatus.Laeuft || g.Status == Gangstatus.Unterbrochen);
        var meldbar = db.Fertigungsauftraege.AsNoTracking().Where(a => a.Status == Fertigungsstatus.Freigegeben || a.Status == Fertigungsstatus.InArbeit);
        var anzahl = await (from g in offen where g.Arbeitsplatz != null join a in meldbar on g.FertigungsauftragId equals a.Id group g by g.Arbeitsplatz! into x select new { x.Key, Anzahl = x.Count() }).ToListAsync(ct);
        var infos = await dienst.ArbeitsplaetzeAsync(anzahl.Select(x => x.Key), ct);
        List<Vorratsplatz> plaetze = [.. anzahl.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new Vorratsplatz(x.Key, infos.GetValueOrDefault(x.Key)?.Bezeichnung ?? x.Key, x.Anzahl))];
        if (Fertigungsregeln.Leer(arbeitsplatz) is not { } platz)
        {
            return Results.Ok(new Vorrat(plaetze, []));
        }
        var ids = await (from g in offen where g.Arbeitsplatz == platz join a in meldbar on g.FertigungsauftragId equals a.Id orderby g.Status == Gangstatus.Offen, a.Endtermin == null, a.Endtermin, a.Nummer, g.Folge select g.Id).Take(VorratMax).ToListAsync(ct);
        var auftraege = await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Arbeitsgaenge).Include(a => a.Halte).AsSplitQuery().Where(a => a.Arbeitsgaenge.Any(g => ids.Contains(g.Id))).ToListAsync(ct);
        var ueberfaellig = Auftragsliste.Ueberfaellig(dienst.Heute).Compile();
        var zeilen = auftraege.SelectMany(a => a.Arbeitsgaenge.Where(g => ids.Contains(g.Id)).Select(g => new Vorratszeile(a.Nummer, g.Id, g.Nummer, g.Bezeichnung, g.Arbeitsplatz, a.Artikel, a.ArtikelIndex, a.Bezeichnung,
            Math.Max(0, a.Eingang(g) - g.Mengen.Summe), a.Endtermin, ueberfaellig(a), g.Status, g.LaeuftSeit, a.Halte.Count > 0))).ToDictionary(z => z.Gang);
        return Results.Ok(new Vorrat(plaetze, [.. ids.Where(zeilen.ContainsKey).Select(id => zeilen[id])]));
    }

    private static async Task<IResult> Melden(Rueckmeldeauftrag meldung, IRueckmeldung dienst, CancellationToken ct) =>
        // Maschinen melden über den Vertrag; am Bildschirm sitzt immer ein Mensch.
        Antwort(await dienst.MeldenAsync(meldung with { Quelle = Meldequelle.Mensch }, ct));

    private static async Task<IResult> Storno(Guid id, Korrektur k, Rueckmeldedienst dienst, CancellationToken ct) => Antwort(await dienst.KorrigierenAsync(id, k, ct));

    private static async Task<IResult> Klaeren(Guid id, Klaerungseingabe e, Rueckmeldedienst dienst, CancellationToken ct) =>
        Antwort(await dienst.UmbuchenAsync(e.Schluessel, id, Mengentopf.Klaerung, new(e.Topf ?? Mengentopf.Klaerung, e.Menge ?? 0, Fertigungsregeln.Leer(e.Grund)), e.Stand, e.Bemerkung, ct));

    private static IResult Antwort(Rueckmeldeergebnis e) => e.Befund switch
    {
        Meldebefund.Gebucht or Meldebefund.Schongebucht => Results.Ok(new { e.Meldung, e.Stand, Schongebucht = e.Befund == Meldebefund.Schongebucht }),
        Meldebefund.NichtGefunden => Results.Problem(title: "Nicht gefunden", detail: e.Text ?? "Diese Meldung gibt es nicht.", statusCode: StatusCodes.Status404NotFound),
        Meldebefund.Ungueltig => Antworten.Ungueltig("Rückmeldung", e.Fehler),
        Meldebefund.Veraltet => Results.Problem(title: "Inzwischen gemeldet", detail: e.Text, statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["aktuelleVersion"] = e.Stand }),
        _ => Results.Problem(title: "Rückmeldung nicht möglich", detail: e.Text, statusCode: StatusCodes.Status409Conflict),
    };

    /// <summary>Alle Meldungen eines Auftrags, die neueste zuerst.</summary>
    public static async Task<IResult> Meldungen(string nummer, FertigungDbContext db, Fertigungsdienst dienst, CancellationToken ct)
    {
        if (await db.Fertigungsauftraege.AsNoTracking().Include(a => a.Arbeitsgaenge).FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } a)
        {
            return Antworten.NichtGefunden(FertigungsauftragEintrag.Objektart, nummer);
        }
        var alle = await db.Rueckmeldungen.AsNoTracking().Include(r => r.Zeilen).Where(r => r.FertigungsauftragId == a.Id).ToListAsync(ct);
        var storniert = alle.Select(r => r.Storniert).OfType<Guid>().ToHashSet();
        var letzte = alle.Where(r => r.Art != Meldungsart.Storno && !storniert.Contains(r.Id)).GroupBy(r => r.ArbeitsgangId).Select(g => g.MaxBy(r => r.Stand)!.Id).ToHashSet();
        var gruende = (await dienst.GruendeAsync(ct)).ToDictionary(g => g.Schluessel, g => g.Bezeichnung, StringComparer.Ordinal);
        string? Klartext(string? s) => s is null ? null : gruende.GetValueOrDefault(s, s);
        var gaenge = a.Arbeitsgaenge.ToDictionary(g => g.Id);
        return Results.Ok(alle.OrderByDescending(r => r.Zeit).ThenByDescending(r => r.Stand).Select(r => new Meldungsausgabe(r.Id, r.ArbeitsgangId, gaenge[r.ArbeitsgangId].Nummer, r.Art, r.Zeit, r.Quelle, r.Melder, r.Person, r.Phase, r.DauerMin,
            Klartext(r.Grund), r.Begruendung, r.Materialgrund, r.Bemerkung, [.. r.Zeilen.Select(z => new Mengenzeile(z.Topf, z.Menge, z.Grund))], storniert.Contains(r.Id), Fertigungsregeln.Meldbar(a.Status) && letzte.Contains(r.Id))));
    }
}
