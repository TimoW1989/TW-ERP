using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Listen;
using TwErp.Kernel.Data.Suche;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Preislisten (VK11–VK13) unter <c>/api/preise/listen</c>.</summary>
internal static class ListenEndpunkte
{
    public const string Was = "Preisliste";

    public static void MapListen(this RouteGroupBuilder api)
    {
        var listen = api.MapGroup("/listen");
        listen.MapGet("", Suchen).Seitenweise<PreislisteZeile>(Sortierung).Berechtigung(PreiseBerechtigungen.ListeSehen);
        listen.MapPost("", Anlegen).Berechtigung(PreiseBerechtigungen.ListeAendern);
        listen.MapGet("/nummer/{nummer}", NachNummer).Berechtigung(PreiseBerechtigungen.ListeSehen);
        listen.MapGet("/{id:guid}", LesenAsync).Berechtigung(PreiseBerechtigungen.ListeSehen);
        listen.MapGet("/{id:guid}/pdf", PreislistePdf.Erzeugen).Berechtigung(PreiseBerechtigungen.ListeSehen);
        listen.MapPut("/{id:guid}", Aendern).Berechtigung(PreiseBerechtigungen.ListeAendern);
        listen.MapDelete("/{id:guid}", Loeschen).Berechtigung(PreiseBerechtigungen.ListeAendern);
        listen.MapPost("/{id:guid}/version", NeueVersion).Berechtigung(PreiseBerechtigungen.ListeAendern);
        listen.MapPost("/{id:guid}/freigeben", Freigeben).Berechtigung(PreiseBerechtigungen.ListeFreigeben);
        listen.MapPost("/{id:guid}/zurueckziehen", Zurueckziehen).Berechtigung(PreiseBerechtigungen.ListeFreigeben);
        listen.MapGet("/{id:guid}/aenderungen", Aenderungen).Berechtigung(PreiseBerechtigungen.ListeSehen);
    }

    public static DateOnly Heute() => Betriebsuhr.Heute();

    private static readonly Listensortierung<PreislisteEintrag> Sortierung = new Listensortierung<PreislisteEintrag>("nummer", l => l.Id)
        .Mit("nummer", l => l.Nummer)
        .Mit("bezeichnung", l => l.Bezeichnung)
        .Mit("kundenname", l => l.Kundenname, l => l.Kundenname == null)
        .Mit("gueltigAb", l => l.GueltigAb)
        .Mit("gueltigBis", l => l.GueltigBis, l => l.GueltigBis == null)
        .Mit("geaendertAm", l => l.GeaendertAm);

    /// <summary>Freigegebene Versionen, die eine neuere schon abgelöst hat (<see cref="Preisfindung.Wirksame"/> als Abfrage).</summary>
    internal static IQueryable<PreislisteEintrag> Abgeloeste(PreiseDbContext db, IQueryable<PreislisteEintrag> abfrage, DateOnly heute) =>
        abfrage.Where(l => l.Status == Listenstatus.Freigegeben && db.Preislisten.Any(n => n.Nummer == l.Nummer && n.Versionsnummer > l.Versionsnummer && n.Status == Listenstatus.Freigegeben && n.GueltigAb <= heute));

    /// <summary>
    /// Versionen seitenweise. Ohne <paramref name="stand"/> nur, womit man arbeitet: Entwürfe, gültige, künftige und abgelaufene; Abgelöstes und Zurückgezogenes
    /// auf Wunsch.
    /// </summary>
    private static async Task<IResult> Suchen([AsParameters] Listenanfrage anfrage, Listenstand? stand, bool? standard, string? kunde, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var heute = Heute();
        var alle = db.Preislisten.AsNoTracking();
        var nummern = anfrage.NurNummern;
        var abgeloest = Abgeloeste(db, alle, heute).Select(l => l.Id);
        var abfrage = nummern.Count > 0 ? alle.Where(l => nummern.Contains(l.Nummer)) : alle;
        abfrage = stand switch
        {
            Listenstand.Entwurf => abfrage.Where(l => l.Status == Listenstatus.Entwurf),
            Listenstand.Zurueckgezogen => abfrage.Where(l => l.Status == Listenstatus.Zurueckgezogen),
            Listenstand.Abgeloest => abfrage.Where(l => abgeloest.Contains(l.Id)),
            Listenstand.Kuenftig => abfrage.Where(l => l.Status == Listenstatus.Freigegeben && l.GueltigAb > heute && !abgeloest.Contains(l.Id)),
            Listenstand.Abgelaufen => abfrage.Where(l => l.Status == Listenstatus.Freigegeben && l.GueltigBis < heute && !abgeloest.Contains(l.Id)),
            Listenstand.Gueltig => abfrage.Where(l => l.Status == Listenstatus.Freigegeben && l.GueltigAb <= heute && (l.GueltigBis == null || l.GueltigBis >= heute) && !abgeloest.Contains(l.Id)),
            _ => abfrage.Where(l => l.Status != Listenstatus.Zurueckgezogen && !abgeloest.Contains(l.Id)),
        };
        if (standard is { } s)
        {
            abfrage = abfrage.Where(l => (l.Kunde == null) == s);
        }
        if (Listenregeln.Leer(kunde) is { } k)
        {
            var kunden = await KundennummernAsync(k, dienste, ct);
            abfrage = abfrage.Where(l => l.Kunde != null && kunden.Contains(l.Kunde));
        }
        foreach (var wort in Suchtext.Woerter(anfrage.Suche))
        {
            // Eine Partnernummer findet auch Blätter unter den Nummern, die sie ersetzt.
            if (wort.Length >= 6 && wort.All(char.IsAsciiDigit) && await KundennummernAsync(wort, dienste, ct) is { Count: > 1 } gruppe)
            {
                var treffer = db.Preislisten.Where(Suchfilter.InSpalte<PreislisteEintrag>(wort, l => l.Suche)).Select(l => l.Id);
                abfrage = abfrage.Where(l => treffer.Contains(l.Id) || (l.Kunde != null && gruppe.Contains(l.Kunde)));
                continue;
            }
            abfrage = abfrage.Where(Suchfilter.InSpalte<PreislisteEintrag>(wort, l => l.Suche));
        }
        var seite = await abfrage.SeiteAsync(alle, anfrage, Sortierung, q => q.Select(l => new { Kopf = l, Zeilen = l.Zeilen.Count }), ct);
        var ids = seite.Zeilen.Select(z => z.Kopf.Id).ToList();
        var weg = (await abgeloest.Where(id => ids.Contains(id)).ToListAsync(ct)).ToHashSet();
        return Results.Ok(seite.Mit<PreislisteZeile>([.. seite.Zeilen.Select(z => new PreislisteZeile(z.Kopf.Id, z.Kopf.Nummer, z.Kopf.Versionsnummer, z.Kopf.Bezeichnung, z.Kopf.Kunde, z.Kopf.Kundenname, z.Kopf.Waehrung,
            z.Kopf.GueltigAb, z.Kopf.GueltigBis, Listenregeln.Stand(z.Kopf.Status, z.Kopf.GueltigAb, z.Kopf.GueltigBis, weg.Contains(z.Kopf.Id), heute), z.Zeilen, z.Kopf.GeaendertAm))]));
    }

    /// <summary>Die Nummer selbst, ihr Nachfolger und alle Nummern, die er ersetzt.</summary>
    internal static async Task<IReadOnlyList<string>> KundennummernAsync(string nummer, IServiceProvider dienste, CancellationToken ct) =>
        dienste.GetService<IKundenAuskunft>() is { } stamm && await stamm.LesenAsync(nummer, ct) is { } k ? [.. k.FruehereNummern.Append(k.Nummer).Append(nummer).Distinct()] : [nummer];

    /// <summary>Genannte Version, sonst die neueste, die nicht zurückgezogen ist.</summary>
    private static async Task<IResult> NachNummer(string nummer, int? version, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        await db.Preislisten.Where(l => l.Nummer == nummer && (version == null || l.Versionsnummer == version))
            .OrderBy(l => l.Status == Listenstatus.Zurueckgezogen).ThenByDescending(l => l.Versionsnummer).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct) is { } id
            ? await LesenAsync(id, db, dienste, ct)
            : Results.Problem(title: "Preisliste nicht gefunden", detail: $"Die Preisliste {nummer}{(version is { } v ? $"/{v}" : "")} gibt es für diesen Mandanten nicht.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> LesenAsync(Guid id, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) =>
        await AusgabeAsync(id, db, dienste, ct) is { } a ? Results.Ok(a) : Antworten.NichtGefunden(Was, id);

    private static async Task<PreislisteAusgabe?> AusgabeAsync(Guid id, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Preislisten.AsNoTracking().Include(x => x.Zeilen).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } l)
        {
            return null;
        }
        var heute = Heute();
        var versionen = await db.Preislisten.AsNoTracking().Where(v => v.Nummer == l.Nummer).OrderByDescending(v => v.Versionsnummer).ToListAsync(ct);
        Listenstand Stand(PreislisteEintrag v) => Listenregeln.Stand(v.Status, v.GueltigAb, v.GueltigBis,
            versionen.Exists(n => n.Versionsnummer > v.Versionsnummer && n.Status == Listenstatus.Freigegeben && n.GueltigAb <= heute), heute);
        var andere = l.Status == Listenstatus.Zurueckgezogen ? [] : await db.Preislisten.AsNoTracking()
            .Where(x => x.Nummer != l.Nummer && x.Preisart == l.Preisart && x.Kunde == l.Kunde && x.Status == Listenstatus.Freigegeben
                && (l.GueltigBis == null || x.GueltigAb <= l.GueltigBis) && (x.GueltigBis == null || x.GueltigBis >= l.GueltigAb))
            .OrderBy(x => x.GueltigAb).ThenBy(x => x.Nummer).Take(10).ToListAsync(ct);
        var artikel = l.Zeilen.Select(z => z.Artikel).OfType<string>().Distinct().ToList();
        var namen = artikel.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } stamm ? (await stamm.LesenAsync(artikel, ct)).ToDictionary(a => a.Nummer, a => a.Bezeichnung) : [];
        var grund = l.Status == Listenstatus.Entwurf ? await ZweitePersonAsync(l, db, dienste, ct) : null;
        return new(l.Id, l.Nummer, l.Versionsnummer, l.Bezeichnung, l.Kunde, l.Kundenname, l.Waehrung, l.GueltigAb, l.GueltigBis, Stand(l), l.Bemerkung, l.ErstelltVon, l.FreigegebenVon, l.FreigegebenAm, l.Rueckzugsgrund,
            [.. l.Zeilen.OrderBy(z => z.Nr).Select(z => new PreiszeileAusgabe(z.Id, z.Nr, z.Artikel, z.ArtikelIndex, z.Artikel is null ? null : namen.GetValueOrDefault(z.Artikel), z.Werkstoff, z.Sorte, z.Form, z.Farbe,
                z.Oberflaeche, z.DickeVon, z.DickeBis, z.Basis, z.Preismenge, z.Stufen, z.Bemerkung, z.Mindestpreis))],
            [.. versionen.Select(v => new VersionKurz(v.Versionsnummer, Stand(v), v.GueltigAb, v.GueltigBis, v.FreigegebenVon, v.FreigegebenAm, v.Rueckzugsgrund))],
            [.. andere.Select(x => $"{x.Kennung} {x.Bezeichnung} ab {Preistext.Tag(x.GueltigAb)}")], grund is not null, grund, l.GeaendertAm, l.Version);
    }

    /// <summary>
    /// Warum der angemeldete Benutzer die Version nicht freigeben darf: Er hat sie bearbeitet, und die Einstellung verlangt immer eine zweite Person oder eine Zeile liegt zu weit unter dem Standardpreis.
    /// Sonst ließe sich die Freigabe vereinbarter Preise mit einem eigenen Preisblatt umgehen. null = er darf.
    /// </summary>
    private static async Task<string?> ZweitePersonAsync(PreislisteEintrag l, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var ich = dienste.GetRequiredService<IAktuellerBenutzer>();
        if (!(ich.Id is { } id ? l.ErstelltVonId == id || l.GeaendertVonId == id : l.ErstelltVon == ich.Name || l.GeaendertVon == ich.Name))
        {
            return null;
        }
        var einstellung = await EinstellungEndpunkte.LesenAsync(db, ct);
        if (einstellung.FreigabeDurchAndere)
        {
            return ZweitePerson;
        }
        var bis = l.GueltigAb > Heute() ? l.GueltigAb : Heute();
        var koepfe = await db.Preislisten.AsNoTracking().Where(x => x.Id != l.Id && x.Preisart == l.Preisart && x.Kunde == null && x.Status == Listenstatus.Freigegeben && x.GueltigAb <= bis).ToListAsync(ct);
        if (koepfe.Count == 0)
        {
            return null;
        }
        var ids = koepfe.ConvertAll(k => k.Id);
        var nummern = l.Zeilen.Select(z => z.Artikel).OfType<string>().Distinct().ToList();
        var zeilen = (await db.Zeilen.AsNoTracking().Where(z => ids.Contains(z.ListeId) && (z.Artikel == null || nummern.Contains(z.Artikel))).ToListAsync(ct)).ToLookup(z => z.ListeId);
        var artikel = await dienste.GetRequiredService<PreisAuskunft>().ArtikelAsync(nummern, ct);
        return Preisfreigabe.Unterschreitung(l.ZuDomain(l.Zeilen), [.. koepfe.Select(k => k.ZuDomain(zeilen[k.Id]))], artikel, einstellung.FreigabeProzent, Heute()) is { } grund ? $"{grund} {ZweitePerson}" : null;
    }

    private static async Task<IResult> Anlegen(PreislisteEingabe e, PreiseDbContext db, INummernkreise nummern, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var (l, problem) = await NeueListeAsync(e, db, nummern, benutzer, dienste, ct);
        return problem ?? Results.Created($"/api/preise/listen/{l!.Id}", await AusgabeAsync(l.Id, db, dienste, ct));
    }

    /// <summary>Legt eine Liste mit neuer Nummer als Entwurf an oder sagt, was fehlt.</summary>
    internal static async Task<(PreislisteEintrag? Liste, IResult? Problem)> NeueListeAsync(PreislisteEingabe e, PreiseDbContext db, INummernkreise nummern, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        KundeInfo? kunde = null;
        string? kundenfehler = null;
        if (Listenregeln.Leer(e.Kunde) is { } nummer)
        {
            kunde = dienste.GetService<IKundenAuskunft>() is { } stamm ? await stamm.LesenAsync(nummer, ct) : null;
            kundenfehler = kunde is null ? $"Den Kunden {nummer} gibt es nicht."
                : kunde.Sperren.Contains(Sperrart.Stammsatzsperre) ? $"Kunde {kunde.Nummer} {kunde.Kurzname} ist gesperrt." : null;
        }
        var kopf = Kopf(e, kunde?.Waehrung ?? "EUR");
        var (zeilen, fehler) = await PruefeAsync(kopf, e.Zeilen, [], dienste, ct);
        if (kundenfehler is not null)
        {
            fehler["kunde"] = kundenfehler;
        }
        if (fehler.Count > 0)
        {
            return (null, Antworten.Ungueltig(Was, fehler));
        }
        var jetzt = DateTimeOffset.UtcNow;
        var l = new PreislisteEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = (await nummern.NaechsteAsync(Listenregeln.Nummernkreis, ct)).Text,
            Versionsnummer = 1,
            Preisart = Preisart.Verkauf,
            Kunde = kunde?.Nummer,
            Kundenname = kunde?.Kurzname,
            Status = Listenstatus.Entwurf,
            ErstelltVonId = benutzer.Id,
            ErstelltVon = benutzer.Name,
            ErstelltAm = jetzt,
            Version = 1,
        };
        Uebernehmen(l, kopf, zeilen, benutzer, jetzt);
        db.Preislisten.Add(l);
        return (l, await SichernAsync(db, ct));
    }

    private static async Task<IResult> Aendern(Guid id, PreislisteEingabe e, PreiseDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var l = await db.Preislisten.Include(x => x.Zeilen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (Unveraenderlich(l, id, e.Version, "Änderungen gehen über eine neue Version.") is { } problem)
        {
            return problem;
        }
        var kopf = Kopf(e, l!.Waehrung);
        var (zeilen, fehler) = await PruefeAsync(kopf, e.Zeilen, l.Zeilen, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        Uebernehmen(l, kopf, zeilen, benutzer, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, l, e.Version);
        return await SichernAsync(db, ct) ?? await LesenAsync(id, db, dienste, ct);
    }

    private static async Task<IResult> Loeschen(Guid id, int version, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var l = await db.Preislisten.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (Unveraenderlich(l, id, version, "Freigegebene Versionen werden zurückgezogen, nicht gelöscht.") is { } problem)
        {
            return problem;
        }
        db.Entry(l!).Property(x => x.Version).OriginalValue = version;
        db.Preislisten.Remove(l!);
        if (await Antworten.SichernAsync(db, Was, ct) is { } gescheitert)
        {
            return gescheitert;
        }
        if (dienste.GetService<IDokumentablage>() is { } ablage && !await db.Preislisten.AnyAsync(x => x.Nummer == l!.Nummer, ct))
        {
            await ablage.ObjektGeloeschtAsync(new(PreiseModule.Kennung, PreislisteDokumente.Art, l!.Nummer), $"Preisliste {l.Nummer} gelöscht", ct);
        }
        return Results.NoContent();
    }

    /// <summary>Neuer Entwurf als Kopie. Er beginnt heute (oder mit der Vorlage, wenn die später beginnt); ein schon vergangenes Ende wird nicht mitkopiert.</summary>
    private static async Task<IResult> NeueVersion(Guid id, Versionseingabe e, PreiseDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Preislisten.AsNoTracking().Include(x => x.Zeilen).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } vorlage)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (vorlage.Version != e.Version)
        {
            return Antworten.Konflikt(Was, vorlage.Version);
        }
        var versionen = await db.Preislisten.Where(x => x.Nummer == vorlage.Nummer).Select(x => new { x.Versionsnummer, x.Status }).ToListAsync(ct);
        if (versionen.Find(v => v.Status == Listenstatus.Entwurf) is { } offen)
        {
            return EntwurfVorhanden(vorlage.Nummer, offen.Versionsnummer);
        }
        var heute = Heute();
        var kopf = new Listenkopf(vorlage.Bezeichnung, vorlage.Waehrung, vorlage.GueltigAb > heute ? vorlage.GueltigAb : heute, vorlage.GueltigBis < heute ? null : vorlage.GueltigBis, vorlage.Bemerkung);
        var neu = Kopie(vorlage, versionen.Max(v => v.Versionsnummer) + 1, kopf, z => z.ZuDomain(), benutzer, DateTimeOffset.UtcNow);
        db.Preislisten.Add(neu);
        try
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? Results.Created($"/api/preise/listen/{neu.Id}", await AusgabeAsync(neu.Id, db, dienste, ct));
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return EntwurfVorhanden(vorlage.Nummer, neu.Versionsnummer);
        }
    }

    /// <summary>Neue Version als Entwurf mit den Zeilen der Vorlage, jede durch <paramref name="zeile"/> geführt.</summary>
    internal static PreislisteEintrag Kopie(PreislisteEintrag vorlage, int version, Listenkopf kopf, Func<PreiszeileEintrag, Blattzeile> zeile, IAktuellerBenutzer benutzer, DateTimeOffset jetzt, Guid? lauf = null)
    {
        var neu = new PreislisteEintrag
        {
            Id = Guid.CreateVersion7(),
            Nummer = vorlage.Nummer,
            Versionsnummer = version,
            Preisart = vorlage.Preisart,
            Kunde = vorlage.Kunde,
            Kundenname = vorlage.Kundenname,
            Status = Listenstatus.Entwurf,
            LaufId = lauf,
            ErstelltVonId = benutzer.Id,
            ErstelltVon = benutzer.Name,
            ErstelltAm = jetzt,
            Version = 1,
        };
        Uebernehmen(neu, kopf, [.. vorlage.Zeilen.OrderBy(z => z.Nr).Select(z => (null as Guid?, zeile(z), z.Bemerkung))], benutzer, jetzt);
        return neu;
    }

    /// <summary>Neue Version einer vorhandenen Liste, deren Zeilen ganz aus <paramref name="e"/> kommen; Kunde und Währung bleiben.</summary>
    internal static async Task<(PreislisteEintrag? Liste, IResult? Problem)> VersionAusZeilenAsync(string nummer, PreislisteEingabe e, PreiseDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var versionen = await db.Preislisten.AsNoTracking().Where(x => x.Nummer == nummer).OrderByDescending(x => x.Versionsnummer).ToListAsync(ct);
        if (versionen is not [var letzte, ..])
        {
            return (null, Antworten.Ungueltig(Was, "nummer", $"Die Preisliste {nummer} gibt es nicht."));
        }
        if (versionen.Find(v => v.Status == Listenstatus.Entwurf) is { } offen)
        {
            return (null, EntwurfVorhanden(nummer, offen.Versionsnummer));
        }
        var kopf = Kopf(e with { Waehrung = letzte.Waehrung, Bezeichnung = Listenregeln.Leer(e.Bezeichnung) ?? letzte.Bezeichnung, Bemerkung = letzte.Bemerkung }, letzte.Waehrung);
        var (zeilen, fehler) = await PruefeAsync(kopf, e.Zeilen, [], dienste, ct);
        if (fehler.Count > 0)
        {
            return (null, Antworten.Ungueltig(Was, fehler));
        }
        var jetzt = DateTimeOffset.UtcNow;
        var neu = Kopie(letzte, letzte.Versionsnummer + 1, kopf, z => z.ZuDomain(), benutzer, jetzt);
        Uebernehmen(neu, kopf, zeilen, benutzer, jetzt);
        db.Preislisten.Add(neu);
        try
        {
            return (neu, await SichernAsync(db, ct));
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return (null, EntwurfVorhanden(nummer, neu.Versionsnummer));
        }
    }

    private static IResult EntwurfVorhanden(string nummer, int version) =>
        Results.Problem(title: "Es gibt schon einen Entwurf", detail: $"Version {nummer}/{version} ist noch ein Entwurf. Dort weiterarbeiten oder ihn löschen.", statusCode: StatusCodes.Status409Conflict,
            extensions: new Dictionary<string, object?> { ["entwurf"] = version });

    private static async Task<IResult> Freigeben(Guid id, Versionseingabe e, PreiseDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var l = await db.Preislisten.Include(x => x.Zeilen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (Unveraenderlich(l, id, e.Version, "Sie braucht keine Freigabe mehr.") is { } problem)
        {
            return problem;
        }
        if (await ZweitePersonAsync(l!, db, dienste, ct) is { } zweite)
        {
            return Antworten.InVerwendung(Was, zweite, "wird von einer zweiten Person freigegeben");
        }
        var fehler = await FreigabefehlerAsync(l!, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        AlsFreigegeben(l!, db, benutzer);
        return await Antworten.SichernAsync(db, Was, ct) ?? await LesenAsync(id, db, dienste, ct);
    }

    private const string ZweitePerson = "Freigeben muss jemand, der die Version weder angelegt noch zuletzt geändert hat.";

    /// <summary>Gibt einen geladenen Entwurf frei, ohne zu sichern; der Rückgabewert sagt, warum es nicht geht.</summary>
    internal static async Task<string?> FreigabeAsync(PreislisteEintrag l, PreiseDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        if (await ZweitePersonAsync(l, db, dienste, ct) is { } zweite)
        {
            return zweite;
        }
        if (await FreigabefehlerAsync(l, dienste, ct) is { Count: > 0 } fehler)
        {
            return string.Join(" ", fehler.Values);
        }
        AlsFreigegeben(l, db, benutzer);
        return null;
    }

    /// <summary>Noch einmal prüfen: Seit dem Sichern kann ein Artikel weggefallen sein.</summary>
    private static async Task<Dictionary<string, string>> FreigabefehlerAsync(PreislisteEintrag l, IServiceProvider dienste, CancellationToken ct)
    {
        var (_, fehler) = await PruefeAsync(new(l.Bezeichnung, l.Waehrung, l.GueltigAb, l.GueltigBis, l.Bemerkung), [.. l.Zeilen.OrderBy(z => z.Nr).Select(Eingabe)], [], dienste, ct);
        if (l.Zeilen.Count == 0)
        {
            fehler["zeilen"] = "Ohne Zeilen gibt es nichts freizugeben.";
        }
        if (l.LaufId is not null && l.GueltigAb < Heute())
        {
            fehler["gueltigAb"] = "Eine Sammeländerung gilt nie rückwirkend. „Gültig ab“ auf heute oder später setzen.";
        }
        return fehler;
    }

    private static void AlsFreigegeben(PreislisteEintrag l, PreiseDbContext db, IAktuellerBenutzer benutzer)
    {
        var jetzt = DateTimeOffset.UtcNow;
        (l.Status, l.FreigegebenVon, l.FreigegebenAm, l.GeaendertAm) = (Listenstatus.Freigegeben, benutzer.Name, jetzt, jetzt);
        Antworten.NaechsteVersion(db, l, l.Version);
        db.Veroeffentlichen(new PreislisteGueltig(l.Nummer, l.Versionsnummer, l.Kunde, l.GueltigAb, l.GueltigBis));
    }

    private static async Task<IResult> Zurueckziehen(Guid id, Versionseingabe e, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Preislisten.FirstOrDefaultAsync(x => x.Id == id, ct) is not { } l)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (l.Version != e.Version)
        {
            return Antworten.Konflikt(Was, l.Version);
        }
        if (l.Status != Listenstatus.Freigegeben)
        {
            return Antworten.InVerwendung(Was, $"Zurückziehen lässt sich nur eine freigegebene Version; {l.Kennung} ist es nicht.", "ist nicht freigegeben");
        }
        var grund = Listenregeln.Leer(e.Grund);
        if (grund is null || grund.Length > Listenregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", grund is null ? "Bitte den Grund angeben." : $"Höchstens {Listenregeln.GrundMaxLaenge} Zeichen.");
        }
        (l.Status, l.Rueckzugsgrund, l.GeaendertAm) = (Listenstatus.Zurueckgezogen, grund, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, l, e.Version);
        return await Antworten.SichernAsync(db, Was, ct) ?? await LesenAsync(id, db, dienste, ct);
    }

    private static async Task<IResult> Aenderungen(Guid id, PreiseDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Preislisten.Where(x => x.Id == id).Select(x => new { x.Nummer, x.Versionsnummer, x.ErstelltAm }).FirstOrDefaultAsync(ct) is { } l
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, string.Create(CultureInfo.InvariantCulture, $"{l.Nummer}/{l.Versionsnummer}"), Von: l.ErstelltAm), rechte, ct))
            : Antworten.NichtGefunden(Was, id);

    /// <summary>404, 409 (Version veraltet) oder 409, weil die Version kein Entwurf mehr ist; null = darf geändert werden.</summary>
    private static IResult? Unveraenderlich(PreislisteEintrag? l, Guid id, int version, string stattdessen) =>
        l is null ? Antworten.NichtGefunden(Was, id)
        : l.Status != Listenstatus.Entwurf ? Antworten.InVerwendung(Was, $"Version {l.Kennung} ist {(l.Status == Listenstatus.Freigegeben ? "freigegeben" : "zurückgezogen")} und unveränderlich. {stattdessen}", "ist kein Entwurf mehr")
        : l.Version != version ? Antworten.Konflikt(Was, l.Version)
        : null;

    private static Listenkopf Kopf(PreislisteEingabe e, string waehrung) =>
        new(Listenregeln.Leer(e.Bezeichnung), Listenregeln.Leer(e.Waehrung)?.ToUpperInvariant() ?? waehrung, e.GueltigAb, e.GueltigBis, Listenregeln.Leer(e.Bemerkung));

    private static PreiszeileEingabe Eingabe(PreiszeileEintrag z) =>
        new(z.Id, z.Artikel, z.ArtikelIndex, z.Werkstoff, z.Sorte, z.Form, z.Farbe, z.Oberflaeche, z.DickeVon, z.DickeBis, z.Basis, z.Preismenge, z.Stufen, z.Bemerkung, z.Mindestpreis);

    /// <summary>
    /// Zeilen in Domänenform mit allen Fehlern. Artikel und Werkstoffe müssen im Stamm stehen, außer sie standen schon in der Liste (<paramref name="bisher"/>).
    /// </summary>
    internal static async Task<(IReadOnlyList<(Guid? Id, Blattzeile Zeile, string? Bemerkung)> Zeilen, Dictionary<string, string> Fehler)> PruefeAsync(
        Listenkopf kopf, IReadOnlyList<PreiszeileEingabe>? eingabe, ICollection<PreiszeileEintrag> bisher, IServiceProvider dienste, CancellationToken ct, IReadOnlyList<int>? zeilennummern = null)
    {
        var zeilen = (eingabe ?? []).Select((e, i) => (e.Id, Zeile: Zeile(e, i + 1), Bemerkung: Listenregeln.Leer(e.Bemerkung))).ToList();
        var fehler = Listenregeln.Pruefe(kopf, zeilen.ConvertAll(z => z.Zeile), zeilennummern);
        if (zeilen.Count > Listenregeln.ZeilenMax)
        {
            return (zeilen, fehler);
        }
        var artikel = zeilen.Select(z => z.Zeile.Artikel).OfType<string>().Except(bisher.Select(z => z.Artikel).OfType<string>()).ToList();
        var werkstoffe = zeilen.Select(z => z.Zeile.Gruppe?.Werkstoff).Where(w => !string.IsNullOrEmpty(w)).OfType<string>().Except(bisher.Select(z => z.Werkstoff).OfType<string>()).ToList();
        var bekannteArtikel = artikel.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } a
            ? (await a.LesenAsync(artikel, ct)).Where(x => x.Status != "Archiviert").Select(x => x.Nummer).ToHashSet() : null;
        var bekannteWerkstoffe = werkstoffe.Count > 0 && dienste.GetService<IWerkstoffAuskunft>() is { } w
            ? (await w.LesenAsync(werkstoffe, ct)).Select(x => x.Nummer).ToHashSet() : null;
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i].Zeile;
            if (z.Artikel is { } nr && artikel.Contains(nr) && bekannteArtikel?.Contains(nr) == false)
            {
                fehler.TryAdd($"zeilen[{i}].artikel", $"Den Artikel {nr} gibt es nicht oder er ist archiviert.");
            }
            if (z.Gruppe is { Werkstoff.Length: > 0 } g && werkstoffe.Contains(g.Werkstoff) && bekannteWerkstoffe?.Contains(g.Werkstoff) == false)
            {
                fehler.TryAdd($"zeilen[{i}].werkstoff", $"Den Werkstoff {g.Werkstoff} gibt es nicht.");
            }
            if (zeilen[i].Bemerkung?.Length > Listenregeln.ZeilenbemerkungMaxLaenge)
            {
                fehler.TryAdd($"zeilen[{i}].bemerkung", $"Höchstens {Listenregeln.ZeilenbemerkungMaxLaenge} Zeichen.");
            }
        }
        return (zeilen, fehler);
    }

    private static Blattzeile Zeile(PreiszeileEingabe e, int nr)
    {
        var (artikel, werkstoff, form) = (Listenregeln.Leer(e.Artikel), Listenregeln.Leer(e.Werkstoff), Listenregeln.Leer(e.Form));
        var gruppe = werkstoff is null && (artikel is not null || form is null) ? null
            : new Preisgruppe(werkstoff ?? "", Listenregeln.Leer(e.Sorte), form ?? "", Listenregeln.Leer(e.Farbe), Listenregeln.Leer(e.Oberflaeche), Kurz(e.DickeVon), Kurz(e.DickeBis));
        return new(nr, artikel, Listenregeln.Leer(e.Index), gruppe, Listenregeln.Leer(e.Basis)?.ToUpperInvariant() ?? "", Listenregeln.Kurz(e.Preismenge ?? 1m), Listenregeln.Geordnet((e.Staffel ?? []).OfType<Staffelstufe>()), e.Mindestpreis);
        static decimal? Kurz(decimal? wert) => wert is { } w ? Listenregeln.Kurz(w) : null;
    }

    /// <summary>Kopf und Zeilen; vorhandene Zeilen behalten ihren Satz, damit das Protokoll die Änderung und nicht „weg“ und „neu“ zeigt.</summary>
    private static void Uebernehmen(PreislisteEintrag l, Listenkopf kopf, IReadOnlyList<(Guid? Id, Blattzeile Zeile, string? Bemerkung)> zeilen, IAktuellerBenutzer benutzer, DateTimeOffset jetzt)
    {
        (l.Bezeichnung, l.Waehrung, l.GueltigAb, l.GueltigBis, l.Bemerkung) = (kopf.Bezeichnung!, kopf.Waehrung, kopf.GueltigAb!.Value, kopf.GueltigBis, kopf.Bemerkung);
        (l.GeaendertVonId, l.GeaendertVon, l.GeaendertAm) = (benutzer.Id, benutzer.Name, jetzt);
        var alt = l.Zeilen.ToDictionary(z => z.Id);
        foreach (var (id, zeile, bemerkung) in zeilen)
        {
            if (id is not { } i || !alt.Remove(i, out var satz))
            {
                satz = new PreiszeileEintrag { Id = Guid.CreateVersion7(), ListeId = l.Id };
                l.Zeilen.Add(satz);
            }
            satz.Uebernehmen(zeile, bemerkung);
        }
        foreach (var weg in alt.Values)
        {
            l.Zeilen.Remove(weg);
        }
    }

    private static Task<IResult?> SichernAsync(PreiseDbContext db, CancellationToken ct) => Antworten.SichernAsync(db, Was, ct);
}

/// <summary>Startwert der Kreise: höchste vorhandene Nummer im Bereich.</summary>
internal sealed class Listennummernbestand(PreiseDbContext db) : INummernkreisBestand
{
    public IReadOnlyList<string> Kreise { get; } = [Listenregeln.Nummernkreis, Vereinbarungsregeln.Nummernkreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default)
    {
        if (kreis == Vereinbarungsregeln.Nummernkreis)
        {
            var letzte = await db.Vereinbarungen.AsNoTracking().MaxAsync(v => (string?)v.Nummer, ct);
            return letzte is not null && long.TryParse(letzte.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
        }
        // Alle Nummern haben sechs Stellen, Text und Zahl ordnen also gleich.
        var hoechste = await db.Preislisten.AsNoTracking().Where(l => l.Nummer.Length == 6).MaxAsync(l => l.Nummer, ct);
        return long.TryParse(hoechste, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
