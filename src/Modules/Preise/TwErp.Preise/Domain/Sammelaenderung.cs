using TwErp.Kernel.Mengen;

namespace TwErp.Preise.Domain;

public enum Aenderungsart
{
    Prozent,

    /// <summary>Betrag je Einheit in der Währung der Liste, z. B. 0,20 je kg.</summary>
    Betrag,
}

/// <param name="Einheit">Nur beim Betrag: Zeilen mit anderer Einheit bleiben, wie sie sind; 0,20 je kg sind keine 0,20 je Stück.</param>
public sealed record Preisaenderung(Aenderungsart Art, decimal Wert, string? Einheit = null);

/// <summary>
/// Sammeländerung (VK15): alle Preise gewählter Listen um Prozent oder Betrag ändern. Es entstehen nur Entwürfe neuer Versionen, frühestens ab heute; Freigegebenes ändert sich nie.
/// </summary>
public static class Sammelregeln
{
    public const int ListenMax = 500;
    public const decimal ProzentMax = 1000m;

    public static Dictionary<string, string> Pruefe(Preisaenderung a, DateOnly? gueltigAb, DateOnly? gueltigBis, DateOnly heute)
    {
        ArgumentNullException.ThrowIfNull(a);
        var fehler = new Dictionary<string, string>();
        if (a.Wert == 0m || decimal.Round(a.Wert, 4) != a.Wert)
        {
            fehler["wert"] = "Eine Zahl ungleich 0 mit höchstens vier Nachkommastellen angeben.";
        }
        else if (a.Art == Aenderungsart.Prozent && a.Wert is <= -100m or > ProzentMax)
        {
            fehler["wert"] = "Mehr als −100 % und höchstens 1.000 % angeben.";
        }
        else if (a.Art == Aenderungsart.Betrag && Math.Abs(a.Wert) > Listenregeln.PreisMax)
        {
            fehler["wert"] = "Der Betrag ist zu groß.";
        }
        if (a.Art == Aenderungsart.Betrag && (a.Einheit is null || !Listenregeln.Basen.Contains(a.Einheit)))
        {
            fehler["einheit"] = "Der Betrag gilt je kg, m², m oder Stück.";
        }
        if (gueltigAb is not { } ab)
        {
            fehler["gueltigAb"] = "„Gültig ab“ fehlt.";
        }
        else if (ab < heute)
        {
            fehler["gueltigAb"] = "Preise ändern sich nie rückwirkend; frühestens ab heute.";
        }
        else if (gueltigBis < ab)
        {
            fehler["gueltigBis"] = "„Gültig bis“ liegt vor „Gültig ab“.";
        }
        return fehler;
    }

    /// <summary>
    /// Neuer Preis, kaufmännisch gerundet auf so viele Nachkommastellen, wie der alte hat, mindestens zwei: 6,80 + 4 % = 7,072 → 7,07 und 0,1234 + 4 % = 0,128336 → 0,1283. Ein Betrag mit mehr
    /// Stellen behält sie: 6,80 + 0,005 = 6,805.
    /// </summary>
    public static decimal Neu(decimal alt, decimal preismenge, Preisaenderung a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var genau = a.Art == Aenderungsart.Prozent ? alt * (100m + a.Wert) / 100m : alt + (a.Wert * preismenge);
        var stellen = a.Art == Aenderungsart.Prozent ? Stellen(alt) : Math.Max(Stellen(alt), Stellen(a.Wert * preismenge));
        return Listenregeln.Kurz(decimal.Round(genau, Math.Clamp(stellen, 2, 6), MidpointRounding.AwayFromZero));
    }

    /// <summary>Zeile mit neuen Preisen oder der Grund, warum es nicht geht. Staffelgrenzen und Mindestpreis bleiben; eine Zeile, die die Änderung nicht betrifft, kommt unverändert zurück.</summary>
    public static Ergebnis<Blattzeile> Aendere(Blattzeile zeile, Preisaenderung a)
    {
        ArgumentNullException.ThrowIfNull(zeile);
        ArgumentNullException.ThrowIfNull(a);
        if (!Betrifft(zeile, a))
        {
            return Ergebnis.Gut(zeile);
        }
        var staffel = zeile.Staffel.Select(s => s with { Preis = Neu(s.Preis, zeile.Preismenge, a) }).ToList();
        return Listenregeln.PruefeStaffel(staffel) is { } fehler ? Ergebnis.Schlecht<Blattzeile>(fehler) : Ergebnis.Gut(zeile with { Staffel = staffel });
    }

    public static bool Betrifft(Blattzeile zeile, Preisaenderung a) => a.Art == Aenderungsart.Prozent || zeile.Basis == a.Einheit;

    private static int Stellen(decimal wert) => Listenregeln.Kurz(wert).Scale;

    /// <summary>Warum aus dieser Liste kein Entwurf entstehen kann, sonst null.</summary>
    /// <param name="hoechste">Höchste freigegebene Version; null, wenn es keine gibt.</param>
    /// <param name="entwurf">Versionsnummer eines offenen Entwurfs.</param>
    public static string? Hindernis(string nummer, (int Version, DateOnly GueltigAb, DateOnly? GueltigBis)? hoechste, int? entwurf, DateOnly gueltigAb, DateOnly? gueltigBis) =>
        hoechste is not { } h ? "Die Liste ist nicht freigegeben."
        : entwurf is { } e ? $"Version {nummer}/{e} ist noch ein Entwurf. Erst freigeben oder löschen."
        : h.GueltigAb >= gueltigAb ? $"Version {nummer}/{h.Version} beginnt erst am {Preistext.Tag(h.GueltigAb)}. Ein späteres „Gültig ab“ wählen."
        : gueltigBis is null && h.GueltigBis < gueltigAb ? $"Die Liste endet am {Preistext.Tag(h.GueltigBis.Value)}, vor dem neuen Beginn. „Gültig bis“ angeben."
        : null;
}
