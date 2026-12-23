using System.Globalization;
using System.Text;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>
/// CSV für deutsche Tabellenprogramme: Semikolon, Dezimalkomma, CRLF, UTF-8 mit Kennung. Texte, die ein Tabellenprogramm als Formel ausführen würde,
/// bekommen ein Hochkomma vorangestellt; Zahlen schreibt nur das Programm selbst.
/// </summary>
public sealed class CsvAusgabe
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private readonly StringBuilder _text = new();
    private bool _zeile;

    public CsvAusgabe Text(string? wert) => Zelle(Entschaerft(wert ?? ""));

    public CsvAusgabe Zahl(decimal? wert, string format = "0.00") => Zelle(wert?.ToString(format, De) ?? "");

    public CsvAusgabe Ganz(int? wert) => Zelle(wert?.ToString(CultureInfo.InvariantCulture) ?? "");

    public CsvAusgabe Tag(DateOnly? wert) => Zelle(wert?.ToString("dd.MM.yyyy", De) ?? "");

    public CsvAusgabe Ende()
    {
        _text.Append("\r\n");
        _zeile = false;
        return this;
    }

    public byte[] Bytes() => [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(_text.ToString())];

    public override string ToString() => _text.ToString();

    /// <summary>
    /// Formelzeichen am Anfang, auch hinter Leerraum, den manche Programme übergehen: =, +, -, @ sowie ihre vollbreiten Formen, Tabulator und Umbruch.
    /// </summary>
    public static string Entschaerft(string wert)
    {
        ArgumentNullException.ThrowIfNull(wert);
        var kern = wert.TrimStart();
        return (kern.Length > 0 && kern[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠') || (wert.Length > 0 && wert[0] is '\t' or '\r' or '\n') ? "'" + wert : wert;
    }

    private CsvAusgabe Zelle(string wert)
    {
        if (_zeile)
        {
            _text.Append(';');
        }
        _zeile = true;
        // Umbrüche in Zellen zerreißen einfache Leser; ein Leerzeichen sagt dasselbe.
        var t = wert.ReplaceLineEndings(" ");
        _text.Append(t.AsSpan().IndexOfAny(";\"\r\n\t") >= 0 ? $"\"{t.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : t);
        return this;
    }
}
