using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz.Anfragen;

/// <summary>Geprüfte Zeile der Vorschau.</summary>
/// <param name="Erste">Bei <see cref="Zeilenbefund.Doppelt"/>: Stelle (ab 0) der Zeile, die zählt.</param>
/// <param name="Index">So wird er gespeichert („offen“, wenn er fehlt).</param>
/// <param name="Artikel">Schon vorhandener Artikel des Kunden zu dieser Zeichnung.</param>
/// <param name="Bekannt">Seine letzte Kalkulation.</param>
public sealed record Zeilenpruefung(
    Zeilenbefund Befund, int? Erste, IReadOnlyDictionary<string, string> Fehler, IReadOnlyList<string> Hinweise, string Index, bool IndexOffen, string Bezeichnung, string Verfahren, bool VerfahrenVorgeschlagen,
    string? Artikel, BekannteKalkulation? Bekannt);

/// <summary>Vorschau einer Liste; übernommen wird nur ohne Fehler.</summary>
public sealed record Listenpruefung(int Neu, int Nachgereicht, int Uebersprungen, int Fehler, IReadOnlyList<Zeilenpruefung> Zeilen);

/// <summary>Was die Übernahme an vorhandenen Artikeln anders fand; geändert ist dort nichts.</summary>
public sealed record Uebernahmehinweis(int Position, string Text);

public sealed record Uebernahme(Anfragemappe Anfrage, int Angelegt, int Nachgereicht, int Uebersprungen, IReadOnlyList<Uebernahmehinweis> Hinweise);

/// <summary>
/// Teileliste prüfen und übernehmen. Ganz oder gar nicht: Erst sind alle Zeilen geprüft, dann entstehen alle Vorartikel in einer Transaktion des Moduls Material,
/// dann alle Positionen in einer eigenen. Bricht es dazwischen ab, bleiben höchstens Vorartikel ohne Position; dieselbe Liste noch einmal zu übernehmen
/// findet sie wieder und macht fertig.
/// </summary>
internal sealed class Listenuebernahme(KalkulationDbContext db, IServiceProvider dienste)
{
    private sealed record Plan(IReadOnlyList<Zeilenpruefung> Zeilen, IReadOnlyList<Positionsangabe> Angaben, IReadOnlyList<ArtikelInfo?> Artikel)
    {
        public Listenpruefung Pruefung() => new(N(Zeilenbefund.Neu), N(Zeilenbefund.IndexNachgereicht), N(Zeilenbefund.SchonInAnfrage) + N(Zeilenbefund.Doppelt), N(Zeilenbefund.Fehler), Zeilen);

        private int N(Zeilenbefund b) => Zeilen.Count(z => z.Befund == b);
    }

    /// <summary>403 oder 409, wenn der Aufrufer keine Vorartikel anlegen darf bzw. das Modul Material fehlt.</summary>
    public async Task<IResult?> HindernisAsync(CancellationToken ct) =>
        dienste.GetService<IVorartikel>() is null ? AnfrageAntworten.Gesperrt("Anfragen brauchen das Modul Material: Jede Position ist ein Artikel.")
        : await dienste.GetRequiredService<IBerechtigungen>().HatAsync(IVorartikel.Recht, ct) ? null
        : Endpunktschutz.KeineBerechtigung(dienste, IVorartikel.Recht);

    public async Task<Listenpruefung> PruefenAsync(Guid? anfrage, string kunde, IReadOnlyList<Positionszeile> zeilen, CancellationToken ct) =>
        (await PlanenAsync(await VorhandeneAsync(anfrage, ct), kunde, zeilen, ct)).Pruefung();

    private Task<List<AnfragepositionEintrag>> VorhandeneAsync(Guid? anfrage, CancellationToken ct) =>
        anfrage is { } id ? db.Anfragepositionen.Where(p => p.AnfrageId == id).ToListAsync(ct) : Task.FromResult(new List<AnfragepositionEintrag>());

    private async Task<Plan> PlanenAsync(List<AnfragepositionEintrag> vorhanden, string kunde, IReadOnlyList<Positionszeile> zeilen, CancellationToken ct)
    {
        var heute = Materialstamm.Heute();
        var gelesen = zeilen.Select(z => Positionsleser.Lesen(z, heute)).ToList();
        var treffer = await dienste.GetRequiredService<IVorartikel>().BekannteAsync(kunde, [.. gelesen.Select(g => g.Angabe.Zeichnungsnummer)], ct);
        var bekannt = await Kalkulationsbezug.LetzteAsync(db, [.. treffer.Select(t => t.Artikel?.Nummer).OfType<string>().Distinct()], ct);

        var fehler = gelesen.Zip(treffer, (g, t) =>
        {
            var f = new Dictionary<string, string>(g.Fehler);
            if (g.Angabe.Bezeichnung.Length == 0 && t.Artikel is null)
            {
                f["bezeichnung"] = "Die Bezeichnung fehlt.";
            }
            if (t.Artikel?.Indizes?.FirstOrDefault(i => string.Equals(i.Index, g.Angabe.Index, StringComparison.OrdinalIgnoreCase)) is { Status: "Gesperrt" } gesperrt)
            {
                f["index"] = $"Index {gesperrt.Index} ist am Artikel {t.Artikel.Nummer} gesperrt.";
            }
            return f;
        }).ToList();
        // Bekannte Teile zählen über den Artikel, neue über die Vergleichsform der Zeichnung.
        var plan = Uebernahmeplan.Planen(vorhanden.Select(p => Positionsschluessel.Aus(p.Artikel, p.Zeichnungsindex)),
            gelesen.Select((g, i) => fehler[i].Count > 0 ? (Positionsschluessel?)null : Positionsschluessel.Aus(treffer[i].Artikel?.Nummer ?? "~" + treffer[i].Schluessel, g.Angabe.Index)));

        return new([.. gelesen.Select((g, i) =>
        {
            var a = treffer[i].Artikel;
            List<string> hinweise = [.. g.Hinweise];
            if (a?.Gesperrt == true)
            {
                hinweise.Add($"Artikel {a.Nummer} ist gesperrt; kalkulieren geht erst nach dem Entsperren.");
            }
            if (a?.Status == "Archiviert")
            {
                hinweise.Add($"Artikel {a.Nummer} kommt aus dem Archiv zurück.");
            }
            return new Zeilenpruefung(plan[i].Befund, plan[i].Erste, fehler[i], hinweise, g.Angabe.Index, Zeichnungsindex.IstOffen(g.Angabe.Index), Bezeichnung(g.Angabe, a), Verfahren(g.Angabe, a),
                g.Angabe.VerfahrenVorgeschlagen && a?.Vorlage is null, a?.Nummer, a is null ? null : bekannt.GetValueOrDefault(a.Nummer));
        })], [.. gelesen.Select(g => g.Angabe)], [.. treffer.Select(t => t.Artikel)]);
    }

    private static string Bezeichnung(Positionsangabe a, ArtikelInfo? artikel) => a.Bezeichnung.Length > 0 ? a.Bezeichnung : artikel?.Bezeichnung ?? "";

    /// <summary>Ein bloßer Vorschlag tritt hinter das Verfahren zurück, das am Artikel schon steht.</summary>
    private static string Verfahren(Positionsangabe a, ArtikelInfo? artikel) =>
        a.VerfahrenVorgeschlagen && artikel?.Vorlage is { } v && Verfahrensvorschlag.Alle.Contains(v) ? v : a.Verfahren;

    /// <summary>
    /// Übernimmt die Zeilen. <paramref name="kopf"/> ist neu (noch nicht gespeichert) oder vorhanden; ein neuer entsteht zusammen mit den Positionen.
    /// </summary>
    public async Task<(int Angelegt, int Nachgereicht, int Uebersprungen, IReadOnlyList<Uebernahmehinweis> Hinweise, IResult? Problem)> AusfuehrenAsync(
        AnfrageEintrag kopf, bool neu, IReadOnlyList<Positionszeile> zeilen, CancellationToken ct)
    {
        var wer = (await Kalkulationsbezug.IchAsync(dienste, ct)).Name;
        for (var versuch = 1; ; versuch++)
        {
            var vorhanden = neu ? [] : await VorhandeneAsync(kopf.Id, ct);
            var plan = await PlanenAsync(vorhanden, kopf.Kunde, zeilen, ct);
            if (Fehler(plan.Zeilen.Select(z => z.Fehler)) is { } ungueltig)
            {
                return (0, 0, 0, [], ungueltig);
            }
            var nehmen = plan.Zeilen.Select((z, i) => (z, i)).Where(x => x.z.Befund is Zeilenbefund.Neu or Zeilenbefund.IndexNachgereicht).Select(x => x.i).ToList();
            var anzahlNeu = plan.Zeilen.Count(z => z.Befund == Zeilenbefund.Neu);
            if (vorhanden.Count + anzahlNeu > Positionsregeln.PositionenMax)
            {
                return (0, 0, 0, [], AnfrageAntworten.Ungueltig("zeilen", $"Eine Anfrage hat höchstens {Positionsregeln.PositionenMax} Positionen; die übrigen als zweite Anfrage erfassen."));
            }
            var ergebnisse = nehmen.Count == 0 ? [] : await dienste.GetRequiredService<IVorartikel>().AlleAnlegenOderFindenAsync([.. nehmen.Select(i => Auftrag(kopf.Kunde, plan, i))], ct);
            if (ergebnisse.Any(e => e.Befund == Vorartikelbefund.Abgelehnt))
            {
                var je = plan.Zeilen.Select(_ => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>()).ToList();
                foreach (var (i, e) in nehmen.Zip(ergebnisse))
                {
                    je[i] = e.Fehler.ToDictionary(f => f.Key switch { "vorlage" => "verfahren", "gewichtKg" => "gewicht", var k => k }, f => f.Value);
                }
                return (0, 0, 0, [], Fehler(je) ?? AnfrageAntworten.Ungueltig("zeilen", "Die Teile lassen sich nicht anlegen."));
            }

            var hinweise = new List<Uebernahmehinweis>();
            var jetzt = DateTimeOffset.UtcNow;
            if (neu)
            {
                db.Anfragen.Add(kopf);
            }
            var position = vorhanden.Count == 0 ? 0 : vorhanden.Max(p => p.Position);
            foreach (var (i, e) in nehmen.Zip(ergebnisse))
            {
                AnfragepositionEintrag p;
                if (plan.Zeilen[i].Befund == Zeilenbefund.IndexNachgereicht)
                {
                    await Kalkulationsbezug.IndexEintragenAsync(db, e.Artikel!, e.Index!, wer, ct);
                    p = vorhanden.First(x => x.Artikel == e.Artikel && x.Zeichnungsindex == e.Index);
                }
                else
                {
                    p = Position(kopf, ++position, plan.Angaben[i], plan.Zeilen[i], e, jetzt, wer);
                    db.Anfragepositionen.Add(p);
                }
                hinweise.AddRange(Hinweise(p.Position, e));
            }
            try
            {
                await db.SaveChangesAsync(ct);
                return (anzahlNeu, nehmen.Count - anzahlNeu, plan.Zeilen.Count - nehmen.Count, hinweise, null);
            }
            catch (DbUpdateException ex) when (!neu && versuch < 5 && (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }))
            {
                // Dieselbe Liste gleichzeitig ein zweites Mal übernommen oder ein Kollege war schneller: mit dem neuen Bestand von vorn, dann steht das meiste schon da.
                db.ChangeTracker.Clear();
            }
        }
    }

    private static Vorartikelauftrag Auftrag(string kunde, Plan plan, int i)
    {
        var a = plan.Angaben[i];
        return new(kunde, a.Zeichnungsnummer, a.Index, plan.Zeilen[i].Bezeichnung, plan.Zeilen[i].Verfahren, a.Werkstoff, a.KundenSachnummer) { Oberflaeche = a.Oberflaeche, GewichtKg = a.GewichtKg };
    }

    private static AnfragepositionEintrag Position(AnfrageEintrag kopf, int nummer, Positionsangabe a, Zeilenpruefung z, Vorartikelergebnis e, DateTimeOffset jetzt, string? wer)
    {
        var offen = Positionsregeln.BrauchtRueckfrage(e.Index!);
        return new()
        {
            Id = Guid.CreateVersion7(),
            AnfrageId = kopf.Id,
            Anfrage = kopf.Nummer,
            Position = nummer,
            Kennung = $"{AnfrageAntworten.Nr(kopf.Nummer)}/{AnfrageAntworten.Nr(nummer)}",
            Artikel = e.Artikel!,
            Zeichnungsnummer = a.Zeichnungsnummer,
            Zeichnungsindex = e.Index!,
            Bezeichnung = z.Bezeichnung,
            Werkstoff = a.Werkstoff,
            Oberflaeche = a.Oberflaeche,
            GewichtKg = a.GewichtKg,
            Verfahren = z.Verfahren,
            KundenSachnummer = a.KundenSachnummer,
            Bemerkung = a.Bemerkung,
            Staffelmengen = a.Staffelmengen is null ? null : AnfrageEintrag.MengenText(a.Staffelmengen),
            Hauptmenge = a.Menge == kopf.Hauptmenge && a.Staffelmengen is null ? null : a.Menge,
            Wunschtermin = a.Wunschtermin == kopf.Wunschtermin ? null : a.Wunschtermin,
            RueckfrageOffen = offen,
            Rueckfragegrund = offen ? Positionsregeln.IndexOffen : null,
            RueckfrageAm = offen ? jetzt : null,
            RueckfrageVon = offen ? wer : null,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
    }

    private static IEnumerable<Uebernahmehinweis> Hinweise(int position, Vorartikelergebnis e)
    {
        foreach (var h in e.Hinweise)
        {
            yield return new(position, h);
        }
        foreach (var a in e.Abweichungen)
        {
            var was = a.Feld switch { "werkstoff" => "Werkstoff", "vorlage" => "Verfahren", "kundenSachnummer" => "Kunden-Sachnummer", "bezeichnung" => "Bezeichnung", "oberflaeche" => "Oberfläche", _ => "Gewicht" };
            yield return new(position, $"{was} am Artikel {e.Artikel}: {a.Vorhanden ?? "leer"}, in der Anfrage: {a.Neu}.");
        }
    }

    /// <summary>400 mit <c>zeilen[3].index</c> je Fehler oder null.</summary>
    private static IResult? Fehler(IEnumerable<IReadOnlyDictionary<string, string>> jeZeile)
    {
        var alle = jeZeile.SelectMany((f, i) => f.Select(x => (Feld: $"zeilen[{i}].{x.Key}", Text: $"Zeile {i + 1}: {x.Value}"))).ToDictionary(x => x.Feld, x => x.Text);
        return alle.Count == 0 ? null : AnfrageAntworten.Ungueltig(alle, "Liste nicht übernommen");
    }
}
