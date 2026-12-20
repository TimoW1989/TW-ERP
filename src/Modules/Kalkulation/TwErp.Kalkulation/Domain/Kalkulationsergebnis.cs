namespace TwErp.Kalkulation.Domain;

public enum ZeilenArt
{
    Position,
    Zwischensumme,
    Ergebnis,
}

/// <summary>Eine Zeile des Kalkulationsschemas, genau wie sie angezeigt wird.</summary>
/// <param name="Zeile">Zeilennummer im Schema ("10" bis "140").</param>
/// <param name="Bezeichnung">z. B. "Herstellkosten".</param>
/// <param name="Betrag">Betrag je Stück, auf Cent gerundet.</param>
/// <param name="Basis">Zuschlagsbasis, falls die Zeile ein Zuschlag ist.</param>
/// <param name="SatzProzent">Zuschlagssatz in Prozent, falls die Zeile ein Zuschlag ist.</param>
/// <param name="Rechenweg">Herleitung in einer Zeile, z. B. "45,00 € je Los / 50 Stk".</param>
public sealed record Schemazeile(
    string Zeile,
    string Bezeichnung,
    decimal Betrag,
    ZeilenArt Art,
    decimal? Basis = null,
    decimal? SatzProzent = null,
    string? Rechenweg = null);

/// <summary>Kosten eines Arbeitsgangs je Stück, ungerundet und gerundet.</summary>
public sealed record Arbeitsgangkosten(
    string Nummer,
    string Bezeichnung,
    decimal ZeitJeStueckMin,
    decimal KostenJeStueck,
    decimal KostenJeStueckExakt);

/// <summary>Ergebnis einer Zuschlagskalkulation für eine Losgröße.</summary>
public sealed record Kalkulationsergebnis(
    string Bezeichnung,
    int Losgroesse,
    IReadOnlyList<Schemazeile> Schema,
    IReadOnlyList<Arbeitsgangkosten> Arbeitsgaenge,
    decimal Materialkosten,
    decimal Fertigungskosten,
    decimal Herstellkosten,
    decimal Selbstkosten,
    decimal VerkaufspreisJeStueck)
{
    public decimal VerkaufspreisJeLos => VerkaufspreisJeStueck * Losgroesse;
}

/// <summary>Eine Stufe der Staffelpreise.</summary>
public sealed record Staffelstufe(int Losgroesse, decimal Herstellkosten, decimal VerkaufspreisJeStueck, decimal VerkaufspreisJeLos);
