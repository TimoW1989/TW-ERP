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
        }
        return f;
    }

    public static Dictionary<string, string> Pruefen(Typeingabe e)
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
        }
        return f;
    }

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
