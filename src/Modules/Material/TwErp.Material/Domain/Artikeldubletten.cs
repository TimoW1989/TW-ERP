using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TwErp.Material.Domain;

/// <summary>Wie sicher zwei Artikel dasselbe Teil sind.</summary>
public enum Dublettenstufe
{
    /// <summary>Nur eine Warnung mit Begründung.</summary>
    Wahrscheinlich,

    /// <summary>Hält das Anlegen an: den vorhandenen verwenden oder mit Grund trotzdem anlegen.</summary>
    Sicher,
}

/// <summary>Merkmale, an denen sich Artikel vergleichen; unabhängig von Eingabe und Tabelle.</summary>
/// <param name="Werkstoff">Eindeutiger Schlüssel des Werkstoffs (nicht sein Name).</param>
/// <param name="Werkstoffnamen">Namen, unter denen er in einer Bezeichnung stehen kann.</param>
/// <param name="KgJeMeter">Metergewicht; unterscheidet Profile.</param>
/// <param name="Partner">Partnernummer des Kunden; fehlt sie einem der beiden, vergleicht sich <paramref name="Kunde"/>.</param>
/// <param name="Kunde">Kundenname in Vergleichsform (<see cref="Vorartikelregeln.Kundenschluessel"/>).</param>
public sealed record Artikelmerkmale(
    Artikelart Art, string? Vorlage, string Bezeichnung, Halbzeugform Form, Masse Masse, string? Werkstoff = null, IReadOnlyList<string>? Werkstoffnamen = null,
    string? Sorte = null, string? Farbe = null, Rezyklatart Rezyklat = Rezyklatart.Neuware, Oberflaeche? Oberflaeche = null, decimal? Endstaerke = null,
    decimal? KgJeMeter = null, decimal? DickentoleranzMm = null, Kantenausfuehrung? Kante = null, string? Hersteller = null, string? HerstellerTeilenummer = null,
    string? Zeichnungsnummer = null, string? Partner = null, string? Kunde = null, IReadOnlyList<string>? Indizes = null,
    string? Zustand = null, string? Ausfuehrung = null);

/// <summary>Ergebnis eines Vergleichs mit Begründung.</summary>
/// <param name="NeuerIndex">Dieselbe Zeichnung in einem anderen Stand: Der Artikel bekommt einen neuen Index.</param>
public sealed record Dublettenurteil(Dublettenstufe Stufe, string Grund, bool NeuerIndex = false);

/// <summary>
/// Ist das derselbe Artikel? Zwei Stufen, symmetrisch und unabhängig von der Schreibweise. Größen einer Reihe (M6×20 und M6×25,
/// Platte 10 und 12 mm) sind verschiedene Artikel: ein bekanntes, abweichendes Merkmal schließt den Treffer aus.
/// </summary>
public static class Artikeldubletten
{
    /// <summary>Stand der Schlüsselregel; wer sie ändert, zählt hoch, dann schreibt der nächste Start alle Schlüssel neu.</summary>
    public const int Regelstand = 1;

    public static Dublettenurteil? Vergleiche(Artikelmerkmale a, Artikelmerkmale b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        Dublettenurteil?[] urteile = [Zeichnung(a, b), Teilenummer(a, b), Merkmale(a, b), Name(a, b), MasseImNamen(a, b)];
        return urteile.OfType<Dublettenurteil>().OrderByDescending(u => u.Stufe).FirstOrDefault();
    }

    /// <summary>Teile und Baugruppen: Maße, Werkstoff und Name stehen auf der Zeichnung.</summary>
    private static bool IstTeil(Artikelart art) => art is Artikelart.Fertigteil or Artikelart.Baugruppe;

    private static bool HatMerkmale(Artikelart art) => art is Artikelart.Rohstoff or Artikelart.Halbzeug or Artikelart.Eigenhalbzeug or Artikelart.Standardzuschnitt;

    private static Dublettenurteil? Zeichnung(Artikelmerkmale a, Artikelmerkmale b)
    {
        if (!(IstTeil(a.Art) && IstTeil(b.Art)) && (a.Art != b.Art || Widerspruch(a, b)))
        {
            return null;
        }
        var kunde = Kunde(a, b);
        return Zeichnungsteile.Vergleiche(a.Zeichnungsnummer, a.Indizes ?? [], b.Zeichnungsnummer, b.Indizes ?? []) switch
        {
            Zeichnungsverhaeltnis.Gleich => kunde switch
            {
                Kundenverhaeltnis.Gleich => new(Dublettenstufe.Sicher, "gleiche Zeichnung beim selben Kunden"),
                Kundenverhaeltnis.BeideOhne => new(Dublettenstufe.Sicher, "gleiche Zeichnung ohne Kunde"),
                Kundenverhaeltnis.EinerOhne => new(Dublettenstufe.Wahrscheinlich, "gleiche Zeichnung, nur bei einem steht der Kunde"),
                _ => new(Dublettenstufe.Wahrscheinlich, "gleiche Zeichnungsnummer bei einem anderen Kunden"),
            },
            // Bei verschiedenen Kunden ist eine nur ähnliche Nummer Zufall.
            _ when kunde == Kundenverhaeltnis.Verschieden => null,
            Zeichnungsverhaeltnis.AndereTrennzeichen => new(Dublettenstufe.Wahrscheinlich, "gleiche Zeichnungsnummer mit anderen Trennzeichen"),
            Zeichnungsverhaeltnis.AndererIndex => new(Dublettenstufe.Wahrscheinlich, "gleiche Zeichnung mit anderem Index", NeuerIndex: true),
            _ => null,
        };
    }

    private static Dublettenurteil? Teilenummer(Artikelmerkmale a, Artikelmerkmale b)
    {
        if (Namensvergleich.Teilenummer(a.HerstellerTeilenummer, true) is not { } nummer || nummer != Namensvergleich.Teilenummer(b.HerstellerTeilenummer, true) || Hersteller(a, b) == false)
        {
            return null;
        }
        return Namensvergleich.Teilenummer(a.HerstellerTeilenummer) != Namensvergleich.Teilenummer(b.HerstellerTeilenummer) ? new(Dublettenstufe.Wahrscheinlich, "gleiche Hersteller-Teilenummer mit anderen Trennzeichen")
            : a.Art != b.Art ? new(Dublettenstufe.Wahrscheinlich, "gleiche Hersteller-Teilenummer in einer anderen Artikelart")
            : HatMerkmale(a.Art) && Widerspruch(a, b) ? new(Dublettenstufe.Wahrscheinlich, "gleiche Hersteller-Teilenummer, aber andere Merkmale")
            : new(Dublettenstufe.Sicher, Hersteller(a, b) == true ? "gleicher Hersteller und gleiche Teilenummer" : "gleiche Hersteller-Teilenummer");
    }

    private static Dublettenurteil? Merkmale(Artikelmerkmale a, Artikelmerkmale b)
    {
        if (a.Art != b.Art || !Vergleichbar(a) || !Vergleichbar(b) || AndereAusfuehrung(a, b) || VerschiedeneTeilenummer(a, b) || VerschiedeneZeichnung(a, b))
        {
            return null;
        }
        var (x, y) = (Halbzeuggeometrie.Normieren(a.Form, a.Masse), Halbzeuggeometrie.Normieren(b.Form, b.Masse));
        if (a.Form != b.Form || a.Werkstoff != b.Werkstoff || !StehtImNamen(a.Sorte, b.Sorte) || !StehtImNamen(a.Farbe, b.Farbe) || a.Rezyklat != b.Rezyklat || a.Oberflaeche != b.Oberflaeche
            || a.Endstaerke != b.Endstaerke || (a.Form == Halbzeugform.Profil && a.KgJeMeter != b.KgJeMeter) || Sortiert(a.Form, x) != Sortiert(b.Form, y)
            || Anders(S(a.Zustand), S(b.Zustand)) || Anders(S(a.Ausfuehrung), S(b.Ausfuehrung)))
        {
            return null;
        }
        if (S(a.Sorte) != S(b.Sorte) || S(a.Farbe) != S(b.Farbe))
        {
            return new(Dublettenstufe.Wahrscheinlich, "gleicher Werkstoff, gleiche Maße, Sorte oder Farbe stehen bei einem nur in der Bezeichnung");
        }
        var mitSorte = S(a.Sorte).Length > 0 || S(a.Farbe).Length > 0;
        if (Voll(a.Form, x) != Voll(b.Form, y))
        {
            return new(Dublettenstufe.Wahrscheinlich, $"gleicher Werkstoff{(mitSorte ? ", gleiche Sorte und Farbe" : "")}, {(a.Form is Halbzeugform.Platte or Halbzeugform.Blech ? "Länge und Breite" : "Breite und Höhe")} vertauscht");
        }
        var grund = x == new Masse() ? mitSorte ? "gleicher Werkstoff, gleiche Sorte und Farbe" : "gleicher Werkstoff"
            : mitSorte ? "gleicher Werkstoff, gleiche Sorte, Farbe, Oberfläche und Maße" : "gleicher Werkstoff, gleiche Maße";
        return a.Form is Halbzeugform.Granulat or Halbzeugform.Pulver && !mitSorte ? new(Dublettenstufe.Wahrscheinlich, grund + ", keine Sorte angegeben")
            : a.Form == Halbzeugform.Profil && a.KgJeMeter is null ? new(Dublettenstufe.Wahrscheinlich, grund + ", kein Metergewicht")
            : AndereNummer(a, b) ? new(Dublettenstufe.Wahrscheinlich, grund + ", aber andere Hersteller-Teilenummer")
            : Kunde(a, b) == Kundenverhaeltnis.Verschieden ? new(Dublettenstufe.Wahrscheinlich, grund + ", aber anderer Kunde")
            : new(Dublettenstufe.Sicher, grund);

        // Gleich, oder das Feld ist bei einem leer und der Wert steht dort im Namen („Platte PA 6 schwarz“ ohne Farbe).
        bool StehtImNamen(string? x, string? y) => S(x) == S(y)
            || (S(x).Length == 0 && Namensvergleich.Enthaelt(a.Bezeichnung, y)) || (S(y).Length == 0 && Namensvergleich.Enthaelt(b.Bezeichnung, x));
    }

    private static Dublettenurteil? Name(Artikelmerkmale a, Artikelmerkmale b)
    {
        if (a.Art != b.Art || VerschiedeneTeilenummer(a, b) || !Namensvergleich.Schluessel(a.Bezeichnung).Intersect(Namensvergleich.Schluessel(b.Bezeichnung)).Any())
        {
            return null;
        }
        if (IstTeil(a.Art) && (BeideMitZeichnung(a, b) || Kunde(a, b) == Kundenverhaeltnis.Verschieden || !Namensvergleich.Aussagekraeftig(a.Bezeichnung) || !Namensvergleich.Aussagekraeftig(b.Bezeichnung)))
        {
            return null;
        }
        if (Widerspruch(a, b) || VerschiedeneZeichnung(a, b))
        {
            return null;
        }
        return new(Dublettenstufe.Wahrscheinlich, string.Equals(a.Bezeichnung.Trim(), b.Bezeichnung.Trim(), StringComparison.Ordinal) ? "gleiche Bezeichnung" : "gleiche Bezeichnung in anderer Schreibweise");
    }

    /// <summary>„Rundstahl Ø 40 C45“ als Handelsware oder Profil neben der Stange Ø 40 aus C45: die Maße stehen nur im Namen.</summary>
    private static Dublettenurteil? MasseImNamen(Artikelmerkmale a, Artikelmerkmale b)
    {
        var (mit, ohne) = (StrukturierteMasse(a), StrukturierteMasse(b)) switch
        {
            ({ Count: > 0 }, { Count: 0 }) => (a, b),
            ({ Count: 0 }, { Count: > 0 }) => (b, a),
            _ => (null, null),
        };
        if (mit is null || ohne is null || IstTeil(ohne.Art) || VerschiedeneTeilenummer(a, b)
            || (mit.Werkstoff is not null && ohne.Werkstoff is not null && mit.Werkstoff != ohne.Werkstoff) || Anders(S(mit.Sorte), S(ohne.Sorte)) || Anders(S(mit.Farbe), S(ohne.Farbe)))
        {
            return null;
        }
        var formen = Formwoerter(ohne.Bezeichnung);
        if (!formen.Contains(mit.Form) || !Namensvergleich.Masse(ohne.Bezeichnung).SequenceEqual(StrukturierteMasse(mit)))
        {
            return null;
        }
        return mit.Werkstoff is not null && (mit.Werkstoff == ohne.Werkstoff || (mit.Werkstoffnamen ?? []).Any(w => Namensvergleich.Enthaelt(ohne.Bezeichnung, w)))
            ? new(Dublettenstufe.Wahrscheinlich, "gleicher Werkstoff, die Maße stehen nur in der Bezeichnung")
            : null;
    }

    /// <summary>
    /// Schlüssel, unter denen ein Artikel gespeichert wird. Jeder Treffer von <see cref="Vergleiche"/> teilt mindestens einen davon
    /// mit <see cref="Suchschluessel"/> des anderen; die Suche liest so nur wenige Zeilen aus dem Index.
    /// </summary>
    public static IReadOnlyList<string> Speicherschluessel(Artikelmerkmale m) => Schluessel(m, suche: false);

    /// <summary>Schlüssel, mit denen zu einem Artikel die möglichen Dubletten gesucht werden.</summary>
    public static IReadOnlyList<string> Suchschluessel(Artikelmerkmale m) => Schluessel(m, suche: true);

    private static List<string> Schluessel(Artikelmerkmale m, bool suche)
    {
        ArgumentNullException.ThrowIfNull(m);
        var s = new HashSet<string>(StringComparer.Ordinal);
        if (Zeichnungsteile.Aus(m.Zeichnungsnummer) is { } z)
        {
            s.Add("Z:" + z.Voll);
            if (z.Stamm is not null)
            {
                s.Add("Z:" + z.Stamm);
            }
            // Blätter „-01“ … „-99“ sollen sich nicht gegenseitig vorschlagen: eigener Schlüssel nur für die Richtung zum Stamm.
            if (z.Zahlstamm is not null)
            {
                s.Add((suche ? "Z:" : "ZN:") + z.Zahlstamm);
            }
            if (suche)
            {
                s.Add("ZN:" + z.Voll);
            }
        }
        if (Namensvergleich.Teilenummer(m.HerstellerTeilenummer, true) is { } nummer)
        {
            s.Add("H:" + nummer);
        }
        if (Vergleichbar(m))
        {
            s.Add("M:" + Merkmalsschluessel(m));
        }
        var teil = IstTeil(m.Art);
        if (!teil || Namensvergleich.Aussagekraeftig(m.Bezeichnung))
        {
            // Teile mit Zeichnung heißen oft gleich; ihr Name zählt nur gegen ein Teil ohne Zeichnung.
            var mitZeichnung = teil && Vorartikelregeln.Zeichnungsschluessel(m.Zeichnungsnummer) is not null;
            foreach (var name in Namensvergleich.Schluessel(m.Bezeichnung))
            {
                var ziffer = Artikelarten.Ziffer(m.Art).ToString(CultureInfo.InvariantCulture);
                if (suche || !mitZeichnung)
                {
                    s.Add($"N{ziffer}:{name}");
                }
                if (teil && (suche ? !mitZeichnung : mitZeichnung))
                {
                    s.Add($"NZ{ziffer}:{name}");
                }
            }
        }
        var masse = StrukturierteMasse(m);
        if (masse.Count > 0)
        {
            s.Add($"{(suche ? "DN" : "DS")}:{Form(m.Form)}{Zahlen(masse)}");
        }
        else if (!teil && Namensvergleich.Masse(m.Bezeichnung) is { Count: > 0 } imNamen)
        {
            foreach (var form in Formwoerter(m.Bezeichnung))
            {
                s.Add($"{(suche ? "DS" : "DN")}:{Form(form)}{Zahlen(imNamen)}");
            }
        }
        return [.. s.Order(StringComparer.Ordinal)];

        static string Form(Halbzeugform f) => ((int)f).ToString(CultureInfo.InvariantCulture) + "|";
        static string Zahlen(IEnumerable<decimal> z) => string.Join('x', z.Select(d => Zahl(d)));
    }

    /// <summary>
    /// Schlüssel, die zwei gleichzeitige Anlagen derselben Sache gemeinsam haben: Jeder sichere Treffer teilt einen. Sie werden vor
    /// der letzten Prüfung gesperrt.
    /// </summary>
    public static IReadOnlyList<string> Sperrschluessel(Artikelmerkmale m) =>
        [.. Speicherschluessel(m).Where(k => k.StartsWith("Z:", StringComparison.Ordinal) || k.StartsWith("H:", StringComparison.Ordinal) || k.StartsWith("M:", StringComparison.Ordinal))];

    /// <summary>
    /// Abdruck der verglichenen Merkmale. „Kein Duplikat“ gilt, solange beide Abdrücke dieselben sind. Die Zuordnung zur
    /// Partnernummer und ein neuer Index ändern ihn nicht.
    /// </summary>
    public static string Abdruck(Artikelmerkmale m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var masse = Halbzeuggeometrie.Normieren(m.Form, m.Masse);
        string?[] werte =
        [
            m.Art.ToString(), m.Form.ToString(), string.Join(' ', Namensvergleich.Woerter(m.Bezeichnung)), Voll(m.Form, masse), m.Werkstoff, S(m.Sorte), S(m.Farbe), m.Rezyklat.ToString(),
            m.Oberflaeche?.ToString(), Zahl(m.Endstaerke), Zahl(m.KgJeMeter), Zahl(m.DickentoleranzMm), m.Kante?.ToString(), Namensvergleich.Hersteller(m.Hersteller),
            Namensvergleich.Teilenummer(m.HerstellerTeilenummer), Vorartikelregeln.Zeichnungsschluessel(m.Zeichnungsnummer), Namensvergleich.Teilenummer(m.Zeichnungsnummer), m.Kunde,
        ];
        // Später dazugekommene Merkmale nur mit Wert: Der Abdruck bisheriger Artikel und damit „Kein Duplikat“ bleibt gültig.
        if (S(m.Zustand).Length + S(m.Ausfuehrung).Length > 0)
        {
            werte = [.. werte, S(m.Zustand), S(m.Ausfuehrung)];
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001F', werte))))[..32];
    }

    private enum Kundenverhaeltnis
    {
        BeideOhne,
        Gleich,
        EinerOhne,
        Verschieden,
    }

    /// <summary>Nennen beide einen Kunden, und ist es derselbe?</summary>
    public static bool GleicherKunde(Artikelmerkmale a, Artikelmerkmale b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Kunde(a, b) == Kundenverhaeltnis.Gleich;
    }

    private static Kundenverhaeltnis Kunde(Artikelmerkmale a, Artikelmerkmale b)
    {
        var (mitA, mitB) = (a.Partner is not null || a.Kunde is not null, b.Partner is not null || b.Kunde is not null);
        return !mitA && !mitB ? Kundenverhaeltnis.BeideOhne
            : !mitA || !mitB ? Kundenverhaeltnis.EinerOhne
            : (a.Partner is not null && b.Partner is not null ? a.Partner == b.Partner : a.Kunde == b.Kunde) ? Kundenverhaeltnis.Gleich
            : Kundenverhaeltnis.Verschieden;
    }

    /// <summary>true = gleich, false = verschieden, null = mindestens einer unbekannt.</summary>
    private static bool? Hersteller(Artikelmerkmale a, Artikelmerkmale b) =>
        Namensvergleich.Hersteller(a.Hersteller) is { } x && Namensvergleich.Hersteller(b.Hersteller) is { } y ? x == y : null;

    private static bool AndereNummer(Artikelmerkmale a, Artikelmerkmale b) =>
        Namensvergleich.Teilenummer(a.HerstellerTeilenummer, true) is { } x && Namensvergleich.Teilenummer(b.HerstellerTeilenummer, true) is { } y && x != y;

    /// <summary>Derselbe Hersteller führt zwei Nummern: sicher zwei Artikel.</summary>
    private static bool VerschiedeneTeilenummer(Artikelmerkmale a, Artikelmerkmale b) => Hersteller(a, b) == true && AndereNummer(a, b);

    private static bool BeideMitZeichnung(Artikelmerkmale a, Artikelmerkmale b) =>
        Vorartikelregeln.Zeichnungsschluessel(a.Zeichnungsnummer) is not null && Vorartikelregeln.Zeichnungsschluessel(b.Zeichnungsnummer) is not null;

    private static bool VerschiedeneZeichnung(Artikelmerkmale a, Artikelmerkmale b) => BeideMitZeichnung(a, b)
        && Zeichnungsteile.Vergleiche(a.Zeichnungsnummer, a.Indizes ?? [], b.Zeichnungsnummer, b.Indizes ?? []) == Zeichnungsverhaeltnis.Verschieden;

    private static bool AndereAusfuehrung(Artikelmerkmale a, Artikelmerkmale b) =>
        a.Art == Artikelart.Standardzuschnitt && (a.Kante != b.Kante || a.DickentoleranzMm != b.DickentoleranzMm);

    /// <summary>Reichen die Merkmale für einen Vergleich? Werkstoff (oder Farbe beim Rohstoff) und alle Pflichtmaße der Form.</summary>
    private static bool Vergleichbar(Artikelmerkmale m) =>
        HatMerkmale(m.Art) && (m.Werkstoff is not null || (m.Art == Artikelart.Rohstoff && S(m.Farbe).Length > 0))
        && Halbzeuggeometrie.Pruefe(m.Form, Halbzeuggeometrie.Normieren(m.Form, m.Masse)).Count == 0
        && (m.Art != Artikelart.Standardzuschnitt || m.Masse is { Laenge: not null, Breite: not null });

    /// <summary>Widersprechen sich bekannte Merkmale? Ein fehlender Wert widerspricht nicht.</summary>
    private static bool Widerspruch(Artikelmerkmale a, Artikelmerkmale b)
    {
        if (Anders(a.Werkstoff ?? "", b.Werkstoff ?? "") || Anders(S(a.Sorte), S(b.Sorte)) || Anders(S(a.Farbe), S(b.Farbe)))
        {
            return true;
        }
        if (!HatMerkmale(a.Art) || !HatMerkmale(b.Art))
        {
            return false;
        }
        return a.Form != b.Form || a.Rezyklat != b.Rezyklat || Verschieden(a.Endstaerke, b.Endstaerke) || Verschieden(a.KgJeMeter, b.KgJeMeter) || (a.Oberflaeche is not null && b.Oberflaeche is not null && a.Oberflaeche != b.Oberflaeche)
            || Anders(S(a.Zustand), S(b.Zustand)) || Anders(S(a.Ausfuehrung), S(b.Ausfuehrung)) || AndereAusfuehrung(a, b) || !MassePassen(a, b);

        static bool Verschieden(decimal? x, decimal? y) => x is not null && y is not null && x != y;
    }

    /// <summary>Gleiche Maße, soweit beide sie nennen (auch vertauscht).</summary>
    private static bool MassePassen(Artikelmerkmale a, Artikelmerkmale b)
    {
        static decimal?[] W(Artikelmerkmale m)
        {
            var x = Halbzeuggeometrie.Normieren(m.Form, m.Masse);
            return [x.Mass1, x.Mass2, x.Mass3, x.Laenge, x.Breite];
        }
        var (x, y) = (W(a), W(b));
        return x.Zip(y).All(p => p.First is null || p.Second is null || p.First == p.Second)
            || Sortiert(a.Form, Halbzeuggeometrie.Normieren(a.Form, a.Masse)) == Sortiert(b.Form, Halbzeuggeometrie.Normieren(b.Form, b.Masse));
    }

    private static bool Anders(string a, string b) => a.Length > 0 && b.Length > 0 && a != b;

    private static string S(string? sorte) => Sortenregeln.Schluessel(sorte);

    /// <summary>Ohne Sorte und Farbe: Sie können bei einem der beiden nur im Namen stehen.</summary>
    private static string Merkmalsschluessel(Artikelmerkmale m) => string.Join('|', Artikelarten.Ziffer(m.Art), (int)m.Form, m.Werkstoff,
        (int)m.Rezyklat, m.Oberflaeche is { } o ? (int)o : null, Zahl(m.Endstaerke), Sortiert(m.Form, Halbzeuggeometrie.Normieren(m.Form, m.Masse)));

    /// <summary>Maße in fester Reihenfolge; das leere H der Vierkantstange heißt quadratisch.</summary>
    private static string Voll(Halbzeugform form, Masse m) =>
        string.Join('x', new[] { m.Mass1, form == Halbzeugform.StangeVierkant ? m.Mass2 ?? m.Mass1 : m.Mass2, m.Mass3, m.Laenge, m.Breite }.Select(Zahl));

    /// <summary>
    /// Wie <see cref="Voll"/>, gleichwertige Maße der Größe nach: Länge/Breite von Platte und Blech, Breite/Höhe eines Querschnitts.
    /// Dicke der Platte und Wanddicke tauschen nie.
    /// </summary>
    private static string Sortiert(Halbzeugform form, Masse m)
    {
        if (form is Halbzeugform.Platte or Halbzeugform.Blech && m is { Laenge: { } l, Breite: { } b })
        {
            m = m with { Laenge = Math.Max(l, b), Breite = Math.Min(l, b) };
        }
        else if (form is Halbzeugform.Flach or Halbzeugform.StangeVierkant or Halbzeugform.RohrRechteck && m is { Mass1: { } x, Mass2: { } y })
        {
            m = m with { Mass1 = Math.Max(x, y), Mass2 = Math.Min(x, y) };
        }
        return Voll(form, m);
    }

    /// <summary>Maße aus den Feldern, aufsteigend; leer, wenn die Form keine hat.</summary>
    private static List<decimal> StrukturierteMasse(Artikelmerkmale m)
    {
        if (!HatMerkmale(m.Art) || m.Form is Halbzeugform.Profil)
        {
            return [];
        }
        var x = Halbzeuggeometrie.Normieren(m.Form, m.Masse);
        decimal?[] werte = [m.Endstaerke ?? x.Mass1, x.Mass2, x.Mass3, x.Laenge, x.Breite];
        return [.. werte.OfType<decimal>().Order()];
    }

    private static readonly (string Wort, Halbzeugform[] Formen)[] Formworte =
    [
        ("rundrohr", [Halbzeugform.Rohr]), ("vierkantrohr", [Halbzeugform.RohrRechteck]), ("rechteckrohr", [Halbzeugform.RohrRechteck]), ("rohr", [Halbzeugform.Rohr, Halbzeugform.RohrRechteck]),
        ("rund", [Halbzeugform.StangeRund]), ("sechskant", [Halbzeugform.StangeSechskant]), ("vierkant", [Halbzeugform.StangeVierkant]), ("flach", [Halbzeugform.Flach]),
        ("blech", [Halbzeugform.Blech]), ("tafel", [Halbzeugform.Blech, Halbzeugform.Platte]), ("platte", [Halbzeugform.Platte]), ("zuschnitt", [Halbzeugform.Platte, Halbzeugform.Blech]),
    ];

    /// <summary>Halbzeugformen, die ein Name nennt („Rundstahl“, „Flach 40x10“). Schrauben, Muttern und andere Normteile sind kein Halbzeug.</summary>
    private static Halbzeugform[] Formwoerter(string? name)
    {
        var worte = Namensvergleich.Woerter(name);
        if (worte.Any(w => w.Contains("schraube", StringComparison.Ordinal) || w.Contains("mutter", StringComparison.Ordinal) || w.StartsWith("din", StringComparison.Ordinal) || w.StartsWith("iso", StringComparison.Ordinal)))
        {
            return [];
        }
        return Formworte.Where(f => worte.Any(w => w.Contains(f.Wort, StringComparison.Ordinal))).Select(f => f.Formen).FirstOrDefault() ?? [];
    }

    private static string Zahl(decimal? d) => d is { } x ? x.ToString("0.#########", CultureInfo.InvariantCulture) : "";
}
