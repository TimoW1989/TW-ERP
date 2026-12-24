using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Vorschub für Bohrwerkzeuge: Tabellenwert gilt für Ø 10 mm, skaliert mit √(d / 10).</summary>
internal static class Bohrvorschub
{
    public static decimal F(Elementrechnung r, Schnittdaten w, decimal d)
    {
        if (r.Optional("f") is { } ein)
        {
            return ein;
        }
        var f10 = w.F ?? 0.1m;
        if (d <= 0m)
        {
            // Ø fehlt (schon gemeldet): kein Folgefehler am Feld „f“, das leer bleiben darf.
            return f10;
        }
        var f = Math.Round(f10 * (decimal)Math.Sqrt((double)(d / 10m)), 3, MidpointRounding.AwayFromZero);
        r.Schritt($"f = f₁₀ · √(d / 10) = {Z(f10)} · √({Z(d)} / 10) = {Z(f)} mm");
        return f;
    }
}

/// <summary>
/// Bohren ins Volle: Weg = Tiefe + Spitzenzuschlag 0,3 · d + Anlauf (Durchgang: + Überlauf).
/// Als „bohren-zentrisch“ (Drehen, ein Loch in der Achse) und „bohren“ (Bohren/Gewinde, mit Anzahl).
/// Mit <paramref name="durchTeil"/> (Fräsen, Bohren) darf die Tiefe leer bleiben: durch die Höhe des Fertigteils aus dem Kopf.
/// </summary>
public sealed class Bohren(bool zentrisch, bool durchTeil = false) : IBearbeitungselement
{
    public Bohren()
        : this(false)
    {
    }

    public string Typ => zentrisch ? "bohren-zentrisch" : "bohren";
    public string Kuerzel => zentrisch ? "BZ" : "BO";
    public string Bezeichnung => zentrisch ? "Bohren zentrisch" : "Bohren";
    public string Gruppe => zentrisch ? P.Drehen : P.BohrenGewinde;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Ø"),
        P.Mm("tiefe", "Bohrtiefe (zylindrisch)", optional: durchTeil, hinweis: durchTeil ? "leer = durch das Fertigteil" : null),
        new("durchgang", "Durchgangsbohrung", null, Parametertyp.Schalter, 0m, 0m, 1m),
        .. (zentrisch ? Array.Empty<Parameterdefinition>() : new[] { P.Anzahl() }),
        P.Zuschlagsweg(2m),
        .. P.Schnittwerte(ap: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Bohrer Ø{Z(r.Wert("d"))}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.Wert("d");
        var ausTeil = durchTeil && r.Optional("tiefe") is null;
        var t = ausTeil ? r.WertOderKopf("tiefe", "Fertigteil", Spannkopf.TeilH) : r.Wert("tiefe");
        var durch = ausTeil || r.Wert("durchgang") == 1m;
        var anzahl = zentrisch ? 1 : (int)r.Wert("anzahl");
        var lz = r.Wert("lz");
        var spitze = 0.3m * d;
        var zuschlag = durch ? lz : lz / 2m;
        var weg = t + spitze + zuschlag;
        r.Schritt($"Weg = Tiefe + 0,3 · d + {(durch ? "Anlauf + Überlauf" : "Anlauf")} = {Z(t)} + {Z(spitze)} + {Z(zuschlag)} = {Z(weg)} mm");
        if (d > 0m && t > 5m * d)
        {
            r.Warnung($"Bohrtiefe über 5 × d ({Z(t / d, 1)} × d): Tiefbohren mit Entspanen prüfen.", "tiefe");
        }
        var w = r.Schnittwerte("bohren");
        var f = Bohrvorschub.F(r, w, d);
        var n = r.Drehzahl(w.Vc, d);
        var th = r.Hauptzeit(weg, anzahl, n, f, "Weg");
        r.Leistung(w.Vc, f, d, "vc · f · d · kc / 240 000", 240_000m, "vorbohren");
        return new(th, anzahl);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bohrung("d");
        grenzen.Tiefe("tiefe", r.Optional("d"), quer: !zentrisch);
    }
}

/// <summary>Senken (Fase/Senkung an der Bohrung): Weg = Senktiefe + Anlauf.</summary>
public sealed class Senken : IBearbeitungselement
{
    public string Typ => "senken";
    public string Kuerzel => "SE";
    public string Bezeichnung => "Senken";
    public string Gruppe => P.BohrenGewinde;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Senk-Ø"),
        P.Mm("tiefe", "Senktiefe", 1m),
        P.Anzahl(),
        P.Zuschlagsweg(1m, "Anlauf"),
        .. P.Schnittwerte(ap: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Senker Ø{Z(r.Wert("d"))}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.Wert("d");
        var t = r.Wert("tiefe");
        var anzahl = (int)r.Wert("anzahl");
        var lz = r.Wert("lz");
        var w = r.Schnittwerte("senken");
        var f = Bohrvorschub.F(r, w, d);
        var n = r.Drehzahl(w.Vc, d);
        var th = r.Hauptzeit(t + lz, anzahl, n, f, "(Tiefe + Anlauf)");
        return new(th, anzahl);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bohrung("d", kante: true);
        grenzen.Tiefe("tiefe", quer: true);
    }
}

/// <summary>Reiben: Weg = Tiefe + Anlauf/Überlauf mit Vorschub, Rückzug im Eilgang.</summary>
public sealed class Reiben : IBearbeitungselement
{
    public string Typ => "reiben";
    public string Kuerzel => "RE";
    public string Bezeichnung => "Reiben";
    public string Gruppe => P.BohrenGewinde;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Ø"),
        P.Mm("tiefe", "Reibtiefe"),
        P.Anzahl(),
        P.Zuschlagsweg(2m),
        .. P.Schnittwerte(ap: false),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => $"Reibahle Ø{Z(r.Wert("d"))}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.Wert("d");
        var t = r.Wert("tiefe");
        var anzahl = (int)r.Wert("anzahl");
        var lz = r.Wert("lz");
        var w = r.Schnittwerte("reiben");
        var f = Bohrvorschub.F(r, w, d);
        var n = r.Drehzahl(w.Vc, d);
        var th = r.Hauptzeit(t + lz, anzahl, n, f, "(Tiefe + lz)");
        return new(th, anzahl);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bohrung("d");
        grenzen.Tiefe("tiefe", r.Optional("d"), quer: true);
    }
}

/// <summary>Gewindebohren bzw. -formen: Hin- und Rücklauf mit Vorschub P, th = 2 · (L + Anlauf) / (n · P).</summary>
public sealed class Gewindebohren(bool formen) : IBearbeitungselement
{
    public Gewindebohren()
        : this(false)
    {
    }

    public string Typ => formen ? "gewindeformen" : "gewindebohren";
    public string Kuerzel => formen ? "GF" : "GB";
    public string Bezeichnung => formen ? "Gewindeformen" : "Gewindebohren";
    public string Gruppe => P.BohrenGewinde;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        P.Mm("d", "Nenn-Ø"),
        P.Mm("steigung", "Steigung P", optional: true, max: 10m, hinweis: "leer = Regelgewinde"),
        P.Mm("tiefe", "Gewindetiefe"),
        P.Anzahl(),
        P.Zuschlagsweg(2m, "Anlauf"),
        new("vc", "vc", "m/min", Parametertyp.Zahl, null, 1m, 500m, true, "leer = Schnittwerttabelle", "Schnittwerte"),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) =>
        $"{(formen ? "Gewindeformer" : "Gewindebohrer")} M{Z(r.Wert("d"))}{(r.Optional("steigung") is { } p && p != P.Regelsteigung(r.Wert("d")) ? $"×{Z(p)}" : "")}";

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var d = r.Wert("d");
        var p = P.Steigung(r, d);
        var l = r.Wert("tiefe");
        var anzahl = (int)r.Wert("anzahl");
        var lz = r.Wert("lz");
        var w = r.Schnittwerte(formen ? "gewindeformen" : "gewindebohren");
        var n = r.Drehzahl(w.Vc, d);
        var weg = 2m * (l + lz);
        var th = weg * anzahl / (n * p);
        r.Schritt($"th = 2 · (L + Anlauf) · Anzahl / (n · P) = 2 · ({Z(l)} + {Z(lz)}) · {anzahl} / ({N(n)} · {Z(p)}) = {Z(th, 3)} min (Hin- und Rücklauf)");
        return new(th, anzahl);
    }

    public void PruefeMasse(Elementrechnung r, Rohteilgrenzen grenzen)
    {
        grenzen.Bohrung("d");
        grenzen.Tiefe("tiefe", r.Optional("d"), quer: true);
    }
}

/// <summary>
/// Planzeitbaustein: frei definierte Zeit je Stück (Nebenzeit, z. B. Spannen, Messen, Entgraten von Hand)
/// und je Los (Rüstanteil, z. B. Erstteilprüfung). Mit Häufigkeit „jedes n-te Teil“.
/// </summary>
public sealed class Planzeitbaustein : IBearbeitungselement
{
    public string Typ => "planzeit";
    public string Kuerzel => "PZ";
    public string Bezeichnung => "Planzeitbaustein";
    public string Gruppe => P.Planzeit;

    public IReadOnlyList<Parameterdefinition> Parameter { get; } =
    [
        new("zeitJeStueck", "Zeit je Stück", "min", Parametertyp.Zahl, 0m, 0m, 600m),
        P.Anzahl(),
        new("haeufigkeit", "jedes n-te Teil", "Stk", Parametertyp.Ganzzahl, 1m, 1m, 10_000m, Hinweis: "1 = jedes Teil"),
        new("zeitJeLos", "Zeit je Los", "min", Parametertyp.Zahl, 0m, 0m, 6000m, Hinweis: "geht in die Rüstzeit"),
    ];

    public string? Werkzeugvorschlag(Elementrechnung r) => null;

    public Elementzeiten Berechne(Elementrechnung r)
    {
        var t = r.Wert("zeitJeStueck");
        var anzahl = r.Wert("anzahl");
        var h = r.Wert("haeufigkeit");
        var los = r.Wert("zeitJeLos");
        var tn = t * anzahl / h;
        r.Schritt($"tn = Zeit je Stück · Anzahl / Häufigkeit = {Z(t)} · {Z(anzahl)} / {Z(h)} = {Z(tn, 3)} min");
        if (los > 0m)
        {
            r.Schritt($"Rüstanteil = Zeit je Los = {Z(los)} min");
        }
        return new(0m, 0, tn, los);
    }
}
