using TwErp.Werkzeuge.Contracts;

namespace TwErp.Werkzeuge.Domain;

public enum Buchungsart
{
    Zugang,

    /// <summary>Aus dem Schrank zur Arbeit; bis zur Rückgabe führt der Bestand das Stück nicht mehr.</summary>
    Entnahme,
    Rueckgabe,

    /// <summary>Anderer Platz oder anderer Zustand, z. B. „zum Schleifen“ gelegt.</summary>
    Umlagerung,
    Bruch,
    Verschleiss,

    /// <summary>Zum Schleifer gegeben oder von dort zurück.</summary>
    Schliff,

    /// <summary>Gezählt: Der Bestand am Platz wird auf die gezählte Menge gesetzt.</summary>
    Korrektur,
}

/// <summary>Wo und in welchem Zustand Stücke liegen.</summary>
public readonly record struct Bestandsplatz(Guid Lagerort, Bestandszustand Zustand);

/// <summary>Wirkung einer Buchung: von einem Platz auf einen anderen; ohne Von kommt etwas dazu, ohne Nach geht es weg.</summary>
public sealed record Bewegung(Bestandsplatz? Von, Bestandsplatz? Nach, int Menge)
{
    /// <summary>Gegenrichtung für das Zurücknehmen.</summary>
    public Bewegung Umgekehrt => new(Nach, Von, Menge);

    /// <summary>Änderung am Bestand neuer Stücke.</summary>
    public int Neu => (Nach?.Zustand == Bestandszustand.Neu ? Menge : 0) - (Von?.Zustand == Bestandszustand.Neu ? Menge : 0);
}

/// <summary>Was eine Buchung am Bestand ändert. Rein, ohne Datenbank.</summary>
public static class Buchungsregeln
{
    /// <summary>Feldfehler oder die Bewegung. Eine Korrektur rechnet mit der gezählten Menge und dem Bestand am Platz.</summary>
    /// <param name="von">Bei Bruch und Verschleiß null, wenn das Stück schon entnommen war: Dann ändert sich kein Bestand, die Meldung bleibt im Verlauf.</param>
    /// <param name="amPlatz">Bestand an <paramref name="nach"/>; nur für die Korrektur.</param>
    public static (Bewegung? Bewegung, string? Feld, string? Fehler) Bewegung(Buchungsart art, int menge, Bestandsplatz? von, Bestandsplatz? nach, int amPlatz = 0)
    {
        if (menge is > Werkzeugregeln.MengeMax || (art == Buchungsart.Korrektur ? menge < 0 : menge < 1))
        {
            return (null, "menge", art == Buchungsart.Korrektur ? "Bitte die gezählte Menge eintragen, 0 oder mehr." : $"Eine ganze Zahl von 1 bis {Werkzeugregeln.Zahl(Werkzeugregeln.MengeMax)}.");
        }
        switch (art)
        {
            case Buchungsart.Zugang:
                return nach is null ? OhneZiel() : nach is not { Zustand: Bestandszustand.Neu or Bestandszustand.Gebraucht } ? (null, "nachZustand", "Ein Zugang ist neu oder gebraucht.") : (new(null, nach, menge), null, null);
            case Buchungsart.Entnahme:
                return von is null ? OhneHerkunft() : von.Value.Zustand == Bestandszustand.BeimSchleifer ? BeimSchleifer() : (new(von, null, menge), null, null);
            case Buchungsart.Rueckgabe:
                return nach is null ? OhneZiel() : nach.Value.Zustand == Bestandszustand.BeimSchleifer ? BeimSchleifer("nachZustand") : (new(null, nach, menge), null, null);
            case Buchungsart.Umlagerung:
                return von is null ? OhneHerkunft() : nach is null ? OhneZiel()
                    : von == nach ? (null, "nachLagerort", "Platz und Zustand sind gleich geblieben.")
                    : von.Value.Zustand == Bestandszustand.BeimSchleifer || nach.Value.Zustand == Bestandszustand.BeimSchleifer ? BeimSchleifer(nach.Value.Zustand == Bestandszustand.BeimSchleifer ? "nachZustand" : "vonZustand")
                    : nach.Value.Zustand == Bestandszustand.Neu && von.Value.Zustand != Bestandszustand.Neu ? (null, "nachZustand", "Gebrauchtes wird nicht wieder neu.")
                    : (new(von, nach, menge), null, null);
            case Buchungsart.Bruch or Buchungsart.Verschleiss:
                return von is null ? (new(null, null, menge), null, null)
                    : von.Value.Zustand is Bestandszustand.BeimSchleifer ? BeimSchleifer()
                    : von.Value.Zustand is Bestandszustand.Schrott ? (null, "vonZustand", "Das liegt schon beim Schrott.")
                    : (new(von, new(von.Value.Lagerort, Bestandszustand.Schrott), menge), null, null);
            case Buchungsart.Schliff:
                return von is null ? OhneHerkunft() : von.Value.Zustand switch
                {
                    Bestandszustand.BeimSchleifer when nach is { Zustand: Bestandszustand.Gebraucht or Bestandszustand.Schrott } => (new(von, nach, menge), null, null),
                    Bestandszustand.BeimSchleifer => (null, "nachZustand", "Vom Schleifer zurück heißt gebraucht oder Schrott."),
                    Bestandszustand.Schrott or Bestandszustand.Neu => (null, "vonZustand", "Zum Schleifer gehen gebrauchte oder dafür zurückgelegte Stücke."),
                    _ => (new(von, new(von.Value.Lagerort, Bestandszustand.BeimSchleifer), menge), null, null),
                };
            case Buchungsart.Korrektur:
                return nach is not { } platz ? OhneZiel()
                    : menge == amPlatz ? (null, "menge", $"Der Bestand steht schon auf {amPlatz}.")
                    : menge > amPlatz ? (new(null, platz, menge - amPlatz), null, null) : (new(platz, null, amPlatz - menge), null, null);
            default:
                return (null, "art", "Bitte antippen, was gebucht wird.");
        }

        static (Bewegung?, string?, string?) OhneHerkunft() => (null, "vonLagerort", "Bitte wählen, woher das Stück kommt.");
        static (Bewegung?, string?, string?) OhneZiel() => (null, "nachLagerort", "Bitte einen Platz wählen.");
        static (Bewegung?, string?, string?) BeimSchleifer(string feld = "vonZustand") => (null, feld, "Hin und zurück beim Schleifer bucht „Schleifen“.");
    }

    /// <summary>Verbrauch neuer Stücke: Entnommenes, Gebrochenes und Verschlissenes abzüglich neu Zurückgegebenem. Wer Neues als gebraucht umlagert, hat es verbraucht; Zugang und Zählen zählen nicht.</summary>
    public static int Verbrauch(Buchungsart art, Bewegung bewegung)
    {
        ArgumentNullException.ThrowIfNull(bewegung);
        return art is Buchungsart.Entnahme or Buchungsart.Rueckgabe or Buchungsart.Bruch or Buchungsart.Verschleiss or Buchungsart.Umlagerung ? -bewegung.Neu : 0;
    }

    public static string Text(Buchungsart art) => art switch
    {
        Buchungsart.Zugang => "Zugang",
        Buchungsart.Entnahme => "Entnahme",
        Buchungsart.Rueckgabe => "Rückgabe",
        Buchungsart.Umlagerung => "Umlagerung",
        Buchungsart.Bruch => "Bruch",
        Buchungsart.Verschleiss => "Verschleiß",
        Buchungsart.Schliff => "Schleifen",
        _ => "gezählt",
    };
}
