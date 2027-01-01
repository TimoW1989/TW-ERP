using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Was es nur bei Rahmen und Abrufen gibt (VA41–VA43); alles Übrige läuft über dieselben Wege wie bei jedem Auftrag.</summary>
internal static class RahmenEndpunkte
{
    private const string Was = AuftragEintrag.Objektart;

    public static void MapRahmen(this RouteGroupBuilder api)
    {
        api.MapGet("/rahmen", Laufende).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapPost("/auftraege/{nummer}/verlaengern", Verlaengern).Berechtigung(AuftragBerechtigungen.Bestaetigen).PrueftSelbst(AuftragBerechtigungen.Aendern).ZweiVerbindungen();
    }

    /// <summary>Was sich gerade abrufen lässt, je Ware eine Zeile.</summary>
    /// <param name="partner">Ohne Angabe alle Kunden.</param>
    private static async Task<IResult> Laufende(string? partner, Rahmendienst rahmen, Auftragspreise preise, CancellationToken ct) =>
        Results.Ok(await rahmen.LaufendeAsync(Auftragsregeln.Leer(partner) is { } p ? await preise.NummernAsync(p, ct) : null, abgelaufene: false, ct));

    /// <summary>Rahmen und Ware zu einem neuen Abruf.</summary>
    public static async Task<(AuftragEintrag? Rahmen, PositionEintrag? Position, IResult? Problem)> WaehlenAsync(string nummer, int? position, AuftragDbContext db, CancellationToken ct)
    {
        if (await db.Auftraege.AsNoTracking().Include(a => a.Positionen).Include(a => a.Klaerungspunkte).AsSplitQuery().FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } r)
        {
            return (null, null, Antworten.Ungueltig(Was, "rahmen", $"Den Rahmen {nummer} gibt es nicht."));
        }
        if (Rahmendienst.NichtAbrufbar(r) is { } nicht)
        {
            return (null, null, r.Art == Auftragsart.Rahmen ? Antworten.InVerwendung(Was, nicht, "lässt keinen Abruf zu") : Antworten.Ungueltig(Was, "rahmen", nicht));
        }
        var waren = r.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art) && p.Status != Positionsstatus.Storniert).ToList();
        var q = position is { } nr ? waren.Find(p => p.Nummer == nr) : waren is [var einzige] ? einzige : null;
        return q is null ? (null, null, Antworten.Ungueltig(Was, "rahmenposition", position is null ? $"Rahmen {nummer} hat mehrere Waren. Bitte die Position wählen." : $"Position {position} gibt es im Rahmen {nummer} nicht."))
            : Rahmendienst.NichtAbrufbar(r, q) is { } gesperrt ? (null, null, Antworten.InVerwendung(Was, gesperrt, "lässt keinen Abruf zu")) : (r, q, null);
    }

    /// <summary>
    /// Sichert einen erfassten Abruf unter der Sperre seines Rahmens. Geprüft wird erst dort: Wer gleichzeitig abruft, wartet und sieht danach den neuen Rest. Für alles andere ruft er nur <paramref name="sichern"/> auf.
    /// </summary>
    public static async Task<IResult?> SichernAsync(AuftragDbContext db, AuftragEintrag a, Func<Task<IResult?>> sichern, CancellationToken ct)
    {
        if (a.Art != Auftragsart.Abruf || a.Status != Auftragsstatus.Erfasst)
        {
            return await sichern();
        }
        await using var transaktion = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        if (await PruefenAsync(db, a, ct) is { } frage)
        {
            return frage;
        }
        if (await sichern() is { } problem)
        {
            return problem;
        }
        if (transaktion is not null)
        {
            await transaktion.CommitAsync(ct);
        }
        return null;
    }

    /// <summary>Sperrt den Rahmen und prüft den Abruf gegen seinen Rest. Nur in einer Transaktion.</summary>
    public static async Task<IResult?> PruefenAsync(AuftragDbContext db, AuftragEintrag a, CancellationToken ct)
    {
        var rahmen = new Rahmendienst(db);
        await rahmen.SperreAsync(a.Rahmen!, ct);
        var (frage, vermerk) = await rahmen.PruefenAsync(a, a.Abrufgrund, ct);
        if (frage is not null)
        {
            return Antworten.Ungueltig(Was, "abrufgrund", frage);
        }
        if (vermerk is not null)
        {
            Aenderungsprotokoll.Hinweis(db, Was, a.Nummer, vermerk);
        }
        return null;
    }

    /// <summary>Verlängern in einem Schritt: eine Änderung, die nur das Ende der Laufzeit nennt, gesichert und bestätigt. Der Kunde bekommt wie bei jeder Änderung die nächste Fassung der Auftragsbestätigung.</summary>
    private static async Task<IResult> Verlaengern(string nummer, VerlaengerungEingabe e, AuftragDbContext db, Auftragsdienst dienst, Terminvorschlaege vorschlaege, Auftragspruefung pruefung, Aenderungspruefung aenderungen, IAktuellerBenutzer benutzer, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (!await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, AuftragBerechtigungen.Aendern, $"Verlängern darf, wer Aufträge ändern und bestätigen darf ({AuftragBerechtigungen.Aendern}).");
        }
        var a = await dienst.LadeAsync(nummer, true, ct);
        if (AenderungEndpunkte.NichtAenderbar(a, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        if (a!.Art != Auftragsart.Rahmen)
        {
            return Antworten.InVerwendung(Was, $"Auftrag {nummer} ist kein Rahmen.", "hat keine Laufzeit");
        }
        if (a.Antrag is not null)
        {
            return Antworten.InVerwendung(Was, "Es gibt schon eine offene Änderung. Bitte das neue Ende dort eintragen.", "lässt sich gerade nicht verlängern");
        }
        if (e.Bis is not { } bis || bis <= a.LaufzeitBis)
        {
            return Antworten.Ungueltig(Was, "bis", $"Bitte einen Tag nach dem {Auftragsregeln.Tag(a.LaufzeitBis!.Value)} angeben.");
        }
        if (Rahmenregel.Laufzeitfehler(a.LaufzeitVon, bis) is { } falsch)
        {
            return Antworten.Ungueltig(Was, "bis", falsch);
        }
        // Vorher gefragt, damit kein halber Antrag liegen bleibt.
        if (dienste.GetService<IKundenAuskunft>() is { } kunden && await kunden.PruefeAsync(a.Partner, Vorhaben.Auftrag, ct) is { Zulaessigkeit: Zulaessigkeit.Gesperrt } befund)
        {
            return Antworten.InVerwendung(Was, befund.Meldung ?? "Der Kunde ist gesperrt.", "lässt sich nicht verlängern");
        }
        var gesichert = await AenderungEndpunkte.Sichern(nummer, new(e.Version, Grund: e.Grund, LaufzeitBis: bis), db, dienst, vorschlaege, pruefung, aenderungen, benutzer, dienste, ct);
        if (gesichert is not Ok<AuftragAusgabe> { Value: { } stand })
        {
            return gesichert;
        }
        db.ChangeTracker.Clear();
        return await AenderungEndpunkte.Bestaetigen(nummer, new(stand.Version), db, dienst, pruefung, aenderungen, rechte, dienste, ct);
    }
}
