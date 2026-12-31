using System.Text;

namespace TwErp.Betrieb.Tests;

public sealed class SicherungsinhaltTests
{
    /// <summary>So schreibt <c>pg_restore --data-only</c>; Zeitpunkte hier in deutscher Zeit.</summary>
    private const string Deutsch = """
        --
        -- PostgreSQL database dump
        --
        SET client_encoding = 'UTF8';

        COPY kern.installation (id, umgebung) FROM stdin;
        1	prod
        \.

        COPY auftrag."Auftrag" (id, name, am, "leer") FROM stdin;
        1	Müller\tGmbH	2026-07-01 12:00:00.5+02	\N
        2	Meier	0001-01-01 00:53:28+00:53:28	\N
        \.

        COPY kern.__ef_migrations_history (migration_id, product_version) FROM stdin;
        20260101_Start	10.0.0
        \.

        COPY auftrag.leer (id) FROM stdin;
        \.

        SELECT pg_catalog.setval('auftrag.nummer_seq', 17, true);

        """;

    private static Sicherungsinhalt Lesen(string text, int stueck = int.MaxValue)
    {
        var leser = new Inhaltsleser();
        var alles = Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"));
        for (var i = 0; i < alles.Length;)
        {
            var n = Math.Min(stueck, alles.Length - i);
            leser.Lesen(alles.AsSpan(i, n));
            i += n;
        }
        return leser.Fertig();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(int.MaxValue)]
    public void Zaehlt_Tabellen_gleich_wie_die_Ausgabe_gestueckelt_ist(int stueck)
    {
        var inhalt = Lesen(Deutsch, stueck);

        Assert.Equal(["auftrag.Auftrag", "auftrag.leer", "kern.__ef_migrations_history", "kern.installation"], inhalt.Tabellen.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(2, inhalt.Tabellen["auftrag.Auftrag"].Zeilen);
        Assert.Equal(0, inhalt.Tabellen["auftrag.leer"].Zeilen);
        Assert.Equal("prod", inhalt.Umgebung);
        Assert.Equal(["kern/20260101_Start"], inhalt.Migrationen);
        Assert.Equal("17, true", inhalt.Zaehler["auftrag.nummer_seq"]);
        Assert.Empty(Lesen(Deutsch).Abweichungen(inhalt));
    }

    [Fact]
    public void Andere_Zeitzone_und_Reihenfolge_sind_derselbe_Inhalt()
    {
        var utc = Deutsch.ReplaceLineEndings("\n")
            .Replace("1\tMüller\\tGmbH\t2026-07-01 12:00:00.5+02\t\\N\n2\tMeier\t0001-01-01 00:53:28+00:53:28\t\\N\n",
                "2\tMeier\t0001-01-01 00:00:00+00\t\\N\n1\tMüller\\tGmbH\t2026-07-01 10:00:00.5+00\t\\N\n", StringComparison.Ordinal);
        Assert.NotEqual(Deutsch.ReplaceLineEndings("\n"), utc);

        Assert.Empty(Lesen(Deutsch).Abweichungen(Lesen(utc)));
    }

    /// <summary>So kommt die Ausgabe unter Windows an.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void Zeilenenden_von_Windows_sind_kein_Inhalt(int stueck)
    {
        var leser = new Inhaltsleser();
        var alles = Encoding.UTF8.GetBytes(Deutsch.ReplaceLineEndings("\r\n"));
        foreach (var teil in alles.Chunk(stueck))
        {
            leser.Lesen(teil);
        }

        Assert.Empty(Lesen(Deutsch).Abweichungen(leser.Fertig()));
    }

    [Theory]
    [InlineData("Meier", "Maier", "auftrag.Auftrag: Inhalt weicht ab (2 Zeilen)")]
    [InlineData("12:00:00.5+02", "12:00:00.5+01", "auftrag.Auftrag: Inhalt weicht ab (2 Zeilen)")]
    [InlineData("nummer_seq', 17", "nummer_seq', 18", "Zähler auftrag.nummer_seq: 18, true statt 17, true")]
    [InlineData("COPY auftrag.leer", "COPY auftrag.andere", "auftrag.andere: ist zu viel")]
    [InlineData("COPY auftrag.leer (id) FROM stdin;\n\\.\n", "", "auftrag.leer: fehlt")]
    [InlineData("SELECT pg_catalog.setval('auftrag.nummer_seq', 17, true);", "", "Zähler auftrag.nummer_seq: fehlt statt 17, true")]
    public void Jede_Aenderung_faellt_auf(string alt, string neu, string erwartet) =>
        Assert.Equal(erwartet, Lesen(Deutsch).Abweichungen(Lesen(Deutsch.ReplaceLineEndings("\n").Replace(alt, neu, StringComparison.Ordinal)))[0]);

    [Fact]
    public void Verschobene_Spaltengrenze_faellt_auf()
    {
        const string kopf = "COPY a.b (x, y) FROM stdin;\n";
        Assert.Single(Lesen(kopf + "ab\tc\n\\.\n").Abweichungen(Lesen(kopf + "a\tbc\n\\.\n")));
    }

    [Fact]
    public void Lange_Felder_zaehlen_bis_zum_letzten_Zeichen()
    {
        var gross = "COPY dms.dateiblock (id, inhalt) FROM stdin;\n1\t\\\\x" + new string('a', 300_000);

        Assert.Empty(Lesen(gross + "b\n\\.\n", 4096).Abweichungen(Lesen(gross + "b\n\\.\n", 65_536)));
        Assert.Single(Lesen(gross + "b\n\\.\n").Abweichungen(Lesen(gross + "c\n\\.\n")));
    }

    [Fact]
    public void Abgebrochene_Sicherung_gilt_nicht() =>
        Assert.Throws<BetriebsException>(() => Lesen("COPY a.b (x) FROM stdin;\n1\n"));

    [Fact]
    public void An_Windows_gebundene_Schluessel_werden_erkannt() =>
        Assert.Equal(1, Lesen("COPY benutzer.schluessel (id, xml) FROM stdin;\n1\t<key id=\"1\"><encryptedSecret decryptorType=\"Microsoft.AspNetCore.DataProtection.XmlEncryption.DpapiXmlDecryptor, X\"/></key>\n2\t<key id=\"2\"><masterKey/></key>\n\\.\n").WindowsSchluessel);

    [Fact]
    public void Prod_behaelt_vierzehn_Naechte_acht_Wochen_und_die_Sicherung_fuer_zurueck()
    {
        var erste = new DateTime(2026, 1, 5, 1, 10, 0); // Montag
        string Name(string art, DateTime zeit) => $"{art}{zeit:yyyyMMdd-HHmmss}.dump";
        var naechte = Enumerable.Range(0, 100).Select(i => Name("taeglich-", erste.AddDays(i))).ToList();
        var updates = Enumerable.Range(1, 8).Select(i => Name($"vor-update-2026.1.{i}-", erste.AddDays(i))).ToList();

        var weg = Aufbewahrung.Ueberzaehlige([.. naechte, .. updates, "manuell-20200101-000000.dump", "fremd.dump"], "prod", "2026.1.2");

        // Nacht 100 ist ein Dienstag: 14 Nächte berühren drei Wochen, dazu kommen fünf Sonntage davor.
        Assert.Equal(14 + 5, naechte.Except(weg).Count());
        Assert.Equal(updates.Where((_, i) => i is 1 or >= 3), updates.Except(weg));
        Assert.DoesNotContain("manuell-20200101-000000.dump", weg);
        Assert.DoesNotContain("fremd.dump", weg);
    }
}
