using System.Text.Json.Serialization;

namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Ergebnis einer Kalkulation, wie es zu einem Zeitpunkt gerechnet wurde („Stand von damals“, B7, Konzept 5). Regelwerk 1:
/// Altbestand (Migration M4) mit Schemazeilen je Stück. Regelwerk 2: der Server schreibt beim Sichern das vollständige
/// <see cref="Ergebnis"/> mit Schema (Kennung, Version), Zeitpunkt und Benutzer; Anzeige und Liste lesen nur diesen Stand.
/// </summary>
/// <param name="Regelwerk">Rechenregeln, mit denen gerechnet wurde.</param>
/// <param name="Zeitpunkt">Wann gerechnet wurde.</param>
/// <param name="Schema">Regelwerk 1: Schemazeilen je Stück (jede Zeile auf Cent gerundet); Regelwerk 2: leer (Zeilen im Ergebnis).</param>
/// <param name="HerstellkostenJeStueck">Herstellkosten je Stück (sensibel).</param>
/// <param name="VerkaufspreisJeStueck">Verkaufspreis je Stück.</param>
/// <param name="PreisJePreiseinheit">Belegwert je Preiseinheit.</param>
/// <param name="Positionswert">Wert der Losgröße.</param>
/// <param name="Ergebnis">Regelwerk 2: vollständiges Ergebnis der Hauptmenge (Feldfilter wirkt in jeder Tiefe).</param>
/// <param name="SchemaBezug">Regelwerk 2: verwendetes Schema (Kennung, Version).</param>
/// <param name="SchemaBezeichnung">Regelwerk 2: Bezeichnung des Schemas zum Zeitpunkt.</param>
/// <param name="Benutzer">Regelwerk 2: wer gesichert hat.</param>
/// <param name="Staffel">Preise aller Staffelmengen; null in Schnappschüssen aus der Zeit vor den gespeicherten Staffeln.</param>
public sealed record Schnappschuss(
    int Regelwerk,
    DateTimeOffset Zeitpunkt,
    int Losgroesse,
    int Preiseinheit,
    IReadOnlyList<Schemazeile> Schema,
    decimal HerstellkostenJeStueck,
    decimal VerkaufspreisJeStueck,
    decimal PreisJePreiseinheit,
    decimal Positionswert,
    Kalkulationsergebnis? Ergebnis = null,
    Schemabezug? SchemaBezug = null,
    string? SchemaBezeichnung = null,
    string? Benutzer = null,
    IReadOnlyList<Staffelstufe>? Staffel = null)
{
    /// <summary>Schnappschuss Regelwerk 2 aus einem Ergebnis des Rechenkerns.</summary>
    public static Schnappschuss Aus(Kalkulationsergebnis ergebnis, Schemabezug schema, DateTimeOffset zeitpunkt, string? benutzer, IReadOnlyList<Staffelstufe>? staffel = null)
    {
        ArgumentNullException.ThrowIfNull(ergebnis);
        ArgumentNullException.ThrowIfNull(schema);
        return new(ergebnis.Regelwerk, zeitpunkt, ergebnis.Losgroesse, ergebnis.Preiseinheit, [], ergebnis.HerstellkostenJeStueck,
            ergebnis.VerkaufspreisExakt / ergebnis.Losgroesse, ergebnis.PreisJePreiseinheit, ergebnis.Positionswert, ergebnis, schema,
            ergebnis.SchemaBezeichnung, benutzer, staffel);
    }
}

/// <summary>Status einer Schemaversion (Konzept 4.2): nur ein Entwurf ist änderbar; Aktivieren löst die bisher aktive Version ab.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Schemastatus>))]
public enum Schemastatus
{
    Entwurf,
    Aktiv,
    Abgeloest,
}
