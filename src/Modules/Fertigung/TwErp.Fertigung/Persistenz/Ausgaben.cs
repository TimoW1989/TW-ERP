using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Dms.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Listen;
using TwErp.Material.Contracts;

namespace TwErp.Fertigung.Persistenz;

// Antworten an die Oberfläche. Kosten und Preise kennt das Modul nicht; was nur manche sehen dürfen, nimmt der Feldfilter nach Namen heraus (Feldnamen in FertigungBerechtigungen).

/// <summary>Zeile der Arbeitsliste CO05.</summary>
/// <param name="Gut">Gute Stück des letzten Arbeitsgangs.</param>
/// <param name="NeuerIndex">Inzwischen aktueller Zeichnungsindex, über den noch zu entscheiden ist.</param>
/// <param name="Arbeitsgang">Wo der Auftrag gerade steht.</param>
/// <param name="Pruefung">Was vor der Freigabe fehlt; nur bei angelegten.</param>
internal sealed record Auftragszeile(string Nummer, int Version, Fertigungsart Art, Fertigungsstatus Status, string? Artikel, string? Index, string Bezeichnung, int Menge, int Gut, DateOnly? Endtermin, bool Ueberfaellig,
    string? Auftrag, int? Auftragsposition, string? Kunde, string? Arbeitsgang, IReadOnlyList<string> Halt, bool Kundenaenderung, string? NeuerIndex, IReadOnlyList<Pruefzeile>? Pruefung = null)
{
    public bool Freigebbar => Status == Fertigungsstatus.Angelegt && Halt.Count == 0 && !Kundenaenderung && Pruefung?.Any(p => p is { Sperrt: true, Text: not null }) == false;
}

/// <summary>Treffer der Liste; <c>Aehnlich</c>: nichts passte genau, gezeigt sind ähnliche.</summary>
/// <param name="OhneChargeBis">Letzter Tag, an dem sich Stück ohne Charge melden lassen; null = die Chargenpflicht gilt.</param>
internal sealed record Fertigungsseite(IReadOnlyList<Auftragszeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich, IReadOnlyDictionary<string, int> Zahlen, DateOnly? OhneChargeBis) : Listenseite<Auftragszeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <summary>Position eines Kundenauftrags, zu der ein Fertigungsauftrag fehlt.</summary>
/// <param name="Rest">Menge ohne Fertigungsauftrag und ohne Geliefertes.</param>
/// <param name="Termin">Frühester zugesagter Versandtag des Rests; null, solange keiner zugesagt ist.</param>
/// <param name="Frei">Steht ohne Artikel im Auftrag: Ob es gefertigt oder zugekauft wird, weiß nur ein Mensch.</param>
/// <param name="Halt">Position oder Kundenauftrag ruht.</param>
/// <param name="AusgeblendetVon">Wer entschieden hat, dass sie keinen Fertigungsauftrag braucht.</param>
/// <param name="Abweichung">Es fehlt kein Fertigungsauftrag, aber so viele Stück sind mehr (über null) oder weniger eingeplant, als noch zu liefern ist.</param>
/// <param name="Fertigungsauftraege">Alle zur Position, ohne abgebrochene.</param>
internal sealed record Fehlzeile(string Auftrag, int Auftragsposition, string? Kunde, string? Artikel, string? Index, string Bezeichnung, decimal Menge, decimal Rest, string Einheit, DateOnly? Termin, bool Halt, bool Frei,
    string? AusgeblendetVon, DateTimeOffset? AusgeblendetAm, int Abweichung, IReadOnlyList<string> Fertigungsauftraege);

/// <param name="Offen">Alle, die noch fehlen, gleich was gesucht ist; freie Teile zählen nicht mit.</param>
/// <param name="Frei">Alle freien Teile, über die noch niemand entschieden hat.</param>
/// <param name="Ausgeblendet">Alle, die keinen Fertigungsauftrag brauchen.</param>
/// <param name="Abweichend">Alle, bei denen mehr oder weniger eingeplant ist als bestellt.</param>
internal sealed record Fehlseite(IReadOnlyList<Fehlzeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, int Offen, int Frei, int Ausgeblendet, int Abweichend) : Listenseite<Fehlzeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <param name="Offen">Stück, die der Arbeitsgang noch zu melden hat; Vorbelegung der Rückmeldung.</param>
/// <param name="SollMin">Bei der Fertigungsmenge.</param>
/// <param name="SollGemeldetMin">Bei der gemeldeten Menge; daran misst sich die Abweichung.</param>
internal sealed record Gangausgabe(Guid Id, string Nummer, int Version, string Bezeichnung, string? Arbeitsplatz, string? Platz, string? Gruppe, bool Fremd, int? LieferzeitAt, bool Mannlos, decimal Bedienanteil, Gangstatus Status, Zeitphase? Phase,
    DateTimeOffset? LaeuftSeit, int Eingang, int Offen, Mengenstand Mengen, decimal? Ausschussquote, decimal RuestzeitMin, decimal StueckzeitMin, int TeileJeEinheit, decimal SollMin, decimal? SollGemeldetMin,
    decimal IstRuestenMin, decimal IstFertigenMin, decimal IstUngetrenntMin, decimal IstMin, decimal? AbweichungMin, decimal? AbweichungProzent, string? Programm, string? Werkzeugliste, int? Werkzeuglistenversion, string? Werkzeuge,
    string? Pruefmitteltyp, bool PersonErfassen, bool NurFertig, bool MitRuesten, int? Kalkulationszeile, IReadOnlyList<Pflichtausgabe> Pruefpflichten);

internal sealed record Pflichtausgabe(string Art, bool Pflicht, string Herkunft);

internal sealed record Materialausgabe(Guid Id, int Zeile, string Bezeichnung, string? Artikel, string? Index, string? Werkstoff, string? Masse, int? TeileJeZuschnitt, decimal? KgJeZuschnitt, decimal MengeJeTeil, string Einheit, decimal VerschnittProzent, bool Beigestellt, int? Unterteil,
    decimal Bedarf, decimal? BedarfKg, bool Chargenpflichtig, bool Zuschnitte, string Bedarfseinheit, decimal ZugeordnetKg, decimal Offen, decimal? MehrKg, decimal? MehrProzent, IReadOnlyList<Einsatzausgabe> Einsaetze);

/// <summary>Zugeordnetes Material oder zurückgelegter Rest.</summary>
/// <param name="Schmelze">Aus dem Stand der Charge, ebenso Lieferantencharge und Zeugnisse.</param>
/// <param name="Sperre">Warum die Charge nicht verwendet werden darf; null = frei.</param>
/// <param name="Restart">Welche Maße ein Rest braucht: platte, stange oder menge.</param>
/// <param name="Resteinheit">Einheit, in der ein Rest ohne Maße gemeldet wird.</param>
/// <param name="RestBreiteMm">Vorbelegung aus der Charge, sonst dem Artikel.</param>
/// <param name="AufkleberFehlt">Ein Reststück liegt noch ohne Aufkleber da.</param>
internal sealed record Einsatzausgabe(Guid Id, Materialbuchung Art, string? Charge, decimal Menge, string Einheit, decimal MasseKg, string? Restcharge, string? Masse, DateTimeOffset Zeit, string Melder, string? Grund,
    string? Schmelze, string? LieferantenCharge, IReadOnlyList<string> Zeugnisse, string? Sperre, string? Restart, string? Resteinheit, decimal? RestBreiteMm, decimal? RestDickeMm, bool AufkleberFehlt);

/// <param name="VonHand">Lässt sich in CO02 und CO11 lösen; andere löst ihr Auslöser.</param>
internal sealed record Haltausgabe(string Grund, DateTimeOffset Seit, bool VonHand);

internal sealed record Kartenausgabe(int Nummer, int Behaelter, int Von, int Stand, DateTimeOffset GedrucktAm, bool Gueltig);

/// <summary>Zeichnung zum Index am Auftrag, nie „die aktuelle“ (F5).</summary>
internal sealed record Zeichnungsausgabe(Guid Dokument, int Version, string Dateiname);

/// <summary>Früherer Fertigungsauftrag desselben Teils, aus dem sich der Arbeitsplan übernehmen lässt.</summary>
internal sealed record Planquelle(string Nummer, string? Index, DateTimeOffset FreigegebenAm, int Arbeitsgaenge);

/// <summary>Position des Kundenauftrags, zu der gefertigt wird.</summary>
/// <param name="Abweichung">So viele Stück sind mit allen Fertigungsaufträgen mehr (über null) oder weniger eingeplant, als noch zu liefern ist.</param>
internal sealed record Bestellstand(decimal Bestellt, decimal Geliefert, int Abweichung);

/// <param name="Bestellung">Nur an geltenden zu einem Kundenauftrag, nicht am Gerät.</param>
/// <param name="Fertigungslos">Charge der gefertigten Teile.</param>
/// <param name="IndexGesperrt">Beibehalten geht dann nicht.</param>
/// <param name="SchonGemeldet">Stück, die schon nach dem bisherigen Index gemeldet sind.</param>
/// <param name="Materialhinweis">Was am Material noch fehlt, bevor sich Stück melden lassen, oder wofür keines zugeordnet ist.</param>
/// <param name="Abgleichhindernis">Warum Fertigungslos oder Reststück nicht als Charge dastehen; der Abgleich läuft weiter.</param>
/// <param name="Fehlmenge">Gute Stück, die nach dem, was fertig gemeldet ist, zur Menge fehlen.</param>
/// <param name="Planquellen">Nur vor der Freigabe; der beste Vorschlag steht vorn.</param>
internal sealed record Auftragsausgabe(string Nummer, int Version, Fertigungsart Art, Fertigungsstatus Status, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung, string? Werkstoff, string? Masse, string? Oberflaeche,
    int Menge, int Einstellteile, decimal AusschussProzent, int Fertigungsmenge, DateOnly? Endtermin, string? Partner, string? Kunde, string? Bestellnummer, string? Auftrag, int? Auftragsposition, int? Einteilung,
    int? Kalkulation, int? Kalkulationsversion, bool Beistellung, bool Erstmuster, string? Zeugnis, IReadOnlyList<Kundenforderung> Forderungen, Kundenwunsch? Wunsch, string? Bemerkung,
    string? FreigegebenVon, DateTimeOffset? FreigegebenAm, string? Abbruchgrund, string ErstelltVon, DateTimeOffset ErstelltAm, bool Begonnen, IReadOnlyList<Gangausgabe> Arbeitsgaenge, IReadOnlyList<Materialausgabe> Material,
    IReadOnlyList<Haltausgabe> Halte, IReadOnlyList<Kartenausgabe> Karten, IReadOnlyList<Pruefzeile> Pruefung, Zeichnungsausgabe? Zeichnung, decimal SollGesamtMin, decimal IstGesamtMin, IReadOnlyList<Anrechnung> Angerechnet, Bestellstand? Bestellung,
    string? Fertigungslos, string? NeuerIndex, bool IndexGesperrt, int SchonGemeldet, string? Materialhinweis, string? Abgleichhindernis, int Fehlmenge, IReadOnlyList<Planquelle> Planquellen);

/// <summary>Antwort auf einen Scan.</summary>
/// <param name="Kartenfehler">Karte ist ersetzt oder unbekannt; dann lässt sich mit ihr nichts melden.</param>
/// <param name="Naechster">Arbeitsgang, der jetzt dran ist: erst der laufende, dann der nächste offene am gewählten Platz.</param>
/// <param name="Hinweis">Z. B. dass am gewählten Arbeitsplatz nichts offen ist.</param>
/// <param name="Felder">Zusätzliche Felder anderer Module für die Fertigmeldung.</param>
internal sealed record Scanausgabe(Auftragsausgabe Fertigungsauftrag, int? Karte, string? Kartenfehler, Guid? Naechster, string? Hinweis, IReadOnlyList<Maskenfeld> Felder);

internal sealed record Vorratszeile(string Nummer, Guid Gang, string Gangnummer, string Gangbezeichnung, string? Arbeitsplatz, string? Artikel, string? Index, string Bezeichnung, int Offen, DateOnly? Endtermin, bool Ueberfaellig, Gangstatus Status, DateTimeOffset? LaeuftSeit, bool Halt);

internal sealed record Vorratsplatz(string Nummer, string Bezeichnung, int Offen);

internal sealed record Vorrat(IReadOnlyList<Vorratsplatz> Plaetze, IReadOnlyList<Vorratszeile> Zeilen);

/// <param name="Storniert">Diese Meldung ist zurückgenommen.</param>
/// <param name="Letzte">Lässt sich zurücknehmen oder berichtigen.</param>
internal sealed record Meldungsausgabe(Guid Id, Guid Gang, string Gangnummer, Meldungsart Art, DateTimeOffset Zeit, Meldequelle Quelle, string Melder, string? Person, Zeitphase? Phase, decimal DauerMin, string? Grund, string? Begruendung, string? Materialgrund, string? Bemerkung,
    IReadOnlyList<Mengenzeile> Zeilen, bool Storniert, bool Letzte);

/// <summary>Baut die Antworten; alles aus Nachbarmodulen ist freiwillig.</summary>
internal sealed class Ausgabedienst(FertigungDbContext db, Fertigungsdienst dienst, IServiceProvider dienste)
{
    public async Task<Auftragsausgabe> AusgabeAsync(FertigungsauftragEintrag a, CancellationToken ct, bool amGeraet = false)
    {
        var plaetze = await dienst.ArbeitsplaetzeAsync(a.Arbeitsgaenge.Select(g => g.Arbeitsplatz), ct);
        var einstellung = await dienst.EinstellungAsync(ct);
        var pruefung = a.Status == Fertigungsstatus.Angelegt ? (await dienst.PruefenAsync([a], ct))[a.Id] : [];
        var artikel = await dienst.ArtikelAsync(a, ct);
        List<Gangausgabe> gaenge = [.. a.Folge.Select(g => Gang(a, g, g.Arbeitsplatz is { } p ? plaetze.GetValueOrDefault(p)?.Bezeichnung : null, einstellung))];
        var zaehlt = gaenge.Where(g => g.Status != Gangstatus.Entfallen).ToList();
        return new(a.Nummer, a.Version, a.Art, a.Status, a.Artikel, a.ArtikelIndex, a.Zeichnungsnummer, a.Bezeichnung, a.Werkstoff, a.Masse, a.Oberflaeche, a.Menge, a.Einstellteile, a.AusschussProzent, a.Fertigungsmenge, a.Endtermin,
            a.Partner, a.Kunde, a.Bestellnummer, a.Auftrag, a.Auftragsposition, a.Einteilung, a.Kalkulation, a.Kalkulationsversion, a.Beistellung, a.Erstmuster, a.Zeugnis, Fertigungsjson.Lies<List<Kundenforderung>>(a.Forderungen) ?? [], a.Offen, a.Bemerkung,
            a.FreigegebenVon, a.FreigegebenAm, a.Abbruchgrund, a.ErstelltVon, a.ErstelltAm, a.Begonnen, gaenge,
            await MaterialAsync(a, artikel, ct),
            [.. a.Halte.OrderBy(h => h.Seit).Select(h => new Haltausgabe(h.Grund, h.Seit, h is { Modul: FertigungModule.Kennung, Objektart: FertigungsauftragEintrag.Objektart }))],
            [.. a.Karten.OrderBy(k => k.Nummer).Select(k => new Kartenausgabe(k.Nummer, k.Behaelter, k.Von, k.Stand, k.GedrucktAm, k.ErsetztAm is null))],
            pruefung, await ZeichnungAsync(a, ct), zaehlt.Sum(g => g.SollMin), zaehlt.Sum(g => g.IstMin), a.Stand.Angerechnet ?? [], amGeraet ? null : await BestellungAsync(a, ct),
            a.Fertigungslos, a.NeuerIndex, a.Halte.Exists(h => h is { Modul: Sperrabgleich.Modul, Objektart: Sperrabgleich.Artikelindex }), a.Gemeldet, Materialhinweis(a, artikel, await dienst.UebergangAsync(ct)), a.AbgleichOffen ? a.Abgleichhindernis : null, a.Fehlmenge, amGeraet ? [] : await dienst.PlanquellenAsync(a, ct));
    }

    private async Task<Bestellstand?> BestellungAsync(FertigungsauftragEintrag a, CancellationToken ct)
    {
        if (a.Auftrag is null || a.Status == Fertigungsstatus.Abgebrochen || dienste.GetService<IAuftragAuskunft>() is not { } auskunft
            || (await auskunft.LesenAsync(a.Auftrag, ct))?.Positionen.FirstOrDefault(p => p.Position == a.Auftragsposition && !p.Storniert) is not { } p)
        {
            return null;
        }
        var deckung = new Deckungsrechnung(p.Teilmengen.Select(Auftragsabgleich.Bedarf), (await Auftragsabgleich.DeckungenAsync(db, [a.Auftrag], ct))[(a.Auftrag, p.Position)]);
        return new(p.Menge, p.Teilmengen.Sum(t => t.Geliefert), deckung.Abweichung);
    }

    /// <summary>Welchem Material die Charge fehlt. Wer ohne sie melden durfte, sieht es bis zuletzt: Dann ist die Herkunft der Teile nicht nachgewiesen.</summary>
    private static string? Materialhinweis(FertigungsauftragEintrag a, IReadOnlyDictionary<string, ArtikelInfo> artikel, DateOnly? uebergang)
    {
        if (a.Status is Fertigungsstatus.Angelegt or Fertigungsstatus.Abgebrochen)
        {
            return null;
        }
        var pflichtig = artikel.Values.Where(x => x.Chargenpflichtig).Select(x => x.Nummer).ToHashSet(StringComparer.Ordinal);
        var ohne = Rueckmeldedienst.OhneCharge(a, pflichtig);
        var was = string.Join(", ", ohne.Select(m => m.Bezeichnung));
        return ohne.Count == 0 ? Rueckmeldedienst.Knapp(a, Math.Min(a.Gemeldet, a.Fertigungsmenge), pflichtig) is { } knapp ? $"{knapp}{(Fertigungsregeln.Meldbar(a.Status) ? " Bitte das übrige Material scannen." : " Woraus die übrigen sind, ist nicht nachgewiesen.")}" : null
            : a.Arbeitsgaenge.Exists(g => g.Mengen.Summe > 0) ? $"Es sind Teile ohne Charge gemeldet: {was}. Woraus sie sind, ist nicht nachgewiesen.{(Fertigungsregeln.Meldbar(a.Status) ? " Klebt am Material ein Aufkleber, bitte scannen." : "")}"
            : $"Noch keine Charge zugeordnet: {was}. Bitte den Aufkleber am Material scannen.{(uebergang is { } bis ? $" Hat es noch keinen, geht es bis {bis:dd.MM.yyyy} auch ohne." : "")}";
    }

    private static Gangausgabe Gang(FertigungsauftragEintrag a, ArbeitsgangEintrag g, string? platz, EinstellungEintrag einstellung)
    {
        decimal Soll(int menge) => Zeitrechnung.Soll(g.RuestzeitMin, g.StueckzeitMin, menge, g.TeileJeEinheit);
        decimal? gemeldet = g.Status == Gangstatus.Fertig && !g.Fremd ? Soll(g.Mengen.Summe) : null;
        var abweichung = gemeldet is { } soll && g.IstMin > 0m ? Zeitrechnung.Abweichung(soll, g.IstMin) : null;
        return new(g.Id, g.Nummer, g.Version, g.Bezeichnung, g.Arbeitsplatz, platz, g.Gruppe, g.Fremd, g.LieferzeitAt, g.Bedienanteil == 0m && !g.Fremd, g.Bedienanteil, g.Status, g.Phase, g.LaeuftSeit, a.Eingang(g), Math.Max(0, a.Eingang(g) - g.Mengen.Summe), g.Mengen,
            Mengenregeln.Ausschussquote(g.Mengen), g.RuestzeitMin, g.StueckzeitMin, g.TeileJeEinheit, Soll(a.Fertigungsmenge), gemeldet, g.IstRuestenMin, g.IstFertigenMin, g.IstUngetrenntMin, g.IstMin, abweichung?.Minuten, abweichung?.Prozent,
            g.Programm, g.Werkzeugliste, g.Werkzeuglistenversion, g.Werkzeuge, g.Pruefmitteltyp, g.PersonErfassen, g.Fremd || einstellung.NurFertig.Contains(g.Gruppe), g.RuestzeitMin > 0m, g.Kalkulationszeile,
            [.. g.Pruefpflichten.OrderBy(p => p.Art, StringComparer.Ordinal).Select(p => new Pflichtausgabe(p.Art, p.Pflicht, p.Herkunft))]);
    }

    private async Task<IReadOnlyList<Materialausgabe>> MaterialAsync(FertigungsauftragEintrag a, IReadOnlyDictionary<string, ArtikelInfo> artikel, CancellationToken ct)
    {
        Dictionary<string, Chargenlage> lagen = [];
        if (dienste.GetService<IChargen>() is { } chargen)
        {
            foreach (var c in a.Gebucht.Select(e => e.Charge).OfType<string>().Distinct(StringComparer.Ordinal))
            {
                if (await chargen.LageAsync(c, ct) is { } lage)
                {
                    lagen[c] = lage;
                }
            }
        }
        var gebucht = a.Gebucht;
        return [.. a.Material.OrderBy(m => m.Zeile).Select(m =>
        {
            var bedarf = m.Bedarf(a.Fertigungsmenge);
            var soll = Materialdienst.Soll(m, a.Fertigungsmenge);
            var info = m.Artikel is { } nummer ? artikel.GetValueOrDefault(nummer) : null;
            var eigene = gebucht.Where(e => e.MaterialId == m.Id).ToList();
            var kg = Materialdienst.NettoKg(a, m.Id);
            var menge = eigene.Sum(e => e.Art == Materialbuchung.Einsatz ? e.Menge : e.Charge is null ? -e.Menge : 0m);
            var offen = soll.KgJe is { } je && je > 0m ? Math.Round(Math.Max(0m, soll.Soll - (kg / je)), 3) : Math.Max(0m, soll.Soll - menge);
            var mehr = eigene.Count > 0 ? Materialregel.Abweichung(bedarf.Kg, kg) : null;
            return new Materialausgabe(m.Id, m.Zeile, m.Bezeichnung, m.Artikel, m.ArtikelIndex, m.Werkstoff, m.Masse, m.TeileJeZuschnitt, m.KgJeZuschnitt, m.MengeJeTeil, m.Einheit, m.VerschnittProzent, m.Beigestellt, m.Unterteil, bedarf.Menge, bedarf.Kg,
                info?.Chargenpflichtig == true, soll.Zuschnitte, soll.Einheit, kg, offen, mehr?.Kg, mehr?.Prozent, [.. eigene.Select(e => Einsatz(e, e.Charge is { } c ? lagen.GetValueOrDefault(c) : null, artikel))]);
        })];
    }

    private static Einsatzausgabe Einsatz(MaterialeinsatzEintrag e, Chargenlage? lage, IReadOnlyDictionary<string, ArtikelInfo> artikel)
    {
        var info = lage is null ? null : artikel.GetValueOrDefault(lage.Charge.Artikel);
        return new(e.Id, e.Art, e.Charge, e.Menge, e.Einheit, e.MasseKg, e.Restcharge, e.Masse, e.Zeit, e.Melder, e.Grund, lage?.Charge.Schmelze, lage?.LieferantenCharge,
            [.. (lage?.Zeugnisse ?? []).Select(z => z.Art).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], lage is null ? null : Sperrabgleich.Sperrtext(lage),
            lage is null ? null : Chargenlage.Restart(lage.Form), lage?.Charge.Menge.Einheit ?? e.Einheit, lage?.BreiteMm ?? info?.Masse?.Breite, lage?.DickeMm ?? info?.NenndickeMm ?? (lage is not null && Chargenlage.Restart(lage.Form) == Restmass.Platte ? info?.Masse?.Mass1 : null),
            e is { Restcharge: not null, GedrucktAm: null });
    }

    private async Task<Zeichnungsausgabe?> ZeichnungAsync(FertigungsauftragEintrag a, CancellationToken ct)
    {
        if (a.Artikel is null || a.ArtikelIndex is null || dienste.GetService<IDokumente>() is not { } dokumente)
        {
            return null;
        }
        var zeichnung = (await dokumente.ZuAsync(new("material", "Artikelindex", $"{a.Artikel}/{a.ArtikelIndex}"), ct)).FirstOrDefault(d => d.Art == Dokumentart.Zeichnung && d.Versionen.Count > 0);
        return zeichnung?.Versionen.MaxBy(v => v.Nummer) is { } v ? new(zeichnung.Id, v.Nummer, v.Dateiname) : null;
    }
}
