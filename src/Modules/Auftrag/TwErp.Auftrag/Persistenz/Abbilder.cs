using System.Text.Json;
using System.Text.Json.Serialization;
using TwErp.Material.Contracts;
using TwErp.Preise.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Gespeicherte Abbilder in <c>jsonb</c>.</summary>
internal static class Auftragsjson
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static string Schreibe<T>(T wert) => JsonSerializer.Serialize(wert, Format);

    public static T? Lies<T>(string? json) where T : class => json is null ? null : JsonSerializer.Deserialize<T>(json, Format);
}

/// <summary>Zuschnitt nach Maß; bei einer ganzen Platte nur die Dickentoleranz. Die Werte heißen wie in der Preisanfrage.</summary>
internal sealed record Zuschnittdaten(string? Werkstoff = null, string? Sorte = null, string? Farbe = null, string? Rezyklat = null, string? Oberflaeche = null, decimal? LaengeMm = null, decimal? BreiteMm = null,
    decimal? StaerkeMm = null, decimal? AusgangsdickeMm = null, decimal? DickentoleranzMm = null, decimal? DickentoleranzMinusMm = null, decimal? MasstoleranzMm = null, string? Kante = null)
{
    public Dickentoleranz? Toleranz() => Dickentoleranz.Aus(DickentoleranzMm, DickentoleranzMinusMm);

    public Zuschnittanfrage Anfrage() => new(LaengeMm ?? 0m, BreiteMm ?? 0m, StaerkeMm, AusgangsdickeMm, 1, Werkstoff, Sorte, Farbe, Oberflaeche, DickentoleranzMm, Kante, DickentoleranzMinusMm, Rezyklat);
}

/// <summary>Woher der Preis kommt, als Stand von damals (B7). Bleibt stehen, bis sich die Frage ändert.</summary>
/// <param name="Frage">Alles, wonach sich der Preis richtet; ändert es sich, wird neu gefragt.</param>
/// <param name="Herkunft">Klartext; nur intern.</param>
/// <param name="Ware">Gewicht, Material und Zuschnitte für die Belegregeln.</param>
/// <param name="Hinweise">Nennen Preise; nur mit dem Recht, sie zu sehen.</param>
/// <param name="Sperre">So lässt sich die Ware nicht liefern, z. B. ein Zuschnitt größer als die Platte.</param>
/// <param name="Rezyklat">Warnung zur Rezyklatvorgabe des Kunden.</param>
/// <param name="Angebot">Angebot, dessen Preis gilt oder das dazu passt, „2000123/2“.</param>
/// <param name="OhneArtikel">Aus dem Angebot ohne Artikel übernommen; er lässt sich hier zuordnen.</param>
/// <param name="Mengenhinweis">Eine größere Menge kostet insgesamt weniger. Nur intern, nie im Beleg; mit einem Preis von Hand gilt er nicht.</param>
/// <param name="VorNachlass">Preis des Angebots vor seinem Nachlass, zur Preiseinheit der Position.</param>
/// <param name="Vereinbarung">Gesetzt, wenn der Preis aus einer Preisvereinbarung stammt.</param>
/// <param name="AbgelaufenAm">Das Angebot galt nur bis zu diesem Tag vor dem Erfassen; es zählt nur wegen des früheren Eingangs.</param>
/// <param name="FundGenau">Gefundener Preis ungerundet, wenn er in der Preiseinheit der Bestätigung keinen vollen Cent ergibt; nur für die Freigabe.</param>
/// <param name="Artikelwerkstoff">„Artikel|Werkstoffnummer“ beim Erfassen; ändert jemand den Stamm, fällt es vor der Bestätigung auf.</param>
/// <param name="Ueberzug">Nur beim Abruf: was davon über die im Rahmen vereinbarte Menge hinausgeht.</param>
/// <param name="AngebotOffen">Es wartet noch auf eine Antwort; die Bestellung gehört dann dorthin.</param>
internal sealed record Preisstand(string Frage, DateOnly Stichtag, string? Herkunft, string? KeinPreis, Belegposition? Ware, IReadOnlyList<string> Hinweise, string? Sperre = null, string? Rezyklat = null, string? Angebot = null,
    bool AngebotOffen = false, bool OhneArtikel = false, string? Mengenhinweis = null, decimal? VorNachlass = null,
    Vereinbarungsstand? Vereinbarung = null, DateOnly? AbgelaufenAm = null, string? Artikelwerkstoff = null, decimal? FundGenau = null, Rahmenueberzug? Ueberzug = null)
{
    public string AlsJson() => Auftragsjson.Schreibe(this);

    public static Preisstand? Aus(string? json) => Auftragsjson.Lies<Preisstand>(json);
}

/// <summary>Über diesen Teil eines Abrufs hat mit dem Rahmen niemand entschieden. Für die Freigabe zählt er wie ein eigener Preis und vergleicht sich mit dem, was der Rahmen gefunden hatte.</summary>
/// <param name="Gefunden">Zur Preiseinheit des Abrufs, ungerundet; null = der Preis im Rahmen ist ohne Vergleich vereinbart.</param>
internal sealed record Rahmenueberzug(decimal Menge, decimal? Gefunden, decimal? VorNachlass = null, Vereinbarungsstand? Vereinbarung = null);

/// <param name="Von">Wer sie angelegt hat.</param>
/// <param name="Standard">Standardpreis zur Preiseinheit der Position; null = keiner.</param>
/// <param name="AusAngebot">Mit dem Preis eines angenommenen Angebots angelegt.</param>
/// <param name="Geprueft">Am Standardpreis gemessen oder von einer zweiten Person freigegeben: Darüber entscheidet am Auftrag niemand noch einmal. Aufträge von früher kennen das Feld nicht und bleiben, wie sie waren.</param>
internal sealed record Vereinbarungsstand(string Nummer, string Von, decimal? Standard, bool AusAngebot = false, bool Geprueft = false);

/// <summary>Angaben im Beleg, wie sie bestätigt wurden. Lieferschein und Rechnung übernehmen sie, statt den Artikel noch einmal zu fragen.</summary>
internal sealed record GespeicherteAngaben(IReadOnlyList<string> Zeilen, IReadOnlyList<Artikelangabe> Angaben, string? Katalogstand, string? Titel)
{
    public string AlsJson() => Auftragsjson.Schreibe(this);

    public static GespeicherteAngaben? Aus(string? json) => Auftragsjson.Lies<GespeicherteAngaben>(json);
}

/// <summary>Neue Werte eines Änderungsantrags: jede betroffene Position so, wie sie nach der Bestätigung aussieht. So wird bestätigt, was alle gesehen haben, auch wenn sich inzwischen eine Preisliste ändert.</summary>
/// <param name="Zuschlaege">Zuschläge des geänderten Auftrags (<see cref="AuftragEintrag.Zuschlaege"/>).</param>
/// <param name="LaufzeitBis">Neues Ende eines Rahmens; null = bleibt.</param>
/// <param name="Ueberzogen">Nur beim Abruf: Um so viel ist der Rahmen danach überzogen. Ruft jemand vor der Bestätigung noch etwas ab, gilt die Entscheidung darüber nicht mehr.</param>
internal sealed record Antragswerte(IReadOnlyList<Antragsposition> Positionen, string? Zuschlaege, IReadOnlyList<string> Hinweise, DateOnly? LaufzeitBis = null, decimal Ueberzogen = 0m)
{
    public string AlsJson() => Auftragsjson.Schreibe(this);

    public static Antragswerte Aus(string json) => Auftragsjson.Lies<Antragswerte>(json) ?? new([], null, []);
}

/// <param name="Einteilungen">Alle der Position; was fehlt, entfällt.</param>
internal sealed record Antragsposition(PositionEintrag Position, IReadOnlyList<EinteilungEintrag> Einteilungen, bool Neu = false, bool? PreisBleibt = null, bool Preisfrage = false, Domain.Stornogrund? Storno = null);
