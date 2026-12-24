using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>
/// Passt ein Element in das Rohteil aus dem Kopf? Unmögliches ist ein Fehler am Feld und verhindert das Übernehmen; was nur
/// ungewöhnlich ist (Überlauf im Maß statt im Zuschlagsweg, Bahn über die Kante hinaus), ist ein Hinweis. Ohne Maß im Kopf gibt es
/// keine Prüfung; gleich groß ist immer erlaubt. An der Rechnung ändert die Prüfung nichts.
/// </summary>
/// <param name="r">Rechnung des Elements; hierhin gehen die Meldungen.</param>
/// <param name="lageFrei">
/// Das Element kann von einer anderen Seite kommen (angestellt oder nach dem Umspannen): Dann zählt nur, ob es in irgendeiner Lage passt.
/// </param>
public sealed class Rohteilgrenzen(Elementrechnung r, bool lageFrei)
{
    /// <summary>So weit darf ein Verfahrweg über das Rohteil hinausgehen, bevor es ein Fehler ist (Schmiedehaut, Überlauf im Maß).</summary>
    public const decimal Ueberlaufanteil = 0.1m;

    /// <summary>Überlauf in der Tiefe, der immer erlaubt ist, in mm.</summary>
    public const decimal Tiefenueberlaufmm = 3m;

    /// <summary>Ab diesem Verhältnis Länge zu Ausgangs-Ø ohne Rohteillänge im Kopf ein Hinweis: schlanke Welle oder Tippfehler.</summary>
    public const decimal SchlankeWelle = 15m;

    private const decimal StandardFraeser = 20m;

    private decimal? Roh => r.AusgangsdurchmesserMm is > 0m and var d ? d : null;

    private decimal? Rohlaenge => r.Kopf.Wert(Zerspanungskopf.Rohteillaenge) is > 0m and var l ? l : null;

    private (decimal L, decimal B)? Grundflaeche =>
        r.Kopf.Wert(Spannkopf.RohteilL) is > 0m and var l && r.Kopf.Wert(Spannkopf.RohteilB) is > 0m and var b ? (Math.Max(l, b), Math.Min(l, b)) : null;

    private decimal? Hoehe => r.Kopf.Wert(Spannkopf.RohteilH) is > 0m and var h ? h : null;

    /// <summary>Die zwei Maße der größten Fläche, auf der das Element liegen kann; null, wenn dafür ein Maß fehlt.</summary>
    private (decimal L, decimal B)? Flaeche
    {
        get
        {
            if (Grundflaeche is not { } g || !lageFrei)
            {
                return Grundflaeche;
            }
            if (Hoehe is not { } h)
            {
                return null;
            }
            decimal[] m = [g.L, g.B, h];
            Array.Sort(m);
            return (m[2], m[1]);
        }
    }

    private string Rohteiltext => $"{Z(r.Kopf.Wert(Spannkopf.RohteilL) ?? 0m)} × {Z(r.Kopf.Wert(Spannkopf.RohteilB) ?? 0m)}{(lageFrei && Hoehe is { } h ? $" × {Z(h)}" : "")} mm";

    // ---- Drehen ----

    /// <summary>Außen-Ø eines Elements; <paramref name="weg"/>: der Ø begrenzt nur den Verfahrweg und darf etwas größer sein.</summary>
    public void Aussen(string feld, bool weg = false)
    {
        if (r.Optional(feld) is not { } d || Roh is not { } roh || d <= roh)
        {
            return;
        }
        if (weg && d <= roh * (1m + Ueberlaufanteil))
        {
            r.Warnung($"{r.Bez(feld)} {Z(d)} mm ist größer als der Ausgangs-Ø {Z(roh)} mm: Nur als Überlauf richtig.", feld);
            return;
        }
        r.Fehler($"{r.Bez(feld)} {Z(d)} mm ist größer als der Ausgangs-Ø {Z(roh)} mm.", feld);
    }

    /// <summary>Länge entlang der Drehachse.</summary>
    public void Drehlaenge(string feld)
    {
        if (r.Optional(feld) is not { } l)
        {
            return;
        }
        if (Rohlaenge is { } roh)
        {
            Grenze(feld, l, roh, roh * Ueberlaufanteil, "ist länger als das Rohteil");
        }
        else if (Roh is { } d && l > SchlankeWelle * d)
        {
            r.Warnung($"{r.Bez(feld)} {Z(l)} mm ist das {Z(l / d, 0)}-Fache des Ausgangs-Ø: Maß prüfen, Reitstock oder Lünette einplanen. Mit der Rohteil L im Kopf wird genau geprüft.", feld);
        }
    }

    // ---- Bohrungen, Taschen und Bahnen ----

    /// <summary>Bohrung, Gewinde oder runde Tasche: muss kleiner als der Ausgangs-Ø sein und darf nicht breiter als das Rohteil sein.</summary>
    public void Bohrung(string feld, bool kante = false)
    {
        if (r.Optional(feld) is not { } d)
        {
            return;
        }
        if (Roh is { } roh)
        {
            if (kante ? d > roh : d >= roh)
            {
                r.Fehler($"{r.Bez(feld)} {Z(d)} mm muss kleiner als der Ausgangs-Ø {Z(roh)} mm sein.", feld);
            }
        }
        else if (Flaeche is { } f && d > f.B)
        {
            Grenze(feld, d, f.B, kante ? f.L - f.B : 0m, $"ist breiter als das Rohteil {Rohteiltext}", ohneGrenze: true);
        }
    }

    /// <summary>
    /// Tiefe in Werkzeugrichtung. <paramref name="durchmesser"/>: Werkzeug-Ø bei Bohrungen, denn Durchgangsbohrungen haben oft einen
    /// Überlauf im Maß (höchstens die halbe Höhe).
    /// </summary>
    public void Tiefe(string feld, decimal? durchmesser = null, bool quer = false)
    {
        if (r.Optional(feld) is not { } t)
        {
            return;
        }
        decimal Ueberlauf(decimal grenze) => Math.Max(Math.Max(Tiefenueberlaufmm, grenze * Ueberlaufanteil), Math.Min(durchmesser ?? 0m, grenze / 2m));
        if (Rohlaenge is { } laenge)
        {
            var grenze = quer ? Math.Max(laenge, Roh ?? 0m) : laenge;
            Grenze(feld, t, grenze, Ueberlauf(grenze), "ist tiefer als das Rohteil");
            return;
        }
        if (Hoehe is not { } h || t <= h)
        {
            return;
        }
        // Von der Seite geht es bis zum größten Maß; fehlt Länge oder Breite, ist nichts sicher unmöglich.
        if (lageFrei && (Grundflaeche is not { } g || t <= g.L + Ueberlauf(g.L)))
        {
            r.Warnung($"{r.Bez(feld)} {Z(t)} mm ist tiefer als die Höhe des Rohteils ({Z(h)} mm): Nur von der Seite möglich.", feld);
            return;
        }
        var groesstes = lageFrei && Grundflaeche is { } f ? Math.Max(h, f.L) : h;
        Grenze(feld, t, groesstes, Ueberlauf(groesstes), "ist tiefer als das Rohteil");
    }

    /// <summary>Geschlossene Fläche (Tasche): Länge und Breite müssen in das Rohteil passen; je Seite darf der Fräser überlaufen.</summary>
    public void Tasche(string laenge, string breite)
    {
        if (Flaeche is not { } f || r.Optional(laenge) is not { } l || r.Optional(breite) is not { } b)
        {
            return;
        }
        var zugabe = 2m * (r.Optional("dFraeser") ?? StandardFraeser);
        var (lang, kurz) = (Math.Max(l, b), Math.Min(l, b));
        if (lang <= f.L && kurz <= f.B)
        {
            return;
        }
        var feld = lang > f.L == l >= b ? laenge : breite;
        var text = $"{r.Typ.Bezeichnung} {Z(l)} × {Z(b)} mm ist größer als das Rohteil {Rohteiltext}";
        Melde(feld, lang <= f.L + zugabe && kurz <= f.B + zugabe, text);
    }

    /// <summary>
    /// Offene Bahn (Planfläche, Schulter, Nut): Sie darf über die Kante laufen, um Ecken gehen oder mehrere Bahnen zusammenfassen.
    /// Unmöglich ist erst eine Fläche, die größer ist als die des Rohteils mit Fräserüberlauf.
    /// </summary>
    public void Bahn(string laenge, string breite)
    {
        if (Flaeche is not { } f || r.Optional(breite) is not { } b)
        {
            return;
        }
        var l = r.Optional(laenge) ?? 0m;
        if (l <= f.L && b <= (l <= f.B ? f.L : f.B))
        {
            return;
        }
        var zugabe = 2m * (r.Optional("dFraeser") ?? StandardFraeser);
        var moeglich = l * b <= (f.L + zugabe) * (f.B + zugabe) * Spannkopf.Teilung(r.Kopf).Zuschnitte && b <= f.L + zugabe;
        Melde(l > f.L ? laenge : breite, moeglich, $"{r.Typ.Bezeichnung} {(l > 0m ? $"{Z(l)} × " : "")}{Z(b)} mm ist größer als das Rohteil {Rohteiltext}");
    }

    private void Melde(string feld, bool moeglich, string text)
    {
        if (moeglich)
        {
            r.Warnung($"{text}: Nur mit Überlauf oder als Summe mehrerer Bahnen richtig.", feld);
        }
        else
        {
            r.Fehler($"{text}.", feld);
        }
    }

    private void Grenze(string feld, decimal wert, decimal grenze, decimal ueberlauf, string text, bool ohneGrenze = false)
    {
        if (wert <= grenze)
        {
            return;
        }
        var satz = $"{r.Bez(feld)} {Z(wert)} mm {text}{(ohneGrenze ? "" : $" ({Z(grenze)} mm)")}";
        if (wert <= grenze + ueberlauf)
        {
            r.Warnung($"{satz}: Nur als Überlauf richtig.", feld);
        }
        else
        {
            r.Fehler($"{satz}.", feld);
        }
    }
}
