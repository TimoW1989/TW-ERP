using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Domain;
using TwErp.Preise.Domain.Einlesen;

namespace TwErp.Preise.Persistenz;

/// <summary>Datei mit allen Entscheidungen; Vorschau und Einlesen werten sie gleich aus, dazwischen merkt sich der Server nichts.</summary>
/// <param name="Inhalt">Base64.</param>
/// <param name="Spalten">Bedeutung je Spalte; null = gemerkte Zuordnung, sonst Vorschlag aus den Überschriften.</param>
/// <param name="Punkt">Was ein Punkt in den Zahlen bedeutet; null = unentschieden, dann bleiben mehrdeutige Zahlen Fehler.</param>
/// <param name="FehlerAuslassen">Zeilen mit Fehlern weglassen; sonst verhindert eine das Einlesen.</param>
/// <param name="Nummer">Neue Version dieser Liste; dann stehen Kunde und Währung fest.</param>
internal sealed record Einleseauftrag(string? Dateiname = null, byte[]? Inhalt = null, IReadOnlyList<Preisspalte>? Spalten = null, Punktbedeutung? Punkt = null, bool FehlerAuslassen = false, string? Nummer = null,
    string? Bezeichnung = null, string? Kunde = null, string? Waehrung = null, DateOnly? GueltigAb = null, DateOnly? GueltigBis = null);

internal sealed record Einlesespalte(string Kopf, Preisspalte Feld, IReadOnlyList<string> Beispiele);

/// <param name="Dateizeilen">Zeilennummern in der Datei; mehrere bei einer Staffel.</param>
/// <param name="Basis">Leer, wenn die Einheit der Datei unbekannt ist.</param>
internal sealed record Einlesezeile(IReadOnlyList<int> Dateizeilen, string Text, string? Artikel, string Basis, decimal Preismenge, IReadOnlyList<Staffelstufe> Staffel, decimal? Mindestpreis, IReadOnlyList<string> Meldungen);

/// <param name="Gemerkt">Die Zuordnung stammt von einer früheren Datei mit denselben Überschriften.</param>
/// <param name="MitFehlern">Preise, die sich so nicht einlesen lassen.</param>
/// <param name="DateizeilenMitFehlern">Zeilen der Datei, aus denen diese Preise bestehen; so viele fallen beim Auslassen weg.</param>
/// <param name="Mehrdeutig">Zahlen, die zweierlei heißen können, mit beiden Lesarten; die ersten fünf.</param>
/// <param name="Fehler">Aus dieser Datei lässt sich so nichts einlesen.</param>
internal sealed record Einlesevorschau(IReadOnlyList<Einlesespalte> Spalten, bool Gemerkt, IReadOnlyList<Einlesezeile> Zeilen, int MitFehlern, int DateizeilenMitFehlern, int AnzahlMehrdeutig, IReadOnlyList<string> Mehrdeutig, IReadOnlyList<string> Hinweise, string? Fehler);

/// <param name="Ausgelassen">Zeilen der Datei.</param>
/// <param name="Hinweis">Die Liste ist da, das Original ließ sich aber nicht ablegen.</param>
internal sealed record Einleseergebnis(string Nummer, int Versionsnummer, int Zeilen, int Ausgelassen, string? Hinweis);

/// <summary>Preisliste aus einer CSV-Datei: entsteht als Entwurf, das Original hängt daran.</summary>
internal static class EinleseEndpunkte
{
    public static void MapEinlesen(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/listen/einlesen").Berechtigung(PreiseBerechtigungen.ListeAendern);
        g.MapPost("/vorschau", async (Einleseauftrag a, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct) => Results.Ok((await AuswertenAsync(a, db, dienste, ct)).Vorschau));
        // Die Ablage liest die Liste, während ihre eigene Transaktion offen ist.
        g.MapPost("", Einlesen).ZweiVerbindungen();
    }

    private sealed record Auswertung(Einlesevorschau Vorschau, IReadOnlyList<PreiszeileEingabe> Gut, string? Kopf);

    private static async Task<Auswertung> AuswertenAsync(Einleseauftrag a, PreiseDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var (zeilen, dateifehler) = Tabellenleser.Lies(a.Inhalt ?? []);
        if (dateifehler is not null || zeilen.Count < 2)
        {
            return new(new([], false, [], 0, 0, 0, [], [], dateifehler ?? "Die Datei braucht eine Zeile mit Überschriften und mindestens eine mit Preisen."), [], null);
        }
        var kopf = zeilen[0].Zellen;
        var kennung = Preisdatei.Kennung(kopf);
        IReadOnlyList<Preisspalte>? gemerkt = null;
        if (a.Spalten is null && await db.Einlesezuordnungen.AsNoTracking().Where(z => z.Kopf == kennung).Select(z => z.Spalten).FirstOrDefaultAsync(ct) is { } text)
        {
            gemerkt = [.. text.Split(',').Select(t => Enum.TryParse<Preisspalte>(t, out var s) ? s : Preisspalte.Ignorieren)];
        }
        var wahl = a.Spalten ?? gemerkt ?? Preisdatei.Vorschlag(kopf);
        IReadOnlyList<Preisspalte> spalten = [.. kopf.Select((_, i) => i < wahl.Count && Enum.IsDefined(wahl[i]) ? wahl[i] : Preisspalte.Ignorieren)];
        IReadOnlyList<Einlesespalte> anzeige = [.. kopf.Select((k, i) => new Einlesespalte(k, spalten[i], [.. zeilen.Skip(1).Select(z => i < z.Zellen.Count ? z.Zellen[i] : "").Where(t => t.Length > 0).Distinct().Take(3)]))];
        if (Preisdatei.Zuordnungsfehler(spalten) is { } zuordnung)
        {
            return new(new(anzeige, gemerkt is not null, [], 0, 0, 0, [], [], zuordnung), [], kennung);
        }
        var basis = (await EinstellungEndpunkte.LesenAsync(db, ct)).Basisvorgabe;
        var (preise, meldungen) = Preisdatei.Lies([.. zeilen.Skip(1)], spalten, a.Punkt, basis);
        if (preise.Count > Listenregeln.ZeilenMax)
        {
            return new(new(anzeige, gemerkt is not null, [], 0, 0, 0, [], [], $"Eine Liste hat höchstens {Preistext.Zahl(Listenregeln.ZeilenMax)} Zeilen, die Datei ergibt {Preistext.Zahl(preise.Count)}."), [], kennung);
        }
        IReadOnlyList<PreiszeileEingabe> eingabe = [.. preise.Select(p => new PreiszeileEingabe(null, p.Zeile.Artikel, p.Zeile.Index, p.Zeile.Gruppe?.Werkstoff, p.Zeile.Gruppe?.Sorte, p.Zeile.Gruppe?.Form, p.Zeile.Gruppe?.Farbe,
            p.Zeile.Gruppe?.Oberflaeche, p.Zeile.Gruppe?.DickeVon, p.Zeile.Gruppe?.DickeBis, p.Zeile.Basis, p.Zeile.Preismenge, p.Zeile.Staffel, p.Bemerkung, p.Zeile.Mindestpreis))];
        // Was schon an der Zelle steht, nicht noch einmal als Regel melden, auch nicht an den Zeilen, die sich damit vergleichen.
        var gemeldet = meldungen.Select(m => m.Zeile).ToHashSet();
        List<int> sauber = [.. Enumerable.Range(0, preise.Count).Where(i => !preise[i].Dateizeilen.Any(gemeldet.Contains))];
        var (_, regelfehler) = await ListenEndpunkte.PruefeAsync(new("Datei", "EUR", ListenEndpunkte.Heute(), null, null), sauber.ConvertAll(i => eingabe[i]), [], dienste, ct, sauber.ConvertAll(i => preise[i].Dateizeilen[0]));
        var ausgabe = new List<Einlesezeile>();
        var gut = new List<PreiszeileEingabe>();
        for (var i = 0; i < preise.Count; i++)
        {
            var p = preise[i];
            var texte = meldungen.Where(m => p.Dateizeilen.Contains(m.Zeile)).Select(m => p.Dateizeilen.Count > 1 && !m.NenntZeilen ? $"Zeile {m.Zeile}: {m.Text}" : m.Text).ToList();
            if (sauber.IndexOf(i) is >= 0 and var s)
            {
                texte.AddRange(regelfehler.Where(f => f.Key.StartsWith($"zeilen[{s}].", StringComparison.Ordinal)).Select(f => f.Value));
            }
            var satz = new PreiszeileEintrag();
            satz.Uebernehmen(p.Zeile, p.Bemerkung);
            ausgabe.Add(new(p.Dateizeilen, satz.Kurztext, p.Zeile.Artikel, p.Zeile.Basis, p.Zeile.Preismenge, p.Zeile.Staffel, p.Zeile.Mindestpreis, texte));
            if (texte.Count == 0)
            {
                gut.Add(eingabe[i]);
            }
        }
        var hinweise = new List<string>();
        if (!spalten.Contains(Preisspalte.Einheit))
        {
            hinweise.Add($"Die Datei nennt keine Einheit: Alle Preise gelten je {Preistext.Je(1m, basis)} (Vorgabe aus OVK1).");
        }
        if (spalten.Contains(Preisspalte.Werkstoff) && !spalten.Contains(Preisspalte.Form))
        {
            hinweise.Add("Die Datei nennt keine Form: Zeilen mit Werkstoff gelten als Platte.");
        }
        var mehrdeutig = meldungen.Where(m => m.Mehrdeutig).ToList();
        return new(new(anzeige, gemerkt is not null, ausgabe, ausgabe.Count(z => z.Meldungen.Count > 0), ausgabe.Where(z => z.Meldungen.Count > 0).Sum(z => z.Dateizeilen.Count), mehrdeutig.Count, [.. mehrdeutig.Take(5).Select(m => $"Zeile {m.Zeile}, {Preisdatei.Name(m.Spalte)}: {m.Text}")], hinweise, null), gut, kennung);
    }

    private static async Task<IResult> Einlesen(Einleseauftrag a, PreiseDbContext db, INummernkreise nummern, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var w = await AuswertenAsync(a, db, dienste, ct);
        if (w.Vorschau.Fehler is { } fehler)
        {
            return Antworten.Ungueltig(ListenEndpunkte.Was, "datei", fehler);
        }
        if (w.Vorschau.MitFehlern > 0 && !a.FehlerAuslassen)
        {
            return Antworten.Ungueltig(ListenEndpunkte.Was, "datei", $"{(w.Vorschau.DateizeilenMitFehlern == 1 ? "Eine Zeile der Datei hat" : $"{w.Vorschau.DateizeilenMitFehlern} Zeilen der Datei haben")} Fehler. In der Datei berichtigen oder auslassen.");
        }
        if (w.Gut.Count == 0)
        {
            return Antworten.Ungueltig(ListenEndpunkte.Was, "datei", "Keine Zeile lässt sich einlesen.");
        }
        var eingabe = new PreislisteEingabe(a.Bezeichnung, a.Kunde, a.Waehrung, a.GueltigAb, a.GueltigBis, null, w.Gut);
        var (liste, problem) = Listenregeln.Leer(a.Nummer) is { } nummer ? await ListenEndpunkte.VersionAusZeilenAsync(nummer, eingabe, db, benutzer, dienste, ct)
            : await ListenEndpunkte.NeueListeAsync(eingabe, db, nummern, benutzer, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }
        var spalten = string.Join(',', w.Vorschau.Spalten.Select(s => s.Feld));
        await MerkenAsync(db, w.Kopf!, spalten, ct);
        return Results.Created($"/api/preise/listen/{liste!.Id}", new Einleseergebnis(liste.Nummer, liste.Versionsnummer, w.Gut.Count, w.Vorschau.DateizeilenMitFehlern, await OriginalAsync(liste.Nummer, a, dienste, ct)));
    }

    /// <summary>Bequemlichkeit für das nächste Mal: Misslingt es, weil jemand gleichzeitig dieselbe Kopfzeile einliest, ist nichts verloren.</summary>
    private static async Task MerkenAsync(PreiseDbContext db, string kopf, string spalten, CancellationToken ct)
    {
        var jetzt = DateTimeOffset.UtcNow;
        if (await db.Einlesezuordnungen.Where(z => z.Kopf == kopf).ExecuteUpdateAsync(s => s.SetProperty(z => z.Spalten, spalten).SetProperty(z => z.GeaendertAm, jetzt), ct) > 0)
        {
            return;
        }
        var neu = new EinlesezuordnungEintrag { Id = Guid.CreateVersion7(), Kopf = kopf, Spalten = spalten, GeaendertAm = jetzt };
        db.Einlesezuordnungen.Add(neu);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            db.Entry(neu).State = EntityState.Detached;
        }
    }

    private static async Task<string?> OriginalAsync(string nummer, Einleseauftrag a, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IDokumentablage>() is not { } ablage)
        {
            return null;
        }
        var name = Listenregeln.Leer(a.Dateiname) is { } n && Path.GetExtension(n).ToLowerInvariant() is ".csv" or ".txt" ? a.Dateiname!.Trim() : $"Preisliste {nummer}.csv";
        using var inhalt = new MemoryStream(a.Inhalt!, writable: false);
        var ergebnis = await ablage.AblegenAsync(new(new Objektbezug(PreiseModule.Kennung, PreislisteDokumente.Art, nummer), name, Dokumentart.Sonstiges), inhalt, ct);
        return ergebnis.Dokument is null ? $"Die Datei {name} ließ sich nicht als Dokument ablegen: {ergebnis.Meldung ?? "Recht fehlt."}" : null;
    }
}
