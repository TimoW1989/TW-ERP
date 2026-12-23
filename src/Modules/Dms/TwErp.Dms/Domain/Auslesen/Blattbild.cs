namespace TwErp.Dms.Domain.Auslesen;

/// <summary>Rechteck in mm, Ursprung oben links.</summary>
internal readonly record struct Flaeche(double X, double Y, double B, double H)
{
    public double Rechts => X + B;

    public double Unten => Y + H;

    public double MitteX => X + (B / 2);

    public double MitteY => Y + (H / 2);

    public Flaeche Mit(Flaeche a)
    {
        var (x, y) = (Math.Min(X, a.X), Math.Min(Y, a.Y));
        return new(x, y, Math.Max(Rechts, a.Rechts) - x, Math.Max(Unten, a.Unten) - y);
    }

    public bool Gleich(Flaeche a) => Math.Abs(X - a.X) < 1 && Math.Abs(Y - a.Y) < 1 && Math.Abs(Rechts - a.Rechts) < 1 && Math.Abs(Unten - a.Unten) < 1;
}

/// <summary>Zusammenhängender Text auf einer Zeile innerhalb eines Kastens.</summary>
/// <param name="Sicherheit">Schlechtestes Wort der Texterkennung.</param>
/// <param name="Zelle">Kasten aus Linien um den Text; null, wenn er nicht geschlossen ist.</param>
internal sealed record Abschnitt(string Text, Flaeche Lage, int Sicherheit, Flaeche? Zelle);

/// <summary>Eine Seite als Textabschnitte in Kästen.</summary>
internal sealed class Blattbild
{
    /// <summary>So weit darf eine Linie an der Ecke eines Kastens fehlen (mm).</summary>
    private const double Spiel = 1.0;

    public Blattbild(Rohseite seite)
    {
        Seite = seite;
        Abschnitte = [.. Zusammenfassen(seite)];
    }

    public Rohseite Seite { get; }

    public IReadOnlyList<Abschnitt> Abschnitte { get; }

    public IEnumerable<Abschnitt> InZelle(Flaeche zelle) => Abschnitte.Where(a => a.Zelle is { } z && z.Gleich(zelle));

    private static IEnumerable<Abschnitt> Zusammenfassen(Rohseite seite)
    {
        var senkrecht = seite.Linien.Where(l => l.X1 == l.X2).OrderBy(l => l.X1).ToList();
        var waagerecht = seite.Linien.Where(l => l.Y1 == l.Y2).OrderBy(l => l.Y1).ToList();
        var offen = seite.Woerter.OrderBy(w => w.X).ToList();
        // Texterkennung misst die Buchstaben selbst, Text die ganze Schrifthöhe; dieselbe Lücke ist dort im Verhältnis größer.
        var weite = seite.Quelle == Textquelle.Texterkennung ? 1.7 : 1;
        while (offen.Count > 0)
        {
            var teile = new List<Rohwort> { offen[0] };
            offen.RemoveAt(0);
            for (var i = 0; i < offen.Count;)
            {
                var (letztes, w) = (teile[^1], offen[i]);
                var luecke = w.X - (letztes.X + letztes.B);
                var hoch = Math.Max(letztes.H, w.H);
                if (luecke > hoch * weite)
                {
                    // nach X sortiert: weiter rechts kommt nichts mehr, das anschließt
                    break;
                }
                var mitte = letztes.Y + (letztes.H / 2);
                var gleicheZeile = Math.Abs(mitte - (w.Y + (w.H / 2))) < 0.45 * hoch && (Kurz(w) || Kurz(letztes) || Math.Min(letztes.H, w.H) > 0.6 * hoch);
                if (gleicheZeile && luecke > -0.5 * hoch && !senkrecht.Any(l => l.X1 > letztes.X + letztes.B - 0.3 && l.X1 < w.X + 0.3 && l.Y1 <= mitte && l.Y2 >= mitte))
                {
                    teile.Add(w);
                    offen.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
            var lage = teile.Select(w => new Flaeche(w.X, w.Y, w.B, w.H)).Aggregate((a, b) => a.Mit(b));
            // Striche und Punkte liest die Texterkennung unsicher, ohne dass der Wert dadurch falsch wird.
            var sicherheit = teile.Where(w => w.T.Any(char.IsLetterOrDigit)).Select(w => w.S).DefaultIfEmpty(teile[0].S).Min();
            yield return new(string.Join(' ', teile.Select(w => w.T)), lage, sicherheit, Zelle(lage, senkrecht, waagerecht, seite));
        }
    }

    /// <summary>Wörter ohne Oberlänge wie „-“ oder „:“ sind bei der Texterkennung viel niedriger als ihre Nachbarn.</summary>
    private static bool Kurz(Rohwort w) => !w.T.Any(char.IsLetterOrDigit);

    private static Flaeche? Zelle(Flaeche text, List<Rohlinie> senkrecht, List<Rohlinie> waagerecht, Rohseite seite)
    {
        var (x, y) = (text.MitteX, text.MitteY);
        var links = senkrecht.LastOrDefault(l => l.X1 <= text.X + (text.B * 0.25) && l.Y1 - Spiel <= y && l.Y2 + Spiel >= y);
        var rechts = senkrecht.FirstOrDefault(l => l.X1 >= text.Rechts - (text.B * 0.25) && l.Y1 - Spiel <= y && l.Y2 + Spiel >= y);
        if (links is null || rechts is null)
        {
            return null;
        }
        // Eine Linie, die nur unter dem Text liegt (Unterstreichung), schließt den Kasten nicht.
        bool Deckt(Rohlinie l) => l.X1 <= Math.Min(x, links.X1 + 2) && l.X2 >= Math.Max(x, rechts.X1 - 2);
        var oben = waagerecht.LastOrDefault(l => l.Y1 <= y && Deckt(l));
        var unten = waagerecht.FirstOrDefault(l => l.Y1 >= y && Deckt(l));
        if (oben is null || unten is null)
        {
            return null;
        }
        var zelle = new Flaeche(links.X1, oben.Y1, rechts.X1 - links.X1, unten.Y1 - oben.Y1);
        // Der Blattrahmen ist kein Feld.
        return zelle.H > 60 || zelle.B > 0.85 * seite.Breite ? null : zelle;
    }
}
