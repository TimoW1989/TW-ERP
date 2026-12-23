using System.Text.Json.Serialization;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain;

/// <summary>Status einer Kalkulationsversion: in Arbeit → freigegeben → abgelöst, daneben verworfen (Konzept 3.1).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Versionsstatus>))]
public enum Versionsstatus
{
    InArbeit,
    Freigegeben,

    /// <summary>War freigegeben, eine neuere Version gilt; bleibt lesbar, weil Angebote auf Nummer und Version verweisen.</summary>
    Abgeloest,

    /// <summary>In Arbeit abgebrochen; bleibt als Nachweis mit Grund.</summary>
    Verworfen,
}

/// <summary>Eine Version aus Sicht der Regeln.</summary>
public sealed record Versionsstand(int Nummer, Versionsstatus Status);

/// <summary>
/// Regeln der Versionen einer Kalkulation. Je Kalkulation ist höchstens eine Version in Arbeit und höchstens eine freigegeben;
/// geändert wird nur die in Arbeit.
/// </summary>
public static class Versionsregeln
{
    public const int GrundMaxLaenge = 200;

    public const string GrundAltbestand = "Übernahme Altbestand";

    public static string Text(Versionsstatus status) => status switch
    {
        Versionsstatus.InArbeit => "in Arbeit",
        Versionsstatus.Freigegeben => "freigegeben",
        Versionsstatus.Abgeloest => "abgelöst",
        _ => "verworfen",
    };

    /// <summary>Warum sich die Version nicht ändern lässt, oder null.</summary>
    public static string? Aenderungshindernis(Versionsstand v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return v.Status == Versionsstatus.InArbeit ? null : $"Version {v.Nummer} ist {Text(v.Status)} und unveränderlich. Für eine Änderung eine neue Version anlegen.";
    }

    /// <summary>Löschen nur, solange nichts darauf verweisen kann: in Arbeit oder verworfen.</summary>
    public static string? Loeschhindernis(Versionsstand v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return v.Status is Versionsstatus.InArbeit or Versionsstatus.Verworfen ? null : $"Version {v.Nummer} ist {Text(v.Status)} und bleibt als Nachweis.";
    }

    /// <summary>Nummer der nächsten Version oder der Grund, warum es keine geben kann.</summary>
    public static (int Nummer, string? Hindernis) Naechste(IReadOnlyCollection<Versionsstand> alle)
    {
        ArgumentNullException.ThrowIfNull(alle);
        return alle.FirstOrDefault(v => v.Status == Versionsstatus.InArbeit) is { } offen
            ? (0, $"Version {offen.Nummer} ist schon in Arbeit; dort weiterarbeiten oder sie verwerfen.")
            : (alle.Count == 0 ? 1 : alle.Max(v => v.Nummer) + 1, null);
    }

    /// <summary>Stände nach der Freigabe von <paramref name="nummer"/>: die bisher freigegebene ist abgelöst.</summary>
    public static IReadOnlyList<Versionsstand> NachFreigabe(IReadOnlyCollection<Versionsstand> alle, int nummer)
    {
        ArgumentNullException.ThrowIfNull(alle);
        return [.. alle.Select(v => v.Nummer == nummer ? v with { Status = Versionsstatus.Freigegeben } : v.Status == Versionsstatus.Freigegeben ? v with { Status = Versionsstatus.Abgeloest } : v)];
    }

    /// <summary>Pflichttext (Änderungsgrund, Grund des Verwerfens) prüfen.</summary>
    public static string? Grundfehler(string? grund) =>
        string.IsNullOrWhiteSpace(grund) ? "Der Grund fehlt."
        : grund.Trim().Length > GrundMaxLaenge ? $"Der Grund darf höchstens {GrundMaxLaenge} Zeichen haben."
        : null;

    /// <summary>
    /// Was der Freigabe entgegensteht (Feld → Klartext); leer = freigebbar. <paramref name="indexstatus"/>: Status des Index am Artikel,
    /// null = am Artikel nicht vorhanden. Ohne Modul Material (<paramref name="mitStamm"/> false) genügen die Angaben.
    /// </summary>
    public static Dictionary<string, string> Freigabehindernisse(Versionsstand v, Teilbezug? teil, bool mitStamm, bool artikelBekannt, string? indexstatus, bool aktuellGerechnet)
    {
        ArgumentNullException.ThrowIfNull(v);
        var fehlt = new Dictionary<string, string>();
        if (Aenderungshindernis(v) is { } fest)
        {
            fehlt["status"] = fest;
        }
        if (string.IsNullOrWhiteSpace(teil?.Artikel))
        {
            fehlt["artikel"] = "Der Artikel fehlt: Eine Kalkulation ohne Artikel lässt sich nicht freigeben.";
        }
        else if (mitStamm && !artikelBekannt)
        {
            fehlt["artikel"] = $"Den Artikel {teil.Artikel} gibt es im Stamm nicht.";
        }
        else if (string.IsNullOrWhiteSpace(teil.Index))
        {
            fehlt["index"] = "Der Zeichnungsindex fehlt.";
        }
        else if (Zeichnungsindex.IstOffen(teil.Index))
        {
            fehlt["index"] = "Der Index ist offen: Er fehlt auf der Zeichnung. Erst nachreichen, dann freigeben.";
        }
        else if (mitStamm && indexstatus is null)
        {
            fehlt["index"] = $"Den Index {teil.Index} gibt es am Artikel {teil.Artikel} nicht.";
        }
        else if (mitStamm && indexstatus == "Gesperrt")
        {
            fehlt["index"] = $"Der Index {teil.Index} ist gesperrt.";
        }
        if (!aktuellGerechnet)
        {
            fehlt["ergebnis"] = "Der Preis stammt aus dem Altbestand; erst neu rechnen und sichern.";
        }
        return fehlt;
    }
}
