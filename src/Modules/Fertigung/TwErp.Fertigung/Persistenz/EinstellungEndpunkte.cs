using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Betriebsart je Arbeitsplatzgruppe und der Katalog der Gründe; die Seite dazu ist OCO1.</summary>
internal static partial class EinstellungEndpunkte
{
    private const string Was = "Einstellung";
    private const string Grund = "Grund";
    private const int GruppenMax = 500;

    /// <summary>Länger soll ein Übergang ohne Chargenpflicht nicht laufen; verlängern lässt er sich.</summary>
    private const int UebergangMaxTage = 180;

    private sealed record Gruppenzeile(string Gruppe, IReadOnlyList<string> Arbeitsplaetze, bool NurFertig, bool MitPerson);

    private sealed record Grundzeile(string Schluessel, Grundart Art, string Bezeichnung, bool Gesperrt, int Version);

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", Lesen).Berechtigung(FertigungBerechtigungen.Sehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(FertigungBerechtigungen.EinstellungAendern);
        api.MapGet("/gruende", Gruende).Berechtigung(FertigungBerechtigungen.Sehen);
        api.MapPut("/gruende/{schluessel}", GrundPflegen).Berechtigung(FertigungBerechtigungen.EinstellungAendern);
    }

    private static async Task<IResult> Lesen(FertigungDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var e = await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        var plaetze = dienste.GetService<IArbeitsplatzAuskunft>() is { } auskunft ? await auskunft.AlleAsync(ct) : [];
        return Results.Ok(new
        {
            e.Version,
            e.OhneChargeBis,
            Gruppen = plaetze.GroupBy(p => p.Gruppe).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new Gruppenzeile(g.Key, [.. g.OrderBy(p => p.Nummer, StringComparer.Ordinal).Select(p => $"{p.Nummer} {p.Bezeichnung}")], e.NurFertig.Contains(g.Key), e.MitPerson.Contains(g.Key))),
        });
    }

    /// <summary>Die Betriebsart gilt sofort, die Person für Aufträge, die danach entstehen.</summary>
    private static async Task<IResult> Aendern(Einstellungseingabe e, FertigungDbContext db, IServiceProvider dienste, TimeProvider zeit, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        if (e.NurFertig is not { Length: <= GruppenMax } || e.MitPerson is not { Length: <= GruppenMax } || e.NurFertig.Concat(e.MitPerson).Any(g => g is not { Length: > 0 and <= 20 }))
        {
            return Antworten.Ungueltig(Was, "nurFertig", "Diese Arbeitsplatzgruppen gibt es nicht.");
        }
        var heute = Zeitgrenzen.Zu(zeit.GetUtcNow()).Heute;
        if (e.OhneChargeBis is { } bis && bis != satz?.OhneChargeBis && (bis < heute || bis > heute.AddDays(UebergangMaxTage)))
        {
            return Antworten.Ungueltig(Was, "ohneChargeBis", $"Ein Tag von heute bis {heute.AddDays(UebergangMaxTage):dd.MM.yyyy}.");
        }
        if (satz is null)
        {
            db.Einstellungen.Add(satz = new() { Id = Guid.CreateVersion7(), Version = 1 });
        }
        else
        {
            Antworten.NaechsteVersion(db, satz, e.Version);
        }
        (satz.OhneChargeBis, satz.NurFertig, satz.MitPerson, satz.GeaendertAm) = (e.OhneChargeBis, [.. e.NurFertig.Distinct().Order(StringComparer.Ordinal)], [.. e.MitPerson.Distinct().Order(StringComparer.Ordinal)], DateTimeOffset.UtcNow);
        return await Antworten.SichernOderKonfliktAsync(db, Was, ct) ?? await Lesen(db, dienste, ct);
    }

    private static async Task<IResult> Gruende(FertigungDbContext db, Fertigungsdienst dienst, CancellationToken ct)
    {
        var version = await db.Gruende.AsNoTracking().ToDictionaryAsync(g => g.Schluessel, g => g.Version, ct);
        return Results.Ok((await dienst.GruendeAsync(ct)).Select(g => new Grundzeile(g.Schluessel, g.Art, g.Bezeichnung, g.Gesperrt, version.GetValueOrDefault(g.Schluessel))));
    }

    /// <summary>Legt einen Grund an oder ändert ihn. Schlüssel und Art bleiben, denn alte Meldungen verweisen darauf.</summary>
    private static async Task<IResult> GrundPflegen(string schluessel, Grundpflege e, FertigungDbContext db, Fertigungsdienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IGrundkatalog>() is not null)
        {
            return Antworten.InVerwendung(Grund, "Die Gründe pflegt der gemeinsame Fehlerkatalog.", "wird hier nicht gepflegt");
        }
        var da = await db.Gruende.FirstOrDefaultAsync(g => g.Schluessel == schluessel, ct);
        if ((da?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Grund, da?.Version);
        }
        var art = da?.Art ?? Grundregeln.AbWerk.FirstOrDefault(g => g.Schluessel == schluessel)?.Art;
        var fehler = new Dictionary<string, string>();
        if (!Schluesselmuster().IsMatch(schluessel))
        {
            fehler["schluessel"] = "Großbuchstaben, Ziffern und Unterstrich, höchstens 40 Zeichen.";
        }
        if (Fertigungsregeln.Leer(e.Bezeichnung) is not { Length: <= Fertigungsregeln.ReferenzMaxLaenge })
        {
            fehler["bezeichnung"] = $"Bitte benennen, höchstens {Fertigungsregeln.ReferenzMaxLaenge} Zeichen.";
        }
        if (e.Art is not { } gewaehlt || !Enum.IsDefined(gewaehlt) || (art is { } alt && alt != gewaehlt))
        {
            fehler["art"] = art is null ? "Bitte wählen, wofür der Grund steht." : "Die Art eines vorhandenen Grundes ändert sich nicht.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Grund, fehler);
        }
        if (da is null)
        {
            db.Gruende.Add(da = new() { Id = Guid.CreateVersion7(), Schluessel = schluessel, Art = e.Art!.Value });
        }
        else
        {
            Antworten.NaechsteVersion(db, da, e.Version);
        }
        (da.Bezeichnung, da.Gesperrt) = (e.Bezeichnung!.Trim(), e.Gesperrt);
        return await Antworten.SichernOderKonfliktAsync(db, Grund, ct) ?? await Gruende(db, dienst, ct);
    }

    [GeneratedRegex("^[A-Z0-9_]{1,40}$")]
    private static partial Regex Schluesselmuster();
}
