using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>
/// Mehrere Komponenten auf einmal aus eingefügten Zeilen oder der Tabelle eines Händlers. Das Übernehmen liest dieselbe Eingabe noch einmal und legt alles in einem Zug an;
/// was es schon gibt, bleibt unangetastet. Zweimal gedrückt legt es deshalb nichts doppelt an.
/// </summary>
internal static class Einlesen
{
    /// <summary>So viele unbeantwortete Fragen stehen höchstens da; mit jeder Antwort rückt die nächste nach.</summary>
    private const int FragenMax = 12;

    private sealed record Zeile(Vorschauzeile Anzeige, Komponenteneingabe Eingabe, Partnerangabe Lieferant);

    public static async Task<IResult> Vorschau(Einleseeingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, CancellationToken ct)
    {
        var klassen = await dienst.KlassenAsync(ct);
        var tabelle = Tabelleneinlesen.Lesen(e.Text, klassen, e.Spalten, e.MitKopf);
        var zeilen = await PruefenAsync(tabelle, e, klassen, db, ct);
        List<Einlesefeld> felder = [new(Einlesefelder.Ignorieren, "nicht übernehmen"), .. Einlesefelder.Alle.Select(f => new Einlesefeld(f.Feld, f.Text)),
            .. klassen.SelectMany(k => k.Merkmale).DistinctBy(m => m.Kuerzel).OrderBy(m => m.Kuerzel, StringComparer.Ordinal).Select(m => new Einlesefeld(Einlesefelder.Merkmal + m.Kuerzel, $"{m.Kuerzel} {m.Bezeichnung}"))];
        return Results.Ok(new Einlesevorschau(tabelle.Trennung, tabelle.MitKopf, tabelle.Spalten, felder, tabelle.Hinweise, Fragen(tabelle, e, klassen), [.. zeilen.Select(z => z.Anzeige)]));
    }

    public static async Task<IResult> Uebernehmen(Einleseeingabe e, WerkzeugeDbContext db, Werkzeugdienst dienst, INummernkreise nummern, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var klassen = await dienst.KlassenAsync(ct);
        var tabelle = Tabelleneinlesen.Lesen(e.Text, klassen, e.Spalten, e.MitKopf);
        var zeilen = await PruefenAsync(tabelle, e, klassen, db, ct);
        var fehlerhaft = zeilen.Count(z => z.Anzeige is { Vorhanden: null, Fehler.Count: > 0 });
        if (fehlerhaft > 0 && !e.FehlerAuslassen)
        {
            return Antworten.Ungueltig("Tabelle", "text", fehlerhaft == 1 ? "Eine Zeile hat einen Fehler. Bitte berichtigen oder auslassen." : $"{fehlerhaft} Zeilen haben Fehler. Bitte berichtigen oder auslassen.");
        }
        var neu = zeilen.Where(z => z.Anzeige is { Vorhanden: null, Fehler.Count: 0 }).ToList();
        if (neu.Exists(z => z.Eingabe.Bestand > 0) && !await rechte.HatAsync(WerkzeugeBerechtigungen.BestandBuchen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, WerkzeugeBerechtigungen.BestandBuchen);
        }
        var preis = await rechte.HatAsync(WerkzeugeFeldrechte.PreisSehen, ct);
        // Der Nummernkreis zieht auf eigener Verbindung: vor der Transaktion.
        List<string> frei = [];
        foreach (var _ in neu)
        {
            frei.Add(await KomponentenEndpunkte.NummerAsync(db, nummern, ct));
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zwei gleichzeitige Übernahmen derselben Tabelle laufen nacheinander; die zweite findet alles vor.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"werkzeuge.einlesen:" + db.Schema + db.MandantNummer}, 0))", ct);
        var vorhanden = await VorhandeneAsync(db, neu.Select(z => z.Eingabe), ct);
        List<string> angelegt = [];
        foreach (var (z, i) in neu.Select((z, i) => (z, i)))
        {
            if (vorhanden.ContainsKey(Kennung(z.Eingabe)))
            {
                continue;
            }
            var k = KomponentenEndpunkte.Neu(dienst, frei[i]);
            KomponentenEndpunkte.Uebernehmen(k, z.Eingabe, z.Lieferant, preis, klassen);
            db.Komponenten.Add(k);
            if (z.Eingabe is { Bestand: > 0 and var menge, LagerortId: { } ort })
            {
                dienst.Anfangsbestand(k, ort, menge);
            }
            dienst.MeldebestandMelden(k, 0);
            angelegt.Add(k.Nummer);
        }
        try
        {
            if (await Antworten.SichernAsync(db, "Tabelle", ct) is { } problem)
            {
                return problem;
            }
        }
        catch (DbUpdateException ex) when (KomponentenEndpunkte.Bestellnummerdoppelt(ex))
        {
            // Beim nächsten Mal steht die Zeile als „gibt es schon“ in der Vorschau.
            return Antworten.Ungueltig("Tabelle", "text", "Jemand hat gerade ein Werkzeug aus dieser Tabelle angelegt. Es ist noch nichts übernommen, bitte noch einmal anlegen.");
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(new Einleseergebnis(angelegt, zeilen.Count(z => z.Anzeige.Vorhanden is not null) + neu.Count - angelegt.Count, fehlerhaft));
    }

    private static List<Klassenfrage> Fragen(Einlesetabelle tabelle, Einleseeingabe e, IReadOnlyList<Werkzeugklasse> klassen)
    {
        List<Klassenfrage> fragen = [];
        var ohneAntwort = 0;
        foreach (var text in tabelle.Zeilen.Select(z => z.Werte.GetValueOrDefault(Einlesefelder.Klasse)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (Klassenworte.Finden(text, klassen) is { Klasse: null } t && (Antwort(text, e, klassen) is not null || ohneAntwort++ < FragenMax))
            {
                fragen.Add(new(text, [.. t.Vorschlaege.Select(k => k.Schluessel)]));
            }
        }
        return fragen;
    }

    private static Werkzeugklasse? Antwort(string text, Einleseeingabe e, IReadOnlyList<Werkzeugklasse> klassen) =>
        e.Klassen?.FirstOrDefault(a => string.Equals(a.Key, text, StringComparison.OrdinalIgnoreCase)).Value is { } schluessel ? klassen.FirstOrDefault(k => k.Schluessel == schluessel && !k.Gesperrt) : null;

    private static async Task<List<Zeile>> PruefenAsync(Einlesetabelle tabelle, Einleseeingabe e, IReadOnlyList<Werkzeugklasse> klassen, WerkzeugeDbContext db, CancellationToken ct)
    {
        var orte = (await db.Lagerorte.AsNoTracking().Where(l => !l.Gesperrt).Select(l => new { l.Id, l.Pfad }).ToListAsync(ct)).Select(l => (l.Id, l.Pfad)).ToList();
        var lieferanten = new Dictionary<string, Partnerangabe>(StringComparer.OrdinalIgnoreCase);
        List<Zeile> zeilen = [];
        foreach (var z in tabelle.Zeilen)
        {
            var (eingabe, fehler, ort) = Lesen(z, e, klassen, orte);
            var (klasse, falsch) = (klassen.FirstOrDefault(k => k.Schluessel == eingabe.Klasse), Stammpruefung.Pruefen(eingabe, null, klassen));
            fehler.AddRange(falsch.Where(f => f.Key is not ("klasse" or "lagerort")).Select(f =>
            {
                var feld = f.Key.Replace("merkmale.", Einlesefelder.Merkmal, StringComparison.Ordinal);
                return $"{Einlesefelder.Name(feld, klasse)}: {(z.Werte.GetValueOrDefault(feld) is { } getippt ? $"„{Tabelleneinlesen.Kurz(getippt)}“ geht nicht. " : "")}{f.Value}";
            }));
            var lieferant = new Partnerangabe(null, null);
            if (Werkzeugregeln.Leer(eingabe.Lieferant) is { } name && !lieferanten.TryGetValue(name, out lieferant!))
            {
                // Der Name aus der Tabelle bekommt seine Partnernummer, wenn genau ein Lieferant so heißt.
                lieferant = db.Partnerverzeichnis is { } v && await v.MitNamenAsync(name, Partnerbezugsart.Lieferant, ct) is { } p ? new(p.Name, p.Nummer) : new(name, null);
                lieferanten[name] = lieferant;
            }
            zeilen.Add(new(new(z.Nummer, eingabe.Bezeichnung, klasse?.Bezeichnung,
                Werkzeugregeln.Leer(Werkzeugregeln.Kurztext((eingabe.Merkmale ?? []).Select(m => (m.Kuerzel, m.Zahl, m.Text)), klasse?.Merkmale ?? [])),
                eingabe.Hersteller, eingabe.Bestellnummer, lieferant.Text, eingabe.PreisEuro, falsch.ContainsKey(Einlesefelder.Bestand) ? null : eingabe.Bestand, ort, null, fehler), eingabe, lieferant));
        }
        var vorhanden = await VorhandeneAsync(db, zeilen.Select(z => z.Eingabe), ct);
        var gesehen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < zeilen.Count; i++)
        {
            var (z, kennung) = (zeilen[i], Kennung(zeilen[i].Eingabe));
            if (vorhanden.TryGetValue(kennung, out var nummer))
            {
                zeilen[i] = z with { Anzeige = z.Anzeige with { Vorhanden = nummer } };
            }
            else if (!gesehen.TryAdd(kennung, z.Anzeige.Zeile))
            {
                zeilen[i] = z with { Anzeige = z.Anzeige with { Fehler = [.. z.Anzeige.Fehler, $"Steht schon in Zeile {gesehen[kennung]}."] } };
            }
        }
        return zeilen;
    }

    private static (Komponenteneingabe Eingabe, List<string> Fehler, string? Ort) Lesen(Einlesezeile z, Einleseeingabe e, IReadOnlyList<Werkzeugklasse> klassen, List<(Guid Id, string Pfad)> orte)
    {
        List<string> fehler = [];
        string? Text(string feld) => z.Werte.GetValueOrDefault(feld);
        decimal? Zahl(string feld, bool ganz, Werkzeugklasse? klasse = null)
        {
            if (Text(feld) is not { } t)
            {
                return null;
            }
            var zahl = Tabelleneinlesen.Zahl(t, ganz, out var unklar);
            if (zahl is null)
            {
                var name = Einlesefelder.Name(feld, klasse);
                fehler.Add(unklar ? $"{name}: „{t}“ ist nicht eindeutig. Bitte mit Komma schreiben." : $"{name}: „{t}“ ist keine {(ganz ? "ganze " : "")}Zahl.");
            }
            return zahl;
        }
        // Außerhalb des Bereichs meldet die Prüfung des Feldes.
        int? Ganz(string feld) => Zahl(feld, true) is { } d ? (int)Math.Clamp(d, -1, int.MaxValue) : null;

        Werkzeugklasse? klasse;
        if (Text(Einlesefelder.Klasse) is { } k)
        {
            var treffer = Klassenworte.Finden(k, klassen);
            klasse = treffer.Klasse ?? Antwort(k, e, klassen);
            if (klasse is null)
            {
                fehler.Add($"Klasse: „{Tabelleneinlesen.Kurz(k)}“ {(treffer.Vorschlaege.Count == 0 ? "ist nicht bekannt" : $"kann {string.Join(" oder ", treffer.Vorschlaege.Select(v => v.Bezeichnung))} sein")}. Bitte oben wählen.");
            }
        }
        else if ((klasse = klassen.FirstOrDefault(x => x.Schluessel == e.Klasse)) is null)
        {
            fehler.Add("Bitte eine Klasse wählen.");
        }
        List<Merkmalwert> merkmale = [];
        foreach (var (feld, wert) in z.Werte.Where(w => w.Key.StartsWith(Einlesefelder.Merkmal, StringComparison.Ordinal)))
        {
            // Eine Tabelle mit mehreren Klassen hat Spalten, die nur für einen Teil der Zeilen gelten.
            if (klasse?.Merkmale.FirstOrDefault(m => Einlesefelder.Merkmal + m.Kuerzel == feld) is { } merkmal)
            {
                merkmale.Add(merkmal.IstText ? new(merkmal.Kuerzel, null, wert) : new(merkmal.Kuerzel, Zahl(feld, false, klasse), null));
            }
        }
        var (ortText, bestand) = (Text(Einlesefelder.Lagerort), Ganz(Einlesefelder.Bestand));
        var (ort, ortFehler) = Ort(ortText, orte);
        if (ortFehler is not null)
        {
            fehler.Add(ortFehler);
        }
        else if (bestand > 0 && ort is null)
        {
            fehler.Add("Zum Bestand fehlt der Lagerort.");
        }
        // Preise vom Händler haben manchmal vier Stellen; gerundet stimmt der Bestellwert auf den Cent genug.
        var preis = Zahl(Einlesefelder.Preis, false) is { } p ? decimal.Round(p, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        return (new(0, Text(Einlesefelder.Bezeichnung), klasse?.Schluessel ?? "", [.. merkmale.Where(m => m.Zahl is not null || m.Text is not null)], Text(Einlesefelder.Schneidstoff), Ganz(Einlesefelder.Schneiden), Text(Einlesefelder.Hersteller),
            Text(Einlesefelder.Bestellnummer), Text(Einlesefelder.Lieferant), null, preis, Ganz(Einlesefelder.Packung), null, null, null, Ganz(Einlesefelder.Meldebestand), Ganz(Einlesefelder.Hoechstbestand),
            Ganz(Einlesefelder.Bestellmenge), null, Text(Einlesefelder.Bemerkung), false, bestand, ort?.Id), fehler, ort?.Pfad ?? ortText);
    }

    /// <summary>Ganzer Weg oder sein eindeutiges Ende: „Fach 5“ genügt, wenn es nur eines gibt.</summary>
    private static ((Guid Id, string Pfad)? Ort, string? Fehler) Ort(string? text, List<(Guid Id, string Pfad)> orte)
    {
        if (text is null)
        {
            return (null, null);
        }
        var gesucht = Vergleich(text);
        var genau = orte.Where(o => Vergleich(o.Pfad) == gesucht).ToList();
        var treffer = genau.Count > 0 ? genau : orte.Where(o => ("/" + Vergleich(o.Pfad)).EndsWith("/" + gesucht, StringComparison.Ordinal)).ToList();
        return treffer.Count switch
        {
            1 => (treffer[0], null),
            0 => (null, $"Den Lagerort „{text}“ gibt es nicht."),
            _ => (null, $"Den Lagerort „{text}“ gibt es mehrfach. Bitte mit dem Schrank davor schreiben, z. B. „{treffer[0].Pfad}“."),
        };

        static string Vergleich(string t) => string.Join('/', t.Split('/').Select(x => string.Join(' ', x.Split(' ', StringSplitOptions.RemoveEmptyEntries)))).ToLowerInvariant();
    }

    /// <summary>Dasselbe Teil: gleicher Hersteller und gleiche Bestellnummer, ohne Bestellnummer gleiche Klasse und Bezeichnung.</summary>
    private static string Kennung(Komponenteneingabe e) => Kennung(e.Hersteller, e.Bestellnummer, e.Klasse, e.Bezeichnung);

    private static string Kennung(string? hersteller, string? bestellnummer, string? klasse, string? bezeichnung) => (Werkzeugregeln.Leer(bestellnummer) is { } b ? $"b\n{Werkzeugregeln.Leer(hersteller)}\n{b}" : $"k\n{klasse}\n{Werkzeugregeln.Leer(hersteller)}\n{Werkzeugregeln.Leer(bezeichnung)}").ToLowerInvariant();

    private static async Task<Dictionary<string, string>> VorhandeneAsync(WerkzeugeDbContext db, IEnumerable<Komponenteneingabe> zeilen, CancellationToken ct)
    {
        var alle = zeilen.ToList();
        var nummern = alle.Select(z => Werkzeugregeln.Leer(z.Bestellnummer)?.ToLowerInvariant()).OfType<string>().Distinct().ToList();
        var namen = alle.Where(z => Werkzeugregeln.Leer(z.Bestellnummer) is null).Select(z => Werkzeugregeln.Leer(z.Bezeichnung)?.ToLowerInvariant()).OfType<string>().Distinct().ToList();
        // Vergleich klein geschrieben wie die Kennung.
#pragma warning disable CA1304, CA1311, CA1862 // Übersetzt sich in lower() der Datenbank.
        var da = await db.Komponenten.AsNoTracking().Where(k => k.Bestellnummer != null ? nummern.Contains(k.Bestellnummer.ToLower()) : namen.Contains(k.Bezeichnung.ToLower()))
            .Select(k => new { k.Nummer, k.Hersteller, k.Bestellnummer, k.Klasse, k.Bezeichnung }).ToListAsync(ct);
#pragma warning restore CA1304, CA1311, CA1862
        return da.GroupBy(k => Kennung(k.Hersteller, k.Bestellnummer, k.Klasse, k.Bezeichnung), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Min(k => k.Nummer)!, StringComparer.Ordinal);
    }
}
