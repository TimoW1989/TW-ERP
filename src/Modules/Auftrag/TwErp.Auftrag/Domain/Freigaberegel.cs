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

    /// <summary>Zuerst bestätigter Preis zur selben Preiseinheit, ungerundet; null = noch nie bestätigt. Gemessen wird nie am zuletzt bestätigten: Sonst käme man mit mehreren kleinen Schritten an der Grenze vorbei.</summary>
    public decimal? Vereinbart { get; init; }

    /// <summary>Menge, Artikel oder Index sind andere als bei der ersten Bestätigung: Dann zählt der Preis, der dafür gefunden wurde.</summary>
    public bool AndereWare { get; init; }

    /// <summary>Menge, Artikel oder Index sind andere als zuletzt bestätigt: Dann ist auch ein gleicher Preis neu zu prüfen.</summary>
    public bool WareGeaendert { get; init; }

    /// <summary>Nur der Teil eines Abrufs, der über den Rahmen hinausgeht; für den Rest gilt, was mit dem Rahmen entschieden ist.</summary>
    public bool UeberRahmen { get; init; }
}

/// <summary>Ein Stand des Auftrags aus Sicht der Freigabe.</summary>
/// <param name="ZahlungGeaendert">Die Zahlungsbedingung ist eine andere als im Angebot oder Kundenstamm.</param>
/// <param name="LieferungGeaendert">Ebenso die Lieferbedingung.</param>
public sealed record Freigabefall(IReadOnlyList<Preisfall> Preise, bool ZahlungGeaendert = false, bool LieferungGeaendert = false, IReadOnlyList<Entfalleneskosten>? Entfallen = null)
{
    public IReadOnlyList<Entfalleneskosten> Entfallene => Entfallen ?? [];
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

    /// <summary>
    /// Gründe in Klartext; leer = keine Freigabe nötig. Eine Regel für die erste Bestätigung und für jede Änderung danach. Keiner nennt oder berührt die Preisgrenze der Kalkulation: Das Modul kennt sie nicht.
    /// </summary>
    /// <param name="waehrung">Währung des Auftrags; umgerechnet wird nicht.</param>
    /// <param name="bestaetigt">Der zuletzt bestätigte Stand; null vor der ersten Bestätigung. Was daran schon entschieden ist, fragt niemand noch einmal; die Summe zählt weiter den ganzen Auftrag.</param>
    public static IReadOnlyList<string> Gruende(Freigabefall fall, Freigabegrenzen grenzen, string waehrung = Euro, Freigabefall? bestaetigt = null)
    {
        ArgumentNullException.ThrowIfNull(fall);
        ArgumentNullException.ThrowIfNull(grenzen);
        List<string> l = [];
        var (summe, teile, mehr) = (0m, 0, false);
        foreach (var p in fall.Preise)
        {
            var bisher = bestaetigt?.Preise.FirstOrDefault(x => x.Position == p.Position);
            var nachlass = Nachlass(p, grenzen);
            if (nachlass > 0)
            {
                (summe, teile) = (summe + nachlass, teile + 1);
                mehr |= bisher is null || nachlass > Nachlass(bisher, grenzen);
            }
            if ((bisher is null || p.WareGeaendert || p.Preis * bisher.Preiseinheit < bisher.Preis * p.Preiseinheit) && Grund(p, grenzen, waehrung) is { } grund)
            {
                l.Add(p.UeberRahmen ? $"{grund} (mehr als im Rahmen vereinbart)" : grund);
            }
        }
        foreach (var e in fall.Entfallene)
        {
            (summe, teile) = (summe + e.Wert, teile + 1);
            if (bestaetigt?.Entfallene.Contains(e) != true)
            {
                mehr = true;
                l.Add($"Einmalkosten „{e.Bezeichnung}“ aus dem Angebot entfernt ({Auftragsregeln.Betrag(e.Wert)}\u00a0{(waehrung == Euro ? "€" : waehrung)})");
            }
        }
        // Mit einem einzigen Teil sagt die Summe nur etwas Neues, wenn es seinen eigenen Grund noch nicht gibt.
        if (mehr && (waehrung == Euro ? summe > grenzen.FreiEuro && (teile > 1 || l.Count == 0) : l.Count == 0))
        {
            l.Add(waehrung == Euro ? $"Nachlässe und freie Preise zusammen {Auftragsregeln.Betrag(summe)}\u00a0€, mehr als {Auftragsregeln.Zahl(grenzen.FreiEuro)}\u00a0€"
                : $"Nachlässe zusammen {Auftragsregeln.Betrag(summe)}\u00a0{waehrung}: ohne Umrechnung nicht mit der Grenze in Euro vergleichbar");
        }
        if (fall.ZahlungGeaendert && bestaetigt?.ZahlungGeaendert != true)
        {
            l.Add("Andere Zahlungsbedingung als vereinbart");
        }
        if (fall.LieferungGeaendert && bestaetigt?.LieferungGeaendert != true)
        {
            l.Add("Andere Lieferbedingung als vereinbart");
        }
        return l;
    }

    /// <summary>Um so viel liegt die Position unter ihrem Vergleichspreis; ein Preis ohne Vergleich zählt ganz. Ein höherer Preis gleicht eine andere Position nicht aus.</summary>
    private static decimal Nachlass(Preisfall p, Freigabegrenzen grenzen)
    {
        var gefunden = Vergleichspreis(p, grenzen);
        var vereinbart = p.AndereWare && gefunden is not null ? null : p.Vereinbart;
        decimal Zu(decimal vergleich) => p.Menge is { } menge ? Geldrundung.Positionswert(vergleich, menge, p.Preiseinheit) : p.Preis > 0 ? Math.Round(p.Wert * vergleich / p.Preis, 2, MidpointRounding.AwayFromZero) : p.Wert;
        decimal Unter(decimal vergleich) => vergleich > p.Preis ? Zu(vergleich) - p.Wert : 0m;
        // Ein vereinbarter freier Preis zählt mit dem, was vereinbart war: Ein Aufschlag macht ihn nicht größer, ein Nachlass kommt dazu.
        return gefunden is > 0 ? Unter(Math.Max(vereinbart ?? 0m, gefunden.Value)) : vereinbart is { } frei ? Zu(frei) + Unter(frei) : p.Wert;
    }

    /// <summary>Der Grund, den eine einzelne Position gibt; null = keiner.</summary>
    private static string? Grund(Preisfall p, Freigabegrenzen grenzen, string waehrung)
    {
        var gefunden = Vergleichspreis(p, grenzen);
        var eigene = gefunden != p.Gefunden ? p.Eigene : null;
        var woher = eigene is null ? "" : $" (Preisvereinbarung {eigene.Nummer} selbst angelegt)";
        var (unterGefunden, unterVereinbart) = (Abweichung(gefunden, p.Preis), p.AndereWare && gefunden is not null ? null : Abweichung(p.Vereinbart, p.Preis));
        if (unterVereinbart > grenzen.Prozent && !(unterGefunden > unterVereinbart))
        {
            return $"Position {p.Position}: {Prozent(unterVereinbart.Value)} unter dem ursprünglich vereinbarten Preis";
        }
        // Dieselbe Ware, nicht billiger als vereinbart: Darüber hat schon die erste Bestätigung entschieden.
        if (!p.WareGeaendert && unterVereinbart <= 0)
        {
            return null;
        }
        if (unterGefunden is { } prozent)
        {
            return prozent > grenzen.Prozent ? $"Position {p.Position}: {Prozent(prozent)} unter dem {(eigene is null ? "gefundenen Preis" : "Standardpreis")}{woher}"
                : prozent > 0 && Abweichung(p.VorNachlass, p.Preis) is { } gesamt && gesamt > grenzen.Prozent ? $"Position {p.Position}: mit dem Nachlass im Angebot zusammen {Prozent(gesamt)} unter dem ursprünglichen Preis" : null;
        }
        return waehrung != Euro ? $"Position {p.Position}: Preis von Hand in {waehrung} ohne Vergleich{woher}"
            : p.Wert > grenzen.FreiEuro ? $"Position {p.Position}: Preis{(eigene is null ? " von Hand" : "")} ohne Vergleich über {Auftragsregeln.Zahl(grenzen.FreiEuro)}\u00a0€{woher}" : null;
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
