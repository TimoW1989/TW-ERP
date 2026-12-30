using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Contracts;
using TwErp.Dms.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Listen;

namespace TwErp.Fertigung.Persistenz;

// Antworten an die Oberfläche. Kosten und Preise kennt das Modul nicht; was nur manche sehen dürfen, nimmt der Feldfilter nach Namen heraus (Feldnamen in FertigungBerechtigungen).

/// <summary>Zeile der Arbeitsliste CO05.</summary>
/// <param name="Gut">Gute Stück des letzten Arbeitsgangs.</param>
/// <param name="Arbeitsgang">Wo der Auftrag gerade steht.</param>
/// <param name="Pruefung">Was vor der Freigabe fehlt; nur bei angelegten.</param>
internal sealed record Auftragszeile(string Nummer, int Version, Fertigungsart Art, Fertigungsstatus Status, string? Artikel, string? Index, string Bezeichnung, int Menge, int Gut, DateOnly? Endtermin,
    string? Auftrag, int? Auftragsposition, string? Kunde, string? Arbeitsgang, IReadOnlyList<string> Halt, bool Kundenaenderung, IReadOnlyList<Pruefzeile>? Pruefung = null)
{
    public bool Freigebbar => Status == Fertigungsstatus.Angelegt && Halt.Count == 0 && !Kundenaenderung && Pruefung?.Any(p => p is { Sperrt: true, Text: not null }) == false;
}

/// <summary>Treffer der Liste; <c>Aehnlich</c>: nichts passte genau, gezeigt sind ähnliche.</summary>
internal sealed record Fertigungsseite(IReadOnlyList<Auftragszeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, bool Aehnlich, IReadOnlyDictionary<string, int> Zahlen) : Listenseite<Auftragszeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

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
    decimal Bedarf, decimal? BedarfKg);

/// <param name="VonHand">Lässt sich in CO02 lösen; andere löst ihr Auslöser.</param>
internal sealed record Haltausgabe(string Grund, DateTimeOffset Seit, bool VonHand);

internal sealed record Kartenausgabe(int Nummer, int Behaelter, int Von, int Stand, DateTimeOffset GedrucktAm, bool Gueltig);

/// <summary>Zeichnung zum Index am Auftrag, nie „die aktuelle“ (F5).</summary>
internal sealed record Zeichnungsausgabe(Guid Dokument, int Version, string Dateiname);

/// <summary>Position des Kundenauftrags, zu der gefertigt wird.</summary>
/// <param name="Abweichung">So viele Stück sind mit allen Fertigungsaufträgen mehr (über null) oder weniger eingeplant, als noch zu liefern ist.</param>
internal sealed record Bestellstand(decimal Bestellt, decimal Geliefert, int Abweichung);

/// <param name="Bestellung">Nur an geltenden zu einem Kundenauftrag, nicht am Gerät.</param>
internal sealed record Auftragsausgabe(string Nummer, int Version, Fertigungsart Art, Fertigungsstatus Status, string? Artikel, string? Index, string? Zeichnungsnummer, string Bezeichnung, string? Werkstoff, string? Masse, string? Oberflaeche,
    int Menge, int Einstellteile, decimal AusschussProzent, int Fertigungsmenge, DateOnly? Endtermin, string? Partner, string? Kunde, string? Bestellnummer, string? Auftrag, int? Auftragsposition, int? Einteilung,
    int? Kalkulation, int? Kalkulationsversion, bool Beistellung, bool Erstmuster, string? Zeugnis, IReadOnlyList<Kundenforderung> Forderungen, Kundenwunsch? Wunsch, string? Bemerkung,
    string? FreigegebenVon, DateTimeOffset? FreigegebenAm, string? Abbruchgrund, string ErstelltVon, DateTimeOffset ErstelltAm, bool Begonnen, IReadOnlyList<Gangausgabe> Arbeitsgaenge, IReadOnlyList<Materialausgabe> Material,
    IReadOnlyList<Haltausgabe> Halte, IReadOnlyList<Kartenausgabe> Karten, IReadOnlyList<Pruefzeile> Pruefung, Zeichnungsausgabe? Zeichnung, decimal SollGesamtMin, decimal IstGesamtMin, IReadOnlyList<Anrechnung> Angerechnet, Bestellstand? Bestellung);

/// <summary>Antwort auf einen Scan.</summary>
/// <param name="Kartenfehler">Karte ist ersetzt oder unbekannt; dann lässt sich mit ihr nichts melden.</param>
/// <param name="Naechster">Arbeitsgang, der jetzt dran ist: erst der laufende, dann der nächste offene am gewählten Platz.</param>
/// <param name="Hinweis">Z. B. dass am gewählten Arbeitsplatz nichts offen ist.</param>
/// <param name="Felder">Zusätzliche Felder anderer Module für die Fertigmeldung.</param>
internal sealed record Scanausgabe(Auftragsausgabe Fertigungsauftrag, int? Karte, string? Kartenfehler, Guid? Naechster, string? Hinweis, IReadOnlyList<Maskenfeld> Felder);

internal sealed record Vorratszeile(string Nummer, Guid Gang, string Gangnummer, string Gangbezeichnung, string? Arbeitsplatz, string? Artikel, string? Index, string Bezeichnung, int Offen, DateOnly? Endtermin, Gangstatus Status, DateTimeOffset? LaeuftSeit, bool Halt);

internal sealed record Vorratsplatz(string Nummer, string Bezeichnung, int Offen);

internal sealed record Vorrat(IReadOnlyList<Vorratsplatz> Plaetze, IReadOnlyList<Vorratszeile> Zeilen);

/// <param name="Storniert">Diese Meldung ist zurückgenommen.</param>
/// <param name="Letzte">Lässt sich zurücknehmen oder berichtigen.</param>
internal sealed record Meldungsausgabe(Guid Id, Guid Gang, string Gangnummer, Meldungsart Art, DateTimeOffset Zeit, Meldequelle Quelle, string Melder, string? Person, Zeitphase? Phase, decimal DauerMin, string? Grund, string? Begruendung, string? Bemerkung,
    IReadOnlyList<Mengenzeile> Zeilen, bool Storniert, bool Letzte);

/// <summary>Baut die Antworten; alles aus Nachbarmodulen ist freiwillig.</summary>
internal sealed class Ausgabedienst(FertigungDbContext db, Fertigungsdienst dienst, IServiceProvider dienste)
{
    public async Task<Auftragsausgabe> AusgabeAsync(FertigungsauftragEintrag a, CancellationToken ct, bool amGeraet = false)
    {
        var plaetze = await dienst.ArbeitsplaetzeAsync(a.Arbeitsgaenge.Select(g => g.Arbeitsplatz), ct);
        var einstellung = await dienst.EinstellungAsync(ct);
        var pruefung = a.Status == Fertigungsstatus.Angelegt ? (await dienst.PruefenAsync([a], ct))[a.Id] : [];
        List<Gangausgabe> gaenge = [.. a.Folge.Select(g => Gang(a, g, g.Arbeitsplatz is { } p ? plaetze.GetValueOrDefault(p)?.Bezeichnung : null, einstellung))];
        var zaehlt = gaenge.Where(g => g.Status != Gangstatus.Entfallen).ToList();
        return new(a.Nummer, a.Version, a.Art, a.Status, a.Artikel, a.ArtikelIndex, a.Zeichnungsnummer, a.Bezeichnung, a.Werkstoff, a.Masse, a.Oberflaeche, a.Menge, a.Einstellteile, a.AusschussProzent, a.Fertigungsmenge, a.Endtermin,
            a.Partner, a.Kunde, a.Bestellnummer, a.Auftrag, a.Auftragsposition, a.Einteilung, a.Kalkulation, a.Kalkulationsversion, a.Beistellung, a.Erstmuster, a.Zeugnis, Fertigungsjson.Lies<List<Kundenforderung>>(a.Forderungen) ?? [], a.Offen, a.Bemerkung,
            a.FreigegebenVon, a.FreigegebenAm, a.Abbruchgrund, a.ErstelltVon, a.ErstelltAm, a.Begonnen, gaenge,
            [.. a.Material.OrderBy(m => m.Zeile).Select(m => Material(m, a.Fertigungsmenge))],
            [.. a.Halte.OrderBy(h => h.Seit).Select(h => new Haltausgabe(h.Grund, h.Seit, h.Modul == FertigungModule.Kennung))],
            [.. a.Karten.OrderBy(k => k.Nummer).Select(k => new Kartenausgabe(k.Nummer, k.Behaelter, k.Von, k.Stand, k.GedrucktAm, k.ErsetztAm is null))],
            pruefung, await ZeichnungAsync(a, ct), zaehlt.Sum(g => g.SollMin), zaehlt.Sum(g => g.IstMin), a.Stand.Angerechnet ?? [], amGeraet ? null : await BestellungAsync(a, ct));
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

    private static Materialausgabe Material(MaterialEintrag m, int menge)
    {
        var bedarf = m.Bedarf(menge);
        return new(m.Id, m.Zeile, m.Bezeichnung, m.Artikel, m.ArtikelIndex, m.Werkstoff, m.Masse, m.TeileJeZuschnitt, m.KgJeZuschnitt, m.MengeJeTeil, m.Einheit, m.VerschnittProzent, m.Beigestellt, m.Unterteil, bedarf.Menge, bedarf.Kg);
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
