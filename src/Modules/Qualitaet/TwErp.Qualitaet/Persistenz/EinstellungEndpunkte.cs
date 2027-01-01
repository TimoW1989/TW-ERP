using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Sicherheit;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Fehlerkatalog und Regeln; die Seite dazu ist OQM1.</summary>
internal static partial class EinstellungEndpunkte
{
    private const string Was = "Einstellung";
    private const string Fehlerart = "Fehlerart";

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", Lesen).Berechtigung(QualitaetBerechtigungen.Sehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(QualitaetBerechtigungen.EinstellungAendern);
        api.MapGet("/fehlerarten", Fehlerarten).Berechtigung(QualitaetBerechtigungen.Sehen);
        api.MapPut("/fehlerarten/{schluessel}", Pflegen).Berechtigung(QualitaetBerechtigungen.EinstellungAendern);
    }

    private static async Task<IResult> Lesen(QualitaetDbContext db, CancellationToken ct)
    {
        var e = await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        return Results.Ok(new Einstellungsausgabe(e.Version, e.AlleinFreigeben, e.FristTage, e.WirksamkeitTage));
    }

    private static async Task<IResult> Aendern(Einstellungseingabe e, QualitaetDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.FristTage is not (>= 1 and <= Reklamationsregeln.FristMaxTage))
        {
            fehler["fristTage"] = $"Von 1 bis {Reklamationsregeln.FristMaxTage} Tagen.";
        }
        if (e.WirksamkeitTage is not (>= 1 and <= Reklamationsregeln.FristMaxTage))
        {
            fehler["wirksamkeitTage"] = $"Von 1 bis {Reklamationsregeln.FristMaxTage} Tagen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if (satz is null)
        {
            db.Einstellungen.Add(satz = new() { Id = Guid.CreateVersion7(), Version = 1 });
        }
        else
        {
            Antworten.NaechsteVersion(db, satz, e.Version);
        }
        (satz.AlleinFreigeben, satz.FristTage, satz.WirksamkeitTage) = (e.AlleinFreigeben, e.FristTage!.Value, e.WirksamkeitTage!.Value);
        return await Antworten.SichernOderKonfliktAsync(db, Was, ct) ?? await Lesen(db, ct);
    }

    /// <summary>Der ganze Katalog, auch gesperrte; er ist so kurz, dass er auf eine Seite passt.</summary>
    private static async Task<IResult> Fehlerarten(QualitaetDbContext db, Katalogdienst katalog, CancellationToken ct)
    {
        var versionen = await db.Fehlerarten.AsNoTracking().ToDictionaryAsync(f => f.Schluessel, f => f.Version, StringComparer.Ordinal, ct);
        var vorhanden = (await katalog.GrundlageAsync(ct)).Concat(Fehlerkatalog.Eigene).Select(g => g.Schluessel).ToHashSet(StringComparer.Ordinal);
        return Results.Ok((await katalog.GruendeAsync(ct)).Select(g => new Fehlerartzeile(g.Schluessel, g.Art, g.Bezeichnung, g.Gesperrt, g.MitBefund, vorhanden.Contains(g.Schluessel), versionen.GetValueOrDefault(g.Schluessel))));
    }

    /// <summary>Ändert einen Grund oder legt ihn an. Gelöscht wird keiner: An alten Meldungen steht sein Schlüssel.</summary>
    private static async Task<IResult> Pflegen(string schluessel, Fehlerartpflege e, QualitaetDbContext db, Katalogdienst katalog, CancellationToken ct)
    {
        var da = await db.Fehlerarten.FirstOrDefaultAsync(f => f.Schluessel == schluessel, ct);
        if ((da?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Fehlerart, da?.Version);
        }
        var gruende = await katalog.GruendeAsync(ct);
        var bisher = gruende.FirstOrDefault(g => g.Schluessel == schluessel);
        var fehler = new Dictionary<string, string>();
        if (!Schluesselmuster().IsMatch(schluessel))
        {
            fehler["schluessel"] = "Großbuchstaben, Ziffern und Unterstrich, höchstens 40 Zeichen.";
        }
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            fehler["art"] = "Bitte wählen, wofür der Grund gilt.";
        }
        else if (bisher is not null && bisher.Art != art)
        {
            // Sonst stünde an alten Meldungen auf einmal ein Ausschussgrund bei Nacharbeit.
            fehler["art"] = "Die Art eines vorhandenen Grunds bleibt. Bitte einen neuen anlegen und diesen sperren.";
        }
        var bezeichnung = Qualitaetsregeln.Leer(e.Bezeichnung);
        if (bezeichnung is not { Length: <= Qualitaetsregeln.BezeichnungMaxLaenge })
        {
            fehler["bezeichnung"] = $"Bitte nennen, höchstens {Qualitaetsregeln.BezeichnungMaxLaenge} Zeichen.";
        }
        else if (gruende.Any(g => g.Schluessel != schluessel && g.Art == e.Art && string.Equals(g.Bezeichnung, bezeichnung, StringComparison.OrdinalIgnoreCase)))
        {
            fehler["bezeichnung"] = "Diesen Grund gibt es schon.";
        }
        if (e.Gesperrt && bisher is { Gesperrt: false } && !gruende.Any(g => g.Schluessel != schluessel && g.Art == e.Art && !g.Gesperrt))
        {
            fehler["gesperrt"] = "Von jeder Art muss ein Grund wählbar bleiben.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Fehlerart, fehler);
        }
        if (da is null)
        {
            db.Fehlerarten.Add(da = new() { Id = Guid.CreateVersion7(), Schluessel = schluessel, Version = 1 });
        }
        else
        {
            Antworten.NaechsteVersion(db, da, e.Version);
        }
        (da.Art, da.Bezeichnung, da.Gesperrt, da.MitBefund) = (e.Art!.Value, bezeichnung!, e.Gesperrt, e.MitBefund);
        if (await Antworten.SichernOderKonfliktAsync(db, Fehlerart, ct) is { } problem)
        {
            return problem;
        }
        katalog.Vergessen();
        return await Fehlerarten(db, katalog, ct);
    }

    [GeneratedRegex(@"\A[A-Z0-9_]{1,40}\z")]
    private static partial Regex Schluesselmuster();
}
