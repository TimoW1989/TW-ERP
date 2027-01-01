using TwErp.Druck.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Druck.Domain;

/// <summary>Was auf einer Seite steht. Maße in Punkt (1/72 Zoll) von der linken oberen Ecke; <c>Y</c> eines Textes ist seine Grundlinie.</summary>
internal abstract record Element;

internal sealed record Textelement(double X, double Y, double Groesse, string Text, bool Fett = false, bool Grau = false) : Element;

internal sealed record Linie(double X1, double Y1, double X2, double Y2, double Staerke) : Element;

internal sealed record Logobild(double X, double Y, double Breite, double Hoehe) : Element;

/// <summary>Anklickbare Fläche über einem Text; nur für geprüfte Adressen (<see cref="Verweise"/>).</summary>
internal sealed record Verweis(double X, double Y, double Breite, double Hoehe, string Ziel) : Element;

/// <summary>Großer heller Schriftzug schräg über die Seite, unter allem anderen.</summary>
internal sealed record Aufdruck(string Text) : Element;

/// <summary>
/// Ordnet einen Beleg auf A4-Seiten an (Geschäftsbrief mit Fensteranschrift). Reines Rechnen ohne PDF: So lassen sich Umbruch und Überträge
/// für sich prüfen. Eine Instanz je Beleg.
/// </summary>
internal sealed class Belegaufbau
{
    public const double Seitenbreite = 595.28;
    public const double Seitenhoehe = 841.89;

    private const double Mm = 72 / 25.4;
    private const double Links = 25 * Mm;
    private const double Rechts = Seitenbreite - (20 * Mm);
    private const double Satzbreite = Rechts - Links;

    // Spalten der Positionen, gemessen ab dem linken Rand; Menge, Preis und Wert stehen rechtsbündig. Sie sind so breit, wie der Inhalt es braucht,
    // höchstens aber so breit wie hier; was übrig bleibt, bekommt die Bezeichnung.
    private const double Textspalte = 34;
    private const double MengeBreite = 62;
    private const double PreisBreite = 104;
    private const double BetragBreite = 66;
    private const double Spaltenluft = 4;
    private const double Spaltenabstand = 9;

    private const double Zeile = 12;
    private const double Absatzzeile = 12.5;
    private const double Fusszeile = 8.6;
    private const double Fussluft = 4;

    /// <summary>Bis zu so vielen Zeilen bleibt eine Position zusammen.</summary>
    private const int Zusammen = 8;

    private readonly Beleg _beleg;
    private readonly Briefkopf _kopf;
    private readonly Belegzusatz _zusatz;
    private readonly IReadOnlyDictionary<string, string> _einheiten;
    private readonly List<string> _unbekannt = [];
    private readonly List<string> _hinweise = [];
    private readonly List<List<Element>> _seiten = [];
    private readonly bool _demo;
    private readonly List<(double X, List<string> Zeilen)> _fuss;
    private readonly List<string> _fusszeilen;
    private readonly double _fussOben;
    private readonly double _unten;
    private readonly string _titel;
    private readonly double _textbreite;
    private readonly double _mengeRechts;
    private readonly double _preisRechts;
    private double _y;
    private decimal _laufend;

    private Belegaufbau(Beleg beleg, Briefkopf kopf, IReadOnlyDictionary<string, string> zaehleinheiten, bool demo, Belegzusatz zusatz)
    {
        _zusatz = zusatz;
        _beleg = beleg;
        _kopf = kopf;
        _einheiten = zaehleinheiten;
        _demo = demo;
        _fuss = Spalten([.. kopf.Fuss.Select(Rein)]);
        _fusszeilen = [.. kopf.Fusszeilen.SelectMany(f => Belegsatz.Umbrechen(Rein(f), Schrift.Normal, 7, Satzbreite))];
        var spaltenzeilen = _fuss.Select(f => f.Zeilen.Count).DefaultIfEmpty(0).Max();
        _fussOben = Seitenhoehe - 26 - (Fusszeile * (spaltenzeilen + _fusszeilen.Count)) - (_fusszeilen.Count > 0 ? Fussluft : 0);
        _unten = _fussOben - 24;
        (_mengeRechts, _preisRechts, _textbreite) = Tabellenspalten();
        _titel = $"{Art(beleg.Art, beleg.Sprache)} {Rein(beleg.Nummer)}{(beleg.Version > 1 ? $" – Version {beleg.Version}" : "")}";
    }

    /// <summary>
    /// Spalten so breit, wie ihr Inhalt es braucht: Zuerst bekommt jede ihr längstes Wort (die IBAN soll nicht umbrechen), den Rest teilen sie
    /// nach dem, was ihnen bis zur längsten Zeile fehlt.
    /// </summary>
    private static List<(double X, List<string> Zeilen)> Spalten(IReadOnlyList<string> texte)
    {
        const double abstand = 10;
        const double hoechstens = 130;
        if (texte.Count == 0)
        {
            return [];
        }
        double Breite(IEnumerable<string> stuecke) => stuecke.Select(t => Schrift.Normal.Breite(t, 7) + 0.1).DefaultIfEmpty(0).Max();
        var platz = Satzbreite - (abstand * (texte.Count - 1));
        var mindestens = texte.Select(t => Math.Min(hoechstens, Breite(t.Split('\n', ' ')))).ToList();
        var gewuenscht = texte.Select((t, i) => Math.Max(mindestens[i], Breite(t.Split('\n')))).ToList();
        // Reicht der Platz nicht einmal für die längsten Wörter, schrumpfen alle Spalten gleich und lange Wörter brechen um.
        var enge = Math.Min(1, platz / mindestens.Sum());
        var rest = Math.Max(0, platz - mindestens.Sum());
        var fehlt = Math.Max(1, gewuenscht.Sum() - mindestens.Sum());
        var gleich = Math.Max(0, platz - gewuenscht.Sum()) / texte.Count;
        List<(double X, List<string> Zeilen)> spalten = [];
        var x = Links;
        for (var i = 0; i < texte.Count; i++)
        {
            var breite = (mindestens[i] * enge) + ((gewuenscht[i] - mindestens[i]) * Math.Min(1, rest / fehlt)) + gleich;
            spalten.Add((x, Belegsatz.Umbrechen(texte[i], Schrift.Normal, 7, breite)));
            x += breite + abstand;
        }
        return spalten;
    }

    /// <summary>Lange Beträge, Stückzahlen und Preise bestimmen den Platz rechts; die Lieferzeit soll in eine Zeile passen, darf der Bezeichnung aber nichts Nötiges nehmen.</summary>
    private (double MengeRechts, double PreisRechts, double Text) Tabellenspalten()
    {
        double Breite(IEnumerable<string?> texte, double hoechstens, string kopf) =>
            Math.Min(hoechstens, texte.OfType<string>().Select(t => Schrift.Normal.Breite(t, 9)).Append(Schrift.Fett.Breite(kopf, 8)).Max() + 1);
        var zeilen = _beleg.Positionen.SelectMany(p => p.Mengen.Select(m => (Zeile: Hauptzeile(p, m), Mengenzeile: m))).ToList();
        var menge = Breite(zeilen.SelectMany(z => new[] { z.Zeile.Menge, Mengentext(z.Mengenzeile.Menge) }), MengeBreite, T("Menge", "Quantity"));
        var preis = Breite(zeilen.SelectMany(z => new[] { z.Zeile.Preis, z.Mengenzeile.Stueck is null ? null : Preistext(z.Mengenzeile.Preis) }), PreisBreite, T("Preis", "Price"));
        if (Preisblatt)
        {
            var stufen = _beleg.Positionen.SelectMany(p => p.Preisstufen).ToList();
            var ab = Breite(stufen.Select(Abtext), MengeBreite + 20, T("Menge", "Quantity"));
            var rechts = Satzbreite - Breite(stufen.Select(s => Preistext(s.Preis)), PreisBreite, T("Preis", "Price")) - Spaltenabstand;
            return (rechts, Satzbreite, rechts - ab - Spaltenabstand - Textspalte);
        }
        var betrag = Breite([.. zeilen.Select(z => $"({Belegsatz.Geld(z.Mengenzeile.Wert, _beleg.Waehrung, _beleg.Sprache)})"), .. _beleg.Summe.Select(s => Belegsatz.Geld(s.Betrag, _beleg.Waehrung, _beleg.Sprache) + " ")],
            BetragBreite, T("Betrag", "Amount"));
        var preisRechts = Satzbreite - betrag - Spaltenabstand;
        var mengeRechts = preisRechts - preis - Spaltenabstand;
        var frei = mengeRechts - menge - Spaltenabstand - Textspalte;
        var satz = _zusatz.Lieferzeiten.Values.Select(l => Schrift.Normal.Breite(Lieferzeittext(l), 8) + 1).DefaultIfEmpty(0).Max();
        var mindestens = Satzbreite - Textspalte - MengeBreite - PreisBreite - BetragBreite - (3 * Spaltenluft);
        return (mengeRechts, preisRechts, Math.Max(Math.Min(frei, Satzbreite - Textspalte - Spaltenluft - satz), Math.Min(frei, mindestens)));
    }

    private string Lieferzeittext(string dauer) => $"{T("Lieferzeit", "Lead time")}: {Einzeilig(dauer)}";

    private bool Deutsch => _beleg.Sprache == Belegsprache.De;

    /// <summary>Preisliste: Preise ab einer Menge, keine Beträge.</summary>
    private bool Preisblatt => _beleg.Positionen.Any(p => p.Preisstufen.Count > 0);

    private bool MitSumme => _beleg.Summe.Count > 0;

    private List<Element> Seite => _seiten[^1];

    /// <summary>Unterkante für Positionen; mit Summe bleibt Platz für den Übertrag.</summary>
    private double TabelleUnten => _unten - (MitSumme ? Zeile + 4 : 0);

    public static (IReadOnlyList<IReadOnlyList<Element>> Seiten, string Titel, IReadOnlyList<string> Hinweise) Anordnen(Beleg beleg, Briefkopf kopf, IReadOnlyDictionary<string, string> zaehleinheiten, bool demo, Belegzusatz? zusatz = null)
    {
        var a = new Belegaufbau(beleg, kopf, zaehleinheiten, demo, zusatz ?? Belegzusatz.Leer);
        a.ErsteSeite();
        a.Absaetze(beleg.Kopftext);
        a.Aenderungsblock();
        a.Abweichungsblock();
        a.Positionen();
        a.Schluss();
        a.Seitenfuss();
        if (a._unbekannt.Count > 0)
        {
            a._hinweise.Add($"Die Belegschrift kennt diese Zeichen nicht, im Beleg steht „?“: {string.Join(' ', a._unbekannt.Distinct().Take(10))}");
        }
        return (a._seiten, a._titel, a._hinweise);
    }

    public static string Art(Belegart art, Belegsprache sprache) => (art, sprache) switch
    {
        (Belegart.Angebot, Belegsprache.En) => "Quotation",
        (Belegart.Auftragsbestaetigung, Belegsprache.De) => "Auftragsbestätigung",
        (Belegart.Auftragsbestaetigung, _) => "Order confirmation",
        (Belegart.Lieferschein, Belegsprache.En) => "Delivery note",
        (Belegart.Rechnung, Belegsprache.En) => "Invoice",
        (Belegart.Gutschrift, Belegsprache.En) => "Credit note",
        (Belegart.Bestellung, Belegsprache.En) => "Purchase order",
        (Belegart.Lieferantenanfrage, Belegsprache.De) => "Anfrage",
        (Belegart.Lieferantenanfrage, _) => "Request for quotation",
        (Belegart.Mahnung, Belegsprache.En) => "Payment reminder",
        (Belegart.Preisliste, Belegsprache.En) => "Price list",
        (Belegart.Begleitschein, Belegsprache.En) => "Accompanying document",
        (Belegart.Reklamationsbericht, Belegsprache.De) => "8D-Bericht",
        (Belegart.Reklamationsbericht, _) => "8D report",
        _ => art.ToString(),
    };

    private string Pflichtname(Belegpflicht art) => art switch
    {
        Belegpflicht.Leistungszeitpunkt when _beleg.Art == Belegart.Lieferschein => T("Liefertag", "Delivery date"),
        Belegpflicht.Leistungszeitpunkt => T("Leistung", "Date of supply"),
        _ => T("Zu Rechnung", "For invoice"),
    };

    private string T(string de, string en) => Deutsch ? de : en;

    /// <summary>Text einer Angabe: gesäubert.</summary>
    private string Rein(string? text) => Belegsatz.Saeubern(text, _unbekannt);

    /// <summary>Angabe, die einzeilig gedacht ist: Zeilenumbrüche darin werden Leerzeichen.</summary>
    private string Einzeilig(string? text) => Rein(text).Replace('\n', ' ').Trim();

    /// <summary>Aufdruck und Zeile am oberen Rand; das Kennzeichen „Demobeleg“ geht allem vor, der Zustand steht dann nur in der Zeile.</summary>
    private (string Aufdruck, string Zeile)? Kennzeichen()
    {
        var zustand = _beleg.Zustand switch
        {
            Belegzustand.Entwurf => T("Entwurf", "Draft"),
            Belegzustand.Muster => T("Muster mit erfundenen Daten", "Specimen with fictitious data"),
            _ => null,
        };
        var ungueltig = T(" – kein gültiger Beleg", " – not a valid document");
        return _demo ? (Demobeleg.Wort, Demobeleg.Wort + (zustand is null ? "" : " – " + zustand) + ungueltig)
            : zustand is null ? null
            : (_beleg.Zustand == Belegzustand.Entwurf ? T("ENTWURF", "DRAFT") : T("MUSTER", "SPECIMEN"), zustand + ungueltig);
    }

    private void NeuesBlatt()
    {
        _seiten.Add([]);
        if (Kennzeichen() is not var (aufdruck, zeile))
        {
            return;
        }
        Seite.Add(new Aufdruck(aufdruck));
        Seite.Add(new Textelement((Seitenbreite - Schrift.Fett.Breite(zeile, 9)) / 2, 20, 9, zeile, Fett: true));
    }

    private void ErsteSeite()
    {
        NeuesBlatt();
        var firmenbreite = Satzbreite;
        if (_kopf.Logo is { } logo)
        {
            var faktor = Math.Min(60 * Mm / logo.Breite, 22 * Mm / logo.Hoehe);
            var (b, h) = (logo.Breite * faktor, logo.Hoehe * faktor);
            Seite.Add(new Logobild(Rechts - b, 32, b, h));
            firmenbreite -= (60 * Mm) + 12;
        }
        var y = 44d;
        foreach (var z in Belegsatz.Umbrechen(Einzeilig(_kopf.Firma), Schrift.Fett, 13, firmenbreite))
        {
            Seite.Add(new Textelement(Links, y, 13, z, Fett: true));
            y += 16;
        }
        foreach (var z in Belegsatz.Umbrechen(Rein(_kopf.Kopfzeilen), Schrift.Normal, 8, firmenbreite).Where(z => z.Length > 0))
        {
            Seite.Add(new Textelement(Links, y, 8, z, Grau: true));
            y += 10;
        }

        // Falz- und Lochmarken und das Fensterfeld liegen nach DIN 5008, Form B.
        foreach (var (hoehe, laenge) in new[] { (105d, 5d), (148.5, 7), (210, 5) })
        {
            Seite.Add(new Linie(4 * Mm, hoehe * Mm, (4 + laenge) * Mm, hoehe * Mm, 0.4));
        }
        const double fenster = 80 * Mm;
        if (Einzeilig(_kopf.Absenderzeile) is { Length: > 0 } absender)
        {
            Passend(Links, 60 * Mm, 7, fenster, absender);
            Seite.Add(new Linie(Links, (60 * Mm) + 2.5, Links + fenster, (60 * Mm) + 2.5, 0.3));
        }
        List<string> anschrift = [.. _beleg.Anschrift.Select(Einzeilig).Where(z => z.Length > 0).SelectMany(z => Belegsatz.Umbrechen(z, Schrift.Normal, 10, fenster))];
        var hoeheJe = Math.Clamp(27.3 * Mm / Math.Max(1, anschrift.Count), 8.6, 12.9);
        if (anschrift.Count * hoeheJe > (27.3 * Mm) + 1)
        {
            _hinweise.Add("Die Anschrift ist höher als das Fenster des Umschlags.");
        }
        var ya = 62.7 * Mm;
        foreach (var z in anschrift)
        {
            ya += hoeheJe;
            Seite.Add(new Textelement(Links, ya - 2.5, Math.Min(10, hoeheJe * 0.88), z));
        }

        const double bezug = 119 * Mm;
        const double wert = bezug + 66;
        var yb = 50 * Mm;
        IEnumerable<Belegangabe> angaben =
        [
            new(T("Nummer", "Number"), _beleg.Nummer),
            new(T("Datum", "Date"), Belegsatz.Datum(_beleg.Datum, _beleg.Sprache)),
            .. _beleg.Pflichtangaben.Where(p => p.Art != Belegpflicht.Steuerausweis).Select(p => new Belegangabe(Pflichtname(p.Art), p.Wert)),
            .. _beleg.Bezug,
            .. Kontaktzeilen(),
        ];
        foreach (var a in angaben)
        {
            var bezeichnung = Belegsatz.Umbrechen(Einzeilig(a.Bezeichnung), Schrift.Normal, 8, wert - bezug - 4);
            // Eine Angabe bleibt in einer Zeile, solange sie lesbar bleibt; erst darunter bricht sie um.
            var adresse = Verweise.Ziel(a.Wert, _beleg.Kontakt);
            var groesse = Math.Clamp(9 * (Rechts - wert) / Schrift.Normal.Breite(Einzeilig(a.Wert), 9), 7, 9);
            var werte = Belegsatz.Umbrechen(Einzeilig(a.Wert), Schrift.Normal, groesse, Rechts - wert + 0.01);
            for (var i = 0; i < Math.Max(bezeichnung.Count, werte.Count); i++)
            {
                if (i < bezeichnung.Count)
                {
                    Seite.Add(new Textelement(bezug, yb, 8, bezeichnung[i], Grau: true));
                }
                if (i < werte.Count)
                {
                    Seite.Add(new Textelement(wert, yb, groesse, werte[i]));
                    // Umbrochene Adressen zeigen mit jeder Zeile auf das ganze Ziel.
                    if (adresse is not null)
                    {
                        Klickbar(wert, yb, groesse, werte[i], adresse);
                    }
                }
                yb += 11.5;
            }
        }

        _y = Math.Max(98.5 * Mm, Math.Max(ya, yb) + 10);
        foreach (var z in Belegsatz.Umbrechen(_titel, Schrift.Fett, 14, Satzbreite))
        {
            _y += 18;
            Seite.Add(new Textelement(Links, _y - 4, 14, z, Fett: true));
        }
        _y += 8;
    }

    private IEnumerable<Belegangabe> Kontaktzeilen()
    {
        if (_beleg.Kontakt is not { } k)
        {
            yield break;
        }
        yield return new(T("Ansprechpartner", "Contact"), k.Name);
        if (Briefkopfregeln.Leer(k.Telefon) is { } telefon)
        {
            yield return new(T("Durchwahl", "Direct dial"), telefon);
        }
        if (Briefkopfregeln.Leer(k.EMail) is { } mail)
        {
            yield return new(T("E-Mail", "E-mail"), mail);
        }
    }

    private void Klickbar(double x, double grundlinie, double groesse, string text, string ziel) =>
        Seite.Add(new Verweis(x, grundlinie - groesse, Schrift.Normal.Breite(text, groesse), groesse * 1.25, ziel));

    private void Folgeseite()
    {
        NeuesBlatt();
        var datum = Belegsatz.Datum(_beleg.Datum, _beleg.Sprache);
        Passend(Links, 42, 8, Satzbreite / 2, Einzeilig(_kopf.Firma), grau: true);
        Rechtsbuendig(Rechts, 42, 8, Satzbreite / 2, $"{_titel} · {datum}", grau: true);
        Seite.Add(new Linie(Links, 48, Rechts, 48, 0.4));
        _y = 60;
    }

    /// <summary>Fließtext; ein Absatz lässt keine einzelne Zeile am Seitenende oder -anfang zurück.</summary>
    private void Absaetze(string? text)
    {
        if (Briefkopfregeln.Leer(text) is not { } inhalt)
        {
            return;
        }
        foreach (var absatz in Rein(inhalt).Split('\n'))
        {
            var zeilen = Belegsatz.Umbrechen(absatz, Schrift.Normal, 9.5, Satzbreite);
            for (var i = 0; i < zeilen.Count;)
            {
                var rest = zeilen.Count - i;
                var platz = (int)((_unten - _y) / Absatzzeile);
                var jetzt = rest <= platz ? rest : rest - platz == 1 ? platz - 1 : platz;
                if (jetzt < Math.Min(2, rest))
                {
                    Folgeseite();
                    continue;
                }
                foreach (var z in zeilen.Skip(i).Take(jetzt))
                {
                    _y += Absatzzeile;
                    if (z.Length > 0)
                    {
                        Seite.Add(new Textelement(Links, _y - 3, 9.5, z));
                    }
                }
                i += jetzt;
            }
        }
    }

    // Spalten der Abweichungen, gemessen ab dem linken Rand; „laut Bestellung“ und „bestätigt“ teilen sich den Rest.
    private const double Merkmalspalte = 118;
    private const double Rahmenluft = 6;

    /// <summary>Abweichungen von der Bestellung.</summary>
    private void Abweichungsblock() => Vergleichsblock(T("Abweichungen von Ihrer Bestellung", "Differences from your order"), [_zusatz.Abweichungssatz], T("Laut Ihrer Bestellung", "As per your order"), T("Bestätigt", "Confirmed"),
        [.. _beleg.Abweichungen.Select(a => (a.Position, a.Merkmal, a.Bestellt, a.Bestaetigt))]);

    /// <summary>Was sich gegenüber der vorigen Version geändert hat. Welche Version nicht mehr gilt, steht immer da; der Satz dahinter ist ein Textbaustein.</summary>
    private void Aenderungsblock()
    {
        if (_beleg.Ersetzt is not { } v)
        {
            return;
        }
        var tag = Belegsatz.Datum(v.Datum, _beleg.Sprache);
        Vergleichsblock(T($"Änderungen gegenüber Version {v.Version}", $"Changes from version {v.Version}"), [T($"Diese Version ersetzt Version {v.Version} vom {tag}.", $"This version replaces version {v.Version} of {tag}."), _zusatz.Aenderungssatz],
            T("Bisher", "Previously"), T("Neu", "New"), [.. _beleg.Aenderungen.Select(a => (a.Position, a.Merkmal, a.Alt, a.Neu))]);
    }

    /// <summary>Zwei Werte nebeneinander, eingerahmt über den Positionen, damit niemand sie überliest.</summary>
    private void Vergleichsblock(string titel, IReadOnlyList<string?> saetze, string kopfLinks, string kopfRechts, IReadOnlyList<(string? Position, string Merkmal, Abweichungswert Links, Abweichungswert Rechts)> inhalt)
    {
        if (inhalt.Count == 0)
        {
            return;
        }
        const double links = Links + Rahmenluft;
        const double bestellt = links + Textspalte + Merkmalspalte;
        const double breite = (Rechts - Rahmenluft - bestellt) / 2;
        var satz = string.Join(' ', saetze.Select(Briefkopfregeln.Leer).OfType<string>()) is { Length: > 0 } t ? Belegsatz.Umbrechen(Rein(t), Schrift.Normal, 9, Satzbreite - (2 * Rahmenluft)) : [];
        var zeilen = inhalt.Select(a => (Nummer: Einzeilig(a.Position), Merkmal: Belegsatz.Umbrechen(Einzeilig(a.Merkmal), Schrift.Normal, 9, Merkmalspalte - Spaltenabstand),
            Bestellt: Belegsatz.Umbrechen(Abweichungstext(a.Links), Schrift.Normal, 9, breite - Spaltenabstand), Bestaetigt: Belegsatz.Umbrechen(Abweichungstext(a.Rechts), Schrift.Fett, 9, breite))).ToList();
        void Kopf()
        {
            _y += Zeile;
            Seite.Add(new Textelement(links, _y - 3, 8, T("Pos.", "Item"), Fett: true));
            Seite.Add(new Textelement(links + Textspalte, _y - 3, 8, T("Merkmal", "Subject"), Fett: true));
            Seite.Add(new Textelement(bestellt, _y - 3, 8, kopfLinks, Fett: true));
            Seite.Add(new Textelement(bestellt + breite, _y - 3, 8, kopfRechts, Fett: true));
            _y += 2;
            Seite.Add(new Linie(links, _y, Rechts - Rahmenluft, _y, 0.4));
        }
        var oben = 0d;
        void Rahmen()
        {
            _y += 3;
            Seite.Add(new Linie(Links, oben, Rechts, oben, 1));
            Seite.Add(new Linie(Links, _y, Rechts, _y, 1));
            Seite.Add(new Linie(Links, oben, Links, _y, 1));
            Seite.Add(new Linie(Rechts, oben, Rechts, _y, 1));
        }
        _y += 8;
        // Überschrift, Satz, Tabellenkopf und die erste Zeile bleiben zusammen.
        NeueSeiteOhnePlatz(24 + (satz.Count * Zeile) + (2 * Zeile) + 12);
        oben = _y;
        _y += 16;
        Seite.Add(new Textelement(links, _y - 3, 10, titel, Fett: true));
        foreach (var z in satz)
        {
            _y += Zeile;
            Seite.Add(new Textelement(links, _y - 3, 9, z));
        }
        Kopf();
        foreach (var z in zeilen)
        {
            var hoch = Math.Max(z.Merkmal.Count, Math.Max(z.Bestellt.Count, z.Bestaetigt.Count));
            for (var i = 0; i < hoch; i++)
            {
                // Eine Zeile bleibt zusammen, wenn sie auf eine Seite passt; sehr lange Texte laufen weiter.
                if (_y + (Zeile * (i == 0 ? Math.Min(hoch, Zusammen) : 1)) + 6 > _unten)
                {
                    Rahmen();
                    Folgeseite();
                    oben = _y;
                    Kopf();
                }
                _y += Zeile;
                if (i == 0)
                {
                    Passend(links, _y - 3, 9, Textspalte - Spaltenluft, z.Nummer);
                }
                void Text(double x, List<string> text, bool fett = false)
                {
                    if (i < text.Count && text[i].Length > 0)
                    {
                        Seite.Add(new Textelement(x, _y - 3, 9, text[i], fett));
                    }
                }
                Text(links + Textspalte, z.Merkmal);
                Text(bestellt, z.Bestellt);
                Text(bestellt + breite, z.Bestaetigt, fett: true);
            }
        }
        Rahmen();
    }

    private string Abweichungstext(Abweichungswert w) => w switch
    {
        { Preis: { } preis } => Preistext(preis),
        { Menge: { } menge } => Mengentext(menge),
        { Tag: { } tag } => Belegsatz.Datum(tag, _beleg.Sprache),
        { Betrag: { } betrag } => Belegsatz.Geld(betrag, _beleg.Waehrung, _beleg.Sprache),
        _ => Rein(w.Text).Trim() is { Length: > 0 } text ? text : "–",
    };

    /// <summary>Rechte Seite einer Tabellenzeile: Menge, Preis und Betrag in ihren Spalten oder ein Satz über alle drei.</summary>
    private sealed record Rechtszeile(string? Menge = null, string? Preis = null, string? Betrag = null, string? Satz = null, bool Klein = false);

    /// <summary>Eine Zeile der Positionstabelle: links Text, rechts Menge, Preis und Wert.</summary>
    private sealed record Tabellenzeile(string? Nummer, Textelement? Links, Rechtszeile? Rechts, decimal Zaehlt);

    private void Positionen()
    {
        _y += 8;
        var erste = true;
        var gesetzt = _beleg.Positionen.Select(p => (Position: p, Zeilen: Zeilen(p))).ToList();
        var schluss = Schlusshoehe();
        // Fehlen nur wenige Punkte, rückt der Schluss zusammen, statt eine fast leere Seite anzufangen.
        void Verdichten(double davor)
        {
            if (!_dicht && _y + davor + schluss > _unten)
            {
                _dicht = true;
                var knapp = Schlusshoehe();
                _dicht = _y + davor + knapp <= _unten;
                schluss = _dicht ? knapp : schluss;
            }
        }
        for (var n = 0; n < gesetzt.Count; n++)
        {
            var (p, zeilen) = gesetzt[n];
            if (!erste && Gruppenanfang(p))
            {
                // Hauptposition und ihre Alternativen bleiben zusammen, die letzte Gruppe möglichst auch mit der Summe und dem Schluss.
                var ende = n + 1;
                while (ende < gesetzt.Count && !Gruppenanfang(gesetzt[ende].Position))
                {
                    ende++;
                }
                var hoehe = gesetzt.Skip(n).Take(ende - n).Sum(g => Hoehe(g.Zeilen));
                if (ende == gesetzt.Count)
                {
                    Verdichten(hoehe);
                }
                var mitSchluss = ende == gesetzt.Count ? hoehe + schluss : 0;
                if ((ende - n > 1 && hoehe <= Tabellenplatz && _y + hoehe > TabelleUnten) || (mitSchluss <= Tabellenplatz && _y + mitSchluss > _unten))
                {
                    SeitenwechselInTabelle();
                }
            }
            for (var i = 0; i < zeilen.Count;)
            {
                var kopf = erste ? 20 : 0;
                var fortsetzung = i > 0 ? 1 : 0;
                var platz = (int)((TabelleUnten - _y - kopf - 6) / Zeile) - fortsetzung;
                var rest = zeilen.Count - i;
                var jetzt = rest <= platz ? rest
                    // Kurze Positionen ganz auf die nächste Seite; lange teilen, aber nie nur eine Zeile abtrennen.
                    : zeilen.Count <= Zusammen || platz < 3 ? 0
                    : Math.Min(platz, rest - 2);
                if (jetzt <= 0)
                {
                    if (erste)
                    {
                        Folgeseite();
                    }
                    else
                    {
                        SeitenwechselInTabelle();
                    }
                    continue;
                }
                if (erste)
                {
                    Tabellenkopf();
                    erste = false;
                }
                _y += 4;
                if (fortsetzung > 0)
                {
                    _y += Zeile;
                    Seite.Add(new Textelement(Links, _y - 3, 8.5, Einzeilig(p.Nummer), Grau: true));
                    Seite.Add(new Textelement(Links + Textspalte, _y - 3, 8.5, T("Fortsetzung", "continued"), Grau: true));
                }
                foreach (var z in zeilen.Skip(i).Take(jetzt))
                {
                    _y += Zeile;
                    Zeichne(z);
                    _laufend += z.Zaehlt;
                }
                i += jetzt;
                _y += 2;
            }
            Seite.Add(new Linie(Links, _y, Rechts, _y, 0.2));
        }
        Verdichten(0);
        if (_y + schluss > _unten && schluss <= Tabellenplatz)
        {
            // Summe, Konditionen und Schlusstext stehen zusammen; über der Summe steht dann der Übertrag.
            if (MitSumme)
            {
                SeitenwechselInTabelle();
            }
            else
            {
                Folgeseite();
            }
        }
        Summenblock();
    }

    /// <summary>Platz für Positionen auf einer Folgeseite unter Tabellenkopf und Übertrag.</summary>
    private double Tabellenplatz => TabelleUnten - 60 - Zeile - 2 - (MitSumme ? Zeile + 4 : 0);

    private static double Hoehe(List<Tabellenzeile> zeilen) => (zeilen.Count * Zeile) + 6;

    /// <summary>Eine Alternative gehört zur Position davor, wenn sie sich auf deren Gruppe bezieht.</summary>
    private bool Gruppenanfang(Belegposition p)
    {
        if (p.Art != Positionsart.Alternative)
        {
            return true;
        }
        for (var i = _beleg.Positionen.ToList().IndexOf(p) - 1; i >= 0; i--)
        {
            var davor = _beleg.Positionen[i];
            if (davor.Nummer == p.AlternativeZu)
            {
                return false;
            }
            if (davor.Art != Positionsart.Alternative)
            {
                return true;
            }
        }
        return true;
    }

    private List<Tabellenzeile> Zeilen(Belegposition p)
    {
        // Eine Textposition nutzt die ganze Breite.
        var breite = p.Mengen.Count + p.Preisstufen.Count > 0 ? _textbreite : Satzbreite - Textspalte;
        List<Textelement> links = [];
        void Text(string text, double groesse, bool fett = false, bool grau = false) =>
            links.AddRange(Belegsatz.Umbrechen(text, fett ? Schrift.Fett : Schrift.Normal, groesse, breite).Select(z => new Textelement(Links + Textspalte, 0, groesse, z, fett, grau)));

        // Vor dem Titel: Wer nur die fetten Zeilen liest, darf eine Alternative nicht für eine weitere Lieferung halten.
        if (p.Art == Positionsart.Alternative)
        {
            Text(T("Alternative zu Pos. ", "Alternative to item ") + Einzeilig(p.AlternativeZu), 8.5, fett: true);
        }
        else if (p.Art == Positionsart.Optional)
        {
            // Das Werkzeug einer Alternative kauft der Kunde nur mit ihr.
            Text(p.Einmalig?.ZuPosition is { } nur ? T("Nur mit Pos. ", "Only with item ") + Einzeilig(nur)
                : T("Auf Wunsch", "Optional") + (Briefkopfregeln.Leer(p.AlternativeZu) is { } haupt ? T(", zu Pos. ", ", for item ") + Einzeilig(haupt) : ""), 8.5, fett: true);
        }
        Text(Rein(p.Bezeichnung).Trim(), 9, fett: true);
        if (_beleg.Aenderungen.Any(a => a.Position == p.Nummer))
        {
            Text(T("Geändert, siehe oben", "Changed, see above"), 8.5, fett: true);
        }
        if (_beleg.Abweichungen.Any(a => a.Position == p.Nummer))
        {
            Text(T("Abweichung von Ihrer Bestellung, siehe oben", "Differs from your order, see above"), 8.5, fett: true);
        }
        if (p.Mengen.Count > 1)
        {
            Text(T("Mengen zur Wahl", "Choose one quantity"), 8.5);
        }
        if (p.Einmalig is { } einmalig)
        {
            // „einmalig“ steht schon in der Mengenspalte; hier fehlt nur, wozu die Kosten gehören.
            var steht = p.Mengen.Any(m => m.Menge.Wert == 1);
            var zu = Briefkopfregeln.Leer(einmalig.ZuPosition) is { } nr ? Einzeilig(nr) : null;
            if (!steht || zu is not null)
            {
                Text(steht ? T("zu Pos. ", "for item ") + zu : T("einmalig", "one-off") + (zu is null ? "" : T(", zu Pos. ", ", for item ") + zu), 8.5);
            }
            if (_zusatz.Eigentum.GetValueOrDefault(p.Nummer) is { } eigentum)
            {
                Text(Rein(eigentum), 8.5, grau: true);
            }
        }
        foreach (var u in p.Unterzeilen.Select(Rein).Where(u => u.Trim().Length > 0))
        {
            Text(u.Trim(), 8.5, grau: true);
        }

        List<(Rechtszeile Zeile, decimal Zaehlt)> rechts = [];
        var zaehlt = p.Art == Positionsart.Normal;
        foreach (var m in p.Mengen)
        {
            var betrag = Belegsatz.Geld(m.Wert, _beleg.Waehrung, _beleg.Sprache);
            rechts.Add((Hauptzeile(p, m) with { Betrag = zaehlt ? betrag : $"({betrag})" }, zaehlt ? m.Wert : 0));
            if (m.Stueck is not null && !Pruefliste.InStueck(m))
            {
                rechts.Add((new(Mengentext(m.Menge), Preistext(m.Preis), Klein: true), 0));
            }
        }
        rechts.AddRange(p.Preisstufen.Select(s => (new Rechtszeile(Abtext(s), Preistext(s.Preis)), 0m)));
        if (!zaehlt && MitSumme && p.Mengen.Count > 0)
        {
            rechts.Add((new(Satz: T("nicht in der Summe", "not included in the total"), Klein: true), 0));
        }
        if (_zusatz.Lieferzeiten.GetValueOrDefault(p.Nummer) is { } lieferzeit)
        {
            rechts.AddRange(Belegsatz.Umbrechen(Lieferzeittext(lieferzeit), Schrift.Normal, 8, Satzfeld).Select(z => (new Rechtszeile(Satz: z, Klein: true), 0m)));
        }
        return [.. Enumerable.Range(0, Math.Max(links.Count, rechts.Count)).Select(i => new Tabellenzeile(
            i == 0 ? Einzeilig(p.Nummer) : null,
            i < links.Count ? links[i] : null,
            i < rechts.Count ? rechts[i].Zeile : null,
            i < rechts.Count ? rechts[i].Zaehlt : 0))];
    }

    private double Satzfeld => Satzbreite - Textspalte - _textbreite - Spaltenluft;

    private Rechtszeile Hauptzeile(Belegposition p, Mengenzeile m)
    {
        if (p.Einmalig is not null && m.Menge.Wert == 1)
        {
            return new(T("einmalig", "one-off"));
        }
        if (m.Stueck is not { } stueck || Pruefliste.InStueck(m))
        {
            return new(Mengentext(m.Menge), Preistext(m.Preis));
        }
        // Bindend ist der Preis je m² darunter; ein gerundeter Stückpreis sagt es dazu.
        var je = decimal.Round(m.Wert / stueck, 2, MidpointRounding.AwayFromZero);
        return new(Mengentext(new(stueck, "STK")), (je * stueck == m.Wert ? "" : T("rund ", "approx. ")) + Preistext(new(je, 1, "STK")));
    }

    private string Abtext(Preisstufe s) => s.Ab.Wert == 0 ? "" : $"{T("ab", "from")} {Mengentext(s.Ab)}";

    private string Mengentext(Menge m) => Einzeilig(Belegsatz.Menge(m, _einheiten, _beleg.Sprache));

    private string Preistext(Preis p) => Einzeilig($"{Belegsatz.Geld(p.Betrag, _beleg.Waehrung, _beleg.Sprache, 6)} {Belegsatz.JePreiseinheit(p, _einheiten, _beleg.Sprache)}");

    private void Zeichne(Tabellenzeile z)
    {
        var y = _y - 3;
        if (z.Nummer is { } nummer)
        {
            Passend(Links, y, 9, Textspalte - Spaltenluft, nummer);
        }
        if (z.Links is { Text.Length: > 0 } text)
        {
            Seite.Add(text with { Y = y });
        }
        if (z.Rechts is not { } r)
        {
            return;
        }
        var groesse = r.Klein ? 8 : 9;
        if (r.Menge is { } menge)
        {
            Rechtsbuendig(Links + _mengeRechts, y, groesse, _mengeRechts - Textspalte - _textbreite - Spaltenluft, menge, grau: r.Klein);
        }
        if (r.Preis is { } preis)
        {
            Rechtsbuendig(Links + _preisRechts, y, groesse, _preisRechts - _mengeRechts - Spaltenluft, preis, grau: r.Klein);
        }
        if (r.Betrag is { } betrag)
        {
            Rechtsbuendig(Rechts, y, groesse, Satzbreite - _preisRechts - Spaltenluft, betrag);
        }
        if (r.Satz is { } satz)
        {
            Rechtsbuendig(Rechts, y, groesse, Satzfeld, satz, grau: r.Klein);
        }
    }

    private void Betrag(double y, decimal wert, bool fett = false) =>
        Rechtsbuendig(Rechts, y, 9, Satzbreite - _preisRechts - Spaltenluft, Belegsatz.Geld(wert, _beleg.Waehrung, _beleg.Sprache), fett);

    private void Tabellenkopf()
    {
        _y += Zeile;
        var y = _y - 3;
        Seite.Add(new Textelement(Links, y, 8, T("Pos.", "Item"), Fett: true));
        Seite.Add(new Textelement(Links + Textspalte, y, 8, T("Bezeichnung", "Description"), Fett: true));
        if (!Belegpruefung.OhnePreise(_beleg.Art))
        {
            Rechtsbuendig(Links + _mengeRechts, y, 8, 60, T("Menge", "Quantity"), fett: true);
            Rechtsbuendig(Links + _preisRechts, y, 8, 100, T("Preis", "Price"), fett: true);
            if (!Preisblatt)
            {
                Rechtsbuendig(Rechts, y, 8, 60, T("Betrag", "Amount"), fett: true);
            }
        }
        _y += 2;
        Seite.Add(new Linie(Links, _y, Rechts, _y, 0.8));
    }

    private void SeitenwechselInTabelle()
    {
        Uebertrag();
        Folgeseite();
        Tabellenkopf();
        Uebertrag();
    }

    private void Uebertrag()
    {
        if (!MitSumme)
        {
            return;
        }
        _y += Zeile + 2;
        Rechtsbuendig(Links + _preisRechts, _y - 3, 9, 200, T("Übertrag", "Carried forward"));
        Betrag(_y - 3, _laufend);
        _y += 2;
    }

    private const double Summentext = 270;

    private List<(decimal Betrag, bool Fett, List<string> Text)> Summenzeilen() => [.. _beleg.Summe.Select(z => (z.Betrag, z.Art == Summenart.Ergebnis,
        Belegsatz.Umbrechen(Einzeilig(z.Bezeichnung), z.Art == Summenart.Ergebnis ? Schrift.Fett : Schrift.Normal, 9, Summentext)))];

    /// <summary>Ohne Summe sagt der Beleg, warum: Der Empfänger wählt erst die Mengen.</summary>
    private List<string> Summengrund() => MitSumme || !Konditionenregel.Staffel(_beleg) ? []
        : Belegsatz.Umbrechen(T("Keine Gesamtsumme, weil Sie die Mengen noch wählen. Jeder Betrag gilt für die Menge in seiner Zeile.", "No total because the quantities are still to be chosen. Each amount applies to the quantity on its line."), Schrift.Normal, 9, Satzbreite);

    private void Summenblock()
    {
        foreach (var z in Summengrund())
        {
            NeueSeiteOhnePlatz(Zeile + 4);
            _y += Zeile + 2;
            Seite.Add(new Textelement(Links, _y - 1, 9, z));
        }
        if (!MitSumme)
        {
            return;
        }
        var zeilen = Summenzeilen();
        if (_y + 6 + zeilen.Sum(z => (z.Text.Count * Zeile) + 4) > _unten)
        {
            SeitenwechselInTabelle();
        }
        _y += 6;
        foreach (var (betrag, fett, text) in zeilen)
        {
            if (fett)
            {
                Seite.Add(new Linie(Links + _preisRechts - Summentext, _y + 1, Rechts, _y + 1, 0.6));
            }
            _y += 2;
            foreach (var (t, i) in text.Select((t, i) => (t, i)))
            {
                _y += Zeile;
                Seite.Add(new Textelement(Links + _preisRechts - Summentext, _y - 3, 9, t, fett));
                if (i == text.Count - 1)
                {
                    Betrag(_y - 3, betrag, fett);
                }
            }
            _y += 2;
        }
    }

    // ---- Schluss: Steuerausweis, Konditionen, Schlusstext ----

    private const double Konditionsspalte = 88;

    private bool _dicht;

    private double Schlussabstand => _dicht ? 5 : 12;

    private double Konditionszeile => _dicht ? 11 : Zeile;

    private List<(string Bezeichnung, List<string> Text)> Konditionszeilen() =>
        [.. _zusatz.Zeilen.Select(z => (Einzeilig(z.Bezeichnung), Belegsatz.Umbrechen(Rein(z.Wert), Schrift.Normal, 9, Satzbreite - Konditionsspalte)))];

    private IEnumerable<string> Steuerausweis => _beleg.Pflichtangaben.Where(p => p.Art == Belegpflicht.Steuerausweis).Select(p => p.Wert);

    private static double Absatzhoehe(string text) => Belegsatz.Umbrechen(text, Schrift.Normal, 9.5, Satzbreite).Count * Absatzzeile;

    /// <summary>Höhe von der Summe bis zum letzten Wort; danach richtet sich, ob alles zusammen auf eine Seite passt.</summary>
    private double Schlusshoehe()
    {
        var summe = MitSumme ? 6 + Summenzeilen().Sum(z => (z.Text.Count * Zeile) + 4) : Summengrund().Count * (Zeile + 2);
        var konditionen = Konditionszeilen();
        return summe + Steuerausweis.Sum(t => 6 + Absatzhoehe(Rein(t))) + (konditionen.Count == 0 ? 0 : Schlussabstand + konditionen.Sum(k => (k.Text.Count * Konditionszeile) + 1))
            + (Briefkopfregeln.Leer(_beleg.Fusstext) is { } t ? Schlussabstand + Absatzhoehe(Rein(t)) : 0);
    }

    private void NeueSeiteOhnePlatz(double hoehe)
    {
        if (_y + hoehe > _unten)
        {
            Folgeseite();
        }
    }

    private void Schluss()
    {
        foreach (var t in Steuerausweis)
        {
            _y += 6;
            Absaetze(t);
        }
        var konditionen = Konditionszeilen();
        if (konditionen.Count > 0)
        {
            _y += Schlussabstand;
            foreach (var (bezeichnung, text) in konditionen)
            {
                for (var i = 0; i < text.Count; i++)
                {
                    NeueSeiteOhnePlatz(i == 0 ? Konditionszeile * Math.Min(2, text.Count) : Konditionszeile);
                    _y += Konditionszeile;
                    if (i == 0)
                    {
                        Seite.Add(new Textelement(Links, _y - 3, 9, bezeichnung, Fett: true));
                    }
                    Seite.Add(new Textelement(Links + Konditionsspalte, _y - 3, 9, text[i]));
                }
                _y += 1;
            }
        }
        if (Briefkopfregeln.Leer(_beleg.Fusstext) is { } fusstext)
        {
            _y += Schlussabstand;
            Absaetze(fusstext);
        }
    }

    private void Seitenfuss()
    {
        for (var s = 0; s < _seiten.Count; s++)
        {
            var seite = _seiten[s];
            var zahl = T($"Seite {s + 1} von {_seiten.Count}", $"Page {s + 1} of {_seiten.Count}");
            seite.Add(new Textelement(Rechts - Schrift.Normal.Breite(zahl, 8), _fussOben - 10, 8, zahl));
            if (_fuss.Count == 0 && _fusszeilen.Count == 0)
            {
                continue;
            }
            seite.Add(new Linie(Links, _fussOben - 4, Rechts, _fussOben - 4, 0.4));
            foreach (var (x, zeilen) in _fuss)
            {
                foreach (var (z, i) in zeilen.Select((z, i) => (z, i)))
                {
                    var y = _fussOben + 4 + (i * Fusszeile);
                    seite.Add(new Textelement(x, y, 7, z, Grau: true));
                    if (_kopf.Adressen.Contains(z) && Verweise.Ziel(z) is { } ziel)
                    {
                        seite.Add(new Verweis(x, y - 7, Schrift.Normal.Breite(z, 7), 9, ziel));
                    }
                }
            }
            var ab = Seitenhoehe - 22 - (Fusszeile * _fusszeilen.Count);
            seite.AddRange(_fusszeilen.Select((z, i) => new Textelement(Links, ab + (i * Fusszeile), 7, z, Grau: true)));
        }
    }

    /// <summary>Linksbündig; was nicht passt, wird kleiner statt überzustehen.</summary>
    private void Passend(double x, double y, double groesse, double breite, string text, bool grau = false) =>
        Seite.Add(new Textelement(x, y, Groesse(Schrift.Normal, text, groesse, breite), text, Grau: grau));

    private void Rechtsbuendig(double rechts, double y, double groesse, double breite, string text, bool fett = false, bool grau = false)
    {
        var schrift = fett ? Schrift.Fett : Schrift.Normal;
        var passend = Groesse(schrift, text, groesse, breite);
        Seite.Add(new Textelement(rechts - schrift.Breite(text, passend), y, passend, text, fett, grau));
    }

    private static double Groesse(Schrift schrift, string text, double groesse, double breite) =>
        Math.Max(1, groesse * Math.Min(1, breite / Math.Max(1, schrift.Breite(text, groesse))));
}
