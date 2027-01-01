using TwErp.Kernel.Data;
using TwErp.Vorgang.Domain;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Rückfrage <c>vorgang.rueckfrage</c>. Zuständig, Frist und Eskalation führt ihre Aufgabe beim Empfänger (<see cref="AufgabeEintrag.RueckfrageId"/>).</summary>
[Protokolliert("Rückfrage")]
internal sealed class RueckfrageEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Nummer { get; set; } = "";

    /// <summary>Kennung, die der Browser vergibt: doppelt gesendet zählt einmal.</summary>
    [NichtProtokolliert]
    public Guid Eingabe { get; set; }

    public string Typ { get; set; } = "";

    public string Objektschluessel { get; set; } = "";

    public string Text { get; set; } = "";

    /// <summary>Tag, den der Fragende nennt, z. B. der Wunschtermin.</summary>
    public DateOnly? Datum { get; set; }

    [NichtProtokolliert]
    public Guid AbsenderId { get; set; }

    public string Absender { get; set; } = "";

    /// <summary>Seine Rolle; sie bekommt die Antwort, wenn er nicht mehr da ist.</summary>
    [NichtProtokolliert]
    public string AbsenderRolle { get; set; } = "";

    /// <summary>Rolle, die die Frage zur Kenntnis bekommt.</summary>
    [NichtProtokolliert]
    public string? ZurKenntnis { get; set; }

    /// <summary>Wer sie gestellt, übernommen, weitergegeben oder beantwortet hat.</summary>
    [NichtProtokolliert]
    public List<Guid> Beteiligte { get; set; } = [];

    public Rueckfragestatus Status { get; set; }

    /// <summary>Kennung der gewählten Option.</summary>
    public string? Entscheidung { get; set; }

    public DateOnly? Entscheidungsdatum { get; set; }

    [NichtProtokolliert]
    public string? Antwort { get; set; }

    [NichtProtokolliert]
    public string? BeantwortetVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? BeantwortetAm { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? GelesenAm { get; set; }

    /// <summary>Nach der Entscheidung ist am Objekt noch etwas zu tun.</summary>
    [NichtProtokolliert]
    public bool FolgeOffen { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

internal enum Beitragsart
{
    Gestellt,
    Uebernommen,
    Weitergegeben,
    Zurueckgestellt,
    Nachgefragt,
    Ergaenzt,
    Beantwortet,
    Gelesen,
    Folge,
    Zurueckgezogen,
    Hinfaellig,
    Eskaliert,
}

/// <summary>Verlauf einer Rückfrage <c>vorgang.rueckfragebeitrag</c>, nur anhängend.</summary>
internal sealed class RueckfragebeitragEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid RueckfrageId { get; set; }

    /// <summary>Kennung des Browsers bei einer Eingabe; null bei Vermerken des Systems.</summary>
    public Guid? Eingabe { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public Beitragsart Art { get; set; }

    /// <summary>Name der Person oder „System“.</summary>
    public string Wer { get; set; } = "";

    public string? Text { get; set; }

    public string? Entscheidung { get; set; }

    public DateOnly? Datum { get; set; }
}

/// <summary>Verweis auf ein Dokument in einer Version <c>vorgang.rueckfragebeleg</c>.</summary>
internal sealed class RueckfragebelegEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid RueckfrageId { get; set; }

    public Guid Dokument { get; set; }

    public int Dokumentversion { get; set; }

    public string Bezeichnung { get; set; } = "";
}

/// <summary>Abwesenheit mit Vertreter <c>vorgang.vertretung</c>; beide Tage zählen mit.</summary>
[Protokolliert("Vertretung")]
internal sealed class VertretungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public Guid PersonId { get; set; }

    [AuchBeimAnlegen]
    public string Person { get; set; } = "";

    [NichtProtokolliert]
    public Guid VertreterId { get; set; }

    [AuchBeimAnlegen]
    public string Vertreter { get; set; } = "";

    [AuchBeimAnlegen]
    public DateOnly Von { get; set; }

    [AuchBeimAnlegen]
    public DateOnly Bis { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public int Version { get; set; }
}
