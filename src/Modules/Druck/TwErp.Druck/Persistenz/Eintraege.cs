using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using TwErp.Kernel.Data;

namespace TwErp.Druck.Persistenz;

/// <summary>Tabelle <c>druck.briefkopf</c>: höchstens ein Satz je Mandant. Texte leer = nicht gepflegt, nie geraten.</summary>
[Protokolliert("Briefkopf", Schluessel = nameof(Protokollschluessel))]
internal sealed class BriefkopfEintrag : IMandantEigen, IVersioniert
{
    public const string Schluesselwort = "Belege";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Protokollschluessel { get; } = Schluesselwort;

    public string Firma { get; set; } = "";

    public string? Absenderzeile { get; set; }

    public string? Kopfzeilen { get; set; }

    public string? Fuss1 { get; set; }

    public string? Fuss2 { get; set; }

    public string? Fuss3 { get; set; }

    public string? Fuss4 { get; set; }

    /// <summary>Englischer Seitenfuß; ohne jede Angabe gilt der deutsche.</summary>
    public string? FussEn1 { get; set; }

    public string? FussEn2 { get; set; }

    public string? FussEn3 { get; set; }

    public string? FussEn4 { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public IReadOnlyList<string?> Fuss => [Fuss1, Fuss2, Fuss3, Fuss4];

    public IReadOnlyList<string?> FussEn => [FussEn1, FussEn2, FussEn3, FussEn4];

    public Briefkopf Fuer(Belegsprache sprache, LogoEintrag? logo)
    {
        var spalten = sprache == Belegsprache.En && FussEn.Any(f => f is not null) ? FussEn : Fuss;
        return new(Firma, Absenderzeile, Kopfzeilen, [.. spalten.OfType<string>()], logo?.Logo());
    }
}

/// <summary>Tabelle <c>druck.logo</c>: höchstens eines je Mandant, nur in der geprüften Fassung (<see cref="Logoleser"/>).</summary>
[Protokolliert("Logo", Schluessel = nameof(Protokollschluessel))]
internal sealed class LogoEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    public string Protokollschluessel { get; } = BriefkopfEintrag.Schluesselwort;

    /// <summary>Name der hochgeladenen Datei, nur zum Wiedererkennen.</summary>
    [AuchBeimAnlegen]
    public string Dateiname { get; set; } = "";

    [NichtProtokolliert]
    public byte[] Inhalt { get; set; } = [];

    /// <summary>Sonst JPEG.</summary>
    public bool Png { get; set; }

    public int Breite { get; set; }

    public int Hoehe { get; set; }

    [AuchBeimAnlegen]
    public string Pruefsumme { get; set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Logo Logo() => new(Inhalt, Png, Breite, Hoehe);
}

/// <summary>Tabelle <c>druck.textbaustein</c>.</summary>
[Protokolliert("Textbaustein", Schluessel = nameof(Protokollschluessel))]
internal sealed class TextbausteinEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Eindeutig je Sprache; dieselbe Kennung in beiden Sprachen gehört zusammen.</summary>
    public string Kennung { get; set; } = "";

    public Belegart Belegart { get; set; }

    public Textplatz Platz { get; set; }

    public Belegsprache Sprache { get; set; }

    public string Bezeichnung { get; set; } = "";

    public string Text { get; set; } = "";

    /// <summary>Partnernummer; gesetzt = nur für diesen Kunden.</summary>
    public string? Partner { get; set; }

    /// <summary>Höchstens eine je Belegart, Platz, Sprache und Partner; Positionstexte haben keine.</summary>
    public bool Vorgabe { get; set; }

    public string Protokollschluessel => $"{Kennung}/{Sprache}";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}
