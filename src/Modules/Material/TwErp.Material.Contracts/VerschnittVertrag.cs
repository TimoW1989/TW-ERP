namespace TwErp.Material.Contracts;

/// <summary>Zuschnitte eines Maßes. Alle Maße in mm mit höchstens einer Nachkommastelle.</summary>
/// <param name="Kennung">Herkunft des Teils (Zeile, später Beleg und Position); jedes Teil im Plan trägt sie weiter.</param>
/// <param name="Drehen">Darf um 90° gedreht auf der Platte liegen.</param>
public sealed record Verschnittteil(string Kennung, decimal LaengeMm, decimal BreiteMm, int Menge, bool Drehen = true);

/// <param name="BesaeumrandMm">Rand je Seite, der vor dem ersten Zuschnitt abgesägt wird (die Fuge liegt darin).</param>
/// <param name="Anzahl">So viele Platten gibt es; null = beliebig viele.</param>
public sealed record Verschnittplatte(decimal LaengeMm, decimal BreiteMm, decimal BesaeumrandMm = 0m, int? Anzahl = null);

/// <summary>Grenzen der Säge in der Fläche; was fehlt, wird nicht geprüft.</summary>
/// <param name="SchnittlaengeMm">Längster Schnitt.</param>
/// <param name="AnschlagMm">Größtes Maß, das sich am Anschlag einstellen lässt.</param>
/// <param name="TeilMinMm">Schmalstes Teil.</param>
/// <param name="Schnittstufen">Wie oft die Schnittrichtung wechselt, plus eins (Längs-, Quer-, Nachschnitt = 3).</param>
public sealed record Verschnittgrenzen(decimal? SchnittlaengeMm = null, decimal? AnschlagMm = null, decimal? TeilMinMm = null, int? Schnittstufen = null);

/// <param name="RestKurzMm">Ein Rest ist verwertbar, wenn seine kurze Kante mindestens so lang ist und die lange mindestens <paramref name="RestLangMm"/>.</param>
public sealed record Verschnittauftrag(IReadOnlyList<Verschnittteil> Teile, Verschnittplatte Platte, decimal FugeMm, decimal RestKurzMm, decimal RestLangMm, Verschnittgrenzen? Grenzen = null);

/// <summary>Teil auf der Platte. X und Länge laufen entlang der Plattenlänge, Y und Breite entlang der Plattenbreite, Ursprung an der rohen Plattenecke.</summary>
public sealed record Planteil(int Nr, string Kennung, decimal X, decimal Y, decimal Laenge, decimal Breite, bool Gedreht);

public sealed record Planrest(int Nr, decimal X, decimal Y, decimal Laenge, decimal Breite, bool Verwertbar);

/// <summary>Besaeumen: Rand absägen. Quer: über die Plattenbreite. Laengs: entlang der Plattenlänge.</summary>
public enum Schnittart
{
    Besaeumen,
    Quer,
    Laengs,
}

/// <summary>
/// Ein durchgehender Schnitt. Er teilt das Stück <paramref name="Stueck"/> von Kante zu Kante: Das Maß am Anschlag ergibt
/// <paramref name="Ergebnis"/>, was hinter der Fuge bleibt, heißt weiter wie das Stück.
/// </summary>
/// <param name="Stufe">0 = Besäumen, danach steigt sie mit jeder Drehung.</param>
/// <param name="Stueck">„Platte“ oder „Streifen 3“.</param>
/// <param name="Ergebnis">„Teil 4“, „Streifen 3“ oder „Rand“.</param>
/// <param name="X">Lage des Schnitts: Kante des abgetrennten Stücks, an der die Fuge beginnt.</param>
/// <param name="LaengeMm">Länge des Schnitts.</param>
public sealed record Planschnitt(int Nr, int Stufe, Schnittart Art, string Stueck, decimal AnschlagMm, decimal LaengeMm, string Ergebnis, decimal X, decimal Y);

/// <summary>Flächen in mm²: Teile + Reste + Abfall = Einsatz.</summary>
/// <param name="Reste">Nur verwertbare Reste.</param>
/// <param name="Abfall">Fugen, Besäumrand und zu kleine Reste.</param>
/// <param name="Fugen">Anteil der Fugen am Abfall.</param>
public sealed record Flaechenbilanz(decimal Einsatz, decimal Teile, decimal Reste, decimal Abfall, decimal Fugen);

/// <summary>Eine Aufteilung und wie viele Platten so gesägt werden.</summary>
/// <param name="Name">A, B, C …</param>
/// <param name="LuftLaengeMm">Was hinter dem letzten Teil in Plattenlänge übrig ist, entsprechend in der Breite; nahe 0 heißt: passt nur ganz genau.</param>
public sealed record Plattenplan(string Name, int Anzahl, IReadOnlyList<Planteil> Teile, IReadOnlyList<Planrest> Reste, IReadOnlyList<Planschnitt> Schnitte,
    Flaechenbilanz Flaechen, int Schnittstufen, int Anschlagwechsel, decimal LuftLaengeMm, decimal LuftBreiteMm);

/// <summary>Größte Stückzahl je Platte, wenn nur ein Maß gesägt wird.</summary>
/// <param name="Hoechstens">Mit gemischter Ausrichtung.</param>
/// <param name="Gerade">Alle Teile längs zur Platte.</param>
/// <param name="Gedreht">Alle um 90° gedreht; 0, wenn Drehen nicht erlaubt ist.</param>
/// <param name="Bewiesen">Vollständig gesucht: mehr geht innerhalb der Schnittstufen nicht.</param>
public sealed record Stueckzahl(int Hoechstens, int Gerade, int Gedreht, bool Bewiesen);

/// <param name="Hindernis">Warum aus dieser Platte nichts geht; dann ist alles andere leer.</param>
/// <param name="Mindestplatten">Weniger Platten sind rechnerisch ausgeschlossen.</param>
/// <param name="Bestmoeglich">Alles gedeckt, und mit weniger Platten geht es nachweislich nicht.</param>
/// <param name="Fehlmenge">Teile, für die die vorhandene Zahl an Platten nicht reicht.</param>
/// <param name="JePlatte">Nur bei einem einzigen Maß.</param>
public sealed record Verschnittergebnis(string? Hindernis, IReadOnlyList<Plattenplan> Plaene, int Platten, int Mindestplatten, bool Bestmoeglich, int Fehlmenge,
    int Schnitte, Flaechenbilanz Flaechen, Stueckzahl? JePlatte);

/// <summary>
/// Verschnittplan für eine Plattensäge: nur durchgehende Schnitte von Kante zu Kante. Reine Rechnung ohne Datenbank; gleiche Eingabe ergibt auf jedem Rechner
/// denselben Plan, weil Rechenschritte begrenzt sind und nicht die Zeit.
/// </summary>
public interface IVerschnittrechner
{
    /// <summary>Feldfehler (<c>teile[0].laengeMm</c>, <c>fugeMm</c> …); leer = <see cref="Rechnen"/> darf laufen.</summary>
    IReadOnlyDictionary<string, string> Pruefen(Verschnittauftrag auftrag);

    /// <exception cref="ArgumentException">Der Auftrag besteht <see cref="Pruefen"/> nicht.</exception>
    Verschnittergebnis Rechnen(Verschnittauftrag auftrag, CancellationToken ct = default);
}

/// <summary>Vorgaben des Mandanten für Zuschnitte (OMB2).</summary>
/// <param name="FugeMm">Schnittfuge bis einschließlich <paramref name="FugeGrenzdickeMm"/>, darüber <paramref name="FugeDickMm"/>.</param>
/// <param name="FesteFugeMm">Gilt statt der Staffel; null = Staffel.</param>
/// <param name="HobelzugabeMm">Mindestzugabe der Dicke insgesamt, wenn beide Seiten gehobelt werden.</param>
/// <param name="AufmassMm">Aufmaß je Seite in Länge und Breite für Fertigteile; null = im Rechner fragen.</param>
/// <param name="TeileabstandMm">Abstand der Fertigteile in einem gemeinsamen Zuschnitt; null = im Rechner fragen.</param>
public sealed record Zuschnittvorgaben(decimal FugeMm, decimal FugeGrenzdickeMm, decimal FugeDickMm, decimal? FesteFugeMm, decimal RestKurzMm, decimal RestLangMm,
    decimal BesaeumrandMm, decimal HobelzugabeMm, decimal? AufmassMm, decimal? TeileabstandMm, bool Drehen);

public interface IZuschnittvorgaben
{
    Task<Zuschnittvorgaben> LesenAsync(CancellationToken ct = default);
}
