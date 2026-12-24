namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Technologie Drehen: Plan-, Längs- und Innendrehen, Kegel, Einstich, Gewinde, Abstechen, dazu Bohren und Gewinde (zentrisch
/// oder mit angetriebenem Werkzeug) und Planzeitbausteine. Die Maschine läuft mit einer Person; Mehrmaschinenbedienung steht als
/// Bedienanteil am Arbeitsgang.
/// </summary>
public sealed class Drehtechnologie : IDetailtechnologie
{
    public const string Schluessel = "drehen";

    /// <summary>Version der Drehformeln (2: konstantes vc beim Plandrehen und Abstechen, Vorgaben des Arbeitsplatzes).</summary>
    public const int Formelstand = 2;

    public string Kennung => Schluessel;
    public string Bezeichnung => "Drehen";
    public int Regelwerk => Formelstand;
    public bool TrenntPersonenzeit => false;

    public Gliederung Gliederung { get; } = new("Aufspannung", "Aufspannungen", "umspannen",
        "Werkstückwechsel je Stück", "Spannen und Entnehmen; Handbeladung oft 15–40 s",
        "Umspannen je Stück", "Werkstück lösen, wenden, neu spannen",
        "Spannmittel einrichten, zusätzlich zum Grundrüsten");

    public IReadOnlyList<Parameterdefinition> Kopffelder { get; } =
    [
        Zerspanungskopf.Werkstoffgruppenfeld,
        Zerspanungskopf.Schneidstofffeld,
        new(Zerspanungskopf.Ausgangsdurchmesser, "Ausgangs-Ø", "mm", Min: 0.01m, Max: 5000m, Optional: true, Gruppe: "Rohteil"),
        new(Zerspanungskopf.Rohteillaenge, "Rohteil L", "mm", Min: 0.01m, Max: 20_000m, Optional: true, Hinweis: "je Werkstück; prüft Längen und Tiefen", Gruppe: "Rohteil"),
    ];

    public IReadOnlyList<Zeitvorgabefeld> Zeitvorgaben => Zeitvorgabefeld.Alle;

    public Elementkatalog Elemente { get; } = new(
    [
        new Plandrehen(),
        new Laengsdrehen(),
        new Ausdrehen(),
        new Kegeldrehen(),
        new Einstich(),
        new Fase(),
        new Gewindedrehen(),
        new Bohren(zentrisch: true),
        new Abstechen(),
        new Bohren(zentrisch: false),
        new Senken(),
        new Reiben(),
        new Gewindebohren(formen: false),
        new Gewindebohren(formen: true),
        new Planzeitbaustein(),
    ]);

    /// <summary>Drehen nutzt nur die Schnittwerttabelle.</summary>
    public IReadOnlyList<Richtwerttabelle> Tabellen => [];

    public IReadOnlyList<Meldung> PruefeKopf(Detailkopf kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        List<Meldung> m = [.. Zerspanungskopf.Pruefe(kopf), .. Detailrechner.PruefeZeiten(kopf)];
        if (kopf.Wert(Zerspanungskopf.Ausgangsdurchmesser) is <= 0m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Ausgangs-Ø muss größer 0 sein.", null, Zerspanungskopf.Ausgangsdurchmesser));
        }
        if (kopf.Wert(Zerspanungskopf.Rohteillaenge) is <= 0m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Rohteil L muss größer 0 sein.", null, Zerspanungskopf.Rohteillaenge));
        }
        return m;
    }

    public Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte) => Detailrechner.Rahmen(this, auftrag, maschine, werte);
}
