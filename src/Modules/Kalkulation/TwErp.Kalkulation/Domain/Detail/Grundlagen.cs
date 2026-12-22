namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Art eines Eingabefelds; die Oberfläche baut daraus die Maske.</summary>
public enum Parametertyp
{
    /// <summary>Dezimalzahl mit Einheit.</summary>
    Zahl,

    /// <summary>Ganze Zahl, z. B. Anzahl.</summary>
    Ganzzahl,

    /// <summary>Ja/Nein als 1/0, z. B. Durchgangsbohrung.</summary>
    Schalter,

    /// <summary>Wert aus einer festen Liste, z. B. Werkstoffgruppe (nur im Kopf; steht in <see cref="Detailkopf.Auswahl"/>).</summary>
    Auswahl,
}

/// <summary>Wert einer Auswahl mit Klartext und Zusatz (z. B. Beispiele).</summary>
public sealed record Auswahlwert(string Wert, string Bezeichnung, string? Zusatz = null);

/// <summary>Eingabefeld eines Elementtyps oder des Kopfs (Schema für generische Masken).</summary>
/// <param name="Name">Schlüssel in <see cref="Elementeingabe.Werte"/> bzw. <see cref="Detailkopf"/>, z. B. "dBis".</param>
/// <param name="Bezeichnung">Feldbeschriftung, z. B. "Ø bis".</param>
/// <param name="Einheit">z. B. "mm", "min", "m/min"; null ohne Einheit.</param>
/// <param name="Standard">Wert, wenn das Feld leer bleibt; null und nicht optional = Pflichtfeld.</param>
/// <param name="Min">Kleinster zulässiger Wert (einschließlich).</param>
/// <param name="Max">Größter zulässiger Wert (einschließlich).</param>
/// <param name="Optional">Darf leer bleiben (dann gilt, was <paramref name="Hinweis"/> beschreibt, z. B. Tabelle).</param>
/// <param name="Hinweis">Kurzer Hinweis unter dem Feld, z. B. "leer = Schnittwerttabelle".</param>
/// <param name="Gruppe">Gruppierung in der Maske: "Geometrie" oder "Schnittwerte", im Kopf z. B. "Werkstoff".</param>
/// <param name="Auswahlwerte">Nur bei <see cref="Parametertyp.Auswahl"/>: die wählbaren Werte.</param>
public sealed record Parameterdefinition(
    string Name,
    string Bezeichnung,
    string? Einheit,
    Parametertyp Typ = Parametertyp.Zahl,
    decimal? Standard = null,
    decimal? Min = null,
    decimal? Max = null,
    bool Optional = false,
    string? Hinweis = null,
    string Gruppe = "Geometrie",
    IReadOnlyList<Auswahlwert>? Auswahlwerte = null);

/// <summary>Ein Bearbeitungselement, wie der Kalkulator es eingibt.</summary>
/// <param name="Typ">Elementtyp, z. B. "laengsdrehen".</param>
/// <param name="Bezeichnung">Freitext, z. B. "Absatz Ø30"; leer = Name des Typs.</param>
/// <param name="Werkzeug">Werkzeug; leer = Vorschlag des Typs. Gleiche Werkzeuge rüsten einmal.</param>
/// <param name="Werte">Parameterwerte nach Name; null oder fehlend = leer.</param>
public sealed record Elementeingabe(
    string Typ,
    string? Bezeichnung,
    string? Werkzeug,
    IReadOnlyDictionary<string, decimal?> Werte);

/// <summary>
/// Eine Aufspannung (Spannlage): Werkstückwechsel je Stück ist Pflicht (Spannen und Entnehmen bzw. Umspannen),
/// dazu ein eigener Rüstanteil (Spannmittel einrichten) und die Elemente in Bearbeitungsreihenfolge.
/// </summary>
/// <param name="Bezeichnung">z. B. "1. Seite Dreibackenfutter".</param>
/// <param name="WerkstueckwechselS">Spannen und Entnehmen bzw. Umspannen je Stück in s; leer = Vorgabe des Arbeitsplatzes, ohne sie Fehler; 0 = Warnung.</param>
/// <param name="RuestzeitMin">Rüstanteil dieser Aufspannung je Los (zusätzlich zum Grundrüsten).</param>
public sealed record Aufspannung(string? Bezeichnung, decimal? WerkstueckwechselS, decimal RuestzeitMin, IReadOnlyList<Elementeingabe> Elemente);

/// <summary>Technologie, Kopf und Aufspannungen mit ihren Elementen (so wird die Detailkalkulation gespeichert).</summary>
/// <param name="Schnittwertstand">
/// Beim Übernehmen verwendete Schnittwerte („Stand von damals“). Sie gehen beim Rechnen vor der aktuellen Tabelle,
/// damit spätere Änderungen in KA11 die Kalkulation nicht still ändern; null = aktuelle Tabelle.
/// </param>
/// <param name="Technologie">Kennung der Technologie; gespeicherte Details ohne Angabe sind Drehen (Altformat).</param>
/// <param name="Regelwerk">Version der Formeln beim letzten Übernehmen; Altformat: Regelwerk 2 des Drehens.</param>
/// <param name="Richtwertstand">Wie <paramref name="Schnittwertstand"/> für die Richtwerttabellen der Technologie.</param>
public sealed record Detailauftrag(
    Detailkopf Kopf,
    IReadOnlyList<Aufspannung> Aufspannungen,
    IReadOnlyList<Schnittwert>? Schnittwertstand = null,
    string Technologie = Detailtechnologien.Altbestand,
    int Regelwerk = Drehtechnologie.Formelstand,
    IReadOnlyList<Richtwertzeile>? Richtwertstand = null);

/// <summary>
/// Vorgaben des Arbeitsplatzes für die Detailkalkulation; leer = Standard. Der Kopf der Detailkalkulation übersteuert sie.
/// </summary>
/// <param name="VerteilzeitProzent">Verteilzeitzuschlag zv in %.</param>
/// <param name="GrundruestzeitMin">Grundrüsten je Los in min.</param>
/// <param name="RuestzeitJeWerkzeugMin">Rüsten je Werkzeug in min.</param>
/// <param name="WerkstueckwechselS">Werkstückwechsel je Stück in s (für Aufspannungen ohne eigenen Wert).</param>
/// <param name="NebenzeitJeSchnittS">Nebenzeit je Schnitt in s.</param>
/// <param name="Kalibrierfaktor">Faktor auf die Hauptzeit th (Ist/Soll aus der Nachkalkulation), Standard 1.</param>
public sealed record Arbeitsplatzvorgaben(
    decimal? VerteilzeitProzent = null,
    decimal? GrundruestzeitMin = null,
    decimal? RuestzeitJeWerkzeugMin = null,
    decimal? WerkstueckwechselS = null,
    decimal? NebenzeitJeSchnittS = null,
    decimal? Kalibrierfaktor = null)
{
    public static Arbeitsplatzvorgaben Keine { get; } = new();
}

/// <summary>Maschinenparameter des Arbeitsplatzes; fehlende Werte schränken nicht ein bzw. nehmen Vorgaben.</summary>
/// <param name="DrehzahlMax">Höchstdrehzahl n max in 1/min.</param>
/// <param name="LeistungKw">Antriebsleistung in kW.</param>
/// <param name="WerkzeugwechselS">Span-zu-Span-Zeit je Werkzeugwechsel in s.</param>
/// <param name="Herkunft">z. B. "Arbeitsplatz 2101"; null = keine Maschine gewählt.</param>
/// <param name="Vorgaben">Zeitvorgaben des Arbeitsplatzes; null = keine.</param>
/// <param name="Technologien">Kennungen der Technologien des Arbeitsplatzes, erste = Haupttechnologie; null oder leer = unbekannt.</param>
/// <param name="VorschubMaxMmMin">Größte Vorschubgeschwindigkeit in mm/min.</param>
/// <param name="Arbeitsraum">Verfahrwege und Vakuumplatte; null = nicht gepflegt (keine Prüfung).</param>
public sealed record Maschinendaten(int? DrehzahlMax, decimal? LeistungKw, decimal? WerkzeugwechselS, string? Herkunft, Arbeitsplatzvorgaben? Vorgaben = null, IReadOnlyList<string>? Technologien = null,
    int? VorschubMaxMmMin = null, Arbeitsraum? Arbeitsraum = null)
{
    /// <summary>Ohne Arbeitsplatz: keine Grenzen, Wechselzeit aus <see cref="Detailrechner.StandardWerkzeugwechselS"/>.</summary>
    public static Maschinendaten Keine { get; } = new(null, null, null, null);
}

/// <summary>Arbeitsraum einer Fräs- oder Bohrmaschine in mm; fehlende Maße werden nicht geprüft.</summary>
public sealed record Arbeitsraum(int? XMm = null, int? YMm = null, int? ZMm = null, int? VakuumLaengeMm = null, int? VakuumBreiteMm = null);

/// <summary>Wirksamer Wert einer Vorgabe mit Herkunft („Eingabe“, „Arbeitsplatz 2101“, „Standard“); Wert null = fehlt.</summary>
/// <param name="Feld">JSON-Name im Kopf bzw. der Aufspannung, z. B. "verteilzeitProzent", "werkstueckwechselS", "kalibrierfaktor".</param>
/// <param name="VorgabeWert">Was ohne Eingabe gilt (Arbeitsplatz, Richtwert der Technologie oder Standard).</param>
/// <param name="VorgabeHerkunft">Woher <paramref name="VorgabeWert"/> kommt.</param>
public sealed record Vorgabewert(string Feld, decimal? Wert, string Herkunft, decimal? VorgabeWert = null, string? VorgabeHerkunft = null);

/// <summary>Schnittwert, der sich seit dem Übernehmen in der Tabelle geändert hat.</summary>
/// <param name="Text">z. B. "P3/HM Drehen Schruppen: vc 150 → 170 m/min".</param>
public sealed record Schnittwertaenderung(string Werkstoffgruppe, string Bearbeitung, string Schneidstoff, string Text);

public enum Schwere
{
    Warnung,
    Fehler,
}

/// <summary>Hinweis zur Rechnung. Warnungen blockieren nicht; Fehler machen das Element nicht rechenbar.</summary>
/// <param name="Position">Element (ab 1); null für den Kopf oder die Summe.</param>
/// <param name="Parameter">Betroffenes Feld, falls eindeutig.</param>
/// <param name="Aufspannung">Aufspannung (ab 1), wenn die Meldung sie betrifft (z. B. Werkstückwechsel fehlt).</param>
public sealed record Meldung(Schwere Schwere, string Text, int? Position = null, string? Parameter = null, int? Aufspannung = null);

/// <summary>Was ein Elementtyp rechnet: Hauptzeit, Anzahl Schnitte (je Schnitt Nebenzeit) und Rüstanteil.</summary>
/// <param name="ThMin">Hauptzeit je Stück.</param>
/// <param name="Schnitte">Schnitte bzw. Positionen; jeder kostet die Nebenzeit je Schnitt.</param>
/// <param name="TnZusatzMin">Weitere Nebenzeit je Stück (z. B. Planzeitbaustein).</param>
/// <param name="TrAnteilMin">Anteil an der Rüstzeit je Los.</param>
/// <param name="PersonenanteilTh">Personen während der Hauptzeit: 1 = eine Person, 0 = mannlos (z. B. Presszyklus), 2 = zwei Personen.</param>
/// <param name="Teiler">Teile, die sich th und tn teilen (z. B. Planfräsen des ganzen Zuschnitts); 1 = je Teil.</param>
/// <param name="Teilerart">Klartext zum Teiler für den Rechenweg, z. B. „Teile je Zuschnitt“.</param>
public sealed record Elementzeiten(decimal ThMin, int Schnitte, decimal TnZusatzMin = 0m, decimal TrAnteilMin = 0m, decimal PersonenanteilTh = 1m, int Teiler = 1, string? Teilerart = null);

/// <summary>Ergebnis eines Elements mit Rechenweg. <paramref name="Position"/> zählt über alle Aufspannungen ab 1.</summary>
public sealed record Elementergebnis(
    int Position,
    int Aufspannung,
    string Typ,
    string Kuerzel,
    string Bezeichnung,
    string? Werkzeug,
    decimal ThMin,
    decimal TnMin,
    decimal TrAnteilMin,
    int Schnitte,
    bool Rechenbar,
    IReadOnlyList<string> Rechenweg,
    IReadOnlyList<Meldung> Meldungen,
    decimal PersonenanteilTh = 1m);

/// <summary>Summen einer Aufspannung.</summary>
public sealed record Aufspannungsergebnis(int Nummer, string Bezeichnung, decimal WerkstueckwechselMin, decimal RuestzeitMin, decimal ThMin, decimal TnMin);

/// <summary>Ergebnis der Detailkalkulation: Summen, te und tr für den Arbeitsgang.</summary>
/// <param name="ThMin">Summe Hauptzeit je Stück (mit Kalibrierfaktor des Arbeitsplatzes).</param>
/// <param name="TnMin">Summe Nebenzeit je Stück einschließlich Werkzeug- und Werkstückwechsel.</param>
/// <param name="Werkzeugwechsel">Wechsel je Stück (Reihenfolge der Elemente, zyklisch).</param>
/// <param name="TeMin">Stückzeit te = (th + tn) · (1 + zv), auf 0,01 min gerundet.</param>
/// <param name="TrMin">Rüstzeit tr je Los, auf 0,01 min gerundet.</param>
/// <param name="Rechenbar">Kein Element und kein Kopffeld mit Fehler: te/tr dürfen übernommen werden.</param>
/// <param name="Regelwerk">Version der Formeln (<see cref="IDetailtechnologie.Regelwerk"/>).</param>
/// <param name="Vorgaben">Wirksame Vorgaben (zv, Rüsten, Nebenzeit, Werkstückwechsel, Kalibrierfaktor) mit Herkunft.</param>
/// <param name="VerwendeteSchnittwerte">Schnittwerte, die die Rechnung benutzt hat (beim Übernehmen als Stand festhalten).</param>
/// <param name="GeaenderteSchnittwerte">Werte aus dem Stand, die in der aktuellen Tabelle anders sind („neu rechnen?“).</param>
/// <param name="Technologie">Kennung der Technologie, mit der gerechnet wurde.</param>
/// <param name="MaschinenzeitMin">Belegung der Maschine je Stück (= te).</param>
/// <param name="PersonenzeitMin">Zeit der Person(en) je Stück; kleiner als die Maschinenzeit bei mannlosem Lauf.</param>
/// <param name="Bedienanteil">Personenzeit / Maschinenzeit für den Arbeitsgang; null = die Technologie trennt nicht, der Bedienanteil des Arbeitsgangs bleibt.</param>
/// <param name="VerwendeteRichtwerte">Zeilen der Richtwerttabellen, die die Rechnung benutzt hat (Stand beim Übernehmen).</param>
/// <param name="GeaenderteRichtwerte">Zeilen aus dem Stand, die in der aktuellen Tabelle anders sind, als Klartext.</param>
public sealed record Detailergebnis(
    IReadOnlyList<Aufspannungsergebnis> Aufspannungen,
    IReadOnlyList<Elementergebnis> Elemente,
    decimal ThMin,
    decimal TnMin,
    int Werkzeugwechsel,
    decimal WerkzeugwechselMin,
    decimal WerkstueckwechselMin,
    int Werkzeuge,
    decimal TeMin,
    decimal TrMin,
    bool Rechenbar,
    IReadOnlyList<string> Rechenweg,
    IReadOnlyList<Meldung> Meldungen,
    Maschinendaten Maschine,
    int Regelwerk,
    IReadOnlyList<Vorgabewert> Vorgaben,
    IReadOnlyList<Schnittwert> VerwendeteSchnittwerte,
    IReadOnlyList<Schnittwertaenderung> GeaenderteSchnittwerte,
    string Technologie,
    decimal MaschinenzeitMin,
    decimal PersonenzeitMin,
    decimal? Bedienanteil,
    IReadOnlyList<Richtwertzeile> VerwendeteRichtwerte,
    IReadOnlyList<string> GeaenderteRichtwerte);

/// <summary>Beschreibung eines Elementtyps für die Oberfläche (Auswahl und generische Maske); <paramref name="Gruppe"/> gliedert die Auswahl.</summary>
public sealed record Elementtypinfo(string Typ, string Kuerzel, string Bezeichnung, string Gruppe, IReadOnlyList<Parameterdefinition> Parameter);
