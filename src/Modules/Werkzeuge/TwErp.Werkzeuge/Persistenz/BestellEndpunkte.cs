using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Bestellvorschläge (WZ51). TW-ERP bestellt nichts; „bestellt“ ist nur ein Merker, damit niemand doppelt bestellt.</summary>
internal static class BestellEndpunkte
{
    private const string Was = "Bestellvorschlag";
    private const int PositionenMax = 200;

    private static readonly Listensortierung<KomponenteEintrag> Sortierung = new Listensortierung<KomponenteEintrag>("lieferant", k => k.Id)
        .Mit("lieferant", k => k.Lieferant, k => k.Lieferant == null, q => q.ThenBy(k => k.Nummer))
        .Mit("nummer", k => k.Nummer);

    public static void MapBestellvorschlaege(this RouteGroupBuilder api)
    {
        api.MapGet("/bestellvorschlaege", Lesen).Seitenweise<Vorschlagszeile>(Sortierung).Berechtigung(WerkzeugeBerechtigungen.Vorschlagen);
        api.MapPost("/bestellvorschlaege/bestellt", Bestellt).Berechtigung(WerkzeugeBerechtigungen.Vorschlagen);
    }

    /// <param name="bestellt">Statt der Vorschläge das, was bestellt und noch nicht da ist.</param>
    private static async Task<IResult> Lesen([AsParameters] Listenanfrage anfrage, bool? bestellt, WerkzeugeDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var alle = bestellt == true ? db.Komponenten.AsNoTracking().Where(k => k.Bestellt > 0) : Komponentenliste.Nachbestellen(db.Komponenten.AsNoTracking());
        var seite = await Komponentenliste.Gesucht(alle, anfrage.Suche, await rechte.HatAsync(WerkzeugeFeldrechte.PreisSehen, ct)).SeiteAsync(alle, anfrage, Sortierung, q => q, ct);
        return Results.Ok(new Listenseite<Vorschlagszeile>([.. seite.Zeilen.Select(k =>
        {
            var menge = Werkzeugdienst.Vorschlag(k);
            return new Vorschlagszeile(k.Nummer, k.Version, k.Bezeichnung, k.Kurztext, k.Hersteller, k.Bestellnummer, k.Lieferant, k.Partner, k.BestandNeu, k.Meldebestand ?? 0, k.Packung, menge, k.Bestellt, k.Bestellt > 0 ? k.BestelltAm : null, k.PreisEuro, k.PreisEuro * menge);
        })], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    private static async Task<IResult> Bestellt(Bestelleingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, CancellationToken ct)
    {
        var positionen = e.Positionen ?? [];
        if (positionen.Count is 0 or > PositionenMax || positionen.Any(p => Werkzeugregeln.Leer(p.Nummer) is null) || positionen.DistinctBy(p => p.Nummer).Count() != positionen.Count)
        {
            return Antworten.Ungueltig(Was, "positionen", $"Bitte 1 bis {PositionenMax} Komponenten auswählen, jede einmal.");
        }
        if (positionen.FirstOrDefault(p => p.Menge is not (>= 0 and <= Werkzeugregeln.MengeMax)) is { } falsch)
        {
            return Antworten.Ungueltig(Was, "positionen", $"{falsch.Nummer}: eine ganze Zahl von 0 bis {Werkzeugregeln.Zahl(Werkzeugregeln.MengeMax)}.");
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Feste Reihenfolge, damit zwei gleichzeitige Listen einander nicht blockieren.
        foreach (var p in positionen.OrderBy(p => p.Nummer, StringComparer.Ordinal))
        {
            if (await db.SperrenAsync(p.Nummer!, ct) is not { } k)
            {
                return Antworten.NichtGefunden(Werkzeugdienst.Was, p.Nummer!);
            }
            var menge = p.Menge!.Value;
            // Dieselbe Anfrage noch einmal. Trägt eine zweite Person dieselbe Menge ein, hat sie wohl selbst bestellt und muss es erfahren.
            if (k.Bestellt == menge && (menge == 0 || k.BestelltVon == dienst.Benutzer))
            {
                continue;
            }
            if (k.Bestellt != (p.Bisher ?? 0))
            {
                return Antworten.InVerwendung(Was, $"{k.Nummer}: Inzwischen sind {k.Bestellt} Stück bestellt. Bitte neu laden, bevor etwas doppelt bestellt wird.", "hat sich geändert");
            }
            Aenderungsprotokoll.Hinweis(db, KomponenteEintrag.Objektart, k.Nummer, menge == 0 ? $"Doch nicht bestellt ({k.Bestellt} Stück)" : $"Als bestellt gemerkt: {menge} Stück");
            (k.Bestellt, k.BestelltAm, k.BestelltVon) = (menge, menge == 0 ? null : dienst.Heute, menge == 0 ? null : dienst.Benutzer);
            if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
            {
                return problem;
            }
        }
        await transaktion.CommitAsync(ct);
        return Results.NoContent();
    }
}
