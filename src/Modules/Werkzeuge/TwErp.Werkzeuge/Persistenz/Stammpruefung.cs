using System.Text.RegularExpressions;
using TwErp.Material.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>Feldfehler der Eingaben, soweit sie ohne Datenbank gehen; Schlüssel sind die JSON-Felder der Schnittstelle.</summary>
internal static partial class Stammpruefung
{
    public static Dictionary<string, string> Pruefen(Komponenteneingabe e, KomponenteEintrag? bisher, IReadOnlyList<Werkzeugklasse> klassen)
    {
        var f = new Dictionary<string, string>();
        Bezeichnung(f, e.Bezeichnung);
        var klasse = Klasse(f, e.Klasse, bisher?.Klasse, klassen);
        Text(f, "schneidstoff", e.Schneidstoff);
        Text(f, "hersteller", e.Hersteller);
        Text(f, "bestellnummer", e.Bestellnummer);
        Text(f, "lieferant", e.Lieferant);
        Text(f, "bemerkung", e.Bemerkung, Werkzeugregeln.BemerkungMaxLaenge);
        Bereich(f, "schneiden", e.Schneiden, 1, 100);
        Bereich(f, "packung", e.Packung, 1, 10_000);
        Bereich(f, "hoechsteNachschliffe", e.HoechsteNachschliffe, 0, 100);
        Bereich(f, "meldebestand", e.Meldebestand, 0, Werkzeugregeln.MengeMax);
        Bereich(f, "hoechstbestand", e.Hoechstbestand, 1, Werkzeugregeln.MengeMax);
        Bereich(f, "bestellmenge", e.Bestellmenge, 1, Werkzeugregeln.MengeMax);
        Bereich(f, "lieferzeitTage", e.LieferzeitTage, 0, 250);
        Standgroesse(f, "standgroesse", e.Standgroesse);
        Standgroesse(f, "standgroesseNachSchliff", e.StandgroesseNachSchliff);
        if (e.PreisEuro is < 0m or > Werkzeugregeln.PreisMax || (e.PreisEuro is { } p && decimal.Round(p, 2) != p))
        {
            f["preisEuro"] = "Ein Betrag von 0 bis 999.999,99 € mit höchstens zwei Nachkommastellen.";
        }
        if (e is { Meldebestand: { } m, Hoechstbestand: { } h } && h <= m && !f.ContainsKey("hoechstbestand"))
        {
            f["hoechstbestand"] = $"Der Höchstbestand muss über dem Meldebestand {m} liegen.";
        }
        if (e.Bestand is { } bestand)
        {
            Bereich(f, "bestand", bestand, 0, Werkzeugregeln.MengeMax);
            if (bestand > 0 && e.LagerortId is null)
            {
                f["lagerort"] = "Bitte wählen, wo die Stücke liegen.";
            }
        }
        Merkmale(f, e.Merkmale ?? [], klasse, bisher);
        return f;
    }

    private static void Merkmale(Dictionary<string, string> f, IReadOnlyList<Merkmalwert> werte, Werkzeugklasse? klasse, KomponenteEintrag? bisher)
    {
        if (werte.Count > Werkzeugregeln.MerkmaleMax * 2 || werte.DistinctBy(m => m?.Kuerzel).Count() != werte.Count)
        {
            f["merkmale"] = "Jedes Merkmal nur einmal.";
            return;
        }
        foreach (var w in werte.Where(w => w.Zahl is not null || Werkzeugregeln.Leer(w.Text) is not null))
        {
            var merkmal = klasse?.Merkmale.FirstOrDefault(m => m.Kuerzel == w.Kuerzel);
            // Werte aus einer früheren Klasse dürfen stehen bleiben.
            if (merkmal is null && klasse is not null && bisher?.Merkmale.Exists(m => m.Kuerzel == w.Kuerzel) != true)
            {
                f[$"merkmale.{w.Kuerzel}"] = $"Das Merkmal {w.Kuerzel} gehört nicht zu dieser Klasse.";
            }
            else if (merkmal is { IstText: false } && w.Zahl is null)
            {
                f[$"merkmale.{w.Kuerzel}"] = "Bitte eine Zahl eintragen.";
            }
            else if (w.Zahl is < 0m or > Werkzeugregeln.MassMax || (w.Zahl is { } z && decimal.Round(z, 4) != z))
            {
                f[$"merkmale.{w.Kuerzel}"] = "Eine Zahl von 0 bis 99.999 mit höchstens vier Nachkommastellen.";
            }
            else if (Werkzeugregeln.Leer(w.Text)?.Length > Werkzeugregeln.TextMaxLaenge)
            {
                f[$"merkmale.{w.Kuerzel}"] = $"Höchstens {Werkzeugregeln.TextMaxLaenge} Zeichen.";
            }
        }
    }

    public static Dictionary<string, string> Pruefen(Komplettwerkzeugeingabe e, KomplettwerkzeugEintrag? bisher, IReadOnlyList<Werkzeugklasse> klassen)
    {
        var f = new Dictionary<string, string>();
        Bezeichnung(f, e.Bezeichnung);
        Klasse(f, e.Klasse, bisher?.Klasse, klassen);
        Text(f, "aufnahme", e.Aufnahme);
        Text(f, "bemerkung", e.Bemerkung, Werkzeugregeln.BemerkungMaxLaenge);
        Bereich(f, "schneiden", e.Schneiden, 1, 100);
        Standgroesse(f, "standgroesse", e.Standgroesse);
        foreach (var (feld, mass, toleranz) in new[] { ("laenge", e.LaengeMm, e.LaengeToleranzMm), ("durchmesser", e.DurchmesserMm, e.DurchmesserToleranzMm), ("auskraglaenge", e.AuskraglaengeMm, e.AuskraglaengeToleranzMm) })
        {
            if (mass is <= 0m or > Werkzeugregeln.MassMax || (mass is { } m && decimal.Round(m, 3) != m))
            {
                f[feld + "Mm"] = "Ein Maß in mm, größer als 0, mit höchstens drei Nachkommastellen.";
            }
            if (toleranz is < 0m or > 1000m || (toleranz is { } t && decimal.Round(t, 3) != t))
            {
                f[feld + "ToleranzMm"] = "Eine Toleranz in mm mit höchstens drei Nachkommastellen.";
            }
            else if (toleranz is not null && mass is null)
            {
                f[feld + "ToleranzMm"] = "Zur Toleranz fehlt das Maß.";
            }
        }
        var teile = e.Stueckliste ?? [];
        if (teile.Count > Werkzeugregeln.StuecklisteMax)
        {
            f["stueckliste"] = $"Höchstens {Werkzeugregeln.StuecklisteMax} Teile.";
        }
        for (var i = 0; i < teile.Count; i++)
        {
            if (Werkzeugregeln.Leer(teile[i].Komponente) is not { } nummer)
            {
                f[$"stueckliste[{i}].komponente"] = "Bitte eine Komponente wählen oder die Zeile entfernen.";
            }
            else if (teile.Take(i).Any(t => string.Equals(Werkzeugregeln.Leer(t.Komponente), nummer, StringComparison.OrdinalIgnoreCase)))
            {
                f[$"stueckliste[{i}].komponente"] = $"{nummer} steht schon in der Stückliste. Bitte dort die Menge ändern.";
            }
            if (teile[i].Menge is not (>= 1 and <= 100))
            {
                f[$"stueckliste[{i}].menge"] = "Eine ganze Zahl von 1 bis 100.";
            }
        }
        if (e.Maschinen is { Count: > 50 })
        {
            f["maschinen"] = "Höchstens 50 Maschinen.";
        }
        var werte = e.Schnittwerte ?? [];
        for (var i = 0; i < werte.Count; i++)
        {
            if (Zerspanungsgruppe.Alle.All(g => g.Kennung != werte[i].Gruppe) || werte.Take(i).Any(w => w.Gruppe == werte[i].Gruppe))
            {
                f[$"schnittwerte[{i}].gruppe"] = "Jede Werkstoffgruppe einmal aus der Liste wählen.";
            }
            if (werte[i].Vc is <= 0m or > 10_000m)
            {
                f[$"schnittwerte[{i}].vc"] = "Größer als 0, höchstens 10.000 m/min.";
            }
            if (werte[i].Vorschub is <= 0m or > 100m)
            {
                f[$"schnittwerte[{i}].vorschub"] = "Größer als 0, höchstens 100 mm.";
            }
            if (werte[i] is { Vc: null, Vorschub: null })
            {
                f[$"schnittwerte[{i}].vc"] = "Bitte einen Wert eintragen oder die Zeile entfernen.";
            }
        }
        return f;
    }

    public static Dictionary<string, string> Pruefen(Listeneingabe e)
    {
        var f = new Dictionary<string, string>();
        if (Werkzeugregeln.Leer(e.Arbeitsplatz) is not { Length: <= 20 })
        {
            f["arbeitsplatz"] = "Bitte die Maschine wählen.";
        }
        if (Werkzeugregeln.Leer(e.Programm) is not { Length: <= Werkzeugregeln.ProgrammMaxLaenge })
        {
            f["programm"] = $"Bitte den Programmnamen eintragen, höchstens {Werkzeugregeln.ProgrammMaxLaenge} Zeichen.";
        }
        Text(f, "bezeichnung", e.Bezeichnung, Werkzeugregeln.BezeichnungMaxLaenge);
        Text(f, "artikel", e.Artikel, 40);
        Text(f, "index", e.Index, 20);
        Text(f, "arbeitsgang", e.Arbeitsgang, Werkzeugregeln.ArbeitsgangMaxLaenge);
        if (Werkzeugregeln.Leer(e.Artikel) is null && Werkzeugregeln.Leer(e.Index) is not null)
        {
            f["index"] = "Ein Index braucht den Artikel dazu.";
        }
        var zeilen = e.Zeilen ?? [];
        if (zeilen.Count > Werkzeugregeln.ZeilenMax)
        {
            f["zeilen"] = $"Höchstens {Werkzeugregeln.ZeilenMax} Zeilen.";
            return f;
        }
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i];
            var (werkzeug, mittel, platz) = (Werkzeugregeln.Leer(z.Komplettwerkzeug), Werkzeugregeln.Leer(z.Betriebsmittel), Werkzeugregeln.Leer(z.Platz));
            if (werkzeug is null == mittel is null)
            {
                f[$"zeilen[{i}].werkzeug"] = werkzeug is null ? "Bitte ein Werkzeug oder Betriebsmittel wählen oder die Zeile entfernen." : "Entweder ein Komplettwerkzeug oder ein Betriebsmittel.";
            }
            if (platz?.Length > Werkzeugregeln.PlatzMaxLaenge)
            {
                f[$"zeilen[{i}].platz"] = $"Höchstens {Werkzeugregeln.PlatzMaxLaenge} Zeichen.";
            }
            else if (platz is not null && zeilen.Take(i).Any(v => string.Equals(Werkzeugregeln.Leer(v.Platz), platz, StringComparison.OrdinalIgnoreCase)))
            {
                f[$"zeilen[{i}].platz"] = $"Platz {platz} ist schon belegt.";
            }
            if (z.EingriffJeTeil is <= 0m or > 100_000m || (z.EingriffJeTeil is { } x && decimal.Round(x, 3) != x))
            {
                f[$"zeilen[{i}].eingriffJeTeil"] = "Größer als 0, mit höchstens drei Nachkommastellen.";
            }
            if (Werkzeugregeln.Leer(z.Bemerkung)?.Length > Werkzeugregeln.BemerkungMaxLaenge)
            {
                f[$"zeilen[{i}].bemerkung"] = $"Höchstens {Werkzeugregeln.BemerkungMaxLaenge} Zeichen.";
            }
        }
        return f;
    }

    public static Dictionary<string, string> Pruefen(Klasseneingabe e)
    {
        var f = new Dictionary<string, string>();
        if (Werkzeugregeln.Leer(e.Bezeichnung) is not { Length: <= Werkzeugregeln.TextMaxLaenge })
        {
            f["bezeichnung"] = $"Bitte bezeichnen, höchstens {Werkzeugregeln.TextMaxLaenge} Zeichen.";
        }
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            f["art"] = "Bitte die Art wählen.";
        }
        if (e.Standgroessenart is { } s && !Enum.IsDefined(s))
        {
            f["standgroessenart"] = "Bitte Zeit, Weg oder Stück wählen.";
        }
        Standgroesse(f, "standgroesse", e.Standgroesse);
        if (e.Standgroesse is not null && e.Standgroessenart is null)
        {
            f["standgroessenart"] = "Bitte wählen, woran die Standgröße gemessen wird.";
        }
        var merkmale = e.Merkmale ?? [];
        if (merkmale.Count > Werkzeugregeln.MerkmaleMax)
        {
            f["merkmale"] = $"Höchstens {Werkzeugregeln.MerkmaleMax} Merkmale. Mehr pflegt im Alltag niemand.";
        }
        for (var i = 0; i < merkmale.Count; i++)
        {
            if (!Kuerzelmuster().IsMatch(merkmale[i].Kuerzel ?? ""))
            {
                f[$"merkmale[{i}].kuerzel"] = "Großbuchstaben und Ziffern, höchstens 10 Zeichen, z. B. DC.";
            }
            else if (merkmale.Take(i).Any(m => m.Kuerzel == merkmale[i].Kuerzel))
            {
                f[$"merkmale[{i}].kuerzel"] = $"{merkmale[i].Kuerzel} steht schon in der Liste.";
            }
            if (Werkzeugregeln.Leer(merkmale[i].Bezeichnung) is not { Length: <= Werkzeugregeln.TextMaxLaenge })
            {
                f[$"merkmale[{i}].bezeichnung"] = "Bitte bezeichnen.";
            }
            if (merkmale[i].Einheit?.Length > 10)
            {
                f[$"merkmale[{i}].einheit"] = "Höchstens 10 Zeichen.";
            }
        }
        return f;
    }

    private static void Bezeichnung(Dictionary<string, string> f, string? text)
    {
        if (Werkzeugregeln.Leer(text) is not { Length: <= Werkzeugregeln.BezeichnungMaxLaenge })
        {
            f["bezeichnung"] = $"Bitte bezeichnen, höchstens {Werkzeugregeln.BezeichnungMaxLaenge} Zeichen.";
        }
    }

    private static Werkzeugklasse? Klasse(Dictionary<string, string> f, string? schluessel, string? bisher, IReadOnlyList<Werkzeugklasse> klassen)
    {
        var klasse = klassen.FirstOrDefault(k => k.Schluessel == Werkzeugregeln.Leer(schluessel));
        if (klasse is null || (klasse.Gesperrt && klasse.Schluessel != bisher))
        {
            f["klasse"] = Werkzeugregeln.Leer(schluessel) is null ? "Bitte eine Klasse wählen." : "Diese Klasse gibt es nicht oder sie ist gesperrt.";
        }
        return klasse;
    }

    private static void Text(Dictionary<string, string> f, string feld, string? wert, int max = Werkzeugregeln.TextMaxLaenge)
    {
        if (Werkzeugregeln.Leer(wert)?.Length > max)
        {
            f[feld] = $"Höchstens {max} Zeichen.";
        }
    }

    private static void Bereich(Dictionary<string, string> f, string feld, int? wert, int von, int bis)
    {
        if (wert < von || wert > bis)
        {
            f[feld] = $"Eine ganze Zahl von {von} bis {Werkzeugregeln.Zahl(bis)}.";
        }
    }

    private static void Standgroesse(Dictionary<string, string> f, string feld, decimal? wert)
    {
        if (wert is <= 0m or > 10_000_000m || (wert is { } w && decimal.Round(w, 3) != w))
        {
            f[feld] = "Größer als 0, mit höchstens drei Nachkommastellen.";
        }
    }

    [GeneratedRegex("^[A-Z][A-Z0-9]{0,9}$")]
    private static partial Regex Kuerzelmuster();
}
