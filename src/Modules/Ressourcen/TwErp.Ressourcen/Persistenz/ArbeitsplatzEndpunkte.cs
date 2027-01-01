using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Kalender;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>CRUD für Arbeitsplätze und ihre Kapazität unter <c>/api/ressourcen/arbeitsplaetze</c>.</summary>
internal static class ArbeitsplatzEndpunkte
{
    private const string Was = "Arbeitsplatz";

    /// <summary>Standardzeitraum der Kapazitätsabfrage: vier Wochen ab Montag der laufenden Woche.</summary>
    public const int StandardTage = 28;

    public static void MapArbeitsplaetze(this RouteGroupBuilder api)
    {
        api.MapGet("/arbeitsplaetze", Liste).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
        api.MapGet("/arbeitsplaetze/{id:guid}", Lesen).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
        api.MapPost("/arbeitsplaetze", Anlegen).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzAnlegen);
        api.MapPut("/arbeitsplaetze/{id:guid}", Aendern).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzAendern);
        api.MapDelete("/arbeitsplaetze/{id:guid}", Loeschen).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzLoeschen);
        // Änderungen am Einzelsatz: wer den Arbeitsplatz sehen darf; Sätze/Kostenstelle nur mit saetze.sehen.
        api.MapGet("/arbeitsplaetze/{id:guid}/aenderungen", Aenderungen).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
        api.MapGet("/arbeitsplaetze/{id:guid}/kapazitaet", Kapazitaet).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
    }

    /// <summary>Alle Arbeitsplätze (kleiner Stamm, die Oberfläche filtert); mit <paramref name="nummern"/> nur diese („Zuletzt bearbeitet“).</summary>
    private static async Task<IResult> Liste(string? nummer, string[]? nummern, RessourcenDbContext db, CancellationToken ct)
    {
        var abfrage = db.Arbeitsplaetze.AsNoTracking();
        if (nummern is { Length: > 0 })
        {
            abfrage = abfrage.Where(a => nummern.Contains(a.Nummer));
        }
        if (!string.IsNullOrEmpty(nummer))
        {
            abfrage = abfrage.Where(a => a.Nummer == nummer);
        }
        var plaetze = await abfrage.OrderBy(a => a.Nummer).ToListAsync(ct);
        var bezuege = await Bezuege.LadenAsync(db, ct);
        return Results.Ok(plaetze.Select(bezuege.Ausgabe));
    }

    private static async Task<IResult> Lesen(Guid id, RessourcenDbContext db, CancellationToken ct)
    {
        var a = await db.Arbeitsplaetze.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return a is null ? Antworten.NichtGefunden(Was, id) : Results.Ok((await Bezuege.LadenAsync(db, ct)).Ausgabe(a));
    }

    private static async Task<IResult> Anlegen(ArbeitsplatzEingabe eingabe, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        // Ohne saetze.sehen werden gesendete Sätze ignoriert (Konzept 3.2): neue Arbeitsplätze beginnen ohne Satz.
        if (!await rechte.HatAsync(RessourcenBerechtigungen.SaetzeSehen, ct))
        {
            eingabe = eingabe with { MaschinenstundensatzEuro = 0m, LohnstundensatzEuro = 0m, Kostenstelle = null };
        }
        if (await Pruefe(db, eingabe, null, ct) is { } fehler)
        {
            return fehler;
        }
        var jetzt = DateTimeOffset.UtcNow;
        var a = new ArbeitsplatzEintrag { Id = Guid.CreateVersion7(), Nummer = eingabe.Nummer!, ErstelltAm = jetzt, Version = 1 };
        Uebernehmen(a, eingabe, jetzt);
        db.Arbeitsplaetze.Add(a);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(a.Nummer), ct)
            ?? Results.Created($"/api/ressourcen/arbeitsplaetze/{a.Id}", (await Bezuege.LadenAsync(db, ct)).Ausgabe(a));
    }

    private static async Task<IResult> Aendern(Guid id, ArbeitsplatzEingabe eingabe, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        var a = await db.Arbeitsplaetze.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        // Ohne saetze.sehen bleiben die gespeicherten Sätze und die Kostenstelle stehen; gesendete Werte zählen nicht.
        if (!await rechte.HatAsync(RessourcenBerechtigungen.SaetzeSehen, ct))
        {
            eingabe = eingabe with { MaschinenstundensatzEuro = a.MaschinenstundensatzEuro, LohnstundensatzEuro = a.LohnstundensatzEuro, Kostenstelle = a.Kostenstelle };
        }
        if (a.Version != eingabe.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (await Pruefe(db, eingabe, a, ct) is { } fehler)
        {
            return fehler;
        }
        Uebernehmen(a, eingabe, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, a, eingabe.Version);
        return await Antworten.SichernAsync(db, Was, "nummer", Doppelt(a.Nummer), ct)
            ?? Results.Ok((await Bezuege.LadenAsync(db, ct)).Ausgabe(a));
    }

    private static async Task<IResult> Loeschen(Guid id, int? version, RessourcenDbContext db, IEnumerable<IArbeitsplatzverwendung> verwendungen, CancellationToken ct)
    {
        var a = await db.Arbeitsplaetze.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (version is { } v && v != a.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        // Erweiterungspunkt: höhere Module melden Verwendungen (z. B. Kalkulationen); ohne sie ist die Liste leer.
        var verwendet = new List<string>();
        foreach (var verwendung in verwendungen)
        {
            verwendet.AddRange(await verwendung.VerwendungAsync(a.Nummer, ct));
        }
        // Im eigenen Modul: zugeordnete Betriebsmittel (Zuordnung lösen oder sperren statt löschen).
        verwendet.AddRange(await db.Betriebsmittel.Where(b => b.ArbeitsplatzNummer == a.Nummer).OrderBy(b => b.Nummer).Select(b => "Betriebsmittel " + b.Nummer).ToListAsync(ct));
        verwendet.AddRange((await db.Presszeiten.Where(z => z.Presse == a.Nummer).Select(z => z.Werkstoff).Distinct().Order().ToListAsync(ct)).Select(w => $"Presszeiten {w} (OP4P)"));
        if (verwendet.Count > 0)
        {
            return Antworten.InVerwendung(Was, $"Arbeitsplatz {a.Nummer} wird noch verwendet ({string.Join(", ", verwendet.Take(10))}{(verwendet.Count > 10 ? " …" : "")}); sperren statt löschen.");
        }
        db.Arbeitsplaetze.Remove(a);
        return await Antworten.SichernAsync(db, Was, "nummer", "", ct) ?? Results.NoContent();
    }

    private static async Task<IResult> Aenderungen(Guid id, RessourcenDbContext db, IBerechtigungen rechte, CancellationToken ct)
    {
        // Nummern sind nach dem Löschen wieder frei: nur Einträge ab dem Anlegen dieses Satzes.
        var a = await db.Arbeitsplaetze.Where(a => a.Id == id).Select(a => new { a.Nummer, a.ErstelltAm }).FirstOrDefaultAsync(ct);
        return a is null
            ? Antworten.NichtGefunden(Was, id)
            : Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Arbeitsplatz", a.Nummer, Von: a.ErstelltAm), rechte, ct));
    }

    private static async Task<IResult> Kapazitaet(Guid id, DateOnly? von, DateOnly? bis, RessourcenDbContext db, CancellationToken ct)
    {
        var a = await db.Arbeitsplaetze.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var beginn = von ?? Kapazitaetsrechnung.Wochenbeginn(Betriebsuhr.Heute());
        var ende = bis ?? beginn.AddDays(StandardTage - 1);
        if (ende < beginn || ende.DayNumber - beginn.DayNumber + 1 > Kapazitaetsrechnung.MaxTage)
        {
            return Antworten.Ungueltig("Zeitraum", "bis", $"Das Ende des Zeitraums muss nach dem Beginn liegen; höchstens {Kapazitaetsrechnung.MaxTage} Tage.");
        }

        var modell = await db.Schichtmodelle.AsNoTracking().FirstAsync(s => s.Id == a.SchichtmodellId, ct);
        var kalender = await db.Kalendertage.AsNoTracking()
            .Where(k => k.Datum >= beginn && k.Datum <= ende)
            .Select(k => new Kalendertag(k.Datum, k.Bezeichnung))
            .ToListAsync(ct);
        var parameter = new Kapazitaetsparameter(a.Plaetze, a.NutzungsgradProzent, Schichtumwandlung.ZuDomain(modell));
        return Results.Ok(Kapazitaetsrechnung.Berechne(parameter, kalender, beginn, ende));
    }

    private static string Doppelt(string nummer) => $"Den Arbeitsplatz {nummer} gibt es schon.";

    private static void Uebernehmen(ArbeitsplatzEintrag a, ArbeitsplatzEingabe e, DateTimeOffset jetzt)
    {
        a.Bezeichnung = e.Bezeichnung!.Trim();
        a.GruppeId = e.GruppeId!.Value;
        a.Kostenstelle = e.Kostenstelle?.Trim() ?? "";
        a.MaschinenstundensatzEuro = e.MaschinenstundensatzEuro!.Value;
        a.LohnstundensatzEuro = e.LohnstundensatzEuro!.Value;
        a.Plaetze = e.Plaetze!.Value;
        a.NutzungsgradProzent = e.NutzungsgradProzent!.Value;
        a.SchichtmodellId = e.SchichtmodellId!.Value;
        a.Gesperrt = e.Gesperrt;
        a.DrehzahlMax = e.DrehzahlMax;
        a.AntriebsleistungKw = e.AntriebsleistungKw;
        a.WerkzeugwechselS = e.WerkzeugwechselS;
        a.VorschubMaxMmMin = e.VorschubMaxMmMin;
        a.VerfahrwegXMm = e.VerfahrwegXMm;
        a.VerfahrwegYMm = e.VerfahrwegYMm;
        a.VerfahrwegZMm = e.VerfahrwegZMm;
        a.VakuumLaengeMm = e.VakuumLaengeMm;
        a.VakuumBreiteMm = e.VakuumBreiteMm;
        a.SaegeSchnittlaengeMm = e.SaegeSchnittlaengeMm;
        a.SaegeSchnitthoeheMm = e.SaegeSchnitthoeheMm;
        a.SaegeAnschlagMm = e.SaegeAnschlagMm;
        a.SaegeTeilMinMm = e.SaegeTeilMinMm;
        a.SaegeSchnittstufen = e.SaegeSchnittstufen;
        a.SaegePlattenmasseKg = e.SaegePlattenmasseKg;
        a.SaegeKlemmrandMm = e.SaegeKlemmrandMm;
        a.HobelSpanMm = e.HobelSpanMm;
        a.PressEtagen = e.PressEtagen;
        a.PressDickeVonMm = e.PressDickeVonMm;
        a.PressDickeBisMm = e.PressDickeBisMm;
        a.VerteilzeitProzent = e.VerteilzeitProzent;
        a.GrundruestzeitMin = e.GrundruestzeitMin;
        a.RuestzeitJeWerkzeugMin = e.RuestzeitJeWerkzeugMin;
        a.WerkstueckwechselS = e.WerkstueckwechselS;
        a.NebenzeitJeSchnittS = e.NebenzeitJeSchnittS;
        a.Kalibrierfaktor = e.Kalibrierfaktor;
        // Ohne Feld (ältere Aufrufer) bleibt der Energiebedarf stehen; eine leere Liste löscht ihn.
        if (e.Energiebedarf is { } bedarf)
        {
            a.Energiebedarf = Energierechnung.ZuDaten(bedarf);
        }
        // Ohne Feld (ältere Aufrufer) bleibt der Schalter stehen.
        if (e.EnergieGetrennt is { } getrennt)
        {
            a.EnergieGetrennt = getrennt;
        }
        // Ohne Feld bleiben die Technologien stehen; eine leere Liste nimmt wieder die Vorgabe der Gruppe.
        if (e.Technologien is { } technologien)
        {
            a.Technologien = Technologiezuordnung.ZuText(technologien) is { Length: > 0 } liste ? liste : null;
        }
        a.GeaendertAm = jetzt;
    }

    /// <summary>Feldregeln der Domain plus Bezüge (Gruppe, Schichtmodell des Mandanten) und eindeutige Nummer.</summary>
    private static async Task<IResult?> Pruefe(RessourcenDbContext db, ArbeitsplatzEingabe e, ArbeitsplatzEintrag? vorhanden, CancellationToken ct)
    {
        var fehler = ArbeitsplatzRegeln.Pruefe(new Arbeitsplatzwerte(e.Nummer, e.Bezeichnung, e.Kostenstelle?.Trim(), e.MaschinenstundensatzEuro, e.LohnstundensatzEuro, e.Plaetze, e.NutzungsgradProzent, e.DrehzahlMax, e.AntriebsleistungKw, e.WerkzeugwechselS,
            e.VerteilzeitProzent, e.GrundruestzeitMin, e.RuestzeitJeWerkzeugMin, e.WerkstueckwechselS, e.NebenzeitJeSchnittS, e.Kalibrierfaktor,
            e.VorschubMaxMmMin, e.VerfahrwegXMm, e.VerfahrwegYMm, e.VerfahrwegZMm, e.VakuumLaengeMm, e.VakuumBreiteMm,
            e.SaegeSchnittlaengeMm, e.SaegeSchnitthoeheMm, e.SaegeAnschlagMm, e.SaegeTeilMinMm, e.SaegeSchnittstufen, e.SaegePlattenmasseKg, e.HobelSpanMm,
            e.PressEtagen, e.PressDickeVonMm, e.PressDickeBisMm, e.SaegeKlemmrandMm));
        foreach (var (feld, meldung) in Energierechnung.Pruefe(e.Energiebedarf))
        {
            fehler[feld] = meldung;
        }

        if (Technologiezuordnung.Pruefe(e.Technologien) is { } technologie)
        {
            fehler["technologien"] = technologie;
        }

        if (vorhanden is not null && e.Nummer != vorhanden.Nummer)
        {
            fehler["nummer"] = $"Die Nummer eines Arbeitsplatzes lässt sich nicht ändern ({vorhanden.Nummer}). Einen neuen Arbeitsplatz anlegen.";
        }
        else if (vorhanden is null && !fehler.ContainsKey("nummer") && await db.Arbeitsplaetze.AnyAsync(a => a.Nummer == e.Nummer, ct))
        {
            fehler["nummer"] = Doppelt(e.Nummer!);
        }

        if (e.GruppeId is not { } gruppe)
        {
            fehler["gruppeId"] = "Die Arbeitsplatzgruppe fehlt.";
        }
        else if (!await db.Gruppen.AnyAsync(g => g.Id == gruppe, ct))
        {
            fehler["gruppeId"] = "Die Arbeitsplatzgruppe gibt es für diesen Mandanten nicht.";
        }

        if (e.SchichtmodellId is not { } modell)
        {
            fehler["schichtmodellId"] = "Das Schichtmodell fehlt.";
        }
        else if (!await db.Schichtmodelle.AnyAsync(s => s.Id == modell, ct))
        {
            fehler["schichtmodellId"] = "Das Schichtmodell gibt es für diesen Mandanten nicht.";
        }

        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null;
    }

    /// <summary>Gruppen und Schichtmodelle des Mandanten für die Ausgabe (wenige Zeilen, einmal je Anfrage).</summary>
    private sealed record Bezuege(Dictionary<Guid, ArbeitsplatzgruppeEintrag> Gruppen, Dictionary<Guid, SchichtmodellEintrag> Modelle)
    {
        public static async Task<Bezuege> LadenAsync(RessourcenDbContext db, CancellationToken ct) => new(
            await db.Gruppen.AsNoTracking().ToDictionaryAsync(g => g.Id, ct),
            await db.Schichtmodelle.AsNoTracking().ToDictionaryAsync(s => s.Id, ct));

        public ArbeitsplatzAusgabe Ausgabe(ArbeitsplatzEintrag a)
        {
            var g = Gruppen[a.GruppeId];
            var s = Modelle[a.SchichtmodellId];
            var woche = Kapazitaetsrechnung.Standardwoche(new Kapazitaetsparameter(a.Plaetze, a.NutzungsgradProzent, Schichtumwandlung.ZuDomain(s)));
            return new ArbeitsplatzAusgabe(
                a.Id, a.Nummer, a.Bezeichnung, a.GruppeId, g.Nummer, g.Bezeichnung, a.Kostenstelle,
                a.MaschinenstundensatzEuro, a.LohnstundensatzEuro, a.MaschinenstundensatzEuro + a.LohnstundensatzEuro,
                a.Plaetze, a.NutzungsgradProzent, a.SchichtmodellId, s.Name, woche, a.Gesperrt, a.Version, a.GeaendertAm,
                a.DrehzahlMax, a.AntriebsleistungKw, a.WerkzeugwechselS,
                a.VerteilzeitProzent, a.GrundruestzeitMin, a.RuestzeitJeWerkzeugMin, a.WerkstueckwechselS, a.NebenzeitJeSchnittS, a.Kalibrierfaktor,
                [.. a.Energiebedarf.Select(Energierechnung.ZuAngabe)], a.EnergieGetrennt,
                Technologiezuordnung.Wirksam(a.Technologien, g.Technologie), string.IsNullOrEmpty(a.Technologien),
                a.VorschubMaxMmMin, a.VerfahrwegXMm, a.VerfahrwegYMm, a.VerfahrwegZMm, a.VakuumLaengeMm, a.VakuumBreiteMm,
                a.SaegeSchnittlaengeMm, a.SaegeSchnitthoeheMm, a.SaegeAnschlagMm, a.SaegeTeilMinMm, a.SaegeSchnittstufen, a.SaegePlattenmasseKg, a.HobelSpanMm,
                a.PressEtagen, a.PressDickeVonMm, a.PressDickeBisMm, a.SaegeKlemmrandMm);
        }
    }
}
