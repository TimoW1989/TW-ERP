using TwErp.Partner.Contracts;

namespace TwErp.Partner.Domain.Import;

/// <summary>Angaben einer Zeile nach dem Lesen deutscher Schreibweisen; geprüft wie eine Erfassung von Hand.</summary>
internal sealed record Importsatz(int Zeile, string? Name, string? Name2, string? Kurzname, string? Strasse, string? Plz, string? Ort, string Land, string? Telefon, string? EMail, string? UstIdNr,
    string? Steuernummer, string? Debitorennummer, string? Kreditorennummer, string? Zahlungsbedingung, string? Lieferbedingung, IReadOnlyList<Partnerrolle> Rollen, string? Bemerkung,
    string? Ansprechpartner, string? PersonTelefon, string? PersonEMail, decimal? MindestauftragswertEuro = null)
{
    public string Namensschluessel { get; } = Namensform.Schluessel(Name);

    public string? Ortschluessel { get; } = string.Concat(Namensform.Falten(Ort).Where(char.IsLetterOrDigit)) is { Length: > 0 } s ? s : null;
}

/// <summary>Zellen einer Zeile nach der Spaltenzuordnung zu einem <see cref="Importsatz"/>.</summary>
internal static class Importleser
{
    private static readonly Dictionary<string, Partnerrolle> Rollennamen = new (Partnerrolle Rolle, string[] Namen)[]
    {
        (Partnerrolle.Kunde, ["kunde", "kunden", "k", "debitor", "d", "interessent", "customer"]),
        (Partnerrolle.Lieferant, ["lieferant", "lieferanten", "l", "kreditor", "supplier"]),
        (Partnerrolle.Fremdbearbeiter, ["fremdbearbeiter", "f", "lohnbearbeiter"]),
        (Partnerrolle.Spediteur, ["spediteur", "spedition", "s"]),
    }.SelectMany(g => g.Namen, (g, name) => (g.Rolle, Name: name)).ToDictionary(x => x.Name, x => x.Rolle, StringComparer.Ordinal);

    public static bool IstRolle(string text) => Rollennamen.ContainsKey(Importspalten.Schluessel(text));

    private static readonly Dictionary<string, string> Laendernamen = Laendernamenliste();

    private static Dictionary<string, string> Laendernamenliste()
    {
        var namen = Laender.Alle.ToDictionary(l => Importspalten.Schluessel(l.Name), l => l.Kennung, StringComparer.Ordinal);
        // Kfz-Kennzeichen, dreistellige Kürzel und englische Namen, soweit sie in deutschen Listen üblich sind.
        foreach (var (name, kennung) in new[]
        {
            ("d", "DE"), ("deu", "DE"), ("brd", "DE"), ("bundesrepublikdeutschland", "DE"), ("germany", "DE"), ("a", "AT"), ("aut", "AT"), ("austria", "AT"), ("che", "CH"), ("switzerland", "CH"),
            ("f", "FR"), ("fra", "FR"), ("france", "FR"), ("i", "IT"), ("ita", "IT"), ("italy", "IT"), ("nld", "NL"), ("holland", "NL"), ("netherlands", "NL"), ("b", "BE"), ("bel", "BE"), ("belgium", "BE"),
            ("l", "LU"), ("lux", "LU"), ("pol", "PL"), ("poland", "PL"), ("cze", "CZ"), ("tschechischerepublik", "CZ"), ("dnk", "DK"), ("denmark", "DK"), ("e", "ES"), ("esp", "ES"), ("spain", "ES"),
            ("uk", "GB"), ("gbr", "GB"), ("england", "GB"), ("vereinigteskoenigreich", "GB"), ("usa", "US"), ("vereinigtestaaten", "US"), ("h", "HU"), ("hun", "HU"), ("s", "SE"), ("swe", "SE"), ("fl", "LI"),
        })
        {
            namen[name] = kennung;
        }
        return namen;
    }

    /// <summary>Liest eine Zeile. Fehler und Hinweise je Feld; nicht Lesbares steht im Satz, wie es dasteht, damit die Prüfung es nennt.</summary>
    public static (Importsatz Satz, Dictionary<string, string> Fehler, List<string> Hinweise) Lesen(Dateizeile zeile, IReadOnlyList<Importfeld> spalten, Partnerrolle vorgabe)
    {
        ArgumentNullException.ThrowIfNull(zeile);
        ArgumentNullException.ThrowIfNull(spalten);
        var fehler = new Dictionary<string, string>(StringComparer.Ordinal);
        var hinweise = new List<string>();
        string? Wert(Importfeld feld)
        {
            for (var i = 0; i < spalten.Count && i < zeile.Zellen.Count; i++)
            {
                if (spalten[i] == feld && Partnerregeln.Leer(zeile.Zellen[i]) is { } w)
                {
                    return w;
                }
            }
            return null;
        }

        var land = Laender.Inland;
        if (Wert(Importfeld.Land) is { } angabe)
        {
            var kurz = angabe.ToUpperInvariant();
            land = Laender.Finde(kurz) is not null ? kurz : Laendernamen.GetValueOrDefault(Importspalten.Schluessel(angabe)) ?? "";
            if (land.Length == 0)
            {
                fehler["land"] = $"Das Land „{Kurz(angabe)}“ ist nicht bekannt.";
            }
        }
        var (plz, ort) = Partnerregeln.TrennePlz(Wert(Importfeld.Plz), Wert(Importfeld.Ort));
        // „D-12345“ und „DE 12345“
        if (plz is not null && land.Length > 0 && plz.IndexOf('-', StringComparison.Ordinal) is > 0 and <= 3 and var strich && plz[..strich].All(char.IsLetter))
        {
            plz = Partnerregeln.Leer(plz[(strich + 1)..]);
        }
        // Tabellenprogramme lesen die PLZ als Zahl und verlieren die führende Null.
        if (land == Laender.Inland && plz is { Length: 4 } && plz.All(char.IsAsciiDigit))
        {
            hinweise.Add($"PLZ {plz} zu 0{plz} ergänzt");
            plz = "0" + plz;
        }
        var telefon = Telefon(Wert(Importfeld.Telefon), "telefon", fehler);
        var strasse = Wert(Importfeld.Strasse);
        if (Wert(Importfeld.Hausnummer) is { } hausnummer)
        {
            strasse = strasse is null ? hausnummer : $"{strasse} {hausnummer}";
        }
        var rollen = new List<Partnerrolle>();
        foreach (var teil in (Wert(Importfeld.Rolle) ?? "").Split([',', ';', '/', '+', '|', '&'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (Rollennamen.TryGetValue(Importspalten.Schluessel(teil), out var rolle))
            {
                rollen.Add(rolle);
            }
            else
            {
                fehler["rolle"] = $"Die Rolle „{Kurz(teil)}“ gibt es nicht (Kunde, Lieferant, Fremdbearbeiter, Spediteur).";
            }
        }
        var person = Wert(Importfeld.Ansprechpartner);
        var (personTelefon, personMail) = (Telefon(Wert(Importfeld.AnsprechpartnerTelefon), "ansprechpartnerTelefon", fehler), Wert(Importfeld.AnsprechpartnerEMail));
        if (person is null && (personTelefon ?? personMail) is not null)
        {
            hinweise.Add("Kontaktdaten der Person ohne Namen werden nicht übernommen");
            (personTelefon, personMail) = (null, null);
        }
        decimal? mindestwert = null;
        if (Wert(Importfeld.Mindestauftragswert) is { } betrag)
        {
            mindestwert = Mindestwert.Lesen(betrag);
            if (mindestwert is null)
            {
                fehler["mindestauftragswert"] = $"Der Mindestauftragswert „{Kurz(betrag)}“ ist kein Betrag von 0 bis 9.999.999 € (z. B. 250 oder 1.250,50).";
            }
            else if (!(rollen.Count == 0 ? vorgabe == Partnerrolle.Kunde : rollen.Contains(Partnerrolle.Kunde)))
            {
                hinweise.Add("Mindestauftragswert gilt nur für Kunden und wird nicht übernommen");
                mindestwert = null;
            }
        }
        return (new(zeile.Nummer, Wert(Importfeld.Name), Wert(Importfeld.Name2), Wert(Importfeld.Kurzname), strasse, plz, ort, land, telefon, Wert(Importfeld.EMail), UstIdNr.Normalisieren(Wert(Importfeld.UstIdNr)),
            Wert(Importfeld.Steuernummer), Wert(Importfeld.Debitorennummer), Wert(Importfeld.Kreditorennummer), Wert(Importfeld.Zahlungsbedingung), Wert(Importfeld.Lieferbedingung),
            rollen.Count == 0 ? [vorgabe] : [.. rollen.Distinct().Order()], Wert(Importfeld.Bemerkung), person, personTelefon, personMail, mindestwert), fehler, hinweise);
    }

    /// <summary>„4,93012E+11“: Das Tabellenprogramm hat die Ziffern verloren, raten hilft nicht.</summary>
    private static string? Telefon(string? wert, string feld, Dictionary<string, string> fehler)
    {
        if (wert is not null && wert.Contains("E+", StringComparison.OrdinalIgnoreCase) && wert.All(z => char.IsAsciiDigit(z) || z is ',' or '.' or '+' or 'E' or 'e'))
        {
            fehler[feld] = $"„{Kurz(wert)}“ ist eine gerundete Zahl. Die Spalte im Tabellenprogramm als Text speichern.";
            return null;
        }
        return wert;
    }

    private static string Kurz(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
