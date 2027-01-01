using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace TwErp.Dms.Domain.Auslesen;

// Format zwischen Host und Leseprozess (twerp-auslesen). Diese Datei ist in beide Projekte eingebunden, damit es nur eine Fassung gibt.
// Alles, was der Leseprozess liefert, stammt aus einer fremden Datei: Der Host prüft es mit Rohpruefung, bevor er es benutzt.

/// <summary>Was der Leseprozess mit der Datei anfangen konnte.</summary>
internal enum Rohbefund
{
    Gelesen,

    /// <summary>Mit Kennwort geschützt oder unbekannt verschlüsselt.</summary>
    Geschuetzt,
    Beschaedigt,
    NichtUnterstuetzt,
}

/// <summary>Woher die Wörter einer Seite stammen.</summary>
internal enum Textquelle
{
    Keine,

    /// <summary>Sichtbarer Text der Datei, Zeichen für Zeichen richtig.</summary>
    Text,

    /// <summary>Aus einem Bild erkannt, vom Leseprozess oder schon vom Scanner (unsichtbare Textebene).</summary>
    Texterkennung,
}

/// <summary>Wort mit Lage in mm ab der linken oberen Ecke der Seite in Leserichtung.</summary>
/// <param name="S">Sicherheit der Texterkennung, 0 bis 100; Text aus der Datei hat 100.</param>
internal sealed record Rohwort(string T, double X, double Y, double B, double H, int S = 100);

/// <summary>Waagerechte oder senkrechte Linie in mm.</summary>
internal sealed record Rohlinie(double X1, double Y1, double X2, double Y2);

/// <param name="Breite">Breite in mm in Leserichtung.</param>
/// <param name="Drehung">So viele Grad im Uhrzeigersinn ist die angezeigte Seite gedreht, damit sie lesbar steht (0, 90, 180, 270).</param>
/// <param name="Schiefe">Um so viele Grad wurde ein schiefer Scan danach um die Seitenmitte gerade gedreht (im Uhrzeigersinn).</param>
/// <param name="Bild">Bei Texterkennung: das wievielte Bild (ab 0) zu Wörtern und Linien gehört; sonst -1.</param>
internal sealed record Rohseite(int Nummer, double Breite, double Hoehe, int Drehung, double Schiefe, Textquelle Quelle, IReadOnlyList<Rohwort> Woerter, IReadOnlyList<Rohlinie> Linien, int Bild = -1);

/// <summary>Angaben aus dem Kopf und den Produktsätzen einer STEP-Datei.</summary>
/// <param name="Einheit">Längeneinheit: mm, cm, m oder inch; null, wenn nicht eindeutig.</param>
internal sealed record Rohstep(string? Schema, string? Dateiname, string? Einheit, IReadOnlyList<string> Produkte);

/// <summary>Zeile einer E-Mail.</summary>
/// <param name="T">Text der Zeile; bei einer Tabellenzeile die Zellen mit Tabulator.</param>
/// <param name="Z">Zellen, wenn die Zeile zu einer HTML-Tabelle mit Daten gehört.</param>
/// <param name="Tab">Laufende Nummer dieser Tabelle ab 1, sonst 0.</param>
/// <param name="Q">Steht in einem Zitat (blockquote).</param>
internal sealed record Rohzeile(string T, IReadOnlyList<string>? Z = null, int Tab = 0, bool Q = false);

/// <param name="Nummer">Ab 1; damit wird der Inhalt einzeln geholt.</param>
/// <param name="Eingebettet">Bild im Text (Logo in der Signatur), kein Anhang im Sinne des Absenders.</param>
internal sealed record Rohanhang(int Nummer, string? Name, string? Art, long Groesse, bool Eingebettet);

/// <param name="Datum">Tag des Absendens beim Absender, <c>JJJJ-MM-TT</c>; kennt die Datei nur den Zeitpunkt, <c>JJJJ-MM-TTThh:mmZ</c>. Null, wenn er fehlt oder unsinnig ist.</param>
/// <param name="NurFormatiert">Der Text liegt nur in einer Form vor, die nicht gelesen wird (RTF).</param>
/// <param name="Gekuerzt">Text, Anhänge oder Verschachtelung sprengen die Grenzen; der Rest fehlt.</param>
internal sealed record Rohmail(
    string? Betreff, string? AbsenderName, string? AbsenderAdresse, string? Datum, IReadOnlyList<Rohzeile> Zeilen, IReadOnlyList<Rohanhang> Anhaenge, bool NurFormatiert = false, bool Gekuerzt = false);

/// <param name="Seitenzahl">Alle Seiten der Datei; gelesen sind höchstens so viele wie erlaubt.</param>
internal sealed record Rohdokument(Rohbefund Befund, int Seitenzahl, IReadOnlyList<Rohseite> Seiten, Rohstep? Step = null, Rohmail? Mail = null);

/// <summary>Grenzen, die beide Seiten einhalten.</summary>
internal static class Rohgrenzen
{
    public const int MaxWoerter = 20_000;
    public const int MaxLinien = 6_000;
    public const int MaxWortlaenge = 120;
    public const int MaxProdukte = 50;
    public const int MaxAusgabeBytes = 32 * 1024 * 1024;

    public const int MaxZeilen = 5_000;
    public const int MaxZeilenlaenge = 2_000;
    public const int MaxZellen = 40;

    /// <summary>Teile einer Mail samt Verschachtelung; darüber hinaus wird nichts mehr gelesen.</summary>
    public const int MaxTeile = 300;
    public const int MaxTiefe = 12;
    public const int MaxAnhaenge = 60;

    /// <summary>Kantenlänge, die größer ist als jedes Zeichnungsblatt (A0 lang).</summary>
    public const double MaxBlattMm = 5_000;

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.General) { MaxDepth = 8 };
}

/// <summary>
/// Gespräch zwischen Host und Leseprozess über dessen Ein- und Ausgabe, Zahlen in der Bytefolge des Rechners. Host: Länge (8 Bytes) und Datei.
/// Leseprozess: beliebig viele Bilder zur Texterkennung (<see cref="Bild"/>, Breite, Höhe, dpi, Art, Bildpunkte), auf die der Host jeweils mit
/// Länge (4 Bytes, -1 = nicht möglich) und Ergebnistext antwortet, zuletzt <see cref="Ende"/>, Länge und <see cref="Rohdokument"/> als JSON.
/// Die Texterkennung startet der Host, weil der Leseprozess nach dem Start weder Dateien noch Programme öffnen darf.
/// </summary>
internal static class Leserahmen
{
    public const byte Bild = (byte)'B';
    public const byte Ende = (byte)'E';

    /// <summary>Inhalt eines Mailanhangs: <see cref="Anhang"/>, Länge (4 Bytes), Bytes.</summary>
    public const byte Anhang = (byte)'A';

    public const int MaxBildpunkte = 18_200_000;
    public const int MaxBilderJeSeite = 8;

    /// <summary>Bild einer Seite zum Ansehen: <see cref="Bild"/>, Breite, Höhe, Bildpunkte.</summary>
    public const int MaxAnzeigepunkte = 8_000_000;
    public const int MaxErgebnisBytes = 8 * 1024 * 1024;

    /// <summary>Lesarten: verstreuter Text, ein Block, eine Zeile, eine Zeile nur aus Zahl, Einheit und Maßstabszeichen.</summary>
    public const int ArtVerstreut = 11, ArtBlock = 6, ArtZeile = 7, ArtZahl = 107;

    /// <summary>Aufruf der Texterkennung im Ordner mit Programm und Sprachdaten: Bild (BMP) von der Eingabe, Wörter mit Lage auf die Ausgabe.</summary>
    public static string[] Erkennungsargumente(int art, int dpi) =>
    [
        "stdin", "stdout", "--tessdata-dir", ".", "-l", "deu+eng", "--psm", (art % 100).ToString(CultureInfo.InvariantCulture), "--dpi", dpi.ToString(CultureInfo.InvariantCulture),
        "-c", "tessedit_create_tsv=1", "-c", "load_system_dawg=0", "-c", "load_freq_dawg=0",
        .. art == ArtZahl ? (string[])["-c", "tessedit_char_whitelist=0123456789.,:Mkg"] : [],
    ];

    /// <summary>
    /// Bild für die Texterkennung als BMP mit 256 Graustufen: das einzige einfache Format, das sie ohne Hilfsdatei liest, und Dateien darf sie
    /// nicht anlegen.
    /// </summary>
    public static byte[] AlsBmp(ReadOnlySpan<byte> punkte, int breite, int hoehe)
    {
        const int kopf = 14 + 40 + (256 * 4);
        var zeile = (breite + 3) / 4 * 4;
        var bmp = new byte[kopf + (zeile * hoehe)];
        void Zahl(int stelle, int wert) => BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(stelle), wert);
        (bmp[0], bmp[1]) = ((byte)'B', (byte)'M');
        Zahl(2, bmp.Length);
        Zahl(10, kopf);
        Zahl(14, 40);
        Zahl(18, breite);
        Zahl(22, hoehe);
        Zahl(26, 1 | (8 << 16)); // eine Ebene, 8 Bit
        Zahl(34, zeile * hoehe);
        Zahl(46, 256);
        for (var i = 0; i < 256; i++)
        {
            Zahl(54 + (4 * i), i * 0x010101);
        }
        for (var y = 0; y < hoehe; y++)
        {
            punkte.Slice(y * breite, breite).CopyTo(bmp.AsSpan(kopf + ((hoehe - 1 - y) * zeile)));
        }
        return bmp;
    }
}
