using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

internal sealed record Fundstelle(string Objektart, int Anzahl, IReadOnlyList<string> Beispiele);

internal sealed record Freitextzeile(string Text, Partnerbezugsart Bezug, int Anzahl, IReadOnlyList<Fundstelle> Fundstellen);

/// <param name="Grund">Warum dieser Partner passt.</param>
/// <param name="Eindeutig">Kein zweiter Partner passt ebenso gut.</param>
internal sealed record Partnervorschlag(string Nummer, string Name, string? Plz, string? Ort, string Grund, bool Eindeutig);

/// <summary>Schreibweisen, die denselben Namen meinen dürften, mit gemeinsamen Vorschlägen.</summary>
internal sealed record Freitextgruppe(string Schluessel, Partnerbezugsart Bezug, int Anzahl, IReadOnlyList<Freitextzeile> Texte, IReadOnlyList<Partnervorschlag> Vorschlaege);

internal sealed record Zuordnungsliste(int Schreibweisen, int Objekte, IReadOnlyList<Freitextgruppe> Gruppen);

internal sealed record Zuordnungswahl(string? Text, Partnerbezugsart Bezug, string? Partner);

internal sealed record Zuordnungsauftrag(IReadOnlyList<Zuordnungswahl>? Zeilen);

/// <param name="Artikel">Nummern der beteiligten Objekte.</param>
internal sealed record Konfliktausgabe(string Modul, string Objektart, IReadOnlyList<string> Objekte, string Grund);

/// <param name="Konflikte">Nicht leer: Die Zeile wird nicht ausgeführt, bis das geklärt ist.</param>
internal sealed record Vorschauzeile(string Text, Partnerbezugsart Bezug, string Partner, string Partnername, int Anzahl, IReadOnlyList<Fundstelle> Fundstellen, IReadOnlyList<Konfliktausgabe> Konflikte);

internal sealed record Zuordnungsvorschau(int Ausfuehrbar, int Objekte, IReadOnlyList<Vorschauzeile> Zeilen);

internal sealed record Zuordnungsergebnis(Guid Lauf, int Objekte, int Schreibweisen, IReadOnlyList<Vorschauzeile> Offen);

internal sealed record Laufzeile(string Text, Partnerbezugsart Bezug, string Partner, string Partnername);

/// <param name="Ruecknehmbar">Ausgeführt, oder abgebrochen und noch nicht zurückgesetzt.</param>
internal sealed record Laufausgabe(Guid Id, Laufstatus Status, int Objekte, DateTimeOffset AusgefuehrtAm, string AusgefuehrtVon, DateTimeOffset? ZurueckgenommenAm, string? ZurueckgenommenVon, bool Ruecknehmbar,
    IReadOnlyList<Laufzeile> Zeilen, int Version);

/// <summary>
/// Zuordnungsliste (BP09) unter <c>/api/partner/zuordnung</c>: Kundennamen, die noch als Text in Belegen stehen, einem Partner zuordnen. Die Daten
/// gehören den Modulen (<see cref="IPartnerbezug"/>); hier stehen Vorschlag, Entscheidung, Lauf und Rücknahme. Nichts geschieht ohne Entscheidung.
/// </summary>
internal static class ZuordnungEndpunkte
{
    private const string Was = "Zuordnung";
    private const int LaeufeHoechstens = 50;

    /// <summary>Danach gilt ein laufender Lauf als abgebrochen (Host beendet) und lässt sich zurücknehmen.</summary>
    private static readonly TimeSpan Laufzeit = TimeSpan.FromMinutes(10);

    public static void MapZuordnung(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/zuordnung").Berechtigung(PartnerBerechtigungen.ZuordnungAusfuehren);
        g.MapGet("", async (PartnerDbContext db, IEnumerable<IPartnerbezug> module, CancellationToken ct) => Results.Ok(await ListeAsync(db, module, ct)));
        g.MapPost("/vorschau", Vorschau);
        g.MapPost("", Ausfuehren);
        g.MapGet("/laeufe", Laeufe);
        g.MapPost("/laeufe/{id:guid}/zuruecknehmen", Zuruecknehmen);
    }

    private static async Task<List<Partnerfreitext>> FreitexteAsync(IEnumerable<IPartnerbezug> module, CancellationToken ct)
    {
        var alle = new List<Partnerfreitext>();
        foreach (var m in module)
        {
            alle.AddRange(await m.FreitexteAsync(ct));
        }
        return alle;
    }

    private static List<Fundstelle> Fundstellen(IEnumerable<Partnerfreitext> texte) =>
        [.. texte.GroupBy(t => t.Objektart, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new Fundstelle(g.Key, g.Sum(t => t.Anzahl), [.. g.SelectMany(t => t.Beispiele ?? [])]))];

    private static async Task<Zuordnungsliste> ListeAsync(PartnerDbContext db, IEnumerable<IPartnerbezug> module, CancellationToken ct)
    {
        var texte = await FreitexteAsync(module, ct);
        if (texte.Count == 0)
        {
            return new(0, 0, []);
        }
        var alle = await db.Partner.AsNoTracking().Select(p => new { p.Id, p.Nummer, p.Name, p.Name2, p.Kurzname, p.Plz, p.Ort, p.Debitorennummer, p.Kreditorennummer, p.ErsetztDurch, Rollen = p.Rollen.Select(r => r.Rolle).ToList() }).ToListAsync(ct);
        var gesperrt = (await PartnerAuskunft.WirksameSperren(db).Where(s => s.Art == nameof(Sperrart.Stammsatzsperre)).Select(s => s.PartnerId).ToListAsync(ct)).ToHashSet();
        var frueher = (await db.Zuordnungslaeufe.AsNoTracking().Where(l => l.Status == nameof(Laufstatus.Ausgefuehrt)).SelectMany(l => l.Zeilen).Select(z => new { z.Text, z.Bezug, z.Partner }).ToListAsync(ct))
            .ToLookup(z => (z.Text, z.Bezug), z => z.Partner);
        var namen = alle.ToDictionary(p => p.Nummer, StringComparer.Ordinal);
        var gruppen = new List<Freitextgruppe>();
        foreach (var bezug in texte.Select(t => t.Bezug).Distinct().Order())
        {
            // Zuordnen lässt sich nur einem Partner mit der passenden Rolle.
            var regel = new Zuordnungsregel(alle.Where(p => p.Rollen.Exists(r => Passt(r, bezug)))
                .Select(p => new Zuordnungskandidat(p.Nummer, p.Name, p.Name2, p.Kurzname, p.Debitorennummer, p.Kreditorennummer, gesperrt.Contains(p.Id), p.ErsetztDurch)));
            foreach (var g in texte.Where(t => t.Bezug == bezug).GroupBy(t => Zuordnungsregel.Gruppenschluessel(t.Text), StringComparer.Ordinal))
            {
                var zeilen = g.GroupBy(t => t.Text, StringComparer.Ordinal).Select(t => new Freitextzeile(t.Key, bezug, t.Sum(x => x.Anzahl), Fundstellen(t))).OrderByDescending(t => t.Anzahl).ThenBy(t => t.Text, StringComparer.Ordinal).ToList();
                // Die Vorschläge der häufigsten Schreibweise zuerst; eine seltenere kann einen besseren Grund haben.
                var vorschlaege = zeilen.SelectMany(z => regel.Vorschlagen(z.Text, [.. frueher[(z.Text, bezug.ToString())]])).GroupBy(v => v.Nummer, StringComparer.Ordinal)
                    .Select(v => v.OrderByDescending(x => x.Eindeutig).First()).OrderByDescending(v => v.Eindeutig).Take(3).ToList();
                var einer = vorschlaege.Count(v => v.Eindeutig) == 1;
                gruppen.Add(new(g.Key, bezug, zeilen.Sum(z => z.Anzahl), zeilen,
                    [.. vorschlaege.Select(v => new Partnervorschlag(v.Nummer, namen[v.Nummer].Name, namen[v.Nummer].Plz, namen[v.Nummer].Ort, v.Grund, einer && v.Eindeutig))]));
            }
        }
        return new(gruppen.Sum(g => g.Texte.Count), gruppen.Sum(g => g.Anzahl), [.. gruppen.OrderByDescending(g => g.Anzahl).ThenBy(g => g.Schluessel, StringComparer.Ordinal)]);
    }

    /// <summary>Wer als Kunde bzw. Lieferant genannt ist: Fremdbearbeiter und Spediteure liefern auch.</summary>
    public static bool Passt(string rolle, Partnerbezugsart bezug) => (rolle == nameof(Partnerrolle.Kunde)) == (bezug == Partnerbezugsart.Kunde);

    /// <summary>Prüft die Wahl und fragt jedes Modul nach Konflikten. Ein Text mit Konflikt in einem Modul bleibt in allen offen.</summary>
    private static async Task<(IReadOnlyList<Vorschauzeile> Zeilen, IResult? Fehler)> PruefenAsync(Zuordnungsauftrag auftrag, PartnerAuskunft auskunft, IReadOnlyList<IPartnerbezug> module, CancellationToken ct)
    {
        var wahl = (auftrag.Zeilen ?? []).Where(z => z.Text is not null).ToList();
        if (wahl.Count == 0)
        {
            return ([], Antworten.Ungueltig(Was, "zeilen", "Mindestens eine Schreibweise einem Partner zuordnen."));
        }
        if (wahl.GroupBy(z => (z.Text, z.Bezug)).Any(g => g.Count() > 1))
        {
            return ([], Antworten.Ungueltig(Was, "zeilen", "Eine Schreibweise lässt sich nur einem Partner zuordnen."));
        }
        var partner = new Dictionary<(string, Partnerbezugsart), Partnerstammsatz>();
        foreach (var (nummer, bezug) in wahl.Select(z => (z.Partner?.Trim() ?? "", z.Bezug)).Distinct())
        {
            if (nummer.Length == 0 || await auskunft.LesenAsync(nummer, bezug, ct) is not { } p)
            {
                return ([], Antworten.Ungueltig(Was, "zeilen", $"Den Partner {(nummer.Length == 0 ? "(leer)" : nummer)} gibt es nicht mit der Rolle {bezug}."));
            }
            if (p.Gesperrt)
            {
                return ([], Antworten.Ungueltig(Was, "zeilen", $"Partner {p.Nummer} {p.Name} ist gesperrt und nicht neu wählbar."));
            }
            partner[(nummer, bezug)] = p;
        }
        var texte = (await FreitexteAsync(module, ct)).ToLookup(t => (t.Text, t.Bezug));
        // Was inzwischen jemand anderes zugeordnet hat, fällt still weg: Es gibt nichts mehr zu tun.
        var offene = wahl.Where(z => texte.Contains((z.Text!, z.Bezug))).ToList();
        List<Partnerzuordnung> zuordnungen = [.. offene.Select(z => new Partnerzuordnung(Guid.Empty, z.Text!, z.Bezug, partner[(z.Partner!.Trim(), z.Bezug)].Nummer))];
        var konflikte = new List<Partnerkonflikt>();
        foreach (var m in module)
        {
            konflikte.AddRange(await m.PruefenAsync(zuordnungen, ct));
        }
        var jeText = konflikte.ToLookup(k => k.Text, StringComparer.Ordinal);
        return ([.. offene.Select(z =>
        {
            var p = partner[(z.Partner!.Trim(), z.Bezug)];
            var fund = texte[(z.Text!, z.Bezug)].ToList();
            return new Vorschauzeile(z.Text!, z.Bezug, p.Nummer, p.Name, fund.Sum(t => t.Anzahl), Fundstellen(fund),
                [.. jeText[z.Text!].Select(k => new Konfliktausgabe(k.Objekte[0].Modul, k.Objekte[0].Objektart, [.. k.Objekte.Select(o => o.Schluessel)], k.Grund))]);
        })], null);
    }

    private static async Task<IResult> Vorschau(Zuordnungsauftrag auftrag, PartnerAuskunft auskunft, IEnumerable<IPartnerbezug> module, CancellationToken ct)
    {
        var (zeilen, fehler) = await PruefenAsync(auftrag, auskunft, [.. module], ct);
        var gut = zeilen.Where(z => z.Konflikte.Count == 0).ToList();
        return fehler ?? Results.Ok(new Zuordnungsvorschau(gut.Count, gut.Sum(z => z.Anzahl), zeilen));
    }

    /// <summary>
    /// Führt aus, was ohne Konflikt ist. Jedes Modul sichert für sich; scheitert eines, nimmt der Lauf die anderen zurück. Der Lauf steht vorher in
    /// der Datenbank, damit er auch nach einem Abbruch des Hosts zurückgenommen werden kann.
    /// </summary>
    private static async Task<IResult> Ausfuehren(Zuordnungsauftrag auftrag, PartnerDbContext db, PartnerAuskunft auskunft, IEnumerable<IPartnerbezug> dienste, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        List<IPartnerbezug> module = [.. dienste];
        var (zeilen, fehler) = await PruefenAsync(auftrag, auskunft, module, ct);
        if (fehler is not null)
        {
            return fehler;
        }
        var gut = zeilen.Where(z => z.Konflikte.Count == 0).ToList();
        if (gut.Count == 0)
        {
            return Antworten.InVerwendung(Was, zeilen.Count == 0 ? "Diese Schreibweisen sind inzwischen zugeordnet. Die Liste neu laden." : string.Join(" ", zeilen.SelectMany(z => z.Konflikte).Select(k => k.Grund).Distinct()), "nicht ausgeführt");
        }
        var jetzt = DateTimeOffset.UtcNow;
        var lauf = new ZuordnungslaufEintrag { Id = Guid.CreateVersion7(), AusgefuehrtVon = benutzer.Name, ErstelltAm = jetzt, GeaendertAm = jetzt, Version = 1 };
        foreach (var z in gut)
        {
            lauf.Zeilen.Add(new ZuordnungszeileEintrag { LaufId = lauf.Id, Text = z.Text, Bezug = z.Bezug.ToString(), Partner = z.Partner });
        }
        db.Zuordnungslaeufe.Add(lauf);
        if (await BeginnenAsync(db, ct) is { } belegt)
        {
            return belegt;
        }
        List<Partnerzuordnung> zuordnungen = [.. gut.Select(z => new Partnerzuordnung(lauf.Id, z.Text, z.Bezug, z.Partner))];
        try
        {
            foreach (var m in module)
            {
                lauf.Objekte += await m.ZuordnenAsync(zuordnungen, ct);
            }
        }
        catch (Exception ex)
        {
            // Ab hier ohne Abbruch durch den Aufrufer: Ein halber Lauf soll nicht stehen bleiben.
            lauf.Objekte = 0;
            await ZuruecksetzenAsync(db, lauf, module, benutzer.Name);
            if (ex is PartnerkonfliktException)
            {
                return Antworten.InVerwendung(Was, $"{ex.Message} Es ist nichts zugeordnet.", "nicht ausgeführt");
            }
            throw;
        }
        lauf.Status = nameof(Laufstatus.Ausgefuehrt);
        Antworten.NaechsteVersion(db, lauf, lauf.Version);
        await db.SaveChangesAsync(CancellationToken.None);
        return Results.Ok(new Zuordnungsergebnis(lauf.Id, lauf.Objekte, gut.Count, [.. zeilen.Where(z => z.Konflikte.Count > 0)]));
    }

    /// <summary>Sichert den Lauf als „läuft“; ein eindeutiger Index lässt je Mandant nur einen zu.</summary>
    private static async Task<IResult?> BeginnenAsync(PartnerDbContext db, CancellationToken ct)
    {
        try
        {
            return await Antworten.SichernAsync(db, Was, ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) == Ueberfuehrungsmodell.IndexLaeuft)
        {
            return Antworten.InVerwendung(Was, "Gerade läuft eine andere Zuordnung. Kurz warten und die Liste neu laden.", "läuft schon");
        }
    }

    private static async Task ZuruecksetzenAsync(PartnerDbContext db, ZuordnungslaufEintrag lauf, IReadOnlyList<IPartnerbezug> module, string wer)
    {
        var vollstaendig = true;
        foreach (var m in module)
        {
            try
            {
                await m.ZuruecknehmenAsync(lauf.Id, CancellationToken.None);
            }
            catch (Exception ex) when (ex is PartnerkonfliktException or DbUpdateException)
            {
                vollstaendig = false;
            }
        }
        lauf.Status = vollstaendig ? nameof(Laufstatus.Zurueckgenommen) : nameof(Laufstatus.Unvollstaendig);
        (lauf.ZurueckgenommenAm, lauf.ZurueckgenommenVon, lauf.GeaendertAm) = (DateTimeOffset.UtcNow, wer, DateTimeOffset.UtcNow);
        Antworten.NaechsteVersion(db, lauf, lauf.Version);
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static bool Ruecknehmbar(ZuordnungslaufEintrag l) => l.Status is nameof(Laufstatus.Ausgefuehrt) or nameof(Laufstatus.Unvollstaendig) || (l.Status == nameof(Laufstatus.Laeuft) && l.GeaendertAm < DateTimeOffset.UtcNow - Laufzeit);

    /// <summary>Die letzten Läufe, neueste zuerst.</summary>
    private static async Task<IResult> Laeufe(PartnerDbContext db, CancellationToken ct)
    {
        var laeufe = await db.Zuordnungslaeufe.AsNoTracking().Include(l => l.Zeilen).OrderByDescending(l => l.ErstelltAm).Take(LaeufeHoechstens).ToListAsync(ct);
        var nummern = laeufe.SelectMany(l => l.Zeilen).Select(z => z.Partner).Distinct().ToList();
        var namen = await db.Partner.AsNoTracking().Where(p => nummern.Contains(p.Nummer)).ToDictionaryAsync(p => p.Nummer, p => p.Kurzname, ct);
        return Results.Ok(laeufe.Select(l => new Laufausgabe(l.Id, Enum.Parse<Laufstatus>(l.Status), l.Objekte, l.ErstelltAm, l.AusgefuehrtVon, l.ZurueckgenommenAm, l.ZurueckgenommenVon, Ruecknehmbar(l),
            [.. l.Zeilen.OrderBy(z => z.Text, StringComparer.Ordinal).Select(z => new Laufzeile(z.Text, Enum.Parse<Partnerbezugsart>(z.Bezug), z.Partner, namen.GetValueOrDefault(z.Partner) ?? ""))], l.Version)));
    }

    /// <summary>Nimmt einen Lauf zurück: Die Objekte tragen wieder nur den Text. Was danach jemand von Hand geändert hat, bleibt.</summary>
    private static async Task<IResult> Zuruecknehmen(Guid id, Versionseingabe e, PartnerDbContext db, IEnumerable<IPartnerbezug> module, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        if (await db.Zuordnungslaeufe.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lauf)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (lauf.Version != e.Version)
        {
            return Antworten.Konflikt(Was, lauf.Version);
        }
        if (!Ruecknehmbar(lauf))
        {
            return Antworten.InVerwendung(Was, lauf.Status == nameof(Laufstatus.Laeuft) ? "Der Lauf ist noch nicht fertig." : "Der Lauf ist schon zurückgenommen.", "nicht zurückgenommen");
        }
        lauf.Status = nameof(Laufstatus.Laeuft);
        lauf.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, lauf, e.Version);
        if (await BeginnenAsync(db, ct) is { } belegt)
        {
            return belegt;
        }
        await ZuruecksetzenAsync(db, lauf, [.. module], benutzer.Name);
        return lauf.Status == nameof(Laufstatus.Zurueckgenommen)
            ? Results.NoContent()
            : Antworten.InVerwendung(Was, "Zu einem Artikel dieses Laufs gibt es inzwischen einen zweiten mit demselben Kundennamen und derselben Zeichnung. Erst einen der beiden ersetzen, dann noch einmal zurücknehmen.", "nur zum Teil zurückgenommen");
    }
}
