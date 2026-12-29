using TwErp.Angebot.Contracts;
using TwErp.Angebot.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Persistenz;

// Ein- und Ausgaben der API unter /api/angebot. Kein record trägt Kosten, Zuschläge, Rechenweg oder die Preisgrenze der Kalkulation: Was hier nicht
// steht, kann auch mit falschen Rechten niemand sehen. Eingaben sind nullable, damit fehlende Felder eine Meldung am Feld bekommen.

/// <summary>Aus einer Anfrage oder, etwa am Telefon, nur mit einem Kunden.</summary>
/// <param name="Trotzdem">Auch wenn es zu dieser Anfrage oder Kalkulation schon ein laufendes Angebot gibt.</param>
/// <param name="Partner">Ohne Anfrage: Nummer des Kunden.</param>
/// <param name="Kunde">Ohne Anfrage: Name, wenn der Kunde noch nicht im Stamm steht.</param>
/// <param name="Positionen">Ohne Anfrage: erste Positionen, z. B. aus der Preisauskunft.</param>
/// <param name="Kalkulation">Ohne Anfrage: freigegebene Kalkulation als Position; ihr Kunde gilt, wenn keiner genannt ist.</param>
internal sealed record AnlegenEingabe(int? Anfrage = null, bool Trotzdem = false, string? Partner = null, string? Kunde = null, IReadOnlyList<PositionEingabe>? Positionen = null, int? Kalkulation = null);

/// <summary>Freigegebene Kalkulation als neue Position eines Entwurfs.</summary>
internal sealed record KalkulationEingabe(int Version, int? Kalkulation = null);

/// <summary>Wohin eine freigegebene Kalkulation übernommen werden kann.</summary>
/// <param name="Grund">Warum sie sich nicht anbieten lässt und wie es weitergeht.</param>
/// <param name="Partner">Gewählter Kunde, sonst der der Kalkulation.</param>
/// <param name="Entwuerfe">Entwürfe dieses Kunden, in denen sie noch nicht steht, neueste zuerst.</param>
internal sealed record Kalkulationsziel(string? Grund, string? Partner, string? Kunde, IReadOnlyList<Entwurfsziel> Entwuerfe);

internal sealed record Entwurfsziel(Guid Id, string Nummer, int Versionsnummer, int Version, int Positionen, string? Kundenreferenz);

/// <param name="Partner">Nur solange das Angebot keinem Kunden im Stamm zugeordnet ist.</param>
internal sealed record KundendatenEingabe(int Version, string? Partner = null);

/// <summary>Mengenzeile. Mit <paramref name="Nachlass"/> rechnet der Server den Preis, sonst gilt <paramref name="Preis"/>, ohne beides der kalkulierte.</summary>
/// <param name="Id">Vorhandene Zeile; fehlt bei neuen.</param>
internal sealed record MengenzeileEingabe(Guid? Id = null, decimal? Menge = null, string? Einheit = null, int? Preiseinheit = null, decimal? Preis = null, decimal? Nachlass = null);

/// <param name="Id">Vorhandene Position; kalkulierte kommen nur aus der Anfrage. Die Reihenfolge der Eingabe ist die des Belegs.</param>
/// <param name="Artikel">Lagerartikel oder vorgegebene Platte eines Zuschnitts; nur bei neuen Positionen.</param>
/// <param name="Zu">Alternative und optionale Position: Stelle der Hauptposition in dieser Eingabe, ab 0.</param>
internal sealed record PositionEingabe(Guid? Id = null, Angebotspositionsart? Art = null, int? Nummer = null, string? Bezeichnung = null, string? Text = null, string? Zeichnungsnummer = null,
    string? Index = null, string? KundenSachnummer = null, int? LieferzeitAt = null, string? Preisgrund = null, IReadOnlyList<MengenzeileEingabe>? Mengen = null, string? Werkstoff = null, string? Oberflaeche = null,
    decimal? GewichtKg = null, string? BezeichnungEn = null, bool Beistellung = false, Werkzeugeigentum? Eigentum = null,
    string? Artikel = null, Zaehlweise Zaehlweise = Zaehlweise.Normal, int? Zu = null, string? Sorte = null, string? Farbe = null, string? Rezyklat = null, decimal? LaengeMm = null, decimal? BreiteMm = null,
    decimal? StaerkeMm = null, decimal? AusgangsdickeMm = null, decimal? DickentoleranzMm = null, decimal? MasstoleranzMm = null, string? Kante = null, decimal? DickentoleranzMinusMm = null);

/// <param name="Kopftext">null = Vorgabetext; er folgt dann den Angaben im Kopf.</param>
/// <param name="Version">Die zuletzt gelesene (sonst 409).</param>
internal sealed record AngebotEingabe(int Version = 0, string? Kundenreferenz = null, DateOnly? Angebotsdatum = null, DateOnly? GueltigBis = null, string? Anschrift = null, string? Ansprechpartner = null,
    string? AnsprechpartnerEMail = null, string? Zahlungsbedingung = null, string? Lieferbedingung = null, string? Kopftext = null, string? Fusstext = null, IReadOnlyList<PositionEingabe>? Positionen = null,
    string? Sprache = null, DateOnly? Anfragedatum = null);

internal sealed record Versionseingabe(int Version, string? Grund = null);

/// <param name="NeueKalkulation">Positionen gleich auf die geltende Fassung ihrer Kalkulation umstellen.</param>
internal sealed record NeueVersionEingabe(int Version, string? Grund = null, bool NeueKalkulation = false);

internal sealed record AnfragepositionEingabe(int Version, int? Position = null);

internal sealed record VersandEingabe(int Version, Versandweg? Weg = null, string? Empfaenger = null);

/// <summary>Zeile der Liste (VA22, VA23): eine Version.</summary>
/// <param name="OffenerWert">Nach einer Teilabsage: was noch zu bestellen ist, ohne Zuschläge; sonst null.</param>
internal sealed record AngebotZeile(Guid Id, string Nummer, int Versionsnummer, string Kunde, string? Partner, int? Anfrage, string? Kundenreferenz, Angebotsstatus Status, DateOnly Angebotsdatum, DateOnly GueltigBis,
    decimal? Netto, decimal Angebotswert, string Waehrung, string? Betreuer, DateTimeOffset GeaendertAm, DateTimeOffset? VersendetAm, DateOnly? NachfassenAm, bool Abgelaufen, bool Faellig, Freigabestatus Freigabe,
    string? LetzteNotiz, DateTimeOffset? LetzteNotizAm, bool RestOffen, decimal? OffenerWert = null);

/// <param name="AndereStaende">Treffer der Suche, die der Status gerade verbirgt, z. B. bestellte unter „Laufende“; 0 ohne Suche.</param>
/// <param name="Aehnlich">Das Gesuchte gibt es so nicht; die Zeilen sind ähnlich geschrieben.</param>
internal sealed record Angebotsseite(IReadOnlyList<AngebotZeile> Zeilen, int Treffer, int Gesamt, int Seite, int Groesse, int AndereStaende, bool Aehnlich = false) : Listenseite<AngebotZeile>(Zeilen, Treffer, Gesamt, Seite, Groesse);

/// <summary>Nur intern: Eine größere Menge kostet insgesamt weniger. Steht nie im Beleg.</summary>
/// <param name="Text">„34 statt 33 Stk kosten insgesamt 12,40 € weniger.“</param>
internal sealed record Mengenvorschlag(decimal Menge, string Text);

/// <param name="Ausgangspreis">Kalkulierter Preis oder Listenpreis je Preiseinheit; null, wenn es zu dieser Menge keinen gibt.</param>
/// <param name="Herkunft">Listenpreis: aus welchem Preisblatt; nur mit dem Recht, Preislisten zu sehen.</param>
/// <param name="Abweichung">Abweichung vom Ausgangspreis in %, positiv = Nachlass; null ohne Ausgangspreis oder ohne Abweichung.</param>
/// <param name="Hinweis">Warum ein Preis fehlt.</param>
internal sealed record MengenzeileAusgabe(Guid Id, decimal Menge, string Einheit, string EinheitText, int Preiseinheit, decimal? Ausgangspreis, decimal? Nachlass, decimal? Preis, decimal? Stueckpreis, decimal? Wert,
    decimal? Abweichung, string? Hinweis, string? Herkunft = null, Mengenvorschlag? Vorschlag = null, Altpreis? Altpreis = null);

/// <summary>Preis im Angebot, aus dem die Zeile kopiert ist.</summary>
/// <param name="Aenderung">Neuer gegen alten Preis je Einheit in %, positiv = teurer; null ohne neuen Preis oder in anderer Währung.</param>
internal sealed record Altpreis(decimal Preis, int Preiseinheit, string Waehrung, decimal? Aenderung);

/// <summary>Neuere freigegebene Version der Kalkulation.</summary>
/// <param name="Text">„neuere Version 3 verfügbar, Preis 18,32 → 18,90“.</param>
internal sealed record NeuereKalkulation(int Version, string Text, bool PreiseGleich);

/// <summary>Angabe an der Position, die vom Artikel abweicht. Leeren des Felds übernimmt den Artikel.</summary>
/// <param name="Feld">werkstoff, oberflaeche oder gewichtKg.</param>
internal sealed record Angabenabweichung(string Feld, string Angebot, string Stamm);

/// <summary>Andere Dickentoleranz als die Vorgabe: Aus welcher Platte gehobelt wird, entscheidet der Mensch.</summary>
/// <param name="Offen">Noch nicht entschieden; das Angebot lässt sich so nicht ausgeben.</param>
internal sealed record Dickenwahl(bool Offen, IReadOnlyList<Dickenpreis> Dicken);

/// <param name="Preis">Grundpreis der ersten Menge mit dieser Platte; null ohne Preis oder ohne Recht auf Preislisten.</param>
internal sealed record Dickenpreis(decimal DickeMm, decimal? Preis, int Preiseinheit, bool Gewaehlt);

/// <param name="Bezug">Einmalkosten: Position, für die sie anfallen. Alternative und optionale Position: die Hauptposition.</param>
/// <param name="Zaehlt">Ob sie in die Summe zählt; Einmalkosten zählen wie ihre Position.</param>
/// <param name="Nachkalkulation">Was sich in der Anfrage nach der Kalkulation geändert hat und wie weit die Nachkalkulation ist.</param>
/// <param name="Dickenvorgabe">Dickentoleranz, die ohne eigene gilt; null, wenn die Ware keine hat.</param>
/// <param name="Plattenvorschlag">Platte, die „Neuware“ oder „Regenerat“ erfüllt, wenn Sorte oder Platte dem widersprechen.</param>
/// <param name="Belegzeilen">Zeilen unter der Bezeichnung, wie sie im Beleg stehen, ohne den eigenen Text.</param>
internal sealed record PositionAusgabe(Guid Id, int Nummer, Angebotspositionsart Art, int? Anfrageposition, string? Artikel, string? Index, string? Zeichnungsnummer, string? KundenSachnummer, string Bezeichnung,
    string? Text, int? LieferzeitAt, int? Kalkulation, int? Kalkulationsversion, string? Preisgrund, IReadOnlyList<MengenzeileAusgabe> Mengen, NeuereKalkulation? Neuer, IReadOnlyList<string> Hinweise,
    string? Werkstoff, string? Oberflaeche, decimal? GewichtKg, string? BezeichnungEn, bool Beistellung, Werkzeugeigentum? Eigentum, Guid? Bezug, IReadOnlyList<string> Belegzeilen,
    IReadOnlyList<Angabenabweichung> Abweichungen, Zaehlweise Zaehlweise, bool Zaehlt, string? Nachkalkulation, string? Sorte, string? Farbe, string? Rezyklat, decimal? LaengeMm, decimal? BreiteMm, decimal? StaerkeMm,
    decimal? AusgangsdickeMm, decimal? DickentoleranzMm, decimal? MasstoleranzMm, string? Kante, decimal? DickentoleranzMinusMm, Dickenwahl? Dickenwahl, Positionsabschluss? Antwort, Material.Contracts.Dickentoleranz? Dickenvorgabe,
    Preise.Contracts.Plattenvorschlag? Plattenvorschlag);

/// <summary>Was der Kunde zur Position gesagt hat.</summary>
/// <param name="Preis">Preis der erreichten Mengenzeile.</param>
/// <param name="Grund">Absagegrund als Text.</param>
/// <param name="Bestellung">Nummer der Bestellung, 1 = die erste.</param>
internal sealed record Positionsabschluss(Positionsantwort Antwort, decimal? Menge, decimal? Preis, int? Preiseinheit, decimal? Wert, string? Grund, string? Text, int? Bestellung);

/// <param name="Positionen">Nummern der Positionen, die sie enthält.</param>
/// <param name="Wert">Summe dieser Positionen ohne Zuschläge.</param>
internal sealed record Bestellungsausgabe(int Nummer, Bestellart Bestellart, string? Bestellnummer, DateOnly Bestelldatum, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Besteller, Belegverweis? Dokument,
    IReadOnlyList<int> Positionen, decimal Wert, string? Entscheidung, string? Von, DateTimeOffset? Am);

/// <param name="Wert">Summe der bestellten Positionen ohne Zuschläge; die rechnet erst der Auftrag.</param>
/// <param name="Interessent">Der Kunde ist im Stamm noch Interessent.</param>
internal sealed record Abschlussausgabe(Bestellart? Bestellart, string? Bestellnummer, DateOnly? Bestelldatum, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Besteller, Belegverweis? Bestellung, decimal? Wert,
    string? Absagegrund, string? Absagetext, string? Entscheidung, string? Von, DateTimeOffset? Am, bool Interessent);

internal sealed record NachfassungAusgabe(DateTimeOffset Zeit, string Von, string Text);

/// <param name="Wieder">Nächster Termin; null = keiner.</param>
internal sealed record NachfassEingabe(int Version, string? Text = null, DateOnly? Wieder = null);

internal sealed record BestellpositionEingabe(int? Position = null, decimal? Menge = null);

/// <param name="RestOffen">Der Kunde bestellt den Rest vielleicht später.</param>
/// <param name="Restgrund">Warum der Kunde die übrigen Positionen nicht bestellt; entfällt, wenn der Rest offen bleibt.</param>
/// <param name="Entscheidung">Warum trotz der Warnungen angenommen wird.</param>
internal sealed record AnnahmeEingabe(int Version, string? Bestellnummer = null, DateOnly? Bestelldatum = null, bool Telefonisch = false, string? Besteller = null, IReadOnlyList<BestellpositionEingabe>? Positionen = null,
    string? Restgrund = null, string? Resttext = null, string? Entscheidung = null, IReadOnlyList<string>? GeseheneWarnungen = null, bool RestOffen = false);

internal sealed record Annahmepruefung(IReadOnlyList<BestellpositionEingabe>? Positionen = null);

/// <param name="Preis">Je <paramref name="Preiseinheit"/>.</param>
/// <param name="Vorschlag">Eine größere angebotene Menge kostet insgesamt weniger; nur intern.</param>
internal sealed record Bestellzeile(int Position, decimal Menge, string EinheitText, decimal Preis, int Preiseinheit, decimal Wert, string? Hinweis, Mengenvorschlag? Vorschlag = null);

internal sealed record Bestellzuschlag(string Text, decimal? Betrag);

/// <param name="Wert">Summe der Positionen ohne Zuschläge.</param>
/// <param name="Mindermenge">Der Warenwert liegt unter dem Mindestauftragswert; den Betrag nennt der Satz nur mit dem Recht darauf.</param>
/// <param name="Fehler">Je Positionsnummer, 0 = zur ganzen Bestellung.</param>
internal sealed record Annahmevorschau(IReadOnlyList<Bestellzeile> Positionen, decimal Wert, IReadOnlyList<Bestellzuschlag> Zuschlaege, string? Mindermenge, IReadOnlyList<Annahmewarnung> Warnungen, IReadOnlyDictionary<int, string> Fehler);

/// <param name="Positionen">null = das ganze Angebot.</param>
internal sealed record AbsageEingabe(int Version, string? Grund = null, string? Text = null, IReadOnlyList<int>? Positionen = null);

/// <summary>Eine einzelne Absage war ein Irrtum.</summary>
internal sealed record RuecknahmeEingabe(int Version, int? Position = null);

/// <param name="Hinweise">Nur zur Kenntnis; sie brauchen weder Haken noch Grund.</param>
/// <param name="Sperre">Warum diese Version gar nicht bestellbar ist.</param>
internal sealed record Annahmevorbereitung(IReadOnlyList<Annahmewarnung> Warnungen, IReadOnlyList<string> Hinweise, string? Sperre);

internal sealed record VereinbarungsstufeAusgabe(decimal AbMenge, decimal Preis);

/// <param name="Vereinbarung">Nummer, sobald es sie gibt.</param>
/// <param name="Freigabehinweis">Warum der Preis erst gilt, wenn eine zweite Person ihn freigibt.</param>
internal sealed record VereinbarungszeileAusgabe(int Position, string Artikel, string? Index, string Bezeichnung, IReadOnlyList<VereinbarungsstufeAusgabe> Stufen, string Einheit, decimal Preismenge, Preise.Contracts.Vereinbarungsbefund Befund,
    string? Vereinbarung, IReadOnlyList<string> Fehler, IReadOnlyList<string> Hinweise, IReadOnlyList<Preise.Contracts.Verdraengung> Bestehend, string? Freigabehinweis, bool WartetAufFreigabe);

internal sealed record VereinbarungsvorschlagAusgabe(DateOnly? GueltigAb, DateOnly? GueltigBis, IReadOnlyList<VereinbarungszeileAusgabe> Zeilen);

/// <param name="Verdraengt">Nummern der bestehenden Vereinbarungen, die der Benutzer im Vergleich gesehen hat und ersetzen will.</param>
internal sealed record FestschreibenEingabe(IReadOnlyList<int>? Positionen = null, DateOnly? GueltigBis = null, IReadOnlyList<string>? Verdraengt = null);

/// <summary>Ansichten der Liste VA25.</summary>
internal enum Nachfassfilter
{
    /// <summary>Beim Kunden, noch ohne Antwort.</summary>
    Offen,

    /// <summary>Heute oder früher nachzufassen.</summary>
    Faellig,

    /// <summary>Ausgegeben, aber nicht als versendet gemeldet.</summary>
    NichtVersendet,
    Abgelaufen,

    /// <summary>Entwürfe, die auf die Freigabe warten.</summary>
    Freigabe,
}

internal enum Hinweisart
{
    /// <summary>Steht dem Ausgeben im Weg.</summary>
    Fehlt,
    Warnung,
    Information,
}

/// <param name="Anfrageposition">Freigegebene Position der Anfrage, die im Angebot fehlt und sich übernehmen lässt.</param>
/// <param name="Sprungziel">Wo es sich nachtragen lässt (<c>#/…</c>).</param>
/// <param name="PreiseNeu">Preise und Zuschläge neu zu holen behebt es.</param>
internal sealed record Hinweis(Hinweisart Art, string Text, int? Anfrageposition = null, string? Sprungziel = null, bool PreiseNeu = false);

/// <summary>Zuschlag am Bildschirm, in der Sprache der Oberfläche.</summary>
internal sealed record Zuschlagausgabe(Zuschlagsort Ort, string Text, decimal? Betrag, int? Position);

/// <param name="Groesste">Größter Nachlass in %, null = keiner.</param>
/// <param name="Aufschlaege">Zeilen über dem kalkulierten Preis.</param>
/// <param name="OhneKalkulation">Zeilen mit Preis von Hand, zu denen es keinen kalkulierten gibt.</param>
internal sealed record Preisabweichung(int Nachlaesse, decimal? Groesste, int Aufschlaege, int OhneKalkulation);

/// <param name="Gruende">Überschrittene Grenzen. Ohne das Feldrecht steht zur Preisgrenze höchstens „Preisabweichung“ da, beim Rechnen nichts.</param>
/// <param name="Sperrt">Ausgeben geht erst nach der Freigabe.</param>
/// <param name="Geaendert">Was seit der Freigabe schlechter geworden ist; sie gilt dann nicht mehr.</param>
/// <param name="DarfEntscheiden">Dieser Benutzer kann jetzt freigeben oder ablehnen.</param>
/// <param name="Hindernis">Warum er es trotz des Rechts nicht kann.</param>
/// <param name="ErstBeimSichern">Ein Preis liegt unter dem kalkulierten; ob er eine Freigabe braucht, zeigt sich beim Sichern.</param>
internal sealed record Freigabeausgabe(IReadOnlyList<string> Gruende, bool Sperrt, Freigabestatus Status, IReadOnlyList<string> Geaendert, string? AngefordertVon, DateTimeOffset? AngefordertAm, string? Bitte, string? EntschiedenVon,
    DateTimeOffset? EntschiedenAm, string? Text, bool DarfEntscheiden, string? Hindernis, bool ErstBeimSichern = false);

/// <param name="Grund">Pflicht beim Ablehnen.</param>
internal sealed record Freigabeentscheidung(int Version, bool? Freigeben = null, string? Grund = null);

internal sealed record VersionKurz(Guid Id, int Versionsnummer, Angebotsstatus Status, DateOnly Angebotsdatum, decimal? Netto, decimal Angebotswert, string? AusgegebenVon, DateTimeOffset? AusgegebenAm, DateTimeOffset? VersendetAm,
    string? Aenderungsgrund);

internal sealed record Belegverweis(Guid Dokument, int Version, string? Pruefsumme, bool Demobeleg);

/// <param name="Positionssumme">Zählende Positionen ohne Zuschläge; null ohne Summe.</param>
/// <param name="ZuschlagVerdeckt">Im Netto steckt ein Mindermengenzuschlag, den dieser Benutzer nicht sehen darf.</param>
/// <param name="OffenerWert">Nach einer Teilabsage: was noch zu bestellen ist, ohne Zuschläge. Die Summe bleibt, wie sie im Beleg steht.</param>
/// <param name="RestOffen">Der Rest lässt sich noch zu diesen Bedingungen bestellen.</param>
/// <param name="RestAbgelaufen">Der Rest war offen geblieben, das Angebot gilt nicht mehr; eine Bestellung aus der Zeit davor lässt sich noch erfassen.</param>
/// <param name="Belegfaehig">Belegdienst und Dokumentablage sind installiert: Ausgeben erzeugt ein PDF.</param>
internal sealed record AngebotAusgabe(Guid Id, string Nummer, int Versionsnummer, Angebotsstatus Status, string? Partner, string Kunde, int? Anfrage, string? Kundenreferenz, string? Betreuer,
    DateOnly Angebotsdatum, DateOnly GueltigBis, string Sprache, string Waehrung, string Anschrift,
    [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Ansprechpartner,
    [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? AnsprechpartnerEMail,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] string? Zahlungsbedingung,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] string? Lieferbedingung,
    string? Kopftext, bool KopftextEigen, string? Fusstext, bool FusstextEigen,
    IReadOnlyList<PositionAusgabe> Positionen, Angebotssumme Summe, decimal? Steuersatz, Preisabweichung Abweichung, Freigabeausgabe Freigabe, IReadOnlyList<Hinweis> Hinweise, Belegverweis? Beleg, bool Belegfaehig,
    string? AusgegebenVon, DateTimeOffset? AusgegebenAm, Versandweg? Versandweg,
    [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Versandempfaenger,
    string? VersendetVon, DateTimeOffset? VersendetAm, string? Aenderungsgrund, string? Verwerfungsgrund, IReadOnlyList<VersionKurz> Versionen, string ErstelltVon, DateTimeOffset GeaendertAm, int Version,
    DateOnly? Anfragedatum, string? BetreuerTelefon, string? BetreuerEMail, decimal? Positionssumme, IReadOnlyList<Zuschlagausgabe> Zuschlaege, bool ZuschlagVerdeckt,
    bool Abgelaufen, DateOnly? NachfassenAm, IReadOnlyList<NachfassungAusgabe> Nachfassungen, Abschlussausgabe? Abschluss, decimal? OffenerWert,
    Angebotsverweis? Herkunft, IReadOnlyList<Angebotsverweis> Kopien, bool Restpositionen, bool RestOffen, bool RestAbgelaufen, IReadOnlyList<Bestellungsausgabe> Bestellungen);

/// <summary>Anderes Angebot, aus dem dieses kopiert ist oder das aus ihm entstanden ist.</summary>
internal sealed record Angebotsverweis(string Nummer, int Versionsnummer, Kopierart Art, Angebotsstatus? Status, string? Kunde);

/// <param name="Art">Ohne Angabe die offenen Positionen, wenn es welche gibt, sonst alles.</param>
/// <param name="Positionen">Nummern der gewählten Positionen; null = der Vorschlag.</param>
/// <param name="Partner">Anderer Kunde; ohne ihn und ohne <paramref name="Kunde"/> bleibt es derselbe.</param>
/// <param name="Kunde">Name, wenn der andere Kunde nicht im Stamm steht.</param>
/// <param name="Handpreise">Nachlässe und Preise von Hand übernehmen; braucht das Recht dazu.</param>
/// <param name="Version">Beim Anlegen: Stand, den die Vorschau gelesen hat.</param>
/// <param name="Schluessel">Beim Anlegen: aus der Vorschau.</param>
internal sealed record KopieEingabe(Kopierart? Art = null, IReadOnlyList<int>? Positionen = null, string? Partner = null, string? Kunde = null, bool Handpreise = false, int? Version = null, Guid? Schluessel = null);

/// <param name="Sperre">Warum es für diesen Kunden kein Angebot gibt.</param>
/// <param name="OffeneMoeglich">Nach einer Teilabsage oder Teilbestellung ist etwas offen.</param>
/// <param name="Handpreise">Mengenzeilen mit Nachlass oder Preis von Hand.</param>
/// <param name="DarfHandpreise">Hat das Recht, sie zu übernehmen.</param>
internal sealed record Kopievorschau(int Version, Guid Schluessel, Kopierart Art, bool OffeneMoeglich, string? Partner, string Kunde, bool GleicherKunde, string Sprache, string Waehrung, string Altwaehrung, DateOnly GueltigBis,
    int Handpreise, bool DarfHandpreise, string? Sperre, IReadOnlyList<string> Hinweise, IReadOnlyList<Kopieposition> Positionen);

/// <param name="Uebernehmen">Kommt mit.</param>
/// <param name="Grund">Warum sie nicht vorgeschlagen ist.</param>
/// <param name="Teil">Einmalkosten: Nummer der Position, ohne die sie nicht mitkommen.</param>
internal sealed record Kopieposition(int Nummer, Angebotspositionsart Art, string Bezeichnung, string? Artikel, string? Index, string? Zeichnungsnummer, bool Uebernehmen, string? Grund, int? Teil, IReadOnlyList<string> Hinweise,
    IReadOnlyList<Kopiemenge> Mengen);

/// <param name="Handpreis">Alter Preis mit Nachlass oder von Hand, z. B. „3 % Nachlass“.</param>
internal sealed record Kopiemenge(decimal Menge, string EinheitText, decimal? Altpreis, int Altpreiseinheit, decimal? Preis, int Preiseinheit, decimal? Aenderung, string? Handpreis, string? Hinweis);

/// <param name="FreigabeAbFreiemPreis">null = nicht prüfen.</param>
internal sealed record EinstellungAusgabe(int GueltigkeitTage, bool EndbetragAusweisen, decimal Steuersatz, decimal FreigabeAbWert, decimal FreigabeAbNachlass, int Version, decimal? FreigabeAbFreiemPreis, int FreigabeAbTagen, bool VierAugen, int NachfassenNachVersand,
    int NachfassenVorAblauf);

internal sealed record EinstellungEingabe(int? GueltigkeitTage = null, bool? EndbetragAusweisen = null, decimal? Steuersatz = null, decimal? FreigabeAbWert = null, decimal? FreigabeAbNachlass = null, int Version = 0,
    decimal? FreigabeAbFreiemPreis = null, int? FreigabeAbTagen = null, bool? VierAugen = null, int? NachfassenNachVersand = null, int? NachfassenVorAblauf = null);

/// <summary>Was eine Position der Mappe für das Angebot bedeutet.</summary>
internal static class Mappenstand
{
    public static bool Anbietbar(Mappenposition p) => p is { Status: Mappenpositionsstatus.Freigegeben, Kalkulation: not null, FreigegebeneVersion: not null };

    public static string Text(Mappenpositionsstatus s) => s switch
    {
        Mappenpositionsstatus.Offen => "noch nicht begonnen",
        Mappenpositionsstatus.InArbeit => "in Arbeit",
        Mappenpositionsstatus.Kalkuliert => "kalkuliert, nicht freigegeben",
        Mappenpositionsstatus.Rueckfrage => "Rückfrage offen",
        Mappenpositionsstatus.NichtMachbar => "nicht machbar",
        _ => "freigegeben",
    };
}
