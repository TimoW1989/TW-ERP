using System.Security.Cryptography;
using System.Text;
using TwErp.Druck.Contracts;
using TwErp.Druck.Domain;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics.Operations.SpecialGraphicsState;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace TwErp.Druck.Pdf;

/// <summary>Schreibt angeordnete Seiten als PDF. Gleiche Seiten ergeben Byte für Byte dieselbe Datei: kein Zeitstempel, Dateikennung aus dem Inhalt.</summary>
internal static class Belegschreiber
{
    /// <summary>Eine eingebettete Teilschrift fasst 255 Zeichen; danach beginnt eine weitere.</summary>
    private const int ZeichenJeTeilschrift = 250;

    private const double Mitte = 0.7071067811865476;

    public static byte[] Schreiben(IReadOnlyList<IReadOnlyList<Element>> seiten, string titel, Logo? logo, bool demo, Belegsprache sprache = Belegsprache.De, Blatt? blatt = null)
    {
        var (breite, hoehe) = blatt ?? new(Belegaufbau.Seitenbreite, Belegaufbau.Seitenhoehe);
        using var ziel = new MemoryStream();
        using var pdf = new PdfDocumentBuilder(ziel, false, PdfWriterType.Default, 1.7, new Sprachschreiber(sprache == Belegsprache.De ? "de-DE" : "en-GB"));
        pdf.DocumentInformation.Title = titel;
        pdf.DocumentInformation.Producer = "TW-ERP";
        if (demo)
        {
            pdf.DocumentInformation.Title = $"{Demobeleg.Wort} – {titel}";
            pdf.DocumentInformation.Subject = $"{Demobeleg.Wort} – kein gültiger Beleg";
            pdf.DocumentInformation.Keywords = Demobeleg.Wort;
        }
        var schriften = new Teilschriften(pdf);
        PdfPageBuilder.AddedImage? bild = null;
        foreach (var elemente in seiten)
        {
            var seite = pdf.AddPage(breite, hoehe);
            foreach (var e in elemente)
            {
                switch (e)
                {
                    case Textelement t:
                        Farbe(seite, t.Grau ? (byte)90 : (byte)0);
                        schriften.Schreiben(seite, t.Text, t.Groesse, t.X, hoehe - t.Y, t.Fett);
                        break;
                    case Linie l:
                        seite.DrawLine(new(R(l.X1), R(hoehe - l.Y1)), new(R(l.X2), R(hoehe - l.Y2)), l.Staerke);
                        break;
                    case Flaeche f:
                        Farbe(seite, 0);
                        seite.DrawRectangle(new(R(f.X), R(hoehe - f.Y - f.Hoehe)), R(f.Breite), R(f.Hoehe), 0, fill: true);
                        break;
                    case Verweis v:
                        seite.AddLink(v.Ziel, new PdfRectangle(R(v.X), R(hoehe - v.Y - v.Hoehe), R(v.X + v.Breite), R(hoehe - v.Y)));
                        break;
                    case Logobild b when logo is not null:
                        var platz = new PdfRectangle(R(b.X), R(hoehe - b.Y - b.Hoehe), R(b.X + b.Breite), R(hoehe - b.Y));
                        if (bild is { } schonDa)
                        {
                            seite.AddImage(schonDa, platz);
                        }
                        else
                        {
                            bild = logo.Png ? seite.AddPng(logo.Inhalt, platz) : seite.AddJpeg(logo.Inhalt, platz);
                        }
                        break;
                    case Aufdruck a:
                        var groesse = 560 / Schrift.Fett.Breite(a.Text, 1);
                        seite.CurrentStream.Operations.Add(Push.Value);
                        // Um 45 Grad gedreht, Mittelpunkt in der Seitenmitte.
                        seite.CurrentStream.Operations.Add(new ModifyCurrentTransformationMatrix([Mitte, Mitte, -Mitte, Mitte, breite / 2, hoehe / 2]));
                        Farbe(seite, 232);
                        schriften.Schreiben(seite, a.Text, groesse, -280, -groesse * 0.35, fett: true);
                        seite.CurrentStream.Operations.Add(Pop.Value);
                        break;
                }
            }
        }
        return KennungAusInhalt(pdf.Build());
    }

    /// <summary>
    /// Trägt die Sprache in den Katalog ein, damit Vorleseprogramme richtig sprechen, und zeigt den Titel statt des Dateinamens. Die Bibliothek kennt beides nicht
    /// als Eigenschaft; Strukturmarken (getaggtes PDF) kann sie nicht schreiben.
    /// </summary>
    private sealed class Sprachschreiber(string sprache) : ITokenWriter
    {
        private readonly TokenWriter _innen = new();

        public bool WritingPageContents { get => _innen.WritingPageContents; set => _innen.WritingPageContents = value; }

        public void WriteToken(IToken token, Stream outputStream) => _innen.WriteToken(Ergaenzt(token), outputStream);

        public void WriteObject(long objectNumber, int generation, byte[] data, Stream outputStream) => _innen.WriteObject(objectNumber, generation, data, outputStream);

        public void WriteCrossReferenceTable(IReadOnlyDictionary<IndirectReference, long> objectOffsets, IndirectReference catalogToken, Stream outputStream, IndirectReference? documentInformationReference, long? startPosition = null) =>
            _innen.WriteCrossReferenceTable(objectOffsets, catalogToken, outputStream, documentInformationReference, startPosition);

        private IToken Ergaenzt(IToken token) => token is ObjectToken o ? new ObjectToken(o.Position, o.Number, Ergaenzt(o.Data))
            : token is DictionaryToken d && d.Data.TryGetValue("Type", out var art) && art is NameToken { Data: "Catalog" }
            ? new DictionaryToken(new Dictionary<NameToken, IToken>(d.Data.ToDictionary(e => NameToken.Create(e.Key), e => e.Value))
            {
                [NameToken.Create("Lang")] = new StringToken(sprache),
                [NameToken.Create("ViewerPreferences")] = new DictionaryToken(new Dictionary<NameToken, IToken> { [NameToken.Create("DisplayDocTitle")] = BooleanToken.True }),
            })
            : token;
    }

    private static void Farbe(PdfPageBuilder seite, byte grau) => seite.SetTextAndFillColor(grau, grau, grau);

    /// <summary>Drei Nachkommastellen genügen und halten die Datei klein.</summary>
    private static double R(double wert) => Math.Round(wert, 3);

    /// <summary>
    /// Die Bibliothek trägt zwei Zufallskennungen in den Schluss der Datei ein (<c>/ID [ &lt;32 Hexzeichen&gt; … ]</c>). Hier wird daraus die
    /// Prüfsumme des übrigen Inhalts; die Länge bleibt gleich, also auch jede Position in der Datei.
    /// </summary>
    private static byte[] KennungAusInhalt(byte[] datei)
    {
        var schluss = datei.AsSpan().LastIndexOf("trailer"u8);
        var kennung = schluss < 0 ? -1 : datei.AsSpan(schluss).IndexOf("/ID"u8);
        if (kennung < 0)
        {
            throw new InvalidOperationException("Das PDF hat keinen erwarteten Schluss.");
        }
        var ab = schluss + kennung;
        List<int> stellen = [];
        for (var i = ab; i < datei.Length && datei[i] != (byte)']'; i++)
        {
            if (datei[i] == (byte)'<')
            {
                stellen.Add(i + 1);
            }
        }
        if (stellen.Count != 2 || stellen.Exists(s => datei[s + 32] != (byte)'>'))
        {
            throw new InvalidOperationException("Das PDF hat keine erwartete Dateikennung.");
        }
        foreach (var s in stellen)
        {
            datei.AsSpan(s, 32).Fill((byte)'0');
        }
        var neu = Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(datei))[..32]);
        foreach (var s in stellen)
        {
            neu.CopyTo(datei, s);
        }
        return datei;
    }

    /// <summary>Verteilt Text auf die Zeichenbereiche der Schrift; eingebettet wird nur, was vorkommt.</summary>
    private sealed class Teilschriften(PdfDocumentBuilder pdf)
    {
        private readonly Dictionary<Schriftdatei, List<(PdfDocumentBuilder.AddedFont Schrift, HashSet<char> Zeichen)>> _teile = [];

        public void Schreiben(PdfPageBuilder seite, string text, double groesse, double x, double y, bool fett)
        {
            var schrift = fett ? Schrift.Fett : Schrift.Normal;
            for (var i = 0; i < text.Length;)
            {
                var bereich = schrift.Fuer(text[i]) ?? throw new InvalidOperationException($"Zeichen U+{(int)text[i]:X4} ohne Säuberung im Satz.");
                var teil = Teil(bereich, text[i]);
                var ende = i;
                while (ende < text.Length && schrift.Fuer(text[ende]) == bereich && Teil(bereich, text[ende]) == teil)
                {
                    ende++;
                }
                var stueck = text[i..ende];
                seite.AddText(stueck, R(groesse), new(R(x), R(y)), teil);
                x += schrift.Breite(stueck, groesse);
                i = ende;
            }
        }

        private PdfDocumentBuilder.AddedFont Teil(Schriftdatei bereich, char zeichen)
        {
            if (!_teile.TryGetValue(bereich, out var teile))
            {
                _teile[bereich] = teile = [];
            }
            foreach (var t in teile)
            {
                if (t.Zeichen.Contains(zeichen))
                {
                    return t.Schrift;
                }
            }
            if (teile.Count == 0 || teile[^1].Zeichen.Count >= ZeichenJeTeilschrift)
            {
                teile.Add((pdf.AddTrueTypeFont(bereich.Ttf), []));
            }
            teile[^1].Zeichen.Add(zeichen);
            return teile[^1].Schrift;
        }
    }
}
