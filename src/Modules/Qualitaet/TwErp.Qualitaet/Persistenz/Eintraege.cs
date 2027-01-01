using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Data;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>Tabelle <c>qualitaet.befund</c>: Etwas ist nicht in Ordnung. Die Menge in Klärung führt die Fertigung; hier steht, wie viele Stück der Befund betrifft und was entschieden ist.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class BefundEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Befund";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public Befundherkunft Herkunft { get; set; }

    public Befundstatus Status { get; set; }

    /// <summary>Schlüssel aus dem Fehlerkatalog.</summary>
    [AuchBeimAnlegen]
    public string Fehlerart { get; set; } = "";

    /// <summary>Betroffene Stück; null = nicht bekannt, 0 = die Meldung ist zurückgenommen.</summary>
    [AuchBeimAnlegen]
    public int? Menge { get; set; }

    public Verursacher Verursacher { get; set; }

    public string? Beschreibung { get; set; }

    [NichtProtokolliert]
    public string? Fertigungsauftrag { get; set; }

    [NichtProtokolliert]
    public Guid? ArbeitsgangId { get; set; }

    [NichtProtokolliert]
    public string? Arbeitsgangnummer { get; set; }

    [NichtProtokolliert]
    public string? Arbeitsplatz { get; set; }

    public string? Artikel { get; set; }

    public string? ArtikelIndex { get; set; }

    public string? Charge { get; set; }

    [NichtProtokolliert]
    public Guid? ReklamationId { get; set; }

    [NichtProtokolliert]
    public ReklamationEintrag? Reklamation { get; set; }

    /// <summary>Der Fertigungsauftrag ruht wegen dieses Befunds.</summary>
    public bool AuftragGesperrt { get; set; }

    public bool ChargeGesperrt { get; set; }

    /// <summary>Mit dem Abschluss der Reklamation erledigt, ohne eigenen Entscheid.</summary>
    [NichtProtokolliert]
    public DateTimeOffset? AbgeschlossenAm { get; set; }

    /// <summary>Was der Befund meint, eindeutig je Mandant: So legt dieselbe Meldung ihn nur einmal an.</summary>
    [NichtProtokolliert]
    public string Quelle { get; set; } = "";

    /// <summary>Rückmeldung, aus der er stammt.</summary>
    [NichtProtokolliert]
    public Guid? Meldung { get; set; }

    /// <summary>Damit gehen gutgemeldete Stück in die Klärung; die Fertigung nennt ihn im Ereignis.</summary>
    [NichtProtokolliert]
    public Guid? Klaerungsschluessel { get; set; }

    [NichtProtokolliert]
    public Guid? Klaerungsmeldung { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset GemeldetAm { get; set; }

    /// <summary>Wer ihn von Hand erfasst hat; bei Rückmeldungen leer, denn dort steht es in der Fertigung.</summary>
    [NichtProtokolliert]
    public string? GemeldetVon { get; set; }

    public List<EntscheidEintrag> Entscheide { get; } = [];

    public int Version { get; set; }

    /// <summary>Berechnete Spalte für die Suche.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    [NichtProtokolliert]
    public IReadOnlyList<Teilentscheid> Stand => [.. Entscheide.Select(e => new Teilentscheid(e.Stand, e.Menge ?? 0))];

    [NichtProtokolliert]
    public int OffeneMenge => Befundregeln.Offen(Menge, Stand);

    public void StatusNeu() => Status = Befundregeln.Status(Menge, AbgeschlossenAm is not null, Stand);
}

/// <summary>Tabelle <c>qualitaet.entscheid</c>: was mit den Stück eines Befunds geschieht, auch in Teilen.</summary>
[ProtokollTeil("Entscheid", Bezeichner = nameof(Nr))]
internal sealed class EntscheidEintrag : IMandantEigen
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid BefundId { get; set; }

    public int Nr { get; set; }

    public Entscheidart Art { get; set; }

    /// <summary>null = der ganze Befund, wenn dessen Menge nicht bekannt ist.</summary>
    public int? Menge { get; set; }

    /// <summary>Grund aus dem Katalog bei Ausschuss und Nacharbeit.</summary>
    public string? Grund { get; set; }

    /// <summary>Unter welcher Auflage es weitergeht; bei den anderen Arten eine Bemerkung.</summary>
    public string? Auflage { get; set; }

    public Entscheidstand Stand { get; set; }

    /// <summary>Vom Gerät; zugleich der Schlüssel der Buchung in der Fertigung.</summary>
    [NichtProtokolliert]
    public Guid Schluessel { get; set; }

    /// <summary>Buchung in der Fertigung; null, solange sie aussteht oder nicht nötig ist.</summary>
    [NichtProtokolliert]
    public Guid? Meldung { get; set; }

    /// <summary>In der Fertigung ist nichts zu buchen.</summary>
    [NichtProtokolliert]
    public bool OhneBuchung { get; set; }

    [NichtProtokolliert]
    public string? BeantragtVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? BeantragtAm { get; set; }

    /// <summary>Wer entschieden oder die Sonderfreigabe erteilt hat; leer, wenn es aus der Rückmeldung kommt.</summary>
    [NichtProtokolliert]
    public string? EntschiedenVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? EntschiedenAm { get; set; }

    /// <summary>Beantragt und erteilt von derselben Person, weil OQM1 das erlaubt.</summary>
    public bool Allein { get; set; }

    /// <summary>Warum der Antrag abgelehnt oder der Entscheid überholt ist.</summary>
    public string? Bemerkung { get; set; }
}

/// <summary>
/// Tabelle <c>qualitaet.reklamation</c>. Was beanstandet ist (Teil, Menge, Beschreibung), steht am Befund; hier steht, mit wem und was daraus folgt.
/// </summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class ReklamationEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Reklamation";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [NichtProtokolliert]
    public Reklamationsrichtung Richtung { get; set; }

    public Reklamationsstatus Status { get; set; }

    /// <summary>Kunde oder Lieferant, wie er beim Erfassen hieß.</summary>
    [AuchBeimAnlegen]
    [Feldberechtigung(QualitaetFeldrechte.PartnerSehen)]
    public string? Partnername { get; set; }

    [Feldberechtigung(QualitaetFeldrechte.PartnerSehen)]
    public string? Partner { get; set; }

    /// <summary>Kundenauftrag.</summary>
    [Feldberechtigung(QualitaetFeldrechte.PartnerSehen)]
    public string? Auftrag { get; set; }

    /// <summary>Nummer der Beanstandung beim Kunden oder Lieferanten.</summary>
    [Feldberechtigung(QualitaetFeldrechte.PartnerSehen)]
    public string? Fremdreferenz { get; set; }

    public DateOnly Eingang { get; set; }

    /// <summary>Bis dahin erwartet die andere Seite eine Antwort.</summary>
    [AuchBeimAnlegen]
    public DateOnly Frist { get; set; }

    /// <summary>D1: wer daran arbeitet.</summary>
    public string? Team { get; set; }

    /// <summary>D4.</summary>
    public string? Ursache { get; set; }

    /// <summary>D8, bei einer unberechtigten die Begründung.</summary>
    public string? Abschluss { get; set; }

    /// <summary>null, solange niemand es beurteilt hat.</summary>
    public bool? Berechtigt { get; set; }

    /// <summary>Gutschrift, Fracht, Sortieren; die Nacharbeit selbst zählt die Fertigung.</summary>
    [Feldberechtigung(QualitaetFeldrechte.KostenSehen)]
    public decimal? KostenEuro { get; set; }

    [NichtProtokolliert]
    public Guid Schluessel { get; set; }

    [NichtProtokolliert]
    public Guid? Dokument { get; set; }

    [NichtProtokolliert]
    public int? Dokumentversion { get; set; }

    /// <summary>Zuletzt ausgegebener 8D-Bericht; 0 = noch keiner.</summary>
    [NichtProtokolliert]
    public int Berichtversion { get; set; }

    public DateTimeOffset? BerichtAm { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? AbgeschlossenAm { get; set; }

    [NichtProtokolliert]
    public string? AbgeschlossenVon { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErstelltAm { get; set; }

    public List<MassnahmeEintrag> Massnahmen { get; } = [];

    [NichtProtokolliert]
    public List<BefundEintrag> Befunde { get; } = [];

    public int Version { get; set; }
}

/// <summary>Tabelle <c>qualitaet.massnahme</c>.</summary>
[ProtokollTeil("Maßnahme", Bezeichner = nameof(Nr))]
internal sealed class MassnahmeEintrag : IMandantEigen
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid ReklamationId { get; set; }

    [NichtProtokolliert]
    public ReklamationEintrag? Reklamation { get; set; }

    public int Nr { get; set; }

    public Massnahmenart Art { get; set; }

    public string Text { get; set; } = "";

    [NichtProtokolliert]
    public Guid? PersonId { get; set; }

    /// <summary>Wer sie erledigt.</summary>
    public string? Person { get; set; }

    public DateOnly Frist { get; set; }

    public DateTimeOffset? ErledigtAm { get; set; }

    [NichtProtokolliert]
    public string? ErledigtVon { get; set; }

    /// <summary>Ab diesem Tag ist zu beurteilen, ob sie gewirkt hat; null = nicht nötig.</summary>
    public DateOnly? PruefenAm { get; set; }

    public bool? Wirksam { get; set; }

    /// <summary>Was die Prüfung ergeben hat.</summary>
    public string? Pruefergebnis { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? GeprueftAm { get; set; }

    [NichtProtokolliert]
    public string? GeprueftVon { get; set; }

    public bool Entfallen { get; set; }

    [NichtProtokolliert]
    public Massnahmenstatus Status => Reklamationsregeln.Status(Entfallen, ErledigtAm, PruefenAm, Wirksam);
}

/// <summary>Tabelle <c>qualitaet.fehlerart</c>: gepflegte Gründe; was fehlt, gilt wie in der Fertigung oder ab Werk.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Schluessel))]
internal sealed class FehlerartEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Fehlerart";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    public Grundart Art { get; set; }

    [AuchBeimAnlegen]
    public string Bezeichnung { get; set; } = "";

    public bool Gesperrt { get; set; }

    /// <summary>Wer den Grund meldet, legt damit einen Befund an.</summary>
    [AuchBeimAnlegen]
    public bool MitBefund { get; set; }

    public int Version { get; set; }
}

/// <summary>Tabelle <c>qualitaet.einstellung</c>: eine Zeile je Mandant; ohne sie gelten die Werte hier.</summary>
[Protokolliert("Qualitaetseinstellung")]
internal sealed class EinstellungEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Wer eine Sonderfreigabe beantragt, darf sie auch selbst erteilen.</summary>
    [AuchBeimAnlegen]
    public bool AlleinFreigeben { get; set; }

    [AuchBeimAnlegen]
    public int FristTage { get; set; } = Reklamationsregeln.FristTage;

    [AuchBeimAnlegen]
    public int WirksamkeitTage { get; set; } = Reklamationsregeln.WirksamkeitTage;

    public int Version { get; set; }
}
