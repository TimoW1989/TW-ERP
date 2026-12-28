using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TwErp.Auftrag.Domain;

/// <summary>Preis einer Position aus Sicht der Freigabe.</summary>
/// <param name="Gefunden">Preis aus Angebot oder Preisliste zur selben Preiseinheit; null = es gab keinen.</param>
public sealed record Preisfall(int Position, decimal Preis, int Preiseinheit, decimal Wert, decimal? Gefunden);

/// <summary>Bis hierhin entscheidet der Vertrieb allein; einstellbar in OVA1.</summary>
/// <param name="Prozent">So weit darf ein Preis unter dem gefundenen liegen.</param>
/// <param name="FreiEuro">Positionswert eines Preises von Hand, zu dem es keinen gefundenen gibt. In anderer Währung gilt der Betrag nicht; dann entscheidet immer eine zweite Person.</param>
public sealed record Freigabegrenzen(decimal Prozent, decimal FreiEuro)
{
    public static Freigabegrenzen AbWerk { get; } = new(5m, 500m);
}

/// <summary>Wann eine zweite Person freigeben muss (entschieden: ab Werk dieselben Grenzen wie im Angebot).</summary>
public static class Freigaberegel
{
    private const string Euro = "EUR";

    /// <summary>Abweichung nach unten in % des gefundenen Preises, ungerundet; negativ, wenn der Preis darüber liegt.</summary>
    public static decimal? Abweichung(decimal? gefunden, decimal preis) => gefunden is { } g and > 0 ? (g - preis) / g * 100m : null;

    /// <summary>Gründe in Klartext; leer = keine Freigabe nötig.</summary>
    /// <param name="waehrung">Währung des Auftrags; umgerechnet wird nicht.</param>
    /// <param name="zahlungGeaendert">Die Zahlungsbedingung ist eine andere als im Angebot oder Kundenstamm.</param>
    /// <param name="lieferungUebernommen">Die Lieferbedingung der Bestellung ist statt der eigenen übernommen.</param>
    public static IReadOnlyList<string> Gruende(IEnumerable<Preisfall> preise, Freigabegrenzen grenzen, bool zahlungGeaendert, string waehrung = Euro, bool lieferungUebernommen = false)
    {
        ArgumentNullException.ThrowIfNull(preise);
        ArgumentNullException.ThrowIfNull(grenzen);
        List<string> l = [];
        foreach (var p in preise)
        {
            if (Abweichung(p.Gefunden, p.Preis) is { } prozent)
            {
                if (prozent > grenzen.Prozent)
                {
                    l.Add($"Position {p.Position}: {Math.Round(prozent, 2, MidpointRounding.AwayFromZero).ToString("0.##", Auftragsregeln.De)}\u00a0% unter dem gefundenen Preis");
                }
            }
            else if (waehrung != Euro)
            {
                l.Add($"Position {p.Position}: Preis von Hand in {waehrung} ohne Vergleich");
            }
            else if (p.Wert > grenzen.FreiEuro)
            {
                l.Add($"Position {p.Position}: Preis von Hand ohne Vergleich über {Auftragsregeln.Zahl(grenzen.FreiEuro)}\u00a0€");
            }
        }
        if (zahlungGeaendert)
        {
            l.Add("Andere Zahlungsbedingung als vereinbart");
        }
        if (lieferungUebernommen)
        {
            l.Add("Lieferbedingung der Bestellung statt der vereinbarten");
        }
        return l;
    }

    /// <summary>Was freigegeben ist. Ändert sich ein Preis, eine Menge oder eine Bedingung, gilt die Freigabe nicht mehr.</summary>
    /// <param name="lieferung">Übernommene Lieferbedingung der Bestellung; null = keine. Freigaben von früher kennen sie nicht und gelten weiter.</param>
    public static string Stand(IEnumerable<Preisfall> preise, string? zahlungsbedingung, string? lieferung = null)
    {
        ArgumentNullException.ThrowIfNull(preise);
        var text = string.Join('\n', preise.OrderBy(p => p.Position).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Position}|{p.Preis:0.00}|{p.Preiseinheit}|{p.Wert:0.00}"))) + "\n" + zahlungsbedingung + (lieferung is null ? "" : "\n" + lieferung);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
