using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Zurücknehmen einer Meldung, wahlweise mit der richtigen gleich dazu.</summary>
/// <param name="Schluessel">Vom Gerät erzeugt; derselbe bucht nur einmal.</param>
/// <param name="Stand">Version des Arbeitsgangs, die der Benutzer gesehen hat.</param>
/// <param name="Zeilen">Richtige Mengen; null = nur zurücknehmen.</param>
/// <param name="DauerMin">Richtige Zeit; null = die der alten Meldung.</param>
internal sealed record Korrektur(Guid Schluessel, int? Stand, string? Grund, IReadOnlyList<Mengenzeile>? Zeilen = null, decimal? DauerMin = null, string? Mehrgrund = null);

/// <summary>
/// Der einzige Weg, auf dem Mengen und Zeiten entstehen. Jede Buchung sperrt zuerst den Auftrag, prüft den Meldeschlüssel und den gesehenen Stand und fügt dann eine Zeile an.
/// Doppelte Scans, erneutes Senden nach einem Netzabbruch und zwei Terminals zugleich ergeben so höchstens eine Buchung.
/// </summary>
internal sealed class Rueckmeldedienst(FertigungDbContext db, Fertigungsdienst dienst, IAktuellerBenutzer benutzer, Losabgleich abgleich, IServiceProvider dienste) : IRueckmeldung
{
    private static readonly IReadOnlyDictionary<string, string> KeineFehler = new Dictionary<string, string>();

    /// <summary>Länger zurück fragt niemand nach Schichten; eine vergessene Meldung soll keine Jahre lesen.</summary>
    private const int SchichttageMax = 400;

    public async Task<Rueckmeldeergebnis> MeldenAsync(Rueckmeldeauftrag meldung, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(meldung);
        if (meldung.Art is Meldungsart.Klaerung or Meldungsart.Storno)
        {
            return Falsch(null, Rueckmelderegel.Vorgang, "Klären und Zurücknehmen gehen nicht über die Rückmeldung.");
        }
        if (Eingaben(meldung) is { Count: > 0 } fehler)
        {
            return new(Meldebefund.Ungueltig, null, null, null, fehler);
        }
        if (await SchonGebuchtAsync(meldung.Schluessel, ct) is { } schon)
        {
            return schon;
        }
        var ort = await db.Arbeitsgaenge.AsNoTracking().Where(g => g.Id == meldung.Arbeitsgang).Select(g => new { g.FertigungsauftragId, g.Arbeitsplatz, g.LaeuftSeit, g.Gruppe }).FirstOrDefaultAsync(ct);
        if (ort is null)
        {
            return NichtGefunden;
        }
        // Alles aus anderen Modulen lesen, bevor die Zeile gesperrt ist: So hält eine Meldung nie zwei Verbindungen.
        var jetzt = dienst.Jetzt;
        var fenster = ort is { LaeuftSeit: { } seit, Arbeitsplatz: { } platz } ? await FensterAsync(platz, seit, jetzt, ct) : [];
        var gruende = (await dienst.GruendeAsync(ct)).Where(g => !g.Gesperrt).ToDictionary(g => g.Schluessel, StringComparer.Ordinal);
        var einstellung = await dienst.EinstellungAsync(ct);
        var (losnummer, pflichtig) = await ChargenpflichtAsync(ort.FertigungsauftragId, ct);
        var uebergang = await dienst.UebergangAsync(ct) is not null;

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var a = await db.SperrenAsync(ort.FertigungsauftragId, ct);
        if (await SchonGebuchtAsync(meldung.Schluessel, ct) is { } inzwischen)
        {
            return inzwischen;
        }
        if (a?.Arbeitsgaenge.Find(x => x.Id == meldung.Arbeitsgang) is not { } g)
        {
            return NichtGefunden;
        }
        if ((meldung.Stand is { } stand && stand != g.Version) || g.LaeuftSeit != ort.LaeuftSeit)
        {
            return Veraltet(g);
        }
        if (Gesperrt(a, meldung) is { } halt)
        {
            return new(Meldebefund.Gesperrt, null, g.Version, halt, KeineFehler);
        }
        var zeilen = (meldung.Zeilen ?? []).Where(z => z.Menge != 0).ToList();
        var (buchung, einwaende) = Rueckmelderegel.Pruefe(
            new(g.Status, g.Phase, g.LaeuftSeit, g.Mengen, a.Eingang(g), g.RuestzeitMin > 0m, g.Geruestet, g.Fremd || einstellung.NurFertig.Contains(g.Gruppe)),
            new(meldung.Art, zeilen, Fertigungsregeln.Leer(meldung.Grund), Fertigungsregeln.Leer(meldung.Mehrgrund), meldung.DauerMin));
        var alle = new Dictionary<string, string>(einwaende);
        Grundpruefung(meldung, zeilen, gruende, alle);
        if (g.PersonErfassen && meldung.Art is (Meldungsart.Start or Meldungsart.Fertig) && Fertigungsregeln.Leer(meldung.Person) is null)
        {
            alle["person"] = "Dieser Arbeitsgang verlangt den Namen der ausführenden Person.";
        }
        if (buchung is null || alle.Count > 0)
        {
            return new(Meldebefund.Ungueltig, null, g.Version, null, alle);
        }
        if (Materialsperre(a, meldung.Art, buchung.Gebucht, uebergang ? new HashSet<string>() : pflichtig) is { } material)
        {
            return new(Meldebefund.Gesperrt, null, g.Version, material, KeineFehler);
        }
        var materialgrund = Fertigungsregeln.Leer(meldung.Materialgrund);
        var knapp = Materialfrage(a, g.Mengen.Summe + buchung.Gebucht.Summe, pflichtig);
        if (knapp is not null && materialgrund is null)
        {
            return Falsch(g.Version, "materialgrund", $"{knapp} Bitte das übrige Material scannen oder kurz angeben, woraus die Stück sind.");
        }
        var lage = Lage(a, g, buchung.Gebucht.Gut);
        if (await SperreAsync(meldung.Art, lage, ct) is { } sperre)
        {
            return new(Meldebefund.Gesperrt, null, g.Version, sperre, KeineFehler);
        }
        var masken = dienste.GetServices<IRueckmeldemaske>().ToList();
        if (await MaskenfehlerAsync(masken, lage, meldung, ct) is { Count: > 0 } maskenfehler)
        {
            return new(Meldebefund.Ungueltig, null, g.Version, null, maskenfehler);
        }

        if (a.Fertigungslos is null && losnummer is not null)
        {
            (a.Fertigungslos, a.AbgleichOffen) = (losnummer, true);
        }
        var dauer = buchung.ZeitVon is { } von ? Zeitrechnung.Ist(von, jetzt, fenster, mannlos: g.Bedienanteil == 0m) : meldung.DauerMin ?? 0m;
        var r = Neu(a, g, meldung.Schluessel, meldung.Art, jetzt);
        (r.Quelle, r.Phase, r.ZeitVon, r.DauerMin) = (meldung.Quelle, buchung.Phase, buchung.ZeitVon, dauer);
        (r.Grund, r.Begruendung, r.Bemerkung) = (Fertigungsregeln.Leer(meldung.Grund), Fertigungsregeln.Leer(meldung.Mehrgrund), Fertigungsregeln.Leer(meldung.Bemerkung));
        r.Materialgrund = knapp is null ? null : materialgrund;
        (r.Sammelgang, r.Karte, r.Person) = (meldung.Sammelgang, meldung.Karte, g.PersonErfassen ? Fertigungsregeln.Leer(meldung.Person) : null);
        Zeilen(r, zeilen);
        g.Mengen = g.Mengen.Plus(buchung.Gebucht);
        g.Zeit(buchung.Phase, dauer);
        (g.Status, g.Phase, g.LaeuftSeit, g.Geruestet) = (buchung.Status, buchung.NeuePhase, buchung.NeuePhase is null ? null : jetzt, buchung.Geruestet);
        return await BuchenAsync(a, g, r, gruende, transaktion, async () =>
        {
            foreach (var m in masken)
            {
                await m.UebernehmenAsync(lage, r.Id, meldung.Angaben ?? [], ct);
            }
        }, ct);
    }

    /// <summary>
    /// Nimmt die letzte Meldung des Arbeitsgangs durch eine Gegenbuchung zurück; davor liegende danach der Reihe nach. Mit den richtigen Mengen oder der richtigen Zeit bucht sie beides in einem.
    /// </summary>
    public async Task<Rueckmeldeergebnis> KorrigierenAsync(Guid id, Korrektur k, CancellationToken ct)
    {
        if (Fertigungsregeln.Leer(k.Grund) is not { } grund || grund.Length > Fertigungsregeln.GrundMaxLaenge)
        {
            return Falsch(null, "grund", "Bitte kurz angeben, warum die Meldung falsch ist.");
        }
        if (k.DauerMin is < 0m or > Fertigungsregeln.ZeitMaxMin)
        {
            return Falsch(null, "dauerMin", "Die Zeit in Minuten, mindestens 0.");
        }
        if (await SchonGebuchtAsync(k.Schluessel, ct) is { } schon)
        {
            return schon;
        }
        var alt = await db.Rueckmeldungen.AsNoTracking().Include(r => r.Zeilen).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (alt is null)
        {
            return NichtGefunden;
        }
        var gruende = (await dienst.GruendeAsync(ct)).ToDictionary(g => g.Schluessel, StringComparer.Ordinal);
        var (_, pflichtig) = await ChargenpflichtAsync(alt.FertigungsauftragId, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var a = await db.SperrenAsync(alt.FertigungsauftragId, ct);
        if (await SchonGebuchtAsync(k.Schluessel, ct) is { } inzwischen)
        {
            return inzwischen;
        }
        if (a?.Arbeitsgaenge.Find(x => x.Id == alt.ArbeitsgangId) is not { } g)
        {
            return NichtGefunden;
        }
        if (k.Stand is { } stand && stand != g.Version)
        {
            return Veraltet(g);
        }
        if (!Fertigungsregeln.Meldbar(a.Status))
        {
            return new(Meldebefund.Gesperrt, null, g.Version, $"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}. Es lässt sich nichts mehr ändern.", KeineFehler);
        }
        var letzte = await db.Rueckmeldungen.AsNoTracking().Where(r => r.ArbeitsgangId == g.Id && r.Art != Meldungsart.Storno && !db.Rueckmeldungen.Any(s => s.Storniert == r.Id))
            .OrderByDescending(r => r.Stand).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
        if (letzte != alt.Id)
        {
            return new(Meldebefund.Gesperrt, null, g.Version, "Zurücknehmen lässt sich immer nur die letzte Meldung des Arbeitsgangs.", KeineFehler);
        }
        var ersetzt = k.Zeilen is not null || k.DauerMin is not null;
        var richtig = (k.Zeilen ?? [.. alt.Zeilen.Select(z => new Mengenzeile(z.Topf, z.Menge, z.Grund))]).Where(z => z.Menge != 0).ToList();
        var vor = Fertigungsjson.Lies<Gangzustand>(alt.Vorstand)!;
        var war = Rueckmelderegel.Stand(alt.Zeilen.Select(z => new Mengenzeile(z.Topf, z.Menge)));
        var ohne = g.Mengen.Plus(war.Gegen());
        if (ersetzt)
        {
            if (alt.Art is not (Meldungsart.Fertig or Meldungsart.Teilmenge))
            {
                return Falsch(g.Version, "zeilen", "Diese Meldung hat keine Mengen. Sie lässt sich nur zurücknehmen.");
            }
            var (_, einwaende) = Rueckmelderegel.Pruefe(new(Gangstatus.Laeuft, Zeitphase.Fertigen, null, ohne, a.Eingang(g), false, true, true), new(alt.Art, richtig, null, Fertigungsregeln.Leer(k.Mehrgrund) ?? (alt.Begruendung is null ? null : grund)));
            var alle = new Dictionary<string, string>(einwaende);
            Grundpruefung(null, richtig, gruende, alle);
            if (alle.Count > 0)
            {
                return new(Meldebefund.Ungueltig, null, g.Version, null, alle);
            }
        }
        var neu = ersetzt ? ohne.Plus(Rueckmelderegel.Stand(richtig)) : ohne;
        if ((MehrImHalt(a, g, neu.Gut) ?? Verbraucht(a, g, neu.Gut)) is { } verbraucht)
        {
            return new(Meldebefund.Gesperrt, null, g.Version, verbraucht, KeineFehler);
        }

        var jetzt = dienst.Jetzt;
        var danach = Zustand(g);
        var r = Neu(a, g, k.Schluessel, Meldungsart.Storno, jetzt);
        (r.Storniert, r.Begruendung, r.Phase, r.ZeitVon, r.DauerMin, r.Sammelgang) = (alt.Id, grund, alt.Phase, alt.ZeitVon, -alt.DauerMin, alt.Sammelgang);
        Zeilen(r, alt.Zeilen.Select(z => new Mengenzeile(z.Topf, -z.Menge, z.Grund)));
        g.Mengen = ohne;
        g.Zeit(alt.Phase, -alt.DauerMin);
        (g.Status, g.Phase, g.LaeuftSeit, g.Geruestet) = (vor.Status, vor.Phase, vor.LaeuftSeit, vor.Geruestet);
        if (!ersetzt)
        {
            return await BuchenAsync(a, g, r, gruende, transaktion, null, ct);
        }
        Buche(a, g, r, gruende);
        var n = Neu(a, g, Guid.CreateVersion7(), alt.Art, jetzt);
        (n.Quelle, n.Phase, n.ZeitVon, n.DauerMin) = (Meldequelle.Mensch, alt.Phase ?? (k.DauerMin is null ? null : Zeitphase.Ungetrennt), alt.ZeitVon, k.DauerMin ?? alt.DauerMin);
        (n.Begruendung, n.Bemerkung, n.Person, n.Sammelgang) = (alt.Begruendung is null && k.Mehrgrund is null ? null : Fertigungsregeln.Leer(k.Mehrgrund) ?? alt.Begruendung, alt.Bemerkung, alt.Person, alt.Sammelgang);
        // Der Grund der Korrektur ist Pflicht und steht dann auch dafür.
        n.Materialgrund = alt.Materialgrund ?? (Materialfrage(a, neu.Summe, pflichtig) is null ? null : grund);
        Zeilen(n, richtig);
        g.Mengen = neu;
        g.Zeit(n.Phase, n.DauerMin);
        // Nur Menge und Zeit waren falsch; ob der Arbeitsgang läuft oder fertig ist, bleibt.
        (g.Status, g.Phase, g.LaeuftSeit, g.Geruestet) = (danach.Status, danach.Phase, danach.LaeuftSeit, danach.Geruestet);
        return await BuchenAsync(a, g, n, gruende, transaktion, null, ct);
    }

    /// <summary>Im Halt wird nichts gut gemeldet, auch nicht auf dem Umweg über Klärung oder Korrektur; aussortieren und zurücknehmen geht.</summary>
    /// <param name="ausser">Der Halt dieses Auslösers zählt nicht: Er entscheidet gerade selbst.</param>
    private static string? MehrImHalt(FertigungsauftragEintrag a, ArbeitsgangEintrag g, int gut, Objektbezug? ausser = null) =>
        gut > g.Gut && a.Halte.FindAll(h => ausser is null || (h.Modul, h.Objektart, h.Schluessel) != (ausser.Modul, ausser.Objektart, ausser.Schluessel)) is { Count: > 0 } halte
            ? $"Der Auftrag ist angehalten: {string.Join(" ", halte.Select(h => h.Grund))} Gute Stück lassen sich erst danach buchen." : null;

    /// <summary>Verschiebt Stück zwischen „in Klärung“ und den anderen Töpfen.</summary>
    /// <param name="von">Topf, aus dem die Stück kommen.</param>
    public async Task<Rueckmeldeergebnis> UmbuchenAsync(Guid schluessel, Guid arbeitsgang, Mengentopf von, Mengenzeile nach, int? stand, string? bemerkung, CancellationToken ct, Objektbezug? ausloeser = null)
    {
        if (await SchonGebuchtAsync(schluessel, ct) is { } schon)
        {
            return schon;
        }
        var gruende = (await dienst.GruendeAsync(ct)).Where(g => !g.Gesperrt).ToDictionary(g => g.Schluessel, StringComparer.Ordinal);
        if (await db.Arbeitsgaenge.AsNoTracking().Where(x => x.Id == arbeitsgang).Select(x => (Guid?)x.FertigungsauftragId).FirstOrDefaultAsync(ct) is not { } auftrag)
        {
            return NichtGefunden;
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var a = await db.SperrenAsync(auftrag, ct);
        if (await SchonGebuchtAsync(schluessel, ct) is { } inzwischen)
        {
            return inzwischen;
        }
        if (a?.Arbeitsgaenge.Find(x => x.Id == arbeitsgang) is not { } g)
        {
            return NichtGefunden;
        }
        if (stand is { } s && s != g.Version)
        {
            return Veraltet(g);
        }
        if (!Fertigungsregeln.Meldbar(a.Status))
        {
            return new(Meldebefund.Gesperrt, null, g.Version, $"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}.", KeineFehler);
        }
        var da = von == Mengentopf.Klaerung ? g.Klaerung : g.Gut;
        var fehler = new Dictionary<string, string>();
        if (nach.Menge < 1 || nach.Menge > da)
        {
            fehler["menge"] = da == 0 ? $"Es ist nichts {Fertigungsregeln.Text(von)}." : $"Zwischen 1 und {da} Stück.";
        }
        if (nach.Topf == von || !Enum.IsDefined(nach.Topf))
        {
            fehler["topf"] = "Bitte wählen, was mit den Stück geschieht.";
        }
        else if (Fertigungsregeln.Grundart(nach.Topf) is { } art && !(nach.Grund is { } grund && gruende.TryGetValue(grund, out var gewaehlt) && gewaehlt.Art == art))
        {
            fehler["grund"] = "Bitte den Grund wählen.";
        }
        if (fehler.Count > 0)
        {
            return new(Meldebefund.Ungueltig, null, g.Version, null, fehler);
        }
        // Aus der Klärung verschwinden die Stück mit dem Grund, unter dem sie dort stehen; der älteste zuerst.
        List<Mengenzeile> zeilen = [new(nach.Topf, nach.Menge, nach.Topf == Mengentopf.Gut ? null : nach.Grund)];
        if (von == Mengentopf.Klaerung)
        {
            zeilen.AddRange(await AusKlaerungAsync(g.Id, nach.Menge, ct));
        }
        else
        {
            zeilen.Add(new(von, -nach.Menge));
        }
        var neu = g.Mengen.Plus(Rueckmelderegel.Stand(zeilen));
        if ((MehrImHalt(a, g, neu.Gut, ausloeser) ?? Verbraucht(a, g, neu.Gut)) is { } verbraucht)
        {
            return new(Meldebefund.Gesperrt, null, g.Version, verbraucht, KeineFehler);
        }
        var r = Neu(a, g, schluessel, Meldungsart.Klaerung, dienst.Jetzt);
        r.Bemerkung = Fertigungsregeln.Leer(bemerkung);
        Zeilen(r, zeilen);
        g.Mengen = neu;
        return await BuchenAsync(a, g, r, gruende, transaktion, null, ct);
    }

    private async Task<List<Mengenzeile>> AusKlaerungAsync(Guid arbeitsgang, int menge, CancellationToken ct)
    {
        var offen = await db.Rueckmeldungen.AsNoTracking().Where(r => r.ArbeitsgangId == arbeitsgang).OrderBy(r => r.Stand).SelectMany(r => r.Zeilen.Where(z => z.Topf == Mengentopf.Klaerung), (r, z) => new { r.Stand, z.Grund, z.Menge }).ToListAsync(ct);
        List<Mengenzeile> zeilen = [];
        foreach (var g in offen.GroupBy(z => z.Grund).Select(g => new { g.Key, Menge = g.Sum(z => z.Menge), Ab = g.Min(z => z.Stand) }).Where(g => g.Menge > 0).OrderBy(g => g.Ab))
        {
            var teil = Math.Min(menge, g.Menge);
            if (teil > 0)
            {
                zeilen.Add(new(Mengentopf.Klaerung, -teil, g.Key));
                menge -= teil;
            }
        }
        return zeilen;
    }

    // ---- Material ----

    /// <summary>Nummer für das Fertigungslos, wenn der Auftrag noch keines hat und das Teil chargenpflichtig ist, und welche Materialien eine Charge brauchen. Eine Nummer, die dann doch niemand nimmt, bleibt eine Lücke.</summary>
    private async Task<(string? Losnummer, IReadOnlySet<string> Pflichtig)> ChargenpflichtAsync(Guid auftrag, CancellationToken ct)
    {
        var a = await db.Fertigungsauftraege.AsNoTracking().Include(x => x.Material).FirstAsync(x => x.Id == auftrag, ct);
        var pflichtig = (await dienst.ArtikelAsync(a, ct)).Values.Where(x => x.Chargenpflichtig).Select(x => x.Nummer).ToHashSet(StringComparer.Ordinal);
        var neu = a.Fertigungslos is null && Fertigungsregeln.Meldbar(a.Status) && a.Artikel is { } teil && pflichtig.Contains(teil);
        return (neu && dienste.GetService<IChargen>() is { } chargen ? await chargen.NummerAsync(ct) : null, pflichtig);
    }

    /// <summary>Chargenpflichtige Materialien, denen noch keine Charge zugeordnet ist.</summary>
    public static IReadOnlyList<MaterialEintrag> OhneCharge(FertigungsauftragEintrag a, IReadOnlySet<string> pflichtig) =>
        [.. a.Material.Where(m => m.Artikel is { } nummer && pflichtig.Contains(nummer) && Materialdienst.NettoKg(a, m.Id) <= Materialregel.RundungKg).OrderBy(m => m.Zeile)];

    /// <summary>
    /// Stück gibt es, gleich an welchem Arbeitsgang, erst, wenn feststeht, woraus sie sind; starten darf man schon. „Fertig“ wartet auf die Aufkleber der Reste. Ein Auftrag, an dem schon Stück gemeldet waren, bevor es die Zuordnung gab oder im Übergang (OCO1), läuft ohne sie weiter.
    /// </summary>
    private static string? Materialsperre(FertigungsauftragEintrag a, Meldungsart art, Mengenstand gebucht, IReadOnlySet<string> pflichtig)
    {
        if (gebucht.Summe > 0 && !OhneChargeBegonnen(a) && OhneCharge(a, pflichtig) is [var m, ..])
        {
            return $"Welche Charge ist im Einsatz? {m.Bezeichnung} ist chargenpflichtig. Bitte zuerst den Aufkleber am Material scannen. Hat es noch keinen, bitte der Arbeitsvorbereitung melden: Charge in MSC1 anlegen, in der Einführung geht es befristet ohne (OCO1).";
        }
        return art == Meldungsart.Fertig ? OhneAufkleber(a) : null;
    }

    /// <summary>
    /// Bringt die Meldung mehr Stück in den Auftrag, als Material zugeordnet ist? Was über die geplante Menge geht, fragt schon der Grund für die Mehrmenge; Material ganz ohne Charge behandelt <see cref="Materialsperre"/>.
    /// </summary>
    /// <param name="danach">Stück des Arbeitsgangs nach der Meldung. Ein späterer Arbeitsgang fragt nicht noch einmal.</param>
    private static string? Materialfrage(FertigungsauftragEintrag a, int danach, IReadOnlySet<string> pflichtig) =>
        Math.Min(danach, a.Fertigungsmenge) is var stueck && stueck > a.Arbeitsgaenge.Select(g => g.Mengen.Summe).DefaultIfEmpty().Max() ? Knapp(a, stueck, pflichtig) : null;

    /// <summary>„Rundstahl ist nur für 10 von 30 Stück zugeordnet.“; null, wenn das zugeordnete Material reicht.</summary>
    public static string? Knapp(FertigungsauftragEintrag a, int stueck, IReadOnlySet<string> pflichtig)
    {
        foreach (var m in a.Material.Where(m => m.Artikel is { } nummer && pflichtig.Contains(nummer) && Materialdienst.NettoKg(a, m.Id) > Materialregel.RundungKg).OrderBy(m => m.Zeile))
        {
            var gebucht = a.Gebucht.Where(e => e.MaterialId == m.Id).ToList();
            var einsatz = gebucht.FindAll(e => e.Art == Materialbuchung.Einsatz);
            var einheit = Materialdienst.Soll(m, stueck).Einheit;
            var gedeckt = Materialregel.Gedeckt(n => Materialdienst.Soll(m, n), stueck, einsatz.TrueForAll(e => string.Equals(e.Einheit, einheit, StringComparison.OrdinalIgnoreCase)) ? einsatz.Sum(e => e.Menge) : null, einsatz.Sum(e => e.MasseKg), gebucht.Sum(e => e.AbzugKg));
            if (gedeckt < stueck)
            {
                return $"{m.Bezeichnung} ist nur für {gedeckt} von {stueck} Stück zugeordnet.";
            }
        }
        return null;
    }

    /// <summary>Stück gemeldet, bevor irgendein Material zugeordnet war: aus der Zeit vor der Zuordnung oder aus dem Übergang.</summary>
    public static bool OhneChargeBegonnen(FertigungsauftragEintrag a) => a.Einsaetze.Count == 0 && a.Arbeitsgaenge.Exists(g => g.Mengen.Summe > 0);

    private static string? OhneAufkleber(FertigungsauftragEintrag a) => a.OhneAufkleber is [var rest, ..] ? $"Reststück {rest} hat noch keinen Aufkleber. Bitte drucken und anbringen." : null;

    // ---- gemeinsame Teile ----

    private static Rueckmeldeergebnis NichtGefunden { get; } = new(Meldebefund.NichtGefunden, null, null, "Diesen Arbeitsgang gibt es nicht.", KeineFehler);

    private static Rueckmeldeergebnis Falsch(int? stand, string feld, string text) => new(Meldebefund.Ungueltig, null, stand, null, new Dictionary<string, string> { [feld] = text });

    private static Rueckmeldeergebnis Veraltet(ArbeitsgangEintrag g) => new(Meldebefund.Veraltet, null, g.Version, "Zu diesem Arbeitsgang ist inzwischen etwas gemeldet worden. Bitte die neuen Angaben prüfen.", KeineFehler);

    private static Gangzustand Zustand(ArbeitsgangEintrag g) => new(g.Status, g.Phase, g.LaeuftSeit, g.Geruestet);

    private async Task<Rueckmeldeergebnis?> SchonGebuchtAsync(Guid schluessel, CancellationToken ct) =>
        await (from r in db.Rueckmeldungen.AsNoTracking() where r.Schluessel == schluessel join g in db.Arbeitsgaenge on r.ArbeitsgangId equals g.Id select new { r.Id, g.Version }).FirstOrDefaultAsync(ct) is { } da
            ? new(Meldebefund.Schongebucht, da.Id, da.Version, null, KeineFehler) : null;

    private static Dictionary<string, string> Eingaben(Rueckmeldeauftrag m)
    {
        var fehler = new Dictionary<string, string>();
        if (m.Schluessel == Guid.Empty)
        {
            fehler["schluessel"] = "Der Schlüssel der Meldung fehlt.";
        }
        if (!Enum.IsDefined(m.Art) || !Enum.IsDefined(m.Quelle))
        {
            fehler[Rueckmelderegel.Vorgang] = "Diese Meldung gibt es nicht.";
        }
        if (m.Bemerkung?.Length > Fertigungsregeln.BemerkungMaxLaenge || m.Mehrgrund?.Length > Fertigungsregeln.GrundMaxLaenge || m.Materialgrund?.Length > Fertigungsregeln.GrundMaxLaenge || m.Person?.Length > Fertigungsregeln.NameMaxLaenge || m.Zeilen?.Count > 50)
        {
            fehler["bemerkung"] = "Der Text ist zu lang.";
        }
        return fehler;
    }

    /// <summary>Unterbrechen und Störung melden geht immer, sonst liefe die Zeit am angehaltenen Auftrag weiter.</summary>
    private static string? Gesperrt(FertigungsauftragEintrag a, Rueckmeldeauftrag m) =>
        !Fertigungsregeln.Meldbar(a.Status) ? $"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}{(a.Status == Fertigungsstatus.Angelegt ? " und noch nicht freigegeben" : "")}."
        : a.Halte.Count > 0 && m.Art is not (Meldungsart.Unterbrechung or Meldungsart.Stoerung) ? $"Der Auftrag ist angehalten: {string.Join(" ", a.Halte.Select(h => h.Grund))}"
        : m.Karte is { } nummer ? Kartenbefund(a, nummer) : null;

    /// <summary>Warum eine gescannte Karte nicht gilt; null = sie gilt.</summary>
    public static string? Kartenbefund(FertigungsauftragEintrag a, int nummer) =>
        a.Karten.Find(k => k.Nummer == nummer) is not { } karte ? "Diese Karte gibt es zum Auftrag nicht."
        : karte.ErsetztAm is null ? null
        : a.Karten.Exists(k => k.ErsetztAm is null) ? "Karte ungültig: Sie ist durch eine neue ersetzt." : "Karte ungültig: Am Auftrag hat sich etwas geändert. Die Arbeitsvorbereitung druckt eine neue.";

    private static void Grundpruefung(Rueckmeldeauftrag? m, List<Mengenzeile> zeilen, Dictionary<string, Grund> gruende, Dictionary<string, string> fehler)
    {
        for (var i = 0; i < zeilen.Count; i++)
        {
            if (zeilen[i] is { Topf: not Mengentopf.Gut, Grund: { } grund } z && (!gruende.TryGetValue(grund, out var g) || g.Art != Fertigungsregeln.Grundart(z.Topf)))
            {
                fehler[$"zeilen[{i}].grund"] = "Diesen Grund gibt es nicht mehr. Bitte neu wählen.";
            }
        }
        if (m is { Art: Meldungsart.Unterbrechung or Meldungsart.Stoerung } && Fertigungsregeln.Leer(m.Grund) is { } s
            && (!gruende.TryGetValue(s, out var gewaehlt) || gewaehlt.Art != (m.Art == Meldungsart.Stoerung ? Grundart.Stoerung : Grundart.Unterbrechung)))
        {
            fehler["grund"] = "Diesen Grund gibt es nicht mehr. Bitte neu wählen.";
        }
    }

    /// <summary>Der folgende Arbeitsgang hat die Stück schon bearbeitet; sie lassen sich davor nicht mehr wegnehmen.</summary>
    private static string? Verbraucht(FertigungsauftragEintrag a, ArbeitsgangEintrag g, int gut) =>
        gut < g.Gut && a.Nachher(g) is { } n && n.Mengen.Summe > gut && n.Mengen.Summe <= g.Gut ? $"Arbeitsgang {n.Nummer} hat davon schon {n.Mengen.Summe} Stück gemeldet. Bitte dort zuerst zurücknehmen." : null;

    private static Meldelage Lage(FertigungsauftragEintrag a, ArbeitsgangEintrag g, int gutNeu) => new(a.Nummer, g.Id, g.Nummer, g.Arbeitsplatz, a.Artikel, a.ArtikelIndex, a.Fertigungsmenge, g.Mengen, gutNeu);

    private async Task<string?> SperreAsync(Meldungsart art, Meldelage lage, CancellationToken ct)
    {
        List<Sperrpunkt> punkte = [];
        if (art == Meldungsart.Start)
        {
            punkte.Add(Sperrpunkt.VorStart);
        }
        if (lage.GutNeu > 0 && lage.Mengen.Gut + lage.GutNeu > 1)
        {
            punkte.Add(Sperrpunkt.VorSerie);
        }
        if (art == Meldungsart.Fertig)
        {
            punkte.Add(Sperrpunkt.VorFertig);
        }
        return await SperreAsync(punkte, lage, ct);
    }

    private async Task<string?> SperreAsync(List<Sperrpunkt> punkte, Meldelage lage, CancellationToken ct)
    {
        foreach (var sperre in dienste.GetServices<IRueckmeldesperre>())
        {
            foreach (var punkt in punkte)
            {
                if (await sperre.GrundAsync(punkt, lage, ct) is { } grund)
                {
                    return grund;
                }
            }
        }
        return null;
    }

    /// <summary>Fehlt noch ein Aufkleber oder, weil die Zuordnung zurückgenommen wurde, die Charge, oder hat ein anderes Modul etwas gegen den Abschluss?</summary>
    public async Task<string?> AbschlusssperreAsync(FertigungsauftragEintrag a, CancellationToken ct) => OhneAufkleber(a) ?? await HerkunftFehltAsync(a, ct) ?? (a.Letzter is { } g ? await SperreAsync([Sperrpunkt.VorAbschluss], Lage(a, g, 0), ct) : null);

    private async Task<string?> HerkunftFehltAsync(FertigungsauftragEintrag a, CancellationToken ct) =>
        !OhneChargeBegonnen(a) && a.Arbeitsgaenge.Exists(g => g.Mengen.Summe > 0) && await dienst.UebergangAsync(ct) is null
        && OhneCharge(a, (await dienst.ArtikelAsync(a, ct)).Values.Where(x => x.Chargenpflichtig).Select(x => x.Nummer).ToHashSet(StringComparer.Ordinal)) is [var m, ..]
            ? $"Aus welcher Charge sind die Teile? {m.Bezeichnung} ist chargenpflichtig und keiner Charge zugeordnet. Bitte in CO11 zuordnen." : null;

    /// <summary>Zusätzliche Felder der anderen Module für die nächste Meldung.</summary>
    public async Task<IReadOnlyList<Maskenfeld>> MaskenfelderAsync(FertigungsauftragEintrag a, ArbeitsgangEintrag g, Meldungsart art, CancellationToken ct)
    {
        List<Maskenfeld> felder = [];
        foreach (var m in dienste.GetServices<IRueckmeldemaske>())
        {
            felder.AddRange(await m.FelderAsync(Lage(a, g, 0), art, ct));
        }
        return felder;
    }

    private static async Task<Dictionary<string, string>> MaskenfehlerAsync(List<IRueckmeldemaske> masken, Meldelage lage, Rueckmeldeauftrag meldung, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        foreach (var maske in masken)
        {
            foreach (var feld in (await maske.FelderAsync(lage, meldung.Art, ct)).Where(f => f.Pflicht))
            {
                for (var teil = 1; teil <= Math.Max(1, feld.JeTeil); teil++)
                {
                    if (meldung.Angaben?.Any(w => w.Schluessel == feld.Schluessel && w.Teil == teil && !string.IsNullOrWhiteSpace(w.Wert)) != true)
                    {
                        fehler[feld.Schluessel] = $"„{feld.Bezeichnung}“ fehlt noch.";
                    }
                }
            }
        }
        return fehler;
    }

    private async Task<IReadOnlyList<Arbeitsfenster>> FensterAsync(string platz, DateTimeOffset seit, DateTimeOffset jetzt, CancellationToken ct)
    {
        if (dienste.GetService<ISchichtzeiten>() is not { } schichten)
        {
            return [];
        }
        // Ein Tag Rand auf beiden Seiten: Nachtschichten beginnen am Vortag.
        var von = seit < jetzt.AddDays(-SchichttageMax) ? jetzt.AddDays(-SchichttageMax) : seit;
        return [.. (await schichten.FensterAsync(platz, Betriebsuhr.Tag(von).AddDays(-1), Betriebsuhr.Tag(jetzt).AddDays(1), ct))
            .Select(f => new Arbeitsfenster(f.Beginn, f.Ende, f.PauseBeginn, f.PauseEnde))];
    }

    private RueckmeldungEintrag Neu(FertigungsauftragEintrag a, ArbeitsgangEintrag g, Guid schluessel, Meldungsart art, DateTimeOffset jetzt) => new()
    {
        Id = Guid.CreateVersion7(),
        Schluessel = schluessel,
        FertigungsauftragId = a.Id,
        ArbeitsgangId = g.Id,
        Stand = g.Version + 1,
        Art = art,
        Zeit = jetzt,
        Melder = benutzer.Name,
        Vorstand = Fertigungsjson.Schreibe(Zustand(g)),
    };

    private static void Zeilen(RueckmeldungEintrag r, IEnumerable<Mengenzeile> zeilen) =>
        r.Zeilen.AddRange(zeilen.Where(z => z.Menge != 0).Select(z => new RueckmeldezeileEintrag { Id = Guid.CreateVersion7(), RueckmeldungId = r.Id, Topf = z.Topf, Menge = z.Menge, Grund = z.Topf == Mengentopf.Gut ? null : z.Grund }));

    /// <summary>Alles, was auf eine Buchung folgt, steht hier: Status des Auftrags und die Ereignisse für andere Module.</summary>
    private void Buche(FertigungsauftragEintrag a, ArbeitsgangEintrag g, RueckmeldungEintrag r, Dictionary<string, Grund> gruende)
    {
        g.Version++;
        db.Rueckmeldungen.Add(r);
        var gebucht = Rueckmelderegel.Stand(r.Zeilen.Select(z => new Mengenzeile(z.Topf, z.Menge)));
        db.Veroeffentlichen(new ArbeitsgangGemeldet(r.Id, r.Art, r.Storniert, a.Nummer, g.Id, g.Nummer, g.Arbeitsplatz, a.Artikel, a.ArtikelIndex, gebucht, g.Mengen, r.Phase, r.DauerMin, r.Quelle, a.Fertigungslos, r.Sammelgang, r.Grund));
        var schlecht = r.Zeilen.Where(z => z.Topf != Mengentopf.Gut).Select(z => new Ausschusszeile(z.Topf, z.Grund ?? "", gruende.GetValueOrDefault(z.Grund ?? "")?.Bezeichnung ?? z.Grund ?? "", z.Menge)).ToList();
        if (schlecht.Count > 0)
        {
            db.Veroeffentlichen(new AusschussGemeldet(r.Id, a.Nummer, g.Id, g.Nummer, g.Arbeitsplatz, a.Artikel, a.ArtikelIndex, schlecht, a.Fertigungslos, r.Sammelgang, r.Schluessel, r.Storniert));
        }
    }

    private async Task<Rueckmeldeergebnis> BuchenAsync(FertigungsauftragEintrag a, ArbeitsgangEintrag g, RueckmeldungEintrag r, Dictionary<string, Grund> gruende, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaktion, Func<Task>? danach, CancellationToken ct)
    {
        Buche(a, g, r, gruende);
        var vorher = a.Status;
        a.Status = Fertigungsregeln.Status(vorher, a.Folge.Select(x => x.Status));
        a.GeaendertAm = r.Zeit;
        a.Version++;
        a.AbgleichOffen |= a.Fertigungslos is not null && g.Id == a.Letzter?.Id;
        if (a.Status == Fertigungsstatus.Fertig && (vorher != Fertigungsstatus.Fertig || g.Id == a.Letzter!.Id))
        {
            var m = a.Letzter!.Mengen;
            db.Veroeffentlichen(new FertigungsauftragFertig(a.Nummer, a.Art, a.Artikel, a.ArtikelIndex, a.Menge, m, a.Auftrag, a.Auftragsposition, a.Einteilung));
        }
        try
        {
            await db.SaveChangesAsync(ct);
            if (danach is not null)
            {
                await danach();
            }
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            // Zwei Aufträge mit demselben Schlüssel: Die Sperre greift je Auftrag, der eindeutige Index über alle.
            await transaktion.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return await SchonGebuchtAsync(r.Schluessel, ct) ?? throw new InvalidOperationException("Die Rückmeldung ließ sich nicht buchen.", ex);
        }
        var ergebnis = new Rueckmeldeergebnis(Meldebefund.Gebucht, r.Id, g.Version, null, KeineFehler);
        if (a.AbgleichOffen)
        {
            await abgleich.VersuchenAsync(a.Id);
        }
        return ergebnis;
    }
}

/// <summary>Vertrag <see cref="IFertigungshalt"/>, zugleich der Halt von Hand.</summary>
internal sealed class Haltdienst(FertigungDbContext db, Fertigungsdienst dienst, Rueckmeldedienst meldungen) : IFertigungshalt
{
    /// <summary>Auslöser für den Halt, den ein Mensch am Auftrag setzt.</summary>
    public static Objektbezug VonHand(string nummer) => new(FertigungModule.Kennung, FertigungsauftragEintrag.Objektart, nummer);

    /// <summary>Auslöser für den Halt nach dem Umstellen auf einen neuen Index: Er endet, sobald neue Karten da sind.</summary>
    public static Objektbezug NeueKarte(string nummer) => new(FertigungModule.Kennung, "Karte", nummer);

    /// <summary>Setzt, ersetzt oder löst (<paramref name="grund"/> null) den Halt eines Auslösers; false = schon so.</summary>
    public static bool Aendern(FertigungDbContext db, FertigungsauftragEintrag a, Objektbezug ausloeser, string? grund, DateTimeOffset jetzt)
    {
        var da = a.Halte.Find(h => (h.Modul, h.Objektart, h.Schluessel) == (ausloeser.Modul, ausloeser.Objektart, ausloeser.Schluessel));
        if (da?.Grund == grund)
        {
            return false;
        }
        if (grund is null)
        {
            a.Halte.Remove(da!);
            db.Remove(da!);
        }
        else if (da is not null)
        {
            da.Grund = grund;
        }
        else
        {
            a.Halte.Add(new() { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Modul = ausloeser.Modul, Objektart = ausloeser.Objektart, Schluessel = ausloeser.Schluessel, Grund = grund, Seit = jetzt });
        }
        return true;
    }

    public Task<Haltbefund> SetzenAsync(string nummer, Objektbezug ausloeser, string grund, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(grund);
        return SchreibenAsync(nummer, ausloeser, Fertigungsdienst.Kurz(grund.Trim(), Fertigungsregeln.GrundMaxLaenge), ct);
    }

    public Task<Haltbefund> AufhebenAsync(string nummer, Objektbezug ausloeser, CancellationToken ct = default) => SchreibenAsync(nummer, ausloeser, null, ct);

    public Task<Rueckmeldeergebnis> InKlaerungAsync(Guid schluessel, Guid arbeitsgang, int menge, string grund, Objektbezug ausloeser, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ausloeser);
        return meldungen.UmbuchenAsync(schluessel, arbeitsgang, Mengentopf.Gut, new(Mengentopf.Klaerung, menge, grund), null, $"{ausloeser.Objektart} {ausloeser.Schluessel}", ct);
    }

    public Task<Rueckmeldeergebnis> KlaerenAsync(Guid schluessel, Guid arbeitsgang, Mengenzeile entscheidung, Objektbezug? ausloeser = null, CancellationToken ct = default) =>
        meldungen.UmbuchenAsync(schluessel, arbeitsgang, Mengentopf.Klaerung, entscheidung, null, ausloeser is null ? null : $"{ausloeser.Objektart} {ausloeser.Schluessel}", ct, ausloeser);

    private async Task<Haltbefund> SchreibenAsync(string nummer, Objektbezug ausloeser, string? grund, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ausloeser);
        if (await db.Fertigungsauftraege.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct) is not { } id)
        {
            return Haltbefund.NichtGefunden;
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var a = (await db.SperrenAsync(id, ct))!;
        if (!Fertigungsregeln.Offen(a.Status))
        {
            return Haltbefund.Erledigt;
        }
        if (!Aendern(db, a, ausloeser, grund, dienst.Jetzt))
        {
            return Haltbefund.Unveraendert;
        }
        a.Version++;
        a.GeaendertAm = dienst.Jetzt;
        dienst.GeaendertMelden(a);
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
        return grund is null ? Haltbefund.Aufgehoben : Haltbefund.Gesetzt;
    }
}
