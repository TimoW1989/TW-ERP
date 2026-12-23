using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

internal enum Blattecke
{
    ObenLinks,
    ObenRechts,
    UntenLinks,
    UntenRechts,
}

/// <summary>
/// Gelernte Lage eines Wertes auf den Zeichnungen eines Kunden. Gemessen wird von der nächsten Blattecke aus: Schriftfelder sitzen auf allen
/// Blattgrößen gleich weit von ihrer Ecke entfernt.
/// </summary>
/// <param name="X">Abstand der Mitte des Wertes von der Ecke in mm, waagerecht.</param>
/// <param name="Bestaetigt">Zahl der Zeichnungen, auf denen der bestätigte Wert hier stand.</param>
internal sealed record Schriftfeldlage(Zeichnungsfeld Feld, Blattecke Ecke, double X, double Y, int Bestaetigt);

/// <summary>Regeln für das Lernen ohne KI: gezählt wird nur, was ein Mensch bestätigt hat.</summary>
internal static class Vorlagenregeln
{
    /// <summary>So weit darf ein Wert von der gelernten Lage abweichen (mm).</summary>
    public const double Umkreis = 8;

    /// <summary>Erst ab so vielen Bestätigungen wirkt eine Lage.</summary>
    public const int Mindestens = 2;

    /// <summary>Mehr Schriftfelder je Kunde und Feld werden nicht unterschieden.</summary>
    public const int JeFeld = 4;

    public static Schriftfeldlage Lage(Zeichnungsfeld feld, Flaeche wert, double breite, double hoehe)
    {
        var (rechts, unten) = (wert.MitteX > breite / 2, wert.MitteY > hoehe / 2);
        return new(feld, (unten, rechts) switch { (false, false) => Blattecke.ObenLinks, (false, true) => Blattecke.ObenRechts, (true, false) => Blattecke.UntenLinks, _ => Blattecke.UntenRechts },
            Math.Round(rechts ? breite - wert.MitteX : wert.MitteX, 1), Math.Round(unten ? hoehe - wert.MitteY : wert.MitteY, 1), 1);
    }

    public static bool Passt(Schriftfeldlage vorlage, Schriftfeldlage lage) =>
        vorlage.Feld == lage.Feld && vorlage.Ecke == lage.Ecke && Math.Abs(vorlage.X - lage.X) <= Umkreis && Math.Abs(vorlage.Y - lage.Y) <= Umkreis;

    /// <summary>
    /// Eine Beobachtung aufnehmen: bekannte Lage weiterzählen und mitteln, sonst neu anlegen. Ist kein Platz mehr, weicht die am seltensten
    /// bestätigte. Eine einzelne Fehlbestätigung wirkt so nie und verschwindet wieder.
    /// </summary>
    public static IReadOnlyList<Schriftfeldlage> Lernen(IReadOnlyList<Schriftfeldlage> bekannt, Schriftfeldlage neu)
    {
        if (bekannt.Where(b => Passt(b, neu)).MinBy(b => Math.Abs(b.X - neu.X) + Math.Abs(b.Y - neu.Y)) is { } treffer)
        {
            var n = Math.Min(treffer.Bestaetigt, 20);
            var gemittelt = treffer with
            {
                X = Math.Round(((treffer.X * n) + neu.X) / (n + 1), 1),
                Y = Math.Round(((treffer.Y * n) + neu.Y) / (n + 1), 1),
                Bestaetigt = treffer.Bestaetigt + 1,
            };
            return [.. bekannt.Select(b => ReferenceEquals(b, treffer) ? gemittelt : b)];
        }
        var desFeldes = bekannt.Where(b => b.Feld == neu.Feld).ToList();
        var weicht = desFeldes.Count >= JeFeld ? desFeldes.MinBy(b => b.Bestaetigt) : null;
        return [.. bekannt.Where(b => !ReferenceEquals(b, weicht)), neu];
    }

    /// <summary>Kunde als Vergleichsschlüssel; null, wenn nichts Brauchbares angegeben ist.</summary>
    public static string? Kundenschluessel(string? kunde) =>
        string.IsNullOrWhiteSpace(kunde) ? null : string.Join(' ', kunde.ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is var k && k.Length > 100 ? k[..100] : k;
}
