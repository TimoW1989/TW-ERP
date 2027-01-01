namespace TwErp.Auftrag.Domain;

/// <summary>Stand eines Rahmens. Er folgt aus Bestätigung, Rest und Laufzeit und wird nirgends gespeichert: Kommt eine Menge zurück oder wird verlängert, stimmt er von selbst wieder.</summary>
public enum Rahmenstatus
{
    Erfasst,
    Bestaetigt,

    /// <summary>Alles abgerufen.</summary>
    Ausgeschoepft,

    /// <summary>Die Laufzeit ist vorbei, und es ist noch etwas übrig.</summary>
    Abgelaufen,
    Storniert,
}

/// <summary>Warum ein Abruf vor dem Sichern eine Entscheidung mit Grund braucht.</summary>
public enum Abrufanlass
{
    UeberRest,
    AusserhalbLaufzeit,
    UnterMindestmenge,
}

/// <summary>Mengen einer Rahmenposition ohne den Abruf, um den es geht.</summary>
/// <param name="Andere">Summe der übrigen nicht stornierten Abrufe; erfasste zählen mit, sonst ließe sich dieselbe Menge zweimal zusagen.</param>
public readonly record struct Rahmenmenge(decimal Menge, decimal Andere)
{
    /// <summary>Kann negativ sein: dann ist mehr abgerufen als vereinbart.</summary>
    public decimal Rest => Menge - Andere;
}

/// <summary>Rahmen und Abruf (Konzept Auftrag, Wege D und E).</summary>
public static class Rahmenregel
{
    /// <summary>So lange vor dem Ende erinnert die Aufgabe „Rahmen läuft aus“, und so lange danach bleibt sie stehen.</summary>
    public const int ErinnernTage = 30;

    public const int LaufzeitMaxTage = 1830;

    /// <summary>Vorschlag: ein Jahr ab Beginn.</summary>
    public static DateOnly Vorschlag(DateOnly von) => von.AddYears(1).AddDays(-1);

    /// <summary>Vorschlag zum Verlängern: ein Jahr länger, bei einem längst abgelaufenen Rahmen ein Jahr ab heute, nie über die längste Laufzeit hinaus.</summary>
    public static DateOnly Verlaengert(DateOnly von, DateOnly bis, DateOnly heute)
    {
        var (jahr, laengstens) = ((bis < heute ? heute.AddDays(-1) : bis).AddYears(1), von.AddDays(LaufzeitMaxTage));
        return jahr < laengstens ? jahr : laengstens;
    }

    public static decimal Ueber(Rahmenmenge rahmen, decimal menge) => Math.Max(0m, rahmen.Andere + menge - rahmen.Menge);

    /// <summary>
    /// So viel von diesem Abruf ist im Rahmen nicht vereinbart: was er selbst dazu beiträgt, nicht was ein anderer überzieht. Beispiel: 10 vereinbart, 10 und 200 abgerufen; der zweite liegt 200 darüber, der erste nichts.
    /// </summary>
    /// <param name="bisher">Gesicherte Menge dieses Abrufs; 0 = neu.</param>
    /// <param name="schon">Gesicherter Überzug dieses Abrufs.</param>
    public static decimal Ueberzug(Rahmenmenge rahmen, decimal menge, decimal bisher, decimal schon) =>
        Math.Clamp(schon + Ueber(rahmen, menge) - Ueber(rahmen, bisher), 0m, Math.Min(menge, Ueber(rahmen, menge)));

    /// <param name="bisher">Menge dieses Abrufs vor der Änderung; 0 = neu.</param>
    /// <param name="mindestens">Mindestabrufmenge. Wer den ganzen Rest holt, darf darunter bleiben.</param>
    /// <param name="eingangNeu">Der Eingang ist neu oder geändert; sonst ist über die Laufzeit schon entschieden.</param>
    public static IReadOnlyList<Abrufanlass> Anlaesse(Rahmenmenge rahmen, decimal menge, decimal bisher, decimal? mindestens, DateOnly eingang, DateOnly von, DateOnly bis, bool eingangNeu = true)
    {
        List<Abrufanlass> l = [];
        if (Ueber(rahmen, menge) > Ueber(rahmen, bisher))
        {
            l.Add(Abrufanlass.UeberRest);
        }
        if (eingangNeu && (eingang < von || eingang > bis))
        {
            l.Add(Abrufanlass.AusserhalbLaufzeit);
        }
        if (mindestens is { } m && menge < m && menge != bisher && menge != rahmen.Rest)
        {
            l.Add(Abrufanlass.UnterMindestmenge);
        }
        return l;
    }

    /// <summary>Klartext zur Rückfrage, z. B. „50 Stück mehr, als im Rahmen übrig sind (noch 350 von 1.200).“</summary>
    public static string Text(Abrufanlass anlass, Rahmenmenge rahmen, decimal menge, decimal? mindestens, DateOnly von, DateOnly bis, string einheit) => anlass switch
    {
        Abrufanlass.UeberRest => $"{Auftragsregeln.Zahl(Ueber(rahmen, menge))} {einheit} mehr, als im Rahmen übrig sind (noch {Auftragsregeln.Zahl(Math.Max(0m, rahmen.Rest))} von {Auftragsregeln.Zahl(rahmen.Menge)}).",
        Abrufanlass.AusserhalbLaufzeit => $"Der Rahmen läuft vom {Auftragsregeln.Tag(von)} bis {Auftragsregeln.Tag(bis)}.",
        _ => $"Weniger als die Mindestabrufmenge von {Auftragsregeln.Zahl(mindestens ?? 0m)} {einheit}.",
    };

    /// <param name="positionen">Rest je Warenposition, ohne stornierte.</param>
    public static Rahmenstatus Status(Auftragsstatus kopf, IReadOnlyCollection<decimal> positionen, DateOnly? bis, DateOnly heute)
    {
        ArgumentNullException.ThrowIfNull(positionen);
        return kopf switch
        {
            Auftragsstatus.Storniert => Rahmenstatus.Storniert,
            Auftragsstatus.Erfasst => Rahmenstatus.Erfasst,
            _ => positionen.Count > 0 && positionen.All(r => r <= 0) ? Rahmenstatus.Ausgeschoepft : bis < heute ? Rahmenstatus.Abgelaufen : Rahmenstatus.Bestaetigt,
        };
    }

    /// <summary>Ist die Aufgabe „Rahmen läuft aus“ fällig? Nur solange noch etwas übrig ist.</summary>
    public static bool LaeuftAus(Rahmenstatus status, DateOnly? bis, DateOnly heute) =>
        status is Rahmenstatus.Bestaetigt or Rahmenstatus.Abgelaufen && bis is { } ende && ende.DayNumber - heute.DayNumber is <= ErinnernTage and >= -ErinnernTage;

    public static string? Laufzeitfehler(DateOnly? von, DateOnly? bis) =>
        von is not { } v || bis is not { } b ? "Bitte Beginn und Ende der Laufzeit angeben."
        : b < v ? "Das Ende liegt vor dem Beginn."
        : b.DayNumber - v.DayNumber > LaufzeitMaxTage ? "Höchstens fünf Jahre." : null;

    /// <summary>
    /// Ist ein Abruf mit derselben Bestellnummer derselbe Abruf? Die Nummer des Rahmens kommt bei jedem wieder; es zählt die Abrufnummer. Fehlt sie bei beiden, zählen Menge und Wunschtermin.
    /// </summary>
    public static bool Doppelt(int position, string? abrufnummer, decimal menge, DateOnly? wunsch, int anderePosition, string? andereAbrufnummer, decimal andereMenge, DateOnly? andererWunsch) =>
        position == anderePosition && (Auftragsregeln.Bestellschluessel(abrufnummer), Auftragsregeln.Bestellschluessel(andereAbrufnummer)) switch
        {
            (null, null) => menge == andereMenge && wunsch == andererWunsch,
            ({ } a, { } b) => a == b,
            _ => false,
        };

    public static string Text(Rahmenstatus status) => status switch
    {
        Rahmenstatus.Erfasst => "erfasst",
        Rahmenstatus.Bestaetigt => "bestätigt",
        Rahmenstatus.Ausgeschoepft => "ausgeschöpft",
        Rahmenstatus.Abgelaufen => "abgelaufen",
        _ => "storniert",
    };
}
