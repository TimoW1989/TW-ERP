using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TwErp.Kernel.Mengen;

namespace TwErp.Auftrag.Domain;

/// <summary>Preis einer Position aus Sicht der Freigabe.</summary>
/// <param name="Gefunden">Preis aus Angebot oder Preisliste zur selben Preiseinheit; null = es gab keinen.</param>
public sealed record Preisfall(int Position, decimal Preis, int Preiseinheit, decimal Wert, decimal? Gefunden)
{
    /// <summary>Für den Nachlass in Geld; null = aus dem Positionswert zurückgerechnet.</summary>
    public decimal? Menge { get; init; }

    /// <summary>Preis vor dem Nachlass im Angebot, wenn <see cref="Gefunden"/> der Angebotspreis ist.</summary>
    public decimal? VorNachlass { get; init; }

    /// <summary><see cref="Gefunden"/> stammt aus einer Vereinbarung, die eine Person dieses Auftrags selbst angelegt hat.</summary>
    public Eigenvereinbarung? Eigene { get; init; }
}

/// <param name="Standard">Standardpreis zur selben Preiseinheit; null = es gibt keinen.</param>
public sealed record Eigenvereinbarung(string Nummer, decimal? Standard);

/// <summary>Einmalkosten des Angebots, die im Auftrag nicht mehr stehen: ein Nachlass in voller Höhe.</summary>
public sealed record Entfalleneskosten(int Position, string Bezeichnung, decimal Wert);

/// <summary>Bis hierhin entscheidet der Vertrieb allein; einstellbar in OVA1.</summary>
/// <param name="Prozent">So weit darf ein Preis unter dem gefundenen liegen.</param>
/// <param name="FreiEuro">Wert eines Preises von Hand, zu dem es keinen gefundenen gibt, und ebenso die Summe aller freien Preise und Nachlässe im Auftrag. In anderer Währung gilt der Betrag nicht; dann entscheidet immer eine zweite Person.</param>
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

    /// <summary>
    /// Womit sich der Preis vergleicht. Eine selbst angelegte Vereinbarung weiter unter dem Standardpreis, als die Grenze erlaubt, ist kein gefundener Preis: Sonst gäbe sich jeder seinen Nachlass selbst frei.
    /// Ohne Standardpreis gibt es dann keinen Vergleich.
    /// </summary>
    public static decimal? Vergleichspreis(Preisfall p, Freigabegrenzen grenzen)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(grenzen);
        return p is { Eigene: { } eigene, Gefunden: { } gefunden } && !(Abweichung(eigene.Standard, gefunden) <= grenzen.Prozent) ? eigene.Standard : p.Gefunden;
    }

    /// <summary>Gründe in Klartext; leer = keine Freigabe nötig. Keiner nennt oder berührt die Preisgrenze der Kalkulation: Das Modul kennt sie nicht.</summary>
    /// <param name="waehrung">Währung des Auftrags; umgerechnet wird nicht.</param>
    /// <param name="zahlungGeaendert">Die Zahlungsbedingung ist eine andere als im Angebot oder Kundenstamm.</param>
    /// <param name="lieferungGeaendert">Ebenso die Lieferbedingung.</param>
    public static IReadOnlyList<string> Gruende(IEnumerable<Preisfall> preise, Freigabegrenzen grenzen, bool zahlungGeaendert, string waehrung = Euro, bool lieferungGeaendert = false, IReadOnlyList<Entfalleneskosten>? entfallen = null)
    {
        ArgumentNullException.ThrowIfNull(preise);
        ArgumentNullException.ThrowIfNull(grenzen);
        List<string> l = [];
        var (summe, teile) = (0m, 0);
        void Zaehlt(decimal wert) => (summe, teile) = (summe + wert, teile + 1);
        foreach (var p in preise)
        {
            var eigene = Vergleichspreis(p, grenzen) != p.Gefunden ? p.Eigene : null;
            var woher = eigene is null ? "" : $" (Preisvereinbarung {eigene.Nummer} selbst angelegt)";
            var vergleich = eigene is null ? p.Gefunden : eigene.Standard;
            if (Abweichung(vergleich, p.Preis) is { } prozent)
            {
                if (prozent > 0)
                {
                    // Positionswert zum Vergleichspreis minus Positionswert.
                    Zaehlt(p.Menge is { } menge ? Geldrundung.Positionswert(vergleich!.Value, menge, p.Preiseinheit) - p.Wert
                        : p.Preis > 0 ? Math.Round(p.Wert * vergleich!.Value / p.Preis, 2, MidpointRounding.AwayFromZero) - p.Wert : 0m);
                }
                if (prozent > grenzen.Prozent)
                {
                    l.Add($"Position {p.Position}: {Prozent(prozent)} unter dem {(eigene is null ? "gefundenen Preis" : "Standardpreis")}{woher}");
                }
                else if (prozent > 0 && Abweichung(p.VorNachlass, p.Preis) is { } gesamt && gesamt > grenzen.Prozent)
                {
                    l.Add($"Position {p.Position}: mit dem Nachlass im Angebot zusammen {Prozent(gesamt)} unter dem ursprünglichen Preis");
                }
                continue;
            }
            Zaehlt(p.Wert);
            if (waehrung != Euro)
            {
                l.Add($"Position {p.Position}: Preis von Hand in {waehrung} ohne Vergleich{woher}");
            }
            else if (p.Wert > grenzen.FreiEuro)
            {
                l.Add($"Position {p.Position}: Preis{(eigene is null ? " von Hand" : "")} ohne Vergleich über {Auftragsregeln.Zahl(grenzen.FreiEuro)}\u00a0€{woher}");
            }
        }
        foreach (var e in entfallen ?? [])
        {
            Zaehlt(e.Wert);
            l.Add($"Einmalkosten „{e.Bezeichnung}“ aus dem Angebot entfernt ({Auftragsregeln.Betrag(e.Wert)}\u00a0{(waehrung == Euro ? "€" : waehrung)})");
        }
        // Mit einem einzigen Teil sagt die Summe nur etwas Neues, wenn es seinen eigenen Grund noch nicht gibt.
        if (waehrung == Euro ? summe > grenzen.FreiEuro && (teile > 1 || l.Count == 0) : summe > 0 && l.Count == 0)
        {
            l.Add(waehrung == Euro ? $"Nachlässe und freie Preise zusammen {Auftragsregeln.Betrag(summe)}\u00a0€, mehr als {Auftragsregeln.Zahl(grenzen.FreiEuro)}\u00a0€"
                : $"Nachlässe zusammen {Auftragsregeln.Betrag(summe)}\u00a0{waehrung}: ohne Umrechnung nicht mit der Grenze in Euro vergleichbar");
        }
        if (zahlungGeaendert)
        {
            l.Add("Andere Zahlungsbedingung als vereinbart");
        }
        if (lieferungGeaendert)
        {
            l.Add("Andere Lieferbedingung als vereinbart");
        }
        return l;
    }

    private static string Prozent(decimal wert) => $"{Math.Round(wert, 2, MidpointRounding.AwayFromZero).ToString("0.##", Auftragsregeln.De)}\u00a0%";

    /// <summary>
    /// Prüfsumme dessen, was freigegeben ist: jedes Teil mit allem, was es und seinen Preis bestimmt, dazu Bedingungen und Währung. Ändert sich etwas davon, gilt die Freigabe nicht mehr; ein anderer Artikel zum selben Preis ist
    /// ein anderes Geschäft. Termine gehören nicht dazu, sonst nähme jede Zusage der Arbeitsvorbereitung die Freigabe zurück.
    /// </summary>
    public static string Stand(IEnumerable<object?> angaben)
    {
        ArgumentNullException.ThrowIfNull(angaben);
        // Als JSON, damit sich zwei Felder nicht an der Trennstelle vertauschen lassen; Zahlen ohne Nachkommanullen, damit der geladene Stand dem gerechneten gleicht.
        var text = JsonSerializer.Serialize(angaben.Select(a => a switch
        {
            null => null,
            decimal d => d.ToString("0.############", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => a.ToString(),
        }));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
