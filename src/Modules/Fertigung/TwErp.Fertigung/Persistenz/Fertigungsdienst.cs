using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <summary>Eine Prüfung vor der Freigabe.</summary>
/// <param name="Merkmal">Arbeitsplan, Arbeitsplatz, Index oder Material.</param>
/// <param name="Text">Was fehlt; null = in Ordnung.</param>
/// <param name="Sperrt">Ohne Klärung keine Freigabe; sonst nur ein Hinweis.</param>
internal sealed record Pruefzeile(string Merkmal, string? Text, bool Sperrt);

/// <summary>Anlegen, Übernehmen aus Kalkulation und Kundenauftrag, Prüfen vor der Freigabe. Andere Module fragt er nur über ihre Verträge; fehlt eines, geht es ohne dessen Angaben weiter.</summary>
internal sealed class Fertigungsdienst(FertigungDbContext db, INummernkreise nummern, IAktuellerBenutzer benutzer, IServiceProvider dienste, TimeProvider zeit) : IGrundliste
{
    private const int PlanquellenMax = 5;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private EinstellungEintrag? _einstellung;

    public DateTimeOffset Jetzt => zeit.GetUtcNow();

    public DateOnly Heute => Zeitgrenzen.Zu(Jetzt).Heute;

    public async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => _einstellung ??= await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    /// <summary>Letzter Tag des Übergangs ohne Chargenpflicht, solange er läuft; sonst null.</summary>
    public async Task<DateOnly?> UebergangAsync(CancellationToken ct) => (await EinstellungAsync(ct)).OhneChargeBis is { } bis && Heute <= bis ? bis : null;

    /// <summary>Gründe aus dem gemeinsamen Fehlerkatalog, sonst aus OCO1.</summary>
    public async Task<IReadOnlyList<Grund>> GruendeAsync(CancellationToken ct) => dienste.GetService<IGrundkatalog>() is { } katalog
        ? await katalog.AlleAsync(ct) : await EigeneAsync(ct);

    public async Task<IReadOnlyList<Grund>> EigeneAsync(CancellationToken ct = default) =>
        Grundregeln.Mit((await db.Gruende.AsNoTracking().ToListAsync(ct)).Select(g => new Grund(g.Schluessel, g.Art, g.Bezeichnung, g.Gesperrt)));

    /// <summary>Leerer Auftrag mit Nummer.</summary>
    public async Task<FertigungsauftragEintrag> NeuAsync(Fertigungsart art, CancellationToken ct)
    {
        var jetzt = Jetzt;
        return new()
        {
            Id = Guid.CreateVersion7(),
            Nummer = (await nummern.NaechsteAsync(Fertigungsregeln.Nummernkreis, ct)).Text,
            Art = art,
            ErstelltVon = benutzer.Name,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
        };
    }

    /// <summary>Übernimmt Teil, Kunde und Forderungen einer Auftragsposition als Abbild.</summary>
    public async Task AusAuftragAsync(FertigungsauftragEintrag a, AuftragInfo auftrag, AuftragspositionInfo p, CancellationToken ct)
    {
        (a.Auftrag, a.Auftragsposition, a.Partner, a.Kunde, a.Bestellnummer) = (auftrag.Nummer, p.Position, auftrag.Partner, auftrag.Kunde, auftrag.Bestellnummer);
        (a.Artikel, a.ArtikelIndex, a.Zeichnungsnummer, a.Bezeichnung) = (p.Artikel, p.Index, p.Zeichnungsnummer, p.Bezeichnung);
        (a.Werkstoff, a.Masse, a.Oberflaeche, a.Beistellung, a.Erstmuster, a.Zeugnis) = (p.Werkstoff, p.Masse, p.Oberflaeche, p.Beistellung, p.Erstmuster, p.Zeugnis);
        if (dienste.GetService<IKundenAuskunft>() is { } kunden)
        {
            a.Forderungen = Fertigungsjson.Schreibe((await kunden.VorgabenAsync(new(auftrag.Partner, Artikel: p.Artikel), ct)).Select(v => new Kundenforderung(v.Art.ToString(), v.Wert, v.WertText)).ToList());
        }
        if (p.Einheit != "STK")
        {
            a.Bemerkung = $"Bestellt sind {p.Menge.ToString("#,0.###", De)} {p.Einheit}. Bitte die Stückzahl prüfen.";
        }
    }

    /// <summary>Freigegebener Arbeitsplan: die genannte Version, sonst die geltende zum Artikel.</summary>
    public async Task<Arbeitsplan?> PlanAsync(int? kalkulation, int? version, string? artikel, string? index, CancellationToken ct)
    {
        if (dienste.GetService<IArbeitsplanAuskunft>() is not { } plaene)
        {
            return null;
        }
        var plan = kalkulation is { } k && version is { } v ? await plaene.LesenAsync(k, v, ct) : null;
        return plan ?? (artikel is not null ? await plaene.ZuArtikelAsync(artikel, index, ct) : null);
    }

    /// <summary>Kopiert den Arbeitsplan in den Auftrag und rechnet die Fertigungsmenge. Ab hier folgt er der Kalkulation nicht mehr.</summary>
    public async Task UebernehmenAsync(FertigungsauftragEintrag a, Arbeitsplan? plan, int menge, CancellationToken ct)
    {
        a.Arbeitsgaenge.Clear();
        a.Material.Clear();
        if (plan is null)
        {
            a.Mengen(menge, a.Einstellteile, a.AusschussProzent);
            if (a.Masse is not null)
            {
                // Zuschnitt nach Kundenmaß: ein Arbeitsgang und eine Platte, mehr weiß der Auftrag nicht.
                a.Arbeitsgaenge.Add(new() { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Nummer = "0010", Folge = 1, Bezeichnung = "Zuschneiden" });
                a.Material.Add(new() { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Zeile = 1, Bezeichnung = a.Bezeichnung, Artikel = a.Artikel, Werkstoff = a.Werkstoff, Masse = a.Masse, TeileJeZuschnitt = 1, Beigestellt = a.Beistellung });
            }
            return;
        }
        (a.Kalkulation, a.Kalkulationsversion) = (plan.Kalkulation, plan.Version);
        a.Zeichnungsnummer ??= plan.Zeichnungsnummer;
        a.Werkstoff ??= plan.Material.Count == 1 ? plan.Material[0].Werkstoff : null;
        a.Masse ??= plan.Material.Count == 1 ? plan.Material[0].Masse : null;
        a.Mengen(menge, plan.Einstellteile, plan.AusschussProzent);
        var plaetze = await ArbeitsplaetzeAsync(plan.Arbeitsgaenge.Select(g => g.Arbeitsplatz), ct);
        var einstellung = await EinstellungAsync(ct);
        foreach (var g in plan.Arbeitsgaenge)
        {
            var gruppe = g.Arbeitsplatz is { } platz ? plaetze.GetValueOrDefault(platz)?.Gruppe : null;
            a.Arbeitsgaenge.Add(new()
            {
                Id = Guid.CreateVersion7(),
                FertigungsauftragId = a.Id,
                Nummer = Gangnummer(g.Zeile),
                Folge = g.Zeile,
                Bezeichnung = g.Bezeichnung,
                Arbeitsplatz = g.Arbeitsplatz,
                Gruppe = gruppe,
                RuestzeitMin = g.RuestzeitMin,
                StueckzeitMin = g.StueckzeitMin,
                TeileJeEinheit = Math.Max(1, g.TeileJeEinheit),
                Bedienanteil = g.Bedienanteil,
                Fremd = g.Fremd,
                LieferzeitAt = g.LieferzeitAt,
                Kalkulationszeile = g.Zeile,
                Werkzeuge = g.Werkzeuge.Count == 0 ? null : Kurz(string.Join(", ", g.Werkzeuge), Fertigungsregeln.BemerkungMaxLaenge),
                PersonErfassen = einstellung.MitPerson.Contains(gruppe),
            });
        }
        Erstteilpflicht(a);
        var zeile = 0;
        foreach (var m in plan.Material)
        {
            a.Material.Add(new()
            {
                Id = Guid.CreateVersion7(),
                FertigungsauftragId = a.Id,
                Zeile = ++zeile,
                Bezeichnung = m.Bezeichnung,
                Artikel = m.Artikel,
                Werkstoff = m.Werkstoff,
                Masse = m.Masse,
                TeileJeZuschnitt = m.TeileJeZuschnitt,
                KgJeZuschnitt = m.KgJeZuschnitt,
                MengeJeTeil = m.MengeJeTeil,
                Einheit = m.Einheit,
                VerschnittProzent = m.VerschnittProzent,
                Beigestellt = m.Beigestellt || a.Beistellung,
            });
        }
        foreach (var u in plan.Unterteile)
        {
            a.Material.Add(new() { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Zeile = ++zeile, Bezeichnung = u.Bezeichnung, Artikel = u.Artikel, ArtikelIndex = u.Index, MengeJeTeil = u.Menge, Unterteil = u.Kalkulation });
        }
    }

    /// <summary>Aufträge desselben Teils, deren Arbeitsplan die Arbeitsvorbereitung schon einmal freigegeben hat: erst gleicher Index, dann der jüngste.</summary>
    public async Task<IReadOnlyList<Planquelle>> PlanquellenAsync(FertigungsauftragEintrag a, CancellationToken ct) =>
        a.Status != Fertigungsstatus.Angelegt || a.Artikel is null ? [] : await Planquellen(a)
            .OrderByDescending(x => x.ArtikelIndex == a.ArtikelIndex).ThenByDescending(x => x.FreigegebenAm).ThenByDescending(x => x.Nummer).Take(PlanquellenMax)
            .Select(x => new Planquelle(x.Nummer, x.ArtikelIndex, x.FreigegebenAm!.Value, x.Arbeitsgaenge.Count(g => g.Status != Gangstatus.Entfallen))).ToListAsync(ct);

    private IQueryable<FertigungsauftragEintrag> Planquellen(FertigungsauftragEintrag a) => db.Fertigungsauftraege.AsNoTracking()
        .Where(x => x.Artikel == a.Artikel && x.Id != a.Id && x.FreigegebenAm != null && x.Status != Fertigungsstatus.Abgebrochen && x.Arbeitsgaenge.Any(g => g.Status != Gangstatus.Entfallen));

    /// <summary>Kopiert die Arbeitsgänge eines früheren Auftrags desselben Teils. Mengen, Termin und Material bleiben, wie sie sind; gesperrte Arbeitsplätze nennt die Prüfung vor der Freigabe. null = die Vorlage gibt es nicht.</summary>
    public async Task<FertigungsauftragEintrag?> ArbeitsgaengeUebernehmenAsync(FertigungsauftragEintrag a, string? von, CancellationToken ct)
    {
        if (a.Artikel is null || await Planquellen(a).Include(x => x.Arbeitsgaenge).FirstOrDefaultAsync(x => x.Nummer == von, ct) is not { } vorlage)
        {
            return null;
        }
        var gaenge = vorlage.Folge.Where(g => g.Status != Gangstatus.Entfallen).ToList();
        var plaetze = await ArbeitsplaetzeAsync(gaenge.Select(g => g.Arbeitsplatz), ct);
        var einstellung = await EinstellungAsync(ct);
        a.Arbeitsgaenge.Clear();
        foreach (var g in gaenge)
        {
            var gruppe = g.Arbeitsplatz is { } platz ? plaetze.GetValueOrDefault(platz)?.Gruppe : null;
            var folge = a.Arbeitsgaenge.Count + 1;
            a.Arbeitsgaenge.Add(new()
            {
                Id = Guid.CreateVersion7(),
                FertigungsauftragId = a.Id,
                Nummer = Gangnummer(folge),
                Folge = folge,
                Bezeichnung = g.Bezeichnung,
                Arbeitsplatz = g.Arbeitsplatz,
                Gruppe = gruppe,
                RuestzeitMin = g.RuestzeitMin,
                StueckzeitMin = g.StueckzeitMin,
                TeileJeEinheit = g.TeileJeEinheit,
                Bedienanteil = g.Bedienanteil,
                Fremd = g.Fremd,
                LieferzeitAt = g.LieferzeitAt,
                Programm = g.Programm,
                // Ohne Version gilt die freigegebene Fassung der Liste, nicht die von damals.
                Werkzeugliste = g.Werkzeugliste,
                Werkzeuge = g.Werkzeuge,
                Pruefmitteltyp = g.Pruefmitteltyp,
                PersonErfassen = g.PersonErfassen || einstellung.MitPerson.Contains(gruppe),
            });
        }
        Erstteilpflicht(a);
        return vorlage;
    }

    private static string Gangnummer(int folge) => (folge * 10).ToString("0000", CultureInfo.InvariantCulture);

    private static void Erstteilpflicht(FertigungsauftragEintrag a)
    {
        if ((a.Erstmuster || a.Art == Fertigungsart.Muster) && a.Folge.FirstOrDefault(g => !g.Fremd) is { } erster)
        {
            erster.Pruefpflichten.Add(new() { Id = Guid.CreateVersion7(), ArbeitsgangId = erster.Id, Art = PruefpflichtEintrag.Erstteil, Herkunft = a.Erstmuster ? "Erstmuster verlangt der Kunde" : "Musterauftrag" });
        }
    }

    public static string Kurz(string text, int laenge) => text.Length <= laenge ? text : text[..(laenge - 2)] + " …";

    public async Task<IReadOnlyDictionary<string, ArbeitsplatzInfo>> ArbeitsplaetzeAsync(IEnumerable<string?> welche, CancellationToken ct)
    {
        var liste = welche.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return liste.Count == 0 || dienste.GetService<IArbeitsplatzAuskunft>() is not { } auskunft ? new Dictionary<string, ArbeitsplatzInfo>() : await auskunft.LesenAsync(liste, ct);
    }

    /// <summary>Erst hier geholt: Der Abgleich hängt an derselben Datenbank und wird selten gebraucht.</summary>
    public Task ChargenAbgleichenAsync(Guid auftrag) => dienste.GetRequiredService<Losabgleich>().VersuchenAsync(auftrag);

    /// <summary>Ein Artikel; null, wenn es ihn oder das Modul nicht gibt.</summary>
    public async Task<ArtikelInfo?> ArtikelAsync(string? nummer, CancellationToken ct) =>
        nummer is not null && dienste.GetService<IArtikelAuskunft>() is { } auskunft && await auskunft.LesenAsync([nummer], ct) is [var artikel, ..] ? artikel : null;

    /// <summary>Stammdaten des gefertigten Teils und aller Materialien.</summary>
    public async Task<IReadOnlyDictionary<string, ArtikelInfo>> ArtikelAsync(FertigungsauftragEintrag a, CancellationToken ct)
    {
        var nummern = a.Material.Select(m => m.Artikel).Append(a.Artikel).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return nummern.Count == 0 || dienste.GetService<IArtikelAuskunft>() is not { } auskunft ? new Dictionary<string, ArtikelInfo>() : (await auskunft.LesenAsync(nummern, ct)).ToDictionary(x => x.Nummer, StringComparer.Ordinal);
    }

    /// <summary>Was vor der Freigabe fehlt, für alle Aufträge mit je einer Abfrage der Nachbarn.</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Pruefzeile>>> PruefenAsync(IReadOnlyCollection<FertigungsauftragEintrag> auftraege, CancellationToken ct)
    {
        var plaetze = await ArbeitsplaetzeAsync(auftraege.SelectMany(a => a.Arbeitsgaenge).Select(g => g.Arbeitsplatz), ct);
        var nummern = auftraege.Select(a => a.Artikel).Concat(auftraege.SelectMany(a => a.Material).Select(m => m.Artikel)).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var artikel = nummern.Count == 0 || dienste.GetService<IArtikelAuskunft>() is not { } auskunft ? null : (await auskunft.LesenAsync(nummern, ct)).ToDictionary(a => a.Nummer, StringComparer.Ordinal);
        var kennt = dienste.GetService<IArbeitsplatzAuskunft>() is not null;
        return auftraege.ToDictionary(a => a.Id, a => (IReadOnlyList<Pruefzeile>)[Arbeitsplan(a), Arbeitsplatz(a, plaetze, kennt), Index(a, artikel), Material(a, artikel)]);
    }

    private static Pruefzeile Arbeitsplan(FertigungsauftragEintrag a) => new("Arbeitsplan", a.Letzter is null ? "Es gibt noch keinen Arbeitsgang." : null, true);

    private static Pruefzeile Arbeitsplatz(FertigungsauftragEintrag a, IReadOnlyDictionary<string, ArbeitsplatzInfo> plaetze, bool kennt)
    {
        List<string> texte = [];
        foreach (var g in a.Folge.Where(g => !g.Fremd && g.Status != Gangstatus.Entfallen))
        {
            if (g.Arbeitsplatz is null)
            {
                texte.Add($"Arbeitsgang {g.Nummer} hat keinen Arbeitsplatz.");
            }
            else if (kennt && (!plaetze.TryGetValue(g.Arbeitsplatz, out var p) || p.Gesperrt))
            {
                texte.Add($"Arbeitsplatz {g.Arbeitsplatz} {(p is null ? "gibt es nicht" : "ist gesperrt")}.");
            }
        }
        return new("Arbeitsplatz", texte.Count == 0 ? null : string.Join(" ", texte.Distinct()), false);
    }

    private static Pruefzeile Index(FertigungsauftragEintrag a, Dictionary<string, ArtikelInfo>? artikel)
    {
        const string Merkmal = "Index";
        if (a.Artikel is null || artikel is null)
        {
            return new(Merkmal, null, true);
        }
        if (!artikel.TryGetValue(a.Artikel, out var info))
        {
            return new(Merkmal, $"Artikel {a.Artikel} gibt es nicht.", true);
        }
        return new(Merkmal, info.Gesperrt ? $"Artikel {a.Artikel} ist gesperrt."
            : info.Status != "Freigegeben" ? $"Artikel {a.Artikel} ist noch nicht freigegeben."
            : !info.Zeichnungsteil ? null
            : a.ArtikelIndex is null ? "Der Zeichnungsindex fehlt."
            : info.FreigegebeneIndizes?.Contains(a.ArtikelIndex) == true ? null : $"Index {a.ArtikelIndex} ist nicht freigegeben.", true);
    }

    private static Pruefzeile Material(FertigungsauftragEintrag a, Dictionary<string, ArtikelInfo>? artikel)
    {
        var gesperrt = a.Material.Find(m => m.Artikel is { } nummer && artikel is not null && (!artikel.TryGetValue(nummer, out var info) || info.Gesperrt));
        var regenerat = artikel is null ? null : a.Material.Find(m => m.Artikel is { } nummer && artikel.GetValueOrDefault(nummer)?.Rezyklat is "Rezyklat" or "Mahlgut" && a.NurNeuware(artikel));
        return new("Material", a.Material.Count == 0 ? "Es ist kein Material genannt."
            : regenerat is not null ? $"{regenerat.Bezeichnung} ist Regenerat, für diesen Auftrag ist nur Neuware erlaubt."
            : gesperrt is not null ? $"Materialartikel {gesperrt.Artikel} ist gesperrt oder fehlt im Stamm."
            : a.Material.Exists(m => m.Artikel is null && m.Unterteil is null && !m.Beigestellt) ? "Einem Material ist noch kein Artikel zugeordnet." : null, false);
    }

    /// <summary>Vergibt neue Karten; alle früheren gelten danach nicht mehr.</summary>
    public void KartenAnlegen(FertigungsauftragEintrag a, int behaelter)
    {
        var jetzt = Jetzt;
        a.KartenUngueltig(jetzt);
        // Der Halt nach dem Umstellen wartet genau darauf.
        if (Haltdienst.Aendern(db, a, Haltdienst.NeueKarte(a.Nummer), null, jetzt))
        {
            GeaendertMelden(a);
        }
        var ab = a.Karten.Count == 0 ? 0 : a.Karten.Max(k => k.Nummer);
        for (var i = 1; i <= behaelter; i++)
        {
            a.Karten.Add(new() { Id = Guid.CreateVersion7(), FertigungsauftragId = a.Id, Nummer = ab + i, Stand = a.Kartenstand, Behaelter = i, Von = behaelter, GedrucktAm = jetzt, Chargen = Kartenchargen(a) });
        }
    }

    /// <summary>Was unter „Charge“ auf der Karte steht; null = noch keine zugeordnet.</summary>
    public static string? Kartenchargen(FertigungsauftragEintrag a) => a.Chargen is { Count: > 0 } c ? Kurz(string.Join(", ", c), Fertigungsregeln.BemerkungMaxLaenge) : null;

    public static Ereignisgang Ereignisgang(FertigungsauftragEintrag a, ArbeitsgangEintrag g) => new(g.Id, g.Nummer, g.Bezeichnung, g.Arbeitsplatz, g.Fremd, a.Fertigungsmenge);

    public static FertigungsauftragFreigegeben Freigegeben(FertigungsauftragEintrag a) => new(a.Nummer, a.Art, a.Artikel, a.ArtikelIndex, a.Menge, a.Fertigungsmenge, a.Endtermin, a.Auftrag, a.Auftragsposition, a.Einteilung,
        a.Kalkulation, a.Kalkulationsversion, [.. a.Folge.Where(g => g.Status != Gangstatus.Entfallen).Select(g => Ereignisgang(a, g))]);

    /// <summary>Meldet die Änderung eines freigegebenen Auftrags; vorher weiß noch niemand von ihm.</summary>
    public void GeaendertMelden(FertigungsauftragEintrag a)
    {
        if (Fertigungsregeln.Meldbar(a.Status))
        {
            db.Veroeffentlichen(new FertigungsauftragGeaendert(a.Nummer, a.Artikel, a.ArtikelIndex, a.Menge, a.Fertigungsmenge, a.Endtermin, [.. a.Halte.Select(h => h.Grund)],
                [.. a.Folge.Where(g => g.Status != Gangstatus.Entfallen).Select(g => Ereignisgang(a, g))]));
        }
    }

    /// <summary>Bricht ab; ein Ereignis gibt es nur, wenn er schon freigegeben war.</summary>
    public void Abbrechen(FertigungsauftragEintrag a, string grund)
    {
        var bekannt = a.Status != Fertigungsstatus.Angelegt;
        (a.Status, a.Abbruchgrund, a.BeendetAm, a.Wunsch) = (Fertigungsstatus.Abgebrochen, grund, Jetzt, null);
        a.KartenUngueltig(Jetzt);
        if (bekannt)
        {
            db.Veroeffentlichen(new FertigungsauftragAbgebrochen(a.Nummer, a.Artikel, a.ArtikelIndex, a.Menge, a.Letzter?.Gut ?? 0, a.Auftrag, a.Auftragsposition, a.Einteilung, grund));
        }
    }
}
