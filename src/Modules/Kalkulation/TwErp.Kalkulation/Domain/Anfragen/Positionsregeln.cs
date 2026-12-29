using System.Text.Json.Serialization;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>Stand der Kalkulation einer Position; eine offene Rückfrage liegt darüber und ändert ihn nicht.</summary>
public enum Positionsstand
{
    Offen,
    InArbeit,

    /// <summary>Der Bearbeiter ist fertig; die Freigabe steht aus.</summary>
    Kalkuliert,
    Freigegeben,
    NichtMachbar,
}

/// <summary>Was die Liste zeigt.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Positionsstatus>))]
public enum Positionsstatus
{
    Offen,
    InArbeit,
    Kalkuliert,
    Freigegeben,
    Rueckfrage,
    NichtMachbar,
}

[JsonConverter(typeof(JsonStringEnumConverter<Anfragestatus>))]
public enum Anfragestatus
{
    Offen,
    Angeboten,
    Verloren,

    /// <summary>Von uns abgelehnt.</summary>
    Abgelehnt,
}

/// <summary>Was eine Position beim Sichern am Stamm angelegt hat; nur das entfällt mit ihr, und nur, wenn nichts daran hängt.</summary>
public enum Stammanteil
{
    /// <summary>Den Vorartikel samt Index.</summary>
    Artikel,

    /// <summary>Nur den Index an einem Artikel, den es schon gab.</summary>
    Index,
}

/// <summary>Auswahlgrund mit Klartext; mit <paramref name="TextPflicht"/> verlangt er eine Erläuterung.</summary>
public sealed record Grund(string Kennung, string Text, bool TextPflicht = false);

/// <summary>Mengen und Schema, wie sie für eine Position gelten.</summary>
/// <param name="Abweichend">Mindestens eine Angabe ist an der Position übersteuert.</param>
public sealed record Vorgabe(IReadOnlyList<int> Staffelmengen, int Hauptmenge, int Preiseinheit, Schemabezug? Schema, bool Abweichend);

/// <summary>Zahl der Positionen je Status.</summary>
public sealed record Fortschritt(int Gesamt, int Offen, int InArbeit, int Kalkuliert, int Freigegeben, int Rueckfragen, int NichtMachbar)
{
    /// <summary>Kalkuliert oder freigegeben: Es gibt einen fertigen Preis.</summary>
    public int Fertig => Kalkuliert + Freigegeben;

    /// <summary>Der Vertrieb kann anbieten: Jede Position ist freigegeben oder begründet nicht machbar, mindestens eine gibt es.</summary>
    public bool AllesEntschieden => Gesamt > 0 && Freigegeben + NichtMachbar == Gesamt;
}

/// <summary>Regeln der Anfragemappe ohne Persistenz (Konzept Anfragebearbeitung 2 und 9).</summary>
public static class Positionsregeln
{
    public const int PositionenMax = 500;
    public const int TextMaxLaenge = 500;
    public const string IndexOffen = "IndexOffen";
    public const string ZeichnungFehlt = "Zeichnung";
    public const string Sonstiges = "Sonstiges";

    public static IReadOnlyList<Grund> Rueckfragegruende { get; } =
    [
        new(IndexOffen, "Index fehlt auf der Zeichnung"),
        new("Mass", "Maß oder Toleranz unklar", true),
        new("Werkstoff", "Werkstoff oder Zustand unklar", true),
        new("Oberflaeche", "Oberfläche oder Behandlung unklar", true),
        new("Menge", "Menge oder Termin unklar", true),
        new(ZeichnungFehlt, "Zeichnung fehlt oder ist unlesbar", true),
        new(Sonstiges, "Sonstiges", true),
    ];

    public static IReadOnlyList<Grund> Ablehnungsgruende { get; } =
    [
        new("Verfahren", "Verfahren nicht im Haus", true),
        new("Abmessung", "Zu groß oder zu klein für unsere Maschinen", true),
        new("Toleranz", "Toleranz nicht haltbar", true),
        new("Werkstoff", "Werkstoff nicht beschaffbar", true),
        new("Kapazitaet", "Keine Kapazität zum Termin", true),
        new(Sonstiges, "Sonstiges", true),
    ];

    /// <summary>Warum eine Anfrage nicht zum Auftrag wurde; Grundlage der späteren Auswertung, deshalb feste Kennungen.</summary>
    public static IReadOnlyList<Grund> Abschlussgruende { get; } =
    [
        new("Preis", "Preis"),
        new("Termin", "Liefertermin"),
        new("Technik", "Technisch nicht machbar"),
        new("Kapazitaet", "Keine Kapazität"),
        new("Wettbewerb", "An Wettbewerb vergeben"),
        new("Entfallen", "Bedarf beim Kunden entfallen"),
        new("KeineAntwort", "Keine Antwort vom Kunden"),
        new(Sonstiges, "Sonstiges", true),
    ];

    public static Positionsstatus Status(Positionsstand stand, bool rueckfrageOffen) => stand switch
    {
        Positionsstand.NichtMachbar => Positionsstatus.NichtMachbar,
        _ when rueckfrageOffen => Positionsstatus.Rueckfrage,
        Positionsstand.InArbeit => Positionsstatus.InArbeit,
        Positionsstand.Kalkuliert => Positionsstatus.Kalkuliert,
        Positionsstand.Freigegeben => Positionsstatus.Freigegeben,
        _ => Positionsstatus.Offen,
    };

    public static string Text(Positionsstatus status) => status switch
    {
        Positionsstatus.Offen => "offen",
        Positionsstatus.InArbeit => "in Arbeit",
        Positionsstatus.Kalkuliert => "kalkuliert",
        Positionsstatus.Freigegeben => "freigegeben",
        Positionsstatus.Rueckfrage => "Rückfrage",
        _ => "nicht machbar",
    };

    public static Fortschritt Zaehlen(IEnumerable<Positionsstatus> status)
    {
        var l = status.ToList();
        int N(Positionsstatus s) => l.Count(x => x == s);
        return new(l.Count, N(Positionsstatus.Offen), N(Positionsstatus.InArbeit), N(Positionsstatus.Kalkuliert), N(Positionsstatus.Freigegeben), N(Positionsstatus.Rueckfrage), N(Positionsstatus.NichtMachbar));
    }

    /// <summary>Stand einer Position nach dem Stand der Versionen ihrer Kalkulation; „kalkuliert“ setzt nur der Bearbeiter und bleibt, solange sie in Arbeit ist.</summary>
    public static Positionsstand AusVersionen(Positionsstand bisher, bool inArbeit, bool freigegeben) =>
        bisher == Positionsstand.NichtMachbar ? bisher
        : inArbeit ? bisher == Positionsstand.Kalkuliert ? bisher : Positionsstand.InArbeit
        : freigegeben ? Positionsstand.Freigegeben
        : Positionsstand.Offen;

    /// <summary>
    /// Eigene Angaben der Position gehen vor, sonst gilt die Anfrage. Die Hauptmenge gehört immer zur Staffel: Passt die der Anfrage nicht zu einer
    /// eigenen Staffel, ist es deren erste Menge.
    /// </summary>
    public static Vorgabe Vorgabe(IReadOnlyList<int> staffel, int hauptmenge, int preiseinheit, Schemabezug? schema,
        IReadOnlyList<int>? eigeneStaffel, int? eigeneHauptmenge, int? eigenePreiseinheit, Schemabezug? eigenesSchema)
    {
        ArgumentNullException.ThrowIfNull(staffel);
        var mitStaffel = eigeneStaffel is { Count: > 0 };
        var haupt = eigeneHauptmenge ?? (mitStaffel && !eigeneStaffel!.Contains(hauptmenge) ? eigeneStaffel!.Min() : hauptmenge);
        return new(Staffelregeln.Mengen(haupt, mitStaffel ? eigeneStaffel : staffel), haupt, eigenePreiseinheit ?? preiseinheit, eigenesSchema ?? schema,
            mitStaffel || eigeneHauptmenge is not null || eigenePreiseinheit is not null || eigenesSchema is not null);
    }

    /// <summary>Grund und Erläuterung prüfen (Feld → Meldung).</summary>
    public static Dictionary<string, string> Grundfehler(IReadOnlyList<Grund> gruende, string? kennung, string? text)
    {
        ArgumentNullException.ThrowIfNull(gruende);
        var fehler = new Dictionary<string, string>();
        if (gruende.FirstOrDefault(g => g.Kennung == kennung) is not { } grund)
        {
            fehler["grund"] = "Einen Grund wählen.";
        }
        else if (grund.TextPflicht && string.IsNullOrWhiteSpace(text))
        {
            fehler["text"] = "Bitte in einem Satz erläutern.";
        }
        if (text?.Trim().Length > TextMaxLaenge)
        {
            fehler["text"] = $"Höchstens {TextMaxLaenge} Zeichen.";
        }
        return fehler;
    }

    /// <summary>„Index fehlt auf der Zeichnung“ bzw. „Maß oder Toleranz unklar: Maß 40 ohne Toleranz“.</summary>
    public static string Grundtext(IReadOnlyList<Grund> gruende, string? kennung, string? text)
    {
        ArgumentNullException.ThrowIfNull(gruende);
        var g = gruende.FirstOrDefault(x => x.Kennung == kennung);
        return (g, Text: text?.Trim()) switch
        {
            (null, var t) => t ?? "",
            ({ Kennung: Sonstiges }, { Length: > 0 } t) => t,
            (_, { Length: > 0 } t) => $"{g!.Text}: {t}",
            _ => g!.Text,
        };
    }

    public static bool DarfAbschliessen(Anfragestatus von, Anfragestatus nach) => (von, nach) switch
    {
        (Anfragestatus.Offen, Anfragestatus.Angeboten or Anfragestatus.Verloren or Anfragestatus.Abgelehnt) => true,
        (Anfragestatus.Angeboten, Anfragestatus.Verloren) => true,
        (not Anfragestatus.Offen, Anfragestatus.Offen) => true,
        _ => false,
    };

    /// <summary>Rückfrage, die mit einer Position ohne Index entsteht.</summary>
    public static bool BrauchtRueckfrage(string index) => Zeichnungsindex.IstOffen(index);
}

/// <summary>Was beim Übernehmen mit einer Zeile geschieht.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Zeilenbefund>))]
public enum Zeilenbefund
{
    Neu,

    /// <summary>Die Zeichnung steht mit „Index offen“ in der Anfrage; die Zeile bringt den Index nach, eine zweite Position entsteht nicht.</summary>
    IndexNachgereicht,

    /// <summary>Zeichnung mit diesem Index ist schon Position dieser Anfrage; die Zeile wird übersprungen.</summary>
    SchonInAnfrage,

    /// <summary>Dieselbe Zeichnung steht an anderer Stelle der Liste; die Zeile wird übersprungen.</summary>
    Doppelt,
    Fehler,
}

/// <summary>Schlüssel einer Position: Vergleichsform der Zeichnung und Index.</summary>
public readonly record struct Positionsschluessel(string Zeichnung, string Index)
{
    private static readonly string Offen = Zeichnungsindex.Offen.ToUpperInvariant();

    public bool IndexOffen => Index == Offen;

    public static Positionsschluessel Aus(string zeichnung, string? index) => new(zeichnung, (index ?? "").Trim().ToUpperInvariant());

    public Positionsschluessel MitOffenem() => this with { Index = Offen };
}

/// <summary>Teil ohne Zeichnung: Seine Kennung entsteht aus Anfrage und Position und steht dort, wo sonst die Zeichnungsnummer steht.</summary>
public static class Ersatzkennung
{
    /// <summary>So oft weicht die Vergabe aus: „OZ-1000012-3“, dann „OZ-1000012-3B“ bis „…Z“.</summary>
    public const int Versuche = 26;

    public static string Fuer(int anfrage, int position, int versuch = 0) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"OZ-{anfrage}-{position}{(versuch == 0 ? "" : ((char)('A' + versuch)).ToString())}");

    /// <summary>
    /// Schlüssel im Übernahmeplan, je Bezeichnung und Werkstoff fortlaufend: Dieselbe Liste noch einmal einzufügen legt nichts doppelt an, zwei gleich benannte Zeilen einer Liste
    /// bleiben zwei Teile.
    /// </summary>
    public static IReadOnlyList<Positionsschluessel> Schluessel(IEnumerable<(string Bezeichnung, string? Werkstoff)> teile)
    {
        ArgumentNullException.ThrowIfNull(teile);
        var zahl = new Dictionary<string, int>(StringComparer.Ordinal);
        return [.. teile.Select(t =>
        {
            var gleich = $"{t.Bezeichnung.Trim().ToUpperInvariant()}|{t.Werkstoff?.Trim().ToUpperInvariant()}";
            var n = zahl[gleich] = zahl.GetValueOrDefault(gleich) + 1;
            return Positionsschluessel.Aus($"~ohne|{gleich}|{n}", Zeichnungsindex.Ohne);
        })];
    }
}

/// <summary>Eine geplante Zeile. <paramref name="Erste"/>: bei <see cref="Zeilenbefund.Doppelt"/> die Stelle (ab 0) der gleichen Zeile, die zählt.</summary>
public readonly record struct Planzeile(Zeilenbefund Befund, int? Erste = null);

/// <summary>Plan der Übernahme: Zweimal dieselbe Liste einzufügen ändert beim zweiten Mal nichts mehr, auch wenn inzwischen ein Index nachgereicht ist.</summary>
public static class Uebernahmeplan
{
    /// <param name="zeilen">Je Zeile der Schlüssel oder null, wenn sie Fehler hat.</param>
    public static IReadOnlyList<Planzeile> Planen(IEnumerable<Positionsschluessel> vorhanden, IEnumerable<Positionsschluessel?> zeilen)
    {
        ArgumentNullException.ThrowIfNull(vorhanden);
        ArgumentNullException.ThrowIfNull(zeilen);
        var liste = zeilen.ToList();
        var bestand = vorhanden.ToHashSet();
        var zeichnungen = bestand.Select(b => b.Zeichnung).ToHashSet(StringComparer.Ordinal);
        // Steht eine Zeichnung mit und ohne Index in der Liste, zählt die mit Index.
        var mitIndex = liste.Select((z, i) => (z, i)).Where(x => x.z is { IndexOffen: false }).GroupBy(x => x.z!.Value.Zeichnung, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().i, StringComparer.Ordinal);
        var neu = new Dictionary<Positionsschluessel, int>();
        return [.. liste.Select((zeile, i) =>
        {
            if (zeile is not { } s)
            {
                return new Planzeile(Zeilenbefund.Fehler);
            }
            if (bestand.Contains(s) || (s.IndexOffen && zeichnungen.Contains(s.Zeichnung)))
            {
                return new(Zeilenbefund.SchonInAnfrage);
            }
            if (s.IndexOffen && mitIndex.TryGetValue(s.Zeichnung, out var andere))
            {
                return new(Zeilenbefund.Doppelt, andere);
            }
            if (!neu.TryAdd(s, i))
            {
                return new(Zeilenbefund.Doppelt, neu[s]);
            }
            return new(bestand.Remove(s.MitOffenem()) ? Zeilenbefund.IndexNachgereicht : Zeilenbefund.Neu);
        })];
    }
}
