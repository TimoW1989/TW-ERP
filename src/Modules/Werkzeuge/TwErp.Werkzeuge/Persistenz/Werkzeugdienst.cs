using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Klassen, Lagerorte, Buchungen und die Ausgabe der Komponente. Jede Buchung läuft unter der Zeilensperre ihrer Komponente.</summary>
internal sealed class Werkzeugdienst(WerkzeugeDbContext db, IAktuellerBenutzer benutzer, IBerechtigungen rechte, TimeProvider zeit, IServiceProvider dienste, IBetriebskalender? kalender = null)
{
    public const string Was = "Komponente";

    /// <summary>Kürzer sagt der Verbrauch noch nichts aus.</summary>
    private const int VerbrauchMindestens = 10;

    private IReadOnlyList<Werkzeugklasse>? _klassen;
    private EinstellungEintrag? _einstellung;

    public DateTimeOffset Jetzt => zeit.GetUtcNow();

    public DateOnly Heute => DateOnly.FromDateTime(zeit.GetLocalNow().DateTime);

    public string Benutzer => benutzer.Name;

    public async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => _einstellung ??= await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    public async Task<IReadOnlyList<Werkzeugklasse>> KlassenAsync(CancellationToken ct) => _klassen ??= Klassenkatalog.Mit((await db.Klassen.AsNoTracking().ToListAsync(ct)).Select(Klasse));

    public async Task<Werkzeugklasse> KlasseAsync(string schluessel, CancellationToken ct) => (await KlassenAsync(ct)).FirstOrDefault(k => k.Schluessel == schluessel) ?? new(schluessel, schluessel, Werkzeugart.Sonstiges, []);

    public static Werkzeugklasse Klasse(KlasseEintrag k) => new(k.Schluessel, k.Bezeichnung, k.Art, JsonSerializer.Deserialize<List<Merkmal>>(k.Merkmale, JsonSerializerOptions.Web) ?? [], k.Standgroessenart, k.Standgroesse, k.Gesperrt);

    /// <summary>Weg der genannten Lagerorte.</summary>
    public async Task<Dictionary<Guid, string>> OrteAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var gesucht = ids.Distinct().ToList();
        return gesucht.Count == 0 ? [] : await db.Lagerorte.AsNoTracking().Where(l => gesucht.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Pfad, ct);
    }

    /// <summary>Bestand mehrerer Komponenten, je Komponente nach Zustand und Lagerort.</summary>
    public async Task<ILookup<Guid, Bestandszeile>> BestandAsync(IReadOnlyCollection<Guid> komponenten, CancellationToken ct) =>
        (await db.Bestaende.AsNoTracking().Where(b => komponenten.Contains(b.KomponenteId)).Join(db.Lagerorte, b => b.LagerortId, l => l.Id, (b, l) => new { b.KomponenteId, b.LagerortId, l.Pfad, b.Zustand, b.Menge }).ToListAsync(ct))
            .OrderBy(b => b.Zustand).ThenBy(b => b.Pfad, Natuerlich.Vergleich).ToLookup(b => b.KomponenteId, b => new Bestandszeile(b.LagerortId, b.Pfad, b.Zustand, b.Menge));

    /// <summary>
    /// Sperrt die Komponente, prüft den gesehenen Stand, ändert und sichert. Was andere Module oder der Nummernkreis liefern, holt der Aufrufer vorher: Die Transaktion braucht so keine zweite Verbindung.
    /// </summary>
    /// <param name="version">null: ohne Vergleich.</param>
    /// <param name="tun">Liefert eine Ablehnung oder null.</param>
    public async Task<(IResult? Problem, KomponenteEintrag? Komponente)> SchreibenAsync(string nummer, int? version, Func<KomponenteEintrag, IResult?> tun, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.SperrenAsync(nummer, ct) is not { } k)
        {
            return (Antworten.NichtGefunden(Was, nummer), null);
        }
        if (version is { } v && v != k.Version)
        {
            return (Antworten.Konflikt(Was, k.Version), null);
        }
        var vorher = Vorschlag(k);
        if (tun(k) is { } abgelehnt)
        {
            return (abgelehnt, null);
        }
        Antworten.NaechsteVersion(db, k, k.Version);
        k.GeaendertAm = Jetzt;
        MeldebestandMelden(k, vorher);
        if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
        {
            return (problem, null);
        }
        await transaktion.CommitAsync(ct);
        return (null, k);
    }

    // ---- Buchen ----

    /// <summary>Bucht einmal; dieselbe Buchung noch einmal gesendet ändert nichts und gilt als gelungen.</summary>
    public async Task<IResult?> BuchenAsync(string nummer, Buchungseingabe e, CancellationToken ct)
    {
        if (e.Schluessel is not { } schluessel || schluessel == Guid.Empty)
        {
            return Antworten.Ungueltig("Buchung", "schluessel", "Der Schlüssel der Buchung fehlt.");
        }
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            return Antworten.Ungueltig("Buchung", "art", "Bitte antippen, was gebucht wird.");
        }
        if (Werkzeugregeln.Leer(e.Bemerkung)?.Length > Werkzeugregeln.BemerkungMaxLaenge)
        {
            return Antworten.Ungueltig("Buchung", "bemerkung", $"Höchstens {Werkzeugregeln.BemerkungMaxLaenge} Zeichen.");
        }
        if (Bezugsfehler(e.Bezug) is { } unvollstaendig)
        {
            return unvollstaendig;
        }
        if (await EndeAsync(e.Bezug, schluessel, ct) is { } beendet)
        {
            return beendet;
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.SperrenAsync(nummer, ct) is not { } k)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (await db.Buchungen.AsNoTracking().FirstOrDefaultAsync(x => x.Schluessel == schluessel, ct) is { } schon)
        {
            return schon.KomponenteId == k.Id && schon.Art == art ? null : Antworten.InVerwendung("Buchung", "Unter diesem Schlüssel ist schon etwas anderes gebucht.", "nicht möglich");
        }
        if (art == Buchungsart.Zugang && k.Gesperrt)
        {
            return Antworten.InVerwendung(Was, "Die Komponente ist gesperrt und nimmt keinen Zugang mehr an.", "ist gesperrt");
        }
        var (ortFeld, ortFehler) = await OrtePruefenAsync(e, art, ct);
        if (ortFehler is not null)
        {
            return Antworten.Ungueltig("Buchung", ortFeld!, ortFehler);
        }
        var bestand = await db.Bestaende.Where(x => x.KomponenteId == k.Id).ToListAsync(ct);
        Bestandsplatz? von = e.VonLagerortId is { } v ? new(v, e.VonZustand ?? Bestandszustand.Neu) : null;
        Bestandsplatz? nach = e.NachLagerortId is { } n ? new(n, e.NachZustand ?? (art == Buchungsart.Rueckgabe ? Bestandszustand.Gebraucht : Bestandszustand.Neu)) : null;
        var (bewegung, feld, fehler) = Buchungsregeln.Bewegung(art, e.Menge ?? -1, von, nach, nach is { } p ? Am(bestand, p)?.Menge ?? 0 : 0);
        if (bewegung is null)
        {
            return Antworten.Ungueltig("Buchung", feld!, fehler!);
        }
        if (bewegung.Von is { } aus && (Am(bestand, aus)?.Menge ?? 0) is var da && da < bewegung.Menge)
        {
            return Antworten.Ungueltig("Buchung", "menge", da == 0 ? $"Dort liegt keines ({Werkzeugregeln.Text(aus.Zustand)}). Stimmt der Schrank nicht, bitte zählen." : $"Dort liegen nur {da} ({Werkzeugregeln.Text(aus.Zustand)}).");
        }
        if (nach is { } ziel && (Am(bestand, ziel)?.Menge ?? 0) + (long)bewegung.Menge > Werkzeugregeln.MengeMax)
        {
            return Antworten.Ungueltig("Buchung", "menge", $"Mehr als {Werkzeugregeln.MengeMax:#,0} an einem Platz geht nicht.");
        }
        var vonBestellung = art == Buchungsart.Zugang ? Math.Min(k.Bestellt, bewegung.Menge) : 0;
        Eintragen(k, bestand, art, bewegung, schluessel, Buchungsregeln.Verbrauch(art, bewegung), vonBestellung, Werkzeugregeln.Leer(e.Bemerkung), e.Bezug, null);
        return await SichernAsync(transaktion, "Buchung", ct);
    }

    internal static IResult? Bezugsfehler(Bezugseingabe? b) =>
        b is null || (Werkzeugregeln.Leer(b.Modul) is { Length: <= 50 } && Werkzeugregeln.Leer(b.Objektart) is { Length: <= 50 } && Werkzeugregeln.Leer(b.Schluessel) is { Length: <= 100 }) ? null
            : Antworten.Ungueltig("Buchung", "bezug", "Ein Bezug braucht Modul, Objektart und Schlüssel.");

    /// <summary>
    /// Eine Karte bleibt in der Werkzeugausgabe stehen, auch wenn der Arbeitsgang längst fertig ist. 400 mit <c>warnungen</c>: Der Benutzer sieht noch einmal hin und schickt die Buchung dann mit <see cref="Bezugseingabe.TrotzEnde"/>. Gefragt wird vor der Transaktion: Sie braucht so keine zweite Verbindung.
    /// </summary>
    internal async Task<IResult?> EndeAsync(Bezugseingabe? bezug, Guid schluessel, CancellationToken ct)
    {
        if (bezug is null or { TrotzEnde: true })
        {
            return null;
        }
        var gesucht = new Objektbezug(bezug.Modul!, bezug.Objektart!, bezug.Schluessel!);
        foreach (var quelle in dienste.GetServices<IRuestauftraege>())
        {
            if (await quelle.FindeAsync(gesucht.Schluessel, null, ct) is { Beendet: true } a && a.Bezug == gesucht)
            {
                // Schon gebucht, nur die Antwort kam nicht an: Danach fragt niemand mehr.
                return await db.Buchungen.AnyAsync(b => b.Schluessel == schluessel, ct) || await db.Exemplarbewegungen.AnyAsync(b => b.Schluessel == schluessel, ct) ? null
                    : Results.Problem($"{a.Beleg} ist schon beendet.", statusCode: StatusCodes.Status400BadRequest, title: "Arbeitsgang ist beendet", extensions: new Dictionary<string, object?> { ["warnungen"] = new[] { new Beendetwarnung("beendet", a.Beleg) } });
            }
        }
        return null;
    }

    private sealed record Beendetwarnung(string Art, string Beleg);

    /// <summary>Klartext und Sprung zu den Belegen; was der Benutzer nicht sehen darf, fehlt.</summary>
    public async Task<Dictionary<Bezugseingabe, Bezugsanzeige>> BezuegeAsync(IEnumerable<Bezugseingabe?> bezuege, CancellationToken ct)
    {
        var ergebnis = new Dictionary<Bezugseingabe, Bezugsanzeige>();
        foreach (var g in bezuege.OfType<Bezugseingabe>().Distinct().GroupBy(b => (b.Modul, b.Objektart)))
        {
            if (dienste.GetServices<IObjektbezugAufloeser>().FirstOrDefault(a => a.Modul == g.Key.Modul) is { } aufloeser)
            {
                var anzeigen = await aufloeser.AufloesenAsync(g.Key.Objektart!, [.. g.Select(b => b.Schluessel!)], ct);
                foreach (var b in g.Where(b => anzeigen.ContainsKey(b.Schluessel!)))
                {
                    ergebnis[b] = new(anzeigen[b.Schluessel!].Bezeichnung, anzeigen[b.Schluessel!].Transaktion);
                }
            }
        }
        return ergebnis;
    }

    internal static Bezugseingabe? Bezug(string? modul, string? objektart, string? schluessel) => modul is null ? null : new(modul, objektart, schluessel);

    /// <summary>Gegenbuchung: Die Stücke gehen dahin zurück, wo sie waren. Eigene vom selben Tag darf jeder zurücknehmen, der bucht; alles andere, wer korrigieren darf.</summary>
    public async Task<IResult?> ZuruecknehmenAsync(string nummer, Guid buchung, Guid? schluessel, CancellationToken ct)
    {
        if (schluessel is not { } neu || neu == Guid.Empty)
        {
            return Antworten.Ungueltig("Buchung", "schluessel", "Der Schlüssel der Buchung fehlt.");
        }
        var korrigieren = await rechte.HatAsync(WerkzeugeBerechtigungen.BestandKorrigieren, ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.SperrenAsync(nummer, ct) is not { } k)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (await db.Buchungen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == buchung && x.KomponenteId == k.Id, ct) is not { } b)
        {
            return Antworten.NichtGefunden("Buchung", "");
        }
        if (await db.Buchungen.AsNoTracking().FirstOrDefaultAsync(x => x.StornoZuId == b.Id, ct) is { } storno)
        {
            return storno.Schluessel == neu ? null : Antworten.InVerwendung("Buchung", "Die Buchung ist schon zurückgenommen.", "schon zurückgenommen");
        }
        if (b.ExemplarbewegungId is not null)
        {
            return Antworten.InVerwendung("Buchung", "Sie gehört zu einem Werkzeug im Halter. Bitte dort zurücknehmen (WZ31).", "nicht möglich");
        }
        if (b.StornoZuId is not null)
        {
            return Antworten.InVerwendung("Buchung", "Eine Rücknahme lässt sich nicht zurücknehmen. Bitte neu buchen.", "nicht möglich");
        }
        if (!korrigieren && !Selbst(b))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, WerkzeugeBerechtigungen.BestandKorrigieren, "Zurücknehmen geht nur für eigene Buchungen von heute. Alles andere macht der Meister oder Werkzeugverwalter.");
        }
        var bestand = await db.Bestaende.Where(x => x.KomponenteId == k.Id).ToListAsync(ct);
        if ((await GezaehltAsync([b], ct)).Contains(b.Id))
        {
            return Antworten.InVerwendung("Buchung", "Dort ist inzwischen gezählt worden, der gezählte Bestand gilt. Stimmt er nicht, bitte neu zählen.", "nicht möglich");
        }
        var zurueck = new Bewegung(Platz(b.VonLagerortId, b.VonZustand), Platz(b.NachLagerortId, b.NachZustand), b.Menge).Umgekehrt;
        if (zurueck.Von is { } aus && (Am(bestand, aus)?.Menge ?? 0) < zurueck.Menge)
        {
            return Antworten.InVerwendung("Buchung", "Die Stücke liegen nicht mehr dort. Bitte zuerst die spätere Buchung zurücknehmen oder zählen.", "nicht möglich");
        }
        if (zurueck.Nach is { } hin && (await OrteFesthaltenAsync([hin.Lagerort], ct))[hin.Lagerort])
        {
            return Antworten.InVerwendung("Buchung", "Der Platz ist inzwischen gesperrt. Bitte an einen anderen Platz zurückgeben oder einlagern.", "nicht möglich");
        }
        Eintragen(k, bestand, b.Art, zurueck, neu, -b.Verbrauch, -b.VonBestellung, null, Bezug(b.BezugModul, b.BezugObjektart, b.BezugSchluessel), b.Id);
        return await SichernAsync(transaktion, "Buchung", ct);
    }

    /// <summary>Buchungen, an deren Platz und Zustand danach gezählt worden ist: Die Zählung enthält sie schon, eine Rücknahme rechnete sie ein zweites Mal.</summary>
    public async Task<HashSet<Guid>> GezaehltAsync(IReadOnlyCollection<BuchungEintrag> buchungen, CancellationToken ct)
    {
        if (buchungen.Count == 0)
        {
            return [];
        }
        var (ids, ab) = (buchungen.Select(b => b.KomponenteId).Distinct().ToList(), buchungen.Min(b => b.Zeit));
        var zaehlungen = await db.Buchungen.AsNoTracking().Where(z => ids.Contains(z.KomponenteId) && z.Art == Buchungsart.Korrektur && z.Zeit > ab && z.StornoZuId == null && !db.Buchungen.Any(s => s.StornoZuId == z.Id))
            .Select(z => new { z.KomponenteId, z.Zeit, Ort = z.VonLagerortId ?? z.NachLagerortId, Zustand = z.VonZustand ?? z.NachZustand }).ToListAsync(ct);
        return [.. buchungen.Where(b => zaehlungen.Exists(z => z.KomponenteId == b.KomponenteId && z.Zeit > b.Zeit && ((z.Ort == b.VonLagerortId && z.Zustand == b.VonZustand) || (z.Ort == b.NachLagerortId && z.Zustand == b.NachZustand)))).Select(b => b.Id)];
    }

    /// <summary>Erster Bestand einer neuen Komponente; sie steht noch im selben Sichern.</summary>
    public void Anfangsbestand(KomponenteEintrag k, Guid lagerort, int menge) =>
        Eintragen(k, [], Buchungsart.Zugang, new(null, new(lagerort, Bestandszustand.Neu), menge), Guid.CreateVersion7(), 0, 0, null, null, null);

    /// <summary>Ändert Bestand und Verlauf zusammen. Die Komponente ist gesperrt, <paramref name="bestand"/> ist ihr ganzer Bestand und wird mitgeführt.</summary>
    /// <param name="halterbewegung">Zusammenbau oder Meldung, zu der die Buchung gehört.</param>
    internal void Eintragen(KomponenteEintrag k, List<BestandEintrag> bestand, Buchungsart art, Bewegung bewegung, Guid schluessel, int verbrauch, int vonBestellung, string? bemerkung, Bezugseingabe? bezug, Guid? stornoZu, Guid? halterbewegung = null)
    {
        var vorher = db.Entry(k).State == EntityState.Added ? 1 : Vorschlag(k);
        if (bewegung.Von is { } von)
        {
            var satz = Am(bestand, von)!;
            if ((satz.Menge -= bewegung.Menge) == 0)
            {
                db.Bestaende.Remove(satz);
                bestand.Remove(satz);
            }
        }
        if (bewegung.Nach is { } nach)
        {
            if (Am(bestand, nach) is { } satz)
            {
                satz.Menge += bewegung.Menge;
            }
            else
            {
                satz = new() { Id = Guid.CreateVersion7(), MandantNummer = k.MandantNummer, KomponenteId = k.Id, LagerortId = nach.Lagerort, Zustand = nach.Zustand, Menge = bewegung.Menge };
                db.Bestaende.Add(satz);
                bestand.Add(satz);
            }
        }
        k.BestandNeu += bewegung.Neu;
        k.Bestellt -= vonBestellung;
        db.Buchungen.Add(new()
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = k.MandantNummer,
            KomponenteId = k.Id,
            Schluessel = schluessel,
            Art = art,
            Menge = bewegung.Menge,
            VonLagerortId = bewegung.Von?.Lagerort,
            VonZustand = bewegung.Von?.Zustand,
            NachLagerortId = bewegung.Nach?.Lagerort,
            NachZustand = bewegung.Nach?.Zustand,
            Verbrauch = verbrauch,
            VonBestellung = vonBestellung,
            Bemerkung = bemerkung,
            BezugModul = Werkzeugregeln.Leer(bezug?.Modul),
            BezugObjektart = Werkzeugregeln.Leer(bezug?.Objektart),
            BezugSchluessel = Werkzeugregeln.Leer(bezug?.Schluessel),
            StornoZuId = stornoZu,
            ExemplarbewegungId = halterbewegung,
            Zeit = Jetzt,
            Tag = Heute,
            Von = Benutzer,
        });
        MeldebestandMelden(k, vorher);
    }

    private async Task<IResult?> SichernAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaktion, string was, CancellationToken ct)
    {
        if (await Antworten.SichernOderKonfliktAsync(db, was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    private async Task<(string? Feld, string? Fehler)> OrtePruefenAsync(Buchungseingabe e, Buchungsart art, CancellationToken ct)
    {
        List<Guid> ids = [.. new[] { e.VonLagerortId, e.NachLagerortId }.OfType<Guid>()];
        var da = await OrteFesthaltenAsync(ids, ct);
        if (e.VonLagerortId is { } von && !da.ContainsKey(von))
        {
            return ("vonLagerort", "Diesen Platz gibt es nicht mehr.");
        }
        return e.NachLagerortId is not { } nach ? (null, null)
            : !da.TryGetValue(nach, out var gesperrt) ? ("nachLagerort", "Diesen Platz gibt es nicht mehr.")
            : gesperrt && art != Buchungsart.Korrektur ? ("nachLagerort", "Dieser Platz ist gesperrt. Bitte einen anderen wählen.") : (null, null);
    }

    /// <summary>Ob die Plätze gesperrt sind; bis zum Ende der Transaktion ändert das niemand.</summary>
    internal async Task<Dictionary<Guid, bool>> OrteFesthaltenAsync(List<Guid> ids, CancellationToken ct)
    {
        await db.OrteFesthaltenAsync(ids, ct);
        return await db.Lagerorte.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Gesperrt, ct);
    }

    internal static BestandEintrag? Am(List<BestandEintrag> bestand, Bestandsplatz p) => bestand.Find(b => b.LagerortId == p.Lagerort && b.Zustand == p.Zustand);

    internal static Bestandsplatz? Platz(Guid? lagerort, Bestandszustand? zustand) => lagerort is { } l && zustand is { } z ? new(l, z) : null;

    /// <summary>Eigene Buchung von heute, außer Zählungen.</summary>
    public bool Selbst(BuchungEintrag b) => b.Von == Benutzer && b.Tag == Heute && b.Art != Buchungsart.Korrektur;

    // ---- Nachbestellen ----

    public static int Vorschlag(KomponenteEintrag k) => k.Gesperrt ? 0 : Werkzeugregeln.Bestellvorschlag(k.BestandNeu, k.Bestellt, k.Meldebestand, k.Hoechstbestand, k.Bestellmenge, k.Packung);

    /// <summary>Ein Ereignis je Unterschreiten, nicht je Entnahme.</summary>
    public void MeldebestandMelden(KomponenteEintrag k, int vorher)
    {
        if (vorher == 0 && Vorschlag(k) is > 0 and var menge)
        {
            db.Veroeffentlichen(new MeldebestandUnterschritten(k.Nummer, k.Bezeichnung, k.BestandNeu, k.Meldebestand!.Value, menge));
        }
    }

    /// <summary>Vorschlag aus dem Verbrauch der letzten Arbeitstage; null, solange zu wenig gebucht ist.</summary>
    private async Task<Meldebestandvorschlag?> MeldebestandAsync(KomponenteEintrag k, CancellationToken ct)
    {
        var e = await EinstellungAsync(ct);
        var ab = await ZurueckAsync(Heute, e.VerbrauchTage, ct);
        // Zurückgenommenes fehlt samt seiner Rücknahme: Sonst zöge eine Rücknahme heute ab, was vor dem Zeitraum entnommen wurde.
        var buchungen = db.Buchungen.AsNoTracking().Where(b => b.KomponenteId == k.Id);
        var verbrauch = await buchungen.Where(b => b.Tag > ab && b.Verbrauch != 0 && b.StornoZuId == null && !db.Buchungen.Any(s => s.StornoZuId == b.Id)).SumAsync(b => b.Verbrauch, ct);
        if (verbrauch <= 0)
        {
            return null;
        }
        var erster = await buchungen.MinAsync(b => b.Tag, ct);
        var beginn = erster > ab ? erster : ab.AddDays(1);
        var arbeitstage = await ArbeitstageAsync(beginn, Heute, ct);
        var lieferzeit = k.LieferzeitTage ?? e.LieferzeitTage;
        return arbeitstage >= VerbrauchMindestens && Werkzeugregeln.Meldebestand(verbrauch, arbeitstage, lieferzeit, e.SicherheitTage) is { } m ? new(m, verbrauch, arbeitstage, lieferzeit, e.SicherheitTage) : null;
    }

    private async Task<DateOnly> ZurueckAsync(DateOnly tag, int arbeitstage, CancellationToken ct)
    {
        if (kalender is not null)
        {
            return await kalender.ArbeitstagAsync(tag, -arbeitstage, ct);
        }
        for (var offen = arbeitstage; offen > 0;)
        {
            tag = tag.AddDays(-1);
            offen -= tag.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 1;
        }
        return tag;
    }

    private async Task<int> ArbeitstageAsync(DateOnly von, DateOnly bis, CancellationToken ct) => kalender is not null ? await kalender.ArbeitstageAsync(von, bis, ct)
        : Enumerable.Range(0, Math.Max(0, bis.DayNumber - von.DayNumber + 1)).Count(i => von.AddDays(i).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));

    // ---- Ausgabe ----

    public async Task<Komponentenausgabe> AusgabeAsync(KomponenteEintrag k, CancellationToken ct)
    {
        var klasse = await KlasseAsync(k.Klasse, ct);
        var abWerk = Klassenkatalog.AbWerk.FirstOrDefault(w => w.Schluessel == k.Klasse) is { } w && w.Standgroesse == klasse.Standgroesse;
        var reihe = klasse.Merkmale.Select((m, i) => (m.Kuerzel, i)).ToDictionary(m => m.Kuerzel, m => m.i, StringComparer.Ordinal);
        var verwendung = await db.Komplettwerkzeuge.AsNoTracking().Where(t => t.Stueckliste.Any(z => z.KomponenteId == k.Id)).OrderBy(t => t.Nummer).Take(50).Select(t => new Typverweis(t.Nummer, t.Bezeichnung)).ToListAsync(ct);
        return new(k.Nummer, k.Version, k.Bezeichnung, k.Klasse, klasse.Bezeichnung, klasse.Art, k.Kurztext, [.. k.Merkmale.OrderBy(m => reihe.GetValueOrDefault(m.Kuerzel, int.MaxValue)).Select(m => new Merkmalwert(m.Kuerzel, m.Zahl, m.Text))], k.Schneidstoff, k.Schneiden,
            k.Hersteller, k.Bestellnummer, k.Lieferant, k.Partner, k.PreisEuro, k.Packung, klasse.Standgroessenart, k.Standgroesse, klasse.Standgroesse, abWerk, k.StandgroesseNachSchliff, k.HoechsteNachschliffe, k.Meldebestand, k.Hoechstbestand, k.Bestellmenge,
            k.LieferzeitTage, k.Bemerkung, k.Gesperrt, k.BestandNeu, k.Bestellt, k.Bestellt > 0 ? k.BestelltAm : null, Vorschlag(k), await MeldebestandAsync(k, ct), [.. (await BestandAsync([k.Id], ct))[k.Id]], verwendung);
    }
}
