namespace TwErp.Material.Contracts;

/// <summary>Zuschnitte eines Maßes. Alle Maße in mm mit höchstens einer Nachkommastelle.</summary>
/// <param name="Kennung">Herkunft des Teils (Zeile, später Beleg und Position); jedes Teil im Plan trägt sie weiter.</param>
/// <param name="Drehen">Darf um 90° gedreht auf der Platte liegen.</param>
public sealed record Verschnittteil(string Kennung, decimal LaengeMm, decimal BreiteMm, int Menge, bool Drehen = true);

/// <param name="BesaeumrandMm">Rand je Seite: So viel fällt beim Besäumen insgesamt weg, die Schnittfuge eingeschlossen.</param>
/// <param name="Anzahl">So viele Platten gibt es; null = beliebig viele.</param>
public sealed record Verschnittplatte(decimal LaengeMm, decimal BreiteMm, decimal BesaeumrandMm = 0m, int? Anzahl = null);

/// <summary>Grenzen der Säge in der Fläche; was fehlt, wird nicht geprüft.</summary>
/// <param name="SchnittlaengeMm">Längster Schnitt.</param>
/// <param name="AnschlagMm">Größtes Maß, das sich am Anschlag einstellen lässt.</param>
/// <param name="TeilMinMm">Schmalstes Teil.</param>
/// <param name="Schnittstufen">Wie oft die Schnittrichtung wechselt, plus eins (Längs-, Quer-, Nachschnitt = 3).</param>
/// <param name="KlemmrandMm">So breit muss das Stück mindestens sein, das der Spanner beim Schnitt hält. Es darf ein gutes Teil, eine Lagerplatte oder ein Rest sein.</param>
public sealed record Verschnittgrenzen(decimal? SchnittlaengeMm = null, decimal? AnschlagMm = null, decimal? TeilMinMm = null, int? Schnittstufen = null, decimal? KlemmrandMm = null);

/// <param name="RestKurzMm">Ein Rest ist verwertbar, wenn seine kurze Kante mindestens so lang ist und die lange mindestens <paramref name="RestLangMm"/>.</param>
/// <param name="Lagerplatten">
/// Formate, mit denen freier Platz gefüllt wird, je Eintrag mit eigener Kennung; die Menge ist die Höchstzahl. Sie verdrängen kein Teil und kosten nie eine weitere Platte.
/// </param>
public sealed record Verschnittauftrag(IReadOnlyList<Verschnittteil> Teile, Verschnittplatte Platte, decimal FugeMm, decimal RestKurzMm, decimal RestLangMm, Verschnittgrenzen? Grenzen = null,
    IReadOnlyList<Verschnittteil>? Lagerplatten = null);

/// <summary>Teil auf der Platte. X und Länge laufen entlang der Plattenlänge, Y und Breite entlang der Plattenbreite, Ursprung an der rohen Plattenecke.</summary>
/// <param name="Lager">Eine Lagerplatte zum Auffüllen, kein bestelltes Teil.</param>
public sealed record Planteil(int Nr, string Kennung, decimal X, decimal Y, decimal Laenge, decimal Breite, bool Gedreht, bool Lager = false);

/// <summary>X, Y, Länge und Breite gelten ohne Besäumrand, danach richtet sich auch, ob der Rest verwertbar ist.</summary>
/// <param name="RohLaenge">Mit dem Rand, der noch daran ist: Ein Rest aus der ersten Teilung einer langen Pressplatte wird nicht besäumt. Sonst gleich <paramref name="Laenge"/>.</param>
public sealed record Planrest(int Nr, decimal X, decimal Y, decimal Laenge, decimal Breite, bool Verwertbar, decimal RohLaenge, decimal RohBreite);

/// <summary>Zwischenstück, das die Schnittfolge „Streifen 3“ nennt; Lage und Maß ohne Besäumrand.</summary>
public sealed record Planstreifen(int Nr, decimal X, decimal Y, decimal Laenge, decimal Breite);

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
/// <param name="AnschlagMm">Immer das Maß des Stücks, das abfällt; die Fuge fällt zusätzlich weg. Auch beim Besäumen: 10 mm am Anschlag und 5 mm Fuge sind 15 mm Rand.</param>
/// <param name="Stufe">0 = Besäumen, danach steigt sie mit jeder Drehung.</param>
/// <param name="Stueck">Daraus wird geschnitten: „Platte“ oder ein Stück, das ein früherer Schnitt ergeben hat.</param>
/// <param name="Hinten">Was der letzte Schnitt eines Stücks hinter sich lässt; null = dort bleibt <paramref name="Stueck"/> oder nichts.</param>
/// <param name="Ergebnis">„Zuschnitt 4“ (Nummer = Kennung des Teils), „Lagerplatte 301“, „Streifen 3“, „Rand“, „Rest“ oder „Anschnitt“ (nur ein schmaler Span, das Maß ist 0).</param>
/// <param name="X">Lage des Schnitts: Kante des abgetrennten Stücks, an der die Fuge beginnt.</param>
/// <param name="LaengeMm">Länge des Schnitts.</param>
/// <param name="Klemmseite">An dieser Seite der Zeichnung hält der Spanner. Wechselt sie zur nächsten Seite, wird gedreht; wechselt sie auf die andere, gewendet.</param>
/// <param name="HaltMm">So breit ist das Stück hinter dem Schnitt, das der Spanner hält; 0 = dort bleibt nichts.</param>
/// <param name="StueckLaengeMm">Maß des Stücks, wie es vor diesem Schnitt aufliegt, mit dem Rand, den es noch hat; Länge und Breite wie in der Zeichnung.</param>
/// <param name="Lage">Klemmseite beim vorigen Schnitt an diesem Stück oder an dem, aus dem es kommt; null = es liegt zum ersten Mal auf.</param>
public sealed record Planschnitt(int Nr, int Stufe, Schnittart Art, string Stueck, decimal AnschlagMm, decimal LaengeMm, string Ergebnis, decimal X, decimal Y, decimal HaltMm, Klemmseite Klemmseite,
    decimal StueckLaengeMm, decimal StueckBreiteMm, Klemmseite? Lage = null, string? Hinten = null);

public enum Klemmseite
{
    Rechts,
    Unten,
    Links,
    Oben,
}

/// <summary>Wo der Spanner beim Schneiden eines Stücks greift: immer am Ende in Vorschubrichtung, also rechts (Querschnitte) oder unten (Längsschnitte).</summary>
/// <param name="Stufe">Schnittstufe; mit jeder neuen Stufe wird um 90° gedreht und an einer anderen Seite geklemmt.</param>
/// <param name="Stueck">„Platte“ oder „Streifen 3“.</param>
/// <param name="Art">Quer: der Spanner sitzt rechts. Laengs: unten.</param>
/// <param name="X">Lage und Größe der Fläche unter dem Spanner; so breit wie der Klemmrand.</param>
public sealed record Planklemmung(int Stufe, string Stueck, Schnittart Art, decimal X, decimal Y, decimal Laenge, decimal Breite);

/// <summary>Flächen in mm²: Teile + Lager + Reste + Abfall = Einsatz.</summary>
/// <param name="Teile">Nur bestellte Teile.</param>
/// <param name="Reste">Nur verwertbare Reste.</param>
/// <param name="Abfall">Fugen, Besäumrand und zu kleine Reste.</param>
/// <param name="Fugen">Anteil der Fugen am Abfall, ohne die im Besäumrand.</param>
/// <param name="Lager">Lagerplatten; sie sind kein Abfall.</param>
/// <param name="Rand">Anteil des Besäumrands am Abfall.</param>
public sealed record Flaechenbilanz(decimal Einsatz, decimal Teile, decimal Reste, decimal Abfall, decimal Fugen, decimal Lager = 0m, decimal Rand = 0m);

/// <summary>Eine Aufteilung und wie viele Platten so gesägt werden.</summary>
/// <param name="Name">A, B, C …</param>
/// <param name="Klemmungen">Leer, solange an der Säge kein Klemmrand gepflegt ist.</param>
/// <param name="Streifen">Alle Zwischenstücke der Schnittfolge, damit die Zeichnung sie nennen kann.</param>
/// <param name="LuftLaengeMm">Um so viel dürfte die Platte in der Länge kürzer sein, entsprechend in der Breite; nahe 0 heißt: passt nur ganz genau.</param>
public sealed record Plattenplan(string Name, int Anzahl, IReadOnlyList<Planteil> Teile, IReadOnlyList<Planrest> Reste, IReadOnlyList<Planschnitt> Schnitte,
    Flaechenbilanz Flaechen, int Schnittstufen, int Anschlagwechsel, decimal LuftLaengeMm, decimal LuftBreiteMm, IReadOnlyList<Planklemmung> Klemmungen,
    IReadOnlyList<Planstreifen> Streifen);

/// <summary>Größte Stückzahl je Platte, wenn nur ein Maß gesägt wird.</summary>
/// <param name="Hoechstens">Mit gemischter Ausrichtung.</param>
/// <param name="Gerade">Alle Teile längs zur Platte.</param>
/// <param name="Gedreht">Alle um 90° gedreht; 0, wenn Drehen nicht erlaubt ist.</param>
/// <param name="Bewiesen">Vollständig gesucht: mehr geht innerhalb der Schnittstufen nicht.</param>
/// <param name="OhneSpanner">So viele wären es ohne Platz für den Spanner; null, wenn er bei diesem Maß nie stört.</param>
public sealed record Stueckzahl(int Hoechstens, int Gerade, int Gedreht, bool Bewiesen, int? OhneSpanner = null);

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
/// <param name="BesaeumrandMm">Rand je Seite bei Lagerplatten; Pressplatten haben <paramref name="PressrandMm"/>.</param>
/// <param name="PressrandMm">Rand je Seite bei Pressplatten, solange an der Pressform keiner steht.</param>
/// <param name="KlemmrandMm">So viel braucht der Spanner, solange an der Säge nichts steht oder keine gewählt ist.</param>
/// <param name="AufmassMm">Aufmaß je Seite in Länge und Breite für Fertigteile; null = im Rechner fragen.</param>
/// <param name="TeileabstandMm">Abstand der Fertigteile in einem gemeinsamen Zuschnitt; null = im Rechner fragen.</param>
public sealed record Zuschnittvorgaben(decimal FugeMm, decimal FugeGrenzdickeMm, decimal FugeDickMm, decimal? FesteFugeMm, decimal RestKurzMm, decimal RestLangMm,
    decimal BesaeumrandMm, decimal HobelzugabeMm, decimal? AufmassMm, decimal? TeileabstandMm, bool Drehen, decimal PressrandMm = 15m, decimal KlemmrandMm = 150m);

public interface IZuschnittvorgaben
{
    Task<Zuschnittvorgaben> LesenAsync(CancellationToken ct = default);
}
