using System.Runtime.InteropServices;
using System.Text;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>Wörter mit Lage und Linien je Seite eines PDF; Seiten ohne Text gehen durch die Texterkennung.</summary>
internal static class PdfLeser
{
    private const double MmJePunkt = 25.4 / 72;

    /// <summary>So viele sichtbare Zeichen braucht eine Seite, damit sie als Seite mit Text gilt (Rest ist ein Stempel auf einem Scan).</summary>
    private const int MindestZeichen = 25;

    /// <summary>Auflösung für die Linien (Punkte je mm, 150 dpi) und für die Texterkennung (300 dpi).</summary>
    private const double FeinLinien = 150 / 25.4, FeinErkennung = 300 / 25.4;

    /// <summary>Auflösung zum Ansehen (200 dpi): auch die kleine Schrift im Schriftfeld bleibt vergrößert lesbar.</summary>
    private const double FeinAnzeige = 200 / 25.4;

    /// <summary>Größer wird kein Bild gerechnet; A3 mit 300 dpi hat 17,4 Millionen Punkte.</summary>
    private const double MaxBildpunkte = 18e6; // unter Leserahmen.MaxBildpunkte

    private const uint FehlerKennwort = 4, FehlerSchutz = 5;

    public static Rohdokument Lesen(byte[] datei, Leseauftrag auftrag, Erkenner erkenner)
    {
        var halt = GCHandle.Alloc(datei, GCHandleType.Pinned);
        try
        {
            var dokument = Pdfium.FPDF_LoadMemDocument64(halt.AddrOfPinnedObject(), (nuint)datei.Length, 0);
            if (dokument == 0)
            {
                return new(Pdfium.FPDF_GetLastError() is FehlerKennwort or FehlerSchutz ? Rohbefund.Geschuetzt : Rohbefund.Beschaedigt, 0, []);
            }
            var seitenzahl = Pdfium.FPDF_GetPageCount(dokument);
            var seiten = new List<Rohseite>();
            for (var i = 0; i < Math.Min(seitenzahl, auftrag.MaxSeiten); i++)
            {
                var seite = Pdfium.FPDF_LoadPage(dokument, i);
                if (seite != 0)
                {
                    seiten.Add(Seite(seite, i + 1, auftrag, erkenner));
                    Pdfium.FPDF_ClosePage(seite);
                }
            }
            return new(seiten.Count == 0 ? Rohbefund.Beschaedigt : Rohbefund.Gelesen, Math.Max(0, seitenzahl), seiten);
        }
        finally
        {
            halt.Free();
        }
    }

    private static Rohseite Seite(nint seite, int nummer, Leseauftrag auftrag, Erkenner erkenner)
    {
        var (breite, hoehe) = (Pdfium.FPDF_GetPageWidthF(seite) * MmJePunkt, Pdfium.FPDF_GetPageHeightF(seite) * MmJePunkt);
        if (!(breite is > 10 and < Rohgrenzen.MaxBlattMm && hoehe is > 10 and < Rohgrenzen.MaxBlattMm))
        {
            return new(nummer, 1, 1, 0, 0, Textquelle.Keine, [], []);
        }
        var (woerter, drehung, unsichtbar) = Text(seite, breite, hoehe);
        var zeichen = woerter.Sum(w => w.T.Length);
        if (!auftrag.ErkennungImmer && zeichen >= MindestZeichen)
        {
            var bild = Bild(seite, breite, hoehe, FeinLinien).Gedreht(drehung);
            // Ein Strich in einem Buchstaben ist keine Linie, auch wenn er lang genug ist.
            var linien = bild.Linien(200, 6, 4.5).Where(l => l.Y1 == l.Y2 || l.Y2 - l.Y1 > 15 || !woerter.Any(w => l.X1 > w.X - 0.2 && l.X1 < w.X + w.B + 0.2 && l.Y1 < w.Y + (0.6 * w.H) && l.Y2 > w.Y + (0.4 * w.H))).ToList();
            var (b, h) = drehung is 90 or 270 ? (hoehe, breite) : (breite, hoehe);
            return new(nummer, b, h, drehung, 0, unsichtbar ? Textquelle.Texterkennung : Textquelle.Text, woerter, linien);
        }
        return auftrag.Erkennung ? Erkannt(seite, nummer, breite, hoehe, erkenner) : new(nummer, breite, hoehe, 0, 0, Textquelle.Keine, [], []);
    }

    /// <summary>Bilder, die dieser Lauf schon zur Texterkennung gegeben hat.</summary>
    private static int s_bilder;

    private static Rohseite Erkannt(nint seite, int nummer, double breite, double hoehe, Erkenner erkenner)
    {
        var fein = Math.Min(FeinErkennung, Math.Sqrt(MaxBildpunkte / (breite * hoehe)));
        var roh = Bild(seite, breite, hoehe, fein).Ausgeglichen();
        (List<Rohwort> Woerter, List<Rohlinie> Linien, int Drehung, double Schiefe, double Guete, int Bild)? beste = null;
        foreach (var drehung in (int[])[0, 90, 270, 180])
        {
            var gedreht = roh.Gedreht(drehung);
            var schiefe = gedreht.Schiefe(140);
            var bild = gedreht.Geradegerueckt(schiefe);
            var linien = bild.Linien(170, 6, 6);
            var woerter = Texterkennung.Lesen(erkenner, bild.OhneLinien(linien));
            // Güte: sicher gelesene Wörter aus Buchstaben; ein verdrehtes Blatt liefert fast keine.
            var guete = woerter.Where(w => w.S >= 70 && w.T.Count(char.IsLetter) >= 4).Sum(w => w.S / 100.0);
            if (beste is null || guete > beste.Value.Guete)
            {
                beste = (woerter, linien, drehung, schiefe, guete, s_bilder);
            }
            s_bilder++;
            if (guete >= 5)
            {
                break;
            }
        }
        var (w, l, d, s, _, bildnummer) = beste!.Value;
        var (b, h) = d is 90 or 270 ? (hoehe, breite) : (breite, hoehe);
        return new(nummer, b, h, d, s, w.Count == 0 ? Textquelle.Keine : Textquelle.Texterkennung, w, l, bildnummer);
    }

    /// <summary>Seite so, wie ein Betrachter sie zeigt; null, wenn es sie nicht gibt.</summary>
    public static Graubild? Seitenbild(byte[] datei, int nummer)
    {
        var halt = GCHandle.Alloc(datei, GCHandleType.Pinned);
        try
        {
            var dokument = Pdfium.FPDF_LoadMemDocument64(halt.AddrOfPinnedObject(), (nuint)datei.Length, 0);
            var seite = dokument == 0 ? 0 : Pdfium.FPDF_LoadPage(dokument, nummer - 1);
            if (seite == 0)
            {
                return null;
            }
            var (breite, hoehe) = (Pdfium.FPDF_GetPageWidthF(seite) * MmJePunkt, Pdfium.FPDF_GetPageHeightF(seite) * MmJePunkt);
            return breite is > 10 and < Rohgrenzen.MaxBlattMm && hoehe is > 10 and < Rohgrenzen.MaxBlattMm
                ? Bild(seite, breite, hoehe, Math.Min(FeinAnzeige, Math.Sqrt(Leserahmen.MaxAnzeigepunkte / (breite * hoehe))))
                : null;
        }
        finally
        {
            halt.Free();
        }
    }

    private static Graubild Bild(nint seite, double breite, double hoehe, double fein)
    {
        fein = Math.Min(fein, Math.Sqrt(MaxBildpunkte / (breite * hoehe)));
        var (b, h) = (Math.Max(1, (int)(breite * fein)), Math.Max(1, (int)(hoehe * fein)));
        var punkte = GC.AllocateUninitializedArray<byte>(b * h, pinned: true);
        var bild = Pdfium.FPDFBitmap_CreateEx(b, h, 1 /* Grau */, Marshal.UnsafeAddrOfPinnedArrayElement(punkte, 0), b);
        if (bild == 0)
        {
            throw new InvalidOperationException("Seitenbild nicht möglich.");
        }
        _ = Pdfium.FPDFBitmap_FillRect(bild, 0, 0, b, h, 0xFFFFFFFF);
        Pdfium.FPDF_RenderPageBitmap(bild, seite, 0, 0, b, h, 0, 0x08 /* Graustufen */ | 0x01 /* mit Anmerkungen */);
        Pdfium.FPDFBitmap_Destroy(bild);
        return new(b, h, fein, punkte);
    }

    private readonly record struct Zeichen(char[] Text, double X1, double Y1, double X2, double Y2, bool Unsichtbar);

    /// <summary>
    /// Wörter der vorherrschenden Schreibrichtung in Leserichtung. Maße, die quer dazu stehen, gehören nie zum Schriftfeld und entfallen.
    /// </summary>
    private static (List<Rohwort> Woerter, int Drehung, bool Unsichtbar) Text(nint seite, double breite, double hoehe)
    {
        var text = Pdfium.FPDFText_LoadPage(seite);
        if (text == 0)
        {
            return ([], 0, false);
        }
        try
        {
            var anzahl = Math.Min(Pdfium.FPDFText_CountChars(text), Rohgrenzen.MaxWoerter * 10);
            var seitendrehung = Pdfium.FPDFPage_GetRotation(seite) * 90;
            var richtungen = new List<Zeichen?>[] { [], [], [], [] };
            for (var i = 0; i < anzahl; i++)
            {
                var z = Pdfium.FPDFText_GetUnicode(text, i);
                if (Pdfium.FPDFText_IsGenerated(text, i) == 1)
                {
                    continue; // von der Bibliothek vermutete Lücke oder Zeile; ob es eine ist, entscheidet unten der Abstand
                }
                var trennt = z <= ' ' || z is 0xA0 or 0xFFFE or 0xFFFF || !Rune.IsValid(z) || Pdfium.FPDFText_GetLooseCharBox(text, i, out _) == 0;
                if (trennt)
                {
                    Array.ForEach(richtungen, r => r.Add(null));
                    continue;
                }
                _ = Pdfium.FPDFText_GetLooseCharBox(text, i, out var kasten);
                // Winkel im Uhrzeigersinn im Blatt, dazu die Drehung der Seite.
                var grad = (Pdfium.FPDFText_GetCharAngle(text, i) * 180 / Math.PI) + seitendrehung;
                var viertel = (int)Math.Round(grad / 90);
                if (Math.Abs(grad - (viertel * 90)) > 3)
                {
                    continue;
                }
                var (ax, ay) = Punkt(seite, breite, hoehe, kasten.Links, kasten.Oben);
                var (bx, by) = Punkt(seite, breite, hoehe, kasten.Rechts, kasten.Unten);
                var unbekannt = Pdfium.FPDFText_HasUnicodeMapError(text, i) == 1;
                var unsichtbar = Pdfium.FPDFTextObj_GetTextRenderMode(Pdfium.FPDFText_GetTextObject(text, i)) == 3;
                var richtung = ((viertel % 4) + 4) % 4;
                richtungen[richtung].Add(new((unbekannt ? "\uFFFD" : char.ConvertFromUtf32((int)z)).ToCharArray(),
                    Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by), unsichtbar));
            }
            var beste = Enumerable.Range(0, 4).MaxBy(r => richtungen[r].Count(z => z is not null));
            // Text, der 90 Grad im Uhrzeigersinn steht, wird lesbar, wenn man die Seite 270 Grad dreht.
            var drehung = (360 - (beste * 90)) % 360;
            var zeichen = richtungen[beste].Select(z => z is { } g ? Drehen(g, drehung, breite, hoehe) : (Zeichen?)null).ToList();
            var gelesen = zeichen.OfType<Zeichen>().ToList();
            return (Woerter(zeichen), drehung, gelesen.Count > 0 && gelesen.Count(z => z.Unsichtbar) * 2 > gelesen.Count);
        }
        finally
        {
            Pdfium.FPDFText_ClosePage(text);
        }
    }

    private static (double X, double Y) Punkt(nint seite, double breite, double hoehe, double x, double y)
    {
        // Ganzzahlige Ausgabe, deshalb in Hundertstel mm.
        _ = Pdfium.FPDF_PageToDevice(seite, 0, 0, (int)(breite * 100), (int)(hoehe * 100), 0, x, y, out var gx, out var gy);
        return (gx / 100.0, gy / 100.0);
    }

    private static Zeichen Drehen(Zeichen z, int drehung, double breite, double hoehe) => drehung switch
    {
        90 => z with { X1 = hoehe - z.Y2, X2 = hoehe - z.Y1, Y1 = z.X1, Y2 = z.X2 },
        180 => z with { X1 = breite - z.X2, X2 = breite - z.X1, Y1 = hoehe - z.Y2, Y2 = hoehe - z.Y1 },
        270 => z with { X1 = z.Y1, X2 = z.Y2, Y1 = breite - z.X2, Y2 = breite - z.X1 },
        _ => z,
    };

    private static List<Rohwort> Woerter(List<Zeichen?> zeichen)
    {
        var woerter = new List<Rohwort>();
        var wort = new StringBuilder();
        double x1 = 0, y1 = 0, x2 = 0, y2 = 0;
        void Fertig()
        {
            if (wort.Length > 0 && woerter.Count < Rohgrenzen.MaxWoerter)
            {
                woerter.Add(new(Texterkennung.Kurz(wort.ToString()), x1, y1, x2 - x1, y2 - y1));
            }
            wort.Clear();
        }
        foreach (var zeichenOderLuecke in zeichen)
        {
            if (zeichenOderLuecke is not { } z)
            {
                Fertig();
                continue;
            }
            var hoehe = Math.Max(z.Y2 - z.Y1, 0.1);
            // Ein Leerzeichen misst 0,28 em, vor einem A unterschnitten nur 0,22 em, also 0,19 der Zeilenhöhe.
            if (wort.Length > 0 && (z.X1 - x2 > 0.16 * hoehe || z.X1 < x2 - (0.6 * hoehe) || Math.Abs(z.Y2 - y2) > 0.4 * hoehe))
            {
                Fertig();
            }
            if (wort.Length == 0)
            {
                (x1, y1, x2, y2) = (z.X1, z.Y1, z.X2, z.Y2);
            }
            wort.Append(z.Text);
            (y1, x2, y2) = (Math.Min(y1, z.Y1), Math.Max(x2, z.X2), Math.Max(y2, z.Y2));
        }
        Fertig();
        return woerter;
    }
}
