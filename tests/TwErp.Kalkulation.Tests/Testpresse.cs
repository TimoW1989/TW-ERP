using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Erfundene Technologie für Tests des Erweiterungspunkts: ein Kopffeld (Dicke), eine Richtwerttabelle (Haltezeit je mm) und ein
/// mannloses Element – alles, was Drehen nicht hat. Auch in den Datenbanktests eingebunden; sie steht nie im Produktivcode.
/// </summary>
public sealed class Testpresse : IDetailtechnologie
{
    public static Richtwerttabelle Zeiten { get; } = new("zeiten", "Haltezeiten", ["Werkstoff"], [new("halten", "Halten", "min/mm", 0.1m, 20m)],
        [new(["PE"], new Dictionary<string, decimal> { ["halten"] = 1.5m }), new(["PP"], new Dictionary<string, decimal> { ["halten"] = 1.8m })]);

    public string Kennung => "plattenpressen";
    public string Bezeichnung => "Plattenpressen";
    public int Regelwerk => 1;
    public bool TrenntPersonenzeit => true;
    public Gliederung Gliederung { get; } = new("Pressung", "Pressungen", "weitere", "Füllen und Entformen", "je Platte", "Füllen und Entformen", "je Platte", "Form einrichten");
    public IReadOnlyList<Parameterdefinition> Kopffelder { get; } = [new("dickeMm", "Dicke", "mm", Min: 1m, Max: 200m)];
    public IReadOnlyList<Zeitvorgabefeld> Zeitvorgaben { get; } = [Zeitvorgabefeld.Verteilzeit, Zeitvorgabefeld.Grundruesten];
    public Elementkatalog Elemente { get; } = new([new Halten(), new Planzeitbaustein()]);
    public IReadOnlyList<Richtwerttabelle> Tabellen { get; } = [Zeiten];

    public IReadOnlyList<Meldung> PruefeKopf(Detailkopf kopf) =>
        [.. Detailrechner.PruefeZeiten(kopf), .. kopf.Wert("dickeMm") is > 0m ? Array.Empty<Meldung>() : [new Meldung(Schwere.Fehler, "Dicke fehlt.", null, "dickeMm")]];

    public Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte) => Detailrechner.Rahmen(this, auftrag, maschine, werte);

    /// <summary>th = Dicke · Haltezeit je mm, ohne Person.</summary>
    private sealed class Halten : IBearbeitungselement
    {
        public string Typ => "halten";
        public string Kuerzel => "HA";
        public string Bezeichnung => "Halten unter Druck";
        public string Gruppe => "Pressen";
        public IReadOnlyList<Parameterdefinition> Parameter { get; } = [new("pp", "Werkstoff PP", null, Parametertyp.Schalter, 0m, 0m, 1m)];
        public string? Werkzeugvorschlag(Elementrechnung r) => null;

        public Elementzeiten Berechne(Elementrechnung r)
        {
            var jeMm = r.Richtwert(Zeiten, "halten", r.Wert("pp") == 1m ? "PP" : "PE");
            return new((r.Kopf.Wert("dickeMm") ?? 0m) * jeMm, 0, PersonenanteilTh: 0m);
        }
    }

    /// <summary>Pressung mit 600 s Füllen und Entformen, Dicke in mm.</summary>
    public static Detailauftrag Auftrag(decimal? dicke, bool pp = false, IReadOnlyList<Richtwertzeile>? stand = null, decimal wechselS = 600m) => new(
        new Detailkopf(new Dictionary<string, decimal?> { ["dickeMm"] = dicke }, new Dictionary<string, string?>()),
        [new Aufspannung(null, wechselS, 0m, [new Elementeingabe("halten", null, null, new Dictionary<string, decimal?> { ["pp"] = pp ? 1m : 0m })])],
        Technologie: "plattenpressen", Regelwerk: 1, Richtwertstand: stand);
}
