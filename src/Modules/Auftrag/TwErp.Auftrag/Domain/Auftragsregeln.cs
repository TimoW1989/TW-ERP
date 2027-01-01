using System.Globalization;
using TwErp.Kernel.Mengen;

namespace TwErp.Auftrag.Domain;

/// <summary>Alle drei teilen sich Tabelle und Nummernkreis.</summary>
public enum Auftragsart
{
    Auftrag,

    /// <summary>Menge, Preis und Laufzeit ohne Termine. Aus ihm wird nicht gefertigt und nicht geliefert.</summary>
    Rahmen,

    /// <summary>Bestellung aus einem Rahmen, zu dessen Preis; sonst ein Auftrag wie jeder andere.</summary>
    Abruf,
}

public enum Auftragsstatus
{
    /// <summary>Noch keine Auftragsbestätigung; alles lässt sich ändern.</summary>
    Erfasst,
    Bestaetigt,
    Teilgeliefert,
    Geliefert,
    Abgeschlossen,
    Storniert,
}

public enum Positionsstatus
{
    Offen,
    Bestaetigt,
    Teilgeliefert,
    Geliefert,
    Berechnet,
    Storniert,
}

public enum Auftragspositionsart
{
    /// <summary>Teil nach Zeichnung; den Termin sagt die Arbeitsvorbereitung zu.</summary>
    Fertigteil,

    /// <summary>Lagerware ohne Zeichnung.</summary>
    Artikel,

    /// <summary>Zuschnitt nach Maß aus einer Platte.</summary>
    Zuschnitt,
    Einmalkosten,

    /// <summary>Lieferung oder Leistung ohne Artikel.</summary>
    Frei,
    Text,
}

public enum Bestellart
{
    Schriftlich,

    /// <summary>Am Telefon, mit dem Namen des Bestellers; die Auftragsbestätigung ist dann der Beleg.</summary>
    Telefonisch,
}

public enum Versandweg
{
    EMail,
    Post,
    Portal,
    Persoenlich,
}

/// <summary>Bei wem der Auftrag liegt.</summary>
public enum Wartestelle
{
    Vertrieb,

    /// <summary>Ein Termin ist zuzusagen.</summary>
    Arbeitsvorbereitung,
    Freigabe,
}

/// <summary>Grenzen und Klartexte des Auftrags.</summary>
public static class Auftragsregeln
{
    public const string Nummernkreis = "auftrag.auftrag";
    public const string Nummernformat = "{N:7}";
    public const long NummerVon = 3_000_001;
    public const long NummerBis = 3_999_999;

    public const int NummerMaxLaenge = 20;
    public const int NameMaxLaenge = 100;
    public const int TelefonMaxLaenge = 40;
    public const int ReferenzMaxLaenge = 100;
    public const int BestellpositionMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 200;
    public const int PositionstextMaxLaenge = 1000;
    public const int PositionstextMaxZeilen = 25;
    public const int SchluesselMaxLaenge = 60;
    public const int AngabeMaxLaenge = 120;
    public const int AnschriftZeilenMax = 8;
    public const int AnschriftZeileMaxLaenge = 100;
    public const int AnschriftMaxLaenge = (AnschriftZeilenMax * (AnschriftZeileMaxLaenge + 1)) - 1;
    public const int BedingungMaxLaenge = 500;
    public const int BelegtextMaxLaenge = 6000;
    public const int GrundMaxLaenge = 200;
    public const int EmpfaengerMaxLaenge = 200;
    public const int PositionenMax = 600;
    public const int LieferzeitMaxAt = 999;
    public const decimal MengeMax = 99_999_999m;
    public const decimal PreisMax = 99_999_999.99m;
    public const decimal MassMax = 100_000m;

    /// <summary>So weit darf ein Termin in der Zukunft liegen.</summary>
    public const int TerminMaxTage = 1100;

    /// <summary>Positionen zählen in Zehnerschritten, damit eine dazwischen passt.</summary>
    public const int Schritt = 10;

    public static CultureInfo De { get; } = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Liefert die Position etwas? Nur dann hat sie Einteilungen und einen Termin.</summary>
    public static bool Liefert(Auftragspositionsart art) => art is Auftragspositionsart.Fertigteil or Auftragspositionsart.Artikel or Auftragspositionsart.Zuschnitt or Auftragspositionsart.Frei;

    /// <summary>Großschrift ohne Leer- und Trennzeichen: „4500-123 / a“ und „4500123A“ sind dieselbe Bestellung. Dieselbe Regel wie bei der Annahme eines Angebots (Test).</summary>
    public static string? Bestellschluessel(string? nummer) => nummer is null ? null : new string([.. nummer.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]) is { Length: > 0 } s ? s : null;

    /// <summary>Menge am Feld: größer als 0, nicht zu groß, Zählbares nur ganz.</summary>
    public static string? Mengenfehler(decimal? menge, string einheit) =>
        menge is not { } m ? "Die Menge fehlt." : m <= 0 ? "Die Menge muss größer als 0 sein." : m > MengeMax ? "Die Menge ist zu groß." : Einheiten.Genauigkeit(new(m, einheit));

    /// <summary>Name, Straße und Ort sind drei Zeilen; ohne Hausnummer und Postleitzahl fehlt etwas.</summary>
    public static bool AnschriftVollstaendig(string anschrift)
    {
        ArgumentNullException.ThrowIfNull(anschrift);
        var zeilen = anschrift.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return zeilen.Length >= 3 && zeilen.Skip(1).Any(z => z.Any(char.IsAsciiDigit));
    }

    /// <summary>Nächste freie Nummer in Zehnerschritten nach der höchsten.</summary>
    public static int NaechsteNummer(IEnumerable<int> vergeben) => (vergeben.DefaultIfEmpty(0).Max() / Schritt * Schritt) + Schritt;

    public static string Text(Auftragsstatus status) => status switch
    {
        Auftragsstatus.Erfasst => "erfasst",
        Auftragsstatus.Bestaetigt => "bestätigt",
        Auftragsstatus.Teilgeliefert => "teilweise geliefert",
        Auftragsstatus.Geliefert => "geliefert",
        Auftragsstatus.Abgeschlossen => "abgeschlossen",
        _ => "storniert",
    };

    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static string? Kurz(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

    public static string Betrag(decimal wert) => wert.ToString("N2", De);

    public static string Zahl(decimal wert) => wert.ToString("#,##0.######", De);

    public static string Tag(DateOnly tag, bool englisch = false) => englisch ? tag.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : tag.ToString("dd.MM.yyyy", De);
}
