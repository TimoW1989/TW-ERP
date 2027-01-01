using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Holt den Preis einer Position zum Tag des Bestelleingangs: gültiges Angebot, sonst die Preisauskunft. Der Browser schickt nie einen gefundenen Preis; was hier nicht herkommt, gilt als Preis von Hand.
/// </summary>
internal sealed class Auftragspreise(AuftragDbContext db, IServiceProvider dienste, IBerechtigungen rechte)
{
    private const string OhneRecht = "Für Listenpreise fehlt Ihnen das Recht, Preislisten zu sehen.";

    /// <summary>Kennung in <see cref="Preisstand.Frage"/>: Menge und Preis hat die Annahme des Angebots festgelegt.</summary>
    public const string AusAnnahme = "angebot";

    /// <summary>Ebenso: Den Preis legt der Rahmen fest.</summary>
    public const string AusRahmen = "rahmen";

    private readonly Dictionary<string, IReadOnlyList<string>> _nummern = [];

    public static bool HatFundpreis(PositionEintrag p) => p.Art is Auftragspositionsart.Fertigteil or Auftragspositionsart.Artikel or Auftragspositionsart.Zuschnitt;

    /// <summary>Ein Teil nach Zeichnung ohne eigenen Artikel, der sich hier noch zuordnen lässt; aus dem Angebot auch danach, solange der Auftrag nicht bestätigt ist.</summary>
    public static bool TeilOhneArtikel(PositionEintrag p) => p.Angebotsposition is null ? p is { Art: Auftragspositionsart.Frei, Zeichnungsnummer: not null } && Persistenz.Preisstand.Aus(p.Preisstand)?.Frage != AusRahmen : Persistenz.Preisstand.Aus(p.Preisstand)?.OhneArtikel == true;

    private static string Frage(AuftragEintrag a, PositionEintrag p) => string.Join('|', a.Partner, a.Waehrung, a.Eingang.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        p.Art == Auftragspositionsart.Zuschnitt && Zuschnitt(p)?.Werkstoff is not null ? "" : p.Artikel, p.ArtikelIndex, p.Menge.ToString("0.######", CultureInfo.InvariantCulture), p.Einheit,
        p.Art == Auftragspositionsart.Zuschnitt ? Auftragsjson.Schreibe(Zuschnitt(p)) : null);

    private static Zuschnittdaten? Zuschnitt(PositionEintrag p) => Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt);

    /// <summary>Fragt den Preis neu, wenn sich etwas geändert hat, wonach er sich richtet; sonst bleibt der Preis, den der Kunde kennt.</summary>
    /// <param name="immer">Auch ohne Änderung, z. B. wenn es bisher keinen gab.</param>
    public async Task HolenAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct, bool immer = false)
    {
        var frage = Frage(a, p);
        if (Preisstand.Aus(p.Preisstand) is { } bisher && (bisher.Frage is AusAnnahme or AusRahmen || (bisher.Frage == frage && !immer && p.Fundpreis is not null)))
        {
            return;
        }
        var (auskunft, preis) = await AuskunftAsync(a, p, ct);
        IReadOnlyList<Angebotspreis> angebote = p.Art == Auftragspositionsart.Zuschnitt || p.Artikel is null ? [] : [.. (await AngeboteAsync(a, p, ct)).Select(x => InWaehrung(x, a.Waehrung))];
        var wahl = Preisfindung.Waehle(a.Eingang, p.ArtikelIndex, [.. angebote.Select(Stand)], auskunft);
        var gewaehlt = wahl.Angebot is { } gilt ? angebote.FirstOrDefault(x => Kennung(x) == gilt.Kennung) : null;
        (p.Fundpreis, p.Preiseinheit, p.Preisquelle) = (wahl.Betrag, wahl.Preiseinheit, wahl.Quelle);
        (p.Kalkulation, p.Kalkulationsversion) = (gewaehlt?.Kalkulation, gewaehlt?.Kalkulationsversion);
        var vereinbarung = wahl.Quelle == Auftragspreisquelle.Preisliste ? preis?.Vereinbarung : null;
        var erfasst = Betriebsuhr.Tag(a.ErstelltAm);
        p.LieferzeitAt ??= gewaehlt?.LieferzeitAt;
        List<string> hinweise = [.. wahl.Hinweise];
        if (wahl.Quelle == Auftragspreisquelle.Preisliste && preis is not null)
        {
            hinweise.AddRange(preis.Hinweise.Where(h => h.Warnung && h.Art is not (Preishinweisart.RezyklatVorgabe or Preishinweisart.Rundung or Preishinweisart.AusgangsdickePruefen)).Select(h => h.Text));
        }
        if (p.Artikel is { } artikel && p.Art != Auftragspositionsart.Zuschnitt && await LetzterAsync(a, artikel, ct) is { } letzter)
        {
            hinweise.Add(letzter);
        }
        var offen = angebote.FirstOrDefault(x => x.Offen && x.GueltigBis >= a.Eingang);
        p.Preisstand = new Preisstand(frage, a.Eingang, wahl.Herkunft, wahl.KeinPreis, preis?.Position, hinweise, preis?.Hinweise.FirstOrDefault(h => h.Art == Preishinweisart.Plattenformat)?.Text,
            preis?.Hinweise.FirstOrDefault(h => h.Art == Preishinweisart.RezyklatVorgabe)?.Text, (gewaehlt ?? offen) is { } bezug ? Kennung(bezug) : null, offen is not null,
            Mengenhinweis: gewaehlt is not null ? gewaehlt.Mengenhinweis : wahl.Quelle == Auftragspreisquelle.Preisliste && preis?.Position?.Groessere.OrderBy(g => g.Menge).FirstOrDefault(g => g.Ersparnis > 0) is { } g ? Mengentext(g) : null,
            VorNachlass: gewaehlt?.VorNachlass, Vereinbarung: vereinbarung is null ? null : new(vereinbarung.Nummer, vereinbarung.Von, vereinbarung.Standard is { } s ? Betrag(s, p.Menge) : null, vereinbarung.AusAngebot, vereinbarung.Geprueft),
            AbgelaufenAm: gewaehlt?.GueltigBis < erfasst ? gewaehlt.GueltigBis : null, Artikelwerkstoff: Preisstand.Aus(p.Preisstand)?.Artikelwerkstoff).AlsJson();
    }

    private static decimal Betrag(Preisangabe preis, decimal menge) => preis.Mindestpreis is { } mindest ? Geldrundung.FuerMindestpreis(mindest, menge, (int)preis.Preismenge) : preis.Betrag;

    private static string Mengentext(Mengenvorteil g) => $"{Auftragsregeln.Zahl(g.Menge)} {Einheiten.Anzeige(g.Einheit)} wären {Auftragsregeln.Betrag(g.Ersparnis)}\u00a0{(g.Waehrung == "EUR" ? "€" : g.Waehrung)} günstiger";

    /// <summary>Hinweise zum Preis für den Vertrieb. Der zur günstigeren Menge gilt nur, solange der gefundene Preis gilt.</summary>
    public static IReadOnlyList<string> Hinweise(PositionEintrag p, Preisstand? stand) =>
        stand is null ? [] : stand.Mengenhinweis is { } menge && p.Preisquelle != Auftragspreisquelle.Hand ? [.. stand.Hinweise, menge] : stand.Hinweise;

    private async Task<(Auskunftsstand Stand, Preisergebnis? Preis)> AuskunftAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct)
    {
        if (dienste.GetService<IPreisAuskunft>() is not { } auskunft)
        {
            return (new(null, 1, null, "Das Modul Preise ist nicht installiert."), null);
        }
        var zuschnitt = p.Art == Auftragspositionsart.Zuschnitt ? Zuschnitt(p)?.Anfrage() : null;
        Task<Preisergebnis> FrageAsync(decimal? je) => auskunft.PreisAsync(new(a.Eingang, new Menge(p.Menge, p.Einheit), zuschnitt?.Werkstoff is not null ? null : p.Artikel, a.Partner, zuschnitt is null ? p.ArtikelIndex : null, je, Zuschnitt: zuschnitt), ct);
        var e = await FrageAsync(null);
        if (e.Preis is { Preismenge: not (1m or 10m or 100m or 1000m) })
        {
            e = await FrageAsync(1m);
        }
        if (zuschnitt?.Werkstoff is not null)
        {
            p.Artikel = e.Zuschnitt?.Platte;
        }
        var grund = !await rechte.HatAsync(PreiseRechte.ListeSehen, ct) ? OhneRecht
            : e.Preis is not { } preis ? e.KeinPreis ?? "Es gibt keinen Preis."
            : preis.Waehrung != a.Waehrung ? $"Der Preis steht in {preis.Waehrung}, der Auftrag in {a.Waehrung}; umgerechnet wird nicht." : null;
        if (grund is not null)
        {
            return (new(null, e.Preis is { } x ? (int)x.Preismenge : 1, null, grund), e);
        }
        var je = (int)e.Preis!.Preismenge;
        return (new(Betrag(e.Preis, p.Menge), je, e.Preis.Herkunft.Text, null), e);
    }

    private async Task<IReadOnlyList<Angebotspreis>> AngeboteAsync(AuftragEintrag a, PositionEintrag p, CancellationToken ct) =>
        dienste.GetService<IAngebotAuskunft>() is { } angebote ? await angebote.PreiseAsync(await NummernAsync(a.Partner, ct), p.Artikel!, p.Menge, p.Einheit, ct) : [];

    /// <summary>Umgerechnet wird nicht: Ein Angebot in anderer Währung nennt keinen Preis.</summary>
    private static Angebotspreis InWaehrung(Angebotspreis x, string waehrung) =>
        x.Waehrung == waehrung || x.Preis is null ? x : x with { Preis = null, Hinweis = null, KeinPreis = $"Der Preis steht in {x.Waehrung}, der Auftrag in {waehrung}; umgerechnet wird nicht." };

    /// <summary>Die Nummer des Kunden und die, die sein Satz ersetzt: Ältere Belege tragen sie noch.</summary>
    public async Task<IReadOnlyList<string>> NummernAsync(string partner, CancellationToken ct) => _nummern.TryGetValue(partner, out var bekannt) ? bekannt
        : _nummern[partner] = dienste.GetService<IKundenAuskunft>() is { } kunden && await kunden.LesenAsync(partner, ct) is { } k ? [.. k.FruehereNummern.Append(k.Nummer).Append(partner).Distinct()] : [partner];

    /// <summary>Was derselbe Kunde zuletzt für den Artikel bezahlt hat; nur zum Vergleich. Ein Preis, der zu einem anderen Teil gehört, zählt nicht.</summary>
    private async Task<string?> LetzterAsync(AuftragEintrag a, string artikel, CancellationToken ct)
    {
        var nummern = await NummernAsync(a.Partner, ct);
        return await db.Auftraege.AsNoTracking().Where(x => nummern.Contains(x.Partner) && x.Id != a.Id && x.Art != Auftragsart.Rahmen && x.Status != Auftragsstatus.Storniert)
            .SelectMany(x => x.Positionen.Where(p => p.Artikel == artikel && p.Art != Auftragspositionsart.Zuschnitt && p.Artikelgrund == null && p.Preis != null && p.Status != Positionsstatus.Storniert), (x, p) => new { x.Nummer, x.Waehrung, x.Eingang, p.Preis, p.Preiseinheit, p.Einheit, p.Menge })
            .OrderByDescending(x => x.Eingang).ThenByDescending(x => x.Nummer).FirstOrDefaultAsync(ct) is { } l
            ? $"Zuletzt {Auftragsregeln.Betrag(l.Preis!.Value)} {l.Waehrung} je {(l.Preiseinheit == 1 ? "" : $"{l.Preiseinheit} ")}{Einheiten.Anzeige(l.Einheit)} bei {Auftragsregeln.Zahl(l.Menge)} (Auftrag {l.Nummer} vom {Auftragsregeln.Tag(l.Eingang)})." : null;
    }

    private static string Kennung(Angebotspreis a) => string.Create(CultureInfo.InvariantCulture, $"{a.Nummer}/{a.Version}");

    private static Angebotsstand Stand(Angebotspreis a) => new(Kennung(a), a.Angebotsdatum, a.GueltigBis, a.Index, a.Preis, a.Preiseinheit, a.Hinweis, a.KeinPreis);

    /// <summary>Zuschläge und Mindestauftragswert zum ganzen Auftrag; gerechnet wird im Modul Preise. Leer, solange ein Preis fehlt.</summary>
    /// <returns>Was sich nicht rechnen ließ.</returns>
    public async Task<IReadOnlyList<string>> ZuschlaegeAsync(AuftragEintrag a, CancellationToken ct)
    {
        a.Zuschlaege = null;
        var waren = a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art) && p.Status != Positionsstatus.Storniert).ToList();
        if (waren.Count == 0 || waren.Exists(p => p.Wert is null || p.Menge == 0) || dienste.GetService<IPreisAuskunft>() is not { } auskunft)
        {
            return [];
        }
        var regeln = await auskunft.BelegregelnAsync(new(a.Zuschlagstag, [.. waren.Select(Ware)], a.Partner, a.Waehrung), ct);
        // Ein Rahmen vereinbart eine Mindestabrufmenge; der Mindermengenzuschlag gilt je Abruf nur, wenn er ihn ausdrücklich vorsieht.
        var zeilen = a.Art == Auftragsart.Auftrag || a is { Art: Auftragsart.Abruf, MindermengeJeAbruf: true } ? Auftragszuschlaege.Zeilen(regeln) : [.. Auftragszuschlaege.Zeilen(regeln).Where(z => !z.Mindermenge)];
        a.Zuschlaege = zeilen.Count == 0 ? null : Auftragsjson.Schreibe(zeilen);
        return [.. regeln.Hinweise.Select(h => h.Text).Distinct()];
    }

    private static Belegposition Ware(PositionEintrag p) => Preisstand.Aus(p.Preisstand)?.Ware is { } ware
        ? ware with { Nr = p.Nummer, Positionswert = p.Wert!.Value, Groessere = [] }
        // Ein Teil ohne Listenpreis hat kein Material in den Preisgruppen; sein Gewicht zählt nur für Zuschläge je kg.
        : new(p.Nummer, p.Wert!.Value, p.GewichtKg is { } kg && p.Einheit == "STK" ? kg * p.Menge : null);
}
