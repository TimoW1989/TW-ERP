using TwErp.Kernel.Data;
using TwErp.Partner.Contracts;

namespace TwErp.Partner.Persistenz;

/// <summary>Gemeinsame Felder: Id und Optimistic Concurrency.</summary>
internal interface IVersioniert
{
    Guid Id { get; }

    /// <summary>Steigt mit jeder Änderung um 1.</summary>
    int Version { get; set; }
}

/// <summary>Zeile, die zu einem Partner gehört und eigenständig gesichert wird (Adresse, Ansprechpartner, Sperre, Vorgabe).</summary>
internal interface IPartnerteil : IVersioniert
{
    Guid PartnerId { get; set; }

    string PartnerNummer { get; set; }
}

/// <summary>Tabelle <c>partner.partner</c>: ein Satz je Firma, gleich wie viele Rollen sie hat.</summary>
[Protokolliert("Partner", Schluessel = nameof(Nummer))]
internal sealed class PartnerEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Fachlicher Schlüssel je Mandant, vom System vergeben, danach fest.</summary>
    public string Nummer { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Name2 { get; set; }

    public string Kurzname { get; set; } = "";

    /// <summary>ISO 3166-1 alpha-2.</summary>
    public string Land { get; set; } = "";

    /// <summary>Belegsprache; null = die des Landes.</summary>
    public string? Sprache { get; set; }

    public string Waehrung { get; set; } = "";

    [NichtProtokolliert]
    public Guid? BetreuerId { get; set; }

    /// <summary>Name des Betreuers, damit er lesbar bleibt, wenn es den Benutzer nicht mehr gibt.</summary>
    public string? Betreuer { get; set; }

    /// <summary>Zentrale der Firma.</summary>
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Telefon { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? EMail { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? UstIdNr { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Steuernummer { get; set; }

    /// <summary><see cref="Domain.Steuerfall"/>; null = Vorschlag aus Land und USt-IdNr.</summary>
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Steuerfall { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Debitorennummer { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Kreditorennummer { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Warum es den Partner trotz gleicher USt-IdNr. ein zweites Mal gibt.</summary>
    [AuchBeimAnlegen]
    public string? Dublettengrund { get; set; }

    /// <summary>Nummer des Partners, der an die Stelle dieses gesperrten Satzes tritt.</summary>
    public string? ErsetztDurch { get; set; }

    /// <summary>PLZ und Ort der Hauptadresse (sonst der ersten), für Liste, Suche und Dubletten.</summary>
    [NichtProtokolliert]
    public string? Plz { get; set; }

    [NichtProtokolliert]
    public string? Ort { get; set; }

    [NichtProtokolliert]
    public string? Ortschluessel { get; set; }

    [NichtProtokolliert]
    public string Namensschluessel { get; set; } = "";

    /// <summary>Name, Zusatz und Kurzname ohne Umlaute.</summary>
    [NichtProtokolliert]
    public string Suchbegriffe { get; set; } = "";

    [NichtProtokolliert]
    public string? Telefonschluessel { get; set; }

    [NichtProtokolliert]
    public string? EMailDomaene { get; set; }

    /// <summary>Zuletzt vergebene laufende Nummer der Adressen.</summary>
    [NichtProtokolliert]
    public int Adresszaehler { get; set; }

    /// <summary>Zuletzt vergebene laufende Nummer der Ansprechpartner.</summary>
    [NichtProtokolliert]
    public int Personenzaehler { get; set; }

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<RolleEintrag> Rollen { get; } = [];
}

/// <summary>Tabelle <c>partner.rolle</c>: Status und Bedingungen je Rolle.</summary>
[ProtokollTeil("Rolle", Bezeichner = nameof(Rolle))]
internal sealed class RolleEintrag
{
    public Guid PartnerId { get; set; }

    /// <summary><see cref="Partnerrolle"/>.</summary>
    public string Rolle { get; set; } = "";

    /// <summary><see cref="Rollenstatus"/>.</summary>
    public string Status { get; set; } = "";

    /// <summary>Schlüssel im Katalog der Zahlungsbedingungen.</summary>
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Zahlungsbedingung { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Lieferbedingung { get; set; }

    public string? Versandart { get; set; }

    /// <summary>Partnernummer mit der Rolle Spediteur.</summary>
    public string? Regelspediteur { get; set; }

    /// <summary>Unsere Kundennummer beim Lieferanten.</summary>
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? UnsereKundennummer { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public decimal? MindestbestellwertEuro { get; set; }

    /// <summary>Nur Kunde: eigener Mindestauftragswert (netto); null = Standard des Mandanten, 0 = keiner.</summary>
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public decimal? MindestauftragswertEuro { get; set; }

    /// <summary>Übliche Liefer- bzw. Durchlaufzeit in Arbeitstagen.</summary>
    public int? RegelLieferzeitTage { get; set; }

    /// <summary>Angebotene Fremdleistungen, Kennungen mit Komma.</summary>
    public string? Verfahren { get; set; }
}

/// <summary>Tabelle <c>partner.adresse</c>. Adressen werden nicht gelöscht, sondern nicht mehr verwendet.</summary>
[Protokolliert("Adresse", Schluessel = nameof(Protokollschluessel))]
internal sealed class AdresseEintrag : IMandantEigen, IPartnerteil
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PartnerId { get; set; }

    [NichtProtokolliert]
    public string PartnerNummer { get; set; } = "";

    /// <summary>Laufende Nummer beim Partner; Schlüssel für Vorgaben und Belege.</summary>
    [NichtProtokolliert]
    public int Nummer { get; set; }

    public string Protokollschluessel => $"{PartnerNummer}/{Nummer}";

    /// <summary><see cref="Domain.Adressart"/>.</summary>
    public string Art { get; set; } = "";

    /// <summary>Wird für ihre Art vorbelegt.</summary>
    public bool Vorgabe { get; set; }

    public bool NichtMehrVerwenden { get; set; }

    public string? Bezeichnung { get; set; }

    public string? Empfaenger { get; set; }

    public string? Strasse { get; set; }

    public string? Zusatz { get; set; }

    public string? Plz { get; set; }

    public string? Ort { get; set; }

    public string Land { get; set; } = "";

    public string? Anlieferzeiten { get; set; }

    public string? Fahrerhinweis { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? RechnungsEMail { get; set; }

    /// <summary>Kennung für die elektronische Rechnung, z. B. Leitweg-ID.</summary>
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? ERechnungKennung { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Tabelle <c>partner.ansprechpartner</c>: nur geschäftliche Kontaktdaten. Jede Angabe hängt am Feldrecht, auch im Änderungsprotokoll;
/// Anonymisieren leert Satz und Protokoll und lässt die Nummer stehen.
/// </summary>
[Protokolliert("Ansprechpartner", Schluessel = nameof(Protokollschluessel))]
internal sealed class AnsprechpartnerEintrag : IMandantEigen, IPartnerteil
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PartnerId { get; set; }

    [NichtProtokolliert]
    public string PartnerNummer { get; set; } = "";

    [NichtProtokolliert]
    public int Nummer { get; set; }

    public string Protokollschluessel => $"{PartnerNummer}/{Nummer}";

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string Name { get; set; } = "";

    /// <summary><see cref="Domain.Kontaktaufgabe"/> mit Komma.</summary>
    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Aufgaben { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Telefon { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Mobil { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? EMail { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Sprache { get; set; }

    /// <summary>Laufende Nummer der Adresse, an der er sitzt.</summary>
    public int? Adresse { get; set; }

    /// <summary><see cref="Domain.Empfangsbeleg"/> mit Komma.</summary>
    public string? VorgabeFuer { get; set; }

    [Feldberechtigung(PartnerFeldrechte.AnsprechpartnerSehen)]
    public string? Bemerkung { get; set; }

    /// <summary>Für neue Belege nicht mehr wählbar.</summary>
    public bool Inaktiv { get; set; }

    public DateTimeOffset? AnonymisiertAm { get; set; }

    [NichtProtokolliert]
    public string? Telefonschluessel { get; set; }

    [NichtProtokolliert]
    public string? Mobilschluessel { get; set; }

    [NichtProtokolliert]
    public string? EMailDomaene { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>partner.sperre</c>; aufgehobene bleiben als Verlauf stehen.</summary>
[Protokolliert("Sperre", Schluessel = nameof(Protokollschluessel))]
internal sealed class SperreEintrag : IMandantEigen, IPartnerteil
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PartnerId { get; set; }

    [NichtProtokolliert]
    public string PartnerNummer { get; set; } = "";

    public string Protokollschluessel => $"{PartnerNummer}/{Art}";

    /// <summary><see cref="Sperrart"/>.</summary>
    [NichtProtokolliert]
    public string Art { get; set; } = "";

    /// <summary><see cref="Domain.Sperrgrundart"/>.</summary>
    [AuchBeimAnlegen]
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string Sperrgrund { get; set; } = "";

    [AuchBeimAnlegen]
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Sperrtext { get; set; }

    /// <summary>Letzter Tag der Sperre; null = unbefristet.</summary>
    [AuchBeimAnlegen]
    public DateOnly? Bis { get; set; }

    [NichtProtokolliert]
    public string GesetztVon { get; set; } = "";

    public DateTimeOffset? AufgehobenAm { get; set; }

    [NichtProtokolliert]
    public string? AufgehobenVon { get; set; }

    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public string? Aufhebungsgrund { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>partner.vorgabe</c>: Kundenvorgaben mit Geltung und Beginn.</summary>
[Protokolliert("Vorgabe", Schluessel = nameof(Protokollschluessel))]
internal sealed class VorgabeEintrag : IMandantEigen, IPartnerteil
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PartnerId { get; set; }

    [NichtProtokolliert]
    public string PartnerNummer { get; set; } = "";

    public string Protokollschluessel => $"{PartnerNummer}/{Art}";

    /// <summary><see cref="Vorgabeart"/>; nach dem Anlegen fest, ebenso die Geltung.</summary>
    [NichtProtokolliert]
    public string Art { get; set; } = "";

    [AuchBeimAnlegen]
    public string Wert { get; set; } = "";

    [AuchBeimAnlegen]
    public string? Zusatz { get; set; }

    [AuchBeimAnlegen]
    public int? Lieferadresse { get; set; }

    [AuchBeimAnlegen]
    public string? Artikel { get; set; }

    [AuchBeimAnlegen]
    public DateOnly GueltigAb { get; set; }

    /// <summary>Woher die Vorgabe stammt, z. B. „Rahmenvertrag 2026, Abschnitt 4“.</summary>
    [AuchBeimAnlegen]
    public string? Quelle { get; set; }

    /// <summary>Wer sie zuletzt geändert hat.</summary>
    [NichtProtokolliert]
    public string GeaendertVon { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>partner.einstellung</c>: höchstens ein Satz je Mandant; ohne ihn gelten die Werte ab Werk.</summary>
[Protokolliert("Partnereinstellung", Schluessel = nameof(MandantNummer))]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Mindestauftragswert der Kunden ohne eigenen Wert.</summary>
    [AuchBeimAnlegen]
    [Feldberechtigung(PartnerFeldrechte.KonditionenSehen)]
    public decimal MindestauftragswertEuro { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>partner.bedingung</c>: Zahlungs- und Lieferbedingungen des Mandanten.</summary>
[Protokolliert("Bedingung", Schluessel = nameof(Protokollschluessel))]
internal sealed class BedingungEintrag : IMandantEigen, IVersioniert
{
    public const string Zahlung = "Zahlung";
    public const string Lieferung = "Lieferung";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="Zahlung"/> oder <see cref="Lieferung"/>.</summary>
    public string Art { get; set; } = "";

    public string Schluessel { get; set; } = "";

    public string Bezeichnung { get; set; } = "";

    /// <summary>Zahlungs- und Lieferbedingungen dürfen denselben Schlüssel haben.</summary>
    public string Protokollschluessel => $"{Art}/{Schluessel}";

    /// <summary>Nur Zahlung.</summary>
    public int? TageNetto { get; set; }

    public decimal? SkontoProzent { get; set; }

    public int? SkontoTage { get; set; }

    /// <summary>Nur Lieferung: Ort zur Klausel.</summary>
    public string? Ort { get; set; }

    /// <summary>Text auf dem Beleg, deutsch und englisch.</summary>
    public string? Belegtext { get; set; }

    public string? BelegtextEn { get; set; }

    /// <summary>Neue Kunden bzw. Lieferanten bekommen sie von selbst.</summary>
    public bool Vorgabe { get; set; }

    public bool Gesperrt { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}
