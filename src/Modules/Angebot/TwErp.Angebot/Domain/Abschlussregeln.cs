using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Domain;

/// <param name="TextPflicht">Ohne Freitext sagt der Grund nichts.</param>
public sealed record Absagegrund(string Schluessel, string Text, bool TextPflicht = false);

/// <summary>Antwort des Kunden auf eine Position.</summary>
public enum Positionsantwort
{
    Bestellt,
    Abgesagt,
}

public enum Bestellart
{
    Schriftlich,

    /// <summary>Am Telefon, ohne Bestellnummer; dann mit Namen.</summary>
    Telefonisch,
}

/// <summary>Angebotene Menge mit ihrem Preis.</summary>
public sealed record Annahmestufe(decimal Menge, string Einheit, decimal Preis, int Preiseinheit);

/// <summary>Position, wie sie angeboten ist.</summary>
/// <param name="Bezug">Hauptposition einer Alternative oder Wunschposition, Teil der Einmalkosten.</param>
/// <param name="Stufen">Mengenzeilen; leer bei Text.</param>
/// <param name="Bestellt">Steht schon in einer früheren Bestellung zu diesem Angebot.</param>
public sealed record Angebotsposten(Guid Id, int Nummer, bool Einmalkosten, Zaehlweise Zaehlweise, Guid? Bezug, IReadOnlyList<Annahmestufe> Stufen, bool Bestellt = false);

/// <summary>Bestellte Position.</summary>
/// <param name="Menge">Darf bei nur einer angebotenen Menge fehlen.</param>
public sealed record Bestellwunsch(int Position, decimal? Menge = null);

/// <param name="Stufe">Erreichte Mengenzeile; ihr Preis gilt.</param>
/// <param name="Hinweis">Menge zwischen zwei Staffeln.</param>
public sealed record Bestellposten(Guid Id, int Nummer, decimal Menge, Annahmestufe Stufe, decimal Wert, string? Hinweis);

/// <param name="NichtBestellt">Positionen mit Menge, die der Kunde nicht will; ohne die abgewählten einer bestellten Gruppe.</param>
/// <param name="Vollstaendig">Jede Gruppe ist bestellt; Wunschpositionen zählen nicht.</param>
/// <param name="Fehler">Je Positionsnummer, 0 = zur ganzen Bestellung.</param>
public sealed record Annahmebefund(IReadOnlyList<Bestellposten> Bestellt, IReadOnlyList<Guid> NichtBestellt, bool Vollstaendig, IReadOnlyDictionary<int, string> Fehler)
{
    public decimal Wert => Bestellt.Sum(b => b.Wert);
}

/// <summary>Annahme und Absage ohne Datenbank.</summary>
public static class Abschlussregeln
{
    public const string Sonstiges = "Sonstiges";

    /// <summary>Dieselben Schlüssel wie beim Abschluss der Anfrage (KA22), damit die Auswertung beides zusammenzählt.</summary>
    public static IReadOnlyList<Absagegrund> Absagegruende { get; } =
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

    public static string Grundtext(string schluessel) => Absagegruende.FirstOrDefault(g => g.Schluessel == schluessel)?.Text ?? schluessel;

    /// <summary>Feldfehler zu Grund und Text; leer = in Ordnung.</summary>
    public static Dictionary<string, string> Grundfehler(string? grund, string? text)
    {
        var fehler = new Dictionary<string, string>();
        if (Absagegruende.FirstOrDefault(g => g.Schluessel == grund) is not { } g)
        {
            fehler["grund"] = "Bitte den Grund wählen.";
        }
        else if (g.TextPflicht && Angebotsregeln.Leer(text) is null)
        {
            fehler["text"] = "Bitte kurz beschreiben.";
        }
        if (Angebotsregeln.Leer(text)?.Length > Angebotsregeln.GrundMaxLaenge)
        {
            fehler["text"] = $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.";
        }
        return fehler;
    }

    /// <summary>Großschrift ohne Leer- und Trennzeichen: „4500-123 / a“ und „4500123A“ sind dieselbe Bestellung.</summary>
    public static string? Bestellschluessel(string? nummer) => nummer is null ? null : new string([.. nummer.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]) is { Length: > 0 } s ? s : null;

    /// <summary>
    /// Ordnet jeder bestellten Position ihre Mengenzeile zu. Zwischen zwei Staffeln gilt der Preis der erreichten, unter der kleinsten gibt es keinen. Je Gruppe aus Hauptposition und Alternativen
    /// geht genau eine. Einmalkosten folgen ihrem Teil. Was eine frühere Bestellung schon enthält, lässt sich nicht noch einmal bestellen, auch nicht seine Alternative.
    /// </summary>
    public static Annahmebefund Annahme(IReadOnlyList<Angebotsposten> angebot, IReadOnlyList<Bestellwunsch> wuensche)
    {
        ArgumentNullException.ThrowIfNull(angebot);
        ArgumentNullException.ThrowIfNull(wuensche);
        var fehler = new Dictionary<int, string>();
        var mitPreis = angebot.Where(p => p.Stufen.Count > 0).ToList();
        var teile = mitPreis.ToDictionary(p => p.Id);
        bool Folgt(Angebotsposten p) => p is { Einmalkosten: true, Bezug: { } b } && b != p.Id && teile.ContainsKey(b);
        Guid Gruppe(Angebotsposten p) => p.Zaehlweise == Zaehlweise.Alternative && p.Bezug is { } b && teile.ContainsKey(b) ? b : p.Id;
        var vergeben = mitPreis.Where(p => p.Bestellt && !Folgt(p)).GroupBy(Gruppe).ToDictionary(g => g.Key, g => g.First().Nummer);
        var bestellt = new Dictionary<Guid, Bestellposten>();
        foreach (var w in wuensche)
        {
            if (mitPreis.Find(p => p.Nummer == w.Position) is not { } p)
            {
                fehler[w.Position] = $"Position {w.Position} gibt es im Angebot nicht, oder sie hat keinen Preis.";
            }
            else if (Folgt(p))
            {
                fehler[w.Position] = $"Die Einmalkosten gehören zu Position {teile[p.Bezug!.Value].Nummer} und kommen mit ihr.";
            }
            else if (vergeben.TryGetValue(Gruppe(p), out var frueher))
            {
                fehler[w.Position] = frueher == p.Nummer ? $"Position {p.Nummer} ist schon bestellt." : $"Position {frueher} ist schon bestellt; Position {p.Nummer} ist dazu die Alternative.";
            }
            else if (bestellt.ContainsKey(p.Id))
            {
                fehler[w.Position] = "Die Position kommt zweimal vor.";
            }
            else if (Posten(p, w.Menge, out var meldung) is { } posten)
            {
                bestellt[p.Id] = posten;
            }
            else
            {
                fehler[w.Position] = meldung!;
            }
        }
        foreach (var gruppe in mitPreis.Where(p => !Folgt(p)).GroupBy(Gruppe))
        {
            foreach (var zuviel in gruppe.Where(p => bestellt.ContainsKey(p.Id)).Skip(1))
            {
                fehler.TryAdd(zuviel.Nummer, $"Von Position {string.Join(" und ", gruppe.Select(p => p.Nummer))} geht nur eine, sie sind Alternativen.");
            }
        }
        if (bestellt.Count == 0 && fehler.Count == 0)
        {
            fehler[0] = "Bitte mindestens eine Position bestellen; will der Kunde nichts, ist es eine Absage.";
        }
        foreach (var e in mitPreis.Where(e => Folgt(e) && !e.Bestellt && bestellt.ContainsKey(e.Bezug!.Value)))
        {
            bestellt[e.Id] = Posten(e, e.Stufen[0].Menge, out _)!;
        }
        // Eine Gruppe steht für ihre Hauptposition.
        var offen = mitPreis.Where(p => p.Zaehlweise == Zaehlweise.Normal && !Folgt(p) && !vergeben.ContainsKey(p.Id) && !bestellt.ContainsKey(p.Id) && !mitPreis.Exists(a => a.Zaehlweise == Zaehlweise.Alternative && a.Bezug == p.Id && bestellt.ContainsKey(a.Id))).ToList();
        return new([.. bestellt.Values.OrderBy(b => b.Nummer)], [.. offen.Select(p => p.Id)], offen.Count == 0, fehler);
    }

    private static Bestellposten? Posten(Angebotsposten p, decimal? menge, out string? meldung)
    {
        var stufen = p.Stufen.OrderBy(s => s.Menge).ToList();
        var einheit = Einheiten.Anzeige(stufen[0].Einheit);
        meldung = menge is null && stufen.Count > 1 ? "Bitte die bestellte Menge wählen."
            : menge is { } zahl && Angebotsregeln.Mengenfehler(zahl, stufen[0].Einheit) is { } falsch ? zahl <= 0 ? "Die Menge muss größer 0 sein." : falsch
            : p.Einmalkosten && menge is { } m && m != stufen[0].Menge ? "Einmalkosten lassen sich nur ganz bestellen."
            : menge < stufen[0].Menge ? $"Unter {Angebotstext.Zahl(stufen[0].Menge)} {einheit} gibt es keinen Preis. Die Menge nachkalkulieren lassen und in einer neuen Version anbieten."
            : null;
        if (meldung is not null)
        {
            return null;
        }
        var ist = menge ?? stufen[0].Menge;
        var stufe = stufen.Last(s => s.Menge <= ist);
        return new(p.Id, p.Nummer, ist, stufe, Preisrechnung.Positionswert(stufe.Preis, ist, stufe.Preiseinheit),
            stufe.Menge == ist ? null : $"{Angebotstext.Zahl(ist)} {einheit} waren nicht angeboten; es gilt der Preis ab {Angebotstext.Zahl(stufe.Menge)} {einheit}.");
    }
}

/// <summary>Wann bei einem versendeten Angebot nachzufassen ist.</summary>
public static class Nachfassregel
{
    /// <summary>Ab Werk, in Arbeitstagen (entschieden 23.12.2026).</summary>
    public const int NachVersand = 7;
    public const int VorAblauf = 3;

    public const string Nachfassen = "nachfassen";
    public const string Ablauf = "ablauf";

    /// <param name="termin">Vereinbarter oder nach dem Versand errechneter Tag; null = keiner offen.</param>
    /// <param name="ablaufAb">Ab hier läuft das Angebot bald ab.</param>
    /// <param name="zuletzt">Tag der letzten Notiz.</param>
    /// <returns>Anlass und Tag der fälligen Aufgabe; null = heute ist nichts zu tun.</returns>
    public static (string Anlass, DateOnly Tag)? Faellig(DateOnly heute, DateOnly? termin, DateOnly? ablaufAb, DateOnly? zuletzt) =>
        termin is { } t && t <= heute ? (Nachfassen, t)
        : ablaufAb is { } ab && ab <= heute && !(zuletzt >= ab) ? (Ablauf, ab)
        : null;
}
