using TwErp.Partner.Contracts;

namespace TwErp.Partner.Domain;

/// <summary>Art einer Adresse. Fehlt Rechnungs-, Liefer- oder Abholadresse, gilt die Hauptadresse.</summary>
internal enum Adressart
{
    Haupt,
    Rechnung,
    Liefer,
    Abhol,
}

/// <summary>Aufgabe eines Ansprechpartners; mehrere möglich.</summary>
internal enum Kontaktaufgabe
{
    Einkauf,
    Technik,
    Qualitaet,
    Buchhaltung,
    Disposition,
    Geschaeftsfuehrung,
}

/// <summary>Belege, für die ein Ansprechpartner als Empfänger vorbelegt wird.</summary>
internal enum Empfangsbeleg
{
    Angebot,
    Auftragsbestaetigung,
    Rechnung,
    Reklamation,
}

/// <summary>Feldlängen, Pflichtangaben und Klartexte des Partnerstamms.</summary>
internal static class Partnerregeln
{
    public const string Nummernkreis = "partner.stamm";
    public const string Nummernformat = "{N:6}";
    public const int NummerVon = 100_000;
    public const int NummerBis = 999_999;

    public const int NameMaxLaenge = 80;
    public const int KurznameMaxLaenge = 30;
    public const int BemerkungMaxLaenge = 1000;
    public const int BuchungsnummerMaxLaenge = 15;
    public const int SteuernummerMaxLaenge = 20;
    public const int KontaktMaxLaenge = 120;
    public const int TelefonMaxLaenge = 40;
    public const int StrasseMaxLaenge = 80;
    public const int PlzMaxLaenge = 12;
    public const int OrtMaxLaenge = 60;
    public const int HinweisMaxLaenge = 200;
    public const int SchluesselMaxLaenge = 10;
    public const int GrundMaxLaenge = 200;

    /// <summary>Fremdleistungen zur Auswahl; Preise dazu führt die Kalkulation.</summary>
    public static IReadOnlyList<Vorgabewert> Verfahren { get; } =
    [
        new("Verzinken", "Verzinken"), new("Haerten", "Härten, Vergüten"), new("Beschichten", "Pulverbeschichten, Lackieren"), new("Eloxieren", "Eloxieren"),
        new("Schleifen", "Schleifen"), new("Erodieren", "Erodieren"), new("Laser", "Laserschneiden"), new("Wasserstrahl", "Wasserstrahlschneiden"), new("Schweissen", "Schweißen"),
        new("Strahlen", "Strahlen"), new("Pruefen", "Prüfen, Messen"), new("Sonstige", "Sonstige"),
    ];

    public static IReadOnlyList<Vorgabewert> Versandarten { get; } =
        [new("Spedition", "Spedition"), new("Paketdienst", "Paketdienst"), new("EigenerLkw", "eigener Lkw"), new("Abholung", "Kunde holt ab")];

    public static string Text(Partnerrolle r) => r.ToString();

    public static string Text(Rollenstatus s) => s == Rollenstatus.Aktiv ? "aktiv" : s.ToString();

    public static string Text(Adressart a) => a switch
    {
        Adressart.Haupt => "Hauptadresse",
        Adressart.Rechnung => "Rechnungsadresse",
        Adressart.Liefer => "Lieferadresse",
        _ => "Abholadresse",
    };

    public static string Text(Kontaktaufgabe a) => a switch
    {
        Kontaktaufgabe.Qualitaet => "Qualität",
        Kontaktaufgabe.Geschaeftsfuehrung => "Geschäftsführung",
        _ => a.ToString(),
    };

    public static string Text(Empfangsbeleg b) => b == Empfangsbeleg.Auftragsbestaetigung ? "Auftragsbestätigung" : b.ToString();

    public static string Text(Steuerfall f) => f switch
    {
        Steuerfall.EuMitUstIdNr => "EU mit USt-IdNr.",
        _ => f.ToString(),
    };

    /// <summary>Status, mit dem eine Rolle beginnt.</summary>
    public static Rollenstatus Anfangsstatus(Partnerrolle rolle) => rolle == Partnerrolle.Kunde ? Rollenstatus.Interessent : Rollenstatus.Angefragt;

    /// <summary>Kurzname für Listen, wenn keiner gepflegt ist: der Name ohne Rechtsform, gekürzt am Wortende.</summary>
    public static string Kurznamevorschlag(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var worte = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var schluessel = Namensform.Schluessel(name);
        // Kürzester Anfang mit demselben Vergleichsschlüssel: „Beispiel Fördertechnik“ aus „Beispiel Fördertechnik e. K.“.
        var anzahl = Enumerable.Range(1, worte.Length).First(n => n == worte.Length || Namensform.Schluessel(string.Join(' ', worte[..n])) == schluessel);
        var kurz = string.Join(' ', worte[..anzahl]).TrimEnd(',', '&', '+', ' ');
        while (kurz.Length > KurznameMaxLaenge)
        {
            var i = kurz[..KurznameMaxLaenge].LastIndexOf(' ');
            kurz = (i > 0 ? kurz[..i] : kurz[..KurznameMaxLaenge]).TrimEnd(',', '&', '+', ' ');
        }
        return kurz;
    }

    /// <summary>„12345 Musterstadt“ im Feld Ort → PLZ und Ort; eine eigene PLZ gewinnt.</summary>
    public static (string? Plz, string? Ort) TrennePlz(string? plz, string? ort)
    {
        var o = Leer(ort);
        if (Leer(plz) is { } p)
        {
            return (p, o);
        }
        var i = o?.IndexOf(' ', StringComparison.Ordinal) ?? -1;
        return i is >= 4 and <= 5 && o![..i].All(char.IsAsciiDigit) ? (o[..i], o[(i + 1)..].Trim()) : (null, o);
    }

    /// <summary>Getrimmt; leer → null.</summary>
    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>
    /// Was für den Status „aktiv“ noch fehlt, als Klartext. Verlangt wird nur, was der erste Beleg braucht; alles andere bleibt freiwillig.
    /// </summary>
    /// <param name="belegadresse">Es gibt eine vollständige Rechnungs- bzw. Hauptadresse (Straße, PLZ, Ort).</param>
    public static IReadOnlyList<string> Fehlt(Partnerrolle rolle, bool belegadresse, bool zahlungsbedingung, bool lieferbedingung, bool steuerfall)
    {
        var fehlt = new List<string>();
        if (!belegadresse)
        {
            fehlt.Add(rolle == Partnerrolle.Kunde ? "Rechnungsadresse mit Straße, PLZ und Ort (die Hauptadresse genügt)" : "Hauptadresse mit Straße, PLZ und Ort");
        }
        if (!zahlungsbedingung && rolle != Partnerrolle.Spediteur)
        {
            fehlt.Add("Zahlungsbedingung");
        }
        if (!lieferbedingung && rolle == Partnerrolle.Kunde)
        {
            fehlt.Add("Lieferbedingung");
        }
        if (!steuerfall && rolle == Partnerrolle.Kunde)
        {
            fehlt.Add("Steuerfall (im EU-Ausland die USt-IdNr.)");
        }
        return fehlt;
    }
}
