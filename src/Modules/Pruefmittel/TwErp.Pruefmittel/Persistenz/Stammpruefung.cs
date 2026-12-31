using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Feldfehler des Stamms und der Typen; Schlüssel sind die JSON-Felder der Schnittstelle.</summary>
internal static class Stammpruefung
{
    private static readonly DateOnly Frueheste = new(1950, 1, 1);

    public static Dictionary<string, string> Pruefen(Stammeingabe e, PruefmittelEintrag? bisher, DateOnly heute, IReadOnlyList<Pruefmitteltyp> typen)
    {
        var f = new Dictionary<string, string>();
        if (Pruefmittelregeln.Leer(e.Bezeichnung) is not { Length: <= Pruefmittelregeln.BezeichnungMaxLaenge })
        {
            f["bezeichnung"] = $"Bitte bezeichnen, höchstens {Pruefmittelregeln.BezeichnungMaxLaenge} Zeichen.";
        }
        var typ = Pruefmittelregeln.Leer(e.Typ);
        // Umgezogene haben noch keinen Typ und dürfen trotzdem gesichert werden.
        if (typ is null && (bisher is null || bisher.Typ is not null))
        {
            f["typ"] = "Bitte einen Typ wählen.";
        }
        else if (typ is not null && typ != bisher?.Typ && typen.FirstOrDefault(t => t.Schluessel == typ) is not { Gesperrt: false })
        {
            f["typ"] = "Diesen Typ gibt es nicht oder er ist gesperrt.";
        }
        if (e.Klasse is not { } klasse || !Enum.IsDefined(klasse))
        {
            f["klasse"] = "Bitte wählen, wofür das Prüfmittel da ist.";
        }
        Text(f, "hersteller", e.Hersteller);
        Text(f, "modell", e.Modell);
        Text(f, "seriennummer", e.Seriennummer);
        Text(f, "einschraenkung", e.Einschraenkung);
        Text(f, "standort", e.Standort);
        Text(f, "fremdkennzeichnung", e.Fremdkennzeichnung);
        Text(f, "labor", e.Labor);
        Text(f, "bemerkung", e.Bemerkung, Pruefmittelregeln.BemerkungMaxLaenge);
        if (e.Eigentum is { } eigentum && !Enum.IsDefined(eigentum))
        {
            f["eigentum"] = "Bitte wählen, wem es gehört.";
        }
        if (e.Eigentum == Pruefmitteleigentum.Kunde && Pruefmittelregeln.Leer(e.Kunde) is not { Length: <= Pruefmittelregeln.TextMaxLaenge } && string.IsNullOrWhiteSpace(e.Partner))
        {
            f["kunde"] = "Bitte den Kunden angeben, dem es gehört.";
        }
        if (e.Eigentum == Pruefmitteleigentum.Mitarbeiter && Pruefmittelregeln.Leer(e.Mitarbeiter) is not { Length: <= Pruefmittelregeln.TextMaxLaenge })
        {
            f["mitarbeiter"] = "Bitte angeben, wem es gehört.";
        }
        if (e.AngeschafftAm is { } tag && (tag > heute || tag < Frueheste))
        {
            f["angeschafftAm"] = "Bitte einen Tag bis heute eintragen.";
        }
        if (e.AnschaffungswertEuro is < 0m or > Pruefmittelregeln.WertMax)
        {
            f["anschaffungswertEuro"] = "Ein Betrag von 0 bis 99.999.999,99 €.";
        }
        Masse(f, e.MessbereichVon, e.MessbereichBis, e.Einheit, e.Aufloesung, e.FehlergrenzeFest, e.FehlergrenzeJeLaenge);
        if (e.Klasse is Pruefmittelklasse.Ueberwacht or Pruefmittelklasse.Normal)
        {
            // Bei umgezogenen ohne Intervall bleibt es offen, bis jemand den Stamm vervollständigt.
            Plan(f, e.Weg, e.IntervallMonate, bisher is { Umgezogen: true, IntervallMonate: null });
            // Auch ein unveränderter Plan muss noch zu Messbereich und Fehlergrenze passen, wenn sich die ändern.
            if ((e.Plan ?? bisher?.Plan) is { } plan)
            {
                Protokollvorgabe(f, plan, typen, e.MessbereichVon, e.MessbereichBis, e.Einheit, e.FehlergrenzeFest is { } fest ? new(fest, e.FehlergrenzeJeLaenge ?? 0m) : null);
            }
        }
        return f;
    }

    public static Dictionary<string, string> Pruefen(Typeingabe e, IReadOnlyList<Pruefmitteltyp> typen)
    {
        var f = new Dictionary<string, string>();
        foreach (var (feld, wert) in new[] { ("bezeichnung", e.Bezeichnung), ("messgroesse", e.Messgroesse) })
        {
            if (Pruefmittelregeln.Leer(wert) is not { Length: <= Pruefmittelregeln.TextMaxLaenge })
            {
                f[feld] = $"Bitte ausfüllen, höchstens {Pruefmittelregeln.TextMaxLaenge} Zeichen.";
            }
        }
        if (e.Klasse is not { } klasse || !Enum.IsDefined(klasse))
        {
            f["klasse"] = "Bitte wählen, wofür das Prüfmittel da ist.";
        }
        Text(f, "vorEinsatz", e.VorEinsatz, Pruefmittelregeln.GrundMaxLaenge);
        Text(f, "richtlinie", e.Richtlinie);
        Masse(f, e.MessbereichVon, e.MessbereichBis, e.Einheit, e.Aufloesung, e.FehlergrenzeFest, e.FehlergrenzeJeLaenge);
        if (e.Klasse is Pruefmittelklasse.Ueberwacht or Pruefmittelklasse.Normal)
        {
            Plan(f, e.Weg, e.IntervallMonate, offen: false);
            if (e.Plan is { } plan)
            {
                Protokollvorgabe(f, plan, typen, e.MessbereichVon, e.MessbereichBis, e.Einheit, e.FehlergrenzeFest is { } fest ? new(fest, e.FehlergrenzeJeLaenge ?? 0m) : null);
            }
        }
        return f;
    }

    /// <summary>Leere Texte weg, leere Listen statt null.</summary>
    public static Kalibrierplan Bereinigt(Kalibrierplan p) => p with { Normale = [.. (p.Normale ?? []).Distinct()], Punkte = [.. (p.Punkte ?? []).Select(x => x with { Text = Pruefmittelregeln.Leer(x.Text) })] };

    /// <summary>Vorgabe für das Messprotokoll. Fehler an einem Messpunkt heißen <c>punkt1</c>, <c>punkt2</c> …</summary>
    private static void Protokollvorgabe(Dictionary<string, string> f, Kalibrierplan p, IReadOnlyList<Pruefmitteltyp> typen, decimal? von, decimal? bis, string? einheit, Fehlergrenze? grenze)
    {
        if (!Enum.IsDefined(p.Regel))
        {
            f["regel"] = "Bitte die Entscheidungsregel wählen.";
        }
        if (Unsicherheit(p.Unsicherheit) is { } unsicher)
        {
            f["messunsicherheit"] = unsicher;
        }
        else if (p is { Regel: Entscheidungsregel.Schutzband, Unsicherheit: null })
        {
            f["messunsicherheit"] = "Das Schutzband braucht die Messunsicherheit.";
        }
        foreach (var (feld, wert) in new[] { ("temperaturVon", p.TemperaturVon), ("temperaturBis", p.TemperaturBis) })
        {
            if (Temperatur(wert) is { } meldung)
            {
                f[feld] = meldung;
            }
        }
        if (p.TemperaturVon > p.TemperaturBis)
        {
            f["temperaturBis"] = "Nicht kleiner als der Anfang.";
        }
        if (Feuchte(p.FeuchteBis) is { } feucht)
        {
            f["feuchteBis"] = feucht;
        }
        var normale = p.Normale ?? [];
        if (normale.Count > Kalibrierplan.NormaleMax || normale.Any(n => !typen.Any(t => t.Schluessel == n && t.Klasse == Pruefmittelklasse.Normal)))
        {
            f["normale"] = $"Höchstens {Kalibrierplan.NormaleMax} Typen der Klasse „Normal“.";
        }
        var punkte = p.Punkte ?? [];
        if (punkte.Any(x => x is null))
        {
            f["messpunkte"] = "Ein Eintrag der Liste ist leer.";
            return;
        }
        if (punkte.Count > Kalibrierplan.PunkteMax)
        {
            f["messpunkte"] = $"Höchstens {Kalibrierplan.PunkteMax} Messpunkte.";
            return;
        }
        if (punkte.Count > 0 && Pruefmittelregeln.Leer(einheit) is null)
        {
            f.TryAdd("einheit", "Bitte die Einheit wählen.");
        }
        foreach (var (punkt, nr) in punkte.Select((x, i) => (x, i + 1)))
        {
            if (Punkt(punkt, von, bis, grenze) is { } meldung)
            {
                f[$"punkt{nr}"] = meldung;
            }
            else if (punkte.Take(nr - 1).Any(x => x.Soll == punkt.Soll && Pruefmittelregeln.Leer(x.Text) == Pruefmittelregeln.Leer(punkt.Text)))
            {
                f[$"punkt{nr}"] = "Diesen Messpunkt gibt es schon. Bitte beschreiben, was sie unterscheidet.";
            }
        }
    }

    private static string? Punkt(Planpunkt p, decimal? von, decimal? bis, Fehlergrenze? grenze) =>
        Messwert(p.Soll) is { } soll ? soll
        : p.Soll < von || p.Soll > bis ? "Das Soll liegt außerhalb des Messbereichs."
        : p.Grenze is <= 0m or > Pruefmittelregeln.MassMax || (p.Grenze is { } g && !Kalibrierplan.Genau(g)) ? "Die Grenze ist größer als 0 und hat höchstens 6 Nachkommastellen."
        : Kalibrierplan.Grenze(p, grenze) is not > 0m ? "Es fehlt die Grenze, hier oder als Fehlergrenze des Prüfmittels."
        : p.Text?.Trim().Length > Kalibrierplan.PunkttextMaxLaenge ? $"Höchstens {Kalibrierplan.PunkttextMaxLaenge} Zeichen."
        : null;

    /// <summary>Meldung zu einem gemessenen Wert oder Soll; gerundet wird nie, deshalb lehnt sie zu viele Stellen ab.</summary>
    internal static string? Messwert(decimal? wert) => wert is < -Pruefmittelregeln.MassMax or > Pruefmittelregeln.MassMax ? "Dieser Wert ist zu groß." : wert is { } w && !Kalibrierplan.Genau(w) ? "Höchstens 6 Nachkommastellen." : null;

    internal static string? Unsicherheit(decimal? wert) => wert is <= 0m ? "Größer als 0." : Messwert(wert);

    internal static string? Temperatur(decimal? wert) => wert is < -50m or > 100m ? "Von −50 bis 100 °C." : wert is { } w && decimal.Round(w, 2) != w ? "Höchstens 2 Nachkommastellen." : null;

    internal static string? Feuchte(decimal? wert) => wert is < 0m or > 100m ? "Von 0 bis 100 %." : wert is { } w && decimal.Round(w, 2) != w ? "Höchstens 2 Nachkommastellen." : null;

    private static void Plan(Dictionary<string, string> f, Kalibrierweg? weg, int? intervall, bool offen)
    {
        if (weg is not { } w || !Enum.IsDefined(w) || w == Kalibrierweg.Keiner)
        {
            f["weg"] = "Bitte wählen, wie kalibriert wird. Ohne Kalibrierung geht es nur als Hilfsmittel.";
        }
        if (intervall is < 1 or > Pruefmittelregeln.IntervallMax || (intervall is null && !offen))
        {
            f["intervallMonate"] = $"Eine ganze Zahl von 1 bis {Pruefmittelregeln.IntervallMax} Monaten.";
        }
    }

    private static void Masse(Dictionary<string, string> f, decimal? von, decimal? bis, string? einheit, decimal? aufloesung, decimal? fest, decimal? jeLaenge)
    {
        if (Pruefmittelregeln.Leer(einheit) is { } e ? !Pruefmittelregeln.Einheiten.Contains(e) : von is not null || bis is not null || aufloesung is not null || fest is not null)
        {
            f["einheit"] = "Bitte die Einheit wählen.";
        }
        foreach (var (feld, wert) in new[] { ("messbereichVon", von), ("messbereichBis", bis) })
        {
            if (wert is < -Pruefmittelregeln.MassMax or > Pruefmittelregeln.MassMax)
            {
                f[feld] = "Dieser Wert ist zu groß.";
            }
        }
        if (von is { } v && bis is { } b && b <= v)
        {
            f["messbereichBis"] = "Das Ende des Messbereichs liegt über seinem Anfang.";
        }
        if (aufloesung is <= 0m or > Pruefmittelregeln.MassMax)
        {
            f["aufloesung"] = "Größer als 0.";
        }
        if (fest is < 0m or > Pruefmittelregeln.MassMax)
        {
            f["fehlergrenzeFest"] = "0 oder größer.";
        }
        if (jeLaenge is < 0m or > 1m || (jeLaenge > 0m && fest is null))
        {
            f["fehlergrenzeJeLaenge"] = fest is null ? "Nur zusammen mit dem festen Teil." : "Von 0 bis 1.";
        }
    }

    internal static void Text(Dictionary<string, string> f, string feld, string? wert, int laenge = Pruefmittelregeln.TextMaxLaenge)
    {
        if (wert?.Trim().Length > laenge)
        {
            f[feld] = $"Höchstens {laenge} Zeichen.";
        }
    }
}
