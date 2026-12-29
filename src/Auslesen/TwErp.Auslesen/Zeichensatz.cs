using System.Text;
using System.Text.RegularExpressions;

namespace TwErp.Auslesen;

/// <summary>Bytes in Text wandeln, auch wenn die Mail ihren Zeichensatz falsch oder gar nicht nennt. Wirft nie.</summary>
internal static partial class Zeichensatz
{
    private static readonly UTF8Encoding StrengesUtf8 = new(false, throwOnInvalidBytes: true);

    [GeneratedRegex(@"charset\s*=\s*[""']?\s*([A-Za-z0-9_\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ImKopf();

    /// <param name="name">Genannter Zeichensatz; fehlt er, zählt UTF-8, wenn es aufgeht, sonst Windows-1252.</param>
    public static string Lesen(ReadOnlySpan<byte> bytes, string? name)
    {
        if (bytes.StartsWith("\uFEFF"u8))
        {
            return Encoding.UTF8.GetString(bytes[3..]);
        }
        if (Zu(name) is { } genannt)
        {
            return genannt.GetString(bytes);
        }
        try
        {
            return StrengesUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Zu("windows-1252")!.GetString(bytes);
        }
    }

    /// <summary>HTML nennt seinen Zeichensatz oft nur selbst.</summary>
    public static string LesenHtml(ReadOnlySpan<byte> bytes, string? name) =>
        Lesen(bytes, name ?? (ImKopf().Match(Encoding.Latin1.GetString(bytes[..Math.Min(bytes.Length, 4096)])) is { Success: true } m ? m.Groups[1].Value : null));

    public static Encoding? Zu(int codepage) => Versuch(() => CodePagesEncodingProvider.Instance.GetEncoding(codepage) ?? Encoding.GetEncoding(codepage));

    private static Encoding? Zu(string? name) => name is not { Length: > 0 and <= 40 } ? null : name.Trim().ToLowerInvariant() switch
    {
        // us-ascii steht oft über Text mit Umlauten: dann entscheidet der Inhalt.
        "us-ascii" or "ascii" or "unknown-8bit" or "x-unknown" => null,
        "utf-7" => null,
        // Der Absender meint fast immer die Windows-Fassung mit „“ und €.
        "iso-8859-1" or "latin1" => Zu(1252),
        var n => Versuch(() => CodePagesEncodingProvider.Instance.GetEncoding(n) ?? Encoding.GetEncoding(n)),
    };

    private static Encoding? Versuch(Func<Encoding?> lesen)
    {
        try
        {
            return lesen();
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
