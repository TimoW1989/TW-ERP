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

/// <summary>Zeile einer Richtwerttabelle des Mandanten (Tabelle <c>kalkulation.richtwert</c>); Definition und Grenzen liefert die Technologie.</summary>
[Protokolliert("Richtwert", Schluessel = nameof(Protokollschluessel))]
internal sealed class RichtwertEintrag : IMandantEigen
{
    public const int SchluesselMaxLaenge = 40;

    /// <summary>Technologie/Tabelle/Schlüssel für das Änderungsprotokoll.</summary>
    public string Protokollschluessel => string.Join('/', [Technologie, Tabelle, .. Schluesselwerte]);

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary>Kennung der Technologie, z. B. „plattenpressen“.</summary>
    public string Technologie { get; set; } = "";

    /// <summary>Kennung der Tabelle innerhalb der Technologie.</summary>
    public string Tabelle { get; set; } = "";

    /// <summary>Schlüsselwerte in der Reihenfolge der Definition; nicht benutzte sind leer.</summary>
    public string Schluessel1 { get; set; } = "";

    public string Schluessel2 { get; set; } = "";

    public string Schluessel3 { get; set; } = "";

    public string Schluessel4 { get; set; } = "";

    /// <summary>Werte nach Spaltenname als jsonb.</summary>
    public string Werte { get; set; } = "{}";

    /// <summary>„Richtwert“ (mitgelieferter Startwert) oder „Firma“ (vom Anwender gepflegt).</summary>
    public string Herkunft { get; set; } = Schnittwerte.HerkunftRichtwert;

    public string? Hinweis { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    private IEnumerable<string> Schluesselwerte => new[] { Schluessel1, Schluessel2, Schluessel3, Schluessel4 }.TakeWhile(s => s.Length > 0);

    public void SetzeWerte(IReadOnlyDictionary<string, decimal> werte) => Werte = JsonSerializer.Serialize(werte, DetailJson.Optionen);

    public Richtwertzeile ZuDomain() =>
        new(Technologie, Tabelle, [.. Schluesselwerte], JsonSerializer.Deserialize<Dictionary<string, decimal>>(Werte, DetailJson.Optionen) ?? [], Herkunft, Hinweis);

    public static RichtwertEintrag Aus(Richtwertzeile z, string mandant, DateTimeOffset jetzt)
    {
        string S(int i) => i < z.Schluessel.Count ? z.Schluessel[i] : "";
        var r = new RichtwertEintrag
        {
            Id = Guid.CreateVersion7(),
            MandantNummer = mandant,
            Technologie = z.Technologie,
            Tabelle = z.Tabelle,
            Schluessel1 = S(0),
            Schluessel2 = S(1),
            Schluessel3 = S(2),
            Schluessel4 = S(3),
            Herkunft = z.Herkunft,
            Hinweis = z.Hinweis,
            GeaendertAm = jetzt,
            Version = 1,
        };
        r.SetzeWerte(z.Werte);
        return r;
    }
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
