using System.Globalization;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>Macht aus der geprüften Antwort des Leseprozesses ein <see cref="Schriftstueck"/>: Anhangsnamen gesäubert, Hindernisse und Lücken im Klartext.</summary>
internal static class Mailregeln
{
    public static Schriftstueck Auswerten(Rohmail mail, long maxBytes)
    {
        var hinweise = new List<string>();
        var anhaenge = new List<Mailanhang>();
        foreach (var a in mail.Anhaenge)
        {
            var name = Dateiname.Saeubern(a.Name?.TrimStart('.', ' ')) ?? $"Anhang {a.Nummer}";
            anhaenge.Add(new(a.Nummer, name, a.Groesse, a.Eingebettet,
                string.Equals(name, "winmail.dat", StringComparison.OrdinalIgnoreCase) ? "ist ein Behälter von Outlook; bitte den Absender um die einzelnen Dateien bitten"
                : a.Groesse == 0 ? "ist leer oder lässt sich nicht herauslösen"
                : a.Groesse > maxBytes ? $"ist größer als {maxBytes / 1024 / 1024} MB"
                : !Dateitypen.IstErlaubt(name) ? "ist ein Dateityp, der nicht abgelegt wird"
                : null));
        }
        if (mail.Gekuerzt)
        {
            hinweise.Add("Die Mail ist ungewöhnlich groß; gelesen ist nur der Anfang.");
        }
        if (mail.NurFormatiert)
        {
            hinweise.Add("Der Text dieser Mail liegt nur in einer Form vor, die sich nicht lesen lässt. Bitte die Mail öffnen und den Text hier einfügen.");
        }
        return new(Auslesestand.Gelesen, null,
            new(mail.Betreff, mail.AbsenderName, mail.AbsenderAdresse, mail.Datum is { } tag ? DateOnly.ParseExact(tag, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null),
            [.. mail.Zeilen.Select((z, i) => new Schriftzeile(z.T, i + 1, z.Tab > 0 ? z.Z : null, z.Z is null ? 0 : z.Tab, Zitat: z.Q))], anhaenge, hinweise);
    }
}
