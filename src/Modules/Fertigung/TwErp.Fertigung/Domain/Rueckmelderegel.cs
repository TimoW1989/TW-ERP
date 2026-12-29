using System.Globalization;
using TwErp.Fertigung.Contracts;

namespace TwErp.Fertigung.Domain;

/// <summary>Stand eines Arbeitsgangs, bevor gemeldet wird.</summary>
/// <param name="Phase">Wofür die laufende Zeit zählt; null, wenn er nicht läuft.</param>
/// <param name="Ruesten">Hat eine Rüstzeit, beginnt also mit dem Rüsten.</param>
/// <param name="Geruestet">Das Rüsten ist schon fertig gemeldet.</param>
/// <param name="Eingang">Stück, die er höchstens bearbeiten kann: gute des Arbeitsgangs davor, beim ersten die Fertigungsmenge.</param>
/// <param name="NurFertig">Wird ohne Start gemeldet (Einstellung der Gruppe, Fremdarbeitsgang).</param>
public sealed record Gangstand(Gangstatus Status, Zeitphase? Phase, DateTimeOffset? LaeuftSeit, Mengenstand Mengen, int Eingang, bool Ruesten, bool Geruestet, bool NurFertig);

/// <summary>Was gemeldet wird.</summary>
public sealed record Meldung(Meldungsart Art, IReadOnlyList<Mengenzeile> Zeilen, string? Grund = null, string? Mehrgrund = null, decimal? DauerMin = null)
{
    public int Summe => Zeilen.Sum(z => z.Menge);
}

/// <summary>Was eine zulässige Meldung ändert.</summary>
/// <param name="Phase">Phase der beendeten Zeitspanne; null, wenn keine lief.</param>
/// <param name="ZeitVon">Beginn der beendeten Zeitspanne; die Dauer ohne Pausen rechnet der Aufrufer.</param>
/// <param name="NeuePhase">Phase, die mit der Meldung beginnt oder weiterläuft.</param>
public sealed record Buchung(Gangstatus Status, Mengenstand Gebucht, Zeitphase? Phase, DateTimeOffset? ZeitVon, Zeitphase? NeuePhase, bool Geruestet);

/// <summary>
/// Welche Meldung ein Arbeitsgang annimmt und was sie ändert. Reine Rechnung: Sperren, Karten und Rechte prüft der Dienst davor.
/// </summary>
public static class Rueckmelderegel
{
    /// <summary>Feld, an dem die Oberfläche einen Einwand gegen den Vorgang selbst zeigt.</summary>
    public const string Vorgang = "art";

    public static (Buchung? Buchung, IReadOnlyDictionary<string, string> Fehler) Pruefe(Gangstand g, Meldung m)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(m);
        var fehler = new Dictionary<string, string>();
        if (g.Status is Gangstatus.Entfallen)
        {
            fehler[Vorgang] = "Dieser Arbeitsgang entfällt.";
            return (null, fehler);
        }
        if (g.Status is Gangstatus.Fertig)
        {
            fehler[Vorgang] = "Der Arbeitsgang ist schon fertig gemeldet. Der Meister kann die Meldung zurücknehmen.";
            return (null, fehler);
        }
        var laeuft = g.Status == Gangstatus.Laeuft;
        switch (m.Art)
        {
            case Meldungsart.Start:
                return laeuft ? Nein("Der Arbeitsgang läuft schon.")
                    : g.NurFertig ? Nein("An diesem Arbeitsplatz wird nur „Fertig“ gemeldet.")
                    : (new(Gangstatus.Laeuft, Mengenstand.Leer, null, null, g.Ruesten && !g.Geruestet ? Zeitphase.Ruesten : Zeitphase.Fertigen, g.Geruestet), fehler);
            case Meldungsart.RuestenFertig:
                return !laeuft || g.Phase != Zeitphase.Ruesten ? Nein("Es wird gerade nicht gerüstet.")
                    : (new(Gangstatus.Laeuft, Mengenstand.Leer, Zeitphase.Ruesten, g.LaeuftSeit, Zeitphase.Fertigen, true), fehler);
            case Meldungsart.Unterbrechung or Meldungsart.Stoerung:
                if (!laeuft)
                {
                    return Nein("Der Arbeitsgang läuft nicht.");
                }
                if (m.Grund is null)
                {
                    fehler["grund"] = m.Art == Meldungsart.Stoerung ? "Bitte die Störung wählen." : "Bitte den Grund wählen.";
                    return (null, fehler);
                }
                return (new(Gangstatus.Unterbrochen, Mengenstand.Leer, g.Phase, g.LaeuftSeit, null, g.Geruestet), fehler);
            case Meldungsart.Teilmenge or Meldungsart.Fertig:
                if (!laeuft && !g.NurFertig && !(m.Art == Meldungsart.Fertig && g.Status == Gangstatus.Unterbrochen))
                {
                    return Nein("Bitte erst starten.");
                }
                Mengen(g, m, fehler);
                if (m.DauerMin is { } dauer && (dauer is < 0m or > Fertigungsregeln.ZeitMaxMin || !g.NurFertig))
                {
                    fehler["dauerMin"] = g.NurFertig ? "Die Zeit in Minuten, mindestens 0." : "Die Zeit wird gemessen und lässt sich hier nicht eintragen.";
                }
                if (fehler.Count > 0)
                {
                    return (null, fehler);
                }
                // Wer das Ende des Rüstens nicht meldet, hat beides in einem gemessen. Das bleibt sichtbar, statt eine Phase falsch zu füllen.
                Zeitphase? phase = laeuft ? g.Phase == Zeitphase.Ruesten ? Zeitphase.Ungetrennt : g.Phase : m.DauerMin is null ? null : Zeitphase.Ungetrennt;
                var weiter = m.Art == Meldungsart.Teilmenge;
                return (new(weiter ? laeuft ? Gangstatus.Laeuft : Gangstatus.Unterbrochen : Gangstatus.Fertig, Stand(m.Zeilen), phase, laeuft ? g.LaeuftSeit : null, weiter && laeuft ? Zeitphase.Fertigen : null, true), fehler);
            default:
                return Nein("Diese Meldung ist hier nicht möglich.");
        }

        (Buchung?, IReadOnlyDictionary<string, string>) Nein(string text)
        {
            fehler[Vorgang] = text;
            return (null, fehler);
        }
    }

    private static void Mengen(Gangstand g, Meldung m, Dictionary<string, string> fehler)
    {
        for (var i = 0; i < m.Zeilen.Count; i++)
        {
            var z = m.Zeilen[i];
            if (!Enum.IsDefined(z.Topf) || z.Menge is < 0 or > Fertigungsregeln.MengeMax)
            {
                fehler[$"zeilen[{i}].menge"] = "Eine ganze Zahl ab 0.";
            }
            else if (z is { Topf: not Mengentopf.Gut, Menge: > 0, Grund: null })
            {
                fehler[$"zeilen[{i}].grund"] = $"Bitte den Grund für „{Fertigungsregeln.Text(z.Topf)}“ wählen.";
            }
        }
        if (fehler.Count > 0)
        {
            return;
        }
        if (m.Art == Meldungsart.Teilmenge && m.Summe == 0)
        {
            fehler["zeilen"] = "Bitte eine Menge angeben.";
        }
        if (g.Mengen.Summe + m.Zeilen.Sum(z => (long)z.Menge) > g.Eingang && m.Mehrgrund is null)
        {
            var offen = Math.Max(0, g.Eingang - g.Mengen.Summe);
            fehler["mehrgrund"] = string.Create(CultureInfo.GetCultureInfo("de-DE"), $"Offen sind nur {offen:N0} Stück. Bitte den Grund für die größere Menge angeben.");
        }
    }

    public static Mengenstand Stand(IEnumerable<Mengenzeile> zeilen)
    {
        var l = zeilen.ToLookup(z => z.Topf, z => z.Menge);
        return new(l[Mengentopf.Gut].Sum(), l[Mengentopf.Ausschuss].Sum(), l[Mengentopf.Nacharbeit].Sum(), l[Mengentopf.Klaerung].Sum());
    }

    public static Mengenstand Plus(this Mengenstand a, Mengenstand b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return new(a.Gut + b.Gut, a.Ausschuss + b.Ausschuss, a.Nacharbeit + b.Nacharbeit, a.Klaerung + b.Klaerung);
    }

    public static Mengenstand Gegen(this Mengenstand a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(-a.Gut, -a.Ausschuss, -a.Nacharbeit, -a.Klaerung);
    }
}
