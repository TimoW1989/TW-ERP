using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Gemeinsame Parameter der Elementtypen.</summary>
internal static class P
{
    public const string Drehen = "Drehen";
    public const string BohrenGewinde = "Bohren/Gewinde";
    public const string Planzeit = "Planzeit";

    public static Parameterdefinition Mm(string name, string bezeichnung, decimal? standard = null, decimal min = 0.01m, decimal max = 5000m, bool optional = false, string? hinweis = null) =>
        new(name, bezeichnung, "mm", Parametertyp.Zahl, standard, min, max, optional, hinweis);

    public static Parameterdefinition Anzahl(decimal standard = 1m) =>
        new("anzahl", "Anzahl", "Stk", Parametertyp.Ganzzahl, standard, 1m, 999m);

    public static Parameterdefinition Zuschlagsweg(decimal standard, string bezeichnung = "Anlauf + Überlauf") =>
        new("lz", bezeichnung, "mm", Parametertyp.Zahl, standard, 0m, 100m);

    public static IEnumerable<Parameterdefinition> Schnittwerte(bool f = true, bool ap = true)
    {
        yield return new("vc", "vc", "m/min", Parametertyp.Zahl, null, 1m, 2000m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        if (f)
        {
            yield return new("f", "f", "mm", Parametertyp.Zahl, null, 0.005m, 5m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        }
        if (ap)
        {
            yield return new("ap", "ap", "mm", Parametertyp.Zahl, null, 0.01m, 50m, true, "leer = Schnittwerttabelle", "Schnittwerte");
        }
    }

    /// <summary>Metrisches ISO-Regelgewinde: Steigung zum Nenn-Ø (M3–M48).</summary>
    public static decimal? Regelsteigung(decimal d) => d switch
    {
        3m => 0.5m,
        4m => 0.7m,
        5m => 0.8m,
        6m => 1m,
        8m => 1.25m,
        10m => 1.5m,
        12m => 1.75m,
        14m or 16m => 2m,
        18m or 20m or 22m => 2.5m,
        24m or 27m => 3m,
        30m or 33m => 3.5m,
        36m or 39m => 4m,
        42m or 45m => 4.5m,
        48m => 5m,
        _ => null,
    };

    /// <summary>Steigung aus der Eingabe, sonst Regelgewinde; sonst Fehler.</summary>
    public static decimal Steigung(Elementrechnung r, decimal d)
    {
        if (r.Optional("steigung") is { } p)
        {
            return p;
        }
        if (Regelsteigung(d) is { } regel)
        {
            r.Schritt($"P = {Z(regel)} mm (Regelgewinde M{Z(d)})");
            return regel;
        }
        if (d <= 0m)
        {
            // Nenn-Ø fehlt (schon gemeldet).
            return 1m;
        }
        r.Fehler($"Steigung fehlt (kein Regelgewinde zu Ø {Z(d)} mm).", "steigung");
        return 1m;
    }
}

/// <summary>Plandrehen: Stirnfläche von Ø außen bis Ø innen, Schruppen in Schnitten zu ap plus ein Schlichtschnitt.</summary>
public sealed class Plandrehen : IBearbeitungselement
{
    public string Typ => "plandrehen";
    public string Kuerzel => "PD";
    public string Bezeichnung => "Plandrehen";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("dAussen", "Ø außen", optional: true, hinweis: "leer = Ausgangs-Ø"),
        P.Mm("dInnen", "Ø innen", 0m, min: 0m),
        P.Mm("aufmass", "Planaufmaß", 1m),
        P.Mm("aufmassSchlichten", "davon Schlichten", 0.2m, min: 0m, hinweis: "0 = ohne Schlichtschnitt"),
        P.Zuschlagsweg(2m),
        .. P.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => "Außendrehmeißel";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var da = r.DurchmesserOderRohteil("dAussen");
        var di = r.Wert("dInnen");
        var a = r.Wert("aufmass");
        var aS = Math.Min(r.Wert("aufmassSchlichten"), a);
        var lz = r.Wert("lz");
        if (di >= da)
        {
            r.Fehler("Ø innen muss kleiner als Ø außen sein.", "dInnen");
            return new(0m, 0);
        }
        r.Schritt($"Planweg = (Ø außen − Ø innen) / 2 = ({Z(da)} − {Z(di)}) / 2 = {Z((da - di) / 2m)} mm, Anlauf lz {Z(lz)} mm");
        var th = 0m;
        var schnitte = 0;
        if (a - aS > 0m)
        {
            var s = r.Schnittwerte("schruppen");
            var i = r.Schnittzahl(a - aS, s.Ap ?? 1m, "Schruppen");
            th += r.PlanHauptzeit(s.Vc, s.F ?? 0m, i, da, di, lz);
            r.Leistung(s.Vc, s.F ?? 0m, (a - aS) / i);
            schnitte += i;
        }
        if (aS > 0m)
        {
            var s = r.Schnittwerte("schlichten", eingabeVorrang: false);
            th += r.PlanHauptzeit(s.Vc, s.F ?? 0m, 1, da, di, lz);
            schnitte++;
        }
        return new(th, schnitte);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Aussen("dAussen", weg: true);
    }
}

/// <summary>Längsdrehen/Absatz: von Ø von auf Ø bis über die Länge; Schnittzahl aus Aufmaß und ap.</summary>
public sealed class Laengsdrehen : IBearbeitungselement
{
    public string Typ => "laengsdrehen";
    public string Kuerzel => "LD";
    public string Bezeichnung => "Längsdrehen/Absatz";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("dVon", "Ø von", optional: true, hinweis: "leer = Ausgangs-Ø"),
        P.Mm("dBis", "Ø bis"),
        P.Mm("laenge", "Länge"),
        P.Mm("aufmassSchlichten", "Schlichtaufmaß radial", 0.2m, min: 0m, hinweis: "0 = ohne Schlichtschnitt"),
        P.Zuschlagsweg(2m),
        .. P.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => "Außendrehmeißel";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var dv = r.DurchmesserOderRohteil("dVon");
        var db = r.Wert("dBis");
        var l = r.Wert("laenge");
        var lz = r.Wert("lz");
        if (db >= dv)
        {
            r.Fehler("Ø bis muss kleiner als Ø von sein.", "dBis");
            return new(0m, 0);
        }
        var zRad = (dv - db) / 2m;
        var aS = Math.Min(r.Wert("aufmassSchlichten"), zRad);
        var weg = l + lz;
        r.Schritt($"Aufmaß radial = (Ø von − Ø bis) / 2 = ({Z(dv)} − {Z(db)}) / 2 = {Z(zRad)} mm; Weg L + lz = {Z(l)} + {Z(lz)} = {Z(weg)} mm");
        var dmSchrupp = (dv + db + 2m * aS) / 2m;
        return Drehschnitte.SchruppenUndSchlichten(r, weg, dmSchrupp, db, zRad - aS, aS, "(L + lz)");
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Aussen("dVon", weg: true);
        grenzen.Drehlaenge("laenge");
    }
}

/// <summary>
/// Ausdrehen (Innenlängsdrehen) mit der Bohrstange: von Ø vorgebohrt auf Ø fertig über die Länge, Schruppen in Schnitten zu ap
/// plus ein Schlichtschnitt. Gleiche Schnittwerte wie außen; bei langer Auskragung warnt es (Schnittwerte am Element senken).
/// </summary>
public sealed class Ausdrehen : IBearbeitungselement
{
    /// <summary>Ab dieser Auskragung L/D schwingt eine Stahl-Bohrstange; Hartmetall-Schaft oder gedämpfte Stange nötig.</summary>
    public const decimal MaxAuskragung = 4m;

    public string Typ => "ausdrehen";
    public string Kuerzel => "AD";
    public string Bezeichnung => "Ausdrehen (innen längs)";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("dVon", "Ø vorgebohrt"),
        P.Mm("dBis", "Ø fertig"),
        P.Mm("laenge", "Länge"),
        P.Mm("aufmassSchlichten", "Schlichtaufmaß radial", 0.2m, min: 0m, hinweis: "0 = ohne Schlichtschnitt"),
        P.Zuschlagsweg(2m),
        .. P.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => "Bohrstange";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var dv = r.Wert("dVon");
        var db = r.Wert("dBis");
        var l = r.Wert("laenge");
        var lz = r.Wert("lz");
        if (db <= dv)
        {
            r.Fehler("Ø fertig muss größer als Ø vorgebohrt sein.", "dBis");
            return new(0m, 0);
        }
        if (r.AusgangsdurchmesserMm is { } roh && db >= roh)
        {
            r.Fehler($"Ø fertig {Z(db)} mm muss kleiner als der Ausgangs-Ø {Z(roh)} mm sein.", "dBis");
            return new(0m, 0);
        }
        if (l > MaxAuskragung * dv)
        {
            r.Warnung($"Auskragung L/D = {Z(l / dv, 1)} über {Z(MaxAuskragung, 0)}: Bohrstange schwingt – vc, f und ap am Element senken oder HM-/gedämpfte Bohrstange.", "laenge");
        }
        var zRad = (db - dv) / 2m;
        var aS = Math.Min(r.Wert("aufmassSchlichten"), zRad);
        var weg = l + lz;
        r.Schritt($"Aufmaß radial = (Ø fertig − Ø vorgebohrt) / 2 = ({Z(db)} − {Z(dv)}) / 2 = {Z(zRad)} mm; Weg L + lz = {Z(l)} + {Z(lz)} = {Z(weg)} mm");
        var dmSchrupp = (dv + db - 2m * aS) / 2m;
        return Drehschnitte.SchruppenUndSchlichten(r, weg, dmSchrupp, db, zRad - aS, aS, "(L + lz)");
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Tiefe("laenge");
    }
}

/// <summary>Kegel, vereinfacht: Schruppen mit halber Kegellänge als mittlerer Schnittlänge, Schlichten über die Mantellinie.</summary>
public sealed class Kegeldrehen : IBearbeitungselement
{
    public string Typ => "kegel";
    public string Kuerzel => "KG";
    public string Bezeichnung => "Kegel";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("dGross", "Ø groß", optional: true, hinweis: "leer = Ausgangs-Ø"),
        P.Mm("dKlein", "Ø klein"),
        P.Mm("laenge", "Kegellänge"),
        P.Mm("aufmassSchlichten", "Schlichtaufmaß radial", 0.2m, min: 0m),
        P.Zuschlagsweg(2m),
        .. P.Schnittwerte(),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => "Außendrehmeißel";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var dg = r.DurchmesserOderRohteil("dGross");
        var dk = r.Wert("dKlein");
        var l = r.Wert("laenge");
        var lz = r.Wert("lz");
        if (dk >= dg)
        {
            r.Fehler("Ø klein muss kleiner als Ø groß sein.", "dKlein");
            return new(0m, 0);
        }
        var zRad = (dg - dk) / 2m;
        var aS = Math.Min(r.Wert("aufmassSchlichten"), zRad);
        var dm = (dg + dk) / 2m;
        var wegSchrupp = l / 2m + lz;
        var mantel = (decimal)Math.Sqrt((double)(l * l + zRad * zRad));
        r.Schritt($"vereinfacht: mittlere Schnittlänge Schruppen L / 2 + lz = {Z(l)} / 2 + {Z(lz)} = {Z(wegSchrupp)} mm; Mantellinie √(L² + Aufmaß²) = {Z(mantel)} mm");
        var schrupp = zRad - aS;
        var th = 0m;
        var schnitte = 0;
        if (schrupp > 0m)
        {
            var s = r.Schnittwerte("schruppen");
            var i = r.Schnittzahl(schrupp, s.Ap ?? 1m, "Schruppen");
            var n = r.Drehzahl(s.Vc, dm);
            th += r.Hauptzeit(wegSchrupp, i, n, s.F ?? 0m, "(L / 2 + lz)");
            r.Leistung(s.Vc, s.F ?? 0m, schrupp / i);
            schnitte += i;
        }
        if (aS > 0m)
        {
            var s = r.Schnittwerte("schlichten", eingabeVorrang: false);
            var n = r.Drehzahl(s.Vc, dm);
            th += r.Hauptzeit(mantel + lz, 1, n, s.F ?? 0m, "(Mantel + lz)");
            schnitte++;
        }
        return new(th, schnitte);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Aussen("dGross", weg: true);
        grenzen.Drehlaenge("laenge");
    }
}

/// <summary>Gemeinsame Rechnung Schruppen (Schnitte zu ap) und ein Schlichtschnitt.</summary>
internal static class Drehschnitte
{
    public static Elementzeiten SchruppenUndSchlichten(Elementrechnung r, decimal weg, decimal dSchrupp, decimal dSchlicht, decimal schruppAufmass, decimal schlichtAufmass, string wegtext)
    {
        var th = 0m;
        var schnitte = 0;
        if (schruppAufmass > 0m)
        {
            var s = r.Schnittwerte("schruppen");
            var i = r.Schnittzahl(schruppAufmass, s.Ap ?? 1m, "Schruppen");
            var n = r.Drehzahl(s.Vc, dSchrupp);
            th += r.Hauptzeit(weg, i, n, s.F ?? 0m, wegtext);
            r.Leistung(s.Vc, s.F ?? 0m, schruppAufmass / i);
            schnitte += i;
        }
        if (schlichtAufmass > 0m)
        {
            var s = r.Schnittwerte("schlichten", eingabeVorrang: false);
            var n = r.Drehzahl(s.Vc, dSchlicht);
            th += r.Hauptzeit(weg, 1, n, s.F ?? 0m, wegtext);
            schnitte++;
        }
        return new(th, schnitte);
    }
}

/// <summary>Einstich radial: Anzahl Stiche ⌈Breite / Stechbreite⌉, je Stich Tiefe + Anlauf.</summary>
public sealed class Einstich : IBearbeitungselement
{
    public string Typ => "einstich";
    public string Kuerzel => "ES";
    public string Bezeichnung => "Einstich";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Ø am Einstich", optional: true, hinweis: "leer = Ausgangs-Ø"),
        P.Mm("tiefe", "Tiefe radial"),
        P.Mm("breite", "Breite"),
        P.Mm("stechbreite", "Stechbreite Werkzeug", 3m),
        P.Zuschlagsweg(0.5m, "Anlauf"),
        .. P.Schnittwerte(ap: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Stechmeißel {Z(r.Wert("stechbreite"))} mm";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.DurchmesserOderRohteil("d");
        var t = r.Wert("tiefe");
        var b = r.Wert("breite");
        var s = r.Wert("stechbreite");
        var lz = r.Wert("lz");
        if (2m * t >= d)
        {
            r.Fehler("Die Tiefe muss kleiner als der halbe Ø sein.", "tiefe");
            return new(0m, 0);
        }
        if (b < s)
        {
            r.Warnung($"Einstich {Z(b)} mm schmaler als die Stechbreite {Z(s)} mm: Werkzeug mit passender Breite wählen.", "stechbreite");
        }
        var k = (int)Math.Max(1m, Math.Ceiling(b / s));
        var dm = d - t;
        r.Schritt($"Stiche k = ⌈Breite / Stechbreite⌉ = ⌈{Z(b)} / {Z(s)}⌉ = {k}; mittlerer Ø = Ø − Tiefe = {Z(dm)} mm");
        var w = r.Schnittwerte("einstechen");
        var n = r.Drehzahl(w.Vc, dm);
        var th = r.Hauptzeit(t + lz, k, n, w.F ?? 0m, "(Tiefe + Anlauf)");
        r.Leistung(w.Vc, w.F ?? 0m, s, "vc · f · Stechbreite · kc / 60 000", stattVorschub: "schmaler stechen");
        return new(th, k);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Aussen("d");
        grenzen.Drehlaenge("breite");
    }
}

/// <summary>Fase am Außen-Ø: Weg c · √2 + Anlauf mit Schlichtwerten.</summary>
public sealed class Fase : IBearbeitungselement
{
    public string Typ => "fase";
    public string Kuerzel => "FA";
    public string Bezeichnung => "Fase";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Ø an der Fase", optional: true, hinweis: "leer = Ausgangs-Ø"),
        P.Mm("breite", "Fasenbreite c", 1m),
        P.Anzahl(),
        P.Zuschlagsweg(1m, "Anlauf"),
        .. P.Schnittwerte(ap: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => "Außendrehmeißel";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.DurchmesserOderRohteil("d");
        var c = r.Wert("breite");
        var anzahl = (int)r.Wert("anzahl");
        var lz = r.Wert("lz");
        var weg = c * 1.4142m + lz;
        r.Schritt($"Weg je Fase = c · √2 + Anlauf = {Z(c)} · 1,414 + {Z(lz)} = {Z(weg)} mm");
        var w = r.Schnittwerte("schlichten");
        var n = r.Drehzahl(w.Vc, d);
        var th = r.Hauptzeit(weg, anzahl, n, w.F ?? 0m, "Weg");
        return new(th, anzahl);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Aussen("d");
    }
}

/// <summary>Gewinde drehen: Flankentiefe h3 = 0,6134 · P (innen 0,5413 · P), Gänge ⌈h / Zustellung⌉ + 1 Leerschnitt, f = P.</summary>
public sealed class Gewindedrehen : IBearbeitungselement
{
    public string Typ => "gewindedrehen";
    public string Kuerzel => "GD";
    public string Bezeichnung => "Gewinde drehen";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Nenn-Ø"),
        P.Mm("steigung", "Steigung P", optional: true, max: 20m, hinweis: "leer = Regelgewinde"),
        P.Mm("laenge", "Gewindelänge"),
        new("innen", "Innengewinde", null, Parametertyp.Schalter, 0m, 0m, 1m),
        new("gaenge", "Gänge", null, Parametertyp.Ganzzahl, null, 1m, 99m, true, "leer = aus Tiefe und Zustellung"),
        P.Mm("lz", "Anlauf", optional: true, min: 0m, max: 100m, hinweis: "leer = 3 × P"),
        new("vc", "vc", "m/min", Parametertyp.Zahl, null, 1m, 2000m, true, "leer = Schnittwerttabelle", "Schnittwerte"),
        new("ap", "Zustellung je Schnitt", "mm", Parametertyp.Zahl, null, 0.01m, 2m, true, "leer = Schnittwerttabelle", "Schnittwerte"),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => r.Optional("innen") == 1m ? "Gewindemeißel innen" : "Gewindemeißel außen";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.Wert("d");
        var p = P.Steigung(r, d);
        var l = r.Wert("laenge");
        var innen = r.Wert("innen") == 1m;
        var lz = r.Optional("lz") ?? 3m * p;
        var w = r.Schnittwerte("gewindedrehen");
        int gaenge;
        if (r.Optional("gaenge") is { } g)
        {
            gaenge = (int)g;
            r.Schritt($"Gänge i = {gaenge} (Eingabe)");
        }
        else
        {
            var faktor = innen ? 0.5413m : 0.6134m;
            var h = faktor * p;
            var zustellung = w.Ap ?? 0.12m;
            gaenge = (int)Math.Ceiling(h / zustellung) + 1;
            r.Schritt($"Flankentiefe h = {Z(faktor, 4)} · P = {Z(faktor, 4)} · {Z(p)} = {Z(h)} mm; Gänge i = ⌈h / Zustellung⌉ + 1 Leerschnitt = ⌈{Z(h)} / {Z(zustellung)}⌉ + 1 = {gaenge}");
        }
        var n = r.Drehzahl(w.Vc, d);
        var th = r.Hauptzeit(l + lz, gaenge, n, p, "(Länge + Anlauf)");
        return new(th, gaenge);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        if (r.Optional("innen") == 1m)
        {
            grenzen.Bohrung("d");
            grenzen.Tiefe("laenge");
        }
        else
        {
            grenzen.Aussen("d");
            grenzen.Drehlaenge("laenge");
        }
    }
}

/// <summary>Abstechen: Weg (Ø − Ø innen) / 2 + Anlauf am mittleren Ø.</summary>
public sealed class Abstechen : IBearbeitungselement
{
    public string Typ => "abstechen";
    public string Kuerzel => "AS";
    public string Bezeichnung => "Abstechen";
    public string Gruppe => P.Drehen;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Ø", optional: true, hinweis: "leer = Ausgangs-Ø"),
        P.Mm("dInnen", "Ø innen (Rohr)", 0m, min: 0m),
        P.Mm("stechbreite", "Stechbreite Werkzeug", 3m),
        P.Zuschlagsweg(1m, "Anlauf"),
        .. P.Schnittwerte(ap: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Abstechmeißel {Z(r.Wert("stechbreite"))} mm";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.DurchmesserOderRohteil("d");
        var di = r.Wert("dInnen");
        var lz = r.Wert("lz");
        if (di >= d)
        {
            r.Fehler("Ø innen muss kleiner als Ø sein.", "dInnen");
            return new(0m, 0);
        }
        r.Schritt($"Stechweg = (Ø − Ø innen) / 2 = ({Z(d)} − {Z(di)}) / 2 = {Z((d - di) / 2m)} mm, Anlauf {Z(lz)} mm");
        var w = r.Schnittwerte("abstechen");
        return new(r.PlanHauptzeit(w.Vc, w.F ?? 0m, 1, d, di, lz), 1);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Aussen("d", weg: true);
    }
}
