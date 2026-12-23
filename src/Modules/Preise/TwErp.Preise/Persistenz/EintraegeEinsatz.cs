using TwErp.Kernel.Data;
using TwErp.Kernel.Persistenz;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>
/// Tabelle <c>preise.einsatzpreis</c>: Einkaufspreis eines Einsatzmaterials ab einem Tag. Bewusst nicht in <c>preisliste</c>: Was dort steht, sieht der Vertrieb. Hier kommt kein Verkaufsweg
/// vorbei, und jede Abfrage dieser Tabelle braucht das Kostenrecht.
/// </summary>
[Protokolliert("Materialpreis", Schluessel = nameof(Protokollschluessel))]
internal sealed class EinsatzpreisEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="Einsatzregeln.Schluessel"/>: dasselbe Material in jeder Schreibweise.</summary>
    [NichtProtokolliert]
    public string Schluessel { get; set; } = "";

    /// <summary>Material in Worten; steht im Protokoll und in der Liste.</summary>
    [NichtProtokolliert]
    public string Protokollschluessel { get; set; } = "";

    [NichtProtokolliert]
    public string? Artikel { get; set; }

    [NichtProtokolliert]
    public string? Werkstoff { get; set; }

    [NichtProtokolliert]
    public string? Sorte { get; set; }

    [NichtProtokolliert]
    public string? Form { get; set; }

    [NichtProtokolliert]
    public decimal? DickeVon { get; set; }

    [NichtProtokolliert]
    public decimal? DickeBis { get; set; }

    [AuchBeimAnlegen]
    public string Einheit { get; set; } = "KG";

    [AuchBeimAnlegen]
    public decimal Preismenge { get; set; } = 1m;

    [AuchBeimAnlegen, Feldberechtigung(PreiseRechte.EinsatzSehen)]
    public decimal Preis { get; set; }

    [AuchBeimAnlegen]
    public DateOnly GueltigAb { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigBis { get; set; }

    public string? Bemerkung { get; set; }

    /// <summary>Übernahme, aus der die Zeile stammt; null = von Hand.</summary>
    [NichtProtokolliert]
    public Guid? LaufId { get; set; }

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    [NichtProtokolliert]
    public string GeaendertVon { get; set; } = "";

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Einsatzpreiszeile ZuDomain() => new(Artikel, Werkstoff is null ? null : new(Werkstoff, Sorte, Form, DickeVon, DickeBis), Einheit, Preismenge, Preis, GueltigAb, GueltigBis);

    /// <summary>Neue Zeile; Material und Beginn stehen danach fest.</summary>
    public static EinsatzpreisEintrag Aus(Einsatzpreiszeile z, string? bemerkung, string wer) => new()
    {
        Id = Guid.CreateVersion7(),
        Schluessel = Einsatzregeln.Schluessel(z),
        Protokollschluessel = z.Material,
        Artikel = z.Artikel,
        Werkstoff = z.Gruppe?.Werkstoff,
        Sorte = z.Gruppe?.Sorte,
        Form = z.Gruppe?.Form,
        DickeVon = z.Gruppe?.DickeVon,
        DickeBis = z.Gruppe?.DickeBis,
        Einheit = z.Einheit,
        Preismenge = z.Preismenge,
        Preis = z.Preis,
        GueltigAb = z.GueltigAb,
        GueltigBis = z.GueltigBis,
        Bemerkung = bemerkung,
        GeaendertVon = wer,
        GeaendertAm = DateTimeOffset.UtcNow,
        Version = 1,
    };
}

/// <summary>Tabelle <c>preise.einsatzuebernahme</c>: Lauf, der die Altwerte übernommen hat. Solange einer gilt, führt dieses Modul die Materialpreise.</summary>
[Protokolliert("Übernahme Materialpreise")]
internal sealed class EinsatzuebernahmeEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="IEinsatzpreisVorlaeufer.Name"/> zum Zeitpunkt der Übernahme.</summary>
    [AuchBeimAnlegen]
    public string Quelle { get; set; } = "";

    [AuchBeimAnlegen]
    public int Anzahl { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset? ZurueckgenommenAm { get; set; }

    public int Version { get; set; }
}
