using System.Globalization;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Data;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Gemeinsame Felder: Id und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>
/// Tabelle <c>angebot.angebot</c>: eine Zeile je Version. Ab der Ausgabe ändert sich nur noch der Status; Anschrift, Bedingungen, Texte und Preise sind ein
/// Abbild und folgen dem Kundenstamm und der Kalkulation nicht.
/// </summary>
[Protokolliert(Art, Schluessel = nameof(Kennung))]
internal sealed class AngebotEintrag : IMandantEigen, IVersioniert
{
    /// <summary>Objektart im Änderungsprotokoll und bei den Dokumenten.</summary>
    public const string Art = "Angebot";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Bleibt über alle Versionen gleich.</summary>
    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public int Versionsnummer { get; set; }

    /// <summary>Fachlicher Schlüssel „2000001/2“.</summary>
    public string Kennung => Angebotsregeln.Kennung(Nummer, Versionsnummer);

    public Angebotsstatus Status { get; set; }

    /// <summary>Partnernummer; null, solange der Kunde der Anfrage nur ein Name ist.</summary>
    [AuchBeimAnlegen]
    public string? Partner { get; set; }

    public string Kunde { get; set; } = "";

    /// <summary>Nummer der Anfragemappe im Modul Kalkulation. Sie ist die Anfrage; hier entsteht keine zweite.</summary>
    [AuchBeimAnlegen]
    public int? Anfrage { get; set; }

    public string? Kundenreferenz { get; set; }

    /// <summary>Datum der Anfrage beim Kunden; vorbelegt mit dem Eingang der Mappe.</summary>
    public DateOnly? Anfragedatum { get; set; }

    [NichtProtokolliert]
    public Guid? BetreuerId { get; set; }

    public string? Betreuer { get; set; }

    /// <summary>Durchwahl und E-Mail aus dem Benutzerstamm; im Entwurf bei jedem Sichern und Ausgeben aktuell.</summary>
    [NichtProtokolliert]
    public string? BetreuerTelefon { get; set; }

    [NichtProtokolliert]
    public string? BetreuerEMail { get; set; }

    public DateOnly Angebotsdatum { get; set; }

    [AuchBeimAnlegen]
    public DateOnly GueltigBis { get; set; }

    /// <summary>Sprache des Belegs, <c>de</c> oder <c>en</c>; vorbelegt aus dem Kundenstamm.</summary>
    public string Sprache { get; set; } = "de";

    public bool Englisch => Sprache != "de";

    public string Waehrung { get; set; } = "EUR";

    /// <summary>Empfänger, eine Angabe je Zeile.</summary>
    public string Anschrift { get; set; } = "";

    /// <summary>Person beim Kunden.</summary>
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Ansprechpartner { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? AnsprechpartnerEMail { get; set; }

    /// <summary>Text, wie er im Beleg steht.</summary>
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Zahlungsbedingung { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Lieferbedingung { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Steuerfall { get; set; }

    [OhneWert]
    public string? Kopftext { get; set; }

    /// <summary>Von Hand geändert; sonst folgt der Text dem Textbaustein und den Angaben im Kopf, solange die Version ein Entwurf ist.</summary>
    [NichtProtokolliert]
    public bool KopftextEigen { get; set; }

    [OhneWert]
    public string? Fusstext { get; set; }

    [NichtProtokolliert]
    public bool FusstextEigen { get; set; }

    /// <summary>In %; gesetzt, wenn der Beleg Steuer und Endbetrag zeigt.</summary>
    [NichtProtokolliert]
    public decimal? Steuersatz { get; set; }

    /// <summary>Schnappschuss der Summe (<see cref="Angebotssumme"/>); null bei Staffeln oder fehlenden Preisen.</summary>
    public decimal? Netto { get; set; }

    [NichtProtokolliert]
    public decimal Angebotswert { get; set; }

    /// <summary>Zuschläge und Auffüllen auf den Mindestauftragswert (Liste von <see cref="Angebotszuschlag"/>); null = keine. Der Betrag steckt im Netto.</summary>
    [NichtProtokolliert]
    public string? Zuschlaege { get; set; }

    [NichtProtokolliert]
    public decimal? Steuer { get; set; }

    [NichtProtokolliert]
    public decimal? Endbetrag { get; set; }

    /// <summary>Abgelegtes PDF im Modul Dokumente (F2); null im Entwurf und ohne Belegdienst.</summary>
    [NichtProtokolliert]
    public Guid? Dokument { get; set; }

    [NichtProtokolliert]
    public int? Dokumentversion { get; set; }

    /// <summary>Der Belegdienst hat das PDF als Demobeleg gekennzeichnet; es gilt nicht.</summary>
    [NichtProtokolliert]
    public bool Demobeleg { get; set; }

    /// <summary>SHA-256 des PDF.</summary>
    public string? Pruefsumme { get; set; }

    [NichtProtokolliert]
    public string? AusgegebenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AusgegebenAm { get; set; }

    public Versandweg? Versandweg { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Versandempfaenger { get; set; }

    [NichtProtokolliert]
    public string? VersendetVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? VersendetAm { get; set; }

    /// <summary>Warum es diese Version gibt.</summary>
    [AuchBeimAnlegen]
    public string? Aenderungsgrund { get; set; }

    public string? Verwerfungsgrund { get; set; }

    // ---- Freigabe durch eine zweite Person ----

    public Freigabestatus Freigabe { get; set; }

    /// <summary>Anmeldenamen aller, die an dieser oder einer früheren Version gearbeitet haben; mit Vier-Augen gibt keiner von ihnen frei.</summary>
    [NichtProtokolliert]
    public string[] Bearbeiter { get; set; } = [];

    [NichtProtokolliert]
    public string? FreigabeAngefordertVon { get; set; }

    /// <summary>Wer die Entscheidung als Aufgabe zurückbekommt.</summary>
    [NichtProtokolliert]
    public Guid? FreigabeAngefordertVonId { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigabeAngefordertAm { get; set; }

    /// <summary>Was der Freigeber wissen soll.</summary>
    public string? FreigabeBitte { get; set; }

    [NichtProtokolliert]
    public string? FreigabeVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigabeAm { get; set; }

    /// <summary>Grund der Ablehnung oder Bemerkung zur Freigabe.</summary>
    public string? FreigabeText { get; set; }

    /// <summary>Was freigegeben ist (<see cref="Freigabefall"/>). Enthält die Preisgrenze: nie ausgeben.</summary>
    [NichtProtokolliert]
    public string? Freigabestand { get; set; }

    // ---- Nachfassen ----

    /// <summary>Nächster Termin; null = keiner offen.</summary>
    public DateOnly? NachfassenAm { get; set; }

    /// <summary>Ab hier läuft das Angebot bald ab; steht mit dem Versand fest.</summary>
    [NichtProtokolliert]
    public DateOnly? ErinnernAb { get; set; }

    // ---- Annahme und Absage ----

    public Bestellart? Bestellart { get; set; }

    public string? Bestellnummer { get; set; }

    public DateOnly? Bestelldatum { get; set; }

    /// <summary>Wer beim Kunden bestellt hat; Pflicht bei einer Bestellung am Telefon.</summary>
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Besteller { get; set; }

    /// <summary>Abgelegte Bestellung im Modul Dokumente (F2).</summary>
    [NichtProtokolliert]
    public Guid? Bestelldokument { get; set; }

    [NichtProtokolliert]
    public int? Bestelldokumentversion { get; set; }

    /// <summary>Schlüssel aus <see cref="Abschlussregeln.Absagegruende"/>.</summary>
    public string? Absagegrund { get; set; }

    public string? Absagetext { get; set; }

    /// <summary>Warum trotz Warnung angenommen.</summary>
    public string? Entscheidung { get; set; }

    [NichtProtokolliert]
    public string? AbgeschlossenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AbgeschlossenAm { get; set; }

    /// <summary>Nach einer Teilbestellung: Der Kunde bestellt den Rest vielleicht später. Er gilt, bis das Angebot abläuft.</summary>
    public bool RestOffen { get; set; }

    /// <summary>Weitere Bestellungen nach der ersten; die steht am Kopf.</summary>
    public ICollection<BestellungEintrag> Folgebestellungen { get; init; } = [];

    public bool Bestellt => Status is Angebotsstatus.Angenommen or Angebotsstatus.TeilweiseAngenommen;

    /// <summary>Alle Bestellungen zu dieser Version, die erste zuerst.</summary>
    public IReadOnlyList<Bestellangabe> Bestellungen => !Bestellt ? []
        : [new(1, Bestellart ?? Domain.Bestellart.Schriftlich, Bestellnummer, Bestelldatum ?? Angebotsdatum, Besteller, Bestelldokument, Bestelldokumentversion, Entscheidung, AbgeschlossenVon, AbgeschlossenAm),
            .. Folgebestellungen.OrderBy(b => b.Nummer).Select(b => new Bestellangabe(b.Nummer, b.Bestellart, b.Bestellnummer, b.Bestelldatum, b.Besteller, b.Dokument, b.Dokumentversion, b.Entscheidung, b.Von, b.Am))];

    /// <summary>Der Rest lässt sich an diesem Tag noch zu den Bedingungen des Angebots bestellen.</summary>
    public bool RestGilt(DateOnly tag) => RestOffen && !Angebotsregeln.Abgelaufen(GueltigBis, tag);

    // ---- Kopie ----

    /// <summary>Nummer des Angebots, aus dem dieses kopiert ist; null = selbst angelegt.</summary>
    [AuchBeimAnlegen]
    public string? Herkunft { get; set; }

    [NichtProtokolliert]
    public int? Herkunftsversion { get; set; }

    [NichtProtokolliert]
    public Kopierart? Kopierart { get; set; }

    /// <summary>Währung der alten Preise (<see cref="MengenzeileEintrag.Altpreis"/>).</summary>
    [NichtProtokolliert]
    public string? Altwaehrung { get; set; }

    /// <summary>Kommt aus der Vorschau: Ein zweiter Klick findet damit das Angebot des ersten.</summary>
    [NichtProtokolliert]
    public Guid? Kopierschluessel { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<PositionEintrag> Positionen { get; init; } = [];

    /// <summary>Alle Mengenzeilen; sie hängen für das Änderungsprotokoll am Kopf und nennen ihre Position.</summary>
    public ICollection<MengenzeileEintrag> Mengenzeilen { get; init; } = [];

    /// <summary>Gespräche nach dem Versand.</summary>
    public ICollection<NachfassungEintrag> Nachfassungen { get; init; } = [];

    public IEnumerable<PositionEintrag> Geordnet => Positionen.OrderBy(p => p.Nummer);

    public IReadOnlyList<MengenzeileEintrag> Zeilen(PositionEintrag p) => [.. Mengenzeilen.Where(m => m.PositionId == p.Id).OrderBy(m => m.Menge)];

    /// <summary>Einmalkosten zählen wie die Position, für die sie anfallen: Ohne die Alternative gibt es auch ihr Werkzeug nicht.</summary>
    public (Zaehlweise Weise, PositionEintrag? Zu) Zaehlt(PositionEintrag p)
    {
        var bezug = p.BezugId is { } id ? Positionen.FirstOrDefault(x => x.Id == id) : null;
        return p.Art != Angebotspositionsart.Einmalkosten ? (p.Zaehlweise, p.Zaehlweise == Zaehlweise.Normal ? null : bezug)
            : bezug is null || bezug.Art == Angebotspositionsart.Einmalkosten ? (Zaehlweise.Normal, null) : Zaehlt(bezug);
    }

    /// <summary>Siehe <see cref="Summenregel.Hoechstwert"/>.</summary>
    public decimal Hoechstwert() => Summenregel.Hoechstwert(Wertgruppen, Angebotswert - Summenregel.Berechne(Wertpositionen).Angebotswert);

    /// <summary>Siehe <see cref="Summenregel.OffenerWert"/>; null, solange der Kunde nichts abgesagt oder bestellt hat oder das Angebot nicht mehr offen ist.</summary>
    public decimal? OffenerWert()
    {
        if (!Angebotsregeln.Offen(Status) && !RestOffen)
        {
            return null;
        }
        // Von einer bestellten Gruppe ist auch die Alternative weg.
        var gruppen = Positionen.Where(p => p.Antwort == Positionsantwort.Bestellt).Select(Gruppe).ToHashSet();
        var weg = Positionen.Where(p => p.Antwort is not null || gruppen.Contains(Gruppe(p))).Select(p => p.Id).ToHashSet();
        return weg.Count > 0 ? Summenregel.OffenerWert(Wertgruppen, weg) : null;
    }

    /// <summary>Hauptposition, für die eine Alternative steht; sonst die Position selbst.</summary>
    public static Guid Gruppe(PositionEintrag p) => p.Zaehlweise == Zaehlweise.Alternative && p.BezugId is { } b ? b : p.Id;

    private List<Wertgruppe> Wertgruppen => [.. Positionen.Select(p => new Wertgruppe(p.Id, Zeilen(p).Max(z => z.Wert) ?? 0m, p.Zaehlweise, p.Art == Angebotspositionsart.Einmalkosten, p.BezugId))];

    private IEnumerable<Wertposition> Wertpositionen => Positionen.Select(p => new Wertposition([.. Zeilen(p).Select(z => z.Wert)], Zaehlt(p).Weise));

    public IReadOnlyList<Angebotszuschlag> Zuschlagsliste => Angebotsjson.Lies<List<Angebotszuschlag>>(Zuschlaege) ?? [];

    /// <summary>Summen neu rechnen; der Schnappschuss folgt immer den Zeilen und den gespeicherten Zuschlägen.</summary>
    public void Summieren()
    {
        var s = Summenregel.Berechne(Wertpositionen, Steuersatz, Zuschlagsliste.Sum(z => z.Betrag ?? 0m));
        (Netto, Angebotswert, Steuer, Endbetrag) = (s.Netto, s.Angebotswert, s.Steuer, s.Endbetrag);
    }
}

/// <summary>Tabelle <c>angebot.position</c>.</summary>
[ProtokollTeil("Position", Bezeichner = nameof(Nummer))]
internal sealed class PositionEintrag
{
    public Guid Id { get; set; }

    public Guid AngebotId { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; }

    public Angebotspositionsart Art { get; set; }

    /// <summary>Alternative und optionale Positionen stehen im Beleg, zählen aber nicht in die Summe.</summary>
    public Zaehlweise Zaehlweise { get; set; }

    /// <summary>Position der Anfragemappe, aus der sie stammt.</summary>
    [NichtProtokolliert]
    public int? Anfrageposition { get; set; }

    /// <summary>Beim Zuschnitt die Platte, aus der er entsteht; null, wenn sie nicht im Stamm steht.</summary>
    public string? Artikel { get; set; }

    /// <summary>Immer zusammen mit dem Artikel (F5).</summary>
    public string? ArtikelIndex { get; set; }

    public string? Zeichnungsnummer { get; set; }

    public string? KundenSachnummer { get; set; }

    public string Bezeichnung { get; set; } = "";

    /// <summary>Artikelart beim Übernehmen; null bei freien Positionen.</summary>
    [NichtProtokolliert]
    public string? Artikelart { get; set; }

    /// <summary>Titel auf dem englischen Beleg.</summary>
    public string? BezeichnungEn { get; set; }

    /// <summary>Laut Anfrage oder von Hand; geht dem Artikel vor. null = es gilt der Artikel. Beim Zuschnitt die Nummer des gewünschten Werkstoffs.</summary>
    public string? Werkstoff { get; set; }

    /// <summary>Wie <see cref="Werkstoff"/>; beim Zuschnitt „Gehobelt“, „Pressblank“ oder null = ergibt sich.</summary>
    public string? Oberflaeche { get; set; }

    /// <summary>Nur beim Zuschnitt, wie alle Felder bis <see cref="Kante"/>.</summary>
    public string? Sorte { get; set; }

    public string? Farbe { get; set; }

    /// <summary>„Neuware“ oder „Rezyklat“; nur nötig, wenn die Platte nicht im Stamm steht.</summary>
    public string? Rezyklat { get; set; }

    public decimal? LaengeMm { get; set; }

    public decimal? BreiteMm { get; set; }

    /// <summary>Endmaß nach dem Hobeln.</summary>
    public decimal? StaerkeMm { get; set; }

    /// <summary>Dicke der Platte, wenn sie vorgegeben ist.</summary>
    public decimal? AusgangsdickeMm { get; set; }

    /// <summary>Abweichung nach oben, ohne <see cref="DickentoleranzMinusMm"/> auch nach unten; null = Vorgabe der Oberfläche.</summary>
    public decimal? DickentoleranzMm { get; set; }

    /// <summary>Andere Abweichung nach unten, ohne Vorzeichen.</summary>
    public decimal? DickentoleranzMinusMm { get; set; }

    /// <summary>± in mm für Länge und Breite; null = nach der Norm der Vorgabe.</summary>
    public decimal? MasstoleranzMm { get; set; }

    public string? Kante { get; set; }

    /// <summary>Je Stück; wie <see cref="Werkstoff"/>.</summary>
    public decimal? GewichtKg { get; set; }

    /// <summary>Angaben zum Artikel, wie sie beim Ausgeben gedruckt wurden (<see cref="GespeicherteAngaben"/>); null im Entwurf und bei Belegen aus der Zeit davor.</summary>
    [NichtProtokolliert]
    public string? Angaben { get; set; }

    /// <summary>Der Kunde stellt Material bei: Die Lieferzeit zählt ab dessen Eingang statt ab der Auftragsbestätigung.</summary>
    public bool Beistellung { get; set; }

    /// <summary>Einmalkosten: die Position, für die sie anfallen. Alternative und optionale Position: die Hauptposition.</summary>
    [NichtProtokolliert]
    public Guid? BezugId { get; set; }

    /// <summary>Einmalkosten: wem das Bezahlte gehört.</summary>
    public Werkzeugeigentum? Eigentum { get; set; }

    public string? Text { get; set; }

    /// <summary>Arbeitstage.</summary>
    public int? LieferzeitAt { get; set; }

    /// <summary>Herkunft der Preise: Nummer und Version der Kalkulation.</summary>
    public int? Kalkulation { get; set; }

    public int? Kalkulationsversion { get; set; }

    /// <summary>Woher ein Preis von Hand kommt; Pflicht, wenn es keinen kalkulierten gibt.</summary>
    public string? Preisgrund { get; set; }

    /// <summary>null = der Kunde hat dazu noch nichts gesagt.</summary>
    public Positionsantwort? Antwort { get; set; }

    public decimal? BestellteMenge { get; set; }

    /// <summary>Menge der erreichten Mengenzeile; ihr Preis gilt.</summary>
    [NichtProtokolliert]
    public decimal? BestellteStufe { get; set; }

    public string? Absagegrund { get; set; }

    public string? Absagetext { get; set; }

    /// <summary>Folgebestellung, mit der die Antwort kam; null = mit der ersten.</summary>
    [NichtProtokolliert]
    public int? Bestellung { get; set; }

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public void Zuruecksetzen() => (Antwort, BestellteMenge, BestellteStufe, Absagegrund, Absagetext, Bestellung) = (null, null, null, null, null, null);
}

/// <param name="Nummer">1 = die erste.</param>
internal sealed record Bestellangabe(int Nummer, Bestellart Bestellart, string? Bestellnummer, DateOnly Bestelldatum, string? Besteller, Guid? Dokument, int? Dokumentversion, string? Entscheidung, string? Von, DateTimeOffset? Am);

/// <summary>Tabelle <c>angebot.bestellung</c>: weitere Bestellung zu einem teilweise angenommenen Angebot, ab Nummer 2.</summary>
[ProtokollTeil("Bestellung", Bezeichner = nameof(Nummer))]
internal sealed class BestellungEintrag
{
    public Guid Id { get; set; }

    public Guid AngebotId { get; set; }

    [NichtProtokolliert]
    public int Nummer { get; set; }

    public Bestellart Bestellart { get; set; }

    [AuchBeimAnlegen]
    public string? Bestellnummer { get; set; }

    [AuchBeimAnlegen]
    public DateOnly Bestelldatum { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Besteller { get; set; }

    [NichtProtokolliert]
    public Guid? Dokument { get; set; }

    [NichtProtokolliert]
    public int? Dokumentversion { get; set; }

    [AuchBeimAnlegen]
    public string? Entscheidung { get; set; }

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset Am { get; set; }
}

/// <summary>Tabelle <c>angebot.nachfassung</c>: Notiz zu einem Gespräch über das versendete Angebot.</summary>
[ProtokollTeil("Nachfassen", Bezeichner = nameof(Tag))]
internal sealed class NachfassungEintrag
{
    public Guid Id { get; set; }

    public Guid AngebotId { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset Zeit { get; set; }

    [NichtProtokolliert]
    public DateOnly Tag { get; set; }

    [NichtProtokolliert]
    public string Von { get; set; } = "";

    [AuchBeimAnlegen]
    public string Text { get; set; } = "";
}

/// <summary>Tabelle <c>angebot.mengenzeile</c>: Menge mit Preis; mehrere je Position sind Staffeln.</summary>
[ProtokollTeil("Menge", Bezeichner = nameof(Kurztext))]
internal sealed class MengenzeileEintrag
{
    public Guid Id { get; set; }

    public Guid AngebotId { get; set; }

    [NichtProtokolliert]
    public Guid PositionId { get; set; }

    [NichtProtokolliert]
    public int Positionsnummer { get; set; }

    [NichtProtokolliert]
    public decimal Menge { get; set; }

    [NichtProtokolliert]
    public string Einheit { get; set; } = "STK";

    public string Kurztext => string.Create(CultureInfo.InvariantCulture, $"{Positionsnummer}/{Menge:0.######}");

    public int Preiseinheit { get; set; } = 1;

    /// <summary>Kalkulierter Preis je Einheit, ungerundet, oder Preis der Preisauskunft je Einheit; null, wenn es keinen gibt.</summary>
    [NichtProtokolliert]
    public decimal? Grundpreis { get; set; }

    /// <summary>Stand der Preisauskunft (<see cref="Persistenz.Preisstand"/>) bei Zuschnitt und Lagerartikel, sonst null.</summary>
    [NichtProtokolliert]
    public string? Preisstand { get; set; }

    /// <summary>Kalkulierter Preis oder Listenpreis je Preiseinheit auf Cent; daran misst sich die Abweichung.</summary>
    [AuchBeimAnlegen]
    public decimal? Ausgangspreis { get; set; }

    /// <summary>Eingegebener Nachlass in %; null, wenn der Preis von Hand oder unverändert ist.</summary>
    [AuchBeimAnlegen]
    public decimal? Nachlass { get; set; }

    /// <summary>Preis je Preiseinheit auf Cent; null = noch keiner.</summary>
    [AuchBeimAnlegen]
    public decimal? Preis { get; set; }

    public decimal? Wert { get; set; }

    /// <summary>Preis im Angebot, aus dem diese Zeile kopiert ist, je <see cref="Altpreiseinheit"/>; nur zum Vergleich. Fällt weg, wenn sich Menge oder Ware ändert.</summary>
    [NichtProtokolliert]
    public decimal? Altpreis { get; set; }

    [NichtProtokolliert]
    public int? Altpreiseinheit { get; set; }

    /// <summary>Bestellt, obwohl die Menge kleiner ist als jede angebotene.</summary>
    public Teilmenge? LiesTeilmenge() => Persistenz.Preisstand.Aus(Preisstand)?.Teilmenge;

    /// <summary>Preis zur bestellten Stufe: der angebotene oder der für die andere Menge.</summary>
    public decimal? Bestellpreis(decimal? stufe) => LiesTeilmenge() is { } t && t.Menge == stufe ? t.Preis : Preis;

    /// <summary>Preis vom Ausgangspreis verschieden oder ohne ihn.</summary>
    public bool Abweichend => Preis is not null && Preis != Ausgangspreis;

    /// <summary>Ausgangspreis zur Preiseinheit; mit Nachlass auch der Preis. Ein Preis von Hand bleibt.</summary>
    public void Rechnen(decimal? preisVonHand)
    {
        Ausgangspreis = Grundpreis is { } g ? Preisrechnung.Ausgang(g, Preiseinheit) : null;
        Preis = Ausgangspreis is { } a && Nachlass is { } n ? Preisrechnung.MitNachlass(a, n) : preisVonHand ?? Ausgangspreis;
        Wert = Preis is { } p ? Preisrechnung.Positionswert(p, Menge, Preiseinheit) : null;
    }
}

/// <summary>Tabelle <c>angebot.einstellung</c>: höchstens ein Satz je Mandant; ohne ihn gelten die Vorgaben ab Werk.</summary>
[Protokolliert("Angebotseinstellung", Schluessel = nameof(MandantNummer))]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public int GueltigkeitTage { get; set; } = Angebotsregeln.GueltigkeitTage;

    /// <summary>Aus: nur Nettopreise mit Hinweis. An: Steuer und Endbetrag, wenn der Steuerfall des Kunden „Inland“ ist und das Angebot eine Summe hat.</summary>
    [AuchBeimAnlegen]
    public bool EndbetragAusweisen { get; set; }

    [AuchBeimAnlegen]
    public decimal Steuersatz { get; set; } = 19m;

    /// <summary>Ab hier sperrt das Ausgeben, bis eine zweite Person freigibt.</summary>
    [AuchBeimAnlegen]
    public decimal FreigabeAbWert { get; set; } = Freigabegrenzen.AbWerk.AngebotswertEuro;

    [AuchBeimAnlegen]
    public decimal FreigabeAbNachlass { get; set; } = Freigabegrenzen.AbWerk.NachlassProzent;

    /// <summary>Preis von Hand ohne Vergleichspreis, je Mengenzeile; null = nicht prüfen.</summary>
    [AuchBeimAnlegen]
    public decimal? FreigabeAbFreiemPreis { get; set; } = Freigabegrenzen.AbWerk.FreierPreisEuro;

    [AuchBeimAnlegen]
    public int FreigabeAbTagen { get; set; } = Freigabegrenzen.AbWerk.GueltigkeitTage;

    /// <summary>Wer am Angebot gearbeitet hat, gibt es nicht frei.</summary>
    [AuchBeimAnlegen]
    public bool VierAugen { get; set; } = true;

    /// <summary>Arbeitstage nach dem Versand; 0 = keine erste Aufgabe.</summary>
    [AuchBeimAnlegen]
    public int NachfassenNachVersand { get; set; } = Nachfassregel.NachVersand;

    /// <summary>Arbeitstage vor dem Ablauf.</summary>
    [AuchBeimAnlegen]
    public int NachfassenVorAblauf { get; set; } = Nachfassregel.VorAblauf;

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Freigabegrenzen Grenzen => new(FreigabeAbWert, FreigabeAbNachlass, FreigabeAbFreiemPreis, FreigabeAbTagen);
}
