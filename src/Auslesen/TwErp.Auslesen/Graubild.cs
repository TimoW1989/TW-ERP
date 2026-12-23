using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>Graustufenbild einer Seite (0 schwarz, 255 weiß) mit bekannter Auflösung.</summary>
internal sealed class Graubild(int breite, int hoehe, double punkteJeMm, byte[] punkte)
{
    public int Breite => breite;

    public int Hoehe => hoehe;

    public double PunkteJeMm => punkteJeMm;

    public int Dpi => (int)Math.Round(punkteJeMm * 25.4);

    public byte[] Punkte => punkte;

    /// <summary>Im Uhrzeigersinn um 90, 180 oder 270 Grad gedreht.</summary>
    public Graubild Gedreht(int grad)
    {
        if (grad == 0)
        {
            return this;
        }
        var (b, h) = grad == 180 ? (breite, hoehe) : (hoehe, breite);
        var ziel = new byte[punkte.Length];
        for (var y = 0; y < hoehe; y++)
        {
            for (var x = 0; x < breite; x++)
            {
                var (zx, zy) = grad switch { 90 => (hoehe - 1 - y, x), 180 => (breite - 1 - x, hoehe - 1 - y), _ => (y, breite - 1 - x) };
                ziel[(zy * b) + zx] = punkte[(y * breite) + x];
            }
        }
        return new(b, h, punkteJeMm, ziel);
    }

    /// <summary>Um die Mitte im Uhrzeigersinn um einen kleinen Winkel gedreht, Rand weiß.</summary>
    public Graubild Geradegerueckt(double grad)
    {
        if (grad == 0)
        {
            return this;
        }
        var ziel = new byte[punkte.Length];
        var (sin, cos) = Math.SinCos(grad * Math.PI / 180);
        var (mx, my) = ((breite - 1) / 2.0, (hoehe - 1) / 2.0);
        Parallel.For(0, hoehe, y =>
        {
            for (var x = 0; x < breite; x++)
            {
                var (dx, dy) = (x - mx, y - my);
                var (qx, qy) = (mx + (cos * dx) + (sin * dy), my - (sin * dx) + (cos * dy));
                var (x0, y0) = ((int)Math.Floor(qx), (int)Math.Floor(qy));
                if (x0 < 0 || y0 < 0 || x0 + 1 >= breite || y0 + 1 >= hoehe)
                {
                    ziel[(y * breite) + x] = 255;
                    continue;
                }
                var (fx, fy) = (qx - x0, qy - y0);
                var i = (y0 * breite) + x0;
                var oben = (punkte[i] * (1 - fx)) + (punkte[i + 1] * fx);
                var unten = (punkte[i + breite] * (1 - fx)) + (punkte[i + breite + 1] * fx);
                ziel[(y * breite) + x] = (byte)((oben * (1 - fy)) + (unten * fy));
            }
        });
        return new(breite, hoehe, punkteJeMm, ziel);
    }

    /// <summary>Untergrund ausgleichen: Jeder Punkt wird auf die Helligkeit seiner Umgebung bezogen (graues Papier, Schatten am Rand).</summary>
    public Graubild Ausgeglichen()
    {
        // Untergrund je Kachel: der helle Anteil (oberes Viertel), dann weich zwischen den Kacheln.
        var kachel = Math.Max(16, (int)(6 * punkteJeMm));
        var (kb, kh) = ((breite / kachel) + 2, (hoehe / kachel) + 2);
        var grund = new double[kb * kh];
        Parallel.For(0, kh, ky =>
        {
            var haeufigkeit = new int[256];
            for (var kx = 0; kx < kb; kx++)
            {
                Array.Clear(haeufigkeit);
                var anzahl = 0;
                for (var y = Math.Max(0, (ky * kachel) - kachel); y < Math.Min(hoehe, (ky * kachel) + kachel); y += 2)
                {
                    for (var x = Math.Max(0, (kx * kachel) - kachel); x < Math.Min(breite, (kx * kachel) + kachel); x += 2)
                    {
                        haeufigkeit[punkte[(y * breite) + x]]++;
                        anzahl++;
                    }
                }
                var (summe, wert) = (0, 255);
                while (wert > 0 && (summe += haeufigkeit[wert]) < anzahl / 4)
                {
                    wert--;
                }
                grund[(ky * kb) + kx] = Math.Max(wert, 60);
            }
        });
        var ziel = new byte[punkte.Length];
        Parallel.For(0, hoehe, y =>
        {
            var ky = y / kachel;
            var fy = (y % kachel) / (double)kachel;
            for (var x = 0; x < breite; x++)
            {
                var kx = x / kachel;
                var fx = (x % kachel) / (double)kachel;
                var i = (ky * kb) + kx;
                var g = (((grund[i] * (1 - fx)) + (grund[i + 1] * fx)) * (1 - fy)) + (((grund[i + kb] * (1 - fx)) + (grund[i + kb + 1] * fx)) * fy);
                ziel[(y * breite) + x] = (byte)Math.Min(255, punkte[(y * breite) + x] * 250 / g);
            }
        });
        return new(breite, hoehe, punkteJeMm, ziel);
    }

    /// <summary>
    /// Schiefe in Grad (im Uhrzeigersinn nötig, damit die Seite gerade steht), höchstens 4: Bei der richtigen Drehung fallen Linien und Zeilen
    /// in möglichst wenige Bildzeilen.
    /// </summary>
    public double Schiefe(byte schwelle)
    {
        var schritt = Math.Max(1, (int)(punkteJeMm / 4));
        var dunkel = new List<(float X, float Y)>();
        for (var y = 0; y < hoehe; y += schritt)
        {
            for (var x = 0; x < breite; x += schritt)
            {
                if (punkte[(y * breite) + x] < schwelle)
                {
                    dunkel.Add((x / (float)schritt, y / (float)schritt));
                }
            }
        }
        if (dunkel.Count < 200)
        {
            return 0;
        }
        var zeilen = (hoehe / schritt) + (breite / schritt) + 4;
        double Guete(double grad)
        {
            var (sin, cos) = Math.SinCos(grad * Math.PI / 180);
            var haeufigkeit = new int[zeilen * 2];
            foreach (var (x, y) in dunkel)
            {
                var z = (int)(((x * sin) + (y * cos)) * 1.0) + (zeilen / 2);
                haeufigkeit[Math.Clamp(z, 0, haeufigkeit.Length - 1)]++;
            }
            return haeufigkeit.Sum(h => (double)h * h);
        }
        double Beste(double von, double bis, double weite) =>
            Enumerable.Range(0, (int)Math.Round((bis - von) / weite) + 1).Select(i => von + (i * weite)).MaxBy(Guete);
        var grob = Beste(-4, 4, 0.2);
        var fein = Beste(grob - 0.2, grob + 0.2, 0.05);
        return Math.Abs(fein) < 0.075 || Guete(fein) < Guete(0) * 1.03 ? 0 : Math.Round(fein, 3);
    }

    /// <summary>Waagerechte und senkrechte Linien ab der Mindestlänge; breite dunkle Flächen zählen nicht.</summary>
    public List<Rohlinie> Linien(byte schwelle, double mindestWaagerecht, double mindestSenkrecht)
    {
        var waagerecht = Laeufe(punkte, breite, hoehe, schwelle, mindestWaagerecht);
        var quer = new byte[punkte.Length];
        for (var y = 0; y < hoehe; y++)
        {
            for (var x = 0; x < breite; x++)
            {
                quer[(x * hoehe) + y] = punkte[(y * breite) + x];
            }
        }
        var senkrecht = Laeufe(quer, hoehe, breite, schwelle, mindestSenkrecht);
        var f = 1 / punkteJeMm;
        return [.. waagerecht.Select(l => new Rohlinie(l.Von * f, l.Mitte * f, l.Bis * f, l.Mitte * f)).Concat(senkrecht.Select(l => new Rohlinie(l.Mitte * f, l.Von * f, l.Mitte * f, l.Bis * f)))
            .OrderByDescending(l => l.X2 - l.X1 + l.Y2 - l.Y1).Take(Rohgrenzen.MaxLinien)];
    }

    private sealed class Lauf
    {
        public required int Von { get; set; }

        public required int Bis { get; set; }

        public required int Erste { get; init; }

        public required int Letzte { get; set; }

        public double Mitte => (Erste + Letzte + 1) / 2.0;
    }

    private List<Lauf> Laeufe(byte[] bild, int b, int h, byte schwelle, double mindestMm)
    {
        var mindest = (int)(mindestMm * punkteJeMm);
        var luecke = Math.Max(1, (int)(0.25 * punkteJeMm));
        var dicke = Math.Max(4, (int)(1.5 * punkteJeMm));
        var offen = new List<Lauf>();
        var fertig = new List<Lauf>();
        for (var y = 0; y < h; y++)
        {
            // Zwei Bildzeilen zusammen, damit eine kaum schiefe Linie an der Stufe nicht zerfällt.
            var zeile = y * b;
            var naechste = y + 1 < h ? zeile + b : zeile;
            var von = -1;
            var letzter = -1;
            for (var x = 0; x <= b; x++)
            {
                var dunkel = x < b && (bild[zeile + x] < schwelle || bild[naechste + x] < schwelle);
                if (dunkel)
                {
                    von = von < 0 ? x : von;
                    letzter = x;
                }
                else if (von >= 0 && (x - letzter > luecke || x == b))
                {
                    if (letzter - von >= mindest)
                    {
                        Aufnehmen(offen, von, letzter, y);
                    }
                    von = -1;
                }
            }
            for (var i = offen.Count - 1; i >= 0; i--)
            {
                if (offen[i].Letzte < y - 1)
                {
                    fertig.Add(offen[i]);
                    offen.RemoveAt(i);
                }
            }
        }
        fertig.AddRange(offen);
        return [.. fertig.Where(l => l.Letzte - l.Erste + 1 <= dicke)];
    }

    private static void Aufnehmen(List<Lauf> offen, int von, int bis, int y)
    {
        foreach (var l in offen)
        {
            if (l.Letzte >= y - 1 && l.Von <= bis && l.Bis >= von)
            {
                (l.Von, l.Bis, l.Letzte) = (Math.Min(l.Von, von), Math.Max(l.Bis, bis), y);
                return;
            }
        }
        offen.Add(new() { Von = von, Bis = bis, Erste = y, Letzte = y });
    }

    /// <summary>Linien weiß übermalen: Rahmen um ein Feld liest die Texterkennung sonst als Buchstaben.</summary>
    public Graubild OhneLinien(IReadOnlyList<Rohlinie> linien)
    {
        var ziel = (byte[])punkte.Clone();
        var rand = Math.Max(1, (int)Math.Ceiling(0.3 * punkteJeMm));
        foreach (var l in linien)
        {
            var (x1, x2) = ((int)(l.X1 * punkteJeMm), (int)(l.X2 * punkteJeMm));
            var (y1, y2) = ((int)(l.Y1 * punkteJeMm), (int)(l.Y2 * punkteJeMm));
            var (rx, ry) = l.Y1 == l.Y2 ? (0, rand) : (rand, 0);
            for (var y = Math.Max(0, y1 - ry); y <= Math.Min(hoehe - 1, y2 + ry); y++)
            {
                var ab = Math.Max(0, x1 - rx);
                var bis = Math.Min(breite - 1, x2 + rx);
                if (bis >= ab)
                {
                    Array.Fill(ziel, (byte)255, (y * breite) + ab, bis - ab + 1);
                }
            }
        }
        return new(breite, hoehe, punkteJeMm, ziel);
    }

    /// <summary>Ausschnitt in Bildpunkten.</summary>
    public Graubild Ausschnitt(int x, int y, int b, int h)
    {
        var ziel = new byte[b * h];
        for (var z = 0; z < h; z++)
        {
            Array.Copy(punkte, ((y + z) * breite) + x, ziel, z * b, b);
        }
        return new(b, h, punkteJeMm, ziel);
    }
}
