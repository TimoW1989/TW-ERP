using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Halt, Liefermeldung von Hand und die Liste der Positionen, die eine Sperre oder geänderte Vorgabe trifft.</summary>
internal static class LieferungEndpunkte
{
    private const string Was = AuftragEndpunkte.Was;

    private const string Lieferung = "Lieferung";

    public static void MapLieferung(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auftraege/{nummer}");
        g.MapPost("/halt", Halt).Berechtigung(AuftragBerechtigungen.Aendern);
        g.MapPost("/lieferung", Melden).Berechtigung(AuftragBerechtigungen.LieferungMelden).ZweiVerbindungen();
        g.MapPost("/lieferung/{id:guid}/zurueck", Zuruecknehmen).Berechtigung(AuftragBerechtigungen.LieferungMelden).ZweiVerbindungen();
        api.MapGet("/pruefliste", async (Pruefliste liste, CancellationToken ct) => Results.Ok(await liste.LesenAsync(null, ct))).Berechtigung(AuftragBerechtigungen.Sehen);
        api.MapPost("/pruefliste", Entscheiden).Berechtigung(AuftragBerechtigungen.Sehen).PrueftSelbst(AuftragBerechtigungen.Aendern).PrueftSelbst(AuftragBerechtigungen.KlaerungBearbeiten);
    }

    // ---- Halt ----

    /// <summary>Position oder Auftrag ruht, oder es geht weiter. Kein Antrag und keine neue Auftragsbestätigung: Dem Kunden ist nichts anderes zugesagt.</summary>
    private static async Task<IResult> Halt(string nummer, HaltEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (AenderungEndpunkte.NichtAenderbar(a, nummer, e.Version) is { } nicht)
        {
            return nicht;
        }
        var grund = Auftragsregeln.Leer(e.Grund);
        if (e.Halt && grund is null || grund?.Length > Auftragsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig("Halt", "grund", grund is null ? "Bitte den Grund angeben, z. B. Zeichnung in Klärung." : $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.");
        }
        PositionEintrag? p = null;
        if (e.Position is { } nr && ((p = a!.Positionen.FirstOrDefault(x => x.Nummer == nr)) is null || !Auftragsregeln.Liefert(p.Art) || p.Status is not (Positionsstatus.Bestaetigt or Positionsstatus.Teilgeliefert)))
        {
            return Antworten.Ungueltig("Halt", "position", $"An Position {nr} ist nichts mehr offen.");
        }
        Setzen(db, a!, p, e.Halt, grund);
        return await AuftragEndpunkte.FertigAsync(db, a!, e.Version, pruefung, ct);
    }

    /// <summary>Setzt oder löst den Halt und sagt es den Folgemodulen.</summary>
    public static void Setzen(AuftragDbContext db, AuftragEintrag a, PositionEintrag? p, bool halt, string? grund)
    {
        if (p is null)
        {
            (a.Halt, a.Haltgrund) = (halt, halt ? grund : null);
        }
        else
        {
            (p.Halt, p.Haltgrund) = (halt, halt ? grund : null);
        }
        // Die Folgemodule kennen einen Rahmen nicht; sein Halt verhindert neue Abrufe.
        if (a.Art == Auftragsart.Rahmen)
        {
            return;
        }
        db.Veroeffentlichen(new AuftragGeaendert(a.Nummer, a.Partner, Bestaetigung(a), a.Halt, p is null ? [] : [new(p.Nummer, AuftragEndpunkte.Teil(a, p), AuftragEndpunkte.Teil(a, p), p.Halt)]));
    }

    private static int Bestaetigung(AuftragEintrag a) => a.Bestaetigungen.Select(b => b.Nummer).DefaultIfEmpty(1).Max();

    // ---- Lieferung ----

    /// <summary>
    /// Was hinausgegangen ist, bis es das Modul Versand gibt. Eine Menge füllt die Teillieferungen einer Position der Reihe nach. Die Meldung hat keinen Stand vom Kopf nötig: Sie stört niemanden, der gerade eine Änderung schreibt,
    /// und derselbe Lieferschein zählt je Teillieferung nur einmal.
    /// </summary>
    private static async Task<IResult> Melden(string nummer, LiefermeldungEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste, CancellationToken ct)
    {
        var vorab = await dienst.LadeAsync(nummer, true, ct);
        if (Unlieferbar(vorab, nummer) is { } nicht)
        {
            return nicht;
        }
        if (dienste.GetService<IKundenAuskunft>() is { } kunden && await kunden.PruefeAsync(vorab!.Partner, Vorhaben.Lieferschein, ct) is { Zulaessigkeit: Zulaessigkeit.Gesperrt } befund)
        {
            return Antworten.InVerwendung(Was, befund.Meldung ?? "Für den Kunden gilt eine Liefersperre.", "darf nicht geliefert werden");
        }
        Dictionary<int, Liefervorgabe> vorgaben = [];
        foreach (var p in vorab!.Positionen.Where(p => Auftragsregeln.Liefert(p.Art)))
        {
            vorgaben[p.Nummer] = await dienst.LiefervorgabeAsync(vorab, p.Artikel, ct);
        }

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await AuftragEndpunkte.SperreAsync(db, "termin", nummer, ct);
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (Unlieferbar(a, nummer) is { } spaeter)
        {
            return spaeter;
        }
        var fehler = new Dictionary<string, string>();
        var heute = Auftragsdienst.Heute();
        var datum = e.Datum ?? heute;
        if (datum > heute || datum < a!.Bestelldatum)
        {
            fehler["datum"] = datum > heute ? "Der Liefertag liegt in der Zukunft." : "Der Liefertag liegt vor der Bestellung.";
        }
        var schein = Auftragsregeln.Leer(e.Lieferschein);
        if (schein is null || schein.Length > Auftragsregeln.SchluesselMaxLaenge)
        {
            fehler["lieferschein"] = schein is null ? "Bitte die Nummer des Lieferscheins angeben." : $"Höchstens {Auftragsregeln.SchluesselMaxLaenge} Zeichen.";
        }
        var vermerk = Auftragsregeln.Leer(e.Vermerk);
        if (vermerk?.Length > Auftragsregeln.GrundMaxLaenge)
        {
            fehler["vermerk"] = $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.";
        }
        var zeilen = e.Zeilen ?? [];
        if (zeilen.Count == 0 || zeilen.DistinctBy(z => (z.Position, z.Einteilung)).Count() != zeilen.Count || zeilen.GroupBy(z => z.Position).Any(g => g.Count() > 1 && g.Any(z => z.Einteilung == 0)))
        {
            fehler["zeilen"] = zeilen.Count == 0 ? "Bitte mindestens eine Menge angeben." : "Bitte jede Position nur einmal angeben.";
        }
        for (var i = 0; i < zeilen.Count && fehler.Count == 0; i++)
        {
            var (z, feld) = (zeilen[i], $"zeilen[{i}].menge");
            if (a!.Positionen.FirstOrDefault(x => x.Nummer == z.Position) is not { } p || p.Status is not (Positionsstatus.Bestaetigt or Positionsstatus.Teilgeliefert) || !Auftragsregeln.Liefert(p.Art))
            {
                fehler[feld] = $"An Position {z.Position} ist nichts mehr zu liefern.";
            }
            else if (p.Halt)
            {
                fehler[feld] = $"Position {p.Nummer} steht auf Halt: {p.Haltgrund}";
            }
            else if (Auftragsregeln.Mengenfehler(z.Menge, p.Einheit) is { } falsch)
            {
                fehler[feld] = falsch;
            }
            else if (Verteilen(a, p, z, vorgaben[p.Nummer]) is var (verteilt, zuViel) && zuViel is not null)
            {
                fehler[feld] = zuViel;
            }
            else
            {
                foreach (var (t, menge) in verteilt)
                {
                    if (a.Lieferungen.Any(l => l.EinteilungId == t.Id && l.Beleg == schein && l.Quelle == LiefermeldungEintrag.Hand && l.RuecknahmeAm is null))
                    {
                        fehler["lieferschein"] = $"Lieferschein {schein} ist zu Position {p.Nummer} schon gemeldet.";
                        break;
                    }
                    Buchen(t, menge, vorgaben[p.Nummer]);
                    a.Lieferungen.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, EinteilungId = t.Id, Positionsnummer = p.Nummer, Einteilungsnummer = t.Nummer, Menge = menge, Datum = datum, Beleg = schein!, Vermerk = vermerk, Von = dienst.Benutzername, Am = DateTimeOffset.UtcNow });
                }
            }
        }
        if (fehler.Count == 0)
        {
            a!.Lieferstand();
            if (vermerk is null && a.Status == Auftragsstatus.Teilgeliefert && vorgaben.Values.Any(v => v.KeineTeillieferung))
            {
                fehler["vermerk"] = "Der Kunde nimmt keine Teillieferungen an. Bitte angeben, warum trotzdem ein Teil hinausgeht.";
            }
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Lieferung, fehler);
        }
        if (a!.Status == Auftragsstatus.Geliefert)
        {
            db.Veroeffentlichen(new AuftragAbgeschlossen(a.Nummer, a.Partner));
        }
        return await FertigAsync(db, a, transaktion, pruefung, ct);
    }

    private static IResult? Unlieferbar(AuftragEintrag? a, string nummer) =>
        a is null ? Antworten.NichtGefunden(Was, nummer)
        : a.Art == Auftragsart.Rahmen ? Antworten.InVerwendung(Was, $"Auftrag {nummer} ist ein Rahmen. Geliefert wird aus seinen Abrufen.", "hat nichts zu liefern")
        : !a.Aenderbar ? Antworten.InVerwendung(Was, a.Status == Auftragsstatus.Erfasst ? $"Auftrag {nummer} ist noch nicht bestätigt." : $"Auftrag {nummer} ist {Auftragsregeln.Text(a.Status)}.", "hat nichts zu liefern")
        : a.Halt ? Antworten.InVerwendung(Was, $"Auftrag {nummer} steht auf Halt: {a.Haltgrund}", "steht auf Halt")
        : null;

    /// <summary>Verteilt eine Menge auf die offenen Teillieferungen der Reihe nach; was darüber hinausgeht, trägt die letzte, soweit der Kunde Überlieferung zulässt.</summary>
    private static (IReadOnlyList<(EinteilungEintrag Teil, decimal Menge)> Verteilt, string? Fehler) Verteilen(AuftragEintrag a, PositionEintrag p, Lieferzeile z, Liefervorgabe vorgabe)
    {
        var teile = a.Zu(p).Where(t => !t.Erledigt && (z.Einteilung == 0 || t.Nummer == z.Einteilung)).OrderBy(t => t.BestaetigterTermin ?? DateOnly.MaxValue).ThenBy(t => t.Nummer).ToList();
        if (teile.Count == 0)
        {
            return ([], $"An Position {p.Nummer} ist nichts mehr zu liefern.");
        }
        var rest = z.Menge!.Value;
        var geliefert = a.Zu(p).Sum(t => t.Geliefert);
        var hoechstens = Lieferregel.Hoechstens(p.Menge, vorgabe.Ueber);
        if (geliefert + rest > hoechstens)
        {
            return ([], $"Bestellt sind {Auftragsregeln.Zahl(p.Menge)}, geliefert schon {Auftragsregeln.Zahl(geliefert)}; {(vorgabe.Ueber > 0 ? $"mit {Auftragsregeln.Zahl(vorgabe.Ueber)} % Überlieferung gehen" : "es gehen")} höchstens noch {Auftragsregeln.Zahl(Math.Max(0m, hoechstens - geliefert))}.");
        }
        List<(EinteilungEintrag Teil, decimal Menge)> l = [];
        foreach (var t in teile)
        {
            var menge = t == teile[^1] ? rest : Math.Min(rest, t.Menge - t.Geliefert);
            if (menge > 0)
            {
                l.Add((t, menge));
            }
            rest -= menge;
        }
        return (l, null);
    }

    private static void Buchen(EinteilungEintrag t, decimal menge, Liefervorgabe vorgabe)
    {
        t.Geliefert += menge;
        t.Erledigt = Lieferregel.Erledigt(t.Menge, t.Geliefert, vorgabe.Unter);
        t.Version++;
    }

    /// <summary>Eine irrtümliche Handmeldung zählt nicht mehr; sie bleibt mit Grund stehen.</summary>
    private static async Task<IResult> Zuruecknehmen(string nummer, Guid id, RuecknahmeEingabe e, AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, CancellationToken ct)
    {
        var grund = Auftragsregeln.Leer(e.Grund);
        if (grund is null || grund.Length > Auftragsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Lieferung, "grund", grund is null ? "Bitte den Grund angeben." : $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.");
        }
        if (await dienst.LadeAsync(nummer, true, ct) is not { } vorab || vorab.Lieferungen.FirstOrDefault(l => l.Id == id) is not { } gemeldet)
        {
            return Antworten.NichtGefunden(Lieferung, nummer);
        }
        var vorgabe = await dienst.LiefervorgabeAsync(vorab, vorab.Positionen.FirstOrDefault(p => p.Nummer == gemeldet.Positionsnummer)?.Artikel, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await AuftragEndpunkte.SperreAsync(db, "termin", nummer, ct);
        var a = await dienst.LadeAsync(nummer, false, ct);
        if (a?.Lieferungen.FirstOrDefault(l => l.Id == id) is not { } lieferung || a.Einteilungen.FirstOrDefault(t => t.Id == lieferung.EinteilungId) is not { } t || a.Positionen.FirstOrDefault(p => p.Id == t.PositionId) is not { } position)
        {
            return Antworten.NichtGefunden(Lieferung, nummer);
        }
        if (lieferung.RuecknahmeAm is not null || lieferung.Quelle != LiefermeldungEintrag.Hand || position.Status == Positionsstatus.Berechnet)
        {
            return Antworten.InVerwendung(Lieferung, lieferung.RuecknahmeAm is not null ? "Sie ist schon zurückgenommen." : "Sie ist schon berechnet oder kommt aus dem Versand.", "lässt sich nicht zurücknehmen");
        }
        var fertig = a.Status == Auftragsstatus.Geliefert;
        (lieferung.RuecknahmeAm, lieferung.RuecknahmeVon, lieferung.Ruecknahmegrund) = (DateTimeOffset.UtcNow, dienst.Benutzername, grund);
        Buchen(t, -lieferung.Menge, vorgabe);
        a.Lieferstand();
        if (fertig)
        {
            db.Veroeffentlichen(new AuftragGeaendert(a.Nummer, a.Partner, Bestaetigung(a), a.Halt, [new(position.Nummer, AuftragEndpunkte.Teil(a, position), AuftragEndpunkte.Teil(a, position), position.Halt)]));
        }
        return await FertigAsync(db, a, transaktion, pruefung, ct);
    }

    /// <summary>Ohne neuen Stand am Kopf: Wer gerade eine Änderung schreibt, behält seine Eingaben; die Mengen prüft die Bestätigung der Änderung noch einmal.</summary>
    private static async Task<IResult> FertigAsync(AuftragDbContext db, AuftragEintrag a, IDbContextTransaction transaktion, Auftragspruefung pruefung, CancellationToken ct)
    {
        a.GeaendertAm = DateTimeOffset.UtcNow;
        if (await Antworten.SichernAsync(db, Lieferung, ct) is { } konflikt)
        {
            return konflikt;
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(await pruefung.AusgabeAsync(a, ct));
    }

    // ---- Prüfliste ----

    private static async Task<IResult> Entscheiden(PruefEingabe e, AuftragDbContext db, Auftragsdienst dienst, Pruefliste liste, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.Anlass is not { } anlass || !Enum.IsDefined(anlass) || e.Entscheidung is not { } entscheidung || !Enum.IsDefined(entscheidung))
        {
            return Antworten.Ungueltig("Prüfung", "entscheidung", "Bitte entscheiden: weiter oder Halt.");
        }
        var fertigung = anlass == Pruefanlass.Artikelsperre && await rechte.HatAsync(AuftragBerechtigungen.KlaerungBearbeiten, ct);
        if (!fertigung && !await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, AuftragBerechtigungen.Aendern, "Diese Zeile entscheidet jemand anderes.");
        }
        var vermerk = Auftragsregeln.Leer(e.Vermerk);
        if (vermerk?.Length > Auftragsregeln.GrundMaxLaenge || (vermerk is null && anlass == Pruefanlass.Artikelsperre && entscheidung == Pruefentscheidung.Weiter))
        {
            return Antworten.Ungueltig("Prüfung", "vermerk", vermerk is null ? "Bitte angeben, warum es trotz der Sperre weitergeht." : $"Höchstens {Auftragsregeln.GrundMaxLaenge} Zeichen.");
        }
        var a = await dienst.LadeAsync(e.Auftrag ?? "", false, ct);
        if (AenderungEndpunkte.NichtAenderbar(a, e.Auftrag ?? "", null) is { } nicht)
        {
            return nicht;
        }
        var zeile = (await liste.LesenAsync(a!.Id, ct)).FirstOrDefault(z => z.Position == e.Position && z.Anlass == anlass && z.Merkmal == e.Merkmal);
        if (zeile is null || a.Positionen.FirstOrDefault(p => p.Nummer == e.Position) is not { } position)
        {
            return Antworten.InVerwendung("Prüfung", "Darüber ist schon entschieden, oder der Anlass besteht nicht mehr.", "ist erledigt");
        }
        var satz = a.Pruefzeilen.FirstOrDefault(z => z.PositionId == position.Id && z.Anlass == anlass && z.Merkmal == zeile.Merkmal);
        if (satz is null)
        {
            satz = new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = position.Id, Positionsnummer = position.Nummer, Anlass = anlass, Merkmal = zeile.Merkmal, Seit = DateTimeOffset.UtcNow };
            a.Pruefzeilen.Add(satz);
        }
        (satz.Entscheidung, satz.Vermerk, satz.Von, satz.Am) = (entscheidung, vermerk, dienst.Benutzername, DateTimeOffset.UtcNow);
        if (entscheidung == Pruefentscheidung.Halt && !position.Halt)
        {
            Setzen(db, a, position, true, vermerk ?? zeile.Text);
        }
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, a.Version);
        return await Antworten.SichernOderKonfliktAsync(db, "Prüfung", ct) ?? Results.Ok(await liste.LesenAsync(null, ct));
    }
}
