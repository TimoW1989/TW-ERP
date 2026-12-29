using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TwErp.Dms.Contracts;
using TwErp.Kalkulation.Domain.Anfragen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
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
    string? Artikel, BekannteKalkulation? Bekannt)
{
    /// <summary>Vorhandene Artikel, die dasselbe Teil sein können (Warnung mit Begründung).</summary>
    public IReadOnlyList<AehnlicherArtikel> Aehnliche { get; init; } = [];

    /// <summary>Der Artikel ist vorhanden, dieser Index noch nicht: der zuletzt angelegte, dem er folgt („offen“ wird ersetzt); sonst null.</summary>
    public string? BisherigerIndex { get; init; }
}

/// <summary>Vorschau einer Liste; übernommen wird nur ohne Fehler.</summary>
public sealed record Listenpruefung(int Neu, int Nachgereicht, int Uebersprungen, int Fehler, IReadOnlyList<Zeilenpruefung> Zeilen);

/// <summary>Was die Übernahme an vorhandenen Artikeln anders fand; geändert ist dort nichts.</summary>
public sealed record Uebernahmehinweis(int Position, string Text);

/// <param name="Abgelegt">So viele Dateien hängen jetzt am Artikelindex (auch, wenn genau diese dort schon lag).</param>
/// <param name="NichtAbgelegt">Die übrigen mit Grund; die Positionen stehen trotzdem.</param>
public sealed record Uebernahme(Anfragemappe Anfrage, int Angelegt, int Nachgereicht, int Uebersprungen, IReadOnlyList<Uebernahmehinweis> Hinweise, int Abgelegt, IReadOnlyList<Dateihinweis> NichtAbgelegt);

public sealed record Dateihinweis(Guid Eingang, string Text);

/// <param name="Teile">Artikel und Index je Zeile, auch für übersprungene.</param>
internal sealed record Listenergebnis(int Angelegt, int Nachgereicht, int Uebersprungen, IReadOnlyList<Uebernahmehinweis> Hinweise, IReadOnlyList<(string Artikel, string Index)?> Teile);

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

    public async Task<Listenpruefung> PruefenAsync(Guid? anfrage, string kunde, string? partner, IReadOnlyList<Positionszeile> zeilen, CancellationToken ct) =>
        (await PlanenAsync(await VorhandeneAsync(anfrage, ct), kunde, partner, zeilen, ct)).Pruefung();

    private Task<List<AnfragepositionEintrag>> VorhandeneAsync(Guid? anfrage, CancellationToken ct) =>
        anfrage is { } id ? db.Anfragepositionen.Where(p => p.AnfrageId == id).ToListAsync(ct) : Task.FromResult(new List<AnfragepositionEintrag>());

    private async Task<Plan> PlanenAsync(List<AnfragepositionEintrag> vorhanden, string kunde, string? partner, IReadOnlyList<Positionszeile> zeilen, CancellationToken ct)
    {
        var heute = Materialstamm.Heute();
        var gelesen = zeilen.Select(z => Positionsleser.Lesen(z, heute)).ToList();
        var treffer = await dienste.GetRequiredService<IVorartikel>().BekannteAsync(kunde, partner, [.. gelesen.Select(g => g.Angabe.Zeichnungsnummer)], ct);
        // Wer die Ersatzkennung eines Teils ohne Zeichnung nennt, meint dieses Teil; ein Index fehlt dann nicht.
        gelesen = [.. gelesen.Zip(treffer, (g, t) => OhneZeichnung(t.Artikel) && Zeichnungsindex.IstOffen(g.Angabe.Index) ? g with { Angabe = g.Angabe with { Index = Zeichnungsindex.Ohne } } : g)];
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
            else if (OhneZeichnung(t.Artikel) && !Zeichnungsindex.IstOhne(g.Angabe.Index))
            {
                f["index"] = $"Artikel {t.Artikel!.Nummer} hat keine Zeichnung; sie erst an seiner Position nachreichen.";
            }
            return f;
        }).ToList();
        // Bekannte Teile zählen über den Artikel, neue über die Vergleichsform der Zeichnung.
        var ohne = new Queue<Positionsschluessel>(Ersatzkennung.Schluessel(gelesen.Where((g, i) => g.Angabe.OhneZeichnung && fehler[i].Count == 0).Select(g => (g.Angabe.Bezeichnung, g.Angabe.Werkstoff))));
        var plan = Uebernahmeplan.Planen(
            vorhanden.Select(p => Positionsschluessel.Aus(p.Artikel, p.Zeichnungsindex))
                .Concat(Ersatzkennung.Schluessel(vorhanden.Where(p => Zeichnungsindex.IstOhne(p.Zeichnungsindex)).OrderBy(p => p.Position).Select(p => (p.Bezeichnung, p.Werkstoff)))),
            gelesen.Select((g, i) => fehler[i].Count > 0 ? (Positionsschluessel?)null : g.Angabe.OhneZeichnung ? ohne.Dequeue() : Positionsschluessel.Aus(treffer[i].Artikel?.Nummer ?? "~" + treffer[i].Schluessel, g.Angabe.Index)));

        // Nur für Zeilen, die einen neuen Artikel anlegen würden.
        var neue = plan.Select((p, i) => (p.Befund, i)).Where(x => x.Befund == Zeilenbefund.Neu && treffer[x.i].Artikel is null).Select(x => x.i).ToList();
        var aehnlich = neue.Count == 0 ? [] : neue.Zip(await dienste.GetRequiredService<IVorartikel>().AehnlicheAsync(kunde, partner,
            [.. neue.Select(i => gelesen[i].Angabe).Select(a => new Teileangabe(a.Zeichnungsnummer, a.Index, a.Bezeichnung, a.Verfahren))], ct)).ToDictionary(x => x.First, x => x.Second);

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
            var fund = aehnlich.GetValueOrDefault(i);
            hinweise.AddRange((fund?.Zeilen ?? []).Select(z => $"Vielleicht dasselbe Teil wie Zeile {neue[z.Zeile] + 1}: {z.Grund}."));
            return new Zeilenpruefung(plan[i].Befund, plan[i].Erste, fehler[i], hinweise, g.Angabe.Index, Zeichnungsindex.IstOffen(g.Angabe.Index), Bezeichnung(g.Angabe, a), Verfahren(g.Angabe, a),
                g.Angabe.VerfahrenVorgeschlagen && a?.Vorlage is null, a?.Nummer, a is null ? null : bekannt.GetValueOrDefault(a.Nummer))
            {
                Aehnliche = fund?.Artikel ?? [],
                BisherigerIndex = Zeichnungsindex.IstOffen(g.Angabe.Index) || a?.Indizes is not { Count: > 0 } indizes || indizes.Any(x => string.Equals(x.Index, g.Angabe.Index, StringComparison.OrdinalIgnoreCase)) ? null
                    : (indizes.FirstOrDefault(x => Zeichnungsindex.IstOffen(x.Index)) ?? indizes[0]).Index,
            };
        })], [.. gelesen.Select(g => g.Angabe)], [.. treffer.Select(t => t.Artikel)]);
    }

    private static bool OhneZeichnung(ArtikelInfo? artikel) => artikel?.Indizes is { Count: > 0 } indizes && indizes.All(i => Zeichnungsindex.IstOhne(i.Index));

    /// <summary>
    /// Ersatzkennung je Zeile ohne Zeichnung. Eine Kennung, die schon ein anderes Teil trägt, ist vergeben; ein gleich benanntes ohne Position stammt aus einem
    /// abgebrochenen Versuch und wird fertig gemacht. null = keine mehr frei.
    /// </summary>
    private async Task<Dictionary<int, string>?> ErsatzkennungenAsync(AnfrageEintrag kopf, Plan plan, List<(int Zeile, int Position)> teile, HashSet<string> vergeben, CancellationToken ct)
    {
        var ergebnis = new Dictionary<int, string>();
        for (var n = 0; teile.Count > 0; n++)
        {
            if (n == Ersatzkennung.Versuche)
            {
                return null;
            }
            var kennungen = teile.ConvertAll(t => Ersatzkennung.Fuer(kopf.Nummer, t.Position, n));
            var treffer = await dienste.GetRequiredService<IVorartikel>().BekannteAsync(kopf.Kunde, kopf.Partner, kennungen, ct);
            var artikel = treffer.Select(t => t.Artikel?.Nummer).OfType<string>().ToList();
            var belegt = artikel.Count == 0 ? [] : await db.Anfragepositionen.Where(p => artikel.Contains(p.Artikel)).Select(p => p.Artikel).Distinct().ToListAsync(ct);
            var weiter = new List<(int, int)>();
            for (var i = 0; i < teile.Count; i++)
            {
                if (!vergeben.Contains(kennungen[i]) && (treffer[i].Artikel is not { } a || (!belegt.Contains(a.Nummer) && a.Bezeichnung == plan.Zeilen[teile[i].Zeile].Bezeichnung)))
                {
                    ergebnis[teile[i].Zeile] = kennungen[i];
                }
                else
                {
                    weiter.Add(teile[i]);
                }
            }
            teile = weiter;
        }
        return ergebnis;
    }

    private static string Bezeichnung(Positionsangabe a, ArtikelInfo? artikel) => a.Bezeichnung.Length > 0 ? a.Bezeichnung : artikel?.Bezeichnung ?? "";

    /// <summary>Ein bloßer Vorschlag tritt hinter das Verfahren zurück, das am Artikel schon steht.</summary>
    private static string Verfahren(Positionsangabe a, ArtikelInfo? artikel) =>
        a.VerfahrenVorgeschlagen && artikel?.Vorlage is { } v && Verfahrensvorschlag.Alle.Contains(v) ? v : a.Verfahren;

    /// <summary>
    /// Übernimmt die Zeilen. <paramref name="kopf"/> ist neu (noch nicht gespeichert) oder vorhanden; ein neuer entsteht zusammen mit den Positionen.
    /// </summary>
    public async Task<(Listenergebnis? Ergebnis, IResult? Problem)> AusfuehrenAsync(
        AnfrageEintrag kopf, bool neu, IReadOnlyList<Positionszeile> zeilen, CancellationToken ct)
    {
        var wer = (await Kalkulationsbezug.IchAsync(dienste, ct)).Name;
        // Beim zweiten Versuch gibt es die Vorartikel des ersten schon; entstanden sind sie trotzdem durch diese Zeilen.
        var angelegt = new Dictionary<(string Artikel, string Index), Stammanteil>();
        var vergeben = new HashSet<string>(StringComparer.Ordinal);
        for (var versuch = 1; ; versuch++)
        {
            var vorhanden = neu ? [] : await VorhandeneAsync(kopf.Id, ct);
            var plan = await PlanenAsync(vorhanden, kopf.Kunde, kopf.Partner, zeilen, ct);
            if (Fehler(plan.Zeilen.Select(z => z.Fehler)) is { } ungueltig)
            {
                return (null, ungueltig);
            }
            var nehmen = plan.Zeilen.Select((z, i) => (z, i)).Where(x => x.z.Befund is Zeilenbefund.Neu or Zeilenbefund.IndexNachgereicht).Select(x => x.i).ToList();
            var anzahlNeu = plan.Zeilen.Count(z => z.Befund == Zeilenbefund.Neu);
            if (vorhanden.Count + anzahlNeu > Positionsregeln.PositionenMax)
            {
                return (null, AnfrageAntworten.Ungueltig("zeilen", $"Eine Anfrage hat höchstens {Positionsregeln.PositionenMax} Positionen; die übrigen als zweite Anfrage erfassen."));
            }
            var position = vorhanden.Count == 0 ? 0 : vorhanden.Max(p => p.Position);
            var ohneZeichnung = nehmen.Where(i => plan.Zeilen[i].Befund == Zeilenbefund.Neu).Select((i, n) => (Zeile: i, Position: position + n + 1)).Where(x => plan.Angaben[x.Zeile].OhneZeichnung).ToList();
            if (await ErsatzkennungenAsync(kopf, plan, ohneZeichnung, vergeben, ct) is not { } kennungen)
            {
                return (null, AnfrageAntworten.Ungueltig("zeilen", "Für ein Teil ohne Zeichnung ist keine Kennung mehr frei. Bitte eine eigene Nummer in die Spalte Zeichnung schreiben."));
            }
            plan = plan with { Angaben = [.. plan.Angaben.Select((a, i) => kennungen.TryGetValue(i, out var k) ? a with { Zeichnungsnummer = k } : a)] };
            var ergebnisse = nehmen.Count == 0 ? [] : await dienste.GetRequiredService<IVorartikel>().AlleAnlegenOderFindenAsync([.. nehmen.Select(i => Auftrag(kopf, plan, i))], ct);
            if (ergebnisse.Any(e => e.Befund == Vorartikelbefund.Abgelehnt))
            {
                var je = plan.Zeilen.Select(_ => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>()).ToList();
                foreach (var (i, e) in nehmen.Zip(ergebnisse))
                {
                    je[i] = e.Fehler.ToDictionary(f => f.Key switch { "vorlage" => "verfahren", "gewichtKg" => "gewicht", var k => k }, f => f.Value);
                }
                return (null, Fehler(je) ?? AnfrageAntworten.Ungueltig("zeilen", "Die Teile lassen sich nicht anlegen."));
            }

            foreach (var e in ergebnisse)
            {
                if (Anteil(e) is { } anteil)
                {
                    angelegt.TryAdd((e.Artikel!, e.Index!), anteil);
                }
            }
            // Zwei haben gleichzeitig dieselbe Kennung gewählt und verschiedene Teile gemeint: Der Zweite nimmt die nächste.
            var doppelt = nehmen.Zip(ergebnisse).Where(x => kennungen.ContainsKey(x.First) && x.Second.Abweichungen.Any(a => a.Feld == "bezeichnung")).Select(x => kennungen[x.First]).ToList();
            if (doppelt.Count > 0)
            {
                vergeben.UnionWith(doppelt);
                continue;
            }
            var hinweise = new List<Uebernahmehinweis>();
            var jetzt = DateTimeOffset.UtcNow;
            if (neu)
            {
                db.Anfragen.Add(kopf);
            }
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
                    p.Angelegt = angelegt.TryGetValue((p.Artikel, p.Zeichnungsindex), out var anteil) ? anteil : null;
                    db.Anfragepositionen.Add(p);
                }
                hinweise.AddRange(Hinweise(p.Position, e));
            }
            try
            {
                await db.SaveChangesAsync(ct);
                var teile = plan.Zeilen.Select((z, i) => plan.Artikel[i] is { } a ? (a.Nummer, z.Index) : ((string Artikel, string Index)?)null).ToList();
                foreach (var (i, e) in nehmen.Zip(ergebnisse))
                {
                    teile[i] = (e.Artikel!, e.Index!);
                }
                // Doppelte stehen nach der Zeile, die zählt.
                for (var i = 0; i < teile.Count; i++)
                {
                    teile[i] ??= plan.Zeilen[i].Erste is { } erste ? teile[erste] : null;
                }
                return (new(anzahlNeu, nehmen.Count - anzahlNeu, plan.Zeilen.Count - nehmen.Count, hinweise, teile), null);
            }
            catch (DbUpdateException ex) when (!neu && versuch < 5 && (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }))
            {
                // Dieselbe Liste gleichzeitig ein zweites Mal übernommen oder ein Kollege war schneller: mit dem neuen Bestand von vorn, dann steht das meiste schon da.
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// Zeichnungen aus dem Eingang an den Index ihres Teils legen und die Lage der bestätigten Werte je Kunde merken. Die Positionen stehen schon:
    /// Was sich nicht ablegen lässt, wird gemeldet und bleibt im Eingang.
    /// </summary>
    public async Task<(int Abgelegt, IReadOnlyList<Dateihinweis> Offen)> DateienAsync(AnfrageEintrag kopf, Listenergebnis ergebnis, IReadOnlyList<Positionszeile> zeilen, IReadOnlyList<Zeilendatei> dateien, CancellationToken ct)
    {
        var (abgelegt, offen) = (0, new List<Dateihinweis>());
        if (dateien.Count == 0)
        {
            return (abgelegt, offen);
        }
        var eingang = dienste.GetService<IDokumenteingang>();
        foreach (var d in dateien.DistinctBy(d => d.Eingang))
        {
            var meldung = "Dokumente stehen hier nicht zur Verfügung.";
            if (eingang is not null && ergebnis.Teile[d.Zeile] is var (artikel, index))
            {
                try
                {
                    var r = await eingang.UebernehmenAsync(d.Eingang, new Objektbezug("material", "Artikelindex", $"{artikel}/{index}"), kopf.Partner ?? kopf.Kunde, Bestaetigt(zeilen[d.Zeile]), ct);
                    if (r.Dokument is not null)
                    {
                        abgelegt++;
                        continue;
                    }
                    meldung = r.Meldung ?? "nicht abgelegt.";
                }
                catch (Exception e) when (e is DbUpdateException or NpgsqlException or KeineVerbindungFreiException)
                {
                    meldung = "Der Server war ausgelastet. Bitte noch einmal ablegen.";
                }
            }
            offen.Add(new(d.Eingang, $"{Positionsleser.Saeubern(d.Dateiname) switch { "" => "Datei", var n when n.Length > 120 => n[..120], var n => n }}: {meldung}"));
        }
        return (abgelegt, offen);
    }

    /// <summary>Was der Mensch in der Zeile bestätigt hat. „Offen“ steht nicht auf der Zeichnung.</summary>
    private static Dictionary<Zeichnungsfeld, string> Bestaetigt(Positionszeile z)
    {
        (Zeichnungsfeld Feld, string? Wert)[] werte =
        [
            (Zeichnungsfeld.Zeichnungsnummer, z.Zeichnungsnummer), (Zeichnungsfeld.Index, Zeichnungsindex.IstOffen(z.Index) ? null : z.Index), (Zeichnungsfeld.Benennung, z.Bezeichnung),
            (Zeichnungsfeld.Werkstoff, z.Werkstoff), (Zeichnungsfeld.Gewicht, z.Gewicht), (Zeichnungsfeld.Oberflaeche, z.Oberflaeche),
        ];
        return werte.Where(w => !string.IsNullOrWhiteSpace(w.Wert)).ToDictionary(w => w.Feld, w => w.Wert!);
    }

    internal static Stammanteil? Anteil(Vorartikelergebnis e) => e.Befund switch
    {
        Vorartikelbefund.Angelegt => Stammanteil.Artikel,
        Vorartikelbefund.IndexErgaenzt => Stammanteil.Index,
        _ => null,
    };

    private static Vorartikelauftrag Auftrag(AnfrageEintrag kopf, Plan plan, int i)
    {
        var a = plan.Angaben[i];
        return new(kopf.Kunde, a.Zeichnungsnummer, a.Index, plan.Zeilen[i].Bezeichnung, plan.Zeilen[i].Verfahren, a.Werkstoff, a.KundenSachnummer) { Oberflaeche = a.Oberflaeche, GewichtKg = a.GewichtKg, Partner = kopf.Partner };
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
            // Eine einzelne Zahl, die genau der Menge für alle entspricht, ist keine eigene.
            Staffelmengen = a.Staffelmengen is null || (a.Staffelmengen.Count == 1 && AnfrageEintrag.MengenText(a.Staffelmengen) == kopf.Staffelmengen) ? null : AnfrageEintrag.MengenText(a.Staffelmengen),
            Hauptmenge = a.Menge,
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
