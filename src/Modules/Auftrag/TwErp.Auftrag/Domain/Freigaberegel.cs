using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TwErp.Auftrag.Domain;

/// <summary>Preis einer Position aus Sicht der Freigabe.</summary>
/// <param name="Gefunden">Preis aus Angebot oder Preisliste zur selben Preiseinheit; null = es gab keinen.</param>
public sealed record Preisfall(int Position, decimal Preis, int Preiseinheit, decimal Wert, decimal? Gefunden);

/// <summary>
/// Wann eine zweite Person freigeben muss (entschieden: dieselben Grenzen wie im Angebot). Der Vertrieb übernimmt einen Preis bis 5 % unter dem gefundenen selbst.
/// </summary>
public static class Freigaberegel
{
    public const decimal GrenzeProzent = 5m;

    private const string Euro = "EUR";

    /// <summary>Preis von Hand, zu dem es keinen gefundenen gibt: ab mehr als diesem Positionswert. In anderer Währung gilt der Betrag nicht; dann immer.</summary>
    public const decimal GrenzeFreiEuro = 500m;

    /// <summary>Abweichung nach unten in % des gefundenen Preises, ungerundet; negativ, wenn der Preis darüber liegt.</summary>
    public static decimal? Abweichung(decimal? gefunden, decimal preis) => gefunden is { } g and > 0 ? (g - preis) / g * 100m : null;

    /// <summary>Gründe in Klartext; leer = keine Freigabe nötig.</summary>
    /// <param name="waehrung">Währung des Auftrags; umgerechnet wird nicht.</param>
    /// <param name="bedingungGeaendert">Die Zahlungsbedingung ist eine andere als im Angebot oder Kundenstamm.</param>
    public static IReadOnlyList<string> Gruende(IEnumerable<Preisfall> preise, bool bedingungGeaendert, string waehrung = Euro)
    {
        ArgumentNullException.ThrowIfNull(preise);
        List<string> l = [];
        foreach (var p in preise)
        {
            if (Abweichung(p.Gefunden, p.Preis) is { } prozent)
            {
                if (prozent > GrenzeProzent)
                {
                    l.Add($"Position {p.Position}: {Math.Round(prozent, 2, MidpointRounding.AwayFromZero).ToString("0.##", Auftragsregeln.De)}\u00a0% unter dem gefundenen Preis");
                }
            }
            else if (waehrung != Euro)
            {
                l.Add($"Position {p.Position}: Preis von Hand in {waehrung} ohne Vergleich");
            }
            else if (p.Wert > GrenzeFreiEuro)
            {
                l.Add($"Position {p.Position}: Preis von Hand ohne Vergleich über {Auftragsregeln.Zahl(GrenzeFreiEuro)}\u00a0€");
            }
        }
        if (bedingungGeaendert)
        {
            l.Add("Andere Zahlungsbedingung als vereinbart");
        }
        return l;
    }

    /// <summary>Was freigegeben ist. Ändert sich ein Preis, eine Menge oder die Zahlungsbedingung, gilt die Freigabe nicht mehr.</summary>
    public static string Stand(IEnumerable<Preisfall> preise, string? zahlungsbedingung)
    {
        ArgumentNullException.ThrowIfNull(preise);
        var text = string.Join('\n', preise.OrderBy(p => p.Position).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Position}|{p.Preis:0.00}|{p.Preiseinheit}|{p.Wert:0.00}"))) + "\n" + zahlungsbedingung;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
