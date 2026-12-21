using System.Text.Json;
using System.Text.Json.Serialization;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Data;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Zeile der Schnittwerttabelle des Mandanten (Tabelle <c>kalkulation.schnittwert</c>).</summary>
[Protokolliert("Schnittwert", Schluessel = nameof(Protokollschluessel))]
internal sealed class SchnittwertEintrag : IMandantEigen
{
    /// <summary>Werkstoffgruppe/Bearbeitung/Schneidstoff für das Änderungsprotokoll.</summary>
    public string Protokollschluessel => $"{Werkstoffgruppe}/{Bearbeitung}/{Schneidstoff}";

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Kennung aus <see cref="Schnittwerte.Werkstoffgruppen"/>, z. B. P2, N1, KW.</summary>
    public string Werkstoffgruppe { get; set; } = "";

    /// <summary>Schlüssel aus <see cref="Schnittwerte.Bearbeitungen"/>, z. B. "schruppen".</summary>
    public string Bearbeitung { get; set; } = "";

    /// <summary>HM oder HSS.</summary>
    public string Schneidstoff { get; set; } = "";

    public decimal VcMMin { get; set; }

    public decimal? FMmU { get; set; }

    public decimal? ApMm { get; set; }

    public decimal? FzMm { get; set; }

    public int? Zaehne { get; set; }

    public decimal? AeProzent { get; set; }

    /// <summary>"Richtwert" (allgemeiner Startwert) oder "Firma" (vom Anwender gepflegt).</summary>
    public string Herkunft { get; set; } = Schnittwerte.HerkunftRichtwert;

    public string? Hinweis { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public Schnittwert ZuDomain() => new(Werkstoffgruppe, Bearbeitung, Schneidstoff, VcMMin, FMmU, ApMm, FzMm, Zaehne, AeProzent, Herkunft, Hinweis);

    public static SchnittwertEintrag Aus(Schnittwert s, string mandant, DateTimeOffset jetzt) => new()
    {
        Id = Guid.CreateVersion7(),
        MandantNummer = mandant,
        Werkstoffgruppe = s.Werkstoffgruppe,
        Bearbeitung = s.Bearbeitung,
        Schneidstoff = s.Schneidstoff,
        VcMMin = s.VcMMin,
        FMmU = s.FMmU,
        ApMm = s.ApMm,
        FzMm = s.FzMm,
        Zaehne = s.Zaehne,
        AeProzent = s.AeProzent,
        Herkunft = s.Herkunft,
        Hinweis = s.Hinweis,
        GeaendertAm = jetzt,
        Version = 1,
    };
}

/// <summary>Gespeicherte Elementgruppe der Bausteinbibliothek (Tabelle <c>kalkulation.bausteinvorlage</c>).</summary>
[Protokolliert("Baustein", Schluessel = nameof(Name))]
internal sealed class BausteinvorlageEintrag : IMandantEigen
{
    public const int NameMaxLaenge = 100;

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>z. B. "M8 Gewindebohrung 15 tief"; eindeutig je Mandant.</summary>
    public string Name { get; set; } = "";

    /// <summary>Elemente (<see cref="Elementeingabe"/>) als jsonb.</summary>
    [OhneWert]
    public string Elemente { get; set; } = "[]";

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }
}

/// <summary>JSON der Detailkalkulation in der Datenbank (camelCase wie die API).</summary>
internal static class DetailJson
{
    public static readonly JsonSerializerOptions Optionen = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string? Schreiben(Detailauftrag? detail) => detail is null ? null : JsonSerializer.Serialize(detail, Optionen);

    public static Detailauftrag? Lesen(string? json) => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<Detailauftrag>(json, Optionen);

    public static string SchreibeElemente(IReadOnlyList<Elementeingabe> elemente) => JsonSerializer.Serialize(elemente, Optionen);

    public static IReadOnlyList<Elementeingabe> LeseElemente(string json) => JsonSerializer.Deserialize<List<Elementeingabe>>(json, Optionen) ?? [];
}
