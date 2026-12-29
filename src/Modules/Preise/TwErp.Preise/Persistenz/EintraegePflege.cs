using System.Text.Json;
using TwErp.Kernel.Data;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Tabelle <c>preise.vereinbarung</c>: Preis zu Kunde, Artikel und Index. Sobald er gilt, ist er fest, und ändern lässt sich nur das Ende; bis zur Freigabe lässt er sich ändern.</summary>
[Protokolliert("Preisvereinbarung", Schluessel = nameof(Nummer))]
internal sealed class VereinbarungEintrag : IMandantEigen, IVersioniert
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [NichtProtokolliert]
    public string Nummer { get; set; } = "";

    [AuchBeimAnlegen]
    public string Kunde { get; set; } = "";

    /// <summary>Kurzname beim Anlegen, für Liste und Suche.</summary>
    [NichtProtokolliert]
    public string Kundenname { get; set; } = "";

    [AuchBeimAnlegen]
    public string Artikel { get; set; } = "";

    [AuchBeimAnlegen]
    public string? ArtikelIndex { get; set; }

    public string Waehrung { get; set; } = "";

    public string Basis { get; set; } = "";

    public decimal Preismenge { get; set; } = 1m;

    /// <summary>jsonb: Liste von <see cref="Staffelstufe"/>, aufsteigend.</summary>
    [AuchBeimAnlegen, Feldberechtigung(PreiseRechte.ListeSehen)]
    public string Staffel { get; set; } = "[]";

    [AuchBeimAnlegen]
    public DateOnly GueltigAb { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigBis { get; set; }

    /// <summary>„Angebot 2000001/2 Pos. 10“.</summary>
    [AuchBeimAnlegen]
    public string Beleg { get; set; } = "";

    /// <summary>Belegart, Nummer, Version und Position: dieselbe Position gibt es unter den nicht zurückgezogenen nur einmal. null ohne Position.</summary>
    [NichtProtokolliert]
    public string? Belegschluessel { get; set; }

    [NichtProtokolliert]
    public string? Objektmodul { get; set; }

    [NichtProtokolliert]
    public string? Objektart { get; set; }

    [NichtProtokolliert]
    public string? Objektschluessel { get; set; }

    public decimal? MaterialgewichtKg { get; set; }

    [Feldberechtigung(PreiseRechte.ListeSehen)]
    public decimal? Materialbasispreis { get; set; }

    public string? Bemerkung { get; set; }

    public bool Zurueckgezogen { get; set; }

    public string? Endegrund { get; set; }

    public Vereinbarungsfreigabe Freigabe { get; set; }

    /// <summary>Wer sie freigegeben oder zurückgegeben hat; bei <see cref="Vereinbarungsfreigabe.ImBeleg"/> der Freigeber des Belegs.</summary>
    public string? FreigabeVon { get; set; }

    [NichtProtokolliert]
    public DateTimeOffset? FreigabeAm { get; set; }

    public string? Rueckgabegrund { get; set; }

    /// <summary>Anmeldenamen aller, die sie angelegt oder geändert haben; keiner von ihnen gibt sie frei.</summary>
    [NichtProtokolliert]
    public string[] Bearbeiter { get; set; } = [];

    /// <summary>jsonb: Liste von <see cref="Preisvergleich"/>, wie er beim Anlegen, Ändern oder Freigeben war; null im Bestand.</summary>
    [NichtProtokolliert]
    public string? Vergleich { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    /// <summary>Suchspalte, von der Datenbank berechnet.</summary>
    [NichtProtokolliert]
    public string Suche { get; private set; } = "";

    public DateTimeOffset ErstelltAm { get; set; }

    public DateTimeOffset GeaendertAm { get; set; }

    public int Version { get; set; }

    public IReadOnlyList<Staffelstufe> Stufen => JsonSerializer.Deserialize<List<Staffelstufe>>(Staffel, Json) ?? [];

    public IReadOnlyList<Preisvergleich> Vergleichsstufen => Vergleich is null ? [] : JsonSerializer.Deserialize<List<Preisvergleich>>(Vergleich, Json) ?? [];

    public static string AlsJson(IReadOnlyList<Staffelstufe> staffel) => JsonSerializer.Serialize(staffel, Json);

    public static string AlsJson(IReadOnlyList<Preisvergleich> vergleich) => JsonSerializer.Serialize(vergleich, Json);

    /// <summary>Noch nicht oder nicht freigegeben: Die Preisfindung übergeht sie.</summary>
    public bool Offen => Freigabe is Vereinbarungsfreigabe.Wartet or Vereinbarungsfreigabe.Zurueckgegeben;

    public bool HatBearbeitet(string name) => Bearbeiter.Append(ErstelltVon).Contains(name, StringComparer.OrdinalIgnoreCase);

    public Preisblatt ZuDomain() => new(Nummer, 1, Kunde, Waehrung, GueltigAb, GueltigBis, [new(1, Artikel, ArtikelIndex, null, Basis, Preismenge, Stufen)]) { AusBeleg = Beleg, Wartet = Offen };
}

/// <summary>Tabelle <c>preise.sammellauf</c>: eine Sammeländerung (VK15) und wer sie ausgeführt hat.</summary>
[Protokolliert("Sammeländerung")]
internal sealed class SammellaufEintrag : IMandantEigen, IVersioniert
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    [AuchBeimAnlegen]
    public Aenderungsart Art { get; set; }

    [AuchBeimAnlegen, Feldberechtigung(PreiseRechte.ListeSehen)]
    public decimal Wert { get; set; }

    [AuchBeimAnlegen]
    public string? Einheit { get; set; }

    [AuchBeimAnlegen]
    public DateOnly GueltigAb { get; set; }

    [AuchBeimAnlegen]
    public DateOnly? GueltigBis { get; set; }

    /// <summary>Zahl der Entwürfe, die der Lauf angelegt hat.</summary>
    [AuchBeimAnlegen]
    public int Listen { get; set; }

    [NichtProtokolliert]
    public string ErstelltVon { get; set; } = "";

    public DateTimeOffset? ZurueckgenommenAm { get; set; }

    public DateTimeOffset ErstelltAm { get; set; }

    public int Version { get; set; }

    public Preisaenderung ZuDomain() => new(Art, Wert, Einheit);
}

/// <summary>Tabelle <c>preise.einlesezuordnung</c>: gemerkte Bedeutung der Spalten einer Datei mit genau diesen Überschriften.</summary>
internal sealed class EinlesezuordnungEintrag : IMandantEigen
{
    public Guid Id { get; set; }

    public string MandantNummer { get; set; } = "";

    /// <summary><see cref="Domain.Einlesen.Preisdatei.Kennung"/> der Kopfzeile.</summary>
    public string Kopf { get; set; } = "";

    /// <summary>Namen der Spalten in der Reihenfolge der Datei, durch Komma getrennt.</summary>
    public string Spalten { get; set; } = "";

    public DateTimeOffset GeaendertAm { get; set; }
}
