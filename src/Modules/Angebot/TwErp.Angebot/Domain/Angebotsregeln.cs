using System.Globalization;
using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Domain;

/// <summary>
/// Status einer Angebotsversion. „Abgelaufen“ ist keiner: Das ergibt sich aus „gültig bis“ und dem heutigen Tag, und das Angebot lässt sich trotzdem noch annehmen. Die Freigabe durch eine zweite
/// Person steht daneben (<see cref="Freigabestatus"/>), denn das Angebot bleibt dabei ein Entwurf.
/// </summary>
public enum Angebotsstatus
{
    Entwurf,

    /// <summary>Ausgegeben: PDF erzeugt und abgelegt, der Inhalt ist fest.</summary>
    Freigegeben,
    Versendet,

    /// <summary>Eine neuere Version ist versendet.</summary>
    Abgeloest,

    /// <summary>Entwurf, der nicht weitergeführt wird.</summary>
    Verworfen,

    /// <summary>Alle Positionen sind bestellt; auf Wunsch angebotene zählen nicht.</summary>
    Angenommen,
    TeilweiseAngenommen,
    Abgesagt,
}

public enum Angebotspositionsart
{
    /// <summary>Teil mit Preisen aus einer freigegebenen Kalkulation.</summary>
    Kalkulation,

    /// <summary>Einmalkosten aus der Kalkulation, die nicht im Stückpreis stecken.</summary>
    Einmalkosten,

    /// <summary>Freie Position: Preis von Hand mit Grund.</summary>
    Frei,

    /// <summary>Zuschnitt nach Maß: eine Position auf dem Plattenartikel, Preis aus der Preisauskunft.</summary>
    Zuschnitt,

    /// <summary>Lagerartikel mit Preis aus der Preisauskunft.</summary>
    Artikel,

    /// <summary>Nur Text, ohne Menge und Preis.</summary>
    Text,
}

public enum Versandweg
{
    EMail,
    Post,
    Portal,
    Persoenlich,
}

/// <summary>Wem ein bezahltes Werkzeug oder eine Vorrichtung gehört; ohne Angabe sagt das Angebot nichts dazu.</summary>
public enum Werkzeugeigentum
{
    Kunde,
    Lieferant,
}

/// <summary>Grenzen, Statusfolge und Klartexte des Angebots.</summary>
public static class Angebotsregeln
{
    public const string Nummernkreis = "angebot.angebot";
    public const string Nummernformat = "{N:7}";
    public const long NummerVon = 2_000_001;
    public const long NummerBis = 2_999_999;

    public const int NummerMaxLaenge = 20;
    public const int NameMaxLaenge = 100;
    public const int TelefonMaxLaenge = 40;
    public const int KundeMaxLaenge = 100;
    public const int ReferenzMaxLaenge = 100;
    public const int BezeichnungMaxLaenge = 200;
    public const int PositionstextMaxLaenge = 1000;

    /// <summary>Der Belegdienst nimmt 40 Zeilen je Position, Zeichnung, Sachnummer und offene Mengen eingeschlossen.</summary>
    public const int PositionstextMaxZeilen = 25;
    public const int SchluesselMaxLaenge = 60;

    /// <summary>Werkstoff und Oberfläche an der Position; Platz für die 100 Zeichen der Anfrage und die Werkstoffnummer.</summary>
    /// <summary>Länge, Breite und Dicke eines Zuschnitts in mm.</summary>
    public const decimal MassMax = 100_000m;

    public const int AngabeMaxLaenge = 120;
    public const decimal GewichtMax = 999_999m;
    public const int AnschriftZeilenMax = 8;
    public const int AnschriftZeileMaxLaenge = 100;
    public const int AnschriftMaxLaenge = (AnschriftZeilenMax * (AnschriftZeileMaxLaenge + 1)) - 1;
    public const int BedingungMaxLaenge = 500;
    public const int BelegtextMaxLaenge = 6000;
    public const int GrundMaxLaenge = 200;
    public const int NotizMaxLaenge = 1000;
    public const int EmpfaengerMaxLaenge = 200;
    public const int PositionenMax = 600;
    public const int MengenzeilenMax = 10;
    public const int LieferzeitMaxAt = 999;
    public const int GueltigkeitMaxTage = 730;
    public const decimal MengeMax = 99_999_999m;
    public const decimal PreisMax = 99_999_999.99m;

    /// <summary>Ab Werk; je Mandant einstellbar (entschieden 23.12.2026).</summary>
    public const int GueltigkeitTage = 30;

    /// <summary>Positionen zählen in Zehnerschritten, damit eine dazwischen passt.</summary>
    public const int Schritt = 10;

    /// <summary>Sprachen, in denen es Belege gibt. Wer weder Deutsch noch Englisch als Belegsprache hat, bekommt den englischen.</summary>
    public static IReadOnlyList<string> Sprachen { get; } = ["de", "en"];

    public static string Belegsprache(string? kunde) => kunde is null or "de" ? "de" : "en";

    /// <summary>Text einer Position, die wir nicht anbieten.</summary>
    public static string Absage(bool englisch) => englisch ? "We do not quote this item." : "Diese Position bieten wir nicht an.";

    /// <summary>Menge am Feld: größer als 0, nicht zu groß, Zählbares nur ganz. Gilt für Angebot und Bestellung.</summary>
    public static string? Mengenfehler(decimal menge, string einheit) =>
        menge <= 0 ? "Die Menge fehlt." : menge > MengeMax ? "Die Menge ist zu groß." : Einheiten.Genauigkeit(new(menge, einheit));

    /// <summary>Hat die Anschrift alles für einen Brief? Name, Straße und Ort sind drei Zeilen; ohne Hausnummer und Postleitzahl fehlt etwas.</summary>
    public static bool AnschriftVollstaendig(string anschrift)
    {
        ArgumentNullException.ThrowIfNull(anschrift);
        var zeilen = anschrift.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return zeilen.Length >= 3 && zeilen.Skip(1).Any(z => z.Any(char.IsAsciiDigit));
    }

    /// <summary>Letzter Tag der Gültigkeit: 12.01. + 30 Tage = 11.02.</summary>
    public static DateOnly GueltigBis(DateOnly angebotsdatum, int tage) => angebotsdatum.AddDays(tage);

    public static bool Abgelaufen(DateOnly gueltigBis, DateOnly heute) => heute > gueltigBis;

    /// <summary>Nur ein Entwurf lässt sich ändern.</summary>
    public static bool Aenderbar(Angebotsstatus status) => status == Angebotsstatus.Entwurf;

    /// <summary>Entwurf, freigegeben oder versendet: Das Angebot läuft noch.</summary>
    public static bool Laufend(Angebotsstatus status) => status is Angebotsstatus.Entwurf or Angebotsstatus.Freigegeben or Angebotsstatus.Versendet;

    /// <summary>Beim Kunden und noch ohne Antwort.</summary>
    public static bool Offen(Angebotsstatus status) => status is Angebotsstatus.Freigegeben or Angebotsstatus.Versendet;

    public static bool Abgeschlossen(Angebotsstatus status) => status is Angebotsstatus.Angenommen or Angebotsstatus.TeilweiseAngenommen or Angebotsstatus.Abgesagt;

    public static bool DarfWechseln(Angebotsstatus von, Angebotsstatus nach) => (von, nach) switch
    {
        (Angebotsstatus.Entwurf, Angebotsstatus.Freigegeben or Angebotsstatus.Verworfen) => true,
        (Angebotsstatus.Freigegeben, Angebotsstatus.Versendet or Angebotsstatus.Abgeloest) => true,
        (Angebotsstatus.Versendet, Angebotsstatus.Abgeloest) => true,
        // Wer bestellt oder absagt, hat das Angebot; „Versendet“ hat dann nur niemand gemeldet.
        (Angebotsstatus.Freigegeben or Angebotsstatus.Versendet, Angebotsstatus.Angenommen or Angebotsstatus.TeilweiseAngenommen or Angebotsstatus.Abgesagt) => true,
        (Angebotsstatus.Angenommen or Angebotsstatus.TeilweiseAngenommen or Angebotsstatus.Abgesagt, Angebotsstatus.Freigegeben or Angebotsstatus.Versendet) => true,
        // Bestellung wieder geöffnet, der Kunde hat inzwischen eine neuere Version.
        (Angebotsstatus.Angenommen or Angebotsstatus.TeilweiseAngenommen, Angebotsstatus.Abgeloest) => true,
        _ => false,
    };

    public static string Text(Angebotsstatus status) => status switch
    {
        Angebotsstatus.Entwurf => "ein Entwurf",
        Angebotsstatus.Freigegeben => "ausgegeben",
        Angebotsstatus.Versendet => "versendet",
        Angebotsstatus.Abgeloest => "durch eine neuere Version abgelöst",
        Angebotsstatus.Angenommen => "angenommen",
        Angebotsstatus.TeilweiseAngenommen => "teilweise angenommen",
        Angebotsstatus.Abgesagt => "abgesagt",
        _ => "verworfen",
    };

    /// <summary>Nächste freie Nummer in Zehnerschritten nach der höchsten.</summary>
    public static int NaechsteNummer(IEnumerable<int> vergeben) => (vergeben.DefaultIfEmpty(0).Max() / Schritt * Schritt) + Schritt;

    public static string Kennung(string nummer, int version) => string.Create(CultureInfo.InvariantCulture, $"{nummer}/{version}");

    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>Anzeige von Zahlen in Hinweisen und im Beleg.</summary>
public static class Angebotstext
{
    public static CultureInfo De { get; } = CultureInfo.GetCultureInfo("de-DE");

    public static string Betrag(decimal wert) => wert.ToString("N2", De);

    public static string Zahl(decimal wert) => wert.ToString("#,##0.######", De);

    public static string Prozent(decimal wert) => Math.Round(wert, 1, MidpointRounding.AwayFromZero).ToString("0.#", De) + "\u00a0%";

    public static string Tag(DateOnly tag, bool englisch = false) => englisch ? tag.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : tag.ToString("dd.MM.yyyy", De);
}
