namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Technologie Bohren (Säulen-, Radialbohrmaschine, Bohrwerk): dieselben Elemente wie beim Drehen und Fräsen. Dazu kommt das
/// Positionieren je Bohrung nach Positionierart und der Werkzeugwechsel von Hand, solange der Arbeitsplatz keine eigenen Werte hat.
/// </summary>
public sealed class Bohrtechnologie : IDetailtechnologie
{
    public const string Schluessel = "bohren";
    public const string Positionierart = "positionierart";

    private const string Handwechsel = "Werkzeugwechsel von Hand";

    private static readonly (string Kuerzel, string Bezeichnung, decimal Sekunden)[] Positionieren =
        [("AR", "Positionieren nach Anriss", 15m), ("BV", "Positionieren Bohrvorrichtung", 6m), ("KT", "Positionieren Koordinatentisch/CNC", 2m)];

    public string Kennung => Schluessel;
    public string Bezeichnung => "Bohren";
    public int Regelwerk => 1;
    public bool TrenntPersonenzeit => false;
    public Gliederung Gliederung => Spannkopf.Gliederung;

    public IReadOnlyList<Parameterdefinition> Kopffelder { get; } =
    [
        Zerspanungskopf.Werkstoffgruppenfeld,
        Zerspanungskopf.Schneidstofffeld,
        new(Positionierart, "Positionierart", null, Parametertyp.Auswahl, Optional: true, Hinweis: "schlägt die Nebenzeit je Bohrung vor", Gruppe: "Verfahren",
            Auswahlwerte: [new("AR", "nach Anriss, von Hand"), new("BV", "Bohrvorrichtung"), new("KT", "Koordinatentisch oder CNC")]),
        .. Spannkopf.Felder,
    ];

    public IReadOnlyList<Zeitvorgabefeld> Zeitvorgaben => Zeitvorgabefeld.Alle;

    public Elementkatalog Elemente { get; } = new(
    [
        new Bohren(zentrisch: false, durchTeil: true),
        new Senken(),
        new Reiben(),
        new Gewindebohren(formen: false),
        new Gewindebohren(formen: true),
        new Planzeitbaustein(),
    ]);

    public IReadOnlyList<Richtwerttabelle> Tabellen { get; } =
        [Spannkopf.Nebenzeittabelle([.. Positionieren.Select(p => (p.Bezeichnung, p.Sekunden)), (Handwechsel, 15m)])];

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
        var art = kopf.Gewaehlt(Positionierart);
        return feld switch
        {
            "werkstueckwechselS" => Spannkopf.Werkstueckwechsel(Schluessel, kopf, werte),
            "nebenzeitJeSchnittS" when Positionieren.FirstOrDefault(p => p.Kuerzel == art).Bezeichnung is { } vorgang => Spannkopf.Zeit(Schluessel, vorgang, werte),
            "werkzeugwechselS" when art is "AR" or "BV" => Spannkopf.Zeit(Schluessel, Handwechsel, werte),
            _ => null,
        };
    }

    public Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(maschine);
        var e = Detailrechner.Rahmen(this, auftrag, maschine, werte);
        return e with { Meldungen = [.. e.Meldungen, .. Spannkopf.PruefeTeil(auftrag.Kopf ?? Detailkopf.Leer), .. Spannkopf.PruefeArbeitsraum(auftrag.Kopf ?? Detailkopf.Leer, maschine)] };
    }
}
