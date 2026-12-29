using System.Net;
using System.Text;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>
/// Macht aus dem HTML einer Mail Textzeilen und Tabellenzeilen. Es wird nichts ausgeführt, nichts nachgeladen und kein HTML weitergegeben: Aus dem
/// Durchlauf kommt nur sichtbarer Text. Kaputtes HTML ergibt Text, keinen Fehler; der Aufwand wächst mit der Länge, nicht mit der Verschachtelung.
/// </summary>
internal sealed class HtmlZeilen
{
    private const int MaxTabellentiefe = 25;
    private const int MaxHtmlZeichen = 8 * 1024 * 1024;

    /// <summary>Auffangbecken: der Text oder eine Zelle.</summary>
    private sealed class Becken
    {
        public List<Rohzeile> Zeilen { get; } = [];

        public StringBuilder Offen { get; } = new();
    }

    private sealed class Tabelle
    {
        public List<List<Becken>> Zeilen { get; } = [];

        /// <summary>Spalte → so viele Zeilen reicht eine Zelle von oben noch herein.</summary>
        public Dictionary<int, int> Ragt { get; } = [];

        public Becken? Zelle { get; set; }

        public bool MitInnerer { get; set; }
    }

    private readonly Becken _grund = new();
    private readonly Stack<Tabelle> _tabellen = new();
    private const int MaxZellenZusammen = Rohgrenzen.MaxZeilen * Rohgrenzen.MaxZellen;

    private int _zitat, _nummer, _zeilen, _ueberzaehlig, _offeneZitate, _zellen;

    /// <summary>Unsichtbares Element: Name und wie oft es darin noch einmal geöffnet ist.</summary>
    private (string Name, int Tiefe)? _verborgen;

    private bool _vorformatiert;

    public bool Gekuerzt { get; private set; }

    private Becken Ziel => _tabellen.TryPeek(out var t) && t.Zelle is { } z ? z : _tabellen.Count > 1 ? _tabellen.Skip(1).Select(x => x.Zelle).FirstOrDefault(z => z is not null) ?? _grund : _grund;

    public static (IReadOnlyList<Rohzeile> Zeilen, bool Gekuerzt, bool MitTabelle) Lesen(string html)
    {
        var leser = new HtmlZeilen();
        if (html.Length > MaxHtmlZeichen)
        {
            html = html[..MaxHtmlZeichen];
            leser.Gekuerzt = true;
        }
        leser.Laufen(html);
        return (leser._grund.Zeilen, leser.Gekuerzt, leser._nummer > 0);
    }

    private void Laufen(string h)
    {
        var i = 0;
        while (i < h.Length && _zeilen < Rohgrenzen.MaxZeilen && _zellen < MaxZellenZusammen)
        {
            var auf = h.IndexOf('<', i);
            if (auf < 0)
            {
                Text(h[i..]);
                break;
            }
            if (auf > i)
            {
                Text(h[i..auf]);
            }
            if (auf + 1 >= h.Length || !(char.IsAsciiLetter(h[auf + 1]) || h[auf + 1] is '/' or '!' or '?'))
            {
                Text("<"); // „< 10 mm“
                i = auf + 1;
                continue;
            }
            if (string.CompareOrdinal(h, auf, "<!--", 0, 4) == 0)
            {
                var zu = h.IndexOf("-->", auf + 4, StringComparison.Ordinal);
                i = zu < 0 ? h.Length : zu + 3;
                continue;
            }
            var ende = Tagende(h, auf + 1);
            Marke(h.AsSpan(auf + 1, Math.Max(0, ende - auf - 1)), h, ref ende);
            i = ende + 1;
        }
        Gekuerzt |= _zeilen >= Rohgrenzen.MaxZeilen || _zellen >= MaxZellenZusammen;
        while (_tabellen.Count > 0)
        {
            TabelleZu();
        }
        Umbruch(_grund);
    }

    /// <summary>Stelle des „&gt;“, das nicht in einem Attributwert steht; ohne eines das Textende.</summary>
    private int Tagende(string h, int ab)
    {
        var zitat = '\0';
        // Ein offenes Anführungszeichen darf nicht den Rest der Mail verschlucken; häuft es sich, zählen Anführungszeichen gar nicht mehr.
        var grenze = _offeneZitate > 20 ? ab : Math.Min(h.Length, ab + 20_000);
        for (var i = ab; i < grenze; i++)
        {
            var z = h[i];
            if (zitat != '\0')
            {
                zitat = z == zitat ? '\0' : zitat;
            }
            else if (z is '"' or '\'' && h[i - 1] == '=')
            {
                zitat = z;
            }
            else if (z == '>')
            {
                return i;
            }
        }
        _offeneZitate++;
        var einfach = h.IndexOf('>', ab);
        return einfach < 0 ? h.Length : einfach;
    }

    private void Marke(ReadOnlySpan<char> tag, string h, ref int ende)
    {
        var schliesst = tag.Length > 0 && tag[0] == '/';
        if (schliesst)
        {
            tag = tag[1..];
        }
        var laenge = 0;
        while (laenge < tag.Length && laenge < 20 && (char.IsAsciiLetterOrDigit(tag[laenge]) || tag[laenge] == ':'))
        {
            laenge++;
        }
        var name = tag[..laenge].ToString().ToLowerInvariant();
        var rest = tag[laenge..];
        if (_verborgen is { } v)
        {
            if (name == v.Name && !rest.EndsWith("/"))
            {
                _verborgen = schliesst ? v.Tiefe == 0 ? null : (v.Name, v.Tiefe - 1) : (v.Name, v.Tiefe + 1);
            }
            return;
        }
        if (!schliesst && name is "script" or "style" or "title" or "textarea" or "noscript" or "template" or "svg" or "object")
        {
            var zu = h.IndexOf("</" + name, Math.Min(ende, h.Length), StringComparison.OrdinalIgnoreCase);
            ende = zu < 0 ? h.Length : h.IndexOf('>', zu) is var e and >= 0 ? e : h.Length;
            return;
        }
        // Was der Empfänger nicht sieht, darf nichts eintragen.
        if (!schliesst && name is "div" or "span" or "p" or "td" or "table" or "tr" or "font" && !schliesst && Unsichtbar(rest))
        {
            _verborgen = (name, 0);
            return;
        }
        switch (name)
        {
            case "br":
                Umbruch(Ziel, leer: true);
                break;
            case "table" when !schliesst:
                Umbruch(Ziel);
                if (_tabellen.Count >= MaxTabellentiefe)
                {
                    _ueberzaehlig++;
                    break;
                }
                if (_tabellen.TryPeek(out var aussen))
                {
                    aussen.MitInnerer = true;
                }
                _tabellen.Push(new());
                break;
            case "table":
                if (_ueberzaehlig > 0)
                {
                    _ueberzaehlig--;
                }
                else if (_tabellen.Count > 0)
                {
                    TabelleZu();
                }
                break;
            case "tr" when _ueberzaehlig == 0 && _tabellen.TryPeek(out var t):
                ZelleZu(t);
                if (!schliesst)
                {
                    t.Zeilen.Add([]);
                }
                break;
            case "td" or "th" when _ueberzaehlig == 0 && _tabellen.TryPeek(out var t):
                ZelleZu(t);
                if (!schliesst)
                {
                    var vorher = t.Zeilen.Count > 0 ? t.Zeilen[^1].Count : 0;
                    ZelleAuf(t, rest);
                    // Auch leere Zellen kosten Platz: Hunderttausend Zeilen mit breiten Zellen brächten den Prozess sonst an seine Speichergrenze.
                    _zellen += t.Zeilen[^1].Count - vorher;
                }
                break;
            case "blockquote":
                Umbruch(Ziel);
                _zitat = Math.Max(0, _zitat + (schliesst ? -1 : 1));
                break;
            case "pre":
                Umbruch(Ziel);
                _vorformatiert = !schliesst;
                break;
            case "li":
                Umbruch(Ziel);
                if (!schliesst)
                {
                    Ziel.Offen.Append("- ");
                }
                break;
            case "p" or "div" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "ul" or "ol" or "hr" or "section" or "article" or "header" or "footer" or "center" or "dl" or "dt" or "dd" or "address" or "body" or "tr" or "td":
                Umbruch(Ziel);
                if (schliesst && name == "p")
                {
                    Umbruch(Ziel, leer: true);
                }
                break;
        }
    }

    private static bool Unsichtbar(ReadOnlySpan<char> attribute)
    {
        var stil = attribute.IndexOf("style", StringComparison.OrdinalIgnoreCase);
        if (stil < 0)
        {
            return false;
        }
        var a = attribute[stil..].ToString().Replace(" ", "", StringComparison.Ordinal);
        return a.Contains("display:none", StringComparison.OrdinalIgnoreCase) || a.Contains("visibility:hidden", StringComparison.OrdinalIgnoreCase)
            || a.Contains("font-size:0px", StringComparison.OrdinalIgnoreCase) || a.Contains("font-size:0;", StringComparison.OrdinalIgnoreCase);
    }

    private static int Spanne(ReadOnlySpan<char> attribute, string name)
    {
        var stelle = attribute.IndexOf(name, StringComparison.OrdinalIgnoreCase);
        if (stelle < 0)
        {
            return 1;
        }
        var zahl = 0;
        foreach (var z in attribute[(stelle + name.Length)..])
        {
            if (char.IsAsciiDigit(z))
            {
                zahl = Math.Min(1000, (zahl * 10) + (z - '0'));
            }
            else if (zahl > 0 || z is not ('=' or '"' or '\'' or ' '))
            {
                break;
            }
        }
        return Math.Max(1, zahl);
    }

    private static void ZelleAuf(Tabelle t, ReadOnlySpan<char> attribute)
    {
        if (t.Zeilen.Count == 0)
        {
            t.Zeilen.Add([]);
        }
        var zeile = t.Zeilen[^1];
        void Ueberhang()
        {
            while (t.Ragt.TryGetValue(zeile.Count, out var n) && zeile.Count < Rohgrenzen.MaxZellen)
            {
                if (n <= 1)
                {
                    t.Ragt.Remove(zeile.Count);
                }
                else
                {
                    t.Ragt[zeile.Count] = n - 1;
                }
                zeile.Add(new());
            }
        }
        Ueberhang();
        t.Zelle = new();
        var (breite, hoehe) = (Math.Min(Rohgrenzen.MaxZellen, Spanne(attribute, "colspan")), Spanne(attribute, "rowspan"));
        for (var i = 0; i < breite && zeile.Count < Rohgrenzen.MaxZellen; i++)
        {
            if (hoehe > 1)
            {
                t.Ragt[zeile.Count] = hoehe - 1;
            }
            zeile.Add(i == 0 ? t.Zelle : new());
        }
    }

    private void ZelleZu(Tabelle t)
    {
        if (t.Zelle is { } z)
        {
            Umbruch(z);
            t.Zelle = null;
        }
    }

    /// <summary>
    /// Daten sind mindestens zwei Zeilen mit je zwei gefüllten Zellen ohne Tabelle darin. Alles andere ist Gestaltung (Rahmen, Signatur) und wird
    /// zu Textzeilen.
    /// </summary>
    private void TabelleZu()
    {
        var t = _tabellen.Pop();
        ZelleZu(t);
        var ziel = Ziel;
        Umbruch(ziel);
        static string Zelltext(Becken b) => string.Join(' ', b.Zeilen.Select(z => z.T.Trim()).Where(x => x.Length > 0));
        if (!t.MitInnerer && t.Zeilen.Count(z => z.Count(c => Zelltext(c).Length > 0) >= 2) >= 2)
        {
            _nummer++;
            foreach (var zeile in t.Zeilen)
            {
                List<string> zellen = [.. zeile.Select(Zelltext).Select(x => x.Length <= Rohgrenzen.MaxZeilenlaenge ? x : x[..Rohgrenzen.MaxZeilenlaenge])];
                if (zellen.Exists(c => c.Length > 0))
                {
                    var text = string.Join('\t', zellen);
                    Dazu(ziel, new(text.Length <= Rohgrenzen.MaxZeilenlaenge ? text : text[..Rohgrenzen.MaxZeilenlaenge], zellen, _nummer, _zitat > 0));
                }
            }
            return;
        }
        foreach (var zeile in t.Zeilen)
        {
            // Beschriftung und Wert nebeneinander gehören in eine Zeile.
            if (zeile.All(c => c.Zeilen.Count <= 1 && c.Zeilen.All(z => z.Z is null)))
            {
                if (string.Join('\t', zeile.Select(Zelltext).Where(x => x.Length > 0)) is { Length: > 0 } text)
                {
                    Dazu(ziel, new(text.Length <= Rohgrenzen.MaxZeilenlaenge ? text : text[..Rohgrenzen.MaxZeilenlaenge], null, 0, _zitat > 0));
                }
                continue;
            }
            foreach (var z in zeile.SelectMany(c => c.Zeilen))
            {
                ziel.Zeilen.Add(z);
            }
        }
    }

    private void Text(string roh)
    {
        if (_verborgen is not null || _ueberzaehlig > 0)
        {
            return;
        }
        var ziel = Ziel;
        // Zwischen den Zellen steht nur Quelltext.
        if (_tabellen.TryPeek(out var t) && t.Zelle is null && string.IsNullOrWhiteSpace(roh))
        {
            return;
        }
        var text = WebUtility.HtmlDecode(roh);
        foreach (var z in text)
        {
            if (_vorformatiert && z == '\n')
            {
                Umbruch(ziel, leer: true);
            }
            else if (_vorformatiert && z == '\t')
            {
                ziel.Offen.Append('\t');
            }
            else if (z == '\u00A0' || !char.IsWhiteSpace(z))
            {
                ziel.Offen.Append(z == '\u00A0' ? ' ' : z);
            }
            else if (ziel.Offen.Length > 0 && ziel.Offen[^1] != ' ')
            {
                ziel.Offen.Append(' ');
            }
        }
    }

    /// <param name="leer">Auch eine leere Zeile behalten: Sie trennt Absätze.</param>
    private void Umbruch(Becken b, bool leer = false)
    {
        var text = b.Offen.ToString();
        b.Offen.Clear();
        if (string.IsNullOrWhiteSpace(text))
        {
            if (leer && b.Zeilen.Count > 0 && b.Zeilen[^1].T.Length > 0)
            {
                Dazu(b, new("", null, 0, _zitat > 0));
            }
            return;
        }
        for (var ab = 0; ab < text.Length; ab += Rohgrenzen.MaxZeilenlaenge)
        {
            Dazu(b, new(text[ab..Math.Min(text.Length, ab + Rohgrenzen.MaxZeilenlaenge)].TrimEnd(), null, 0, _zitat > 0));
        }
    }

    private void Dazu(Becken b, Rohzeile zeile)
    {
        if (_zeilen < Rohgrenzen.MaxZeilen)
        {
            _zeilen++;
            b.Zeilen.Add(zeile);
        }
    }
}
