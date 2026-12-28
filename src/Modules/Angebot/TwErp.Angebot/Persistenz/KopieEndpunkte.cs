using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Angebot kopieren oder seine offenen Positionen übernehmen: erst Vorschau, dann ein neuer Entwurf mit eigener Nummer. Das alte Angebot bleibt, wie es ist.</summary>
internal static class KopieEndpunkte
{
    private const string Was = AngebotEintrag.Art;

    public static void MapKopie(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/angebote/{id:guid}/kopie");
        g.MapPost("/vorschau", Vorschau).Berechtigung(AngebotBerechtigungen.Anlegen).PrueftSelbst(AngebotBerechtigungen.PreisAendern);
        g.MapPost("", Anlegen).Berechtigung(AngebotBerechtigungen.Anlegen).PrueftSelbst(AngebotBerechtigungen.PreisAendern).ZweiVerbindungen();
    }

    private static Task<AngebotEintrag?> LesenAsync(AngebotDbContext db, Guid id, CancellationToken ct) =>
        db.Angebote.AsNoTracking().Include(x => x.Positionen).Include(x => x.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);

    private static async Task<IResult> Vorschau(Guid id, KopieEingabe e, AngebotDbContext db, Kopierdienst kopierer, IBerechtigungen rechte, CancellationToken ct)
    {
        if (await LesenAsync(db, id, ct) is not { } vorlage)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var (kunde, feld, fehler) = await kopierer.KundeAsync(vorlage, e, ct);
        if (kunde is null)
        {
            return Antworten.Ungueltig(Was, feld!, fehler!);
        }
        var darf = await rechte.HatAsync(AngebotBerechtigungen.PreisAendern, ct);
        var offene = Kopierregeln.HatOffene(Angebotsdienst.Kopierposten(vorlage));
        var art = e.Art ?? (offene ? Kopierart.Offene : Kopierart.Alles);
        var k = await kopierer.BauenAsync(vorlage, art, kunde, darf ? e : e with { Handpreise = false }, nurAuswahl: false, ct);
        var a = k.Angebot;
        var gesperrt = kunde.Befund?.Zulaessigkeit == Zulaessigkeit.Gesperrt;
        return Results.Ok(new Kopievorschau(vorlage.Version, Guid.NewGuid(), art, offene, a.Partner, a.Kunde, kunde.Gleicher, a.Sprache, a.Waehrung, vorlage.Waehrung, a.GueltigBis, k.Handpreise, darf,
            gesperrt ? kunde.Befund!.Meldung ?? "Der Kunde ist gesperrt." : null,
            [.. kunde.Befund is { Zulaessigkeit: Zulaessigkeit.Warnung, Meldung: { } warnung } ? [warnung] : Array.Empty<string>(), .. k.Hinweise], k.Positionen));
    }

    private static async Task<IResult> Anlegen(Guid id, KopieEingabe e, AngebotDbContext db, INummernkreise nummern, Angebotsdienst dienst, Kopierdienst kopierer, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.Schluessel is not { } schluessel || schluessel == Guid.Empty)
        {
            return Antworten.Ungueltig(Was, "schluessel", "Der Schlüssel aus der Vorschau fehlt.");
        }
        if (await VorhandenAsync(db, schluessel, ct) is { } schon)
        {
            return Results.Ok(await dienst.AusgabeAsync(schon, ct));
        }
        if (await LesenAsync(db, id, ct) is not { } vorlage)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (vorlage.Version != e.Version)
        {
            return Antworten.Konflikt(Was, vorlage.Version);
        }
        if (e.Handpreise && !await rechte.HatAsync(AngebotBerechtigungen.PreisAendern, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, AngebotBerechtigungen.PreisAendern, $"Nicht angelegt: Nachlässe und Preise von Hand übernimmt nur, wer das Recht „Nachlass und Preis von Hand, freie Positionen“ hat ({AngebotBerechtigungen.PreisAendern}).");
        }
        var (kunde, feld, fehler) = await kopierer.KundeAsync(vorlage, e, ct);
        if (kunde is null)
        {
            return Antworten.Ungueltig(Was, feld!, fehler!);
        }
        if (kunde.Befund?.Zulaessigkeit == Zulaessigkeit.Gesperrt)
        {
            return Antworten.InVerwendung(Was, kunde.Befund.Meldung ?? "Der Kunde ist gesperrt.", "lässt sich nicht anlegen");
        }
        var art = e.Art ?? Kopierart.Alles;
        var a = (await kopierer.BauenAsync(vorlage, art, kunde, e, nurAuswahl: true, ct)).Angebot;
        if (a.Positionen.Count == 0)
        {
            return Antworten.Ungueltig(Was, "positionen", art == Kopierart.Offene && e.Positionen is null ? "In diesem Angebot ist nichts offen." : "Bitte mindestens eine Position wählen.");
        }
        a.Kopierschluessel = schluessel;
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Der zweite Klick wartet hier und bekommt das Angebot des ersten.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "kopie", schluessel)}, 0))", ct);
        if (await VorhandenAsync(db, schluessel, ct) is { } erstes)
        {
            return Results.Ok(await dienst.AusgabeAsync(erstes, ct));
        }
        a.Nummer = (await nummern.NaechsteAsync(Angebotsregeln.Nummernkreis, ct)).Text;
        db.Angebote.Add(a);
        AngebotEndpunkte.Sperrvermerk(db, a, kunde.Befund, "Kopiert");
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return Results.Created($"/api/angebot/angebote/{a.Id}", await dienst.AusgabeAsync(a, ct));
    }

    private static Task<AngebotEintrag?> VorhandenAsync(AngebotDbContext db, Guid schluessel, CancellationToken ct) =>
        db.Angebote.AsNoTracking().Include(x => x.Positionen).Include(x => x.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(x => x.Kopierschluessel == schluessel, ct);
}
