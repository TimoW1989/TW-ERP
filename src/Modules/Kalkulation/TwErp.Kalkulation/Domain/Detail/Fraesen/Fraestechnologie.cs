namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Technologie Fräsen, 3-achsig und angestellt (3+2): Bahnen über Vorschubgeschwindigkeit und Schnittzahl, Taschen über das
/// Zeitspanvolumen, dazu Bohren und Gewinde wie bei den anderen Technologien. Simultanbearbeitung mit 5 Achsen rechnet sie nicht.
/// </summary>
public sealed class Fraestechnologie : IDetailtechnologie
{
    public const string Schluessel = "fraesen";
    public const string Achsen = "achsen";
    public const string Angestellt = "3+2";

    internal const string Schwenken = "Schwenken";

    /// <summary>
    /// Fräserklassen: fz und ap der Schnittwerttabelle gelten für Schaftfräser mit Ø 12 mm; kleinere Fräser biegen sich durch und
    /// vertragen etwa im Verhältnis des Ø weniger, größere mehr.
    /// </summary>
    internal static Richtwerttabelle Fraeserklassen { get; } = new(
        "fraeserklassen", "Fräserklassen", ["Fräser-Ø"],
        [new("fz", "Faktor fz", null, 0.05m, 5m), new("ap", "Faktor ap", null, 0.05m, 5m)],
        [
            .. new (string Klasse, decimal Fz, decimal Ap)[]
            {
                ("bis 3 mm", 0.25m, 0.25m), ("bis 4 mm", 0.35m, 0.35m), ("bis 6 mm", 0.5m, 0.5m), ("bis 8 mm", 0.65m, 0.65m), ("bis 10 mm", 0.85m, 0.85m),
                ("bis 12 mm", 1m, 1m), ("bis 16 mm", 1.3m, 1.3m), ("bis 20 mm", 1.6m, 1.6m), ("über 20 mm", 1.8m, 1.8m),
            }.Select(k => new Richtwertvorgabe([k.Klasse], new Dictionary<string, decimal> { ["fz"] = k.Fz, ["ap"] = k.Ap })),
        ],
        "Faktoren auf fz und ap der Schnittwerttabelle für Schaftfräser; Bezug ist Ø 12 mm.");

    public string Kennung => Schluessel;
    public string Bezeichnung => "Fräsen";
    public int Regelwerk => 1;
    public bool TrenntPersonenzeit => false;
    public Gliederung Gliederung => Spannkopf.Gliederung;

    public IReadOnlyList<Parameterdefinition> Kopffelder { get; } =
    [
        Zerspanungskopf.Werkstoffgruppenfeld,
        Zerspanungskopf.Schneidstofffeld,
        .. Spannkopf.Felder,
        new(Achsen, "Achsen", null, Parametertyp.Auswahl, Optional: true, Hinweis: "leer = 3 Achsen", Gruppe: "Verfahren",
            Auswahlwerte: [new("3", "3 Achsen, senkrecht"), new(Angestellt, "angestellt (Tisch oder Kopf geschwenkt)")]),
    ];

    public IReadOnlyList<Zeitvorgabefeld> Zeitvorgaben => Zeitvorgabefeld.Alle;

    public Elementkatalog Elemente { get; } = new(
    [
        new Planfraesen(),
        new Schulterfraesen(),
        new Konturfraesen(),
        new Taschenfraesen(rund: false),
        new Taschenfraesen(rund: true),
        new Nutfraesen(),
        new Kantenfase(),
        new Anstellen(),
        new Bohren(zentrisch: false, durchTeil: true),
        new Senken(),
        new Reiben(),
        new Gewindebohren(formen: false),
        new Gewindebohren(formen: true),
        new Planzeitbaustein(),
    ]);

    internal static Richtwerttabelle Nebenzeiten { get; } = Spannkopf.Nebenzeittabelle((Schwenken, 4m));

    public IReadOnlyList<Richtwerttabelle> Tabellen { get; } = [Fraeserklassen, Nebenzeiten];

    public IReadOnlyList<Meldung> PruefeKopf(Detailkopf kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        return [.. Zerspanungskopf.Pruefe(kopf), .. Spannkopf.PruefeFelder(Kopffelder.Skip(2), kopf), .. Detailrechner.PruefeZeiten(kopf)];
    }

    public Teilung Teilung(Detailkopf kopf) => Spannkopf.Teilung(kopf);

    public Zeitvorschlag? Vorschlag(string feld, Detailkopf kopf, IRichtwertquelle werte)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        ArgumentNullException.ThrowIfNull(werte);
        return feld == "werkstueckwechselS" ? Spannkopf.Werkstueckwechsel(Schluessel, kopf, werte) : null;
    }

    public Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(maschine);
        var kopf = auftrag.Kopf ?? Detailkopf.Leer;
        var e = Detailrechner.Rahmen(this, auftrag, maschine, werte);
        List<Meldung> meldungen = [.. e.Meldungen, .. Spannkopf.PruefeTeil(kopf), .. Spannkopf.PruefeArbeitsraum(kopf, maschine)];
        if (kopf.Gewaehlt(Achsen) == Angestellt && e.Elemente.Count > 0 && e.Elemente.All(x => x.Typ != Anstellen.Schluessel))
        {
            meldungen.Add(new Meldung(Schwere.Warnung, "Angestellte Bearbeitung ohne Element „Anstellen“: Die Schwenkzeit fehlt.", null, Achsen));
        }
        return e with { Meldungen = meldungen };
    }
}
