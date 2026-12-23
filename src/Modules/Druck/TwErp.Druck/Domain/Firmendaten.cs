using System.Text.RegularExpressions;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

internal enum Rechtsform
{
    GmbH,
    UG,
    AG,
    EK,
    OHG,
    KG,
    GmbHCoKG,
    Sonstige,
}

internal enum Funktion
{
    Geschaeftsfuehrung,
    Vorstand,
    Vorstandsvorsitz,
    Inhaber,
    PersoenlichHaftend,
}

/// <param name="Komplementaerin">Vertritt die persönlich haftende Gesellschafterin (GmbH &amp; Co. KG), nicht die Firma selbst.</param>
internal sealed record Vertreter(string Vorname, string Nachname, Funktion Funktion, bool Komplementaerin = false)
{
    public string Name => $"{Vorname} {Nachname}";
}

internal sealed record Komplementaerin(string? Firma = null, string? Sitz = null, string? Registergericht = null, string? Registernummer = null, string? Aufsichtsrat = null);

/// <summary>Angaben des Mandanten für seine Belege; null = nicht gepflegt, nie geraten.</summary>
internal sealed record Firmendaten
{
    public static Firmendaten Leer { get; } = new();

    public string? Firma { get; init; }

    public Rechtsform Rechtsform { get; init; }

    public string? Strasse { get; init; }

    public string? Plz { get; init; }

    public string? Ort { get; init; }

    public string? Sitz { get; init; }

    public string? Telefon { get; init; }

    public string? EMail { get; init; }

    public string? Internet { get; init; }

    public string? Registergericht { get; init; }

    public string? Registernummer { get; init; }

    /// <summary>Vor- und Zuname des Vorsitzes im Aufsichtsrat.</summary>
    public string? Aufsichtsrat { get; init; }

    public IReadOnlyList<Vertreter> Vertretung { get; init; } = [];

    public Komplementaerin Komplementaerin { get; init; } = new();

    public string? UstIdNr { get; init; }

    public string? Steuernummer { get; init; }

    public string? WirtschaftsIdNr { get; init; }

    /// <summary>Satz mit dem Verweis auf die Allgemeinen Geschäftsbedingungen.</summary>
    public string? Agb { get; init; }

    public string? AgbEn { get; init; }
}

/// <summary>Bankverbindung, soweit der Beleg sie braucht.</summary>
internal sealed record Bank(string Iban, string? Bic, string Name, string? Inhaber, string Waehrung, bool Standard, bool ImmerNennen, DateOnly? GueltigAb, DateOnly? GueltigBis, IReadOnlyList<Belegart> Belegarten)
{
    public bool Gilt(DateOnly am) => (GueltigAb is not { } ab || ab <= am) && (GueltigBis is not { } bis || bis >= am);
}

/// <summary>Was eine Rechtsform verlangt; steuert Prüfliste, Pflichtfelder der Pflege und Seitenfuß.</summary>
/// <param name="Bezeichnung">Muster, das die Firma enthalten muss; null = keines.</param>
/// <param name="Register">Abteilung des Handelsregisters; null = keine Registerpflicht.</param>
/// <param name="Funktionen">Wählbare Funktionen, die erste ist die Vorgabe.</param>
internal sealed record Rechtsformregel(Rechtsform Form, string Text, string Grundlage, string? Bezeichnung, string? Beispiel, string? Register, IReadOnlyList<Funktion> Funktionen, bool VertretungPflicht = false, bool AufsichtsratPflicht = false, string? Hinweis = null)
{
    public bool MitKomplementaerin => Form == Rechtsform.GmbHCoKG;

    private const string Haftungsbeschraenkt = @"\bg?GmbH\b|\bmbH\b|mit beschränkter Haftung|haftungsbeschränkt|\bAG\b|\bSE\b|Aktiengesellschaft";
    private const string HrAlle = "Alle Personen eintragen, mit mindestens einem ausgeschriebenen Vornamen.";

    public static IReadOnlyList<Rechtsformregel> Alle { get; } =
    [
        new(Rechtsform.GmbH, "GmbH", "§ 35a GmbHG", @"\bg?GmbH\b|\bmbH\b|mit beschränkter Haftung", "GmbH", "HRB", [Funktion.Geschaeftsfuehrung], VertretungPflicht: true, Hinweis: HrAlle),
        new(Rechtsform.UG, "UG (haftungsbeschränkt)", "§ 35a GmbHG", @"(\bUG|Unternehmergesellschaft)\s*\(haftungsbeschränkt\)", "UG (haftungsbeschränkt)", "HRB", [Funktion.Geschaeftsfuehrung], VertretungPflicht: true, Hinweis: HrAlle),
        new(Rechtsform.AG, "AG", "§ 80 AktG", @"\bAG\b|Aktiengesellschaft", "AG", "HRB", [Funktion.Vorstand, Funktion.Vorstandsvorsitz], VertretungPflicht: true, AufsichtsratPflicht: true, Hinweis: HrAlle + " Der Vorsitz des Vorstands ist als solcher zu bezeichnen."),
        new(Rechtsform.EK, "e. K.", "§ 37a HGB", @"\be\.\s*(K|Kfm|Kfr)\.|eingetragener? Kauf(mann|frau)", "e. K.", "HRA", [Funktion.Inhaber]),
        new(Rechtsform.OHG, "OHG", "§ 125 HGB", @"\bOHG\b|offene Handelsgesellschaft", "OHG", "HRA", [Funktion.PersoenlichHaftend], Hinweis: "Haftet keine natürliche Person persönlich, sind weitere Angaben nötig. Bitte fachkundig prüfen."),
        new(Rechtsform.KG, "KG", "§§ 125, 177a HGB", @"\bKG\b|Kommanditgesellschaft", "KG", "HRA", [Funktion.PersoenlichHaftend], Hinweis: "Haftet keine natürliche Person persönlich, bitte „GmbH & Co. KG“ wählen."),
        new(Rechtsform.GmbHCoKG, "GmbH & Co. KG", "§§ 125, 177a HGB", @"(" + Haftungsbeschraenkt + @").*(&|\bund\b)\s*Co\b.*(\bKG\b|Kommanditgesellschaft)", "GmbH & Co. KG", "HRA", [Funktion.Geschaeftsfuehrung], Hinweis: "Die Vertretung gehört zur Komplementärin. " + HrAlle),
        new(Rechtsform.Sonstige, "Sonstige", "–", null, null, null, [Funktion.Geschaeftsfuehrung, Funktion.Vorstand, Funktion.Vorstandsvorsitz, Funktion.Inhaber, Funktion.PersoenlichHaftend], Hinweis: "Für diese Rechtsform kennt das Programm nur Name und Anschrift als Pflicht. Bitte fachkundig prüfen."),
    ];

    public static Rechtsformregel Zu(Rechtsform form) => Alle.First(r => r.Form == form);

    public bool Benannt(string? firma) => Bezeichnung is null || Passt(firma, Bezeichnung);

    /// <summary>Die Komplementärin muss selbst haftungsbeschränkt firmieren.</summary>
    public static bool KomplementaerinBenannt(string? firma) => Passt(firma, Haftungsbeschraenkt);

    private static bool Passt(string? text, string muster) => text is not null && Regex.IsMatch(text, muster, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

/// <summary>Texte zur Anzeige und auf dem Beleg.</summary>
internal static class Funktionstexte
{
    public static string Text(this Funktion f, Belegsprache sprache = Belegsprache.De) => (f, sprache) switch
    {
        (Funktion.Geschaeftsfuehrung, Belegsprache.De) => "Geschäftsführung",
        (Funktion.Geschaeftsfuehrung, _) => "Managing directors",
        (Funktion.Vorstand, Belegsprache.De) => "Vorstand",
        (Funktion.Vorstand, _) => "Executive board",
        (Funktion.Vorstandsvorsitz, Belegsprache.De) => "Vorsitz des Vorstands",
        (Funktion.Vorstandsvorsitz, _) => "Chair of the executive board",
        (Funktion.Inhaber, Belegsprache.De) => "Inhaberschaft",
        (Funktion.Inhaber, _) => "Proprietor",
        (Funktion.PersoenlichHaftend, Belegsprache.De) => "Persönlich haftend",
        _ => "General partners",
    };
}
