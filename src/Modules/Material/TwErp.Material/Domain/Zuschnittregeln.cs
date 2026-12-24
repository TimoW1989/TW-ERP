using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Regeln für die Zuschnittvorgaben (OMB2) und was ohne eigene Vorgabe gilt.</summary>
public static class Zuschnittregeln
{
    /// <summary>Entschieden 24.12.2026; der Besäumrand der Pressplatten (15 mm je Seite) ist eine Annahme, der Klemmrand (150 mm) ist der größere der beiden genannten Werte, damit ein Plan ohne Säge auf jeder geht. Aufmaß und Abstand bleiben leer: Dafür gibt es keinen Wert, den das Programm kennen könnte.</summary>
    public static Zuschnittvorgaben Auslieferung { get; } = new(5m, 100m, 7m, null, 150m, 500m, 0m, 2m, null, null, true, 15m, 150m);

    /// <summary>Feldfehler; leer = in Ordnung.</summary>
    public static Dictionary<string, string> Pruefe(Zuschnittvorgaben v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var fehler = new Dictionary<string, string>();
        void Mass(string feld, decimal? wert, decimal min, decimal max, string bereich)
        {
            if (wert is { } w && (w < min || w > max || decimal.Round(w, 1) != w))
            {
                fehler[feld] = $"{bereich} mm, höchstens eine Nachkommastelle.";
            }
        }
        Mass("fugeMm", v.FugeMm, 0.1m, 20m, "0,1 bis 20");
        Mass("fugeDickMm", v.FugeDickMm, 0.1m, 20m, "0,1 bis 20");
        Mass("festeFugeMm", v.FesteFugeMm, 0.1m, 20m, "0,1 bis 20");
        Mass("fugeGrenzdickeMm", v.FugeGrenzdickeMm, 1m, 1000m, "1 bis 1.000");
        Mass("restKurzMm", v.RestKurzMm, 1m, 20_000m, "1 bis 20.000");
        Mass("restLangMm", v.RestLangMm, 1m, 20_000m, "1 bis 20.000");
        Mass("besaeumrandMm", v.BesaeumrandMm, 0m, 500m, "0 bis 500");
        Mass("pressrandMm", v.PressrandMm, 0m, 500m, "0 bis 500");
        Mass("klemmrandMm", v.KlemmrandMm, 1m, 1000m, "1 bis 1.000");
        Mass("hobelzugabeMm", v.HobelzugabeMm, 0m, 100m, "0 bis 100");
        Mass("aufmassMm", v.AufmassMm, 0m, 100m, "0 bis 100");
        Mass("teileabstandMm", v.TeileabstandMm, 0m, 200m, "0 bis 200");
        if (v.RestLangMm < v.RestKurzMm)
        {
            fehler.TryAdd("restLangMm", "Die lange Kante darf nicht kürzer sein als die kurze.");
        }
        return fehler;
    }
}
