using System.Globalization;
using System.IO.Compression;
using System.Text;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Dms.Tests;

/// <summary>
/// Kleiner PDF-Schreiber für erfundene Zeichnungen: Text und Linien in mm ab der linken oberen Ecke. Derselbe Inhalt lässt sich auch ohne
/// Leseprozess als <see cref="Rohseite"/> liefern.
/// </summary>
internal sealed class Testblatt(double breite = 297, double hoehe = 210)
{
    private const double Punkt = 72 / 25.4;

    private readonly StringBuilder _inhalt = new();
    private readonly List<Rohwort> _woerter = [];
    private readonly List<Rohlinie> _linien = [];

    /// <summary>/Rotate der Seite.</summary>
    public int Drehung { get; init; }

    /// <summary>Text unsichtbar schreiben wie ein Scanner, der sein Bild durchsuchbar macht.</summary>
    public bool Unsichtbar { get; init; }

    private static string Z(double wert) => wert.ToString("F2", CultureInfo.InvariantCulture);

    /// <param name="y">Grundlinie.</param>
    /// <param name="grad">Dreht den Text gegen den Uhrzeigersinn um seinen Anfang.</param>
    public Testblatt Text(double x, double y, string text, double groesse = 3.5, int grad = 0)
    {
        var (sin, cos) = Math.SinCos(grad * Math.PI / 180);
        var t = text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
        _inhalt.Append(CultureInfo.InvariantCulture, $"BT /F {Z(groesse * Punkt)} Tf {(Unsichtbar ? "3 Tr " : "")}{Z(cos)} {Z(sin)} {Z(-sin)} {Z(cos)} {Z(x * Punkt)} {Z((hoehe - y) * Punkt)} Tm ({t}) Tj ET\n");
        if (grad == 0)
        {
            var links = x;
            foreach (var wort in text.Split(' '))
            {
                var b = wort.Length * groesse * 0.55;
                _woerter.Add(new(wort, links, y - (0.9 * groesse), b, 1.15 * groesse));
                links += b + (0.28 * groesse);
            }
        }
        return this;
    }

    public Testblatt Linie(double x1, double y1, double x2, double y2)
    {
        _inhalt.Append(CultureInfo.InvariantCulture, $"0.85 w {Z(x1 * Punkt)} {Z((hoehe - y1) * Punkt)} m {Z(x2 * Punkt)} {Z((hoehe - y2) * Punkt)} l S\n");
        _linien.Add(new(x1, y1, x2, y2));
        return this;
    }

    public Testblatt Kasten(double x, double y, double b, double h) => Linie(x, y, x + b, y).Linie(x, y + h, x + b, y + h).Linie(x, y, x, y + h).Linie(x + b, y, x + b, y + h);

    /// <summary>Feld eines Schriftfelds: kleine Beschriftung oben, Wert darunter.</summary>
    public Testblatt Feld(double x, double y, double b, string beschriftung, string wert, double h = 11)
    {
        Kasten(x, y, b, h).Text(x + 1.5, y + 3.2, beschriftung, 2.3);
        return wert.Length == 0 ? this : Text(x + 2, y + h - 2, wert, 4);
    }

    /// <summary>Vollständiges Schriftfeld unten rechts.</summary>
    public static Testblatt Zeichnung(string nummer = "MA-4711-01", string index = "B", string werkstoff = "C45 (1.0503)", string gewicht = "0,150 kg", string oberflaeche = "brüniert", Testblatt? auf = null) =>
        (auf ?? new Testblatt())
            .Text(60, 60, "Ø25 H7").Text(80, 90, "140")
            .Feld(107, 158, 90, "Werkstoff", werkstoff).Feld(197, 158, 90, "Oberfläche", oberflaeche)
            .Feld(107, 169, 60, "Gewicht", gewicht).Feld(167, 169, 40, "Maßstab", "1:2").Feld(207, 169, 80, "Allgemeintoleranz", "ISO 2768-mK")
            .Feld(107, 180, 180, "Benennung", "Führungsbuchse")
            .Feld(107, 191, 60, "Firma", "Muster Antriebe").Feld(167, 191, 90, "Zeichnungs-Nr.", nummer).Feld(257, 191, 30, "Index", index);

    public Rohseite Roh(Textquelle quelle = Textquelle.Text, int sicherheit = 95, int nummer = 1) =>
        new(nummer, breite, hoehe, 0, 0, quelle, [.. _woerter.Select(w => w with { S = quelle == Textquelle.Text ? 100 : sicherheit })], _linien);

    public Rohdokument Dokument(Textquelle quelle = Textquelle.Text, int sicherheit = 95) => new(Rohbefund.Gelesen, 1, [Roh(quelle, sicherheit)]);

    public byte[] Pdf() => Pdf(Encoding.Latin1.GetBytes(_inhalt.ToString()), breite * Punkt, hoehe * Punkt, $"/Rotate {Drehung}");

    /// <summary>PDF mit beliebigem, gepacktem Seiteninhalt.</summary>
    /// <param name="objekte">Weitere Objekte ab Nummer 6.</param>
    public static byte[] Pdf(byte[] inhalt, double breitePunkt = 842, double hoehePunkt = 595, string seite = "", string ressourcen = "", params byte[][] objekte)
    {
        using var aus = new MemoryStream();
        var stellen = new List<long>();
        void Schreiben(string t) => aus.Write(Encoding.Latin1.GetBytes(t));
        void Objekt(Action innen)
        {
            stellen.Add(aus.Position);
            Schreiben($"{stellen.Count} 0 obj\n");
            innen();
            Schreiben("\nendobj\n");
        }
        Schreiben("%PDF-1.7\n");
        Objekt(() => Schreiben("<< /Type /Catalog /Pages 2 0 R >>"));
        Objekt(() => Schreiben("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"));
        Objekt(() => Schreiben($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Z(breitePunkt)} {Z(hoehePunkt)}] {seite} /Contents 4 0 R /Resources << /Font << /F 5 0 R >> {ressourcen} >> >>"));
        Objekt(() => aus.Write(Strom("", inhalt)));
        Objekt(() => Schreiben("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
        foreach (var o in objekte)
        {
            Objekt(() => aus.Write(o));
        }
        var verzeichnis = aus.Position;
        Schreiben($"xref\n0 {stellen.Count + 1}\n0000000000 65535 f \n");
        stellen.ForEach(s => Schreiben(s.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n"));
        Schreiben($"trailer\n<< /Size {stellen.Count + 1} /Root 1 0 R >>\nstartxref\n{verzeichnis}\n%%EOF\n");
        return aus.ToArray();
    }

    /// <summary>Stromobjekt, mit Flate gepackt.</summary>
    public static byte[] Strom(string angaben, byte[] daten) => Strom(angaben, ziel => ziel.Write(daten));

    public static byte[] Strom(string angaben, Action<Stream> schreiben)
    {
        using var gepackt = new MemoryStream();
        using (var z = new ZLibStream(gepackt, CompressionLevel.Optimal, leaveOpen: true))
        {
            schreiben(z);
        }
        return [.. Encoding.ASCII.GetBytes($"<< {angaben} /Filter /FlateDecode /Length {gepackt.Length} >>\nstream\n"), .. gepackt.ToArray(), .. "\nendstream"u8];
    }
}
