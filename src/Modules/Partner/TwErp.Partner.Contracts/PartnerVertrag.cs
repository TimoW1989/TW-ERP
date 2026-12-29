using TwErp.Kernel.Sicherheit;

namespace TwErp.Partner.Contracts;

/// <summary>Schlüssel der Feldberechtigungen des Moduls (<see cref="FeldrechtAttribute"/>).</summary>
public static class PartnerFeldrechte
{
    /// <summary>Personen mit Kontaktdaten.</summary>
    public const string AnsprechpartnerSehen = "partner.ansprechpartner.sehen";

    /// <summary>Zahlungs- und Lieferbedingung, Buchungsnummern, Steuerangaben, Mindestbestell- und Mindestauftragswert, Sperrgründe.</summary>
    public const string KonditionenSehen = "partner.konditionen.sehen";
}

/// <summary>Rolle eines Geschäftspartners. Ein Stammsatz kann mehrere haben; die Nummer bleibt dieselbe.</summary>
public enum Partnerrolle
{
    Kunde,
    Lieferant,
    Fremdbearbeiter,
    Spediteur,
}

/// <summary>Lebenslauf einer Rolle. Interessent gibt es beim Kunden, Angefragt bei den übrigen.</summary>
public enum Rollenstatus
{
    Interessent,
    Angefragt,
    Aktiv,
}

/// <summary>Sperren, je Partner und Art höchstens eine wirksame.</summary>
public enum Sperrart
{
    /// <summary>Kunde: Angebot mit Warnung, Auftrag gesperrt; laufende Fertigung unberührt.</summary>
    Auftragssperre,

    /// <summary>Kunde: kein Lieferschein. Eigene, bewusste Stufe; folgt nie aus der Auftragssperre.</summary>
    Liefersperre,

    /// <summary>Lieferant und Fremdbearbeiter: keine neue Bestellung, Wareneingang offener Bestellungen möglich.</summary>
    Bestellsperre,

    /// <summary>Ganzer Satz: nicht mehr wählbar, vorhandene Belege lesbar.</summary>
    Stammsatzsperre,
}

/// <summary>Was ein Belegmodul mit dem Partner vorhat; danach richtet sich die Wirkung der Sperren.</summary>
public enum Vorhaben
{
    Angebot,
    Auftrag,
    Lieferschein,
    Bestellung,
    Wareneingang,
}

public enum Zulaessigkeit
{
    Frei,

    /// <summary>Erlaubt, der Benutzer muss den Hinweis aber sehen.</summary>
    Warnung,
    Gesperrt,
}

/// <summary>Auskunft „Darf der Beleg entstehen?“ mit Klartext ohne Sperrgrund (der braucht das Feldrecht Konditionen).</summary>
public sealed record Vorhabenbefund(Vorhaben Vorhaben, Zulaessigkeit Zulaessigkeit, string? Meldung);

/// <param name="Nummer">Laufende Nummer beim Partner; zusammen mit der Partnernummer der fachliche Schlüssel.</param>
/// <param name="Empfaenger">Abweichender Empfängername, sonst null.</param>
public sealed record AdresseInfo(int Nummer, string? Bezeichnung, string? Empfaenger, string? Strasse, string? Zusatz, string? Plz, string? Ort, string Land,
    string? Anlieferzeiten, string? Fahrerhinweis);

/// <summary>Zahlungsbedingung aus dem Katalog des Mandanten.</summary>
public sealed record ZahlungsbedingungInfo(string Schluessel, string Bezeichnung, int TageNetto, decimal? SkontoProzent, int? SkontoTage)
{
    /// <summary>Text für den Beleg; null, solange keiner gepflegt ist (dann steht dort die Bezeichnung).</summary>
    public string? Belegtext { get; init; }

    public string? BelegtextEn { get; init; }
}

/// <summary>Lieferbedingung aus dem Katalog des Mandanten.</summary>
public sealed record LieferbedingungInfo(string Schluessel, string Bezeichnung, string? Ort)
{
    /// <summary>Text für den Beleg; null, solange keiner gepflegt ist (dann steht dort die Bezeichnung).</summary>
    public string? Belegtext { get; init; }

    public string? BelegtextEn { get; init; }
}

/// <summary>Person beim Kunden, an die ein Beleg geht.</summary>
/// <param name="Nummer">Laufende Nummer beim Partner; zusammen mit der Partnernummer der fachliche Schlüssel.</param>
/// <param name="Sprache">Eigene Belegsprache (ISO 639-1), sonst null.</param>
/// <param name="VorgabeAngebot">„Vorgabe für Angebot“ ist gesetzt.</param>
public sealed record AnsprechpartnerInfo(int Nummer, string Name, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? Telefon, [property: Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)] string? EMail, string? Sprache, bool VorgabeAngebot);

public enum Mindestwertherkunft
{
    /// <summary>Standard des Mandanten.</summary>
    Standard,

    /// <summary>Eigener Wert am Kunden.</summary>
    Kunde,
}

/// <summary>Wirksamer Mindestauftragswert. Was ein Beleg darunter tut (auffüllen), rechnet das Modul preise.</summary>
/// <param name="BetragEuro">Netto; 0 = kein Mindestauftragswert.</param>
public sealed record MindestauftragswertInfo(decimal BetragEuro, Mindestwertherkunft Herkunft);

/// <summary>Kunde aus Sicht der Belegmodule: alles, was ein Beleg vorbelegt.</summary>
/// <param name="Nummer">Wirksame Partnernummer; weicht von der gefragten ab, wenn der Satz durch einen anderen ersetzt ist.</param>
/// <param name="ErsetztFuer">Gefragte Nummer, wenn sie ersetzt ist, sonst null.</param>
/// <param name="Sprache">Belegsprache (ISO 639-1), gepflegt oder aus dem Land.</param>
/// <param name="Steuerfall">Gepflegt oder abgeleitet; null, solange er sich nicht ableiten lässt.</param>
/// <param name="Rechnungsadresse">Eigene Rechnungsadresse, sonst die Hauptadresse; null, wenn beide fehlen.</param>
/// <param name="FruehereNummern">Nummern, die dieser Satz ersetzt, auch über mehrere Stufen. Belege und Preisblätter können sie noch tragen.</param>
public sealed record KundeInfo(string Nummer, string? ErsetztFuer, string Name, string? Name2, string Kurzname, Rollenstatus Status, IReadOnlyList<Sperrart> Sperren,
    string Land, string Sprache, string Waehrung, AdresseInfo? Rechnungsadresse, AdresseInfo? Lieferadresse,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] ZahlungsbedingungInfo? Zahlungsbedingung,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] LieferbedingungInfo? Lieferbedingung,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] string? Steuerfall,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] string? UstIdNr,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] MindestauftragswertInfo Mindestauftragswert, IReadOnlyList<string> FruehereNummern)
{
    /// <summary>Wählbare Ansprechpartner, „Vorgabe für Angebot“ zuerst; inaktive und anonymisierte fehlen.</summary>
    [Feldrecht(PartnerFeldrechte.AnsprechpartnerSehen)]
    public IReadOnlyList<AnsprechpartnerInfo> Ansprechpartner { get; init; } = [];

    public Guid? BetreuerId { get; init; }

    public string? Betreuer { get; init; }
}

/// <summary>Lieferant, Fremdbearbeiter oder Spediteur.</summary>
/// <param name="Rollen">Seine Rollen ohne „Kunde“.</param>
/// <param name="Verfahren">Angebotene Fremdleistungen, z. B. Verzinken.</param>
/// <param name="RegelLieferzeitTage">Arbeitstage, sonst null.</param>
public sealed record LieferantInfo(string Nummer, string? ErsetztFuer, string Name, string Kurzname, IReadOnlyDictionary<Partnerrolle, Rollenstatus> Rollen,
    IReadOnlyList<Sperrart> Sperren, string Land, string Sprache, string Waehrung, IReadOnlyList<string> Verfahren, int? RegelLieferzeitTage,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] ZahlungsbedingungInfo? Zahlungsbedingung,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] LieferbedingungInfo? Lieferbedingung,
    [property: Feldrecht(PartnerFeldrechte.KonditionenSehen)] decimal? MindestbestellwertEuro);

/// <summary>Treffer der Partnerwahl.</summary>
public sealed record Partnertreffer(string Nummer, string Name, string? Plz, string? Ort, IReadOnlyDictionary<Partnerrolle, Rollenstatus> Rollen);

/// <summary>Kunde zu einer eingegangenen Nachricht.</summary>
/// <param name="Genau">Genau diese Mailadresse ist hinterlegt; sonst spricht nur die Firmendomäne oder der Name dafür.</param>
/// <param name="Grund">Klartext ohne Mailadresse, z. B. „Mailadresse steht im Kundenstamm“.</param>
public sealed record AbsenderKunde(string Nummer, string Kurzname, bool Genau, string Grund);

/// <summary>Auskunft über Kunden für Kalkulation, Angebot, Auftrag, Versand. Ersetzte Sätze löst sie auf.</summary>
public interface IKundenAuskunft
{
    /// <summary>Kunde (auch Interessent) zur Partnernummer; null, wenn es ihn nicht gibt oder er die Rolle Kunde nicht hat.</summary>
    Task<KundeInfo?> LesenAsync(string nummer, CancellationToken ct = default);

    /// <summary>Wählbare Kunden zur Eingabe; gesperrte Stammsätze fehlen.</summary>
    Task<IReadOnlyList<Partnertreffer>> SucheAsync(string text, int max, CancellationToken ct = default);

    /// <summary>
    /// Kunden zu Absender und Firmennamen einer Nachricht, der wahrscheinlichste zuerst, höchstens drei. Mehrere Kunden mit derselben Adresse, Domäne oder Firma stehen
    /// alle da; keiner davon gilt als genau. Postfachanbieter zählen nicht als Firma, gesperrte Stammsätze fehlen.
    /// </summary>
    Task<IReadOnlyList<AbsenderKunde>> ZumAbsenderAsync(string? adresse, IReadOnlyList<string> firmen, CancellationToken ct = default);

    /// <summary>Wirkung der Sperren. Unbekannte Kunden sind gesperrt, nie frei.</summary>
    Task<Vorhabenbefund> PruefeAsync(string nummer, Vorhaben vorhaben, CancellationToken ct = default);

    /// <summary>Die wirksame Vorgabe je Art; die engere Geltung gewinnt (Artikel vor Lieferadresse vor Kunde).</summary>
    Task<IReadOnlyList<WirksameVorgabe>> VorgabenAsync(Kundenbezug bezug, CancellationToken ct = default);
}

/// <summary>Auskunft über Lieferanten, Fremdbearbeiter und Spediteure.</summary>
public interface ILieferantenAuskunft
{
    /// <summary>null, wenn es den Partner nicht gibt oder er nur Kunde ist.</summary>
    Task<LieferantInfo?> LesenAsync(string nummer, CancellationToken ct = default);

    Task<IReadOnlyList<Partnertreffer>> SucheAsync(string text, Partnerrolle? rolle, int max, CancellationToken ct = default);

    Task<Vorhabenbefund> PruefeAsync(string nummer, Vorhaben vorhaben, CancellationToken ct = default);
}
