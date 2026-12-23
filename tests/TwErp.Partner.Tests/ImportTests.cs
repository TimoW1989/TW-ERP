using System.Text;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;
using TwErp.Partner.Domain.Import;

namespace TwErp.Partner.Tests;

/// <summary>Einlesen beliebiger Dateien: Zeichensätze, Trennzeichen, Anführungszeichen, Grenzen.</summary>
public class DateileserTests
{
    static DateileserTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const string Text = "Name;Ort\r\nMüller & Söhne;Weißenstadt\r\nÄpfel Übersee;Öd\r\n";

    private static IEnumerable<string[]> Zellen(Dateiinhalt d) => d.Zeilen.Select(z => z.Zellen.ToArray());

    public static TheoryData<string, byte[]> Zeichensaetze => new()
    {
        { "Utf8", Encoding.UTF8.GetBytes(Text) },
        { "Utf8", [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(Text)] },
        { "Windows", Encoding.GetEncoding(1252).GetBytes(Text) },
        { "Dos", Encoding.GetEncoding(850).GetBytes(Text) },
        { "Utf16", [.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes(Text)] },
        { "Utf16", Encoding.Unicode.GetBytes(Text) },
        { "Utf16", [.. Encoding.BigEndianUnicode.Preamble, .. Encoding.BigEndianUnicode.GetBytes(Text)] },
    };

    [Theory]
    [MemberData(nameof(Zeichensaetze))]
    public void Umlaute_kommen_aus_jedem_ueblichen_Zeichensatz_richtig_an(string satz, byte[] datei)
    {
        var d = Dateileser.Lesen(datei);
        Assert.Null(d.Fehler);
        Assert.Equal((satz, ";"), (d.Zeichensatz.ToString(), d.Trennzeichen));
        Assert.Empty(d.Hinweise);
        Assert.Equal([["Name", "Ort"], ["Müller & Söhne", "Weißenstadt"], ["Äpfel Übersee", "Öd"]], Zellen(d));
    }

    [Fact]
    public void Falsch_gewaehlter_Zeichensatz_wird_gemeldet()
    {
        var d = Dateileser.Lesen(Encoding.GetEncoding(1252).GetBytes(Text), Zeichensatz.Utf8);
        Assert.Contains("anderen Zeichensatz", Assert.Single(d.Hinweise), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a;b\n1,5;2", ";")]
    [InlineData("a\tb\n1;5\t2", "\t")]
    [InlineData("a,b\n1,2", ",")]
    [InlineData("a|b\n1|2", "|")]
    [InlineData("\"a,b,c\";d\n1;2", ";")]
    [InlineData("sep=,\na,b;c\n1,2", ",")]
    [InlineData("nur eine Spalte\nx", ";")]
    public void Trennzeichen(string text, string erwartet) => Assert.Equal(erwartet, Dateileser.Lesen(Encoding.UTF8.GetBytes(text)).Trennzeichen);

    [Fact]
    public void Anfuehrungszeichen_Umbrueche_und_Zeilennummern_wie_im_Tabellenprogramm()
    {
        var d = Dateileser.Lesen("sep=;\r\nName;Zusatz\r\n\"Muster \"\"Nord\"\"; Werk\";\"erste\r\nzweite\tZeile\"\r\n\r\n;;\r\n '+49 000 1; \"x\" y\r\n"u8.ToArray());
        Assert.Equal([["Name", "Zusatz"], ["Muster \"Nord\"; Werk", "erste zweite Zeile"], ["+49 000 1", "x y"]], Zellen(d));
        // Zeile 1 ist „sep=;“, die Zelle mit Umbruch reicht über 3 und 4, 5 und 6 sind leer.
        Assert.Equal([2, 3, 7], d.Zeilen.Select(z => z.Nummer));
        Assert.Empty(d.Hinweise);
    }

    [Fact]
    public void Offenes_Anfuehrungszeichen_leere_Datei_Arbeitsmappe_und_Grenzen()
    {
        Assert.Contains("nicht geschlossen", Assert.Single(Dateileser.Lesen("a;b\n\"offen;x\n1;2"u8.ToArray()).Hinweise), StringComparison.Ordinal);
        Assert.Equal("Die Datei ist leer.", Dateileser.Lesen([]).Fehler);
        Assert.Equal("Die Datei ist leer.", Dateileser.Lesen(" \r\n;;;\n"u8.ToArray()).Fehler);
        Assert.Contains("Arbeitsmappe", Dateileser.Lesen("PK\u0003\u0004abc"u8.ToArray()).Fehler, StringComparison.Ordinal);
        Assert.Contains("größer als 10 MB", Dateileser.Lesen(new byte[Dateileser.MaxBytes + 1]).Fehler, StringComparison.Ordinal);
        byte[] Zeilen(int n) => Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, n).Select(i => $"Muster {i}\n")));
        // Überschrift und 10.000 Zeilen gehen, eine mehr nicht: abgeschnitten wird nie.
        Assert.Equal(Dateileser.MaxZeilen + 1, Dateileser.Lesen(Zeilen(Dateileser.MaxZeilen + 1)).Zeilen.Count);
        var zuviel = Dateileser.Lesen(Zeilen(Dateileser.MaxZeilen + 2));
        Assert.Equal("Die Datei hat mehr als 10.000 Zeilen. In mehrere Dateien teilen.", zuviel.Fehler);
        Assert.Empty(zuviel.Zeilen);
        Assert.Equal(Dateileser.MaxSpalten, Dateileser.Lesen(Encoding.UTF8.GetBytes(string.Join(';', Enumerable.Range(1, 300)))).Zeilen[0].Zellen.Count);
    }

    private static void Haltbar(Dateiinhalt d)
    {
        Assert.True(d.Zeilen.Count <= Dateileser.MaxZeilen + 1);
        Assert.Equal(d.Zeilen.Select(z => z.Nummer).Order().Distinct(), d.Zeilen.Select(z => z.Nummer));
        foreach (var zelle in d.Zeilen.SelectMany(z => z.Zellen))
        {
            Assert.True(zelle.Length <= Dateileser.MaxZelle + 1);
            Assert.DoesNotContain(zelle, char.IsControl);
            Assert.Equal(zelle.Trim(), zelle);
            // Lässt sich in UTF-8 speichern: keine halben Ersatzzeichenpaare.
            _ = new UTF8Encoding(false, true).GetBytes(zelle);
        }
    }

    /// <summary>Keine Bytefolge wirft; was herauskommt, nimmt die Datenbank.</summary>
    [Property(MaxTest = 1000)]
    public void Beliebige_Bytes_werfen_nie(byte[] datei, int satz)
    {
        Haltbar(Dateileser.Lesen(datei));
        Haltbar(Dateileser.Lesen(datei, (Zeichensatz)(Math.Abs(satz % 4))));
    }

    private static readonly Gen<string> Schnipsel = Gen.Elements("\"", "\"\"", ";", ",", "\t", "|", "\r", "\n", "\r\n", "sep=;", "Name", "Müller", " ", "'=1+1", "\0", "\u200B", "\uD83D", "🙂", "PLZ", "1.234,56", "E-Mail", "Ansprechpartner", "D", "4,93E+11");

    /// <summary>Auch wildes CSV läuft durch Erkennen, Lesen und Prüfen, ohne zu werfen.</summary>
    [Property(MaxTest = 1000)]
    public Property Beliebiges_CSV_laeuft_durch_alle_Stufen() => Prop.ForAll(Schnipsel.ListOf().Select(l => string.Concat(l)).ToArbitrary(), Gen.Elements(Enum.GetValues<Importfeld>()).ListOf().ToArbitrary(), (text, felder) =>
    {
        var d = Dateileser.Lesen(Encoding.UTF8.GetBytes(text));
        Haltbar(d);
        var vergleich = new Importdubletten([]);
        foreach (var z in d.Zeilen)
        {
            var erkannt = Importspalten.Erkennen(z.Zellen);
            Assert.Equal(z.Zellen.Count, erkannt.Count);
            Assert.All(erkannt.Where(e => e.Person), e => Assert.Equal(Importfeld.Ignorieren, e.Feld));
            var (satz, _, _) = Importleser.Lesen(z, [.. felder], Partnerrolle.Kunde);
            Assert.NotEmpty(satz.Rollen);
            _ = vergleich.Vergleiche(satz);
        }
    });

    private static readonly Gen<string> Zelle = Gen.Elements("Müller", "a;b", "x,y", "sagt \"hallo\"", "zwei Worte", "1.234,56", "ß", "").ListOf(3).Select(l => string.Join(' ', l.Where(w => w.Length > 0)));

    /// <summary>Geschrieben und gelesen ergibt dieselben Zellen, mit jedem Trennzeichen.</summary>
    [Property(MaxTest = 300)]
    public Property Schreiben_und_Lesen_ergibt_dasselbe() => Prop.ForAll(Zelle.ListOf(3).ListOf().Select(z => z.Where(x => x.Any(c => c.Length > 0)).ToList()).ToArbitrary(), Gen.Elements(';', '\t', ',', '|').ToArbitrary(), (zeilen, trenner) =>
    {
        var text = $"sep={trenner}\r\n" + string.Concat(zeilen.Select(z => string.Join(trenner, z.Select(c => $"\"{c.Replace("\"", "\"\"", StringComparison.Ordinal)}\"")) + "\r\n"));
        Assert.Equal(zeilen.Select(z => z.ToArray()), Zellen(Dateileser.Lesen(Encoding.UTF8.GetBytes(text))));
    });
}

/// <summary>Überschriften, deutsche Schreibweisen je Zeile, Personen nur auf Wunsch.</summary>
public class ImportleserTests
{
    [Fact]
    public void Uebliche_Ueberschriften_werden_erkannt_Personen_nie()
    {
        string[] kopf = ["Kd-Nr.", "Firma", "Straße/Haus-Nr.", "PLZ", "Ort", "USt.-IdNr.", "E-Mail", "Ansprechpartner", "Mobiltelefon", "Kontakt E-Mail", "Umsatz 2025", "Firma"];
        var e = Importspalten.Erkennen(kopf);
        Assert.Equal([Importfeld.Debitorennummer, Importfeld.Name, Importfeld.Strasse, Importfeld.Plz, Importfeld.Ort, Importfeld.UstIdNr, Importfeld.EMail, Importfeld.Ignorieren, Importfeld.Ignorieren, Importfeld.Ignorieren, Importfeld.Ignorieren, Importfeld.Ignorieren],
            e.Select(x => x.Feld));
        Assert.Equal([7, 8, 9], e.Select((x, i) => (x, i)).Where(x => x.x.Person).Select(x => x.i));
        Assert.True(Importspalten.IstKopf(kopf));
        Assert.True(Importspalten.IstKopf(["Name"]));
        Assert.True(Importspalten.IstKopf(["Bez", "Stadt"]));
        Assert.False(Importspalten.IstKopf(["Muster GmbH", "00001", "Musterstadt"]));
        Assert.False(Importspalten.IstKopf(["Muster GmbH", "Kunde"]));
        Assert.False(Importspalten.IstKopf(["Muster GmbH", "Name 2"]));
        Assert.Equal(Importfeld.Ignorieren, Importspalten.ZumMerken(Importfeld.Ansprechpartner));
        Assert.Equal(Importfeld.Ort, Importspalten.ZumMerken(Importfeld.Ort));
    }

    [Fact]
    public void Die_eigene_Vorlage_wird_vollstaendig_erkannt()
    {
        var kopf = Importspalten.Vorlage.Select(v => Importspalten.Felder.First(f => f.Feld == v).Text).ToList();
        Assert.Equal(Importspalten.Vorlage, Importspalten.Erkennen(kopf).Select(e => e.Feld));
    }

    private static (Importsatz Satz, Dictionary<string, string> Fehler, List<string> Hinweise) Lies(params (Importfeld Feld, string Wert)[] zellen) =>
        Importleser.Lesen(new(7, [.. zellen.Select(z => z.Wert)]), [.. zellen.Select(z => z.Feld)], Partnerrolle.Kunde);

    [Theory]
    [InlineData("", "1067", "Musterstadt", "DE", "01067", "Musterstadt", 1)]
    [InlineData("Deutschland", "", "01067 Musterstadt", "DE", "01067", "Musterstadt", 0)]
    [InlineData("D", "D-01067", "Musterstadt", "DE", "01067", "Musterstadt", 0)]
    [InlineData("Österreich", "1010", "Beispielort", "AT", "1010", "Beispielort", 0)]
    [InlineData("CH", "CH-8000", "Beispielort", "CH", "8000", "Beispielort", 0)]
    [InlineData("dk", "0000", "Eksempelby", "DK", "0000", "Eksempelby", 0)]
    public void Land_und_PLZ_in_ueblichen_Schreibweisen(string land, string plz, string ort, string erwartetLand, string erwartetPlz, string erwartetOrt, int hinweise)
    {
        var (s, fehler, h) = Lies((Importfeld.Name, "Muster"), (Importfeld.Land, land), (Importfeld.Plz, plz), (Importfeld.Ort, ort));
        Assert.Empty(fehler);
        Assert.Equal((erwartetLand, erwartetPlz, erwartetOrt, hinweise), (s.Land, s.Plz, s.Ort, h.Count));
    }

    [Fact]
    public void Unlesbares_steht_am_Feld_und_wird_nicht_geraten()
    {
        var (_, fehler, _) = Lies((Importfeld.Name, "Muster"), (Importfeld.Land, "Atlantis"), (Importfeld.Rolle, "Kunde, Freund"), (Importfeld.Telefon, "4,93012E+11"));
        Assert.Equal("Das Land „Atlantis“ ist nicht bekannt.", fehler["land"]);
        Assert.Contains("„Freund“", fehler["rolle"], StringComparison.Ordinal);
        Assert.Contains("gerundete Zahl", fehler["telefon"], StringComparison.Ordinal);
    }

    [Fact]
    public void Rollen_Hausnummer_und_Kontaktdaten_ohne_Person()
    {
        var (s, fehler, hinweise) = Lies((Importfeld.Name, "Muster"), (Importfeld.Rolle, "Lieferant/Kunde"), (Importfeld.Strasse, "Musterweg"), (Importfeld.Hausnummer, "4a"), (Importfeld.AnsprechpartnerTelefon, "+49 000 1"), (Importfeld.UstIdNr, "de 000 000 100"));
        Assert.Empty(fehler);
        Assert.Equal([Partnerrolle.Kunde, Partnerrolle.Lieferant], s.Rollen);
        Assert.Equal(("Musterweg 4a", "DE000000100", null), (s.Strasse, s.UstIdNr, s.PersonTelefon));
        Assert.Contains("ohne Namen", Assert.Single(hinweise), StringComparison.Ordinal);
    }
}

/// <summary>Dubletten gegen Bestand und Datei; dieselbe Datei zweimal legt nichts doppelt an.</summary>
public class ImportdublettenTests
{
    private static Importsatz Satz(int zeile, string name, string? plz = null, string? ort = null, string? debitor = null, string? ust = null, string? telefon = null) =>
        new(zeile, name, null, null, null, plz, ort, "DE", telefon, null, ust, null, debitor, null, null, null, [Partnerrolle.Kunde], null, null, null, null);

    private static Vergleichssatz Aus(Importsatz s, string? nummer) =>
        new(nummer is null ? $"Zeile {s.Zeile}" : $"{nummer} {s.Name}", nummer, s.Namensschluessel, s.Plz, s.Ortschluessel, s.UstIdNr, s.Debitorennummer, null, Kontaktform.Telefonschluessel(s.Telefon, "DE"));

    private static readonly Importsatz Vorhanden = Satz(0, "Muster Apparatebau GmbH", "00001", "Musterstadt", "D1", "DE000000100", "+49 000 11");

    [Theory]
    [InlineData("MUSTER APPARATEBAU", "00001", "musterstadt", null, null, null, "Vorhanden", "gleicher Name und Ort wie 100001 Muster Apparatebau GmbH")]
    [InlineData("Ganz anders", "00009", "Woanders", "d1", null, null, "Vorhanden", "Debitorennummer d1 wie 100001 Muster Apparatebau GmbH")]
    [InlineData("Muster Werk Zwei", "00009", "Woanders", null, "DE000000100", null, "Pruefen", "gleiche USt-IdNr. wie 100001 Muster Apparatebau GmbH")]
    [InlineData("Muster Apparatebau", "00009", "Woanders", null, null, null, "Pruefen", "gleicher Name, anderer Ort: 100001 Muster Apparatebau GmbH")]
    [InlineData("Muster Apparatebau", null, null, null, null, null, "Pruefen", "gleicher Name, anderer Ort: 100001 Muster Apparatebau GmbH")]
    [InlineData("Neuer Name", "00009", "Woanders", null, null, "0049 000 11", "Pruefen", "gleiche Telefonnummer wie 100001 Muster Apparatebau GmbH")]
    [InlineData("Muster Aparatebau", "00001", "Musterstadt", null, null, null, "Pruefen", "ähnlicher Name, gleiche PLZ: 100001 Muster Apparatebau GmbH")]
    [InlineData("Beispiel Technik", "00001", "Musterstadt", "D2", "DE000000206", "+49 000 12", "Neu", null)]
    public void Gegen_den_Bestand(string name, string? plz, string? ort, string? debitor, string? ust, string? telefon, string befund, string? grund)
    {
        var u = new Importdubletten([Aus(Vorhanden, "100001")]).Vergleiche(Satz(2, name, plz, ort, debitor, ust, telefon));
        Assert.Equal((befund, grund), (u.Befund.ToString(), u.Grund));
        Assert.Equal(befund == "Neu" ? null : "100001", u.Partner);
    }

    [Fact]
    public void Gleiche_Buchungsnummer_mit_anderem_Namen_in_der_Datei_ist_ein_Fehler()
    {
        var u = new Importdubletten([Aus(Vorhanden with { Zeile = 4 }, null)]).Vergleiche(Satz(9, "Beispiel", debitor: "D1"));
        Assert.Equal((Importbefund.Fehler, "Debitorennummer D1 steht schon in Zeile 4 mit anderem Namen"), (u.Befund, u.Grund));
    }

    private static readonly Gen<Importsatz> Saetze =
        from name in Gen.Elements("Muster", "Muster GmbH", "Beispiel", "Beispiel Nord", "Demo & Söhne", "Demo und Soehne KG")
        from plz in Gen.Elements("00001", "00002", null)
        from debitor in Gen.Elements("D1", "D2", null, null, null)
        select Satz(0, name, plz, plz is null ? null : "Ort " + plz, debitor);

    /// <summary>Zweiter Lauf derselben Datei: Jede Zeile, die beim ersten angelegt wurde, ist vorhanden; neu ist keine.</summary>
    [Property(MaxTest = 500)]
    public Property Dieselbe_Datei_ein_zweites_Mal_legt_nichts_an() => Prop.ForAll(Saetze.ListOf().ToArbitrary(), zeilen =>
    {
        List<Importsatz> datei = [.. zeilen.Select((s, i) => s with { Zeile = i + 2 })];
        List<(Importsatz Satz, Importbefund Befund)> Lauf(IReadOnlyList<Importsatz> bestand)
        {
            var v = new Importdubletten(bestand.Select((s, i) => Aus(s, $"{100001 + i}")));
            var ergebnis = new List<(Importsatz, Importbefund)>();
            foreach (var s in datei)
            {
                var u = v.Vergleiche(s);
                if (u.Befund != Importbefund.Fehler)
                {
                    v.Aufnehmen(Aus(s, null));
                }
                ergebnis.Add((s, u.Befund));
            }
            return ergebnis;
        }
        // Auch die Prüffälle sind angelegt: der ungünstigste Fall.
        var angelegt = Lauf([]).Where(z => z.Befund is Importbefund.Neu or Importbefund.Pruefen).Select(z => z.Satz).ToList();
        var zweiter = Lauf(angelegt);
        return zweiter.All(z => z.Befund is not Importbefund.Neu) && zweiter.Where(z => angelegt.Contains(z.Satz)).All(z => z.Befund == Importbefund.Vorhanden);
    });
}

/// <summary>Vorschläge der Zuordnungsliste: begründet, eindeutig nur ohne ebenso guten zweiten.</summary>
public class ZuordnungsregelTests
{
    private static Zuordnungskandidat P(string nummer, string name, string? kurz = null, string? debitor = null, bool gesperrt = false, string? nachfolger = null) =>
        new(nummer, name, null, kurz ?? Partnerregeln.Kurznamevorschlag(name), debitor, null, gesperrt, nachfolger);

    private static readonly Zuordnungsregel Regel = new([
        P("100001", "Demokunde 10001 GmbH", debitor: "D10001"), P("100002", "Demokunde 10002 GmbH & Co. KG"), P("100003", "Beispiel Fördertechnik e. K."), P("100004", "Muster Nord GmbH", "Muster"), P("100005", "Muster Süd GmbH", "Muster"),
        P("100008", "Alte Dreherei Beispiel GmbH", gesperrt: true, nachfolger: "100003"), P("100009", "Gesperrte Firma GmbH", gesperrt: true)]);

    [Theory]
    [InlineData("Demokunde 10001", "100001", "gleicher Kurzname", true)]
    [InlineData("DEMOKUNDE-10001 GmbH", "100001", "gleicher Name ohne Rechtsform", true)]
    [InlineData("Kunde D10001 (alt)", "100001", "die Debitorennummer D10001 steht im Text", true)]
    [InlineData("Fa. Meier, 100003", "100003", "die Partnernummer steht im Text", true)]
    [InlineData("Beispiel Foerdertechnik", "100003", "gleicher Name ohne Rechtsform", true)]
    [InlineData("Beispiel Fördertechnk", "100003", "ähnlicher Name", false)]
    [InlineData("Alte Dreherei Beispiel", "100003", "ersetzt durch 100003", true)]
    [InlineData("Muster", "100004", "gleicher Kurzname", false)]
    public void Vorschlag_mit_Grund(string text, string nummer, string grund, bool eindeutig)
    {
        var v = Regel.Vorschlagen(text)[0];
        Assert.Equal((nummer, eindeutig), (v.Nummer, v.Eindeutig));
        Assert.Contains(grund, v.Grund, StringComparison.Ordinal);
    }

    [Fact]
    public void Andere_Zahl_ist_eine_andere_Firma_und_Gesperrte_ohne_Nachfolger_fehlen()
    {
        Assert.Empty(Regel.Vorschlagen("Demokunde 10003"));
        Assert.Empty(Regel.Vorschlagen("Gesperrte Firma"));
        Assert.Empty(Regel.Vorschlagen("???"));
        // Früher so zugeordnet schlägt alles, bleibt aber ein Vorschlag.
        var v = Regel.Vorschlagen("Bekannter Spitzname", ["100002"]);
        Assert.Equal(("100002", "diese Schreibweise ist ihm schon zugeordnet"), (v[0].Nummer, v[0].Grund));
    }

    [Property(MaxTest = 500)]
    public bool Beliebiger_Text_wirft_nie_und_ergibt_hoechstens_einen_eindeutigen(NonNull<string> text)
    {
        var v = Regel.Vorschlagen(text.Get);
        return v.Count <= 3 && v.Count(x => x.Eindeutig) <= 1 && v.All(x => x.Grund.Length > 0) && Zuordnungsregel.Gruppenschluessel(text.Get) is not null;
    }

    [Theory]
    [InlineData("musterapparatebau", "musterapparatebau", 1)]
    [InlineData("muster10001", "muster10002", 0)]
    [InlineData("", "muster", 0)]
    public void Aehnlichkeit_in_Grenzfaellen(string a, string b, double erwartet) => Assert.Equal(erwartet, Aehnlichkeit.Zwischen(a, b));

    /// <summary>„  abc “ und „  abd “ haben je vier Dreiergruppen, zwei davon gemeinsam („  a“, „ ab“): 2 ÷ 6.</summary>
    [Fact]
    public void Aehnlichkeit_von_Hand_gerechnet() => Assert.Equal(2.0 / 6, Aehnlichkeit.Zwischen("abc", "abd"), 12);
}
