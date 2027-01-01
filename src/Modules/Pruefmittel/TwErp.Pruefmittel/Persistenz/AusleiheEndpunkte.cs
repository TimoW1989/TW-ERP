using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Domain;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Zeile des Journals mit ihrem Prüfmittel.</summary>
internal sealed class Ausleihblick
{
    public required AusleiheEintrag Ausleihe { get; init; }

    public required PruefmittelEintrag Mittel { get; init; }
}

/// <summary>Ausgabe und Rückgabe (PM21) unter <c>/api/pruefmittel/ausgaben</c>. Wer keine Ausgabe führt, bucht hier nichts, und nirgends sonst erscheint etwas davon.</summary>
internal static class AusleiheEndpunkte
{
    private const string Was = "Ausgabe";

    /// <summary>So viele Namen aus dem Journal stehen neben den Benutzern zur Wahl.</summary>
    private const int NamenMax = 200;

    public static readonly Listensortierung<Ausleihblick> Sortierung = new Listensortierung<Ausleihblick>("-seit", x => x.Ausleihe.Id)
        .Mit("seit", x => x.Ausleihe.Seit)
        .Mit("pruefmittel", x => x.Mittel.Nummer)
        .Mit("an", x => x.Ausleihe.An);

    public static void MapAusgaben(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/ausgaben");
        g.MapGet("", Suchen).Seitenweise<Ausleihzeile>(Sortierung).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapGet("/ziele", Ziele).Berechtigung(PruefmittelBerechtigungen.AusgabeBuchen);
        g.MapPost("", Ausgeben).Berechtigung(PruefmittelBerechtigungen.AusgabeBuchen);
        g.MapPost("/{nummer}/rueckgabe", Zuruecknehmen).Berechtigung(PruefmittelBerechtigungen.AusgabeBuchen);
    }

    /// <param name="verlauf">Auch, was schon zurück ist.</param>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, bool? verlauf, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var heute = dienst.Heute;
        var alle = db.Ausleihen.AsNoTracking().Join(db.Pruefmittel.AsNoTracking(), a => a.PruefmittelId, p => p.Id, (a, p) => new Ausleihblick { Ausleihe = a, Mittel = p });
        var bestand = verlauf == true ? alle : alle.Where(x => x.Ausleihe.ZurueckAm == null);
        var nummern = anfrage.NurNummern;
        var gesucht = (nummern.Count > 0 ? bestand.Where(x => nummern.Contains(x.Mittel.Nummer)) : bestand).Suche(anfrage.Suche, x => x.Mittel.Nummer, x => x.Mittel.Bezeichnung, x => x.Mittel.Seriennummer, x => x.Ausleihe.An, x => x.Ausleihe.Arbeitsplatz);
        var seite = await gesucht.SeiteAsync(bestand, anfrage, Sortierung, q => q, ct);
        return Results.Ok(new Listenseite<Ausleihzeile>([.. seite.Zeilen.Select(x => Ausleihzeile.Aus(x.Ausleihe, x.Mittel, heute))], seite.Treffer, seite.Gesamt, seite.Seite, seite.Groesse));
    }

    private static async Task<IResult> Ziele(PruefmittelDbContext db, Pruefmitteldienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var personen = await PersonenAsync(dienste, ct);
        var ab = dienst.Jetzt.AddYears(-1);
        var namen = await db.Ausleihen.AsNoTracking().Where(a => a.Seit >= ab).Select(a => a.An).Distinct().OrderBy(n => n).Take(NamenMax).ToListAsync(ct);
        var plaetze = dienste.GetService<IArbeitsplatzAuskunft>() is { } auskunft ? await auskunft.AlleAsync(ct) : [];
        return Results.Ok(new Ausgabeziele(Ich(personen, dienst), [.. personen.Select(p => Gekuerzt(p.Name)).Concat(namen).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)], [.. plaetze.Select(p => new Platzwahl(p.Nummer, p.Bezeichnung))]));
    }

    private static async Task<IReadOnlyList<Personeninfo>> PersonenAsync(IServiceProvider dienste, CancellationToken ct) => dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis ? await verzeichnis.PersonenAsync(ct) : [];

    private static string Ich(IReadOnlyList<Personeninfo> personen, Pruefmitteldienst dienst) => Gekuerzt(personen.FirstOrDefault(p => p.Anmeldename == dienst.Benutzer)?.Name ?? dienst.Benutzer);

    /// <summary>Namen von Benutzern dürfen länger sein als das Feld „An“.</summary>
    internal static string Gekuerzt(string name) => name.Length <= Pruefmittelregeln.TextMaxLaenge ? name : name[..Pruefmittelregeln.TextMaxLaenge].TrimEnd();

    /// <summary>Gibt aus, was heute benutzt werden darf. Scannen zwei Geräte dasselbe, bekommt es das erste; das zweite erfährt, wer es hat.</summary>
    private static async Task<IResult> Ausgeben(Ausleiheingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var nummer = Pruefmittelregeln.Leer(e.Pruefmittel);
        var (an, platz) = (Pruefmittelregeln.Leer(e.An), Pruefmittelregeln.Leer(e.Arbeitsplatz));
        if (nummer is null)
        {
            return Antworten.Ungueltig(Was, "pruefmittel", "Bitte das Prüfmittel scannen.");
        }
        if (an?.Length > Pruefmittelregeln.TextMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "an", $"Höchstens {Pruefmittelregeln.TextMaxLaenge} Zeichen.");
        }
        if (platz is not null && (platz.Length > 20 || (dienste.GetService<IArbeitsplatzAuskunft>() is { } plaetze && !(await plaetze.LesenAsync([platz], ct)).ContainsKey(platz))))
        {
            return Antworten.Ungueltig(Was, "arbeitsplatz", $"Den Arbeitsplatz {platz} gibt es nicht.");
        }
        an ??= Ich(await PersonenAsync(dienste, ct), dienst);
        AusleiheEintrag? neu = null;
        var (problem, akte) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            if (a.Ausleihe is { } da)
            {
                return Antworten.InVerwendung(Pruefmitteldienst.Was, $"{a.Mittel.Nummer} hat {da.An}{(da.Arbeitsplatz is { } p ? $" an Platz {p}" : "")}.", "ist schon ausgegeben");
            }
            if (Versandregeln.Ausgabehindernis(a.Mittel.Stand, dienst.Heute) is { } hindernis)
            {
                return Antworten.InVerwendung(Pruefmitteldienst.Was, hindernis, "wird nicht ausgegeben");
            }
            db.Ausleihen.Add(neu = new() { Id = Guid.CreateVersion7(), PruefmittelId = a.Mittel.Id, An = an, Arbeitsplatz = platz, Seit = dienst.Jetzt, AusgegebenVon = dienst.Benutzer });
            return null;
        }, ct, nurVorgang: true);
        return problem ?? Results.Created($"/api/pruefmittel/ausgaben?nummern={Uri.EscapeDataString(nummer)}", Ausleihzeile.Aus(neu!, akte!.Mittel, dienst.Heute));
    }

    /// <summary>Zurück geht immer, auch gesperrt oder überfällig: Dann sagt die Antwort, dass es niemand mehr nehmen darf.</summary>
    private static async Task<IResult> Zuruecknehmen(string nummer, Rueckgabeeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        AusleiheEintrag? zurueck = null;
        var (problem, akte) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            if (a.Ausleihe is not { } da)
            {
                return Antworten.InVerwendung(Pruefmitteldienst.Was, $"{a.Mittel.Nummer} ist nicht ausgegeben.", "ist schon zurück");
            }
            if (e.Ausgabe is { } gesehen && gesehen != da.Id)
            {
                return Antworten.InVerwendung(Pruefmitteldienst.Was, $"{a.Mittel.Nummer} hat inzwischen {da.An}. Bitte noch einmal scannen.", "ist neu ausgegeben");
            }
            (da.ZurueckAm, da.ZurueckVon, da.Rueckgabe) = (dienst.Jetzt, dienst.Benutzer, Rueckgabeart.InOrdnung);
            zurueck = da;
            return null;
        }, ct, nurVorgang: true);
        return problem ?? Results.Ok(Ausleihzeile.Aus(zurueck!, akte!.Mittel, dienst.Heute) with { Hindernis = Pruefmittelregeln.Hindernis(akte.Mittel.Stand, dienst.Heute) });
    }
}
