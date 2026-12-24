using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Demo;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Legt die Lagerplatten im Demomandanten an, nach denselben Regeln wie MM01 (Prüfung, Bezeichnung, Nummernkreis). Eine Platte, die es nach
/// der Dublettenprüfung schon gibt, auch gesperrt oder archiviert, bleibt, wie sie ist, und wird nur gezählt.
/// </summary>
internal sealed class LagerplattenDemozusatz(MaterialDbContext db, IZaehleinheiten zaehleinheiten, Artikelnummern nummern) : IDemozusatz
{
    public string Kennung => "lagerplatten";

    public string Bezeichnung => "Lagerplatten";

    public string Beschreibung => $"{Lagerplatten.Artikel.Count} gehobelte Platten in 2050 × 1020 und 3050 × 1250 mm: PE 1000, PE 500, PE 9000, PP-H und gemischtes PE, auch antistatisch, leitfähig und andere Sonderwerkstoffe.";

    public async Task<Demozusatzergebnis> AnlegenAsync(string mandant, CancellationToken ct = default)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Zweimal geklickt: Der zweite Lauf wartet und findet dann alles vor.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, Kennung, mandant)}, 0))", ct);
        var jetzt = DateTimeOffset.UtcNow;
        await WerkstoffeAsync(mandant, jetzt, ct);

        var bekannt = await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct);
        var (platten, hinweise) = (new List<(ArtikelEintrag Artikel, Artikelmerkmale Merkmale)>(), new List<string>());
        foreach (var e in Lagerplatten.Artikel)
        {
            var (fehler, plan) = await Artikelpruefung.PruefeAsync(db, bekannt, e, null, ct);
            if (plan is null)
            {
                // Zum Beispiel eine gesperrte Sorte: Der Stamm des Benutzers gilt, die übrigen Platten kommen trotzdem.
                hinweise.Add($"{e.Werkstoff} {e.Sorte} {e.Farbe}: {string.Join(" ", fehler.Values)}");
                continue;
            }
            var a = new ArtikelEintrag { Id = Guid.CreateVersion7(), MandantNummer = mandant, ErstelltAm = jetzt, Version = 1 };
            ArtikelEndpunkte.Uebernehmen(a, plan, jetzt, indexFreigeben: true);
            platten.Add((a, Dublettensuche.Merkmale(a, plan.Werkstoff)));
        }

        var kandidaten = await Dublettensuche.KandidatenAsync(db, platten.SelectMany(p => Artikeldubletten.Suchschluessel(p.Merkmale)).ToHashSet(StringComparer.Ordinal), ct);
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        // Nur vergleichen, was einen Schlüssel teilt; jede Platte mit jeder wären über 140.000 Vergleiche.
        var vorhandene = kandidaten.Select(k => (k.Dublettenschluessel, Merkmale: Dublettensuche.Merkmale(k, k.WerkstoffId is { } w ? werkstoffe.GetValueOrDefault(w) : null)))
            .SelectMany(k => k.Dublettenschluessel, (k, s) => (Schluessel: s, k.Merkmale)).ToLookup(x => x.Schluessel, x => x.Merkmale, StringComparer.Ordinal);
        // Auch ein nur wahrscheinliches Doppel (Länge und Breite vertauscht) zählt: Das Paket soll keine Dublettenliste füllen.
        var neue = platten.Where(p => !Artikeldubletten.Suchschluessel(p.Merkmale).SelectMany(s => vorhandene[s]).Any(v => Artikeldubletten.Vergleiche(p.Merkmale, v) is not null)).Select(p => p.Artikel).ToList();
        foreach (var a in neue)
        {
            a.Nummer = await nummern.NaechsteAsync(Artikelart.Eigenhalbzeug, ct);
            db.Artikel.Add(a);
        }
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
        return new(neue.Count, platten.Count - neue.Count, [.. hinweise.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>Ergänzt fehlende Werkstoffe, Sorten und Farben; was im Stamm steht (Kennzeichen, Sperre, Dichte, eigene Farben), bleibt.</summary>
    private async Task WerkstoffeAsync(string mandant, DateTimeOffset jetzt, CancellationToken ct)
    {
        var stamm = Demostamm.Werkstoffe.Concat(Lagerplatten.Werkstoffe).ToDictionary(w => w.Nummer!);
        var vorhanden = await db.Werkstoffe.Include(w => w.Sorten).ToDictionaryAsync(w => w.Nummer, ct);
        foreach (var (nummer, sorten) in Lagerplatten.Sorten)
        {
            var neu = !vorhanden.TryGetValue(nummer, out var w);
            w ??= MaterialDemodaten.NeuerWerkstoff(mandant, stamm[nummer], jetzt);
            var bisher = w.Sorten.Select(WerkstoffEndpunkte.Werte).ToList();
            var ergaenzt = bisher.Select(s => new SorteEingabe(s.Bezeichnung, s.Neuware,
                [.. Sortenregeln.Farben([.. s.Farben, .. sorten.FirstOrDefault(x => Sortenregeln.Gleich(x.Bezeichnung, s.Bezeichnung))?.Farben ?? []])], s.Gesperrt, s.Id)).ToList();
            ergaenzt.AddRange(sorten.Where(s => bisher.All(b => !Sortenregeln.Gleich(b.Bezeichnung, s.Bezeichnung))));
            if (ergaenzt.Count == bisher.Count && ergaenzt.Zip(bisher).All(x => x.First.Farben!.Count == x.Second.Farben.Count))
            {
                continue;
            }
            WerkstoffEndpunkte.SortenUebernehmen(w, ergaenzt);
            if (neu)
            {
                db.Werkstoffe.Add(w);
            }
            else
            {
                w.GeaendertAm = jetzt;
                Antworten.NaechsteVersion(db, w, w.Version);
            }
        }
        await db.SaveChangesAsync(ct);
    }
}
