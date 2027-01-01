using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kalkulation.Persistenz.Baugruppen;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Artikel zur Auswahl, als kalkuliertes Teil oder als Einsatzmaterial, mit allem, was die Kalkulation daraus übernimmt.
/// </summary>
/// <param name="Indizes">Zuletzt angelegter zuerst, gesperrte eingeschlossen (nicht wählbar).</param>
/// <param name="IndexVorschlag">Aktueller Index, sonst der neueste nicht gesperrte (Vorartikel).</param>
/// <param name="Kalkulationen">Zahl der vorhandenen Kalkulationen dieses Teils.</param>
/// <param name="Oberflaeche">Platten: Gehobelt oder Pressblank (nicht zu hobeln).</param>
/// <param name="Verfahren">Vorlage des Artikels, z. B. <c>drehteil</c>; danach richtet sich die vorgeschlagene Arbeitsgangfolge.</param>
public sealed record Teilauswahl(
    string Nummer, string Bezeichnung, string Status, bool Zeichnungsteil, string? Zeichnungsnummer, string? Kunde,
    IReadOnlyList<Artikelindexstand> Indizes, string? IndexVorschlag, string? Werkstoff, string? Werkstoffbezeichnung, string? Zerspanungsgruppe,
    decimal DichteGcm3, decimal? StueckgewichtKg, string Form, Artikelmasse? Masse, string? Oberflaeche, string Lagereinheit, int Kalkulationen,
    Zeichnungsangaben? LautZeichnung = null, string? Verfahren = null, string? Sorte = null, string? Farbe = null);

/// <summary>Werkstoff zur Auswahl mit Dichte; den Preis liefert <c>/materialpreise</c> zur ganzen Position.</summary>
/// <param name="Kunststoff">Nur dafür gibt es den Verschnittplan (KA31).</param>
public sealed record Werkstoffauswahl(string Nummer, string Bezeichnung, decimal DichteGcm3, string? Zerspanungsgruppe, bool Kunststoff, string? Kurzname = null);

/// <summary>Frage nach den heutigen Preisen von Materialpositionen, wie sie im Formular stehen.</summary>
/// <param name="EigeneEinheit">Den Preis in der Einheit, in der er gepflegt ist: beim Wählen des Materials.</param>
public sealed record Materialpreisfrage(IReadOnlyList<Materialposition>? Positionen, bool EigeneEinheit = false);

/// <summary>Auswahllisten für Materialpositionen.</summary>
public sealed record Materialauswahl(IReadOnlyList<Werkstoffauswahl> Werkstoffe, IReadOnlyList<Zuschnittform> Formen);

/// <summary>Preis je Menge: damals und mit heutigen Sätzen und Preisen.</summary>
public sealed record Staffelvergleich(int Losgroesse, decimal PreisJePreiseinheit, decimal? PreisHeute);

/// <summary>
/// Bekanntes Teil: letzte Kalkulation mit Alter, Preisen damals und heute und den Abweichungen in Klartext. <paramref name="Auftrag"/>
/// trägt schon die heutigen Sätze und Materialpreise; die Übernahme in die neue Kalkulation ist ein Knopf.
/// </summary>
/// <param name="Stand">Freigabe bzw. letztes Sichern.</param>
/// <param name="Weitere">Zahl weiterer Kalkulationen zu diesem Artikel.</param>
public sealed record Wiederholteil(
    Guid Id, int Nummer, int Versionsnummer, Versionsstatus Status, string? Index, DateTimeOffset Stand, int AlterTage, int Preiseinheit,
    IReadOnlyList<Staffelvergleich> Staffel, IReadOnlyList<string> Abweichungen, int Weitere, Kalkulationsauftrag Auftrag);

/// <summary>Teil, Material und Wiederholteil: was die Kalkulation aus Stamm und alten Kalkulationen übernimmt, statt es zu fragen (B14).</summary>
internal static class TeilEndpunkte
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static void MapTeile(this RouteGroupBuilder api)
    {
        api.MapGet("/teile", Teile).Berechtigung(KalkulationBerechtigungen.Sehen);
        api.MapGet("/materialauswahl", Material).Berechtigung(KalkulationBerechtigungen.Sehen);
        api.MapPost("/materialpreise", Preise).Berechtigung(KalkulationBerechtigungen.Details);
        // Nennt Sätze und Preise im Klartext: Anlegen setzt das Recht auf die Kosten voraus.
        api.MapGet("/wiederholteil", LetzteKalkulation).Berechtigung(KalkulationBerechtigungen.Anlegen);
    }

    private static async Task<IResult> Teile(string? suche, string? nummer, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IArtikelAuskunft>() is not { } auskunft)
        {
            return Results.Ok(Array.Empty<Teilauswahl>());
        }
        var artikel = string.IsNullOrWhiteSpace(nummer) ? await auskunft.SucheAsync(suche ?? "", 50, mitVorartikeln: true, ct) : await auskunft.LesenAsync([nummer.Trim()], ct);
        var werkstoffe = await Materialstamm.WerkstoffeAsync(dienste, artikel.Select(a => a.Werkstoff), ct);
        var nummern = artikel.Select(a => a.Nummer).ToList();
        var kalkuliert = await db.Kalkulationen.AsNoTracking().Where(k => k.Artikel != null && nummern.Contains(k.Artikel))
            .GroupBy(k => k.Artikel!).Select(g => new { g.Key, Anzahl = g.Select(k => k.Nummer).Distinct().Count() }).ToDictionaryAsync(g => g.Key, g => g.Anzahl, ct);
        return Results.Ok(artikel.Where(a => !a.Gesperrt || nummer is not null).Select(a =>
        {
            var w = a.Werkstoff is { } n ? werkstoffe.GetValueOrDefault(n) : null;
            var kg = Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", a.Umrechnung);
            return new Teilauswahl(a.Nummer, a.Bezeichnung, a.Status, a.Zeichnungsteil, a.Zeichnungsnummer, a.Kunde, a.Indizes ?? [],
                a.AktuellerIndex ?? a.Indizes?.FirstOrDefault(i => i.Status != "Gesperrt")?.Index, a.Werkstoff, w?.Bezeichnung, w?.Zerspanungsgruppe,
                a.DichteGcm3, kg.Ok ? kg.Wert.Wert : null, a.Form, a.Masse, a.Oberflaeche, a.Lagereinheit, kalkuliert.GetValueOrDefault(a.Nummer), a.LautZeichnung, a.Vorlage, a.Sorte, a.Farbe);
        }).ToList());
    }

    private static async Task<IResult> Material(IServiceProvider dienste, CancellationToken ct)
    {
        var werkstoffe = dienste.GetService<IWerkstoffAuskunft>() is { } auskunft ? (await auskunft.AlleAsync(ct)).Where(w => !w.Gesperrt).ToList() : [];
        return Results.Ok(new Materialauswahl(
            [.. werkstoffe.Select(w => new Werkstoffauswahl(w.Nummer, w.Bezeichnung, w.DichteGcm3, w.Zerspanungsgruppe, w.Art == VerschnittEndpunkte.Kunststoff, w.Kurzname))],
            dienste.GetService<IHalbzeugrechner>()?.Formen ?? []));
    }

    /// <summary>Je Position der heutige Preis oder die Meldung, warum es keinen gibt; null, wenn niemand Preise führt (dann von Hand).</summary>
    private static async Task<IResult> Preise(Materialpreisfrage e, IServiceProvider dienste, CancellationToken ct)
    {
        var positionen = (e.Positionen ?? []).OfType<Materialposition>().ToList();
        return positionen.Count > PositionenMax
            ? Results.Problem(title: "Zu viele Positionen", detail: $"Höchstens {PositionenMax} Materialpositionen auf einmal.", statusCode: StatusCodes.Status400BadRequest)
            : Results.Ok(await Materialpreise.FindenAsync(await Materialstamm.MasseErgaenzenAsync(positionen, dienste, ct), dienste, ct, e.EigeneEinheit));
    }

    private const int PositionenMax = 200;

    /// <summary>
    /// Letzte Kalkulation eines Artikels: die zuletzt freigegebene, sonst die zuletzt gesicherte. Ein Teil ohne Kalkulation liefert 204.
    /// </summary>
    private static async Task<IResult> LetzteKalkulation(string artikel, string? index, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var alle = await db.Kalkulationen.AsNoTracking().Where(k => k.Artikel == artikel && k.Status != Versionsstatus.Verworfen)
            .Select(k => new { k.Id, k.Nummer, k.Status, k.FreigegebenAm, k.GeaendertAm }).ToListAsync(ct);
        var letzte = alle.Where(k => k.Status == Versionsstatus.Freigegeben).MaxBy(k => k.FreigegebenAm) ?? alle.MaxBy(k => k.GeaendertAm);
        if (letzte is null || await KalkulationEndpunkte.Laden(db, letzte.Id, ct) is not { } eintrag || (eintrag.LeseSchnappschuss() ?? KalkulationEndpunkte.Altstand(eintrag)) is not { } stand)
        {
            return Results.NoContent();
        }
        var damals = eintrag.ZuAuftrag();
        var (heute, abweichungen) = await AufHeuteAsync(damals, Materialstamm.Leer(index), db, dienste, ct);
        var preise = stand.Staffel?.ToDictionary(s => s.Losgroesse, s => s.PreisJePreiseinheit) ?? new Dictionary<int, decimal> { [stand.Losgroesse] = stand.PreisJePreiseinheit };
        Dictionary<int, decimal> neu = [];
        try
        {
            var schema = (await Schemabestand.LadenAsync(db, heute.Schema!, ct))?.ZuSchema();
            neu = Kalkulationsrechnung.Staffel(heute, preise.Keys, schema).ToDictionary(s => s.Losgroesse, s => s.PreisJePreiseinheit);
        }
        catch (ArgumentException ex)
        {
            abweichungen.Add($"Mit heutigen Werten nicht rechenbar: {ex.Message.Split(" (Parameter")[0]}");
        }
        var zeitpunkt = eintrag.FreigegebenAm ?? stand.Zeitpunkt;
        return Results.Ok(new Wiederholteil(eintrag.Id, eintrag.Nummer, eintrag.Versionsnummer, eintrag.Status, eintrag.Zeichnungsindex, zeitpunkt,
            Standregeln.Tage(Betriebsuhr.Tag(zeitpunkt), Materialstamm.Heute()), stand.Preiseinheit,
            [.. preise.OrderBy(p => p.Key).Select(p => new Staffelvergleich(p.Key, p.Value, neu.TryGetValue(p.Key, out var h) ? h : null))],
            abweichungen, alle.Select(k => k.Nummer).Distinct().Count() - 1, heute));
    }

    /// <summary>Kalkulation auf heutige Stammsätze, Materialpreise und das aktive Schema bringen; jede Änderung steht als Satz in der Liste.</summary>
    internal static async Task<(Kalkulationsauftrag Auftrag, List<string> Abweichungen)> AufHeuteAsync(Kalkulationsauftrag damals, string? index, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        List<string> abweichungen = [];
        var auftrag = damals;
        if (index is not null && !string.Equals(index, damals.Teil?.Index, StringComparison.OrdinalIgnoreCase))
        {
            abweichungen.Add($"Kalkuliert ist Index {damals.Teil?.Index ?? "–"}, angefragt Index {index}: Zeichnungsänderung prüfen.");
            auftrag = auftrag with { Teil = damals.Teil! with { Index = index } };
        }

        var nummern = Arbeitsplatzzuordnung.Nummern(damals);
        var stamm = await KalkulationEndpunkte.Stamm(dienste, nummern, ct);
        var energie = await KalkulationEndpunkte.Energie(dienste, [.. stamm.Values.Where(p => p.EnergieGetrennt).Select(p => p.Nummer)], KalkulationEndpunkte.Heute(), ct);
        var arbeitsgaenge = damals.Arbeitsgaenge.ToList();
        foreach (var a in Arbeitsplatzzuordnung.Abgleichen(damals, stamm, energie))
        {
            var ag = arbeitsgaenge[a.Index];
            if (!a.Bekannt || a.Gesperrt)
            {
                abweichungen.Add($"Arbeitsgang {a.Arbeitsgang}: Arbeitsplatz {a.Arbeitsplatz} ist {(a.Bekannt ? "gesperrt" : "nicht mehr im Stamm")}; einen anderen wählen.");
            }
            else if (a.Abweichung)
            {
                abweichungen.Add($"Arbeitsgang {a.Arbeitsgang}: Sätze {Satz(ag.MaschinensatzEuro, ag.LohnsatzEuro)} → {Satz(a.StammMaschinensatzEuro, a.StammLohnsatzEuro)} (Maschine / Lohn).");
                arbeitsgaenge[a.Index] = Stammsaetze.Aus(stamm[a.Arbeitsplatz], energie.GetValueOrDefault(a.Arbeitsplatz)).Auf(ag);
            }
            else if (ag.SatzUebersteuert)
            {
                abweichungen.Add($"Arbeitsgang {a.Arbeitsgang}: Sätze waren von Hand übersteuert und bleiben so.");
            }
        }

        (auftrag, var preise) = await PreiseAufHeuteAsync(auftrag with { Arbeitsgaenge = arbeitsgaenge }, db, dienste, ct);
        abweichungen.AddRange(preise.Select(p => p.Text));
        (auftrag, var teile) = await Unterteilbestand.AufHeuteAsync(db, auftrag, ct);
        abweichungen.AddRange(teile);

        if (damals.Schema is { } bezug && await Schemabestand.LadenAsync(db, bezug, ct) is not { Status: Schemastatus.Aktiv })
        {
            var aktiv = await db.Schemata.AsNoTracking().Include(s => s.Zeilen).FirstOrDefaultAsync(s => s.Kennung == bezug.Kennung && s.Status == Schemastatus.Aktiv, ct) ?? await Schemabestand.VorgabeAsync(db, ct);
            if (aktiv is not null)
            {
                abweichungen.Add($"Kalkulationsschema {bezug} ist abgelöst, jetzt {aktiv.ZuSchema().Bezug}.");
                var erlaubt = aktiv.ZuSchema().Zeilen.Where(z => z.HatSatz && z.Uebersteuerbar).Select(z => z.Nummer).ToHashSet(StringComparer.Ordinal);
                auftrag = auftrag with { Schema = aktiv.ZuSchema().Bezug, Saetze = [.. auftrag.Saetze.Where(s => erlaubt.Contains(s.Zeile))] };
            }
        }
        if (auftrag.Saetze.Count > 0 && !await dienste.GetRequiredService<IBerechtigungen>().HatAsync(KalkulationBerechtigungen.ZuschlaegeAendern, ct))
        {
            abweichungen.Add($"Übersteuerte Zuschläge (Zeile {string.Join(", ", auftrag.Saetze.Select(s => s.Zeile))}) sind nicht übernommen, dafür fehlt das Recht.");
            auftrag = auftrag with { Saetze = [] };
        }
        return (auftrag, abweichungen);
    }

    /// <summary>Nur die Preise für Material und Fremdleistungen auf den heutigen Stand; Sätze, Zeiten und Schema bleiben. „Geändert“ hat einen Preis bewegt, der Rest ist zu prüfen.</summary>
    internal static async Task<(Kalkulationsauftrag Auftrag, List<(string Text, bool Geaendert)> Hinweise)> PreiseAufHeuteAsync(Kalkulationsauftrag damals, KalkulationDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        List<(string Text, bool Geaendert)> abweichungen = [];
        var arbeitsgaenge = damals.Arbeitsgaenge.ToList();
        var positionen = (damals.Materialpositionen ?? []).ToList();
        foreach (var m in await VersionEndpunkte.MaterialabgleichAsync(damals, dienste, ct))
        {
            var p = positionen[m.Position];
            if (m.Abweichung)
            {
                abweichungen.Add(($"Material {p.Bezeichnung}: {(m.Preis!.Preisherkunft == Preisherkunft.Richtpreis ? "Richtpreis" : "Materialpreis")} {Eur(p.PreisEuro)} → {Eur(m.Preis.PreisEuro)} je {Einheiten.Anzeige(p.Einheit)}.", true));
                positionen[m.Position] = m.Preis.Auf(p);
            }
            else if (m.Meldung is { } meldung)
            {
                abweichungen.Add(($"Material {p.Bezeichnung}: {meldung} Gerechnet ist mit dem Preis von damals, prüfen.", false));
            }
            else if (m.Alt && p.Preisherkunft == Preisherkunft.Manuell)
            {
                abweichungen.Add(($"Material {p.Bezeichnung}: Preis von Hand vom {p.Preisstand!.Value.ToString("dd.MM.yyyy", De)}, prüfen.", false));
            }
            else if (m.Alt)
            {
                abweichungen.Add(($"Material {p.Bezeichnung}: Materialpreis unverändert, aber vom {p.Preisstand!.Value.ToString("dd.MM.yyyy", De)}, prüfen.", false));
            }
        }
        if (damals.MaterialeinzelkostenJeStueck > 0)
        {
            abweichungen.Add(($"Material pauschal {Eur(damals.MaterialeinzelkostenJeStueck)} je Stück: Preis von damals, prüfen.", false));
        }
        foreach (var a in await Fremdpreisstamm.AbgleichenAsync(db, damals, dienste, ct))
        {
            if (a.Heute is { } heute)
            {
                abweichungen.Add(($"Arbeitsgang {a.Arbeitsgang}: Preis für {a.Artbezeichnung} auf den heutigen Stand gebracht (Stand {heute.Preisstand?.ToString("dd.MM.yyyy", De)}).", true));
                arbeitsgaenge[a.Index] = arbeitsgaenge[a.Index] with { Fremd = heute };
            }
            else
            {
                abweichungen.Add(($"Arbeitsgang {a.Arbeitsgang}: Der Preis für {a.Artbezeichnung} gilt nicht mehr, einen neuen wählen.", false));
            }
        }
        if (damals.Arbeitsgaenge.Any(a => a.Fremd is { Preisquelle: null }))
        {
            abweichungen.Add(("Fremdleistungen: Preise von Hand von damals, prüfen.", false));
        }
        return (damals with { Arbeitsgaenge = arbeitsgaenge, Materialpositionen = positionen }, abweichungen);
    }

    private static string Satz(decimal? maschine, decimal? lohn) => $"{(maschine ?? 0m).ToString("#,##0.00", De)} / {(lohn ?? 0m).ToString("#,##0.00", De)} €/h";

    private static string Eur(decimal? betrag) => (betrag ?? 0m).ToString("#,##0.00##", De) + "\u00a0€";
}
