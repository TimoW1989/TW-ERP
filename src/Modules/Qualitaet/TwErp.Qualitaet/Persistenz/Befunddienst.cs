using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>
/// Anlegen, Entscheiden und Sperren. Die Stück bucht immer die Fertigung: Der Entscheid wird zuerst vorgemerkt und gesichert, dann dort gebucht, dann bestätigt. Bricht es dazwischen ab, bringt derselbe Schlüssel
/// oder das Ereignis der Fertigung den Entscheid zu Ende; gebucht wird nie zweimal.
/// </summary>
internal sealed class Befunddienst(QualitaetDbContext db, Katalogdienst katalog, INummernkreise nummern, IAktuellerBenutzer benutzer, IServiceProvider dienste, TimeProvider zeit) : IBefundMelden
{
    public const string Was = "Befund";

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private EinstellungEintrag? _einstellung;

    public DateTimeOffset Jetzt => zeit.GetUtcNow();

    public DateOnly Heute => Betriebsuhr.Heute(zeit);

    public string Benutzer => benutzer.Name;

    public Guid? BenutzerId => benutzer.Id;

    public async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => _einstellung ??= await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    public static Objektbezug Bezug(string nummer) => new(QualitaetModule.Kennung, BefundEintrag.Objektart, nummer);

    /// <summary>Schlüssel der Nachbarn; ihre Objektarten stehen im Zielmodell.</summary>
    public static Objektbezug Auftragsbezug(string nummer) => new("fertigung", "Fertigungsauftrag", nummer);

    public static string Zahl(int menge) => menge.ToString("N0", De);

    public IFertigungshalt? Halt => dienste.GetService<IFertigungshalt>();

    public async Task<FertigungsauftragInfo?> AuftragAsync(string? nummer, CancellationToken ct) =>
        nummer is not null && dienste.GetService<IFertigungsauftragAuskunft>() is { } auskunft ? await auskunft.LesenAsync(nummer, ct) : null;

    public async Task<ArtikelInfo?> ArtikelAsync(string? nummer, CancellationToken ct) =>
        nummer is not null && dienste.GetService<IArtikelAuskunft>() is { } auskunft && await auskunft.LesenAsync([nummer], ct) is { Count: > 0 } gefunden ? gefunden[0] : null;

    // ---- Anlegen ----

    /// <summary>Ein Satz für neue Befunde; Nummer und Herkunft stehen fest, der Rest kommt vom Aufrufer.</summary>
    public async Task<BefundEintrag> NeuAsync(Befundherkunft herkunft, string quelle, string fehlerart, CancellationToken ct) => new()
    {
        Id = Guid.CreateVersion7(),
        Nummer = (await nummern.NaechsteAsync(Qualitaetsregeln.Befundkreis, ct)).Text,
        Herkunft = herkunft,
        Quelle = quelle,
        Fehlerart = fehlerart,
        GemeldetAm = Jetzt,
        Version = 1,
    };

    public async Task GemeldetAsync(BefundEintrag b, CancellationToken ct) => db.Veroeffentlichen(new BefundGemeldet(b.Nummer, b.Herkunft, b.Fehlerart, (await katalog.TexteAsync(ct)).GetValueOrDefault(b.Fehlerart, b.Fehlerart), b.Menge, b.Fertigungsauftrag, b.Arbeitsgangnummer, b.Artikel, b.ArtikelIndex, b.Charge));

    public static string Geraetequelle(Guid schluessel) => $"geraet:{schluessel:N}";

    public Task<string?> SchonGemeldetAsync(Guid schluessel, CancellationToken ct)
    {
        var quelle = Geraetequelle(schluessel);
        return db.Befunde.AsNoTracking().Where(b => b.Quelle == quelle).Select(b => b.Nummer).FirstOrDefaultAsync(ct);
    }

    /// <summary>Was an einer Meldung von Hand falsch ist; füllt Teil und Charge aus dem Fertigungsauftrag.</summary>
    public async Task<(Dictionary<string, string> Fehler, Vorbereitet? Daten)> PruefenAsync(Befundmeldung m, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (m.Schluessel == Guid.Empty)
        {
            fehler["schluessel"] = "Der Schlüssel der Meldung fehlt.";
        }
        if (!(await katalog.GruendeAsync(ct)).Any(g => g.Schluessel == m.Fehlerart && !g.Gesperrt && (Fehlerkatalog.IstFehler(g.Art) || (m.Herkunft == Befundherkunft.Stoerung && g.Art == Grundart.Stoerung))))
        {
            fehler["fehlerart"] = "Bitte wählen, was nicht in Ordnung ist.";
        }
        if (m.Menge is < 1 or > Qualitaetsregeln.MengeMax)
        {
            fehler["menge"] = $"Von 1 bis {Zahl(Qualitaetsregeln.MengeMax)}, oder leer lassen.";
        }
        var beschreibung = Qualitaetsregeln.Leer(m.Beschreibung);
        if (beschreibung?.Length > Qualitaetsregeln.BeschreibungMaxLaenge)
        {
            fehler["beschreibung"] = $"Höchstens {Zahl(Qualitaetsregeln.BeschreibungMaxLaenge)} Zeichen.";
        }
        var nummer = Qualitaetsregeln.Leer(m.Fertigungsauftrag);
        var auftrag = await AuftragAsync(nummer, ct);
        if (nummer is not null && auftrag is null)
        {
            fehler["fertigungsauftrag"] = $"Den Fertigungsauftrag {nummer} gibt es nicht.";
        }
        var gang = m.Arbeitsgang is { } id ? auftrag?.Arbeitsgaenge.FirstOrDefault(g => g.Id == id) : null;
        if (m.Arbeitsgang is not null && gang is null && !fehler.ContainsKey("fertigungsauftrag"))
        {
            fehler["arbeitsgang"] = "Diesen Arbeitsgang gibt es am Auftrag nicht.";
        }
        if (gang is not null && m.Menge is { } menge && menge > gang.Mengen.Gut)
        {
            fehler["menge"] = gang.Mengen.Gut == 0 ? $"An Arbeitsgang {gang.Nummer} ist noch nichts gut gemeldet." : $"An Arbeitsgang {gang.Nummer} sind nur {Zahl(gang.Mengen.Gut)} Stück gut gemeldet.";
        }
        var artikel = auftrag?.Artikel ?? Qualitaetsregeln.Leer(m.Artikel);
        var index = auftrag?.Index ?? Qualitaetsregeln.Leer(m.Index);
        foreach (var (feld, text) in auftrag is null ? await TeilPruefenAsync(artikel, index, ct) : [])
        {
            fehler[feld] = text;
        }
        var charge = Qualitaetsregeln.Leer(m.Charge);
        if (await ChargeFehltAsync(charge, ct) is { } unbekannt)
        {
            fehler["charge"] = unbekannt;
        }
        return fehler.Count > 0 ? (fehler, null) : (fehler, new(m, beschreibung, auftrag?.Nummer, gang, artikel, index, charge));
    }

    public async Task<Dictionary<string, string>> TeilPruefenAsync(string? artikel, string? index, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (artikel is null)
        {
            if (index is not null)
            {
                fehler["artikel"] = "Zum Index gehört ein Artikel.";
            }
            return fehler;
        }
        if (artikel.Length > Qualitaetsregeln.NummerMaxLaenge || index?.Length > Qualitaetsregeln.NummerMaxLaenge)
        {
            fehler["artikel"] = $"Höchstens {Qualitaetsregeln.NummerMaxLaenge} Zeichen.";
        }
        else if (dienste.GetService<IArtikelAuskunft>() is not null)
        {
            var stamm = await ArtikelAsync(artikel, ct);
            if (stamm is null)
            {
                fehler["artikel"] = $"Den Artikel {artikel} gibt es nicht.";
            }
            else if (index is null && stamm.Indizes is { Count: > 0 })
            {
                fehler["index"] = "Bitte den Index nennen, um den es geht.";
            }
            else if (index is not null && stamm.Indizes?.Any(i => i.Index == index) != true)
            {
                fehler["index"] = $"Index {index} gibt es an diesem Artikel nicht.";
            }
        }
        return fehler;
    }

    public async Task<string?> ChargeFehltAsync(string? charge, CancellationToken ct) =>
        charge is null ? null
        : charge.Length > Qualitaetsregeln.SchluesselMaxLaenge ? $"Höchstens {Qualitaetsregeln.SchluesselMaxLaenge} Zeichen."
        : dienste.GetService<IChargenAuskunft>() is { } auskunft && (await auskunft.LesenAsync([charge], ct)).Count == 0 ? $"Die Charge {charge} gibt es nicht." : null;

    /// <summary>Geprüfte Meldung.</summary>
    internal sealed record Vorbereitet(Befundmeldung Meldung, string? Beschreibung, string? Auftrag, ArbeitsgangInfo? Gang, string? Artikel, string? Index, string? Charge);

    /// <summary>Hängt den Befund an den Kontext; der Aufrufer sichert. Stück, die dafür in die Klärung sollen, bucht danach <see cref="InKlaerungAsync"/>.</summary>
    public async Task<BefundEintrag> HinzufuegenAsync(Vorbereitet v, CancellationToken ct)
    {
        var b = await NeuAsync(v.Meldung.Herkunft, Geraetequelle(v.Meldung.Schluessel), v.Meldung.Fehlerart, ct);
        (b.Beschreibung, b.Verursacher, b.GemeldetVon) = (v.Beschreibung, v.Meldung.Verursacher, Benutzer);
        (b.Fertigungsauftrag, b.Artikel, b.ArtikelIndex, b.Charge) = (v.Auftrag, v.Artikel, v.Index, v.Charge);
        (b.ArbeitsgangId, b.Arbeitsgangnummer, b.Arbeitsplatz) = (v.Gang?.Id, v.Gang?.Nummer, v.Gang?.Arbeitsplatz);
        if (v.Gang is not null && v.Meldung.Menge is not null)
        {
            // Die Menge steht erst fest, wenn die Fertigung sie gebucht hat.
            b.Klaerungsschluessel = v.Meldung.Schluessel;
        }
        else
        {
            b.Menge = v.Meldung.Menge;
        }
        b.StatusNeu();
        db.Befunde.Add(b);
        await GemeldetAsync(b, ct);
        return b;
    }

    public async Task<Befundergebnis> MeldenAsync(Befundmeldung meldung, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(meldung);
        if (await SchonGemeldetAsync(meldung.Schluessel, ct) is { } schon)
        {
            return new(schon, new Dictionary<string, string>());
        }
        var (fehler, daten) = await PruefenAsync(meldung, ct);
        if (daten is null)
        {
            return new(null, fehler);
        }
        var b = await HinzufuegenAsync(daten, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            db.ChangeTracker.Clear();
            return new(await SchonGemeldetAsync(meldung.Schluessel, ct) ?? throw new InvalidOperationException("Der Befund ließ sich nicht anlegen.", ex), fehler);
        }
        await InKlaerungAsync(b.Nummer, meldung.Menge, ct);
        return new(b.Nummer, fehler);
    }

    // ---- Stück in die Klärung ----

    /// <summary>
    /// Bucht die Stück in die Klärung, für die der Befund einen <see cref="BefundEintrag.Klaerungsschluessel"/> trägt. Liefert den Grund, wenn es nicht ging; der Befund bleibt dann ohne Menge.
    /// </summary>
    public async Task<string?> InKlaerungAsync(string nummer, int? menge, CancellationToken ct)
    {
        var b = await db.Befunde.AsNoTracking().FirstAsync(x => x.Nummer == nummer, ct);
        if (b is not { Klaerungsschluessel: { } schluessel, ArbeitsgangId: { } gang, Klaerungsmeldung: null } || menge is not { } stueck || Halt is not { } halt)
        {
            return null;
        }
        var grund = await KlaerungsgrundAsync(b.Fehlerart, ct);
        var ergebnis = grund is null ? null : await halt.InKlaerungAsync(schluessel, gang, stueck, grund, Bezug(nummer), ct);
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        b = (await db.BefundSperrenAsync(nummer, ct))!;
        string? hinweis = null;
        if (b.Klaerungsmeldung is not null || ergebnis?.Befund == Meldebefund.Schongebucht)
        {
            // Gebucht hat ein früherer Versuch. Wie viele Stück es waren, weiß die Fertigung; ihr Ereignis trägt es nach.
            return null;
        }
        if (ergebnis is { Befund: Meldebefund.Gebucht, Meldung: { } meldung })
        {
            (b.Menge, b.Klaerungsmeldung) = (stueck, meldung);
        }
        else
        {
            hinweis = grund is null ? "Die Stück sind nicht gesperrt: Im Fehlerkatalog gibt es keinen Grund für die Klärung." : $"Die Stück sind nicht gesperrt. {Text(ergebnis!)}";
            b.Klaerungsschluessel = null;
        }
        b.StatusNeu();
        Antworten.NaechsteVersion(db, b, b.Version);
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
        return hinweis;
    }

    /// <summary>In der Klärung steht ein Grund der Art „unklar“: der des Befunds selbst oder der erste wählbare.</summary>
    private async Task<string?> KlaerungsgrundAsync(string fehlerart, CancellationToken ct)
    {
        var wahl = (await katalog.GruendeAsync(ct)).Where(g => g is { Art: Grundart.Klaerung, Gesperrt: false }).ToList();
        return (wahl.Find(g => g.Schluessel == fehlerart) ?? wahl.FirstOrDefault())?.Schluessel;
    }

    public static string Text(Rueckmeldeergebnis e) => e.Befund switch
    {
        Meldebefund.NichtGefunden => "Den Arbeitsgang gibt es nicht mehr.",
        _ => string.Join(" ", new[] { e.Text }.Concat(e.Fehler.Values).OfType<string>()) is { Length: > 0 } text ? text : "Die Fertigung hat die Buchung abgelehnt.",
    };

    public async Task<(IResult? Problem, string? Hinweis)> SperrmengeAsync(string nummer, Sperrmengeneingabe e, CancellationToken ct)
    {
        var gesehen = await db.Befunde.AsNoTracking().FirstOrDefaultAsync(b => b.Nummer == nummer, ct);
        if (gesehen is null)
        {
            return (Antworten.NichtGefunden(Was, nummer), null);
        }
        if (gesehen.Klaerungsschluessel == e.Schluessel && gesehen.Klaerungsmeldung is not null)
        {
            return (null, null);
        }
        var auftrag = await AuftragAsync(gesehen.Fertigungsauftrag, ct);
        var gang = auftrag?.Arbeitsgaenge.FirstOrDefault(g => g.Id == (e.Arbeitsgang ?? gesehen.ArbeitsgangId));
        var fehler = new Dictionary<string, string>();
        if (gang is null)
        {
            fehler["arbeitsgang"] = "Bitte den Arbeitsgang wählen, an dem die Stück gut gemeldet sind.";
        }
        else if (e.Menge is not { } menge || menge < 1 || menge > gang.Mengen.Gut)
        {
            fehler["menge"] = gang.Mengen.Gut == 0 ? $"An Arbeitsgang {gang.Nummer} ist nichts gut gemeldet." : $"Von 1 bis {Zahl(gang.Mengen.Gut)} Stück.";
        }
        if (e.Schluessel == Guid.Empty)
        {
            fehler["schluessel"] = "Der Schlüssel der Eingabe fehlt.";
        }
        if (fehler.Count > 0)
        {
            return (Antworten.Ungueltig(Was, fehler), null);
        }
        var problem = await SchreibenAsync(nummer, e.Version, b =>
        {
            if (b.Menge is not null || b.Status != Befundstatus.Offen)
            {
                return Antworten.InVerwendung(Was, b.Menge is null ? "Er ist schon entschieden." : "Für ihn sind schon Stück erfasst.", "braucht keine Sperre mehr");
            }
            // Steht schon ein Schlüssel da, ist vielleicht schon gebucht und nur die Bestätigung verloren: Mit demselben bucht die Fertigung nicht noch einmal.
            b.Klaerungsschluessel ??= e.Schluessel;
            (b.ArbeitsgangId, b.Arbeitsgangnummer, b.Arbeitsplatz) = (gang!.Id, gang.Nummer, gang.Arbeitsplatz);
            return null;
        }, ct);
        return problem is not null ? (problem, null) : (null, await InKlaerungAsync(nummer, e.Menge, ct));
    }

    // ---- Entscheiden ----

    /// <summary>Sperrt den Befund, prüft den gesehenen Stand, ändert und sichert. Was andere Module liefern, holt der Aufrufer vorher.</summary>
    /// <param name="version">null: ohne Vergleich.</param>
    /// <param name="zuerst">Läuft in derselben Transaktion vor der Sperre des Befunds; eine Antwort bricht ab.</param>
    public async Task<IResult?> SchreibenAsync(string nummer, int? version, Func<BefundEintrag, IResult?> tun, CancellationToken ct, Func<Task<IResult?>>? zuerst = null)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (zuerst is not null && await zuerst() is { } vorher)
        {
            return vorher;
        }
        if (await db.BefundSperrenAsync(nummer, ct) is not { } b)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (version is { } v && v != b.Version)
        {
            return Antworten.Konflikt(Was, b.Version);
        }
        if (tun(b) is { } abgelehnt)
        {
            return abgelehnt;
        }
        b.StatusNeu();
        Antworten.NaechsteVersion(db, b, b.Version);
        if (await Antworten.SichernOderKonfliktAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    public async Task<IResult?> EntscheidenAsync(string nummer, Entscheideingabe e, bool darfErteilen, CancellationToken ct)
    {
        if (await db.Befunde.AsNoTracking().FirstOrDefaultAsync(b => b.Nummer == nummer, ct) is not { } gesehen)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (await db.Entscheide.AsNoTracking().Where(x => x.Schluessel == e.Schluessel).Select(x => new { x.Id, x.Stand, x.BefundId }).FirstOrDefaultAsync(ct) is { } schon)
        {
            // Dieselbe Eingabe noch einmal, etwa nach einem Netzabbruch: zu Ende bringen statt neu anfangen.
            return schon.BefundId != gesehen.Id ? Antworten.Ungueltig(Was, "schluessel", "Diese Eingabe gehört zu einem anderen Befund. Bitte neu laden.")
                : schon.Stand == Entscheidstand.Vorgemerkt ? await BuchenAsync(nummer, schon.Id, ct) : null;
        }
        var fehler = new Dictionary<string, string>();
        var grund = Qualitaetsregeln.Leer(e.Grund);
        var auflage = Qualitaetsregeln.Leer(e.Auflage);
        if (e.Schluessel == Guid.Empty)
        {
            fehler["schluessel"] = "Der Schlüssel der Eingabe fehlt.";
        }
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            fehler["art"] = "Bitte wählen, was mit den Stück geschieht.";
            return Antworten.Ungueltig(Was, fehler);
        }
        if (Qualitaetsregeln.Grundart(art) is { } verlangt)
        {
            if (!(await katalog.GruendeAsync(ct)).Any(g => g.Schluessel == grund && g.Art == verlangt && !g.Gesperrt))
            {
                fehler["grund"] = "Bitte den Grund wählen.";
            }
        }
        else
        {
            grund = null;
        }
        if (art == Entscheidart.Sonderfreigabe && auflage is null)
        {
            fehler["auflage"] = "Bitte schreiben, was abweicht und unter welcher Auflage es weitergeht.";
        }
        if (auflage?.Length > Qualitaetsregeln.GrundMaxLaenge)
        {
            fehler["auflage"] = $"Höchstens {Qualitaetsregeln.GrundMaxLaenge} Zeichen.";
        }
        if (gesehen.Menge is null != e.Menge is null)
        {
            fehler["menge"] = gesehen.Menge is null ? "Die Menge dieses Befunds ist nicht bekannt." : "Bitte die Menge nennen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var allein = (await EinstellungAsync(ct)).AlleinFreigeben && darfErteilen;
        var ohneBuchung = !await BuchbarAsync(gesehen, ct);
        var id = Guid.Empty;
        var problem = await SchreibenAsync(nummer, e.Version, b =>
        {
            if (b.Status == Befundstatus.Zurueckgenommen || b.AbgeschlossenAm is not null)
            {
                return Antworten.InVerwendung(Was, b.AbgeschlossenAm is null ? "Die Meldung dahinter ist zurückgenommen." : "Er ist mit der Reklamation abgeschlossen.", "ist schon erledigt");
            }
            if (b.Menge is null ? b.Status != Befundstatus.Offen : b.OffeneMenge == 0)
            {
                return Antworten.InVerwendung(Was, "Es ist nichts mehr offen.", "ist schon entschieden");
            }
            if (e.Menge is { } menge && (menge < 1 || menge > b.OffeneMenge))
            {
                return Antworten.Ungueltig(Was, "menge", b.OffeneMenge == 1 ? "Offen ist ein Stück." : $"Von 1 bis {Zahl(b.OffeneMenge)} Stück.");
            }
            var antrag = art == Entscheidart.Sonderfreigabe;
            var x = new EntscheidEintrag
            {
                BefundId = b.Id,
                Nr = b.Entscheide.Select(y => y.Nr).DefaultIfEmpty().Max() + 1,
                Art = art,
                Menge = e.Menge,
                Grund = grund,
                Auflage = auflage,
                Schluessel = e.Schluessel,
                OhneBuchung = ohneBuchung,
                Stand = antrag && !allein ? Entscheidstand.Beantragt : ohneBuchung ? Entscheidstand.Gebucht : Entscheidstand.Vorgemerkt,
                Allein = antrag && allein,
            };
            var jetzt = Jetzt;
            if (antrag)
            {
                (x.BeantragtVon, x.BeantragtAm) = (Benutzer, jetzt);
            }
            if (x.Stand != Entscheidstand.Beantragt)
            {
                (x.EntschiedenVon, x.EntschiedenAm) = (Benutzer, jetzt);
            }
            b.Entscheide.Add(x);
            db.Entscheide.Add(x);
            id = x.Id;
            return null;
        }, ct);
        if (problem is not null && await db.Entscheide.AsNoTracking().AnyAsync(x => x.Schluessel == e.Schluessel && x.BefundId == gesehen.Id, ct))
        {
            // Dieselbe Eingabe kam zweimal zugleich; die erste führt sie aus.
            return null;
        }
        return problem ?? await BuchenAsync(nummer, id, ct);
    }

    /// <summary>Eine zweite Person erteilt oder lehnt ab; die antragstellende nur, wenn OQM1 es erlaubt.</summary>
    public async Task<IResult?> FreigebenAsync(string nummer, Guid id, Freigabeeingabe e, CancellationToken ct)
    {
        var bemerkung = Qualitaetsregeln.Leer(e.Bemerkung);
        if (e.Erteilt is not { } erteilt)
        {
            return Antworten.Ungueltig(Was, "erteilt", "Bitte erteilen oder ablehnen.");
        }
        if (!erteilt && bemerkung is null)
        {
            return Antworten.Ungueltig(Was, "bemerkung", "Bitte kurz begründen, damit klar ist, wie es weitergeht.");
        }
        if (bemerkung?.Length > Qualitaetsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "bemerkung", $"Höchstens {Qualitaetsregeln.GrundMaxLaenge} Zeichen.");
        }
        var allein = (await EinstellungAsync(ct)).AlleinFreigeben;
        var gesehen = await db.Befunde.AsNoTracking().FirstOrDefaultAsync(b => b.Nummer == nummer, ct);
        var ohneBuchung = gesehen is null || !await BuchbarAsync(gesehen, ct);
        var problem = await SchreibenAsync(nummer, e.Version, b =>
        {
            if (b.Entscheide.Find(x => x.Id == id) is not { } x)
            {
                return Antworten.NichtGefunden("Antrag", nummer);
            }
            if (x.Stand != Entscheidstand.Beantragt)
            {
                return Antworten.InVerwendung("Antrag", "Über ihn ist schon entschieden.", "ist erledigt");
            }
            if (erteilt && (b.Status == Befundstatus.Zurueckgenommen || b.AbgeschlossenAm is not null))
            {
                return Antworten.InVerwendung(Was, "Es ist nichts mehr freizugeben.", "ist schon erledigt");
            }
            var selbst = x.BeantragtVon == Benutzer;
            if (erteilt && selbst && !allein)
            {
                return Results.Problem(title: "Zweite Person nötig", detail: "Eine Sonderfreigabe erteilt nicht, wer sie beantragt hat. Eine zweite Person mit diesem Recht ist nötig, oder „allein freigeben“ in OQM1.", statusCode: StatusCodes.Status403Forbidden);
            }
            (x.EntschiedenVon, x.EntschiedenAm, x.Bemerkung, x.Allein) = (Benutzer, Jetzt, bemerkung, erteilt && selbst);
            x.OhneBuchung = ohneBuchung;
            x.Stand = !erteilt ? Entscheidstand.Abgelehnt : ohneBuchung ? Entscheidstand.Gebucht : Entscheidstand.Vorgemerkt;
            return null;
        }, ct);
        return problem ?? (erteilt ? await BuchenAsync(nummer, id, ct) : null);
    }

    /// <summary>Liegen die Stück in der Fertigung in Klärung? Sonst ist dort nichts zu buchen: kein Arbeitsgang, Kundenware oder ein abgeschlossener Auftrag.</summary>
    private async Task<bool> BuchbarAsync(BefundEintrag b, CancellationToken ct) =>
        b is { ArbeitsgangId: not null, Menge: not null } && Halt is not null && (await AuftragAsync(b.Fertigungsauftrag, ct))?.Status is not (null or Fertigungsstatus.Abgeschlossen or Fertigungsstatus.Abgebrochen);

    /// <summary>Bucht einen vorgemerkten Entscheid in der Fertigung und bestätigt ihn. Lehnt sie ab, verschwindet die Vormerkung, und der Benutzer erfährt den Grund. Danach endet der Halt, wenn nichts mehr offen ist.</summary>
    public async Task<IResult?> BuchenAsync(string nummer, Guid id, CancellationToken ct)
    {
        var b = await db.Befunde.AsNoTracking().Include(x => x.Entscheide).FirstAsync(x => x.Nummer == nummer, ct);
        var x = b.Entscheide.Find(y => y.Id == id);
        if (x is { Stand: Entscheidstand.Vorgemerkt, Menge: { } menge } && b.ArbeitsgangId is { } gang && Halt is { } halt)
        {
            var ergebnis = await halt.KlaerenAsync(x.Schluessel, gang, new(Qualitaetsregeln.Topf(x.Art), menge, x.Grund), Bezug(nummer), ct);
            var gebucht = ergebnis is { Befund: Meldebefund.Gebucht or Meldebefund.Schongebucht, Meldung: not null };
            var problem = await SchreibenAsync(nummer, null, gesperrt =>
            {
                // Das Ereignis der Fertigung kann schneller gewesen sein.
                if (gesperrt.Entscheide.Find(y => y.Id == id) is not { Stand: Entscheidstand.Vorgemerkt } y)
                {
                    return null;
                }
                if (gebucht)
                {
                    (y.Stand, y.Meldung) = (Entscheidstand.Gebucht, ergebnis.Meldung);
                }
                else if (y.BeantragtAm < y.EntschiedenAm)
                {
                    // Der Antrag stand schon vorher da und bleibt es: Wer ihn erteilt hat, versucht es noch einmal, wenn die Fertigung wieder bucht.
                    (y.Stand, y.EntschiedenVon, y.EntschiedenAm, y.Allein) = (Entscheidstand.Beantragt, null, null, false);
                }
                else
                {
                    gesperrt.Entscheide.Remove(y);
                    db.Entscheide.Remove(y);
                }
                return null;
            }, ct);
            if (problem is not null)
            {
                return problem;
            }
            if (!gebucht)
            {
                return ergebnis.Befund == Meldebefund.Ungueltig ? Antworten.Ungueltig(Was, ergebnis.Fehler.Count > 0 ? ergebnis.Fehler : new Dictionary<string, string> { ["art"] = Text(ergebnis) }) : Antworten.InVerwendung(Was, Text(ergebnis), "lässt sich so nicht entscheiden");
            }
        }
        await HaltLoesenAsync(nummer, ct);
        return null;
    }

    /// <summary>Ist nichts mehr zu entscheiden, hält der Befund den Auftrag nicht länger an. Eine Charge bleibt gesperrt, bis jemand sie freigibt: Aus ihr kann mehr entstanden sein als diese Stück.</summary>
    public async Task HaltLoesenAsync(string nummer, CancellationToken ct)
    {
        if (await db.Befunde.AsNoTracking().Where(b => b.Nummer == nummer && b.AuftragGesperrt && (b.Status == Befundstatus.Entschieden || b.Status == Befundstatus.Zurueckgenommen)).Select(b => b.Fertigungsauftrag).FirstOrDefaultAsync(ct) is { } auftrag && Halt is { } halt)
        {
            await halt.AufhebenAsync(auftrag, Bezug(nummer), ct);
            await HaltVermerkenAsync(nummer, angehalten: false, ct);
        }
    }

    /// <summary>Anträge, die es ohne die Stück des Befunds nicht mehr gibt.</summary>
    public static void AntraegeZuruecknehmen(BefundEintrag b, string warum)
    {
        foreach (var x in b.Entscheide.Where(x => x.Stand == Entscheidstand.Beantragt))
        {
            (x.Stand, x.Bemerkung) = (Entscheidstand.Zurueckgenommen, warum);
        }
    }

    /// <summary>Ein Ereignis der Fertigung hat den Befund geändert; der Aufrufer sichert.</summary>
    public async Task NachgezogenAsync(BefundEintrag b, CancellationToken ct)
    {
        b.StatusNeu();
        b.Version++;
        // Ist nichts mehr zu entscheiden, läuft der Auftrag weiter. Scheitert das Sichern, kommt das Ereignis wieder, und zweimal lösen schadet nicht.
        if (b is { AuftragGesperrt: true, Status: Befundstatus.Entschieden or Befundstatus.Zurueckgenommen, Fertigungsauftrag: { } auftrag } && Halt is { } halt)
        {
            await halt.AufhebenAsync(auftrag, Bezug(b.Nummer), ct);
            b.AuftragGesperrt = false;
            Melden(b, Auftragsbezug(auftrag), gesperrt: false);
        }
    }

    // ---- Sperren ----

    /// <summary>Alle Befunde sperren eine Charge gemeinsam: Frei ist sie erst, wenn keiner sie mehr sperrt.</summary>
    private static Objektbezug Chargenbezug(string charge) => new(QualitaetModule.Kennung, "Charge", charge);

    private async Task<string> SperrgrundAsync(string nummer, string fehlerart, CancellationToken ct) => $"{nummer}: {(await katalog.TexteAsync(ct)).GetValueOrDefault(fehlerart, fehlerart)}.";

    /// <summary>
    /// Stellt die Charge so, wie die Befunde es gerade verlangen. Wer zuletzt schreibt, sieht danach noch einmal nach: So endet es auch dann einig, wenn einer sperrt, während ein anderer freigibt.
    /// </summary>
    private async Task ChargeAbgleichenAsync(IChargensperre sperre, string charge, CancellationToken ct)
    {
        for (var (i, soll) = (0, await GrundAsync()); i < 10; i++)
        {
            await (soll is null ? sperre.FreigebenAsync(charge, Chargenbezug(charge), ct) : sperre.SperrenAsync(charge, Chargenbezug(charge), soll, ct));
            var danach = await GrundAsync();
            if (danach == soll)
            {
                return;
            }
            soll = danach;
        }

        // Der älteste Befund steht an der Charge.
        async Task<string?> GrundAsync() => await db.Befunde.AsNoTracking().Where(b => b.Charge == charge && b.ChargeGesperrt).OrderBy(b => b.GemeldetAm).ThenBy(b => b.Nummer).Select(b => new { b.Nummer, b.Fehlerart }).FirstOrDefaultAsync(ct) is { } b
            ? await SperrgrundAsync(b.Nummer, b.Fehlerart, ct) : null;
    }

    /// <summary>Hält den Fertigungsauftrag an oder sperrt die Charge, und umgekehrt. Erst wirkt es beim Besitzer, dann steht es am Befund: Beides lässt sich beliebig oft wiederholen.</summary>
    public async Task<IResult?> SperrenAsync(string nummer, Sperreingabe e, CancellationToken ct)
    {
        if (await db.Befunde.AsNoTracking().FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } b)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (b.Version != e.Version)
        {
            return Antworten.Konflikt(Was, b.Version);
        }
        var grund = await SperrgrundAsync(nummer, b.Fehlerart, ct);
        if (e.Charge != b.ChargeGesperrt && (b.Charge is null || dienste.GetService<IChargensperre>() is null))
        {
            return Antworten.Ungueltig(Was, "charge", "Der Befund nennt keine Charge.");
        }
        if (e.Charge && !b.ChargeGesperrt && b.Status == Befundstatus.Zurueckgenommen)
        {
            return Antworten.InVerwendung(Was, "Die Meldung dahinter ist zurückgenommen.", "sperrt nichts mehr");
        }
        if (e.Auftrag != b.AuftragGesperrt)
        {
            if (b.Fertigungsauftrag is not { } auftrag || Halt is not { } halt)
            {
                return Antworten.Ungueltig(Was, "auftrag", "Der Befund nennt keinen Fertigungsauftrag.");
            }
            if (e.Auftrag && b.Status is (Befundstatus.Entschieden or Befundstatus.Zurueckgenommen))
            {
                return Antworten.InVerwendung(Was, "Es ist nichts mehr zu entscheiden.", "hält nichts mehr an");
            }
            var befund = e.Auftrag ? await halt.SetzenAsync(auftrag, Bezug(nummer), grund, ct) : await halt.AufhebenAsync(auftrag, Bezug(nummer), ct);
            if (e.Auftrag && befund is (Haltbefund.NichtGefunden or Haltbefund.Erledigt))
            {
                return Antworten.InVerwendung(Was, $"Der Fertigungsauftrag {auftrag} ist schon abgeschlossen oder abgebrochen.", "kann den Auftrag nicht anhalten");
            }
            await HaltVermerkenAsync(nummer, e.Auftrag, ct);
            // Hat inzwischen jemand entschieden, hält der Befund nichts mehr an.
            await HaltLoesenAsync(nummer, ct);
        }
        if (e.Charge != b.ChargeGesperrt && b.Charge is { } charge && dienste.GetService<IChargensperre>() is { } sperre)
        {
            if (e.Charge && await sperre.SperrenAsync(charge, Chargenbezug(charge), grund, ct) is (Chargensperrbefund.Fremd or Chargensperrbefund.NichtGefunden) and var befund)
            {
                return Antworten.InVerwendung(Was, befund == Chargensperrbefund.Fremd ? $"Die Charge {charge} ist schon aus einem anderen Grund gesperrt." : $"Die Charge {charge} gibt es nicht.", "kann die Charge nicht sperren");
            }
            var problem = await SchreibenAsync(nummer, null, x =>
            {
                if (x.Charge != charge)
                {
                    return Antworten.Konflikt(Was, x.Version);
                }
                if (x.ChargeGesperrt != e.Charge)
                {
                    x.ChargeGesperrt = e.Charge;
                    Melden(x, new("material", "Charge", charge), e.Charge);
                }
                return null;
            }, ct);
            await ChargeAbgleichenAsync(sperre, charge, ct);
            return problem;
        }
        return null;
    }

    private Task<IResult?> HaltVermerkenAsync(string nummer, bool angehalten, CancellationToken ct) => SchreibenAsync(nummer, null, b =>
    {
        if (b.AuftragGesperrt != angehalten)
        {
            b.AuftragGesperrt = angehalten;
            Melden(b, Auftragsbezug(b.Fertigungsauftrag!), angehalten);
        }
        return null;
    }, ct);

    private void Melden(BefundEintrag b, Objektbezug objekt, bool gesperrt)
    {
        if (gesperrt)
        {
            db.Veroeffentlichen(new SperreGesetzt(b.Nummer, objekt, b.Fehlerart));
        }
        else
        {
            db.Veroeffentlichen(new SperreAufgehoben(b.Nummer, objekt));
        }
    }
}
