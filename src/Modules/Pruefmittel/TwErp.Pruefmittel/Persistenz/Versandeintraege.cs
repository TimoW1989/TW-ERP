using TwErp.Kernel.Data;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Tabelle <c>pruefmittel.sendung</c>: Prüfmittel, die zusammen an ein Labor gehen. Den Stand leitet <see cref="Versandregeln.Status"/> aus den Positionen ab.</summary>
[Protokolliert(Objektart, Schluessel = nameof(Nummer))]
internal sealed class SendungEintrag : IMandantEigen, IVersioniert
{
    public const string Objektart = "Pruefmittelsendung";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    /// <summary>Wie am Prüfmittel; beim Versenden Pflicht.</summary>
    [AuchBeimAnlegen]
    public string? Labor { get; set; }

    /// <summary>Straße und Ort, je Zeile eine Angabe; vorbelegt aus der letzten Sendung an dasselbe Labor.</summary>
    public string? Anschrift { get; set; }

    /// <summary>Bis dahin soll alles zurück sein; danach entsteht eine Aufgabe.</summary>
    [AuchBeimAnlegen]
    public DateOnly Ruecktermin { get; set; }

    /// <summary>Steht auf dem Begleitschein.</summary>
    public string? Bemerkung { get; set; }

    public DateOnly? Versandtag { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? VersendetAm { get; set; }

    [NichtProtokolliert]
    public string? VersendetVon { get; set; }

    public string? Stornogrund { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? StorniertAm { get; set; }

    [NichtProtokolliert]
    public string? StorniertVon { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    [NichtProtokolliert]
    public DateTimeOffset ErstelltAm { get; set; }

    public List<PositionEintrag> Positionen { get; } = [];

    public int Version { get; set; }

    /// <summary>Nur mit geladenen <see cref="Positionen"/>.</summary>
    [NichtProtokolliert]
    public Sendungsstatus Status => Versandregeln.Status(VersendetAm is not null, StorniertAm is not null, Positionen.Select(p => p.Stand));
}

/// <summary>Tabelle <c>pruefmittel.sendungsposition</c>. Mit dem Versand steht alles fest, was auf dem Begleitschein steht.</summary>
[ProtokollTeil("Prüfmittel", Bezeichner = nameof(Pruefmittel))]
internal sealed class PositionEintrag : IMandantEigen
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string MandantNummer { get; set; } = "";

    public Guid SendungId { get; set; }

    [NichtProtokolliert]
    public SendungEintrag? Sendung { get; set; }

    public Guid PruefmittelId { get; set; }

    /// <summary>Nummer des Prüfmittels; sie ändert sich nie.</summary>
    [NichtProtokolliert]
    public string Pruefmittel { get; set; } = "";

    [NichtProtokolliert]
    public string Bezeichnung { get; set; } = "";

    /// <summary>Zeilen des Begleitscheins als Stand vom Versand; null im Entwurf.</summary>
    [NichtProtokolliert]
    public string? Angaben { get; set; }

    /// <summary>Extern mit Werkszeugnis oder akkreditiert.</summary>
    public Kalibrierweg Weg { get; set; }

    /// <summary>Das Labor darf einstellen, wenn es nötig ist.</summary>
    public bool Justieren { get; set; } = true;

    public Positionsstand Stand { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? ZurueckAm { get; set; }

    [NichtProtokolliert]
    public string? ZurueckVon { get; set; }

    /// <summary>Anteil an der Rechnung; zugleich die Kosten der Kalibrierung, die zu dieser Sendung gehört. Ein Storno der Kalibrierung ändert nichts daran.</summary>
    [Feldberechtigung(PruefmittelFeldrechte.KostenSehen)]
    public decimal? KostenEuro { get; set; }
}

internal enum Rueckgabeart
{
    InOrdnung,

    /// <summary>Bei der Rückgabe gemeldet; die Meldung sperrt.</summary>
    Auffaellig,

    /// <summary>Ging ans Labor, während es noch ausgegeben war.</summary>
    Versendet,
}

/// <summary>Tabelle <c>pruefmittel.ausleihe</c>: Journal, wer ein Prüfmittel wann und wo hatte. Höchstens eine Zeile je Prüfmittel ist offen.</summary>
internal sealed class AusleiheEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid PruefmittelId { get; set; }

    /// <summary>Name, wie er damals hieß: Einen Ausweis gibt es nicht, und nicht jeder hat einen Zugang.</summary>
    public string An { get; set; } = "";

    public string? Arbeitsplatz { get; set; }

    public DateTimeOffset Seit { get; set; }

    public string AusgegebenVon { get; set; } = "";

    public DateTimeOffset? ZurueckAm { get; set; }

    public string? ZurueckVon { get; set; }

    public Rueckgabeart? Rueckgabe { get; set; }
}
