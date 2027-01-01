using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;
using TwErp.Kalkulation.Domain.Anfragen;
using Leseergebnis = TwErp.Dms.Auslesen.Leseergebnis;

namespace TwErp.Dms.Tests;

/// <summary>Mails durch den echten, eingesperrten Leseprozess: Kodierungen, HTML, Anhänge, Outlook-Dateien und alles, was kaputt oder bösartig ankommt.</summary>
[Collection(nameof(LeseprozessTests))]
public sealed class MailTests : IDisposable
{
    private const string Kopf = "From: =?utf-8?Q?J=C3=BCrgen_Muster?= <j.muster@example.org>\r\nSubject: =?iso-8859-1?B?R2Vo5HVzZQ==?= =?utf-8?Q?_Nr._7?=\r\nDate: Mon, 11 Jan 2027 23:30:00 -0500\r\nMIME-Version: 1.0\r\n";

    private readonly Leseprozess _prozess = new(new(60, 512, 5, 2), NullLogger<Leseprozess>.Instance);

    public void Dispose() => _prozess.Dispose();

    private Task<Leseergebnis> LesenAsync(string mail, string typ = "eml") => LesenAsync(Encoding.Latin1.GetBytes(mail), typ);

    private Task<Leseergebnis> LesenAsync(byte[] mail, string typ = "eml") => _prozess.LesenAsync(mail, typ, Erkennungsart.Auto);

    private async Task<Schriftstueck> SchriftAsync(string mail)
    {
        var lesung = await LesenAsync(mail);
        Assert.Equal((Leseabbruch.Keiner, Rohbefund.Gelesen), (lesung.Abbruch, lesung.Dokument?.Befund));
        return Mailregeln.Auswerten(lesung.Dokument!.Mail!, 1_000_000);
    }

    private static string Text(Schriftstueck s) => string.Join('\n', s.Zeilen.Select(z => z.Text));

    [LeseprozessFact]
    public async Task Kopfzeilen_und_Zeichensaetze()
    {
        var s = await SchriftAsync(Kopf + "Content-Type: text/plain; charset=windows-1252\r\nContent-Transfer-Encoding: quoted-printable\r\n\r\nGr=F6=DFe 12 =80, lange =\r\nZeile\r\n");
        Assert.Equal(("Gehäuse Nr. 7", "Jürgen Muster", "j.muster@example.org"), (s.Kopf!.Betreff, s.Kopf.AbsenderName, s.Kopf.AbsenderAdresse));
        Assert.Equal("Größe 12 €, lange Zeile", s.Zeilen[0].Text);
        // Ein unbekannter Zeichensatz macht aus der Mail keinen Fehler.
        Assert.Contains("Buchse", Text(await SchriftAsync(Kopf + "Content-Type: text/plain; charset=erfunden-99\r\n\r\nBuchse 10 Stk\r\n")), StringComparison.Ordinal);
    }

    [LeseprozessFact]
    public async Task Html_wird_zu_Zeilen_und_Zellen_ohne_Skript_und_Verstecktes()
    {
        var s = await SchriftAsync(Kopf + "Content-Type: text/html; charset=us-ascii\r\n\r\n<style>.x{}</style><script>alert('Skripttext')</script><p>Guten Tag</p><img src=\"http://example.org/zaehler.gif\" onerror=\"alert(1)\">"
            + "<div style='display:none'>Versteckt</div><table><tr><th>Nr<th>Menge<tr><td>A&amp;B-1<td>10<tr><td colspan=2>Zwischentitel</table><blockquote>alt</blockquote>&#0;&#x110000;&unbekannt;");
        var text = Text(s);
        Assert.DoesNotContain("Skripttext", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Versteckt", text, StringComparison.Ordinal);
        Assert.DoesNotContain("zaehler", text, StringComparison.Ordinal);
        Assert.Equal(["A&B-1", "10"], s.Zeilen.Single(z => z.Zellen is [not "Nr", "10"]).Zellen!);
        Assert.True(s.Zeilen.Single(z => z.Text.Trim() == "alt").Zitat);
        Assert.DoesNotContain(text, z => char.IsControl(z) && z is not ('\n' or '\t'));
    }

    [LeseprozessFact]
    public async Task Anhaenge_mit_gesaeubertem_Namen_und_unveraendertem_Inhalt()
    {
        var inhalt = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();
        var mail = Kopf + "Content-Type: multipart/mixed; boundary=\"g r=1\"\r\n\r\n--g r=1\r\nContent-Type: text/plain\r\n\r\nText\r\n"
            + "--g r=1\r\nContent-Type: application/pdf\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename=\"..\\..\\C:\\boese\\Plan.pdf\"\r\n\r\n" + Convert.ToBase64String(inhalt, Base64FormattingOptions.InsertLineBreaks) + "\r\n"
            + "--g r=1\r\nContent-Type: application/octet-stream\r\nContent-Disposition: attachment; filename*0*=utf-8''Geh%C3%A4; filename*1*=use%3Ax.step\r\n\r\nx\r\n"
            + "--g r=1\r\nContent-Type: image/png\r\nContent-ID: <logo>\r\nContent-Disposition: inline; filename=logo.png\r\n\r\nx\r\n--g r=1--\r\n";
        var s = await SchriftAsync(mail);
        Assert.Equal(3, s.Anhaenge.Count);
        Assert.All(s.Anhaenge, a => Assert.DoesNotContain(a.Dateiname, z => z is '/' or '\\' or ':' || char.IsControl(z)));
        Assert.All(s.Anhaenge, a => Assert.False(a.Dateiname.StartsWith('.')));
        Assert.EndsWith("Plan.pdf", s.Anhaenge[0].Dateiname, StringComparison.Ordinal);
        Assert.Equal("Gehäuse_x.step", s.Anhaenge[1].Dateiname);
        Assert.Equal([false, false, true], s.Anhaenge.Select(a => a.Eingebettet));

        var datei = Encoding.Latin1.GetBytes(mail);
        Assert.Equal(inhalt, await _prozess.AnhangAsync(datei, "eml", s.Anhaenge[0].Nummer, 1_000_000));
        // Zu groß oder nicht vorhanden: nichts, kein Teil davon.
        Assert.Null(await _prozess.AnhangAsync(datei, "eml", s.Anhaenge[0].Nummer, 4999));
        Assert.Null(await _prozess.AnhangAsync(datei, "eml", 9, 1_000_000));
    }

    public static TheoryData<string, string> Boesartig => new()
    {
        { "tief", string.Concat(Enumerable.Range(0, 400).Select(i => $"Content-Type: multipart/mixed; boundary=b{i}\r\n\r\n--b{i}\r\n")) + "\r\nText" },
        { "viele Teile", "Content-Type: multipart/mixed; boundary=b\r\n\r\n" + string.Concat(Enumerable.Repeat("--b\r\nContent-Disposition: attachment; filename=a.pdf\r\n\r\nx\r\n", 20_000)) },
        { "eigene Grenze innen", "Content-Type: multipart/mixed; boundary=b\r\n\r\n--b\r\nContent-Type: multipart/mixed; boundary=b\r\n\r\n--b\r\n\r\nx\r\n--b--\r\n--b--\r\n" },
        { "leere Grenze", "Content-Type: multipart/mixed; boundary=\"\"\r\n\r\n--\r\n\r\nx\r\n--\r\n" },
        { "lange Kopfzeile", "X-Lang: " + new string('a', 3_000_000) + "\r\n\r\nText" },
        { "viele Kopfzeilen", string.Concat(Enumerable.Repeat("X: =?utf-8?B?/////?=\r\n", 100_000)) + "\r\nText" },
        { "kaputtes Base64", "Content-Type: text/plain\r\nContent-Transfer-Encoding: base64\r\n\r\n@@@=!!=A\r\n" },
        { "offene Klammern", "Content-Type: text/html\r\n\r\n" + new string('<', 1_000_000) },
        { "offene Anführung", "Content-Type: text/html\r\n\r\n" + string.Concat(Enumerable.Repeat("<a b=\"", 200_000)) },
        { "tiefe Tabellen", "Content-Type: text/html\r\n\r\n" + string.Concat(Enumerable.Repeat("<table><tr><td>", 60_000)) + "x" },
        { "riesiger colspan", "Content-Type: text/html\r\n\r\n<table>" + string.Concat(Enumerable.Repeat("<tr><td colspan=999999999 rowspan=999999999>a<td>b", 3000)) },
        { "leere breite Zellen", "Content-Type: text/html\r\n\r\n<table>" + string.Concat(Enumerable.Repeat("<tr><td colspan=40>", 400_000)) },
        { "leere Tabellen", "Content-Type: text/html\r\n\r\n" + string.Concat(Enumerable.Repeat("<table><td colspan=40>", 300_000)) },
        { "Gleichheitszeichen", "Content-Type: text/plain\r\nContent-Transfer-Encoding: quoted-printable\r\n\r\n" + string.Concat(Enumerable.Repeat("= ", 2_000_000)) },
        { "Fast-Grenzen", "Content-Type: multipart/mixed; boundary=b\r\n\r\n" + string.Concat(Enumerable.Repeat("--bx", 1_500_000)) },
        { "Entitäten", "Content-Type: text/html\r\n\r\n" + string.Concat(Enumerable.Repeat("&#99999999999999999999;&", 100_000)) },
        { "ohne Zeilenumbruch", "Content-Type: text/plain\r\n\r\n" + new string('9', 5_000_000) },
    };

    /// <summary>Jede davon endet mit einem Befund, nichts wächst über die Grenzen, und die Auswertung im Host wirft nicht.</summary>
    [LeseprozessTheory]
    [MemberData(nameof(Boesartig))]
    public async Task Boesartige_Mail_bleibt_in_den_Grenzen(string name, string rumpf)
    {
        var lesung = await LesenAsync(Kopf + rumpf);
        Assert.True(lesung.Abbruch == Leseabbruch.Keiner, $"{name}: {lesung.Abbruch}");
        if (lesung.Dokument!.Mail is not { } mail)
        {
            return;
        }
        Assert.True(mail.Zeilen.Count <= Rohgrenzen.MaxZeilen && mail.Anhaenge.Count <= Rohgrenzen.MaxAnhaenge, name);
        Assert.All(mail.Zeilen, z => Assert.True(z.T.Length <= Rohgrenzen.MaxZeilenlaenge && (z.Z?.Count ?? 0) <= Rohgrenzen.MaxZellen));
        var s = Mailregeln.Auswerten(mail, 1_000_000);
        Anfragetext.Lesen(s.Zeilen, s.Kopf, new(2027, 1, 12));
    }

    [LeseprozessTheory]
    [InlineData("eml", "", false)]
    [InlineData("eml", "nur ein Satz ohne Kopfzeile", false)]
    [InlineData("msg", "kein Behälter", false)]
    [InlineData("eml", "Content-Type: multipart/encrypted; protocol=\"application/pgp-encrypted\"; boundary=b\r\n\r\n--b\r\n\r\nx\r\n--b--", true)]
    public async Task Unlesbare_Mail_sagt_warum(string typ, string inhalt, bool verschluesselt)
    {
        Assert.Equal(verschluesselt ? Rohbefund.Geschuetzt : Rohbefund.Beschaedigt, (await LesenAsync(verschluesselt ? Kopf + inhalt : inhalt, typ)).Dokument?.Befund);
    }

    /// <summary>Eine Outlook-Datei ohne Kopfzeilen nennt nur den Zeitpunkt in UTC; es zählt der Tag nach deutscher Uhr.</summary>
    [LeseprozessTheory]
    [InlineData("2026-12-31T22:30:00Z", 2026, 12, 31)]
    [InlineData("2026-12-31T23:30:00Z", 2027, 1, 1)]
    [InlineData("2027-06-30T22:30:00Z", 2027, 7, 1)]
    public async Task Outlook_Datei_nennt_den_Tag_nach_deutscher_Uhr(string abgesendet, int jahr, int monat, int tag)
    {
        var mail = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Anfragen", "27-outlook.msg"));
        // Feste Eigenschaft „abgesendet am“: Kennung und Art, Merkmale, dann 8 Bytes Zeit.
        var stelle = mail.AsSpan().IndexOf<byte>([0x40, 0x00, 0x39, 0x00]);
        BinaryPrimitives.WriteInt64LittleEndian(mail.AsSpan(stelle + 8), DateTimeOffset.Parse(abgesendet, CultureInfo.InvariantCulture).ToFileTime());
        Assert.Equal(new DateOnly(jahr, monat, tag), Mailregeln.Auswerten((await LesenAsync(mail, "msg")).Dokument!.Mail!, 1_000_000).Kopf!.Datum);
    }

    /// <summary>Outlook-Datei, abgeschnitten oder mit zufällig verdrehten Bytes: ein Befund, nie ein Absturz und nie eine Endlosschleife in den Sektorketten.</summary>
    [LeseprozessFact]
    public async Task Verdrehte_Outlook_Datei_bleibt_in_den_Grenzen()
    {
        var gut = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Anfragen", "27-outlook.msg"));
        Assert.Equal(Rohbefund.Gelesen, (await LesenAsync(gut, "msg")).Dokument?.Befund);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString((await _prozess.AnhangAsync(gut, "msg", 1, 1_000_000))!), StringComparison.Ordinal);
        var zufall = new Random(4711);
        for (var i = 0; i < 25; i++)
        {
            var kaputt = i < 5 ? gut[..(gut.Length * (i + 1) / 6)] : [.. gut];
            for (var n = 0; i >= 5 && n < 40; n++)
            {
                // Vor allem Kopf, Sektortabelle und Verzeichnis.
                kaputt[zufall.Next(n % 2 == 0 ? 2048 : kaputt.Length)] = (byte)zufall.Next(256);
            }
            Assert.Equal((i, Leseabbruch.Keiner), (i, (await LesenAsync(kaputt, "msg")).Abbruch));
        }
    }
}
