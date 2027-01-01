using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Ressourcen.Contracts;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Netto-Rüstliste (WZ25): Werkzeugliste des Arbeitsgangs gegen das, was im Magazin steckt. Rechnet bei jedem Aufruf neu und speichert nichts.</summary>
internal sealed class Ruestdienst(WerkzeugeDbContext db, Werkzeugdienst dienst, Halterdienst halter, IServiceProvider dienste)
{
    private const string Was = "Rüstliste";
    private const int WartendeMax = 20;

    /// <summary>„Vorschlag an die AV“: andere Werkzeuge als in der Liste haben sich bewährt.</summary>
    public static Vorgangstyp Vorschlagstyp { get; } = new("werkzeuge.liste.vorschlag", "Werkzeugliste anpassen?", WerkzeuglisteEintrag.Objektart, WerkzeugeBerechtigungen.ListeAendern, Systemrollen.Arbeitsvorbereitung) { FristStunden = 40 };

    private sealed record Typ(Guid Id, string Nummer, string Bezeichnung, bool Gesperrt, Standgroessenart? Art, decimal? Standgroesse, IReadOnlyList<(Guid Komponente, int Menge)> Stueckliste);

    /// <param name="Lueckenhaft">Nur ein Teil der Zeilen nennt einen Eingriff: Der Bedarf ist höher als die Summe.</param>
    private sealed record Bedarfszeile(Typ Typ, Listenbedarf Bedarf, IReadOnlyList<string> Plaetze, string? Bemerkung, bool Lueckenhaft);

    public async Task<Ruestauftrag?> AuftragAsync(string code, string? arbeitsplatz, CancellationToken ct)
    {
        foreach (var quelle in dienste.GetServices<IRuestauftraege>())
        {
            if (await quelle.FindeAsync(code, arbeitsplatz, ct) is { } auftrag)
            {
                return auftrag;
            }
        }
        return null;
    }

    public async Task<IReadOnlyList<Ruestauftrag>> WartendeAsync(string arbeitsplatz, CancellationToken ct)
    {
        List<Ruestauftrag> alle = [];
        foreach (var quelle in dienste.GetServices<IRuestauftraege>())
        {
            alle.AddRange(await quelle.WartendeAsync(arbeitsplatz, WartendeMax, ct));
        }
        return alle;
    }

    /// <summary>Ohne Karte rüstet man nach Liste und Stückzahl, z. B. für ein Musterteil.</summary>
    public async Task<(IResult? Problem, Ruestliste? Liste)> LesenAsync(string? code, string? arbeitsplatz, string? liste, int? stueck, CancellationToken ct)
    {
        arbeitsplatz = Werkzeugregeln.Leer(arbeitsplatz);
        if (stueck is < 1 or > Werkzeugregeln.MengeMax)
        {
            return (Antworten.Ungueltig(Was, "stueck", $"Eine ganze Zahl von 1 bis {Werkzeugregeln.Zahl(Werkzeugregeln.MengeMax)}."), null);
        }
        Ruestauftrag? auftrag = null;
        if (Werkzeugregeln.Leer(code) is { } gescannt)
        {
            auftrag = await AuftragAsync(gescannt, arbeitsplatz, ct);
            if (auftrag is null)
            {
                return (Antworten.NichtGefunden("Arbeitsgang", gescannt), null);
            }
        }
        var (version, kopf, listenhinweis) = await ListeAsync(auftrag, arbeitsplatz, Werkzeugregeln.Leer(liste)?.ToUpperInvariant(), ct);
        if (version is null && liste is not null)
        {
            return (Antworten.NichtGefunden("Freigegebene Werkzeugliste", liste), null);
        }
        if ((arbeitsplatz ?? auftrag?.Arbeitsplatz ?? kopf?.Arbeitsplatz) is not { } maschine)
        {
            return (Antworten.Ungueltig(Was, "arbeitsplatz", auftrag is null ? "Bitte die Karte scannen oder Maschine und Werkzeugliste wählen." : "Am Arbeitsgang steht keine Maschine. Bitte eine wählen."), null);
        }
        var los = stueck ?? auftrag?.Stueck ?? 1;
        List<string> hinweise = [.. new[] { auftrag?.Hinweis, listenhinweis, kopf is not null && kopf.Arbeitsplatz != maschine ? $"Die Werkzeugliste gilt für {kopf.Arbeitsplatz}, gerüstet wird {maschine}." : null }.OfType<string>()];
        var bedarf = version is null ? [] : await BedarfAsync(version, los, ct);
        if (bedarf.Count > 0 && await LaufendesAsync(maschine, auftrag?.Bezug, ct) is { } laufendes)
        {
            hinweise.Add(laufendes);
        }
        var schluessel = auftrag?.Bezug.Schluessel ?? kopf?.Nummer ?? maschine;
        return (null, await RechnenAsync(schluessel, auftrag, maschine, kopf, version, los, bedarf, hinweise, ct));
    }

    /// <summary>Gerüstet wird oft, während der vorige Auftrag noch läuft: Der Rest im Magazin ist dann höher als am Ende. Abgezogen wird das hier nicht, also steht es da.</summary>
    private async Task<string?> LaufendesAsync(string maschine, Objektbezug? eigener, CancellationToken ct) =>
        (await WartendeAsync(maschine, ct)).Where(a => a.Laeuft && a.Bezug != eigener).Select(a => a.Bezug.Schluessel).ToList() switch
        {
            [] => null,
            [var einer] => $"An {maschine} läuft noch {einer}. Was dieser Auftrag bis zum Ende verbraucht, ist vom Rest nicht abgezogen.",
            var alle => $"An {maschine} laufen noch {string.Join(", ", alle)}. Was diese Aufträge bis zum Ende verbrauchen, ist vom Rest nicht abgezogen.",
        };

    private async Task<Ruestliste> RechnenAsync(string schluessel, Ruestauftrag? auftrag, string maschine, WerkzeuglisteEintrag? kopf, ListenversionEintrag? version, int los, List<Bedarfszeile> bedarf, List<string> hinweise, CancellationToken ct)
    {
        var typen = bedarf.ConvertAll(b => (Guid?)b.Typ.Id);
        var plaetze = await db.Magazine.AsNoTracking().Where(m => m.Arbeitsplatz == maschine).Select(m => (int?)m.Plaetze).FirstOrDefaultAsync(ct);
        var exemplare = await db.Exemplare.AsNoTracking().Where(h => h.Arbeitsplatz == maschine || (h.Zustand == Exemplarzustand.Bereit && typen.Contains(h.KomplettwerkzeugId))).ToListAsync(ct);
        var zeilen = (await halter.ZeilenAsync(exemplare, ct)).ToDictionary(z => z.Kennzeichen, StringComparer.Ordinal);
        var magazin = exemplare.Where(h => h.Platz is not null).OrderBy(h => h.Platz).ToList();
        if (plaetze is null)
        {
            hinweise.Add($"Für {maschine} ist noch kein Magazin eingerichtet (WZ27).");
        }

        hinweise.AddRange(bedarf.Where(b => b.Lueckenhaft).Select(b => $"{b.Typ.Nummer}: Nicht jede Zeile der Werkzeugliste nennt den Eingriff. Gebraucht wird mehr, als hier steht."));

        var arten = bedarf.ToDictionary(b => b.Typ.Nummer, b => b.Typ.Art, StringComparer.Ordinal);
        List<Magazinwerkzeug> steckt = [.. magazin.Select(h => Steckend(h, zeilen[h.Kennzeichen], schluessel, arten))];
        List<Listenbedarf> gebraucht = bedarf.ConvertAll(b => b.Bedarf);
        var ergebnis = Ruestrechnung.Rechnen(gebraucht, steckt, plaetze, []);
        if (ergebnis.Entladen > 0)
        {
            ergebnis = Ruestrechnung.Rechnen(gebraucht, steckt, plaetze, await WartendeWerkzeugeAsync(maschine, schluessel, ct));
        }

        var teile = bedarf.SelectMany(b => b.Typ.Stueckliste).Select(z => z.Komponente).Distinct().ToList();
        var komponenten = await db.Komponenten.AsNoTracking().Where(k => teile.Contains(k.Id)).Select(k => new { k.Id, k.Nummer, k.Bezeichnung, k.Klasse }).ToDictionaryAsync(k => k.Id, ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        var bestand = await dienst.BestandAsync(teile, ct);
        var vergeben = magazin.Select(h => h.Platz!.Value).ToHashSet();
        var genannt = bedarf.SelectMany(b => b.Plaetze).Select(Halterregeln.Platz).OfType<int>().ToHashSet();
        List<Ruestzeile> ausgabe = [];
        foreach (var (b, netto) in bedarf.Zip(ergebnis.Zeilen))
        {
            var da = b.Typ.Stueckliste.Select(z => (z.Menge, Da: bestand[z.Komponente].Where(o => o.Zustand == Bestandszustand.Neu || (o.Zustand == Bestandszustand.Gebraucht && klassen.GetValueOrDefault(komponenten[z.Komponente].Klasse) is { } k && !Halterregeln.Schneidet(k.Art))).Sum(o => o.Menge), Teil: komponenten[z.Komponente])).ToList();
            ausgabe.Add(new(b.Typ.Nummer, b.Typ.Bezeichnung, netto.Lage, netto.Fehlen, netto.Bedarf, netto.Rest, netto.Offen, b.Typ.Art, b.Typ.Standgroesse, b.Typ.Gesperrt, Werkzeugregeln.Leer(string.Join(", ", b.Plaetze)),
                netto.Fehlen > 0 ? Platzvorschlag(b.Plaetze, vergeben, genannt, plaetze) : null, b.Bemerkung,
                [.. magazin.Where(h => Gilt(h, schluessel) == b.Typ.Nummer).Select(h => zeilen[h.Kennzeichen])],
                [.. exemplare.Where(h => h.Zustand == Exemplarzustand.Bereit && h.KomplettwerkzeugId == b.Typ.Id).OrderByDescending(h => h.Rest ?? 0).ThenBy(h => h.Kennzeichen, StringComparer.Ordinal).Select(h => zeilen[h.Kennzeichen])],
                b.Typ.Gesperrt ? 0 : Ruestrechnung.Montierbar([.. da.Select(d => (d.Menge, d.Da))]), [.. da.Where(d => d.Da < d.Menge).Select(d => $"{d.Teil.Nummer} {d.Teil.Bezeichnung}: {d.Da} da, {d.Menge} nötig")]));
        }

        var nachPlatz = magazin.ToDictionary(h => h.Platz!.Value, h => zeilen[h.Kennzeichen]);
        var namen = await HalterEndpunkte.NamenAsync(dienste, [maschine], ct);
        return new(schluessel, auftrag is null ? null : Kopf(auftrag), maschine, namen.GetValueOrDefault(maschine), kopf?.Nummer, version?.Versionsnummer, kopf?.Programm ?? auftrag?.Programm, los, hinweise, plaetze, ergebnis.Frei, ergebnis.Fehlen, ergebnis.Entladen, ausgabe,
            [.. ergebnis.Vorschlag.Select(p => nachPlatz[p])], version is null ? [] : await VorrichtungenAsync(version, ct),
            [.. magazin.Where(h => h.StattFuer == schluessel && h.Statt is not null && !h.StattGeklaert).Select(h => new Abweichung(h.Kennzeichen, h.Statt!, h.Komplettwerkzeug!, h.Platz!.Value))]);
    }

    /// <summary>Statt eines anderen eingesetzt zählt es für diese Liste als das andere.</summary>
    private static string Gilt(ExemplarEintrag h, string schluessel) => h.StattFuer == schluessel && h.Statt is { } statt ? statt : h.Komplettwerkzeug!;

    private static Magazinwerkzeug Steckend(ExemplarEintrag h, Halterzeile zeile, string schluessel, Dictionary<string, Standgroessenart?> arten)
    {
        var gilt = Gilt(h, schluessel);
        // 60 Minuten Rest sagen nichts über Meter; bei 0 ist die Einheit egal.
        var vergleichbar = !arten.TryGetValue(gilt, out var art) || art == zeile.Standgroessenart;
        return new(h.Platz!.Value, gilt, vergleichbar || h.Rest <= 0 ? h.Rest : null, !zeile.Brauchbar, h.Fest);
    }

    private static int? Platzvorschlag(IReadOnlyList<string> liste, HashSet<int> vergeben, HashSet<int> genannt, int? plaetze)
    {
        var platz = liste.Select(Halterregeln.Platz).OfType<int>().Where(p => !vergeben.Contains(p) && (plaetze is null || p <= plaetze)).Select(p => (int?)p).FirstOrDefault()
            ?? Enumerable.Range(1, plaetze ?? 0).Where(p => !vergeben.Contains(p)).OrderBy(p => genannt.Contains(p) ? 1 : 0).Select(p => (int?)p).FirstOrDefault();
        if (platz is { } p)
        {
            vergeben.Add(p);
        }
        return platz;
    }

    private static Ruestkopf Kopf(Ruestauftrag a) => new(new(a.Bezug.Modul, a.Bezug.Objektart, a.Bezug.Schluessel), a.Beleg, a.Auftrag, a.Arbeitsgang, a.Teil, a.Artikel, a.Index, a.Endtermin, a.Laeuft, a.Halt, a.Meldecode);

    // ---- Werkzeugliste ----

    /// <summary>Zuerst was am Arbeitsgang steht, dann Maschine und Programm, zuletzt Artikel und Arbeitsgang. Nur Freigegebenes.</summary>
    private async Task<(ListenversionEintrag? Version, WerkzeuglisteEintrag? Kopf, string? Hinweis)> ListeAsync(Ruestauftrag? a, string? arbeitsplatz, string? gewaehlt, CancellationToken ct)
    {
        var frei = db.Listenversionen.AsNoTracking().Include(v => v.Zeilen).Where(v => v.Status == Listenstatus.Freigegeben);
        var nummer = gewaehlt ?? Werkzeugregeln.Leer(a?.Werkzeugliste)?.ToUpperInvariant();
        if (nummer is not null)
        {
            var versionen = await frei.Where(v => v.Nummer == nummer).OrderByDescending(v => v.Versionsnummer).ToListAsync(ct);
            var version = (gewaehlt is null && a?.Werkzeuglistenversion is { } fest ? versionen.Find(v => v.Versionsnummer == fest) : null) ?? versionen.FirstOrDefault();
            if (version is not null)
            {
                var kopf = await db.Werkzeuglisten.AsNoTracking().SingleAsync(l => l.Id == version.WerkzeuglisteId, ct);
                return (version, kopf, kopf.Gesperrt ? $"{kopf.Nummer} ist gesperrt. Bitte die Arbeitsvorbereitung fragen."
                    : versionen[0].Versionsnummer > version.Versionsnummer ? $"Der Auftrag nennt Version {version.Versionsnummer} von {kopf.Nummer}; freigegeben ist inzwischen Version {versionen[0].Versionsnummer}." : null);
            }
            if (gewaehlt is not null)
            {
                return (null, null, null);
            }
        }
        if (a is null)
        {
            return (null, null, null);
        }
        var platz = arbeitsplatz ?? a.Arbeitsplatz;
        var programm = Werkzeugregeln.Leer(a.Programm) is { } p ? ListenEndpunkte.Programmschluessel(p) : null;
        var listen = db.Werkzeuglisten.AsNoTracking().Where(l => !l.Gesperrt && l.Arbeitsplatz == platz);
        List<WerkzeuglisteEintrag> passend = programm is null ? [] : await listen.Where(l => l.Programmschluessel == programm).ToListAsync(ct);
        if (passend.Count == 0 && a.Artikel is { } artikel)
        {
            var (index, gang) = (a.Index, a.Bezug.Schluessel.Split('/')[^1]);
            passend = await listen.Where(l => db.Listenversionen.Any(v => v.WerkzeuglisteId == l.Id && v.Status == Listenstatus.Freigegeben && v.Artikel == artikel && v.ArtikelIndex == index && v.Arbeitsgang == gang
                && !db.Listenversionen.Any(j => j.WerkzeuglisteId == l.Id && j.Status == Listenstatus.Freigegeben && j.Versionsnummer > v.Versionsnummer))).OrderBy(l => l.Nummer).Take(5).ToListAsync(ct);
        }
        if (passend.Count == 1 && await frei.Where(v => v.WerkzeuglisteId == passend[0].Id).OrderByDescending(v => v.Versionsnummer).FirstOrDefaultAsync(ct) is { } gefunden)
        {
            return (gefunden, passend[0], null);
        }
        return (null, null, passend.Count > 1 ? $"Zu diesem Arbeitsgang gibt es mehrere Werkzeuglisten: {string.Join(", ", passend.Select(l => l.Nummer))}. Bitte eine wählen." : "Zu diesem Arbeitsgang gibt es keine freigegebene Werkzeugliste. Bitte die Arbeitsvorbereitung fragen oder eine Liste wählen.");
    }

    private async Task<List<Bedarfszeile>> BedarfAsync(ListenversionEintrag version, int los, CancellationToken ct)
    {
        var ids = version.Zeilen.Select(z => z.KomplettwerkzeugId).ToList();
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        var typen = (await db.Komplettwerkzeuge.AsNoTracking().Include(t => t.Stueckliste).Where(t => ids.Contains(t.Id)).ToListAsync(ct)).ToDictionary(t => t.Id, t =>
        {
            var klasse = klassen.GetValueOrDefault(t.Klasse);
            return new Typ(t.Id, t.Nummer, t.Bezeichnung, t.Gesperrt, klasse?.Standgroessenart, t.Standgroesse ?? klasse?.Standgroesse, [.. t.Stueckliste.OrderBy(z => z.Reihenfolge).GroupBy(z => z.KomponenteId).Select(g => (g.Key, g.Sum(z => z.Menge)))]);
        });
        return [.. version.Zeilen.Where(z => z.KomplettwerkzeugId is not null).OrderBy(z => z.Zeile).GroupBy(z => z.KomplettwerkzeugId!.Value).Select(g =>
        {
            var typ = typen[g.Key];
            decimal? bedarf = g.Any(z => z.EingriffJeTeil is not null) ? g.Sum(z => z.EingriffJeTeil) * los : null;
            return new Bedarfszeile(typ, new(typ.Nummer, bedarf, typ.Standgroesse, g.Count()), [.. g.Select(z => z.Platz).OfType<string>()], Werkzeugregeln.Leer(string.Join("; ", g.Select(z => z.Bemerkung).OfType<string>().Distinct())), bedarf is not null && g.Any(z => z.EingriffJeTeil is null));
        })];
    }

    private async Task<List<string>> WartendeWerkzeugeAsync(string maschine, string eigener, CancellationToken ct)
    {
        List<string> werkzeuge = [];
        foreach (var a in (await WartendeAsync(maschine, ct)).Where(a => a.Bezug.Schluessel != eigener))
        {
            werkzeuge.AddRange((await ListeAsync(a, maschine, null, ct)).Version?.Zeilen.OrderBy(z => z.Zeile).Select(z => z.Komplettwerkzeug).OfType<string>() ?? []);
        }
        return werkzeuge;
    }

    private async Task<IReadOnlyList<Vorrichtungszeile>> VorrichtungenAsync(ListenversionEintrag version, CancellationToken ct)
    {
        var zeilen = version.Zeilen.Where(z => z.Betriebsmittel is not null).OrderBy(z => z.Zeile).ToList();
        var bekannt = zeilen.Count > 0 && dienste.GetService<IBetriebsmittelAuskunft>() is { } b ? await b.LesenAsync(zeilen.Select(z => z.Betriebsmittel!), ct) : null;
        return [.. zeilen.Select(z => new Vorrichtungszeile(z.Betriebsmittel!, bekannt?.GetValueOrDefault(z.Betriebsmittel!)?.Bezeichnung, z.Bemerkung))];
    }

    // ---- Nettobedarf für andere Module ----

    public async Task<RuestbedarfNettoInfo?> NettobedarfAsync(string arbeitsplatz, string werkzeugliste, int versionsnummer, int stueck, CancellationToken ct)
    {
        if (await db.Listenversionen.AsNoTracking().Include(v => v.Zeilen).FirstOrDefaultAsync(v => v.Nummer == werkzeugliste && v.Versionsnummer == versionsnummer, ct) is not { } version)
        {
            return null;
        }
        var liste = await RechnenAsync("", null, arbeitsplatz, null, version, stueck, await BedarfAsync(version, stueck, ct), [], ct);
        return new(liste.Fehlen, liste.Plaetze, liste.Frei, liste.Entladen, [.. liste.Zeilen.Select(z => new NettobedarfInfo(z.Komplettwerkzeug, z.Bezeichnung, z.Fehlen, z.Steckt.Count(h => h is { Brauchbar: true, Rest: not <= 0 }), z.Bedarf, z.Rest, z.Standgroessenart))]);
    }

    // ---- Rüsten fertig ----

    /// <summary>Beantwortet die Abweichungen dieser Rüstliste. Ein Vorschlag wird eine Aufgabe; die Liste ändert nur die Arbeitsvorbereitung.</summary>
    public async Task<IResult> BeantwortenAsync(Abweichungsantwort e, CancellationToken ct)
    {
        if (Werkzeugregeln.Leer(e.Schluessel) is not { } schluessel || Werkzeugregeln.Leer(e.Arbeitsplatz) is not { } maschine)
        {
            return Antworten.Ungueltig(Was, "schluessel", "Es fehlt, wofür gerüstet wurde.");
        }
        var offen = db.Exemplare.Where(h => h.Arbeitsplatz == maschine && h.StattFuer == schluessel && h.Statt != null && !h.StattGeklaert);
        var abweichungen = await offen.AsNoTracking().OrderBy(h => h.Platz).Select(h => new { h.Id, h.Statt, h.Komplettwerkzeug }).ToListAsync(ct);
        if (abweichungen.Count == 0)
        {
            return Results.NoContent();
        }
        if (e.Vorschlagen)
        {
            if (dienste.GetService<IAufgaben>() is not { } aufgaben)
            {
                return Antworten.InVerwendung(Was, "Aufgaben sind nicht eingerichtet. Bitte der Arbeitsvorbereitung direkt Bescheid geben.", "ohne Vorschlag");
            }
            if (Werkzeugregeln.Leer(e.Liste) is not { } liste || !await db.Werkzeuglisten.AnyAsync(l => l.Nummer == liste, ct))
            {
                return Antworten.Ungueltig(Was, "liste", "Die Werkzeugliste gibt es nicht.");
            }
            var beleg = schluessel == liste ? null : (await AuftragAsync(schluessel, maschine, ct))?.Beleg;
            var text = $"Beim Rüsten von {maschine}{(beleg is null ? "" : $" für {beleg}")} eingesetzt: {string.Join("; ", abweichungen.Select(a => $"{a.Komplettwerkzeug} statt {a.Statt}").Distinct())}. In die Liste übernehmen?";
            // Je Rüsten eine Aufgabe: dasselbe noch einmal gesendet legt keine zweite an.
            await aufgaben.AnlegenAsync(new(Vorschlagstyp.Kennung, liste, $"ruesten:{abweichungen.Max(a => a.Id):N}:{Kurz(schluessel)}", text.Length > 500 ? text[..499] + "…" : text), ct);
        }
        var ids = abweichungen.ConvertAll(a => a.Id);
        await offen.Where(h => ids.Contains(h.Id)).ExecuteUpdateAsync(s => s.SetProperty(h => h.StattGeklaert, true), ct);
        return Results.NoContent();

        static string Kurz(string s) => s.Length > 40 ? s[..40] : s;
    }
}

/// <summary>Rüstliste unter <c>/api/werkzeuge/ruestliste</c>. Sie zeigt Arbeitsgänge der Maschine (ohne Kunde und Preis), deshalb braucht auch das Lesen das Recht zum Rüsten.</summary>
internal static class RuestEndpunkte
{
    public static void MapRuesten(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/ruestliste");
        g.MapGet("", async (string? code, string? arbeitsplatz, string? liste, int? stueck, Ruestdienst ruesten, CancellationToken ct) =>
        {
            var (problem, ausgabe) = await ruesten.LesenAsync(code, arbeitsplatz, liste, stueck, ct);
            return problem ?? Results.Ok(ausgabe);
        }).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapGet("/vorrat", async (string arbeitsplatz, Ruestdienst ruesten, CancellationToken ct) => Results.Ok((await ruesten.WartendeAsync(arbeitsplatz, ct)).Select(a =>
            new Ruestvorrat(a.Bezug.Schluessel, a.Beleg, a.Auftrag, a.Arbeitsgang, a.Teil, a.Artikel, a.Index, a.Stueck, a.Endtermin, a.Programm, a.Laeuft, a.Halt is not null)))).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
        g.MapPost("/fertig", (Abweichungsantwort e, Ruestdienst ruesten, CancellationToken ct) => ruesten.BeantwortenAsync(e, ct)).Berechtigung(WerkzeugeBerechtigungen.RuestenBuchen);
    }
}
