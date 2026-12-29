using System.Diagnostics;
using System.Globalization;
using System.Text;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Anfragen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Teileliste einlesen: Trennzeichen, Kopfzeile, Spalten, deutsche Schreibweisen (Konzept Anfragebearbeitung 2, Paket A2).</summary>
public class TabelleneinlesenTests
{
    [Theory]
    [InlineData("", "", "Griff", null, "ohne")]
    [InlineData(null, "-", "Griff", null, "ohne")]
    [InlineData("", "B", "Griff", "zeichnungsnummer", "B")]
    [InlineData("", "", "", "zeichnungsnummer", "offen")]
    [InlineData("Z-1", "", "Griff", null, "offen")]
    [InlineData("Z-1", "ohne", "Griff", null, "offen")]
    public void Ohne_Zeichnung_ist_nur_ein_Teil_mit_Namen_und_ohne_Index(string? nummer, string index, string bezeichnung, string? fehler, string erwartet)
    {
        var r = Positionsleser.Lesen(new(nummer, index, bezeichnung), new DateOnly(2026, 12, 22));
        Assert.Equal(fehler is null ? [] : [fehler], r.Fehler.Keys);
        Assert.Equal((erwartet, erwartet == "ohne"), (r.Angabe.Index, r.Angabe.OhneZeichnung));
    }

    /// <summary>Beliebig viele gleich benannte Zeilen: jede ein eigener Schlüssel, und zweimal dieselbe Liste ergibt dieselben.</summary>
    [Property]
    public void Teile_ohne_Zeichnung_doppeln_sich_beim_zweiten_Einfuegen_nicht(byte[] art)
    {
        ArgumentNullException.ThrowIfNull(art);
        var teile = art.Select(b => (Bezeichnung: $"Griff {b % 3}", Werkstoff: b % 2 == 0 ? "C45" : null)).ToList();
        var schluessel = Ersatzkennung.Schluessel(teile);
        Assert.Equal(teile.Count, schluessel.Distinct().Count());
        Assert.All(Uebernahmeplan.Planen([], schluessel.Select(s => (Positionsschluessel?)s)), z => Assert.Equal(Zeilenbefund.Neu, z.Befund));
        Assert.All(Uebernahmeplan.Planen(schluessel, Ersatzkennung.Schluessel(teile).Select(s => (Positionsschluessel?)s)), z => Assert.Equal(Zeilenbefund.SchonInAnfrage, z.Befund));
        Assert.Equal(("OZ-1000012-3", "OZ-1000012-3B"), (Ersatzkennung.Fuer(1000012, 3), Ersatzkennung.Fuer(1000012, 3, 1)));
    }

    private static readonly DateOnly Heute = new(2026, 12, 23);

    private static Positionsangabe Lies(Positionszeile z)
    {
        var r = Positionsleser.Lesen(z, Heute);
        Assert.Empty(r.Fehler);
        return r.Angabe;
    }

    [Fact]
    public void Zwischenablage_mit_deutschen_Ueberschriften()
    {
        var t = Tabelleneinlesen.Lesen("Pos.\tZeichnungs-Nr.\tIndex\tBenennung\tWerkstoff\tGewicht [kg]\tOberfläche\tMenge 1\tMenge 2\r\n"
            + "10\tMA-4711-01\tB\tDistanzbuchse\tC45 (1.0503)\t0,150\tbrüniert\t10\t50\r\n20\t10023456\t03\tHalteplatte\tEN AW-6082 T6\t0,64\t\t1.000\t\r\n");

        Assert.Equal(("Tabulator", true, 2), (t.Trennung, t.MitKopf, t.Zeilen.Count));
        Assert.Equal([Anfragespalte.Ignorieren, Anfragespalte.Zeichnungsnummer, Anfragespalte.Index, Anfragespalte.Bezeichnung, Anfragespalte.Werkstoff, Anfragespalte.Gewicht, Anfragespalte.Oberflaeche, Anfragespalte.Menge, Anfragespalte.Menge],
            t.Spalten.Select(s => s.Feld));
        var a = Lies(t.Zeilen[0]);
        Assert.Equal(("MA-4711-01", "B", "Distanzbuchse", "C45 (1.0503)", 0.150m, "brüniert"), (a.Zeichnungsnummer, a.Index, a.Bezeichnung, a.Werkstoff, a.GewichtKg, a.Oberflaeche));
        Assert.Equal([10, 50], a.Staffelmengen);
        var b = Lies(t.Zeilen[1]);
        Assert.Equal(("03", null), (b.Index, b.Menge));
        Assert.Equal([1000], b.Staffelmengen);
        Assert.Equal([2, 3], t.Quellzeilen);
    }

    /// <summary>Eine Zeichnungsnummer darf wie ein Baustahl beginnen; die Bezeichnung steht hier davor.</summary>
    [Theory]
    [InlineData("E093YR00-1", false)]
    [InlineData("S2351234", false)]
    [InlineData("P100-12", false)]
    [InlineData("E295", true)]
    [InlineData("S235JR+N", true)]
    [InlineData("S355J2G3", true)]
    [InlineData("S355J2 (1.0577)", true)]
    [InlineData("H340LAD", true)]
    [InlineData("S690QL1", true)]
    public void Baustahl_oder_Zeichnungsnummer(string text, bool werkstoff)
    {
        var t = Tabelleneinlesen.Lesen($"Buchse\t{text}\tA\t1,5 kg");
        Assert.Equal(werkstoff ? Anfragespalte.Werkstoff : Anfragespalte.Zeichnungsnummer, t.Spalten[1].Feld);
    }

    [Fact]
    public void Ohne_Ueberschriften_erkennt_der_Inhalt_die_Spalten()
    {
        var t = Tabelleneinlesen.Lesen("1\tMA-4711-01\tB\tDistanzbuchse\tC45 (1.0503)\t0,150 kg\n2\tMA-4711-02\tA\tLagerbolzen\t42CrMo4+QT\t0,777 kg\n3\t10023790\t01\tGleitleiste\tPE 1000 natur\t0,37 kg\n4\tSM/88-207\t\tFlange\t1.4301\t");

        Assert.False(t.MitKopf);
        Assert.Equal([Anfragespalte.Ignorieren, Anfragespalte.Zeichnungsnummer, Anfragespalte.Index, Anfragespalte.Bezeichnung, Anfragespalte.Werkstoff, Anfragespalte.Gewicht], t.Spalten.Select(s => s.Feld));
        Assert.Equal("offen", Lies(t.Zeilen[3]).Index);
    }

    [Fact]
    public void Spalten_aus_Leerzeichen_wie_im_Entwurf()
    {
        var t = Tabelleneinlesen.Lesen("4711-1013       A       Stützring Ø60 × 12\n4711-0877       C       Spannhülse Ø35  C45\n4711-1014       A       Deckblech 2 mm  S235JR");

        Assert.Equal("Leerzeichen", t.Trennung);
        Assert.Equal(["Stützring Ø60 × 12", "Spannhülse Ø35", "Deckblech 2 mm"], t.Zeilen.Select(z => z.Bezeichnung));
        Assert.Equal([null, "C45", "S235JR"], t.Zeilen.Select(z => z.Werkstoff));
    }

    [Fact]
    public void Csv_mit_Semikolon_Anfuehrungszeichen_und_Umbruch_in_der_Zelle()
    {
        var t = Tabelleneinlesen.Lesen("sep=;\r\nZeichnung;Rev;Bezeichnung;Material\r\n\"A;1\";1;\"Platte \"\"links\"\"\nmit Nut\";S235JR\r\n;;;\r\nA-2;;Welle;C45");

        Assert.Equal("Semikolon", t.Trennung);
        Assert.Equal(["A;1", "A-2"], t.Zeilen.Select(z => z.Zeichnungsnummer));
        Assert.Equal("Platte \"links\" mit Nut", t.Zeilen[0].Bezeichnung);
    }

    [Fact]
    public void Benutzer_korrigiert_die_Zuordnung_und_die_Kopfzeile()
    {
        const string text = "Teil\tC45\n4711\tWelle";
        Assert.True(Tabelleneinlesen.Lesen(text, null, mitKopf: true).MitKopf);
        var t = Tabelleneinlesen.Lesen(text, [Anfragespalte.Bezeichnung, Anfragespalte.Werkstoff, Anfragespalte.Index], mitKopf: false);
        Assert.Equal([("Teil", "C45"), ("4711", "Welle")], t.Zeilen.Select(z => (z.Bezeichnung!, z.Werkstoff!)));
        // Zweimal dieselbe Bedeutung: die erste Spalte zählt.
        Assert.Equal([Anfragespalte.Index, Anfragespalte.Ignorieren], Tabelleneinlesen.Lesen(text, [Anfragespalte.Index, Anfragespalte.Index]).Spalten.Select(s => s.Feld));
    }

    [Theory]
    [InlineData("4711-01 Rev. B", "4711-01", "B")]
    [InlineData("4711-01/Index 02", "4711-01", "02")]
    [InlineData("4711-01 B", "4711-01 B", null)]
    [InlineData("REVOLVER-1", "REVOLVER-1", null)]
    public void Index_in_der_Nummernspalte_nur_mit_ausdruecklichem_Wort(string zelle, string nummer, string? index)
    {
        var z = Tabelleneinlesen.Lesen($"Zeichnung\tBezeichnung\n{zelle}\tWelle").Zeilen[0];
        Assert.Equal((nummer, index), (z.Zeichnungsnummer, z.Index));
    }

    [Theory]
    [InlineData("1,41 kg", 1.41)]
    [InlineData("1.41 kg", 1.41)]
    [InlineData("0.150", 0.150)]
    [InlineData("1.234,5", 1234.5)]
    [InlineData("1,234.5 kg", 1234.5)]
    [InlineData("ca. 150 g", 0.15)]
    [InlineData("2 t", 2000.0)]
    [InlineData("0.016 kg", 0.016)]
    [InlineData("0.125", 0.125)]
    [InlineData("1.234.567 g", 1234.567)]
    [InlineData("-", null)]
    public void Gewicht_in_deutscher_und_englischer_Schreibweise(string text, double? kg) =>
        Assert.Equal((decimal?)kg, Lies(new("1", "A", "x", Gewicht: text)).GewichtKg);

    [Fact]
    public void Mehrdeutiges_Gewicht_wird_genannt()
    {
        var r = Positionsleser.Lesen(new("1", "A", "x", Gewicht: "1.250 kg"), Heute);
        Assert.Equal(1.25m, r.Angabe.GewichtKg);
        var hinweis = Assert.Single(r.Hinweise);
        Assert.Contains("mehrdeutig", hinweis, StringComparison.Ordinal);
        Assert.Contains("1,25 kg", hinweis, StringComparison.Ordinal);
        Assert.Contains("1.250 kg", hinweis, StringComparison.Ordinal);
    }

    /// <summary>Punkte und Leerzeichen, die keine Tausender trennen, werden gemeldet statt überlesen (0.125 Stück sind nicht 125).</summary>
    [Theory]
    [InlineData("0.016.500 kg", null)]
    [InlineData("12.34.567", null)]
    [InlineData("1.23,4", null)]
    [InlineData("1 5 kg", null)]
    [InlineData(null, "0.125")]
    [InlineData(null, "0.500")]
    [InlineData(null, "012.345")]
    [InlineData(null, "2.5")]
    public void Falsch_gruppierte_Zahlen_sind_Fehler(string? gewicht, string? menge)
    {
        var r = Positionsleser.Lesen(new("1", "A", "x", Gewicht: gewicht, Menge: menge), Heute);
        Assert.Equal([gewicht is null ? "menge" : "gewicht"], r.Fehler.Keys);
    }

    /// <summary>Gruppen beliebiger Länge: Als Menge zählt der Punkt genau dann, wenn er Tausender trennt.</summary>
    [FsCheck.Xunit.Property]
    public bool Punkt_in_der_Menge_nur_als_Tausendertrenner(ushort erste, bool null0, ushort zweite, byte stellen)
    {
        var (a, b) = ((null0 ? "0" : "") + (erste % 2000), (zweite % 1000).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft((stellen % 4) + 1, '0'));
        var echt = a.Length <= 3 && a[0] != '0' && b.Length == 3;
        var r = Positionsleser.Lesen(new("1", "A", "x", Menge: $"{a}.{b}"), Heute);
        return echt ? r.Angabe.Staffelmengen is [var n] && n == int.Parse(a + b, System.Globalization.CultureInfo.InvariantCulture) : r.Angabe.Staffelmengen is null && r.Fehler.ContainsKey("menge");
    }

    [Theory]
    [InlineData("50", null, "50")]
    [InlineData("1.000 Stk", null, "1000")]
    [InlineData("1 000", null, "1000")]
    [InlineData("50,00", null, "50")]
    [InlineData("1.000,00", null, "1000")]
    [InlineData("50 200 500", null, "50 200 500")]
    [InlineData("200/50 / 10", null, "10 50 200")]
    [InlineData("10; 50 Stück", null, "10 50")]
    public void Menge_oder_Staffel(string text, int? menge, string? staffel)
    {
        var a = Lies(new("1", "A", "x", Menge: text));
        Assert.Equal((menge, staffel), (a.Menge, a.Staffelmengen is null ? null : string.Join(' ', a.Staffelmengen)));
    }

    [Theory]
    [InlineData("15.01.2027", "2027-01-15")]
    [InlineData("5.1.27", "2027-01-05")]
    [InlineData("2027-01-15", "2027-01-15")]
    [InlineData("KW 5/2027", "2027-02-05")]
    [InlineData("KW5", "2027-02-05")]
    [InlineData("KW 52", "2026-12-25")]
    public void Wunschtermin(string text, string tag) => Assert.Equal(DateOnly.Parse(tag, System.Globalization.CultureInfo.InvariantCulture), Lies(new("1", "A", "x", Wunschtermin: text)).Wunschtermin);

    [Theory]
    [InlineData("zeichnungsnummer", "1,00235E+07", null, null, null)]
    [InlineData("zeichnungsnummer", "---", null, null, null)]
    [InlineData("zeichnungsnummer", null, null, null, null)]
    [InlineData("gewicht", "1", "schwer", null, null)]
    [InlineData("menge", "1", null, "viele", null)]
    [InlineData("menge", "1", null, "0", null)]
    [InlineData("menge", "1", null, "1,5", null)]
    [InlineData("wunschtermin", "1", null, null, "01/15/2027")]
    [InlineData("wunschtermin", "1", null, null, "KW 54/2027")]
    public void Unlesbares_steht_am_Feld(string feld, string? nummer, string? gewicht, string? menge, string? termin) =>
        Assert.Equal([feld], Positionsleser.Lesen(new(nummer, "A", "x", Gewicht: gewicht, Menge: menge, Wunschtermin: termin), Heute).Fehler.Keys);

    [Theory]
    [InlineData("?")]
    [InlineData("")]
    [InlineData(" – ")]
    [InlineData("OHNE")]
    [InlineData("offen")]
    public void Fehlender_Index_heisst_offen(string index) => Assert.Equal("offen", Lies(new("1", index, "x")).Index);

    [Theory]
    [InlineData("=\"0012\"", "0012")]
    [InlineData("'0012", "0012")]
    [InlineData("\u00A0A\u00A0 1\r\n", "A 1")]
    [InlineData("'x'", "'x'")]
    public void Schutz_der_Tabellenprogramme_faellt_weg(string roh, string text) => Assert.Equal(text, Positionsleser.Saeubern(roh));

    [Theory]
    [InlineData("Distanzbuchse", null, "drehteil", true)]
    [InlineData("Halteplatte", null, "fraesteil", true)]
    [InlineData("Abdeckblech", null, "blechteil", true)]
    [InlineData("Cover plate", null, "blechteil", true)]
    [InlineData("Teil 7", null, "fertigteil-sonstig", true)]
    [InlineData("Sechskantbolzen", null, "drehteil", true)]
    [InlineData("Halteplatte", "Drehen", "drehteil", false)]
    [InlineData("Halteplatte", "blechteil", "blechteil", false)]
    [InlineData("Halteplatte", "Erodieren", "fertigteil-sonstig", false)]
    public void Verfahren_aus_Spalte_oder_Bezeichnung(string bezeichnung, string? verfahren, string kennung, bool vorgeschlagen)
    {
        var a = Lies(new("1", "A", bezeichnung, Verfahren: verfahren));
        Assert.Equal((kennung, vorgeschlagen), (a.Verfahren, a.VerfahrenVorgeschlagen));
    }

    /// <summary>„1, 2, 3, 4“ ist keine Teileliste. Gelesen wird es trotzdem, aber nicht unauffällig.</summary>
    [Theory]
    [InlineData("1, 2, 3, 4", true)]
    [InlineData("1", true)]
    [InlineData("4711;100;500\n4712;100;500", true)]
    [InlineData("4711001\n4711002", false)]
    [InlineData("Zeichnung;Menge\n4711;100", false)]
    [InlineData("4711;A;Welle;C45;100", false)]
    public void Nur_Zahlen_ohne_Ueberschriften_fallen_auf(string text, bool hinweis) =>
        Assert.Equal(hinweis, Tabelleneinlesen.Lesen(text).Hinweise.Any(h => h.Contains("nur aus Zahlen", StringComparison.Ordinal)));

    [Fact]
    public void Kurze_Zahlen_sind_keine_Zeichnungsnummer() => Assert.Null(Tabelleneinlesen.Lesen("1, 2, 3, 4").Zeilen.Single().Zeichnungsnummer);

    [Fact]
    public void Fuenfhundert_Zeilen_sind_die_Grenze_und_schnell_gelesen()
    {
        static string Text(int zeilen) => string.Join('\n', Enumerable.Range(1, zeilen).Select(i => $"Z-{i:0000}\tA\tWelle {i}\tC45"));
        WaechstMitDerMenge(500, n => Tabelleneinlesen.Lesen(Text(n)));
        var t = Tabelleneinlesen.Lesen(Text(501));
        Assert.Equal(500, t.Zeilen.Count);
        Assert.Contains("501 Zeilen", Assert.Single(t.Hinweise), StringComparison.Ordinal);
    }

    /// <summary>Bösartig große Zellen dürfen die Mustersuche nicht aufhalten.</summary>
    [Theory]
    [InlineData('1')]
    [InlineData('a')]
    [InlineData(' ')]
    [InlineData('\t')]
    [InlineData('"')]
    [InlineData('\n')]
    [InlineData('.')]
    public void Eine_Million_gleicher_Zeichen_bleibt_schnell(char z)
    {
        WaechstMitDerMenge(Tabelleneinlesen.MaxZeichen + 10, n =>
        {
            var t = Tabelleneinlesen.Lesen(new string(z, n));
            foreach (var zeile in t.Zeilen)
            {
                Positionsleser.Lesen(zeile, Heute);
            }
        });
    }

    /// <summary>
    /// Vergleicht die ganze Menge mit 64 Läufen über je ein Vierundsechzigstel, unmittelbar nacheinander. Eine gesunde Mustersuche braucht für beides
    /// etwa gleich lang, eine, die sich festläuft, für die ganze Menge das 64-Fache. Die Grenze liegt mit 8 von beiden gleich weit weg. Beide Seiten
    /// dauern ähnlich lang und trifft dieselbe Last; mit einem einzelnen kurzen Lauf verglichen, wurde ein beschäftigter Rechner fälschlich rot.
    /// </summary>
    private static void WaechstMitDerMenge(int menge, Action<int> arbeit)
    {
        static double Dauer(Action lauf)
        {
            var uhr = Stopwatch.StartNew();
            lauf();
            return uhr.Elapsed.TotalMilliseconds;
        }

        arbeit(menge / 64);
        List<double> verhaeltnisse = [];
        // Ein einzelner Aussetzer des Rechners zählt nicht; wächst die Zeit wirklich zu stark, sind alle fünf Vergleiche zu hoch.
        while (verhaeltnisse.Count < 5 && !verhaeltnisse.Exists(v => v <= 8))
        {
            var geteilt = Dauer(() =>
            {
                for (var i = 0; i < 64; i++)
                {
                    arbeit(menge / 64);
                }
            });
            verhaeltnisse.Add(Dauer(() => arbeit(menge)) / geteilt);
        }
        Assert.True(verhaeltnisse[^1] <= 8, $"Menge {menge}: am Stück so viel Mal länger als in 64 Teilen: {string.Join("; ", verhaeltnisse.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))}");
    }

    [Property(MaxTest = 2000)]
    public void Beliebiger_Text_ergibt_immer_ein_Ergebnis(string? text, bool? kopf)
    {
        var t = Tabelleneinlesen.Lesen(text, null, kopf);
        Assert.Equal(t.Zeilen.Count, t.Quellzeilen.Count);
        foreach (var z in t.Zeilen)
        {
            var r = Positionsleser.Lesen(z, Heute);
            Assert.True(r.Fehler.Count > 0 || (r.Angabe.OhneZeichnung ? r.Angabe.Bezeichnung.Length > 0 : r.Angabe.Zeichnungsnummer.Length is > 0 and <= Positionsleser.ZeichnungsnummerMaxLaenge));
            Assert.Contains(r.Angabe.Verfahren, Verfahrensvorschlag.Alle);
        }
    }

    /// <summary>Zeichen, die Tabellen ausmachen, viel dichter als im reinen Zufall.</summary>
    [Property(MaxTest = 2000)]
    public Property Tabellenaehnlicher_Zufall_ergibt_immer_ein_Ergebnis() =>
        Prop.ForAll(Gen.Elements("\t", ";", ",", "\"", "\n", "\r\n", "  ", " ", "Index", "Menge", "1.000", "E+07", "KW", "4711-1", "Rev", "=", "'", "kg", "\0", "ß", "/", "0").ListOf().Select(l => string.Concat(l)).ToArbitrary(), text =>
        {
            foreach (var z in Tabelleneinlesen.Lesen(text).Zeilen)
            {
                Positionsleser.Lesen(z, Heute);
            }
        });

    /// <summary>Was ein Tabellenprogramm schreibt (Zellen in Anführungszeichen), liest sich Zelle für Zelle wieder.</summary>
    [Property]
    public void Geschriebenes_liest_sich_gleich(NonEmptyArray<NonEmptyString> namen, bool tab)
    {
        var werte = namen.Get.Take(50).Select((n, i) => (Nr: $"Z-{i}", Text: Positionsleser.Saeubern(n.Get))).ToList();
        var trenner = tab ? '\t' : ';';
        var text = new StringBuilder($"Zeichnung{trenner}Bezeichnung\r\n");
        foreach (var (nr, t) in werte)
        {
            text.Append(nr).Append(trenner).Append('"').Append(t.Replace("\"", "\"\"", StringComparison.Ordinal)).Append("\"\r\n");
        }
        var gelesen = Tabelleneinlesen.Lesen(text.ToString()).Zeilen;
        Assert.Equal(werte.Select(w => (w.Nr, Leer(Positionsleser.Saeubern(w.Text)))), gelesen.Select(z => (z.Zeichnungsnummer!, z.Bezeichnung)));

        static string? Leer(string t) => t.Length == 0 ? null : t;
    }
}

/// <summary>Regeln der Mappe: Übernahmeplan, Stand, Vorgaben, Gründe, Export.</summary>
public class AnfrageregelnTests
{
    private static Positionsschluessel S(string zeichnung, string index) => Positionsschluessel.Aus(zeichnung, index);

    private static List<Zeilenbefund> Plan(Positionsschluessel[] vorhanden, params Positionsschluessel?[] zeilen) => [.. Uebernahmeplan.Planen(vorhanden, zeilen).Select(p => p.Befund)];

    [Fact]
    public void Plan_erkennt_vorhandene_doppelte_und_fehlerhafte_Zeilen()
    {
        Assert.Equal([Zeilenbefund.SchonInAnfrage, Zeilenbefund.Neu, Zeilenbefund.Doppelt, Zeilenbefund.Neu, Zeilenbefund.Fehler], Plan([S("A", "1")], S("A", "1"), S("B", "a"), S("B", "A"), S("A", "2"), null));
        Assert.Equal(1, Uebernahmeplan.Planen([], [null, S("B", "a"), S("B", "A")])[2].Erste);
    }

    [Fact]
    public void Nachgereichter_Index_ist_keine_neue_Position_und_die_alte_Liste_aendert_danach_nichts()
    {
        Assert.Equal([Zeilenbefund.IndexNachgereicht], Plan([S("A", "offen")], S("A", "B")));
        // Dieselbe Liste ohne Index noch einmal, nachdem der Index nachgereicht ist.
        Assert.Equal([Zeilenbefund.SchonInAnfrage], Plan([S("A", "B")], S("A", "offen")));
        // Nur der erste Index ersetzt das Kennzeichen.
        Assert.Equal([Zeilenbefund.IndexNachgereicht, Zeilenbefund.Neu], Plan([S("A", "offen")], S("A", "B"), S("A", "C")));
        Assert.Equal([Zeilenbefund.Doppelt, Zeilenbefund.Neu], Plan([], S("A", "offen"), S("A", "B")));
    }

    [Property]
    public void Zweimal_dieselbe_Liste_legt_nichts_doppelt_an(byte[] zeichnungen, byte[] indizes)
    {
        var zeilen = zeichnungen.Zip(indizes, (z, i) => (Positionsschluessel?)S($"Z{z % 5}", i % 4 == 0 ? "offen" : $"{i % 4}")).ToList();
        HashSet<Positionsschluessel> bestand = [S("Z1", "offen"), S("Z2", "1")];
        void Uebernehmen()
        {
            foreach (var (plan, zeile) in Uebernahmeplan.Planen(bestand, zeilen).Zip(zeilen))
            {
                if (plan.Befund == Zeilenbefund.IndexNachgereicht)
                {
                    Assert.True(bestand.Remove(zeile!.Value.MitOffenem()));
                }
                if (plan.Befund is Zeilenbefund.Neu or Zeilenbefund.IndexNachgereicht)
                {
                    Assert.True(bestand.Add(zeile!.Value));
                }
            }
        }
        Uebernehmen();
        var danach = bestand.ToHashSet();
        Assert.All(zeilen, z => Assert.Contains(bestand, b => b.Zeichnung == z!.Value.Zeichnung));
        Uebernehmen();
        Assert.Equal(danach, bestand);
    }

    [Theory]
    [InlineData(Positionsstand.Offen, false, Positionsstatus.Offen)]
    [InlineData(Positionsstand.Kalkuliert, true, Positionsstatus.Rueckfrage)]
    [InlineData(Positionsstand.NichtMachbar, true, Positionsstatus.NichtMachbar)]
    [InlineData(Positionsstand.Freigegeben, false, Positionsstatus.Freigegeben)]
    public void Status_aus_Stand_und_Rueckfrage(Positionsstand stand, bool rueckfrage, Positionsstatus status) => Assert.Equal(status, Positionsregeln.Status(stand, rueckfrage));

    [Theory]
    [InlineData(Positionsstand.Offen, true, false, Positionsstand.InArbeit)]
    [InlineData(Positionsstand.Kalkuliert, true, false, Positionsstand.Kalkuliert)]
    [InlineData(Positionsstand.Kalkuliert, false, true, Positionsstand.Freigegeben)]
    [InlineData(Positionsstand.Freigegeben, true, true, Positionsstand.InArbeit)]
    [InlineData(Positionsstand.InArbeit, false, false, Positionsstand.Offen)]
    [InlineData(Positionsstand.NichtMachbar, true, true, Positionsstand.NichtMachbar)]
    public void Stand_folgt_den_Versionen(Positionsstand bisher, bool inArbeit, bool freigegeben, Positionsstand danach) => Assert.Equal(danach, Positionsregeln.AusVersionen(bisher, inArbeit, freigegeben));

    [Fact]
    public void Vorgabe_wirkt_nur_wo_nichts_uebersteuert_ist()
    {
        var geerbt = Positionsregeln.Vorgabe([10, 50, 200], 50, 1, null, null, null, null, null);
        Assert.Equal((50, 1, false), (geerbt.Hauptmenge, geerbt.Preiseinheit, geerbt.Abweichend));
        Assert.Equal([10, 50, 200], geerbt.Staffelmengen);
        var eigen = Positionsregeln.Vorgabe([10, 50, 200], 50, 1, null, [500, 1000], null, 100, null);
        Assert.Equal((500, 100, true), (eigen.Hauptmenge, eigen.Preiseinheit, eigen.Abweichend));
        // Eigene Hauptmenge kommt zur Staffel der Anfrage dazu.
        Assert.Equal([10, 50, 75, 200], Positionsregeln.Vorgabe([10, 50, 200], 50, 1, null, null, 75, null, null).Staffelmengen);
    }

    /// <summary>Konzept 11.4: Eine Zahl in der Zeile heißt „nur diese Menge“, gleich welche Mengen für alle gelten; mehrere ersetzen sie ganz.</summary>
    [FsCheck.Xunit.Property]
    public bool Eigene_Mengen_gelten_allein(FsCheck.PositiveInt[] eigene, FsCheck.PositiveInt[] kopf, FsCheck.PositiveInt haupt)
    {
        ArgumentNullException.ThrowIfNull(eigene);
        ArgumentNullException.ThrowIfNull(kopf);
        ArgumentNullException.ThrowIfNull(haupt);
        int[] mengen = [.. eigene.Take(5).Select(m => m.Get).Distinct().Order()];
        int[] alle = [.. kopf.Take(5).Select(m => m.Get).Append(haupt.Get).Distinct().Order()];
        var a = Positionsleser.Lesen(new("1", "A", "x", Menge: string.Join(" / ", mengen)), new DateOnly(2026, 12, 22)).Angabe;
        var v = Positionsregeln.Vorgabe(alle, haupt.Get, 1, null, a.Staffelmengen, a.Menge, null, null);
        return mengen.Length == 0 ? !v.Abweichend && v.Staffelmengen.SequenceEqual(alle) : v.Staffelmengen.SequenceEqual(mengen) && mengen.Contains(v.Hauptmenge);
    }

    [Fact]
    public void Gruende_verlangen_Auswahl_und_Erlaeuterung()
    {
        Assert.Equal(["grund"], Positionsregeln.Grundfehler(Positionsregeln.Ablehnungsgruende, "gibtsnicht", "x").Keys);
        Assert.Equal(["text"], Positionsregeln.Grundfehler(Positionsregeln.Ablehnungsgruende, "Verfahren", " ").Keys);
        Assert.Empty(Positionsregeln.Grundfehler(Positionsregeln.Rueckfragegruende, Positionsregeln.IndexOffen, null));
        Assert.All(Positionsregeln.Ablehnungsgruende, g => Assert.True(g.TextPflicht));
        Assert.Equal("Verfahren nicht im Haus: Verzahnen", Positionsregeln.Grundtext(Positionsregeln.Ablehnungsgruende, "Verfahren", " Verzahnen "));
    }

    [Theory]
    [InlineData(Anfragestatus.Offen, Anfragestatus.Angeboten, true)]
    [InlineData(Anfragestatus.Offen, Anfragestatus.Abgelehnt, true)]
    [InlineData(Anfragestatus.Angeboten, Anfragestatus.Verloren, true)]
    [InlineData(Anfragestatus.Angeboten, Anfragestatus.Abgelehnt, false)]
    [InlineData(Anfragestatus.Verloren, Anfragestatus.Offen, true)]
    [InlineData(Anfragestatus.Offen, Anfragestatus.Offen, false)]
    public void Abschluss(Anfragestatus von, Anfragestatus nach, bool erlaubt) => Assert.Equal(erlaubt, Positionsregeln.DarfAbschliessen(von, nach));

    [Fact]
    public void Fortschritt_zaehlt_und_kennt_das_Ende()
    {
        var f = Positionsregeln.Zaehlen([Positionsstatus.Freigegeben, Positionsstatus.Kalkuliert, Positionsstatus.Rueckfrage, Positionsstatus.NichtMachbar]);
        Assert.Equal((4, 2, 1, 1, false), (f.Gesamt, f.Fertig, f.Rueckfragen, f.NichtMachbar, f.AllesEntschieden));
        Assert.True(Positionsregeln.Zaehlen([Positionsstatus.Freigegeben, Positionsstatus.NichtMachbar]).AllesEntschieden);
        Assert.False(Positionsregeln.Zaehlen([]).AllesEntschieden);
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+49", "'+49")]
    [InlineData("-Platte", "'-Platte")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("  =1", "'  =1")]
    [InlineData("＝1", "'＝1")]
    [InlineData("Platte =1", "Platte =1")]
    public void Export_entschaerft_Formeln(string roh, string zelle) => Assert.Equal(zelle, CsvAusgabe.Entschaerft(roh));

    [Fact]
    public void Export_schreibt_deutsche_Zahlen_und_maskiert_Trennzeichen()
    {
        var csv = new CsvAusgabe().Text("A;\"b\"\nc").Zahl(1234.5m).Zahl(null).Zahl(-1m).Tag(new(2027, 1, 5)).Ganz(3).Ende();
        Assert.Equal("\"A;\"\"b\"\" c\";1234,50;;-1,00;05.01.2027;3\r\n", csv.ToString());
        Assert.Equal([0xEF, 0xBB, 0xBF], csv.Bytes()[..3]);
    }

    /// <summary>Kein Text beginnt im Export mit einem Formelzeichen, und die Datei liest sich mit dem eigenen Einleser Zelle für Zelle zurück.</summary>
    [Property(MaxTest = 500)]
    public void Export_ist_nie_eine_Formel_und_bleibt_lesbar(NonNull<string> text)
    {
        var zelle = CsvAusgabe.Entschaerft(text.Get).TrimStart();
        Assert.False(zelle.Length > 0 && "=+-@\t\r＝＋－＠".Contains(zelle[0], StringComparison.Ordinal));
        var csv = new CsvAusgabe().Text("Zeichnung").Text("Bezeichnung").Ende().Text("Z1").Text(text.Get).Ende();
        Assert.Equal(Positionsleser.Saeubern(CsvAusgabe.Entschaerft(text.Get)), Tabelleneinlesen.Lesen(csv.ToString()).Zeilen[0].Bezeichnung ?? "");
    }
}
