using System.Text;
using System.Text.RegularExpressions;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>
/// Anfrage als Brief (PDF): erkennt, dass ein Blatt keine Zeichnung ist, und macht aus der Lage der Wörter wieder Zeilen und Tabellen. Was die Spalten
/// bedeuten und welche Zeile eine Summe ist, entscheidet der Aufrufer; hier geht es nur darum, was zusammengehört.
/// </summary>
internal static partial class Tabellenleser
{
    private const int MaxSpalten = 30;

    /// <summary>Mehr Tabellen hat kein Brief; ohne Grenze würde eine Seite voller Überschriften teuer.</summary>
    private const int MaxTabellen = 20;

    /// <summary>Überschriften einer Teiletabelle in Vergleichsform (<see cref="Beschriftungen.Normal"/>, ohne Ziffern).</summary>
    private static readonly HashSet<string> Nummernspalten = Menge("zeichnungsnummer zeichnungsnr zeichnung zeichnnr zeichnr zngnr zng zchnr drawingnumber drawingno drawing dwgno dwgnr dwg drgno teilenummer teilenr teilnummer teilnr partnumber partno artikelnummer artikelnr sachnummer sachnr materialnummer materialnr"),
        Mengenspalten = Menge("menge mengen stueckzahl stueckzahlen losgroesse losgroessen stueck stk anzahl bedarf jahresbedarf mengestk mengestueck quantity quantities qty qtypcs pcs staffel staffelmengen"),
        Zaehlspalten = Menge("pos position posnr lfd lfdnr nr no item itemno"),
        Uebrige = Menge("zeichnungsindex aenderungsindex index idx revision rev revno ind aenderungsstand zeichnungsstand issue kundensachnummer kundenartikelnummer bestellnummer bestellnr bezeichnung benennung beschreibung teilebezeichnung artikelbezeichnung description designation title name partname "
            + "teil part artikel werkstoff material guete grade oberflaeche oberflaechenbehandlung beschichtung surface finish coating behandlung gewicht gewichtkg stueckgewicht masse weight weightkg kg wunschtermin liefertermin termin lieferdatum deliverydate delivery duedate requireddate "
            + "verfahren bemerkung bemerkungen kommentar hinweis notiz remark remarks comment note einheit eh me unit uom preis einzelpreis stueckpreis gesamtpreis price unitprice totalprice eur");

    /// <summary>Beschriftungen im Kopf eines Briefs.</summary>
    private static readonly HashSet<string> Briefangaben = Menge("anfragenr anfragenummer anfrage rfqno rfqnr rfq inquiryno enquiryno datum date ansprechpartner ansprechpartnerin bearbeiter bearbeiterin sachbearbeiter einkaeufer einkaeuferin kontakt contact contactperson buyer telefon tel phone email fax "
        + "angebotsfrist abgabefrist angebotsabgabe abgabetermin angebotbis angebotsabgabebis quotationdue quotedue duedate liefertermin wunschtermin lieferdatum ihrzeichen unserzeichen kundennr kundennummer lieferantennr lieferantennummer supplierno seite page projekt");

    private static HashSet<string> Menge(string woerter) => new(woerter.Split(' '), StringComparer.Ordinal);

    [GeneratedRegex(@"sehr geehrte|guten tag|\bhallo\b|dear (sir|madam|ms|mr|mrs|all|\w+ team)|freundliche[nm]? gr(ü|u|ue)(ß|ss|b)|\b(kind|best) regards|yours (sincerely|faithfully)|bitten (wir )?(sie )?um (ihr|ein) angebot|\b(ihr|your)( beste[sn]?| best)? (angebot|offer|quot\w+)\b|bitte bieten sie|please (quote|submit|send|provide)|request for (quotation|quote)|\bpreisanfrage\b|\banfrage[- ]?(nr|nummer)|\brfq\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Briefwort();

    [GeneratedRegex(@"\b(angebot|anfrage|quotation|inquiry|enquiry|liefertermin|lieferbedingung\w*|zahlungsbedingung\w*|payment terms|delivery|telefon|phone|ansprechpartner\w*|einkauf|purchasing|iban|ust-?id\w*|gesch(ä|a)ftsf(ü|u)hr\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Nebenwort();

    [GeneratedRegex(@"\b(ma(ß|ss|b)stab|scale|iso ?1302|iso ?13715|(allgemeintoleranz\w*|general tolerances?)(\W+(nach\W+|to\W+)?(din\W+)?(en\W+)?iso ?2768)?|iso ?2768|freima(ß|ss)\w*|gezeichnet|gez\.|drawn( by)?|gepr(ü|u)ft|checked( by)?|werkst(ü|u)ckkanten|projektion|projection)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zeichnungswort();

    [GeneratedRegex(@"^(zwischen|gesamt)?summe\b|^(ins)?gesamt([- ]?(menge|betrag|preis|wert|gewicht|stückzahl|anzahl))?\b|^(sub|grand )?total\b|^(ü|ue|u)bertrag\b|^vortrag\b|^(carried|brought) forward\b|^(netto|brutto|mwst|ust)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Summenwort();

    [GeneratedRegex(@"^\s*(seite|page|blatt)\s*:?\s*\d+(\s*(von|of|/)\s*\d+)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Seitenzahl();

    [GeneratedRegex(@"^[\d.,' ]+(\s*(stk|stück|st|pcs|x))?\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zahl();

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Ziffern();

    // ---------- Brief oder Zeichnung ----------

    /// <summary>
    /// Ist das erste Blatt ein Brief? Anrede, Gruß oder die Bitte um ein Angebot sprechen dafür, Angaben eines Schriftfelds dagegen. Im Zweifel bleibt es
    /// eine Zeichnung: Dort fehlt dann nur das Schriftfeld, während eine als Brief gelesene Zeichnung erfundene Teile brächte.
    /// </summary>
    public static bool IstAnschreiben(Rohdokument dokument) => dokument.Seiten is [var erste, ..] && IstBrief(erste);

    private static bool IstBrief(Rohseite seite)
    {
        var text = string.Join('\n', Zeilen(seite).Select(z => string.Join(' ', z.Woerter.Select(w => w.T))));
        var (brief, neben, zeichnung) = (Arten(Briefwort(), text), Arten(Nebenwort(), text), Arten(Zeichnungswort(), text));
        // Maschinell gedruckte Anfragen kommen ohne Anrede und Gruß aus; eine Positionstabelle ohne jede Angabe eines Schriftfelds genügt dann.
        if (brief == 0 && zeichnung == 0 && neben > 0)
        {
            var (zeilen, senkrecht) = (Zeilen(seite), seite.Linien.Where(l => l.X1 == l.X2).ToList());
            return Enumerable.Range(0, zeilen.Count).Any(i => IstKopf(zeilen, i, senkrecht, seite.Quelle == Textquelle.Texterkennung ? 1.7 : 1) is not null);
        }
        return brief > 0 && (2 * brief) + Math.Min(2, neben) - (2 * zeichnung) >= 2 && brief + neben >= 2;
    }

    private static bool IstZeichnung(Rohseite seite)
    {
        var text = string.Join(' ', seite.Woerter.Select(w => w.T));
        return Arten(Zeichnungswort(), text) >= 2 && Arten(Briefwort(), text) == 0;
    }

    private static int Arten(Regex muster, string text) => muster.Matches(text).Select(m => m.Value.ToLowerInvariant()).Distinct().Count();

    // ---------- Seiten ----------

    private sealed record Zeile(int Nummer, List<Rohwort> Woerter, double Mitte, double Hoehe)
    {
        public string Text => string.Join(' ', Woerter.Select(w => w.T));
    }

    private sealed record Stueck(string Text, double Links, double Rechts, int Sicherheit);

    /// <param name="Grenzen">Trennt Spalte i von Spalte i + 1.</param>
    private sealed record Spalten(IReadOnlyList<string> Titel, IReadOnlyList<double> Grenzen, bool Liniert)
    {
        public int Zaehler { get; } = Finde(Titel, Zaehlspalten);

        public int Nummer { get; } = Finde(Titel, Nummernspalten);

        public int Menge { get; } = Finde(Titel, Mengenspalten);

        private static int Finde(IReadOnlyList<string> titel, HashSet<string> namen) => titel.ToList().FindIndex(t => namen.Contains(Form(t)));

        public int Zu(Rohwort w)
        {
            var mitte = w.X + (w.B / 2);
            var i = 0;
            while (i < Grenzen.Count && mitte > Grenzen[i])
            {
                i++;
            }
            return i;
        }
    }

    /// <summary>Eine Zeile der Datei, in Zellen zerlegt; mehrere davon sind eine Tabellenzeile.</summary>
    private sealed record Zellzeile(Zeile Zeile, string[] Zellen, int Sicherheit)
    {
        public bool Summe => Zellen.Any(c => Summenwort().IsMatch(c));
    }

    private sealed class Tabelle(Spalten spalten, int nummer)
    {
        public Spalten Spalten { get; } = spalten;

        public int Nummer { get; } = nummer;

        public List<(int Seite, List<Zellzeile> Teile)> Zeilen { get; } = [];
    }

    public static Schriftstueck Lesen(Rohdokument dokument)
    {
        var ausgabe = new List<Schriftzeile>();
        var hinweise = new List<string>();
        var wiederkehrend = new HashSet<(string, int)>();
        Tabelle? offen = null;
        var tabellen = 0;
        if (dokument.Seitenzahl > dokument.Seiten.Count)
        {
            hinweise.Add($"Gelesen sind nur die ersten {dokument.Seiten.Count} von {dokument.Seitenzahl} Seiten. Teile auf den übrigen Seiten fehlen.");
        }
        foreach (var seite in dokument.Seiten)
        {
            if (seite.Nummer > 1 && IstZeichnung(seite))
            {
                hinweise.Add($"Seite {seite.Nummer} sieht wie eine Zeichnung aus und ist nicht gelesen.");
                offen = null;
                continue;
            }
            var weite = seite.Quelle == Textquelle.Texterkennung ? 1.7 : 1;
            var senkrecht = seite.Linien.Where(l => l.X1 == l.X2).OrderBy(l => l.X1).ToList();
            var waagerecht = seite.Linien.Where(l => l.Y1 == l.Y2).OrderBy(l => l.Y1).ToList();
            var zeilen = Zeilen(seite);
            var frei = new List<Zeile>();
            var bausteine = new List<(int Ab, Action Schreiben)>();
            void FreiAblegen()
            {
                if (frei.Count > 0)
                {
                    var text = frei.Where(z => !Seitenzahl().IsMatch(z.Text) && wiederkehrend.Add((Ziffern().Replace(z.Text, "#"), (int)Math.Round(z.Mitte / 4)))).ToList();
                    bausteine.Add((frei[0].Nummer, () => ausgabe.AddRange(Freitext(text, seite.Nummer, senkrecht, weite))));
                    frei = [];
                }
            }
            var i = 0;
            while (i < zeilen.Count)
            {
                var (kopf, hoehe) = tabellen < MaxTabellen ? Kopf(zeilen, i, senkrecht, weite) : (null, 0);
                Tabelle? hier = null;
                if (kopf is not null)
                {
                    var gleiche = offen is not null && offen.Spalten.Titel.Select(Form).SequenceEqual(kopf.Titel.Select(Form));
                    tabellen++;
                    hier = new(kopf, gleiche ? offen!.Nummer : tabellen);
                    if (!gleiche)
                    {
                        offen = null;
                    }
                }
                else if (offen is not null && Setzt(offen, zeilen[i], senkrecht, weite))
                {
                    // Neue Seite ohne wiederholte Überschriften: dieselben Spalten gelten weiter.
                    (hier, hoehe) = (new(offen.Spalten, offen.Nummer), 0);
                }
                if (hier is null)
                {
                    frei.Add(zeilen[i++]);
                    continue;
                }
                var (ende, dazwischen) = Fuellen(hier, seite, zeilen, i + hoehe, senkrecht, waagerecht, weite, offen);
                FreiAblegen();
                var (fortsetzung, tabelle, kopfzeile) = (offen is not null, hier, zeilen[i]);
                bausteine.Add((zeilen[i].Nummer, () =>
                {
                    if (!fortsetzung)
                    {
                        ausgabe.Add(new(string.Join('\t', tabelle.Spalten.Titel), kopfzeile.Nummer, [.. tabelle.Spalten.Titel], tabelle.Nummer, seite.Nummer, kopfzeile.Woerter.Min(w => w.S)));
                    }
                    ausgabe.AddRange(tabelle.Zeilen.Select(z => Ausgabe(z.Teile, tabelle, seite.Nummer)));
                }
                ));
                frei.AddRange(dazwischen);
                offen = hier;
                i = Math.Max(ende, i + 1);
            }
            FreiAblegen();
            bausteine.ForEach(b => b.Schreiben());
        }
        var erkannt = dokument.Seiten.Any(s => s.Quelle == Textquelle.Texterkennung);
        if (erkannt)
        {
            hinweise.Add("Scan: Werte aus der Texterkennung bitte mit dem Schreiben vergleichen.");
        }
        return ausgabe.Count == 0
            ? new(Auslesestand.OhneAngaben, "In dem Schreiben wurde kein Text erkannt.", null, [], [], hinweise, erkannt)
            : new(Auslesestand.Gelesen, null, null, [.. Zusammen(ausgabe).Take(Rohgrenzen.MaxZeilen)], [], hinweise, erkannt);
    }

    /// <summary>Zeilen derselben Tabelle auf mehreren Seiten stehen hintereinander, auch wenn Fuß- und Kopfzeilen der Seite dazwischenliegen.</summary>
    private static IEnumerable<Schriftzeile> Zusammen(List<Schriftzeile> zeilen)
    {
        var fertig = new HashSet<int>();
        var jeTabelle = zeilen.Where(z => z.Tabelle > 0).ToLookup(z => z.Tabelle);
        foreach (var z in zeilen)
        {
            if (z.Tabelle == 0)
            {
                yield return z;
            }
            else if (fertig.Add(z.Tabelle))
            {
                foreach (var t in jeTabelle[z.Tabelle])
                {
                    yield return t;
                }
            }
        }
    }

    private static List<Zeile> Zeilen(Rohseite seite)
    {
        var zeilen = new List<Zeile>();
        var aktuell = new List<Rohwort>();
        double mitte = 0, hoehe = 0;
        void Fertig()
        {
            if (aktuell.Count > 0)
            {
                zeilen.Add(new(zeilen.Count + 1, [.. aktuell.OrderBy(w => w.X)], mitte, hoehe));
            }
        }
        // Striche und Punkte sitzen tiefer und sind niedriger; sie bestimmen die Zeile nicht.
        foreach (var w in seite.Woerter.Where(w => w.T.Length > 0).OrderBy(w => w.Y + (w.H / 2)))
        {
            var m = w.Y + (w.H / 2);
            if (aktuell.Count == 0 || m - mitte > 0.45 * Math.Max(hoehe, w.H))
            {
                Fertig();
                (aktuell, mitte, hoehe) = ([w], m, w.H);
                continue;
            }
            if (w.T.Any(char.IsLetterOrDigit))
            {
                mitte = ((mitte * aktuell.Count) + m) / (aktuell.Count + 1);
                hoehe = Math.Max(hoehe, w.H);
            }
            aktuell.Add(w);
        }
        Fertig();
        return zeilen;
    }

    private static string Form(string text)
    {
        var klammer = text.IndexOfAny(['(', '[']);
        return new([.. Beschriftungen.Normal(klammer > 0 ? text[..klammer] : text).Where(z => !char.IsDigit(z))]);
    }

    private static bool IstUeberschrift(string text) => Form(text) is { Length: > 0 } f && (Nummernspalten.Contains(f) || Mengenspalten.Contains(f) || Zaehlspalten.Contains(f) || Uebrige.Contains(f));

    private static bool Getrennt(Rohwort a, Rohwort b, double y, IEnumerable<Rohlinie> senkrecht) => senkrecht.Any(l => l.X1 > a.X + a.B - 0.4 && l.X1 < b.X + 0.4 && l.Y1 <= y && l.Y2 >= y);

    // ---------- Überschriften ----------

    private static (Spalten? Kopf, int Zeilen) Kopf(List<Zeile> zeilen, int i, List<Rohlinie> senkrecht, double weite) =>
        IstKopf(zeilen, i, senkrecht, weite) is { } k ? (Teilen(k.Zellen, zeilen, i, k.Hoehe, senkrecht, weite), k.Hoehe) : (null, 0);

    private static (List<Stueck> Zellen, int Hoehe)? IstKopf(List<Zeile> zeilen, int i, List<Rohlinie> senkrecht, double weite)
    {
        var zeile = zeilen[i];
        if (zeile.Woerter.Count is < 2 or > 60)
        {
            return null;
        }
        var (einzeln, abstaende) = Kopfzellen(zeile, senkrecht, weite);
        var bekannt = einzeln.Count(c => IstUeberschrift(c.Text));
        var (zellen, hoehe) = (einzeln, 1);
        if (i + 1 < zeilen.Count && zeilen[i + 1] is { Woerter.Count: <= 60 } naechste && naechste.Mitte - zeile.Mitte < 1.7 * Math.Max(zeile.Hoehe, naechste.Hoehe) && !naechste.Text.Any(char.IsDigit))
        {
            var (unten, _) = Kopfzellen(naechste, senkrecht, weite);
            var beide = Gestapelt(einzeln, unten);
            var (b2, u) = (beide.Count(c => IstUeberschrift(c.Text)), unten.Count(c => IstUeberschrift(c.Text)));
            if (u >= b2 && u > bekannt)
            {
                return null; // Die Überschriften beginnen erst eine Zeile tiefer.
            }
            if (b2 >= bekannt && b2 > u)
            {
                (zellen, hoehe, bekannt) = (beide, 2, b2);
            }
        }
        var formen = zellen.ConvertAll(c => Form(c.Text));
        var nummer = formen.Exists(Nummernspalten.Contains);
        var menge = formen.Exists(Mengenspalten.Contains);
        // Ein Satz über „Zeichnung, Index und Menge“ hat keine Lücken zwischen den Wörtern.
        return zellen.Count <= MaxSpalten && (bekannt >= 3 || (bekannt == 2 && nummer && menge)) && bekannt * 2 > zellen.Count && abstaende * 2 >= zellen.Count - 1
            ? (zellen, hoehe)
            : null;
    }

    /// <summary>Wörter zu Überschriften; „Menge 1 (Stk)“ bleibt eine Zelle, „Pos Zeichnung“ sind zwei.</summary>
    private static (List<Stueck> Zellen, int Abstaende) Kopfzellen(Zeile zeile, List<Rohlinie> senkrecht, double weite)
    {
        var zellen = new List<Stueck>();
        var w = zeile.Woerter;
        var linien = senkrecht.Where(l => l.Y1 <= zeile.Mitte && l.Y2 >= zeile.Mitte).ToList();
        var abstaende = 0;
        bool Dicht(int a, double faktor) => w[a + 1].X - (w[a].X + w[a].B) <= faktor * zeile.Hoehe * weite && !Getrennt(w[a], w[a + 1], zeile.Mitte, linien);
        for (var i = 0; i < w.Count;)
        {
            var laenge = 1;
            for (var n = Math.Min(3, w.Count - i); n > 1; n--)
            {
                if (Enumerable.Range(i, n - 1).All(a => Dicht(a, 0.6)) && IstUeberschrift(string.Concat(w.Skip(i).Take(n).Select(x => x.T))))
                {
                    laenge = n;
                    break;
                }
            }
            var teil = w.GetRange(i, laenge);
            var stueck = new Stueck(string.Join(' ', teil.Select(x => x.T)), teil[0].X, teil[^1].X + teil[^1].B, teil.Min(x => x.S));
            var dicht = i > 0 && Dicht(i - 1, 0.6);
            if (dicht && !IstUeberschrift(stueck.Text))
            {
                zellen[^1] = new($"{zellen[^1].Text} {stueck.Text}", zellen[^1].Links, stueck.Rechts, Math.Min(zellen[^1].Sicherheit, stueck.Sicherheit));
            }
            else
            {
                zellen.Add(stueck);
                abstaende += i > 0 && !dicht ? 1 : 0;
            }
            i += laenge;
        }
        return (zellen, abstaende);
    }

    /// <summary>Zweizeilige Überschriften: „Zeichnungs-“ über „nummer“.</summary>
    private static List<Stueck> Gestapelt(List<Stueck> oben, List<Stueck> unten)
    {
        var zellen = oben.ToList();
        foreach (var u in unten)
        {
            var i = zellen.FindIndex(o => Math.Min(o.Rechts, u.Rechts) - Math.Max(o.Links, u.Links) > 0);
            if (i < 0)
            {
                zellen.Add(u);
                continue;
            }
            var o = zellen[i];
            zellen[i] = new(Verbunden(o.Text, u.Text), Math.Min(o.Links, u.Links), Math.Max(o.Rechts, u.Rechts), Math.Min(o.Sicherheit, u.Sicherheit));
        }
        return [.. zellen.OrderBy(z => z.Links)];
    }

    /// <summary>Spaltengrenzen: senkrechte Linien, sonst die Lücke, durch die in den Zeilen darunter am wenigsten Wörter ragen.</summary>
    private static Spalten Teilen(List<Stueck> kopf, List<Zeile> zeilen, int i, int hoehe, List<Rohlinie> senkrecht, double weite)
    {
        var mitte = zeilen[i].Mitte;
        var linien = new List<double>();
        foreach (var x in senkrecht.Where(l => l.Y1 <= mitte && l.Y2 >= mitte).Select(l => l.X1))
        {
            if (linien.Count == 0 || x - linien[^1] > 1)
            {
                linien.Add(x);
            }
        }
        if (Enumerable.Range(0, kopf.Count - 1).All(k => linien.Exists(x => x > kopf[k].Rechts - 0.6 && x < kopf[k + 1].Links + 0.6)))
        {
            // Auch Spalten ohne Überschrift bekommen ihren Platz, sonst rutscht ihr Inhalt in die Nachbarspalte.
            var innen = linien.Where(x => x > kopf[0].Rechts - 0.6 && x < kopf[^1].Links + 0.6).ToList();
            innen.AddRange(linien.Where(x => x >= kopf[^1].Links + 0.6).Take(1));
            var titel = Enumerable.Range(0, innen.Count + 1).Select(s => string.Join(' ', kopf.Where(k => (k.Links + k.Rechts) / 2 is var m && (s == 0 || m > innen[s - 1]) && (s == innen.Count || m <= innen[s])).Select(k => k.Text))).ToList();
            return new(titel, innen, true);
        }
        var probe = zeilen.Skip(i + hoehe).Take(80).TakeWhile((z, n) => n == 0 || z.Mitte - zeilen[i + hoehe + n - 1].Mitte < 14)
            .Where(z => z.Woerter.Count >= 2 && Stuecke(z, senkrecht, 0.8 * weite).Count >= Math.Max(2, kopf.Count / 2)).SelectMany(z => z.Woerter.Take(200)).ToList();
        var grenzen = new List<double>();
        for (var k = 0; k + 1 < kopf.Count; k++)
        {
            var (a, b) = (kopf[k], kopf[k + 1]);
            var (von, bis) = (Math.Max(a.Links + 1, grenzen.Count > 0 ? grenzen[^1] + 0.5 : double.MinValue), b.Rechts - 0.5);
            double bester = (a.Rechts + b.Links) / 2, bestePunkte = double.MaxValue, laufAb = 0;
            var laufPunkte = -1.0;
            void Schluss(double x)
            {
                // Von gleich guten Stellen zählt die breiteste Lücke; eine Lücke zwischen den Überschriften selbst geht vor.
                var punkte = laufPunkte - Math.Min(0.9, (x - laufAb) / 50);
                if (laufPunkte >= 0 && punkte < bestePunkte)
                {
                    (bester, bestePunkte) = ((laufAb + x) / 2, punkte);
                }
            }
            for (var x = von; x < bis; x += 0.5)
            {
                var punkte = probe.Count(w => w.X + 0.2 < x && w.X + w.B - 0.2 > x) + (x > a.Rechts && x < b.Links ? 0 : 1);
                if (punkte != laufPunkte)
                {
                    Schluss(x);
                    (laufPunkte, laufAb) = (punkte, x);
                }
            }
            Schluss(bis);
            grenzen.Add(bester);
        }
        return new([.. kopf.Select(k => k.Text)], grenzen, false);
    }

    // ---------- Zeilen der Tabelle ----------

    private static Zellzeile Zerlegt(Zeile zeile, Spalten spalten)
    {
        var zellen = new List<Rohwort>[spalten.Titel.Count];
        foreach (var w in zeile.Woerter)
        {
            (zellen[spalten.Zu(w)] ??= []).Add(w);
        }
        // Die laufende Nummer entscheidet nichts; schlecht gelesen macht sie die übrigen Werte nicht unsicher.
        var sicherheit = zeile.Woerter.Where(w => w.T.Any(char.IsLetterOrDigit) && spalten.Zu(w) != spalten.Zaehler).Select(w => w.S).DefaultIfEmpty(100).Min();
        return new(zeile, [.. zellen.Select(z => z is null ? "" : string.Join(' ', z.Select(w => w.T)))], sicherheit);
    }

    /// <summary>Läuft der Text ohne Lücke über Spaltengrenzen hinweg, ist es keine Tabellenzeile, sondern eine Zwischenüberschrift oder ein Satz.</summary>
    private static bool IstText(Zeile zeile, Spalten spalten, Zellzeile z, List<Rohlinie> senkrecht, double weite)
    {
        var gefuellt = z.Zellen.Count(c => c.Length > 0);
        var ueber = 0;
        for (var i = 0; i + 1 < zeile.Woerter.Count; i++)
        {
            var (a, b) = (zeile.Woerter[i], zeile.Woerter[i + 1]);
            ueber += spalten.Zu(a) != spalten.Zu(b) && b.X - (a.X + a.B) < 0.55 * zeile.Hoehe * weite && !Getrennt(a, b, zeile.Mitte, senkrecht) ? 1 : 0;
        }
        return (ueber > 0 && (ueber >= 3 || gefuellt <= ueber + 1))
            || (gefuellt == 1 && !z.Summe && (zeile.Text.EndsWith(':') || (spalten.Zaehler >= 0 && z.Zellen[spalten.Zaehler].Any(char.IsLetter) && z.Zellen[spalten.Zaehler].Length > 3)));
    }

    private static bool Beginnt(Zellzeile z, Spalten s, Zellzeile? davor)
    {
        bool Voll(int spalte) => spalte >= 0 && z.Zellen[spalte].Length > 0;
        if (z.Summe)
        {
            return true;
        }
        if (Voll(s.Zaehler))
        {
            return z.Zellen[s.Zaehler].Any(char.IsLetterOrDigit);
        }
        if (Voll(s.Nummer) && davor is not null && davor.Zellen[s.Nummer] is [.., '-' or '/' or '_' or '.'])
        {
            return false; // umgebrochene Nummer
        }
        return s.Zaehler >= 0 ? Voll(s.Nummer) && Voll(s.Menge) : Voll(s.Nummer) || (Voll(s.Menge) && z.Zellen.Count(c => c.Length > 0) >= 2);
    }

    /// <summary>Passt die Zeile oben auf der nächsten Seite in die Spalten der vorigen?</summary>
    private static bool Setzt(Tabelle offen, Zeile zeile, List<Rohlinie> senkrecht, double weite)
    {
        var (s, z) = (offen.Spalten, Zerlegt(zeile, offen.Spalten));
        return !IstText(zeile, s, z, senkrecht, weite) && z.Zellen.Count(c => c.Length > 0) >= 3
            && (s.Zaehler < 0 || (z.Zellen[s.Zaehler].Length is > 0 and <= 6 && z.Zellen[s.Zaehler].Any(char.IsDigit)))
            && (s.Nummer < 0 || z.Zellen[s.Nummer].Any(char.IsDigit)) && (s.Menge < 0 || z.Zellen[s.Menge].Any(char.IsDigit));
    }

    /// <summary>Liest ab Zeile <paramref name="ab"/> bis zum Ende der Tabelle; Sätze und Zwischenüberschriften darin kommen als Text zurück.</summary>
    private static (int Ende, List<Zeile> Dazwischen) Fuellen(Tabelle t, Rohseite seite, List<Zeile> zeilen, int ab, List<Rohlinie> senkrecht, List<Rohlinie> waagerecht, double weite, Tabelle? voriger)
    {
        var s = t.Spalten;
        var unten = seite.Hoehe;
        if (s.Liniert && ab > 0)
        {
            // Die Tabelle reicht so weit wie ihre Linien; Stücke, die aneinanderstoßen, zählen zusammen.
            unten = zeilen[ab - 1].Mitte;
            foreach (var l in senkrecht.OrderBy(l => l.Y1).Where(l => s.Grenzen.Any(g => Math.Abs(g - l.X1) < 1)))
            {
                unten = l.Y1 <= unten + 2 ? Math.Max(unten, l.Y2) : unten;
            }
        }
        var (gelesen, dazwischen, wartend) = (new List<Zellzeile>(), new List<Zeile>(), new List<Zeile>());
        var i = ab;
        var ende = ab;
        for (; i < zeilen.Count; i++)
        {
            var zeile = zeilen[i];
            var abstand = i > ab ? zeile.Mitte - zeilen[i - 1].Mitte : 0;
            // Nach Summe oder Gruß kommt nur dann noch etwas zur Tabelle, wenn es wieder eine Position ist.
            if (!s.Liniert && (Briefwort().IsMatch(zeile.Text) || (gelesen is [.., { Summe: true }] && !Beginnt(Zerlegt(zeile, s), s, null) && !IstText(zeile, s, Zerlegt(zeile, s), senkrecht, weite))))
            {
                break;
            }
            if ((s.Liniert ? zeile.Mitte > unten : abstand > Math.Max(14, 4 * zeile.Hoehe)) || (i > ab && IstKopf(zeilen, i, senkrecht, weite) is not null))
            {
                break;
            }
            var z = Zerlegt(zeile, s);
            if (IstText(zeile, s, z, senkrecht, weite))
            {
                wartend.Add(zeile);
                // Drei Zeilen Text hintereinander sind keine Zwischenüberschrift mehr.
                if (!s.Liniert && wartend.Count >= 3)
                {
                    break;
                }
                continue;
            }
            // Nach einem Satz geht es nur mit einer echten Tabellenzeile weiter.
            if (!s.Liniert && wartend.Count > 0 && (z.Zellen.Count(c => c.Length > 0) < 2 || !(Beginnt(z, s, null) && (z.Summe || s.Menge < 0 || z.Zellen[s.Menge].Length > 0))))
            {
                break;
            }
            dazwischen.AddRange(wartend);
            wartend.Clear();
            gelesen.Add(z);
            ende = i + 1;
        }
        Gruppieren(t, seite.Nummer, gelesen, waagerecht, voriger);
        return (s.Liniert ? i : ende, s.Liniert ? [.. dazwischen, .. wartend] : dazwischen);
    }

    private static void Gruppieren(Tabelle t, int seite, List<Zellzeile> zeilen, List<Rohlinie> waagerecht, Tabelle? voriger)
    {
        var s = t.Spalten;
        if (zeilen.Count == 0)
        {
            return;
        }
        var (links, rechts) = (zeilen.Min(z => z.Zeile.Woerter[0].X), zeilen.Max(z => z.Zeile.Woerter[^1].X + z.Zeile.Woerter[^1].B));
        var striche = waagerecht.Where(l => Math.Min(l.X2, rechts) - Math.Max(l.X1, links) > 0.7 * (rechts - links)).Select(l => l.Y1).ToList();
        var fach = zeilen.ConvertAll(z => striche.Count(y => y < z.Zeile.Mitte));
        var anfang = zeilen.Select((z, i) => Beginnt(z, s, i > 0 && fach[i] == fach[i - 1] ? zeilen[i - 1] : null)).ToList();
        // Trennt jede Zeile ein Strich, gehört alles zwischen zwei Strichen zusammen, auch wenn die Nummer mittig neben zwei Zeilen Text steht.
        var gerastert = fach.Distinct().Count() is var faecher && faecher > 1 && Enumerable.Range(0, zeilen.Count).Where(i => anfang[i]).GroupBy(i => fach[i]).All(g => g.Count() == 1);
        List<Zellzeile>? gruppe = null;
        var mitAnfang = false; // Die Gruppe hat schon ihre Nummer.
        // Je Zeile die nächste, die ein Teil beginnt.
        var naechste = new int[zeilen.Count];
        for (int i = zeilen.Count - 1, n = -1; i >= 0; i--)
        {
            naechste[i] = n = anfang[i] ? i : n;
        }
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i];
            bool neu;
            if (gerastert)
            {
                neu = i == 0 || fach[i] != fach[i - 1];
            }
            else if (anfang[i])
            {
                // Text knapp darüber ist schon in dieser Gruppe.
                neu = mitAnfang;
            }
            else
            {
                var naechster = naechste[i];
                var naeher = naechster > 0 && i > 0 && !zeilen[naechster].Summe && zeilen[naechster].Zeile.Mitte - z.Zeile.Mitte < 0.75 * (z.Zeile.Mitte - zeilen[i - 1].Zeile.Mitte);
                neu = (naeher && mitAnfang) || (gruppe is [{ Summe: true }, ..]);
            }
            // Eine Zelle, die über das Seitenende läuft, gehört zur letzten Zeile der vorigen Seite.
            if (i == 0 && !anfang[0] && voriger is { Zeilen: [.., var letzte] } && !letzte.Teile[0].Summe && voriger.Nummer == t.Nummer)
            {
                (gruppe, mitAnfang, neu) = (letzte.Teile, true, false);
            }
            if (neu || gruppe is null)
            {
                (gruppe, mitAnfang) = ([], false);
                t.Zeilen.Add((seite, gruppe));
            }
            gruppe.Add(z);
            mitAnfang |= anfang[i];
        }
    }

    private static Schriftzeile Ausgabe(List<Zellzeile> teile, Tabelle t, int seite)
    {
        var zellen = new string[t.Spalten.Titel.Count];
        for (var i = 0; i < zellen.Length; i++)
        {
            zellen[i] = teile.Select(z => z.Zellen[i]).Where(c => c.Length > 0).Aggregate("", (a, b) => a.Length == 0 ? b : i == t.Spalten.Menge && Zahl().IsMatch(b) && Zahl().IsMatch(a.Split('/')[^1].Trim()) ? $"{a} / {b}" : Verbunden(a, b, i == t.Spalten.Nummer));
        }
        return new(string.Join('\t', zellen), teile[0].Zeile.Nummer, zellen, t.Nummer, seite, teile.Min(z => z.Sicherheit));
    }

    /// <summary>Zwei Zeilen einer Zelle: „Führungs-“ und „buchse“ ergeben ein Wort, der Bindestrich einer Nummer bleibt.</summary>
    private static string Verbunden(string a, string b, bool nummer = false) =>
        nummer && a[^1] is ('-' or '/' or '_' or '.') ? a + b
        : a is [.., var davor, '-'] && char.IsLetter(davor) ? char.IsLower(b[0]) && !b.StartsWith("und ", StringComparison.Ordinal) ? a[..^1] + b : a + (char.IsLower(b[0]) ? " " : "") + b
        : $"{a} {b}";

    // ---------- Text neben Tabellen ----------

    private static List<Stueck> Stuecke(Zeile zeile, List<Rohlinie> senkrecht, double faktor)
    {
        var stuecke = new List<Stueck>();
        var teil = new List<Rohwort>();
        void Fertig() => stuecke.Add(new(string.Join(' ', teil.Select(w => w.T)), teil[0].X, teil[^1].X + teil[^1].B, teil.Where(w => w.T.Any(char.IsLetterOrDigit)).Select(w => w.S).DefaultIfEmpty(100).Min()));
        foreach (var w in zeile.Woerter)
        {
            if (teil.Count > 0 && (w.X - (teil[^1].X + teil[^1].B) > faktor * zeile.Hoehe || Getrennt(teil[^1], w, zeile.Mitte, senkrecht)))
            {
                Fertig();
                teil = [];
            }
            teil.Add(w);
        }
        Fertig();
        return stuecke;
    }

    /// <summary>„Belegnummer“, „Vorgangsdatum“: Auch eine unbekannte Beschriftung gehört zu dem, was daneben steht; allein sähe ihr Wert wie eine Teilenummer aus.</summary>
    [GeneratedRegex(@"^\p{L}{3,20}(?:nummer|nr|number|no|datum|date|termin|zeichen)$", RegexOptions.CultureInvariant)]
    private static partial Regex BenannteAngabe();

    private static bool IstAngabe(Stueck s) => s.Text.EndsWith(':') || (s.Text.Length <= 40 && !s.Text.Contains(':', StringComparison.Ordinal) && Form(s.Text) is var f && (Briefangaben.Contains(f) || BenannteAngabe().IsMatch(f) || IstUeberschrift(s.Text)));

    /// <summary>
    /// Briefkopf in zwei Spalten: Anschrift links und Angaben rechts sind eigene Zeilen, eine Beschriftung und ihr Wert daneben oder darunter gehören zusammen.
    /// </summary>
    private static IEnumerable<Schriftzeile> Freitext(List<Zeile> zeilen, int seite, List<Rohlinie> senkrecht, double weite)
    {
        var stuecke = zeilen.ConvertAll(z => Stuecke(z, senkrecht, 1.3 * weite));
        for (var i = 0; i < zeilen.Count; i++)
        {
            var (zeile, hier) = (zeilen[i], stuecke[i]);
            Schriftzeile Neu(string text, int sicherheit) => new(text, zeile.Nummer, null, 0, seite, sicherheit);
            static string Paar(string angabe, string wert) => $"{angabe.TrimEnd(':', ' ')}: {wert}";
            if (hier.Count >= 2 && hier.TrueForAll(IstAngabe) && i + 1 < zeilen.Count && zeilen[i + 1].Mitte - zeile.Mitte < 3 * zeile.Hoehe * weite)
            {
                var werte = hier.ConvertAll(h => stuecke[i + 1].Find(u => Math.Min(h.Rechts, u.Rechts) - Math.Max(h.Links, u.Links) > 0));
                if (werte.TrueForAll(w => w is not null && !IstAngabe(w)) && werte.Distinct().Count() == hier.Count)
                {
                    for (var k = 0; k < hier.Count; k++)
                    {
                        yield return Neu(Paar(hier[k].Text, werte[k]!.Text), Math.Min(hier[k].Sicherheit, werte[k]!.Sicherheit));
                    }
                    i++;
                    continue;
                }
            }
            for (var k = 0; k < hier.Count; k++)
            {
                if (k + 1 < hier.Count && IstAngabe(hier[k]) && !IstAngabe(hier[k + 1]))
                {
                    yield return Neu(Paar(hier[k].Text, hier[k + 1].Text), Math.Min(hier[k].Sicherheit, hier[k + 1].Sicherheit));
                    k++;
                    continue;
                }
                yield return Neu(hier[k].Text, hier[k].Sicherheit);
            }
        }
    }
}
