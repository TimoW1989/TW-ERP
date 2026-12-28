using System.Text.Json.Serialization;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

// Ein- und Ausgaben der API unter /api/auftrag. Kein record trägt Kosten oder Preisgrenzen. Felder aus Preisfelder.Alle entfernt der Feldfilter ohne auftrag.preis.sehen.

/// <summary>Position in der Eingabe. Aus dem Angebot übernommene halten Artikel und Menge fest.</summary>
/// <param name="Id">null = neu.</param>
/// <param name="VonHand">true: <paramref name="Preis"/> gilt; sonst der gefundene.</param>
/// <param name="Preiseinheit">Zählt nur ohne gefundenen Preis; sonst gilt dessen Einheit.</param>
internal sealed record PositionEingabe(Guid? Id = null, Auftragspositionsart? Art = null, string? Artikel = null, string? Index = null, string? Bezeichnung = null, string? BezeichnungEn = null, string? Zeichnungsnummer = null,
    string? KundenSachnummer = null, string? Bestellposition = null, string? Text = null, decimal? Menge = null, string? Einheit = null, bool VonHand = false, decimal? Preis = null, int? Preiseinheit = null, string? Preisgrund = null,
    string? Werkstoff = null, string? Oberflaeche = null, decimal? GewichtKg = null, string? Sorte = null, string? Farbe = null, string? Rezyklat = null, decimal? LaengeMm = null, decimal? BreiteMm = null, decimal? StaerkeMm = null,
    decimal? AusgangsdickeMm = null, decimal? DickentoleranzMm = null, decimal? DickentoleranzMinusMm = null, decimal? MasstoleranzMm = null, string? Kante = null, int? LieferzeitAt = null, bool Beistellung = false,
    string? Zeugnis = null, DateOnly? Wunschtermin = null);

/// <param name="Angebot">Nur beim Anlegen: Nummer des angenommenen Angebots; dann genügt sie.</param>
/// <param name="Angebotsbestellung">Welche Bestellung dazu; ohne Angabe die erste ohne Auftrag.</param>
/// <param name="Eingang">Stichtag der Preise; ohne Angabe heute.</param>
/// <param name="Doppelgrund">Pflicht, wenn es die Bestellnummer beim Kunden schon gibt.</param>
/// <param name="Rechnungsanschrift">null = aus dem Kundenstamm; ebenso Ansprechpartner und Bedingungen beim Anlegen.</param>
/// <param name="Kopftext">null = Textbaustein.</param>
internal sealed record AuftragEingabe(int Version = 0, string? Angebot = null, string? Partner = null, Bestellart Bestellart = Bestellart.Schriftlich, string? Bestellnummer = null, DateOnly? Bestelldatum = null, DateOnly? Eingang = null,
    string? Besteller = null, string? Doppelgrund = null, string? Rechnungsanschrift = null, string? Lieferanschrift = null, string? Ansprechpartner = null, string? AnsprechpartnerEMail = null, string? Zahlungsbedingung = null,
    string? Lieferbedingung = null, string? Kopftext = null, string? Fusstext = null, IReadOnlyList<PositionEingabe>? Positionen = null, int? Angebotsbestellung = null);

internal sealed record Versionseingabe(int Version);

/// <param name="Termine">Stand der Einteilungen, die auf dem Bildschirm standen; die Zusage eines anderen ändert die Version des Auftrags nicht. null = nicht prüfen.</param>
internal sealed record BestaetigungEingabe(int Version, IReadOnlyList<Terminstand>? Termine = null);

/// <param name="Version">Stand der Einteilung.</param>
internal sealed record Terminstand(int Position, int Version);

internal sealed record VersandEingabe(int Version, Versandweg? Weg = null, string? Empfaenger = null);

/// <param name="Version">Stand der Einteilung, nicht des Auftrags.</param>
/// <param name="Materialeingang">Beigestelltes Material ist da; null lässt den gespeicherten Tag stehen.</param>
internal sealed record Terminzusage(int Position, int Version, DateOnly? Termin = null, DateOnly? Materialeingang = null, string? Grund = null);

internal sealed record TerminEingabe(IReadOnlyList<Terminzusage>? Zusagen = null);

/// <param name="WartetAuf">null = liegt bei niemandem.</param>
/// <param name="Termin">Frühester zugesagter Versandtag.</param>
/// <param name="Offen">Positionen ohne zugesagten Termin.</param>
/// <param name="TerminBis">Spätester zugesagter Versandtag; <paramref name="Termine"/> zählt die verschiedenen.</param>
internal sealed record AuftragZeile(string Nummer, string Kunde, string Partner, string? Bestellnummer, DateOnly Eingang, Auftragsstatus Status, Wartestelle? WartetAuf, DateOnly? Termin, DateOnly? Wunschtermin, int Positionen, int Offen,
    decimal? Netto, string Waehrung, string? Betreuer, string? Angebot, DateTimeOffset GeaendertAm, DateOnly? TerminBis, int Termine, DateOnly? WunschterminBis, int Wunschtermine)
{
    /// <summary>Termine je Position, wenn der Auftrag mehr als einen hat.</summary>
    public IReadOnlyList<Einzeltermin> Einzeltermine { get; init; } = [];

    [JsonIgnore]
    public bool Verschieden => Termine > 1 || Wunschtermine > 1 || (Termine > 0 && Offen > 0);
}

internal sealed record Einzeltermin(int Position, string Bezeichnung, DateOnly? Termin, DateOnly? Wunschtermin);

/// <param name="Fruehester">Vorschlag aus Starttag und Lieferzeit; null, wenn sich keiner rechnen lässt.</param>
/// <param name="Vorschlag">Was die Zusage vorbelegt: der Wunschtermin, aber nie früher als möglich.</param>
/// <param name="Hinweis">Wunschtermin und Möglichkeit passen nicht zusammen, oder warum es keinen Vorschlag gibt.</param>
/// <param name="Selbst">Sagt der Vertrieb mit der Bestätigung zu.</param>
internal sealed record EinteilungAusgabe(int Nummer, decimal Menge, DateOnly? Wunschtermin, DateOnly? BestaetigterTermin, DateOnly? Fruehester, DateOnly? Vorschlag, string? Hinweis, bool Selbst, string? ZugesagtVon, DateTimeOffset? ZugesagtAm, int Version);

/// <param name="AbweichungProzent">Unter dem gefundenen Preis; negativ darüber.</param>
/// <param name="Angaben">Zeilen, wie sie im Beleg stehen.</param>
/// <param name="OhneArtikel">Teil nach Zeichnung, dem sich hier ein Artikel zuordnen lässt.</param>
internal sealed record PositionAusgabe(Guid Id, int Nummer, Auftragspositionsart Art, Positionsstatus Status, int? Angebotsposition, string? Artikel, string? Index, string? Zeichnungsnummer, string? KundenSachnummer, string? Bestellposition,
    string Bezeichnung, string? BezeichnungEn, string? Text, decimal Menge, string Einheit, string EinheitText, decimal? Preis, int Preiseinheit, decimal? Wert, decimal? Fundpreis, decimal? AbweichungProzent, Auftragspreisquelle Preisquelle, bool VonHand,
    string? Preisgrund, string? Herkunft, string? KeinPreis, IReadOnlyList<string> Preishinweise, int? Kalkulation, int? Kalkulationsversion, string? Werkstoff, string? Oberflaeche, decimal? GewichtKg, string? Sorte, string? Farbe,
    string? Rezyklat, decimal? LaengeMm, decimal? BreiteMm, decimal? StaerkeMm, decimal? AusgangsdickeMm, decimal? DickentoleranzMm, decimal? DickentoleranzMinusMm, decimal? MasstoleranzMm, string? Kante, int? LieferzeitAt,
    int? LieferzeitVorgabe, bool Beistellung, DateOnly? Materialeingang, string? Zeugnis, int? ZuPosition, bool? EigentumKunde, IReadOnlyList<string> Angaben, EinteilungAusgabe? Einteilung, bool OhneArtikel);

internal sealed record Zuschlagausgabe(string Text, decimal Betrag, int? Position);

/// <summary>Was vor der Bestätigung noch fehlt.</summary>
/// <param name="Bei">Wer es erledigt.</param>
/// <param name="Position">null = am ganzen Auftrag.</param>
/// <param name="Feld">Feld in der Position oder im Kopf, wenn es dort einzutragen ist.</param>
/// <param name="Sprungziel">Adresse in der Oberfläche (<c>#/…</c>).</param>
internal sealed record OffenerPunkt(Wartestelle Bei, string Text, int? Position = null, string? Feld = null, string? Sprungziel = null);

internal sealed record Belegverweis(Guid Dokument, int Version, bool Demobeleg);

internal sealed record BestaetigungAusgabe(int Nummer, Bestaetigungsart Art, DateOnly Datum, string AusgegebenVon, DateTimeOffset AusgegebenAm, string? FreigabeVon, Versandweg? Versandweg,
    [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Versandempfaenger, string? VersendetVon, DateTimeOffset? VersendetAm, Belegverweis? Beleg);

/// <param name="ZuschlaegeVerdeckt">In der Summe steckt ein Mindermengenzuschlag, den der Benutzer nicht sehen darf.</param>
/// <param name="Bestellung">Bestellung, die schon am Angebot liegt.</param>
internal sealed record AuftragAusgabe(string Nummer, Auftragsstatus Status, Wartestelle? WartetAuf, string Partner, string Kunde, string? Angebot, int? Angebotsversion, Bestellart Bestellart, string? Bestellnummer, string? Doppelgrund,
    DateOnly Bestelldatum, DateOnly Eingang, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Besteller, Belegverweis? Bestellung, string? Betreuer, string Sprache, string Waehrung, string Rechnungsanschrift,
    string? Lieferanschrift, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Ansprechpartner, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? AnsprechpartnerEMail, string? Zahlungsbedingung,
    string? Zahlungsvorgabe, string? Lieferbedingung, string? Kopftext, bool KopftextEigen, string? Fusstext, bool FusstextEigen, IReadOnlyList<PositionAusgabe> Positionen, IReadOnlyList<Zuschlagausgabe> Zuschlaege,
    bool ZuschlaegeVerdeckt, decimal? Warenwert, decimal? Netto, decimal? Steuersatz, decimal? Steuer, decimal? Endbetrag, bool Freigabepflichtig, IReadOnlyList<string> Freigabegruende, bool DarfFreigeben, string? FreigabeVon,
    DateTimeOffset? FreigabeAm, IReadOnlyList<OffenerPunkt> Offen, IReadOnlyList<string> Hinweise, IReadOnlyList<BestaetigungAusgabe> Bestaetigungen, bool Belegfaehig, string ErstelltVon, DateTimeOffset GeaendertAm, int Version);

/// <summary>Angebot vor dem Anlegen: angenommen, schon ein Auftrag, oder zuerst die Bestellung erfassen.</summary>
/// <param name="Auftrag">Auftrag zur jüngsten Bestellung; null, solange eine Bestellung noch keinen hat.</param>
/// <param name="Bestellungen">Je Bestellung ein Auftrag.</param>
internal sealed record Angebotsstandort(string Nummer, int Version, Guid Id, bool Angenommen, string Stand, string Kunde, string? Auftrag, IReadOnlyList<Bestellstandort> Bestellungen);

internal sealed record Bestellstandort(int Nummer, string? Bestellnummer, DateOnly Bestelldatum, string? Auftrag);

internal sealed record Bestellnummertreffer(string Auftrag, DateOnly Bestelldatum, Auftragsstatus Status);

/// <param name="Montag">Erster Tag der Kalenderwoche.</param>
/// <param name="Termine">Zugesagte, noch nicht erledigte Lieferungen.</param>
internal sealed record Wochenlast(int Woche, DateOnly Montag, int Termine);

internal sealed record EinstellungAusgabe(int? LieferzeitZuschnitt, int? LieferzeitArtikel, int? LieferzeitFertigteil, bool SelbstZuschnitt, bool SelbstArtikel, bool EndbetragAusweisen, decimal Steuersatz, int Version);

internal sealed record EinstellungEingabe(int Version = 0, int? LieferzeitZuschnitt = null, int? LieferzeitArtikel = null, int? LieferzeitFertigteil = null, bool? SelbstZuschnitt = null, bool? SelbstArtikel = null,
    bool? EndbetragAusweisen = null, decimal? Steuersatz = null);
