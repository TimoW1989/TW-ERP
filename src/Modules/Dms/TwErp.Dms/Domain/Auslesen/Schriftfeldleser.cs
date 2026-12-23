using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>Wie ein Wert zu seiner Beschriftung gefunden wurde, die verlässlichste Art zuerst.</summary>
internal enum Zuordnung
{
    /// <summary>Im selben Kasten oder direkt hinter der Beschriftung.</summary>
    ImFeld,

    /// <summary>Im Kasten rechts neben der Beschriftung.</summary>
    Nachbarfeld,

    /// <summary>Nur nach der Lage, ohne Rahmen.</summary>
    Frei,

    /// <summary>Ohne Beschriftung an der gelernten Stelle.</summary>
    Vorlage,
}

/// <summary>Möglicher Wert eines Feldes auf einer Seite.</summary>
internal sealed record Kandidat(
    Zeichnungsfeld Feld, string Wert, Wertguete Guete, Zuordnung Art, Beschriftungstreffer? Beschriftung, Flaeche Lage, int Seite, Textquelle Quelle, int Sicherheit, bool Mehrdeutig)
{
    public bool GelernteLage { get; init; }

    /// <summary>Wo der Wert samt Umgebung steht, für den zweiten Blick der Texterkennung.</summary>
    public Flaeche? Bereich { get; init; }

    /// <summary>Ergebnis des zweiten Blicks; null, wenn es keinen gab.</summary>
    public bool? ZweiteLesungGleich { get; init; }

    /// <summary>Kleiner ist besser.</summary>
    public int Rang => (Beschriftung is { Art.Stark: false } ? 100 : 0) + (GelernteLage ? 0 : 20) + ((int)Art * 10) + (Guete == Wertguete.Gut ? 0 : 5) + (Beschriftung is { Unscharf: true } ? 3 : 0) + (Seite > 1 ? 50 : 0);
}

/// <summary>Findet die Angaben im Schriftfeld: Beschriftung erkennen, Wert über Kästen und Lage zuordnen, Quellen vergleichen.</summary>
internal static class Schriftfeldleser
{
    private sealed record Marke(Abschnitt Abschnitt, Beschriftungstreffer Treffer);

    private sealed record Seitenlesung(Blattbild Blatt, List<Kandidat> Kandidaten, HashSet<Zeichnungsfeld> Leer, HashSet<Zeichnungsfeld> Beschriftet, List<string> Aenderungen, Dictionary<Zeichnungsfeld, (Flaeche Bereich, Beschriftungstreffer Marke)> OhneWert)
    {
        /// <summary>Unterlegene Lesungen derselben Stelle; sie erscheinen als weitere Werte.</summary>
        public List<Kandidat> Verworfen { get; } = [];

        /// <summary>Felder eines Scans, deren Kasten nachweislich leer ist oder einen Strich enthält.</summary>
        public HashSet<Zeichnungsfeld> Unbedruckt { get; } = [];
    }

    /// <summary>Wurde auf keiner Seite eine Beschriftung eines gesuchten Feldes gefunden, lohnt die Texterkennung auch bei Seiten mit Text.</summary>
    public static bool OhneSchriftfeld(Rohdokument dokument) => dokument.Seiten.All(s => Lesen(new(s), []).Beschriftet.Count == 0);

    public static (IReadOnlyList<Feldergebnis> Felder, decimal? GewichtKg, IReadOnlyList<string> Hinweise) Auswerten(
        Rohdokument dokument, string dateiname, IReadOnlyList<Schriftfeldlage> vorlagen, IReadOnlyList<Nachlesung> nachlesungen)
    {
        var wirksam = vorlagen.Where(v => v.Bestaetigt >= Vorlagenregeln.Mindestens).ToList();
        var seiten = dokument.Seiten.Select(s => Lesen(new(s), wirksam)).ToList();
        if (seiten.Count > 0)
        {
            Abgleichen(seiten[0], nachlesungen);
        }
        var hinweise = new List<string>();
        var mehrere = Nummern(seiten).Count > 1;
        if (mehrere)
        {
            hinweise.Add("Die Datei enthält Seiten mit verschiedenen Zeichnungsnummern.");
        }
        if (dokument.Seitenzahl > dokument.Seiten.Count)
        {
            hinweise.Add($"Gelesen sind nur die ersten {dokument.Seiten.Count} von {dokument.Seitenzahl} Seiten.");
        }
        if (dokument.Seiten.Any(s => s.Quelle == Textquelle.Texterkennung))
        {
            hinweise.Add("Scan: Werte aus der Texterkennung bitte mit der Zeichnung vergleichen.");
        }
        var felder = new List<Feldergebnis>();
        string? nummer = null;
        var nummerBestaetigt = false;
        decimal? gewicht = null;
        foreach (var feld in Enum.GetValues<Zeichnungsfeld>())
        {
            var (ergebnis, bester) = Feld(feld, seiten, dateiname, nummer, nummerBestaetigt, mehrere);
            felder.Add(ergebnis);
            if (feld == Zeichnungsfeld.Zeichnungsnummer && ergebnis.Vorschlag is { } v)
            {
                nummer = v.Wert;
                nummerBestaetigt = Dateinamensquelle.Nummer(dateiname, v.Wert) == Namensbefund.Bestaetigt;
            }
            if (feld == Zeichnungsfeld.Gewicht && bester is not null)
            {
                gewicht = Feldregeln.Kilogramm(bester.Wert, bester.Beschriftung?.Art.Deutsch ?? true);
            }
        }
        return (felder, gewicht, hinweise);
    }

    /// <summary>Wo bestätigte Werte auf der Zeichnung stehen; bevorzugt dort, wo das Auslesen sie selbst gefunden hat, sonst nur bei genau einem Vorkommen.</summary>
    public static IReadOnlyList<Schriftfeldlage> Lagen(Rohdokument dokument, IReadOnlyDictionary<Zeichnungsfeld, string> werte)
    {
        var lagen = new List<Schriftfeldlage>();
        foreach (var seite in dokument.Seiten.Take(1).Select(s => Lesen(new(s), [])))
        {
            foreach (var (feld, wert) in werte)
            {
                var gesucht = Beschriftungen.Normal(wert);
                if (gesucht.Length == 0)
                {
                    continue;
                }
                var gelesen = seite.Kandidaten.Where(k => k.Feld == feld && Beschriftungen.Normal(k.Wert) == gesucht).MinBy(k => k.Rang)?.Lage;
                // Ein einzelner Buchstabe steht überall; ohne Zuordnung lernt man daraus nichts.
                if (gelesen is null && gesucht.Length >= 4 && seite.Blatt.Abschnitte.Where(a => Beschriftungen.Normal(a.Text) == gesucht).ToList() is [{ } einziger])
                {
                    gelesen = einziger.Lage;
                }
                if (gelesen is { } lage)
                {
                    lagen.Add(Vorlagenregeln.Lage(feld, lage, seite.Blatt.Seite.Breite, seite.Blatt.Seite.Hoehe));
                }
            }
        }
        return lagen;
    }

    // --- Zweiter Blick der Texterkennung ---

    /// <summary>Welche Bereiche der ersten Seite noch einmal einzeln gelesen werden: der beste Fund je Feld oder das Feld, dessen Wert fehlt.</summary>
    public static IReadOnlyList<Nachlesestelle> Nachlesestellen(Rohdokument dokument)
    {
        if (dokument.Seiten is not [{ Quelle: Textquelle.Texterkennung } erste, ..])
        {
            return [];
        }
        var seite = Lesen(new(erste), []);
        var stellen = new List<Nachlesestelle>();
        foreach (var feld in Enum.GetValues<Zeichnungsfeld>())
        {
            var bester = seite.Kandidaten.Where(k => k.Feld == feld).MinBy(k => k.Rang);
            Flaeche? bereich = bester is not null ? bester.Bereich : seite.OhneWert.TryGetValue(feld, out var leer) ? leer.Bereich : null;
            if (bereich is { B: > 1, H: > 1 } b)
            {
                var art = feld switch
                {
                    Zeichnungsfeld.Massstab or Zeichnungsfeld.Gewicht => Leserahmen.ArtZahl,
                    Zeichnungsfeld.Zeichnungsnummer or Zeichnungsfeld.Index or Zeichnungsfeld.Allgemeintoleranz => Leserahmen.ArtZeile,
                    _ => b.H > 9 ? Leserahmen.ArtBlock : Leserahmen.ArtZeile,
                };
                stellen.Add(new(feld, b, art));
            }
        }
        return stellen;
    }

    private static void Abgleichen(Seitenlesung seite, IReadOnlyList<Nachlesung> nachlesungen)
    {
        foreach (var n in nachlesungen)
        {
            var bester = seite.Kandidaten.Where(k => k.Feld == n.Feld).MinBy(k => k.Rang);
            var text = Beschriftungen.Erkennen(n.Text, unscharf: true) is { Rest.Length: > 0 } b && b.Art.Feld == n.Feld ? b.Rest : n.Text;
            var befund = Feldregeln.Pruefen(n.Feld, Feldregeln.OhneLesefehler(n.Feld, text), (bester?.Beschriftung ?? seite.OhneWert.GetValueOrDefault(n.Feld).Marke)?.Einheit);
            if (n.Unbedruckt || befund.Guete == Wertguete.Leer)
            {
                seite.Unbedruckt.Add(n.Feld);
            }
            var lesbar = befund.Guete is Wertguete.Gut or Wertguete.Ungewoehnlich;
            if (bester is null)
            {
                if (lesbar && seite.OhneWert.TryGetValue(n.Feld, out var ohne))
                {
                    seite.Kandidaten.Add(new(n.Feld, befund.Wert, befund.Guete, Zuordnung.ImFeld, ohne.Marke, n.Bereich, 1, Textquelle.Texterkennung, n.Sicherheit, false) { ZweiteLesungGleich = false });
                }
                continue;
            }
            var stelle = seite.Kandidaten.IndexOf(bester);
            // Bei der Zeichnungsnummer zählt jedes Zeichen, auch Punkt, Strich und Leerzeichen.
            var gleich = n.Feld == Zeichnungsfeld.Zeichnungsnummer ? befund.Wert == bester.Wert : Vergleich(befund.Wert) == Vergleich(bester.Wert);
            if (lesbar && gleich)
            {
                // Bei gleichem Inhalt zählt die Schreibweise der sichereren Lesung.
                seite.Kandidaten[stelle] = bester with { Wert = n.Sicherheit > bester.Sicherheit ? befund.Wert : bester.Wert, Sicherheit = Math.Max(bester.Sicherheit, n.Sicherheit), ZweiteLesungGleich = true };
            }
            else if (lesbar && befund.Guete >= bester.Guete && (n.Sicherheit > bester.Sicherheit || bester.Wert.EndsWith(befund.Wert, StringComparison.Ordinal)))
            {
                seite.Kandidaten[stelle] = bester with { Wert = befund.Wert, Guete = befund.Guete, Sicherheit = n.Sicherheit, ZweiteLesungGleich = false };
                seite.Verworfen.Add(bester);
            }
            else
            {
                seite.Kandidaten[stelle] = bester with { ZweiteLesungGleich = false };
                if (lesbar)
                {
                    seite.Verworfen.Add(bester with { Wert = befund.Wert });
                }
            }
        }
    }

    // --- Eine Seite ---

    private static Seitenlesung Lesen(Blattbild blatt, List<Schriftfeldlage> vorlagen)
    {
        var erkannt = blatt.Seite.Quelle == Textquelle.Texterkennung;
        var marken = blatt.Abschnitte.Select(a => (a, Beschriftungen.Erkennen(a.Text, erkannt))).Where(x => x.Item2 is not null).Select(x => new Marke(x.a, x.Item2!)).ToList();
        var ergebnis = new Seitenlesung(blatt, [], [], [], [], []);
        var tabellen = Tabellenkoepfe(blatt, marken, ergebnis.Aenderungen);
        foreach (var marke in marken.Where(m => m.Treffer.Art.Feld is not null && !tabellen.Contains(m.Abschnitt)))
        {
            var feld = marke.Treffer.Art.Feld!.Value;
            ergebnis.Beschriftet.Add(feld);
            Zuordnen(blatt, marken, marke, feld, ergebnis);
        }
        foreach (var v in vorlagen)
        {
            ergebnis.Kandidaten.AddRange(AnGelernterStelle(blatt, marken, v));
        }
        for (var i = 0; i < ergebnis.Kandidaten.Count; i++)
        {
            var k = ergebnis.Kandidaten[i];
            var lage = Vorlagenregeln.Lage(k.Feld, k.Lage, blatt.Seite.Breite, blatt.Seite.Hoehe);
            ergebnis.Kandidaten[i] = k with { GelernteLage = vorlagen.Any(v => Vorlagenregeln.Passt(v, lage)) };
        }
        return ergebnis;
    }

    /// <summary>Kopfzeilen von Stückliste und Änderungstabelle; ihre Spalten sind keine Felder des Schriftfelds.</summary>
    private static HashSet<Abschnitt> Tabellenkoepfe(Blattbild blatt, List<Marke> marken, List<string> aenderungen)
    {
        var koepfe = new HashSet<Abschnitt>(ReferenceEqualityComparer.Instance);
        foreach (var zeile in marken.Select(m => marken.Where(a => Math.Abs(a.Abschnitt.Lage.MitteY - m.Abschnitt.Lage.MitteY) < 0.6 * m.Abschnitt.Lage.H).ToList()))
        {
            var spalten = zeile.Where(m => m.Treffer.Rest.Length == 0 && !WertImKasten(blatt, m.Abschnitt)).ToList();
            var namen = spalten.Select(m => m.Treffer.Art.Schluessel).ToHashSet();
            if (spalten.Count < zeile.Count - 1)
            {
                continue;
            }
            var stueckliste = spalten.Count >= 3 && namen.Overlaps(Beschriftungen.Stueckliste);
            var aenderung = spalten.Count >= 3 && namen.Overlaps(Beschriftungen.Datum) && namen.Overlaps(Beschriftungen.Aenderungstext) && spalten.Any(m => m.Treffer.Art.Feld == Zeichnungsfeld.Index);
            if (!stueckliste && !aenderung)
            {
                continue;
            }
            foreach (var m in zeile.Where(m => koepfe.Add(m.Abschnitt) && aenderung && m.Treffer.Art.Feld == Zeichnungsfeld.Index))
            {
                var spalte = m.Abschnitt.Zelle ?? new(m.Abschnitt.Lage.X - 2, m.Abschnitt.Lage.Y, m.Abschnitt.Lage.B + 4, m.Abschnitt.Lage.H);
                aenderungen.AddRange(blatt.Abschnitte.Where(a => a.Lage.MitteX > spalte.X && a.Lage.MitteX < spalte.Rechts && Math.Abs(a.Lage.MitteY - m.Abschnitt.Lage.MitteY) is > 2 and < 45)
                    .OrderBy(a => Math.Abs(a.Lage.MitteY - m.Abschnitt.Lage.MitteY)).Select(a => Feldregeln.Pruefen(Zeichnungsfeld.Index, a.Text)).TakeWhile(b => b.Guete == Wertguete.Gut).Select(b => b.Wert));
            }
        }
        return koepfe;
    }

    private static bool WertImKasten(Blattbild blatt, Abschnitt marke) => marke.Zelle is { } z && blatt.InZelle(z).Any(a => !ReferenceEquals(a, marke));

    private static void Zuordnen(Blattbild blatt, List<Marke> marken, Marke marke, Zeichnungsfeld feld, Seitenlesung ergebnis)
    {
        var (abschnitt, treffer) = marke;
        Flaeche? bereich = null;
        void Neu(string text, Zuordnung art, Flaeche lage, int sicherheit, bool mehrdeutig = false)
        {
            var befund = Feldregeln.Pruefen(feld, blatt.Seite.Quelle == Textquelle.Texterkennung ? Feldregeln.OhneLesefehler(feld, text) : text, treffer.Einheit);
            if (befund.Guete == Wertguete.Leer)
            {
                ergebnis.Leer.Add(feld);
            }
            else if (befund.Guete != Wertguete.Ungueltig)
            {
                ergebnis.Kandidaten.Add(new(feld, befund.Wert, befund.Guete, art, treffer, lage, blatt.Seite.Nummer, blatt.Seite.Quelle, sicherheit, mehrdeutig || treffer.Kombiniert) { Bereich = bereich ?? new(lage.X - 1.2, lage.Y - 0.8, lage.B + 2.4, lage.H + 1.6) });
                if (befund.Index is { } index)
                {
                    ergebnis.Kandidaten.Add(new(Zeichnungsfeld.Index, index, Wertguete.Gut, art, treffer with { Art = treffer.Art with { Feld = Zeichnungsfeld.Index, Stark = true } }, lage, blatt.Seite.Nummer, blatt.Seite.Quelle, sicherheit, mehrdeutig));
                }
            }
        }
        void Fehlt()
        {
            // Steht dort etwas Unlesbares, soll der zweite Blick es klären.
            if (bereich is { } b && !treffer.Kombiniert && !ergebnis.Kandidaten.Any(k => k.Feld == feld))
            {
                ergebnis.OhneWert.TryAdd(feld, (b, treffer));
            }
        }
        bool IstMarke(Abschnitt a) => marken.Any(m => ReferenceEquals(m.Abschnitt, a));

        if (treffer.Rest.Length > 0 && !treffer.Kombiniert)
        {
            if (abschnitt.Zelle is null && !treffer.Getrennt && marken.Count(m => Math.Abs(m.Abschnitt.Lage.X - abschnitt.Lage.X) < 60 && Math.Abs(m.Abschnitt.Lage.Y - abschnitt.Lage.Y) < 40) < 4)
            {
                // „Material certificate required“ abseits vom Schriftfeld, ohne Doppelpunkt und Kasten: Freitext, keine Beschriftung.
                return;
            }
            // Die Beschriftung nimmt den vorderen Teil des Abschnitts ein; markiert wird nur der Wert.
            var anteil = Math.Clamp((double)treffer.Rest.Length / abschnitt.Text.Length, 0, 1);
            var l = abschnitt.Lage;
            // Wo genau der Wert beginnt, ist nur geschätzt; Wörter liest der zweite Blick deshalb samt Beschriftung.
            var zahl = feld is Zeichnungsfeld.Massstab or Zeichnungsfeld.Gewicht;
            bereich = abschnitt.Zelle is { } kasten ? Rechts(new(l.X, l.Y, zahl ? l.B * (1 - anteil) : -1, l.H), kasten) : null;
            Neu(treffer.Rest, Zuordnung.ImFeld, new(l.Rechts - (l.B * anteil), l.Y, l.B * anteil, l.H), abschnitt.Sicherheit);
            Fehlt();
            return;
        }
        if (abschnitt.Zelle is { } zelle)
        {
            var mittig = Math.Abs(abschnitt.Lage.MitteY - zelle.MitteY) < 0.2 * zelle.H;
            bereich = mittig ? Rechts(abschnitt.Lage, zelle) : new(zelle.X + 0.5, abschnitt.Lage.Unten + 0.2, zelle.B - 1, zelle.Unten - abschnitt.Lage.Unten - 0.7);
            var darin = blatt.InZelle(zelle).Where(a => !IstMarke(a)).ToList();
            var andere = marken.Where(m => !ReferenceEquals(m, marke) && m.Abschnitt.Zelle is { } z && z.Gleich(zelle)).ToList();
            if (andere.Count > 0)
            {
                // Mehrere Beschriftungen im selben Kasten: jedem Wert die nächste Beschriftung links davon oder darüber.
                bereich = null;
                darin = [.. darin.Where(a => ReferenceEquals(andere.Append(marke).MinBy(m => Entfernung(m.Abschnitt.Lage, a.Lage)), marke))];
            }
            if (darin.Count > 0)
            {
                AusKasten(feld, abschnitt, darin, andere.Count > 0, Neu);
                Fehlt();
                return;
            }
            if (!mittig)
            {
                // Platz für einen Wert, aber keiner da.
                ergebnis.Leer.Add(feld);
                Fehlt();
                return;
            }
            var nachbarn = blatt.Abschnitte.Where(a => a.Zelle is { } z && Math.Abs(z.X - zelle.Rechts) < 1.2 && z.Y - 1 < abschnitt.Lage.MitteY && z.Unten + 1 > abschnitt.Lage.MitteY).ToList();
            if (nachbarn.Count > 0 && !nachbarn.Any(IstMarke))
            {
                var kasten = nachbarn[0].Zelle!.Value;
                bereich = new(kasten.X + 0.5, kasten.Y + 0.5, kasten.B - 1, kasten.H - 1);
                AusKasten(feld, abschnitt, nachbarn, false, (t, _, l, s, m) => Neu(t, Zuordnung.Nachbarfeld, l, s, m));
            }
            else if (zelle.Rechts - abschnitt.Lage.Rechts > 4)
            {
                Fehlt();
            }
            return;
        }
        Frei(blatt, marken, abschnitt, feld, (t, l, s, m) => Neu(t, Zuordnung.Frei, l, s, m));
    }

    /// <summary>Rest des Kastens rechts neben der Beschriftung.</summary>
    private static Flaeche Rechts(Flaeche marke, Flaeche zelle) => new(marke.Rechts + 0.4, zelle.Y + 0.5, zelle.Rechts - marke.Rechts - 0.9, zelle.H - 1);

    private static double Entfernung(Flaeche marke, Flaeche wert)
    {
        var (dx, dy) = (wert.X - marke.X, wert.MitteY - marke.MitteY);
        return dy < -marke.H || dx < -3 ? double.MaxValue : Math.Abs(dx) + (3 * Math.Abs(dy));
    }

    /// <summary>Werte in einem Kasten: Text neben der Beschriftung vor dem darunter; Benennung, Werkstoff und Oberfläche dürfen mehrzeilig sein.</summary>
    private static void AusKasten(Zeichnungsfeld feld, Abschnitt marke, List<Abschnitt> darin, bool geteilt, Action<string, Zuordnung, Flaeche, int, bool> neu)
    {
        var geordnet = darin.OrderBy(a => Math.Round((a.Lage.MitteY - marke.Lage.MitteY) / Math.Max(marke.Lage.H, 1))).ThenBy(a => a.Lage.X).ToList();
        if (feld is Zeichnungsfeld.Benennung or Zeichnungsfeld.Werkstoff or Zeichnungsfeld.Oberflaeche)
        {
            var zeilen = geordnet.Take(3).ToList();
            neu(string.Join(' ', zeilen.Select(a => a.Text)), Zuordnung.ImFeld, zeilen.Select(a => a.Lage).Aggregate((a, b) => a.Mit(b)), zeilen.Min(a => a.Sicherheit), geordnet.Count > 3 || geteilt);
            return;
        }
        var gueltig = geordnet.Where(a => Feldregeln.Pruefen(feld, a.Text).Guete != Wertguete.Ungueltig).ToList();
        foreach (var a in gueltig)
        {
            neu(a.Text, Zuordnung.ImFeld, a.Lage, a.Sicherheit, gueltig.Count > 1 || geteilt);
        }
    }

    private static void Frei(Blattbild blatt, List<Marke> marken, Abschnitt marke, Zeichnungsfeld feld, Action<string, Flaeche, int, bool> neu)
    {
        var l = marke.Lage;
        bool Brauchbar(Abschnitt a) => !ReferenceEquals(a, marke) && !marken.Any(m => ReferenceEquals(m.Abschnitt, a));
        var rechts = blatt.Abschnitte.Where(a => Math.Abs(a.Lage.MitteY - l.MitteY) < 0.6 * Math.Max(l.H, a.Lage.H) && a.Lage.X > l.Rechts - 0.5 && a.Lage.X - l.Rechts < 40).MinBy(a => a.Lage.X);
        var darunter = blatt.Abschnitte.Where(a => a.Lage.Y > l.MitteY && a.Lage.Y < l.Unten + (2.2 * l.H) && Math.Abs(a.Lage.X - l.X) < 5).MinBy(a => a.Lage.Y);
        var werte = new[] { rechts, darunter }.OfType<Abschnitt>().Where(Brauchbar).Where(a => Feldregeln.Pruefen(feld, a.Text).Guete != Wertguete.Ungueltig).ToList();
        foreach (var a in werte)
        {
            neu(a.Text, a.Lage, a.Sicherheit, werte.Count > 1);
        }
    }

    private static IEnumerable<Kandidat> AnGelernterStelle(Blattbild blatt, List<Marke> marken, Schriftfeldlage vorlage)
    {
        var hier = blatt.Abschnitte.Where(a => !marken.Any(m => ReferenceEquals(m.Abschnitt, a)))
            .Where(a => Vorlagenregeln.Passt(vorlage, Vorlagenregeln.Lage(vorlage.Feld, a.Lage, blatt.Seite.Breite, blatt.Seite.Hoehe)))
            .Select(a => (a, Befund: Feldregeln.Pruefen(vorlage.Feld, a.Text))).Where(x => x.Befund.Guete == Wertguete.Gut).ToList();
        return hier.Select(x => new Kandidat(vorlage.Feld, x.Befund.Wert, x.Befund.Guete, Zuordnung.Vorlage, null, x.a.Lage, blatt.Seite.Nummer, blatt.Seite.Quelle, x.a.Sicherheit, hier.Count > 1));
    }

    // --- Alle Seiten ---

    private static HashSet<string> Nummern(List<Seitenlesung> seiten) =>
        [.. seiten.Select(s => s.Kandidaten.Where(k => k.Feld == Zeichnungsfeld.Zeichnungsnummer && k.Beschriftung is not null).MinBy(k => k.Rang)).OfType<Kandidat>().Select(k => Vergleich(k.Wert))];

    private static string Vergleich(string wert) => Beschriftungen.Normal(wert);

    private static (Feldergebnis Ergebnis, Kandidat? Bester) Feld(Zeichnungsfeld feld, List<Seitenlesung> seiten, string dateiname, string? nummer, bool nummerBestaetigt, bool mehrereZeichnungen)
    {
        // Was die Texterkennung selbst nicht glaubt und kein zweiter Blick bestätigt, ist Rauschen und kein Vorschlag.
        var alle = seiten.SelectMany(s => s.Kandidaten).Where(k => k.Feld == feld && (k.Quelle == Textquelle.Text || k.Sicherheit >= 35 || k.ZweiteLesungGleich == true)).OrderBy(k => k.Rang).ToList();
        if (alle.Count == 0)
        {
            return (OhneKandidat(feld, seiten, dateiname, nummer), null);
        }
        var bester = alle[0];
        // Dieselbe Angabe an anderer Stelle bestätigt, eine andere widerspricht.
        var andere = alle.Where(k => Vergleich(k.Wert) != Vergleich(bester.Wert)).DistinctBy(k => Vergleich(k.Wert)).ToList();
        var schluessel = feld is Zeichnungsfeld.Zeichnungsnummer or Zeichnungsfeld.Index;
        var name = feld switch
        {
            Zeichnungsfeld.Zeichnungsnummer => Dateinamensquelle.Nummer(dateiname, bester.Wert),
            Zeichnungsfeld.Index when nummer is not null => Dateinamensquelle.Index(dateiname, nummer, bester.Wert),
            _ => Namensbefund.Neutral,
        };
        var seite = seiten.First(s => s.Blatt.Seite.Nummer == bester.Seite);

        // Von „sicher“ geht es nur abwärts; der erste Grund steht im Hinweis.
        var stufe = Verlaesslichkeit.Sicher;
        string? grund = null;
        void Hoechstens(Verlaesslichkeit s, string text)
        {
            if (s > stufe)
            {
                (stufe, grund) = (s, text);
            }
        }
        if (bester.Quelle != Textquelle.Text)
        {
            var bestaetigt = schluessel && name == Namensbefund.Bestaetigt
                && (feld == Zeichnungsfeld.Zeichnungsnummer ? Dateinamensquelle.GleicheTrennzeichen(dateiname, bester.Wert, bester.ZweiteLesungGleich == true) : nummerBestaetigt);
            if (bester.Sicherheit < 60 || (feld == Zeichnungsfeld.Index && !bestaetigt && Verwechselbar(bester.Wert)))
            {
                Hoechstens(Verlaesslichkeit.Unsicher, "Schlecht lesbar.");
            }
            else if (!bestaetigt)
            {
                // Nummer und Index gelten erst als wahrscheinlich, wenn zwei getrennte Lesungen dasselbe ergeben.
                Hoechstens(schluessel && (bester.ZweiteLesungGleich != true || bester.Sicherheit < 80) ? Verlaesslichkeit.Unsicher : Verlaesslichkeit.Wahrscheinlich, "Aus einem Scan gelesen.");
            }
            // Ein kleines l hinter Großbuchstaben ist meist eine 1, und beide Lesungen machen denselben Fehler („K-1719-Al“).
            if (feld == Zeichnungsfeld.Zeichnungsnummer && bester.Wert.Contains('l') && bester.Wert.Any(char.IsUpper) && bester.Wert.Count(char.IsLower) == 1)
            {
                Hoechstens(Verlaesslichkeit.Unsicher, "Ein l kann eine 1 sein.");
            }
            // Doppelpunkt und Dezimaltrenner gehen in kleinen Zahlen verloren, und zwar in jeder Lesung gleich („1:2,5“ wird „1:25“).
            if (feld == Zeichnungsfeld.Massstab || (feld == Zeichnungsfeld.Gewicht && !bester.Wert.Any(z => z is ',' or '.')))
            {
                Hoechstens(Verlaesslichkeit.Unsicher, "Komma oder Doppelpunkt kann beim Lesen des Scans fehlen.");
            }
            if (bester.ZweiteLesungGleich == false && !bestaetigt && bester.Sicherheit < 85)
            {
                Hoechstens(Verlaesslichkeit.Unsicher, "Zwei Lesungen des Scans ergeben Verschiedenes.");
            }
        }
        if (name == Namensbefund.Widerspruch)
        {
            Hoechstens(Verlaesslichkeit.Unsicher, "Der Dateiname nennt etwas anderes.");
        }
        if (mehrereZeichnungen)
        {
            Hoechstens(schluessel ? Verlaesslichkeit.Unsicher : Verlaesslichkeit.Wahrscheinlich, "Die Seiten gehören zu verschiedenen Zeichnungen.");
        }
        if (bester.Mehrdeutig)
        {
            Hoechstens(schluessel ? Verlaesslichkeit.Unsicher : Verlaesslichkeit.Wahrscheinlich, "Zuordnung im Schriftfeld nicht eindeutig.");
        }
        if (andere.FirstOrDefault(k => k.Rang < 100) is { } gegen)
        {
            // Zwei gleichwertige Fundstellen mit verschiedenem Inhalt; eine gelernte Lage entscheidet, macht aber nicht sicher.
            Hoechstens(schluessel && !(bester.GelernteLage && !gegen.GelernteLage) ? Verlaesslichkeit.Unsicher : Verlaesslichkeit.Wahrscheinlich, "Auf der Zeichnung steht auch ein anderer Wert.");
        }
        else if (andere.Count > 0)
        {
            Hoechstens(Verlaesslichkeit.Wahrscheinlich, "Auf der Zeichnung steht noch eine weitere Nummer.");
        }
        if (feld == Zeichnungsfeld.Index && seite.Aenderungen.Count > 0 && !seite.Aenderungen.Contains(bester.Wert, StringComparer.OrdinalIgnoreCase))
        {
            Hoechstens(Verlaesslichkeit.Unsicher, "Die Änderungstabelle nennt einen anderen Index.");
        }
        if (bester.Guete != Wertguete.Gut)
        {
            Hoechstens(Verlaesslichkeit.Wahrscheinlich, "Ungewöhnlicher Wert.");
        }
        if (bester.Art is Zuordnung.Frei or Zuordnung.Vorlage)
        {
            Hoechstens(Verlaesslichkeit.Wahrscheinlich, bester.Art == Zuordnung.Vorlage ? "Ohne Beschriftung, Lage aus bestätigten Zeichnungen dieses Kunden." : "Nur nach der Lage zugeordnet, das Feld hat keinen Rahmen.");
        }
        if (bester.Beschriftung is { Unscharf: true })
        {
            Hoechstens(Verlaesslichkeit.Wahrscheinlich, "Beschriftung schlecht lesbar.");
        }
        if (bester.Seite > 1)
        {
            Hoechstens(Verlaesslichkeit.Wahrscheinlich, $"Steht erst auf Seite {bester.Seite}.");
        }
        if (seite.Beschriftet.Count < 3)
        {
            Hoechstens(Verlaesslichkeit.Wahrscheinlich, "Kein vollständiges Schriftfeld erkannt.");
        }
        var weitere = andere.Concat(seite.Verworfen.Where(k => k.Feld == feld && k.Wert != bester.Wert)).DistinctBy(k => k.Wert).Take(3).Select(k => Wert(k, Verlaesslichkeit.Unsicher, null, seiten)).ToList();
        if (name == Namensbefund.Widerspruch && AusName(feld, dateiname, nummer) is { } ausName && Vergleich(ausName.Wert) != Vergleich(bester.Wert))
        {
            weitere.Insert(0, ausName);
        }
        return (new(feld, Feldstand.Gelesen, Wert(bester, stufe, grund, seiten), weitere), bester);
    }

    /// <summary>
    /// Ein Index, den ein Scan nicht sicher unterscheiden lässt: ein einzelnes Zeichen mit ähnlichem Zwilling (I und 1, O und 0) oder
    /// Buchstabe und Ziffer gemischt („B1“ sieht aus wie „Bl“ und „Bi“).
    /// </summary>
    private static bool Verwechselbar(string wert) =>
        (wert.Length == 1 && "0OoQDIiLl18B5S2Z6G".Contains(wert[0], StringComparison.Ordinal)) || (wert.Any(char.IsLetter) && wert.Skip(1).Any(z => "Il1iO0o".Contains(z, StringComparison.Ordinal)));

    private static Feldwert? AusName(Zeichnungsfeld feld, string dateiname, string? nummer) => feld switch
    {
        Zeichnungsfeld.Zeichnungsnummer when Dateinamensquelle.NurName(dateiname) is { } n => new(n, Verlaesslichkeit.Unsicher, Angabenherkunft.Dateiname, null, "Nur aus dem Dateinamen."),
        Zeichnungsfeld.Index when nummer is not null && Dateinamensquelle.IndexNach(dateiname, nummer) is { Ausdruecklich: true } i => new(i.Index, Verlaesslichkeit.Unsicher, Angabenherkunft.Dateiname, null, "Nur aus dem Dateinamen."),
        _ => null,
    };

    private static Feldergebnis OhneKandidat(Zeichnungsfeld feld, List<Seitenlesung> seiten, string dateiname, string? nummer)
    {
        if (AusName(feld, dateiname, nummer) is { } ausName)
        {
            return new(feld, Feldstand.Gelesen, ausName, []);
        }
        var aenderung = feld == Zeichnungsfeld.Index ? seiten.FirstOrDefault()?.Aenderungen ?? [] : [];
        if (aenderung.Count > 0)
        {
            // Welche Zeile die neueste ist, hängt vom Aufbau der Tabelle ab; der höchste Index ist nur ein Anhalt.
            var hoechster = aenderung.OrderBy(a => a.Length).ThenBy(a => a, StringComparer.OrdinalIgnoreCase).Last();
            return new(feld, Feldstand.Gelesen, new(hoechster, Verlaesslichkeit.Unsicher, seiten[0].Blatt.Seite.Quelle == Textquelle.Text ? Angabenherkunft.Text : Angabenherkunft.Texterkennung, null, "Höchster Index der Änderungstabelle."), []);
        }
        // Bei Scans übersieht die Texterkennung einzelne Zeichen; leer ist ein Feld dort nur, wenn auch das Bild leer ist oder ein Strich gelesen wurde.
        return new(feld, seiten.Any(s => s.Leer.Contains(feld) && (s.Blatt.Seite.Quelle == Textquelle.Text || s.Unbedruckt.Contains(feld))) ? Feldstand.LeerAufZeichnung : Feldstand.NichtGefunden, null, []);
    }

    private static Feldwert Wert(Kandidat k, Verlaesslichkeit stufe, string? hinweis, List<Seitenlesung> seiten) =>
        new(k.Wert, stufe, k.Quelle == Textquelle.Text ? Angabenherkunft.Text : Angabenherkunft.Texterkennung, Anzeige(k.Lage, seiten.First(s => s.Blatt.Seite.Nummer == k.Seite).Blatt.Seite), hinweis);

    /// <summary>Rechnet die Lage in Leserichtung zurück auf die Seite, wie sie angezeigt wird.</summary>
    public static Fundstelle Anzeige(Flaeche lage, Rohseite s)
    {
        // Schiefe zurückdrehen (gegen den Uhrzeigersinn um die Seitenmitte), dann die Vierteldrehung.
        var (sin, cos) = Math.SinCos(s.Schiefe * Math.PI / 180);
        var (dx, dy) = (lage.MitteX - (s.Breite / 2), lage.MitteY - (s.Hoehe / 2));
        var (x, y) = ((s.Breite / 2) + (cos * dx) + (sin * dy), (s.Hoehe / 2) - (sin * dx) + (cos * dy));
        var (breite, hoehe, b, h) = s.Drehung is 90 or 270 ? (s.Hoehe, s.Breite, lage.H, lage.B) : (s.Breite, s.Hoehe, lage.B, lage.H);
        (x, y) = s.Drehung switch { 90 => (y, hoehe - x), 180 => (breite - x, hoehe - y), 270 => (breite - y, x), _ => (x, y) };
        const double rand = 0.7;
        var (links, oben) = (Math.Clamp((x - (b / 2) - rand) / breite, 0, 1), Math.Clamp((y - (h / 2) - rand) / hoehe, 0, 1));
        return new(s.Nummer, Math.Round(links, 4), Math.Round(oben, 4), Math.Round(Math.Min((b + (2 * rand)) / breite, 1 - links), 4), Math.Round(Math.Min((h + (2 * rand)) / hoehe, 1 - oben), 4));
    }
}
