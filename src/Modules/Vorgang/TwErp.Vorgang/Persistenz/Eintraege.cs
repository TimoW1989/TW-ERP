using TwErp.Kernel.Data;
using TwErp.Vorgang.Contracts;

namespace TwErp.Vorgang.Persistenz;

/// <summary>Aufgabe <c>vorgang.aufgabe</c>; je Typ, Objekt und Anlass höchstens eine.</summary>
[Protokolliert("Aufgabe")]
internal sealed class AufgabeEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Typ { get; set; } = "";

    public string Objektschluessel { get; set; } = "";

    public string Anlass { get; set; } = "";

    public string Text { get; set; } = "";

    /// <summary>Statt des Typnamens, z. B. „Termin zusagen“.</summary>
    public string? Titel { get; set; }

    /// <summary>Bis wann der Kunde es braucht.</summary>
    [NichtProtokolliert]
    public DateOnly? Bedarf { get; set; }

    /// <summary>Berechnet: Beginn des Tages <see cref="Bedarf"/>, sonst die Frist.</summary>
    [NichtProtokolliert]
    public DateTimeOffset Dringlich { get; private set; }

    /// <summary>Automatik, die die Aufgabe führt; null, wenn ein Modul sie auf eine Benutzeraktion hin angelegt hat.</summary>
    public string? Automatik { get; set; }

    [NichtProtokolliert]
    public string AngelegtVon { get; set; } = "";

    public string Rolle { get; set; } = "";

    /// <summary>Wer sie angenommen hat oder an wen sie ging; null = die Rolle.</summary>
    [NichtProtokolliert]
    public Guid? ZustaendigId { get; set; }

    public string? Zustaendig { get; set; }

    public DateTimeOffset Frist { get; set; }

    public Aufgabenstatus Status { get; set; }

    public DateTimeOffset? WiedervorlageAm { get; set; }

    public int Eskalationsstufe { get; set; }

    /// <summary>Rolle, die die Aufgabe nach der letzten Eskalation zusätzlich sieht.</summary>
    public string? EskalationsRolle { get; set; }

    /// <summary>Ab wann der Wächter (erneut) eskaliert; null = nicht mehr.</summary>
    [NichtProtokolliert]
    public DateTimeOffset? EskaliertAb { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? ErledigtAm { get; set; }

    [NichtProtokolliert]
    public string? ErledigtVon { get; set; }

    /// <summary>Vom System abgeschlossen: kommt der Anlass wieder, wird sie wieder geöffnet.</summary>
    [NichtProtokolliert]
    public bool VomSystemAbgeschlossen { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    /// <summary>Gehört zu dieser Rückfrage; beantwortet wird dort, nicht an der Aufgabe.</summary>
    [NichtProtokolliert]
    public Guid? RueckfrageId { get; set; }

    /// <summary>Nur für <see cref="ZustaendigId"/> und deren Vertreter, nicht für die Kollegen der Rolle.</summary>
    [NichtProtokolliert]
    public bool Persoenlich { get; set; }

    /// <summary>Objekt einer von Hand angelegten Aufgabe; sonst sagt es der Typ.</summary>
    [NichtProtokolliert]
    public string? BezugModul { get; set; }

    [NichtProtokolliert]
    public string? BezugArt { get; set; }

    /// <summary>Wer sie von Hand angelegt hat; er sieht, was daraus wird.</summary>
    [NichtProtokolliert]
    public Guid? AngelegtVonId { get; set; }

    /// <summary>Berechnete Suchspalte (Objekt, Text, Zuständiger).</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";
}

/// <summary>Art eines Verlaufseintrags.</summary>
internal enum Verlaufsart
{
    Angelegt,
    Angenommen,
    Weitergegeben,
    Zurueckgestellt,
    Kommentar,
    Erledigt,
    Geoeffnet,
    Eskaliert,
    Zurueckgezogen,
}

/// <summary>Verlauf <c>vorgang.verlauf</c>, nur anhängend: wer hat wann was getan und warum.</summary>
internal sealed class VerlaufEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public Guid AufgabeId { get; set; }

    public DateTimeOffset Zeit { get; set; }

    public Verlaufsart Art { get; set; }

    /// <summary>Benutzer oder „system (…)“ wie im Änderungsprotokoll.</summary>
    public string Wer { get; set; } = "";

    public bool VomSystem { get; set; }

    public string? Text { get; set; }
}

/// <summary>Einstellungen des Mandanten <c>vorgang.einstellung</c>; ohne Zeile gelten die Vorgaben.</summary>
[Protokolliert("Aufgabeneinstellung")]
internal sealed class EinstellungEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public TimeOnly Arbeitsbeginn { get; set; } = Domain.Arbeitszeitfenster.Vorgabe.Beginn;

    [AuchBeimAnlegen]
    public TimeOnly Arbeitsende { get; set; } = Domain.Arbeitszeitfenster.Vorgabe.Ende;

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public ICollection<TypEinstellungEintrag> Typen { get; } = [];

    public ICollection<EskalationEintrag> Eskalationen { get; } = [];
}

/// <summary>Abweichung von der Vorgabe eines Vorgangstyps.</summary>
[ProtokollTeil("Aufgabentyp", Bezeichner = nameof(Typ))]
internal sealed class TypEinstellungEintrag
{
    public string MandantNummer { get; set; } = "";

    public string Typ { get; set; } = "";

    [AuchBeimAnlegen]
    public string Rolle { get; set; } = "";

    [AuchBeimAnlegen]
    public int FristStunden { get; set; }

    [AuchBeimAnlegen]
    public int EskalationStunden { get; set; }
}

/// <summary>Glied der Eskalationskette: an wen es nach <see cref="Rolle"/> geht; null = an niemanden.</summary>
[ProtokollTeil("Eskalation von", Bezeichner = nameof(Rolle))]
internal sealed class EskalationEintrag
{
    public string MandantNummer { get; set; } = "";

    public string Rolle { get; set; } = "";

    [AuchBeimAnlegen]
    public string? NaechsteRolle { get; set; }
}

/// <summary>Letzter Durchlauf des Fristenwächters je Mandant <c>vorgang.waechterlauf</c>, gemeinsam für alle Host-Instanzen.</summary>
internal sealed class WaechterlaufEintrag : IMandantEigen
{
    public string MandantNummer { get; set; } = "";

    public DateTimeOffset LetzterLauf { get; set; }

    public DateTimeOffset? LetzterAbgleich { get; set; }

    /// <summary>Fehler des letzten Abgleichs (Automatik und Art, ohne Daten); null = in Ordnung.</summary>
    public string? Fehler { get; set; }
}
