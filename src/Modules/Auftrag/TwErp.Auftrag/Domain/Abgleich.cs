using System.Security.Cryptography;
using System.Text;

namespace TwErp.Auftrag.Domain;

/// <summary>Worin die Bestellung vom Auftrag abweichen kann (Konzept Auftrag, 4.1).</summary>
public enum Abweichungsmerkmal
{
    Preis,
    Menge,

    /// <summary>Andere Zeichnungsnummer als bestellt; entsteht auch, wenn ein Artikel mit anderer Zeichnung zugeordnet wird.</summary>
    Zeichnung,
    Index,
    Werkstoff,
    Oberflaeche,

    /// <summary>Rechnet das System aus Wunsch und Zusage; niemand trägt es ein.</summary>
    Termin,
    Zahlungsbedingung,
    Lieferbedingung,

    /// <summary>Freier Text der Bestellung, z. B. Einkaufsbedingungen oder Verpackung.</summary>
    Sonstiges,
}

public enum Abweichungsentscheidung
{
    Offen,

    /// <summary>Der Wert der Bestellung steht jetzt im Auftrag.</summary>
    Uebernommen,

    /// <summary>Steht als Abweichung in der Auftragsbestätigung.</summary>
    UnserWertBleibt,

    /// <summary>Beim Kunden nachgefragt; bis zur Antwort lässt sich nicht bestätigen.</summary>
    Rueckfrage,

    /// <summary>Nur bei <see cref="Abweichungsmerkmal.Sonstiges"/>: gelesen, ohne Folge für den Auftrag.</summary>
    ZurKenntnis,
}

/// <summary>Regeln zum Abgleich der Bestellung mit dem Auftrag.</summary>
public static class Abgleichregel
{
    public static bool AmKopf(Abweichungsmerkmal merkmal) => merkmal is Abweichungsmerkmal.Zahlungsbedingung or Abweichungsmerkmal.Lieferbedingung;

    /// <summary>Preis und Menge vergleichen sich als Zahl, alles andere als Text.</summary>
    public static bool AlsZahl(Abweichungsmerkmal merkmal) => merkmal is Abweichungsmerkmal.Preis or Abweichungsmerkmal.Menge;

    /// <summary>Nennt einen Preis oder kann einen nennen: nur mit dem Recht, Preise zu sehen.</summary>
    public static bool Vertraulich(Abweichungsmerkmal merkmal) => merkmal is Abweichungsmerkmal.Preis or Abweichungsmerkmal.Zahlungsbedingung or Abweichungsmerkmal.Sonstiges;

    /// <summary>Eine andere Zeichnung oder ein anderes Material ist ein anderes Teil; das lässt sich nie übernehmen, sondern muss kalkuliert werden.</summary>
    public static bool AnderesTeil(Abweichungsmerkmal merkmal) => merkmal is Abweichungsmerkmal.Zeichnung or Abweichungsmerkmal.Werkstoff or Abweichungsmerkmal.Oberflaeche;

    public static bool Erlaubt(Abweichungsmerkmal merkmal, Abweichungsentscheidung entscheidung) => merkmal switch
    {
        Abweichungsmerkmal.Termin => false,
        Abweichungsmerkmal.Sonstiges => entscheidung is Abweichungsentscheidung.Offen or Abweichungsentscheidung.Rueckfrage or Abweichungsentscheidung.ZurKenntnis,
        _ when AnderesTeil(merkmal) => entscheidung is Abweichungsentscheidung.Offen or Abweichungsentscheidung.Rueckfrage or Abweichungsentscheidung.UnserWertBleibt,
        _ => entscheidung is not Abweichungsentscheidung.ZurKenntnis && Enum.IsDefined(entscheidung),
    };

    /// <summary>Hält die Bestätigung an.</summary>
    public static bool Ungeklaert(Abweichungsentscheidung entscheidung) => entscheidung is Abweichungsentscheidung.Offen or Abweichungsentscheidung.Rueckfrage;

    /// <summary>Unterschied im Positionswert: laut Bestellung minus unser Wert.</summary>
    public static decimal Differenz(decimal laut, int lautJe, decimal unser, int unserJe, decimal menge) =>
        Kernel.Mengen.Geldrundung.Positionswert(laut, menge, lautJe) - Kernel.Mengen.Geldrundung.Positionswert(unser, menge, unserJe);

    /// <summary>Um so viel % liegt die Bestellung über (+) oder unter (−) unserem Preis, auf zwei Stellen.</summary>
    public static decimal? Prozent(decimal laut, int lautJe, decimal unser, int unserJe) =>
        unser == 0m ? null : Math.Round(((laut * unserJe) - (unser * lautJe)) / (unser * lautJe) * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>Gleicher Text ohne Rücksicht auf Groß- und Kleinschreibung und Leerzeichen am Rand.</summary>
    public static bool Gleich(string? laut, string? unser) => string.Equals(Auftragsregeln.Leer(laut), Auftragsregeln.Leer(unser), StringComparison.OrdinalIgnoreCase);

    /// <summary>Prüfsumme über alles, was mit der Bestellung verglichen wurde. Ändert sich etwas daran, gilt „Bestellung entspricht“ nicht mehr.</summary>
    public static string Stand(IEnumerable<string> zeilen)
    {
        ArgumentNullException.ThrowIfNull(zeilen);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', zeilen))));
    }
}
