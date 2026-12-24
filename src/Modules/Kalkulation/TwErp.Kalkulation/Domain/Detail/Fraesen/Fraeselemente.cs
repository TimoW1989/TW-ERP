using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Gemeinsame Parameter und Rechnungen der Fräselemente.</summary>
internal static class F
{
    public const string Fraesen = "Fräsen";
    public const string TeileJeZuschnitt = "Teile je Zuschnitt";
    public const string JeZuschnittFeld = "jeZuschnitt";

    public static Parameterdefinition JeZuschnitt { get; } = new(JeZuschnittFeld, "einmal für den ganzen Zuschnitt", null, Parametertyp.Schalter, 0m, 0m, 1m);

    public static Parameterdefinition Fraeser(decimal? standard, string? hinweis = null, decimal max = 500m) =>
        P.Mm("dFraeser", "Fräser-Ø", standard, max: max, optional: standard is null, hinweis: hinweis);

    public static Parameterdefinition Schlichten(string bezeichnung, decimal standard) =>
        P.Mm("aufmassSchlichten", bezeichnung, standard, min: 0m, max: 50m, hinweis: "0 = ohne Schlichten");

    public static IEnumerable<Parameterdefinition> Schnittwerte(bool ap = true, bool ae = true)
    {
        yield return new("vc", "vc", "m/min", Parametertyp.Zahl, null, 1m, 5000m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        yield return new("fz", "fz", "mm", Parametertyp.Zahl, null, 0.001m, 2m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        yield return new("z", "Zähne z", "Stk", Parametertyp.Ganzzahl, null, 1m, 50m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        if (ap)
        {
            yield return new("ap", "ap", "mm", Parametertyp.Zahl, null, 0.01m, 200m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        }
        if (ae)
        {
            yield return new("ae", "ae", "mm", Parametertyp.Zahl, null, 0.01m, 500m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        }
    }

    /// <summary>Teiler für Elemente, die einmal je Zuschnitt laufen.</summary>
    public static int Teiler(Elementrechnung r, bool einmal) => einmal ? Spannkopf.Teilung(r.Kopf).TeileJeZuschnitt : 1;

    public static Elementzeiten JeTeil(Elementrechnung r, decimal th, int schnitte, bool einmal) =>
        new(th, schnitte, Teiler: Teiler(r, einmal), Teilerart: TeileJeZuschnitt);

    /// <summary>Seitenwand schlichten: Weg je Umlauf, Umläufe nach der Schneidenlänge, Eingriff = Schlichtaufmaß.</summary>
    public static (decimal Th, int Umlaeufe) Wand(Elementrechnung r, decimal weg, decimal tiefe, decimal d, decimal aufmass, string wegtext)
    {
        var w = r.Fraeswerte("fraesen-schlichten", d, eingabeVorrang: false);
        var umlaeufe = r.Schlichtlagen(tiefe, d);
        var vf = r.Vorschubgeschwindigkeit(w, tiefe / umlaeufe, aufmass);
        return (r.Bahnzeit(weg, umlaeufe, vf, wegtext), umlaeufe);
    }
}

/// <summary>
/// Planfräsen im Zickzack entlang der langen Seite: je Zustellung ⌈Breite / ae⌉ Bahnen, jede mit Länge + Fräser-Ø + Anlauf/Überlauf
/// (der Fräser fährt an beiden Enden ganz frei), dazwischen seitlicher Versatz um ae. Schlichten ist eine weitere Zustellung.
/// </summary>
public sealed class Planfraesen : IBearbeitungselement
{
    public string Typ => "planfraesen";
    public string Kuerzel => "PF";
    public string Bezeichnung => "Planfräsen";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("laenge", "Länge", optional: true, hinweis: "leer = Rohteil L"),
        P.Mm("breite", "Breite", optional: true, hinweis: "leer = Rohteil B"),
        P.Mm("aufmass", "Abtrag", 1m, max: 500m),
        F.Schlichten("davon Schlichten", 0m),
        F.Fraeser(63m),
        P.Zuschlagsweg(5m),
        F.JeZuschnitt,
        .. F.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Planfräser Ø{Z(r.Wert("dFraeser"))}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var l = r.WertOderKopf("laenge", "Rohteil", Spannkopf.RohteilL);
        var b = r.WertOderKopf("breite", "Rohteil", Spannkopf.RohteilB);
        var a = r.Wert("aufmass");
        var s = Math.Min(r.Wert("aufmassSchlichten"), a);
        var d = r.Wert("dFraeser");
        var lz = r.Wert("lz");
        var w = r.Fraeswerte("planfraesen", d, schaftfraeser: false);
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        // Rohteilmaße meinen den ganzen Zuschnitt: Die Fläche entsteht einmal für alle Teile daraus.
        var ganz = r.Wert(F.JeZuschnittFeld) == 1m || (r.Optional("laenge") is null && r.Optional("breite") is null);
        if (!ganz && Spannkopf.Teilung(r.Kopf).TeileJeZuschnitt > 1 && (r.Optional("laenge") is null || r.Optional("breite") is null))
        {
            r.Warnung("Ein Maß vom Rohteil, eins von Hand: gerechnet je Teil. Läuft die Bahn über alle Teile, „einmal für den ganzen Zuschnitt“ wählen.", "breite");
        }
        var lang = Math.Max(l, b);
        var quer = Math.Min(l, b);
        var bahnen = (int)Math.Ceiling(quer / w.Ae);
        var weg = bahnen * (lang + d + lz) + (bahnen - 1) * w.Ae;
        r.Schritt($"Bahnen = ⌈Breite / ae⌉ = ⌈{Z(quer)} / {Z(w.Ae)}⌉ = {bahnen}, entlang {Z(lang)} mm");
        r.Schritt($"Weg je Zustellung = Bahnen · (Länge + Ø + lz) + (Bahnen − 1) · ae = {bahnen} · ({Z(lang)} + {Z(d)} + {Z(lz)}) + {bahnen - 1} · {Z(w.Ae)} = {Z(weg)} mm");
        var i = a - s > 0m ? r.Schnittzahl(a - s, w.Ap, "Zustellungen") : 0;
        var vf = r.Vorschubgeschwindigkeit(w, i > 0 ? (a - s) / i : s, Math.Min(w.Ae, quer));
        if (s > 0m)
        {
            i++;
            r.Schritt($"dazu 1 Zustellung Schlichten mit {Z(s)} mm: {i} Zustellungen");
        }
        return r.HatFehler ? new(0m, 0) : F.JeTeil(r, r.Bahnzeit(weg, i, vf, "Weg"), i, ganz);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bahn("laenge", "breite");
        grenzen.Tiefe("aufmass");
    }
}

/// <summary>
/// Schulter an einer offenen Kante: seitlich ⌈(Breite − Schlichtaufmaß) / ae⌉ und in der Tiefe ⌈Tiefe / ap⌉ Schnitte, jeder mit
/// Länge + Fräser-Ø + Anlauf/Überlauf; danach die Wand schlichten.
/// </summary>
public sealed class Schulterfraesen : IBearbeitungselement
{
    public string Typ => "schulterfraesen";
    public string Kuerzel => "SU";
    public string Bezeichnung => "Schulter/Absatz fräsen";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("laenge", "Länge", optional: true, hinweis: "leer = Fertigteil L, sonst Rohteil"),
        P.Mm("breite", "Breite seitlich"),
        P.Mm("tiefe", "Tiefe"),
        F.Schlichten("Schlichtaufmaß Wand", 0.2m),
        F.Fraeser(12m),
        P.Zuschlagsweg(5m),
        F.JeZuschnitt,
        .. F.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Schaftfräser Ø{Z(r.Wert("dFraeser"))}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var l = r.WertOderTeil("laenge", Spannkopf.TeilL, Spannkopf.RohteilL);
        var b = r.Wert("breite");
        var t = r.Wert("tiefe");
        var s = Math.Min(r.Wert("aufmassSchlichten"), b);
        var d = r.Wert("dFraeser");
        var lz = r.Wert("lz");
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        r.PruefeFraestiefe(t, d);
        var weg = l + d + lz;
        r.Schritt($"Weg je Schnitt = Länge + Ø + lz = {Z(l)} + {Z(d)} + {Z(lz)} = {Z(weg)} mm");
        var th = 0m;
        var schnitte = 0;
        if (b - s > 0m)
        {
            var w = r.Fraeswerte("umfangsfraesen", d);
            if (r.HatFehler)
            {
                return new(0m, 0);
            }
            var k = r.Schnittzahl(b - s, w.Ae, "seitlich");
            var i = r.Schnittzahl(t, w.Ap, "Tiefe");
            var vf = r.Vorschubgeschwindigkeit(w, t / i, (b - s) / k);
            schnitte = k * i;
            th = r.Bahnzeit(weg, schnitte, vf, "Weg");
        }
        if (s > 0m)
        {
            var (wand, umlaeufe) = F.Wand(r, weg, t, d, s, "Weg");
            th += wand;
            schnitte += umlaeufe;
        }
        return F.JeTeil(r, th, schnitte, r.Wert(F.JeZuschnittFeld) == 1m);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bahn("laenge", "breite");
        grenzen.Tiefe("tiefe");
    }
}

/// <summary>
/// Geschlossene Kontur: Die Mittelpunktbahn außen ist um π · Ø länger als die Kontur (gilt für jede geschlossene Außenkontur ohne
/// Einbuchtung), innen gilt die Konturlänge (Mittelpunktbahn ist kürzer, sichere Seite). Seitlich ⌈Aufmaß / ae⌉ und in der Tiefe
/// ⌈Tiefe / ap⌉ Umläufe; aus dem Vollen (Trennschnitt) ein Umlauf je Zustellung mit den Werten zum Nutfräsen und ae = Ø.
/// </summary>
public sealed class Konturfraesen : IBearbeitungselement
{
    /// <summary>Aufmaß ohne Eingabe und ohne Maße im Kopf.</summary>
    public const decimal StandardAufmass = 2m;

    public string Typ => "konturfraesen";
    public string Kuerzel => "KO";
    public string Bezeichnung => "Kontur fräsen";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("laenge", "Konturlänge", optional: true, max: 100_000m, hinweis: "leer = Umfang des Fertigteils"),
        P.Mm("tiefe", "Tiefe", optional: true, hinweis: "leer = Fertigteil H, sonst Rohteil"),
        P.Mm("aufmass", "Aufmaß seitlich", max: 500m, optional: true, hinweis: "leer = aus Rohteil und Fertigteil, sonst 2 mm"),
        F.Schlichten("Schlichtaufmaß Wand", 0.2m),
        F.Fraeser(12m),
        P.Zuschlagsweg(10m, "An- und Abfahrweg"),
        new("innen", "Innenkontur", null, Parametertyp.Schalter, 0m, 0m, 1m),
        new("trennschnitt", "aus dem Vollen (Trennschnitt)", null, Parametertyp.Schalter, 0m, 0m, 1m),
        F.JeZuschnitt,
        .. F.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Schaftfräser Ø{Z(r.Wert("dFraeser"))}";

    /// <summary>Eingabe, sonst größerer halber Unterschied zwischen Rohteil und Fertigteil (ein Teil je Zuschnitt), sonst 2 mm.</summary>
    private static decimal Aufmass(Elementrechnung r)
    {
        if (r.Optional("aufmass") is { } a)
        {
            return a;
        }
        var k = r.Kopf;
        if (r.Wert("innen") != 1m && Spannkopf.Teilung(k).TeileJeZuschnitt == 1
            && k.Wert(Spannkopf.RohteilL) is { } rl && k.Wert(Spannkopf.RohteilB) is { } rb && k.Wert(Spannkopf.TeilL) is { } tl && k.Wert(Spannkopf.TeilB) is { } tb
            && Math.Max(Math.Max(rl, rb) - Math.Max(tl, tb), Math.Min(rl, rb) - Math.Min(tl, tb)) / 2m is > 0m and var seite)
        {
            r.Schritt($"Aufmaß seitlich = größter halber Unterschied Rohteil − Fertigteil = {Z(seite)} mm");
            return seite;
        }
        r.Schritt($"Aufmaß seitlich = {Z(StandardAufmass)} mm (Standard)");
        return StandardAufmass;
    }

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var einmal = r.Wert(F.JeZuschnittFeld) == 1m;
        var u = r.LaengeOderUmfang("laenge");
        var t = r.WertOderTeil("tiefe", Spannkopf.TeilH, Spannkopf.RohteilH);
        var d = r.Wert("dFraeser");
        var lz = r.Wert("lz");
        var voll = r.Wert("trennschnitt") == 1m;
        var a = voll ? 0m : Aufmass(r);
        var s = voll ? r.Wert("aufmassSchlichten") : Math.Min(r.Wert("aufmassSchlichten"), a);
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        r.PruefeFraestiefe(t, d);
        var innen = r.Wert("innen") == 1m;
        var weg = innen ? u + lz : u + Detailrechner.Pi * d + lz;
        r.Schritt(innen
            ? $"Weg je Umlauf = Konturlänge + An-/Abfahren = {Z(u)} + {Z(lz)} = {Z(weg)} mm (innen: Mittelpunktbahn ist kürzer, sichere Seite)"
            : $"Weg je Umlauf = Konturlänge + π · Ø + An-/Abfahren = {Z(u)} + π · {Z(d)} + {Z(lz)} = {Z(weg)} mm");
        var th = 0m;
        var schnitte = 0;
        if (voll || a - s > 0m)
        {
            var w = r.Fraeswerte(voll ? "nutfraesen" : "umfangsfraesen", d);
            if (r.HatFehler)
            {
                return new(0m, 0);
            }
            var k = voll ? 1 : r.Schnittzahl(a - s, w.Ae, "seitlich");
            var i = r.Schnittzahl(t, w.Ap, "Tiefe");
            var vf = r.Vorschubgeschwindigkeit(w, t / i, voll ? d : (a - s) / k);
            schnitte = k * i;
            th = r.Bahnzeit(weg, schnitte, vf, "Weg");
            if (voll)
            {
                th += r.Eintauchzeit(t / i, i, vf);
            }
        }
        if (s > 0m)
        {
            var (wand, umlaeufe) = F.Wand(r, weg, t, d, s, "Weg");
            th += wand;
            schnitte += umlaeufe;
        }
        return F.JeTeil(r, th, schnitte, einmal);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Tiefe("tiefe");
    }
}

/// <summary>
/// Tasche, rechteckig oder rund: Schruppen über das Zeitspanvolumen th = V / Q mit Q = ae · ap · vf / 1000 (ap = Tiefe / Zustellungen),
/// je Zustellung Eintauchen auf der Rampe; Schlichten der Wand (Umfang je Umlauf) und des Bodens (Fläche mit 0,6 · Ø Bahnabstand).
/// </summary>
public sealed class Taschenfraesen(bool rund) : IBearbeitungselement
{
    /// <summary>Bahnabstand beim Schlichten des Bodens als Anteil vom Ø.</summary>
    public const decimal Bodenbahn = 0.6m;

    /// <summary>Vorschlag für den Fräser: höchstens dieser Anteil der Taschenbreite, damit er sich in der Tasche bewegen kann.</summary>
    public const decimal Fraeseranteil = 0.6m;

    public Taschenfraesen()
        : this(false)
    {
    }

    public string Typ => rund ? "kreistasche" : "tasche";
    public string Kuerzel => rund ? "KT" : "TA";
    public string Bezeichnung => rund ? "Kreistasche" : "Tasche rechteckig";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        .. rund ? new[] { P.Mm("d", "Ø") } : [P.Mm("laenge", "Länge"), P.Mm("breite", "Breite")],
        P.Mm("tiefe", "Tiefe"),
        F.Schlichten("Schlichtaufmaß Wand und Boden", 0.2m),
        F.Fraeser(null, "leer = passender bis Ø 20; Eckradius mindestens Ø / 2"),
        .. F.Schnittwerte(),
    ];

    private decimal Breite(Elementrechnung r) => rund ? r.Wert("d") : Math.Min(r.Wert("laenge"), r.Wert("breite"));

    private decimal? Durchmesser(Elementrechnung r) => r.Optional("dFraeser") ?? Normfraeser(Fraeseranteil * Breite(r));

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Schaftfräser Ø{Z(Durchmesser(r) ?? 0m)}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var l = rund ? r.Wert("d") : r.Wert("laenge");
        var b = rund ? l : r.Wert("breite");
        var t = r.Wert("tiefe");
        var s = Math.Min(r.Wert("aufmassSchlichten"), t);
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        var schmal = Math.Min(l, b);
        if (Durchmesser(r) is not { } d)
        {
            r.Fehler($"Kein üblicher Fräser passt in {Z(schmal)} mm Breite: Fräser-Ø eintragen.", "dFraeser");
            return new(0m, 0);
        }
        if (d > schmal - 2m * s)
        {
            r.Fehler($"Der Fräser Ø {Z(d)} mm passt nicht in die Tasche ({Z(schmal)} mm breit, je Seite {Z(s)} mm Schlichtaufmaß).", "dFraeser");
            return new(0m, 0);
        }
        if (r.Optional("dFraeser") is null)
        {
            r.Schritt($"Fräser-Ø {Z(d)} mm = größter üblicher bis {Z(Fraeseranteil)} · {Z(schmal)} mm");
        }
        r.PruefeFraestiefe(t, d);
        decimal Flaeche(decimal rand) => rund ? Detailrechner.Pi / 4m * (l - 2m * rand) * (l - 2m * rand) : (l - 2m * rand) * (b - 2m * rand);
        var th = 0m;
        var schnitte = 0;
        if (t - s > 0m)
        {
            var w = r.Fraeswerte("umfangsfraesen", d);
            if (r.HatFehler)
            {
                return new(0m, 0);
            }
            var v = Flaeche(s) * (t - s) / 1000m;
            r.Schritt(rund
                ? $"V = π / 4 · {Z(l - 2m * s)}² · {Z(t - s)} / 1000 = {Z(v)} cm³ (ohne Schlichtaufmaß)"
                : $"V = {Z(l - 2m * s)} · {Z(b - 2m * s)} · {Z(t - s)} / 1000 = {Z(v)} cm³ (ohne Schlichtaufmaß)");
            var i = r.Schnittzahl(t - s, w.Ap, "Zustellungen");
            var ap = (t - s) / i;
            var vf = r.Vorschubgeschwindigkeit(w, ap, w.Ae);
            var q = w.Ae * ap * vf / 1000m;
            th = v / q;
            r.Schritt($"th = V / Q = {Z(v)} / {Z(q, 1)} = {Z(th, 3)} min");
            th += r.Eintauchzeit(ap, i, vf);
            schnitte = i;
        }
        if (s > 0m)
        {
            var umfang = rund ? Detailrechner.Pi * l : 2m * (l + b);
            var (wand, umlaeufe) = F.Wand(r, umfang, t, d, s, $"Umfang {Z(umfang)} mm");
            var boden = r.Fraeswerte("fraesen-schlichten", d, eingabeVorrang: false);
            var ae = Bodenbahn * d;
            var vfBoden = r.Vorschubgeschwindigkeit(boden, s, ae);
            var thBoden = Flaeche(0m) / (ae * vfBoden);
            r.Schritt($"Boden: th = Fläche / (0,6 · Ø · vf) = {Z(Flaeche(0m), 1)} / ({Z(ae)} · {N(vfBoden)}) = {Z(thBoden, 3)} min");
            th += wand + thBoden;
            schnitte += umlaeufe + 1;
        }
        return new(th, schnitte);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        if (rund)
        {
            grenzen.Bohrung("d");
        }
        else
        {
            grenzen.Tasche("laenge", "breite");
        }
        grenzen.Tiefe("tiefe");
    }
}

/// <summary>
/// Nut: je Zustellung ⌈Breite / Ø⌉ Bahnen aus dem Vollen. Offen läuft die Bahn über Länge + Ø + Anlauf/Überlauf, geschlossen über
/// Länge − Ø mit Eintauchen auf der Rampe; auf Wunsch beide Flanken schlichten.
/// </summary>
public sealed class Nutfraesen : IBearbeitungselement
{
    public string Typ => "nutfraesen";
    public string Kuerzel => "NU";
    public string Bezeichnung => "Nut fräsen";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("laenge", "Länge", optional: true, hinweis: "leer = Fertigteil L, sonst Rohteil"),
        P.Mm("breite", "Breite", max: 500m),
        P.Mm("tiefe", "Tiefe"),
        F.Schlichten("Schlichtaufmaß je Flanke", 0m),
        F.Fraeser(null, "leer = größter passender bis Ø 20"),
        P.Zuschlagsweg(5m),
        new("geschlossen", "geschlossen (Langloch, Passfedernut)", null, Parametertyp.Schalter, 0m, 0m, 1m),
        .. F.Schnittwerte(ae: false),
    ];

    private static decimal? Durchmesser(Elementrechnung r) => r.Optional("dFraeser") ?? Normfraeser(r.Wert("breite") - 2m * r.Wert("aufmassSchlichten"));

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Schaftfräser Ø{Z(Durchmesser(r) ?? 0m)}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var l = r.WertOderTeil("laenge", Spannkopf.TeilL, Spannkopf.RohteilL);
        var b = r.Wert("breite");
        var t = r.Wert("tiefe");
        var s = r.Wert("aufmassSchlichten");
        var lz = r.Wert("lz");
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        var schrupp = b - 2m * s;
        if (Durchmesser(r) is not { } d)
        {
            r.Fehler($"Kein üblicher Fräser passt in {Z(schrupp)} mm Breite: Fräser-Ø eintragen.", "dFraeser");
            return new(0m, 0);
        }
        if (d > schrupp)
        {
            r.Fehler($"Der Fräser Ø {Z(d)} mm ist breiter als die Nut ({Z(schrupp)} mm ohne Schlichtaufmaß).", "dFraeser");
            return new(0m, 0);
        }
        var geschlossen = r.Wert("geschlossen") == 1m;
        if (geschlossen && l < d)
        {
            r.Fehler($"Die geschlossene Nut muss mindestens so lang sein wie der Fräser-Ø {Z(d)} mm.", "laenge");
            return new(0m, 0);
        }
        r.PruefeFraestiefe(t, d);
        var w = r.Fraeswerte("nutfraesen", d);
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        var weg = geschlossen ? l - d : l + d + lz;
        r.Schritt(geschlossen
            ? $"Weg je Bahn = Länge − Ø = {Z(l)} − {Z(d)} = {Z(weg)} mm"
            : $"Weg je Bahn = Länge + Ø + lz = {Z(l)} + {Z(d)} + {Z(lz)} = {Z(weg)} mm");
        var bahnen = (int)Math.Ceiling(schrupp / d);
        r.Schritt($"Bahnen = ⌈Breite / Ø⌉ = ⌈{Z(schrupp)} / {Z(d)}⌉ = {bahnen}");
        var i = r.Schnittzahl(t, w.Ap, "Tiefe");
        var vf = r.Vorschubgeschwindigkeit(w, t / i, d);
        var schnitte = bahnen * i;
        var th = r.Bahnzeit(weg, schnitte, vf, "Weg");
        if (geschlossen)
        {
            th += r.Eintauchzeit(t / i, i, vf);
        }
        if (s > 0m)
        {
            var (flanken, umlaeufe) = F.Wand(r, 2m * weg, t, d, s, "beide Flanken");
            th += flanken;
            schnitte += umlaeufe;
        }
        return new(th, schnitte);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bahn("laenge", "breite");
        grenzen.Tiefe("tiefe");
    }
}

/// <summary>Kanten fasen oder entgraten mit dem Fasenfräser: ein Umlauf mit Kantenlänge + Anlauf/Überlauf und Schlichtwerten.</summary>
public sealed class Kantenfase : IBearbeitungselement
{
    public string Typ => "kantenfase";
    public string Kuerzel => "FK";
    public string Bezeichnung => "Kanten fasen/entgraten";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("laenge", "Kantenlänge", optional: true, max: 100_000m, hinweis: "leer = Umfang des Fertigteils"),
        P.Mm("breite", "Fasenbreite", 0.5m, max: 20m),
        F.Fraeser(10m),
        P.Zuschlagsweg(5m),
        .. F.Schnittwerte(ap: false, ae: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Fasenfräser Ø{Z(r.Wert("dFraeser"))}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var l = r.LaengeOderUmfang("laenge");
        var c = r.Wert("breite");
        var d = r.Wert("dFraeser");
        var lz = r.Wert("lz");
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        var w = r.Fraeswerte("fraesen-schlichten", d);
        if (r.HatFehler)
        {
            return new(0m, 0);
        }
        var weg = l + lz;
        r.Schritt($"Weg = Kantenlänge + lz = {Z(l)} + {Z(lz)} = {Z(weg)} mm");
        var vf = r.Vorschubgeschwindigkeit(w, c, c);
        return new(r.Bahnzeit(weg, 1, vf, "Weg"), 1);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Tiefe("breite");
    }
}

/// <summary>
/// Anstellen (3+2 Achsen): Tisch oder Kopf schwenkt zwischen den Seiten, reine Nebenzeit. Alle Teile der Aufspannung werden in
/// derselben Lage bearbeitet, die Schwenkzeit verteilt sich darauf.
/// </summary>
public sealed class Anstellen : IBearbeitungselement
{
    public const string Schluessel = "anstellen";

    public string Typ => Schluessel;
    public string Kuerzel => "AN";
    public string Bezeichnung => "Anstellen (Schwenken)";
    public string Gruppe => F.Fraesen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        new(Elementkatalog.Anzahl, "Schwenkungen", "Stk", Parametertyp.Ganzzahl, 1m, 1m, 99m, Hinweis: "je Seite eine, dazu das Zurückschwenken"),
        new("zeit", "Zeit je Schwenkung", "s", Parametertyp.Zahl, null, 0m, 600m, true, "leer = Richtwert"),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => null;

    public Elementzeiten Berechne(Elementrechnung r)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Kopf.Gewaehlt(Fraestechnologie.Achsen) != Fraestechnologie.Angestellt)
        {
            r.Warnung("Im Kopf stehen 3 Achsen: Für angestellte Bearbeitung „3+2“ wählen.");
        }
        var anzahl = r.Wert(Elementkatalog.Anzahl);
        var zeit = r.Optional("zeit") ?? r.Richtwert(Fraestechnologie.Nebenzeiten, Spannkopf.Zeitspalte, Fraestechnologie.Schwenken);
        var tn = anzahl * zeit / 60m;
        r.Schritt($"tn = Schwenkungen · Zeit = {Z(anzahl)} · {Z(zeit, 1)} s = {Z(tn, 3)} min");
        return new(0m, 0, tn, Teiler: Spannkopf.Teilung(r.Kopf).Teile, Teilerart: "Teile je Aufspannung");
    }
}
