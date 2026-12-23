using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Was auf einer Seite steht. Maße in Punkt (1/72 Zoll) von der linken oberen Ecke; <c>Y</c> eines Textes ist seine Grundlinie.</summary>
internal abstract record Element;

internal sealed record Textelement(double X, double Y, double Groesse, string Text, bool Fett = false, bool Grau = false) : Element;

internal sealed record Linie(double X1, double Y1, double X2, double Y2, double Staerke) : Element;

internal sealed record Logobild(double X, double Y, double Breite, double Hoehe) : Element;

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

    // Spalten der Positionen, gemessen ab dem linken Rand; Menge, Preis und Wert stehen rechtsbündig.
    private const double Textspalte = 34;
    private const double Textbreite = 190;
    private const double MengeRechts = 290;
    private const double PreisRechts = 398;
    private const double Spaltenluft = 4;

    private const double Zeile = 12;
    private const double Absatzzeile = 12.5;
    private const double Fusszeile = 8.6;
    private const double Fussluft = 4;

    /// <summary>Bis zu so vielen Zeilen bleibt eine Position zusammen.</summary>
    private const int Zusammen = 8;

    private readonly Beleg _beleg;
    private readonly Briefkopf _kopf;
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
    private double _y;
    private decimal _laufend;

    private Belegaufbau(Beleg beleg, Briefkopf kopf, IReadOnlyDictionary<string, string> zaehleinheiten, bool demo)
    {
        _beleg = beleg;
        _kopf = kopf;
        _einheiten = zaehleinheiten;
        _demo = demo;
        _fuss = Spalten([.. kopf.Fuss.Select(Rein)]);
        _fusszeilen = [.. kopf.Fusszeilen.SelectMany(f => Belegsatz.Umbrechen(Rein(f), Schrift.Normal, 7, Satzbreite))];
        var spaltenzeilen = _fuss.Select(f => f.Zeilen.Count).DefaultIfEmpty(0).Max();
        _fussOben = Seitenhoehe - 26 - (Fusszeile * (spaltenzeilen + _fusszeilen.Count)) - (_fusszeilen.Count > 0 ? Fussluft : 0);
        _unten = _fussOben - 24;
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

    private bool Deutsch => _beleg.Sprache == Belegsprache.De;

    private bool MitSumme => _beleg.Summe.Count > 0;

    private List<Element> Seite => _seiten[^1];

    /// <summary>Unterkante für Positionen; mit Summe bleibt Platz für den Übertrag.</summary>
    private double TabelleUnten => _unten - (MitSumme ? Zeile + 4 : 0);

    public static (IReadOnlyList<IReadOnlyList<Element>> Seiten, string Titel, IReadOnlyList<string> Hinweise) Anordnen(Beleg beleg, Briefkopf kopf, IReadOnlyDictionary<string, string> zaehleinheiten, bool demo)
    {
        var a = new Belegaufbau(beleg, kopf, zaehleinheiten, demo);
        a.ErsteSeite();
        a.Absaetze(beleg.Kopftext);
        a.Positionen();
        foreach (var p in beleg.Pflichtangaben.Where(p => p.Art == Belegpflicht.Steuerausweis))
        {
            a._y += 6;
            a.Absaetze(p.Wert);
        }
        if (Briefkopfregeln.Leer(beleg.Fusstext) is { } fusstext)
        {
            a._y += 12;
            a.Absaetze(fusstext);
        }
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

        const double bezug = 125 * Mm;
        const double wert = bezug + 78;
        var yb = 50 * Mm;
        IEnumerable<Belegangabe> angaben =
        [
            new(T("Nummer", "Number"), _beleg.Nummer),
            new(T("Datum", "Date"), Belegsatz.Datum(_beleg.Datum, _beleg.Sprache)),
            .. _beleg.Pflichtangaben.Where(p => p.Art != Belegpflicht.Steuerausweis).Select(p => new Belegangabe(Pflichtname(p.Art), p.Wert)),
            .. _beleg.Bezug,
        ];
        foreach (var a in angaben)
        {
            var bezeichnung = Belegsatz.Umbrechen(Einzeilig(a.Bezeichnung), Schrift.Normal, 8, wert - bezug - 4);
            var werte = Belegsatz.Umbrechen(Einzeilig(a.Wert), Schrift.Normal, 9, Rechts - wert);
            for (var i = 0; i < Math.Max(bezeichnung.Count, werte.Count); i++)
            {
                if (i < bezeichnung.Count)
                {
                    Seite.Add(new Textelement(bezug, yb, 8, bezeichnung[i], Grau: true));
                }
                if (i < werte.Count)
                {
                    Seite.Add(new Textelement(wert, yb, 9, werte[i]));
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

    /// <summary>Eine Zeile der Positionstabelle: links Text, rechts Menge, Preis und Wert.</summary>
    private sealed record Tabellenzeile(string? Nummer, Textelement? Links, Mengenzeile? Menge, string? Stueck, string? Lieferzeit);

    private void Positionen()
    {
        _y += 8;
        var erste = true;
        foreach (var p in _beleg.Positionen)
        {
            var zeilen = Zeilen(p);
            var zaehlt = p.Art == Positionsart.Normal;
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
                    _laufend += zaehlt ? z.Menge?.Wert ?? 0 : 0;
                }
                i += jetzt;
                _y += 2;
            }
            Seite.Add(new Linie(Links, _y, Rechts, _y, 0.2));
        }
        Summenblock();
    }

    private List<Tabellenzeile> Zeilen(Belegposition p)
    {
        // Eine Textposition nutzt die ganze Breite.
        var breite = p.Mengen.Count > 0 ? Textbreite : Satzbreite - Textspalte;
        List<Textelement> links = [];
        void Text(string text, double groesse, bool fett = false, bool grau = false) =>
            links.AddRange(Belegsatz.Umbrechen(text, fett ? Schrift.Fett : Schrift.Normal, groesse, breite).Select(z => new Textelement(Links + Textspalte, 0, groesse, z, fett, grau)));

        Text(Rein(p.Bezeichnung).Trim(), 9, fett: true);
        var zusatz = MitSumme ? T(", nicht in der Summe", ", not included in the total") : "";
        if (p.Art == Positionsart.Alternative)
        {
            Text(T("Alternative zu Position ", "Alternative to item ") + Einzeilig(p.AlternativeZu) + zusatz, 8.5);
        }
        else if (p.Art == Positionsart.Optional)
        {
            Text("Optional" + zusatz, 8.5);
        }
        foreach (var angabe in p.Zuschnitt is { } zuschnitt ? Zuschnittzeilen(zuschnitt) : [])
        {
            Text(angabe, 8.5);
        }
        foreach (var u in p.Unterzeilen.Select(Rein).Where(u => u.Trim().Length > 0))
        {
            Text(u.Trim(), 8.5, grau: true);
        }

        List<(Mengenzeile? Menge, string? Stueck, string? Lieferzeit)> rechts = [];
        foreach (var m in p.Mengen)
        {
            rechts.Add((m, null, null));
            if (m.Stueck is { } stueck && !Pruefliste.InStueck(m))
            {
                rechts.Add((null, Stueckzahl(stueck) + (p.Zuschnitt?.FlaecheM2 is { } f && m.Menge.Einheit == "M2" ? $" × {Belegsatz.Zahl(f, 0, 6, _beleg.Sprache)}\u00A0m²" : ""), null));
            }
            if (Einzeilig(m.Lieferzeit) is { Length: > 0 } lieferzeit)
            {
                rechts.Add((null, null, $"{T("Lieferzeit", "Lead time")}: {lieferzeit}"));
            }
        }
        return [.. Enumerable.Range(0, Math.Max(links.Count, rechts.Count)).Select(i => new Tabellenzeile(
            i == 0 ? Einzeilig(p.Nummer) : null,
            i < links.Count ? links[i] : null,
            i < rechts.Count ? rechts[i].Menge : null,
            i < rechts.Count ? rechts[i].Stueck : null,
            i < rechts.Count ? rechts[i].Lieferzeit : null))];
    }

    private string Stueckzahl(decimal wert) => Einzeilig(Belegsatz.Menge(new(wert, "STK"), _einheiten, _beleg.Sprache));

    /// <summary>Material, Maße, Oberfläche, Kanten, Werte je Stück; Maße ohne Tausendertrennung wie im Artikelstamm.</summary>
    private IEnumerable<string> Zuschnittzeilen(Zuschnitt z)
    {
        string Mass(decimal mm) => Belegsatz.Zahl(mm, 0, 3, _beleg.Sprache, gruppen: false);
        string?[] zeilen =
        [
            Angabe(T("Material", "Material"), z.Material),
            $"{T("Maße", "Size")}: {Mass(z.LaengeMm)}\u00A0×\u00A0{Mass(z.BreiteMm)}\u00A0×\u00A0{Mass(z.DickeMm)}\u00A0mm" + (z.DickentoleranzMm is { } t ? $", {T("Dicke", "thickness")}\u00A0±\u00A0{Mass(t)}\u00A0mm" : ""),
            Angabe(T("Oberfläche", "Surface"), z.Oberflaeche),
            Angabe(T("Kanten", "Edges"), z.Kanten),
            Angabe(T("Je Stück", "Per piece"), string.Join(", ", new[]
            {
                z.FlaecheM2 is { } f ? Belegsatz.Zahl(f, 0, 6, _beleg.Sprache) + "\u00A0m²" : null,
                z.GewichtKg is { } g ? Belegsatz.Zahl(g, 0, 3, _beleg.Sprache) + "\u00A0kg" : null,
            }.OfType<string>())),
        ];
        return zeilen.OfType<string>();
    }

    private string? Angabe(string bezeichnung, string? wert) => Einzeilig(wert) is { Length: > 0 } text ? $"{bezeichnung}: {text}" : null;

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
        if (z.Menge is { } m)
        {
            Rechtsbuendig(Links + MengeRechts, y, 9, MengeRechts - Textspalte - Textbreite - Spaltenluft, Einzeilig(Belegsatz.Menge(m.Menge, _einheiten, _beleg.Sprache)));
            Rechtsbuendig(Links + PreisRechts, y, 9, PreisRechts - MengeRechts - Spaltenluft,
                Einzeilig($"{Belegsatz.Geld(m.Preis.Betrag, _beleg.Waehrung, _beleg.Sprache, 6)} {Belegsatz.JePreiseinheit(m.Preis, _einheiten, _beleg.Sprache)}"));
            Betrag(y, m.Wert);
        }
        if (z.Stueck is { } stueck)
        {
            Rechtsbuendig(Links + MengeRechts, y, 8, MengeRechts - Textspalte - Textbreite - Spaltenluft, stueck, grau: true);
        }
        if (z.Lieferzeit is { } lieferzeit)
        {
            Rechtsbuendig(Rechts, y, 8, Satzbreite - Textspalte - Textbreite - Spaltenluft, lieferzeit, grau: true);
        }
    }

    private void Betrag(double y, decimal wert, bool fett = false) =>
        Rechtsbuendig(Rechts, y, 9, Satzbreite - PreisRechts - Spaltenluft, Belegsatz.Geld(wert, _beleg.Waehrung, _beleg.Sprache), fett);

    private void Tabellenkopf()
    {
        _y += Zeile;
        var y = _y - 3;
        Seite.Add(new Textelement(Links, y, 8, T("Pos.", "Item"), Fett: true));
        Seite.Add(new Textelement(Links + Textspalte, y, 8, T("Bezeichnung", "Description"), Fett: true));
        Rechtsbuendig(Links + MengeRechts, y, 8, 60, T("Menge", "Quantity"), fett: true);
        Rechtsbuendig(Links + PreisRechts, y, 8, 100, T("Preis", "Price"), fett: true);
        Rechtsbuendig(Rechts, y, 8, 60, T("Betrag", "Amount"), fett: true);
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
        Rechtsbuendig(Links + PreisRechts, _y - 3, 9, 200, T("Übertrag", "Carried forward"));
        Betrag(_y - 3, _laufend);
        _y += 2;
    }

    private void Summenblock()
    {
        if (!MitSumme)
        {
            return;
        }
        const double breite = 200;
        var zeilen = _beleg.Summe.Select(z => (z.Betrag, Fett: z.Art == Summenart.Ergebnis,
            Text: Belegsatz.Umbrechen(Einzeilig(z.Bezeichnung), z.Art == Summenart.Ergebnis ? Schrift.Fett : Schrift.Normal, 9, breite))).ToList();
        if (_y + 6 + zeilen.Sum(z => (z.Text.Count * Zeile) + 4) > _unten)
        {
            SeitenwechselInTabelle();
        }
        _y += 6;
        foreach (var (betrag, fett, text) in zeilen)
        {
            if (fett)
            {
                Seite.Add(new Linie(Links + PreisRechts - breite, _y + 1, Rechts, _y + 1, 0.6));
            }
            _y += 2;
            foreach (var (t, i) in text.Select((t, i) => (t, i)))
            {
                _y += Zeile;
                Seite.Add(new Textelement(Links + PreisRechts - breite, _y - 3, 9, t, fett));
                if (i == text.Count - 1)
                {
                    Betrag(_y - 3, betrag, fett);
                }
            }
            _y += 2;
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
                seite.AddRange(zeilen.Select((z, i) => new Textelement(x, _fussOben + 4 + (i * Fusszeile), 7, z, Grau: true)));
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
