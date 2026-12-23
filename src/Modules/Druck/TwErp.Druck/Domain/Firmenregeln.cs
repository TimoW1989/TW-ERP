using System.Text.RegularExpressions;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>
/// Regeln beim Sichern der Firmendaten. Unvollständig darf gesichert werden (was fehlt, sagt die <see cref="Pruefliste"/>), falsch nicht.
/// </summary>
internal static partial class Firmenregeln
{
    public const int NameMaxLaenge = 60;
    public const int MaxVertretung = 20;

    /// <summary>Mehr Namen drängen die Positionen vom Beleg.</summary>
    public const int NamenZusammen = 700;

    /// <summary>Spalte je Textfeld und größte Länge.</summary>
    public static IReadOnlyList<(string Feld, int Laenge)> Laengen { get; } =
    [
        ("Firma", 100), ("Strasse", 100), ("Plz", 5), ("Ort", 60), ("Sitz", 60), ("Telefon", 40), ("EMail", 100), ("Internet", 100), ("Registergericht", 80), ("Registernummer", 40), ("Aufsichtsrat", 100),
        ("KomplFirma", 100), ("KomplSitz", 60), ("KomplRegistergericht", 80), ("KomplRegisternummer", 40), ("KomplAufsichtsrat", 100), ("UstIdNr", 11), ("Steuernummer", 20), ("WirtschaftsIdNr", 17), ("Agb", 300), ("AgbEn", 300),
    ];

    /// <summary>Leerraum weg, Kennnummern in ihrer Schreibweise; Angaben, die die Rechtsform nicht kennt, entfallen.</summary>
    public static Firmendaten Bereinigen(Firmendaten f)
    {
        var regel = Rechtsformregel.Zu(f.Rechtsform);
        var k = f.Komplementaerin;
        return f with
        {
            Firma = Briefkopfregeln.Leer(f.Firma),
            Strasse = Briefkopfregeln.Leer(f.Strasse),
            Plz = Briefkopfregeln.Leer(f.Plz),
            Ort = Briefkopfregeln.Leer(f.Ort),
            Sitz = Briefkopfregeln.Leer(f.Sitz),
            Telefon = Briefkopfregeln.Leer(f.Telefon),
            EMail = Briefkopfregeln.Leer(f.EMail),
            Internet = Briefkopfregeln.Leer(f.Internet),
            Registergericht = Briefkopfregeln.Leer(f.Registergericht),
            Registernummer = Kennnummern.Registernummer(f.Registernummer),
            Aufsichtsrat = Briefkopfregeln.Leer(f.Aufsichtsrat),
            Vertretung = [.. f.Vertretung.Where(v => v.Komplementaerin == regel.MitKomplementaerin).Select(v => v with { Vorname = v.Vorname.Trim(), Nachname = v.Nachname.Trim() }).Where(v => v.Name != " ")],
            Komplementaerin = regel.MitKomplementaerin
                ? new(Briefkopfregeln.Leer(k.Firma), Briefkopfregeln.Leer(k.Sitz), Briefkopfregeln.Leer(k.Registergericht), Kennnummern.Registernummer(k.Registernummer), Briefkopfregeln.Leer(k.Aufsichtsrat))
                : new(),
            UstIdNr = Kennnummern.Kompakt(f.UstIdNr),
            Steuernummer = Briefkopfregeln.Leer(f.Steuernummer),
            WirtschaftsIdNr = Kennnummern.Kompakt(f.WirtschaftsIdNr),
            Agb = Briefkopfregeln.Leer(f.Agb),
            AgbEn = Briefkopfregeln.Leer(f.AgbEn),
        };
    }

    /// <summary>Feldfehler; <paramref name="f"/> bereinigt.</summary>
    public static Dictionary<string, string> Pruefe(Firmendaten f)
    {
        var fehler = new Dictionary<string, string>();
        var regel = Rechtsformregel.Zu(f.Rechtsform);
        var k = f.Komplementaerin;
        void Feld(string name, string? wert, Func<string, string?>? regelDazu = null)
        {
            var spalte = char.ToUpperInvariant(name[0]) + name[1..];
            if (wert is not null && (Briefkopfregeln.Pruefe(wert, Laengen.First(l => l.Feld == spalte).Laenge, 1) ?? regelDazu?.Invoke(wert)) is { } meldung)
            {
                fehler[name] = meldung;
            }
        }
        Feld("firma", f.Firma);
        Feld("strasse", f.Strasse);
        Feld("plz", f.Plz, p => p.Length == 5 && p.All(char.IsAsciiDigit) ? null : "Eine deutsche Postleitzahl hat fünf Ziffern.");
        Feld("ort", f.Ort);
        Feld("sitz", f.Sitz);
        Feld("telefon", f.Telefon);
        Feld("eMail", f.EMail, e => Mailaufbau().IsMatch(e) ? null : "Keine gültige E-Mail-Adresse.");
        Feld("internet", f.Internet, i => i.Contains(' ', StringComparison.Ordinal) ? "Eine Adresse hat keine Leerzeichen." : null);
        Feld("registergericht", f.Registergericht);
        Feld("registernummer", f.Registernummer, n => Kennnummern.PruefeRegisternummer(n, regel.Register));
        Feld("aufsichtsrat", f.Aufsichtsrat, Vollname);
        Feld("komplFirma", k.Firma);
        Feld("komplSitz", k.Sitz);
        Feld("komplRegistergericht", k.Registergericht);
        Feld("komplRegisternummer", k.Registernummer, n => Kennnummern.PruefeRegisternummer(n, "HRB"));
        Feld("komplAufsichtsrat", k.Aufsichtsrat, Vollname);
        Feld("ustIdNr", f.UstIdNr, Kennnummern.PruefeUstIdNr);
        Feld("steuernummer", f.Steuernummer, Kennnummern.PruefeSteuernummer);
        Feld("wirtschaftsIdNr", f.WirtschaftsIdNr, Kennnummern.PruefeWirtschaftsIdNr);
        Feld("agb", f.Agb);
        Feld("agbEn", f.AgbEn);

        var vertretung = regel.MitKomplementaerin ? "komplVertretung" : "vertretung";
        if (f.Vertretung.Count > MaxVertretung || f.Vertretung.Sum(v => v.Name.Length) > NamenZusammen)
        {
            fehler[vertretung] = $"Höchstens {MaxVertretung} Personen mit zusammen {NamenZusammen} Zeichen, mehr passt nicht auf den Beleg.";
        }
        for (var i = 0; i < Math.Min(f.Vertretung.Count, MaxVertretung); i++)
        {
            var v = f.Vertretung[i];
            if (PruefeVorname(v.Vorname) is { } vorname)
            {
                fehler[$"vertretung{i + 1}Vorname"] = vorname;
            }
            if ((v.Nachname.Length == 0 ? "Der Nachname fehlt." : Briefkopfregeln.Pruefe(v.Nachname, NameMaxLaenge, 1)) is { } nachname)
            {
                fehler[$"vertretung{i + 1}Nachname"] = nachname;
            }
            if (!regel.Funktionen.Contains(v.Funktion))
            {
                fehler[$"vertretung{i + 1}Funktion"] = $"Diese Funktion gibt es bei der Rechtsform {regel.Text} nicht.";
            }
        }
        return fehler;
    }

    /// <summary>Auf Geschäftsbriefen genügt ein Anfangsbuchstabe nicht.</summary>
    private static string? PruefeVorname(string vorname) =>
        vorname.Length == 0 ? "Der Vorname fehlt."
        : Briefkopfregeln.Pruefe(vorname, NameMaxLaenge, 1)
            ?? (vorname.Split(' ', '-').Any(t => t.Length > 1 && !t.EndsWith('.')) ? null : "Mindestens ein Vorname ausgeschrieben.");

    private static string? Vollname(string name)
    {
        var teile = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return teile.Length < 2 ? "Vor- und Zuname angeben." : PruefeVorname(string.Join(' ', teile[..^1]));
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s.]+$")]
    private static partial Regex Mailaufbau();
}

/// <summary>Regeln beim Sichern einer Bankverbindung.</summary>
internal static class Bankregeln
{
    public const int NameMaxLaenge = 70;

    /// <summary>Feldfehler. Angaben bereinigt; <paramref name="andere"/> sind die übrigen Bankverbindungen des Mandanten.</summary>
    public static Dictionary<string, string> Pruefe(Bank b, IReadOnlyList<Bank> andere)
    {
        var fehler = new Dictionary<string, string>();
        void Feld(string name, string? meldung)
        {
            if (meldung is not null)
            {
                fehler[name] = meldung;
            }
        }
        Feld("iban", b.Iban.Length == 0 ? "Die IBAN fehlt." : Kennnummern.PruefeIban(b.Iban)
            ?? (andere.Any(a => a.Iban == b.Iban && a.Waehrung == b.Waehrung) ? "Diese IBAN gibt es mit dieser Währung schon." : null));
        Feld("bic", b.Bic is null ? null : Kennnummern.PruefeBic(b.Bic));
        Feld("bank", b.Name.Length == 0 ? "Der Name der Bank fehlt." : Briefkopfregeln.Pruefe(b.Name, NameMaxLaenge, 1));
        Feld("inhaber", Briefkopfregeln.Pruefe(b.Inhaber, NameMaxLaenge, 1));
        Feld("waehrung", b.Waehrung.Length == 3 && b.Waehrung.All(char.IsAsciiLetterUpper) ? null : "Drei Buchstaben, z. B. EUR.");
        Feld("gueltigBis", b.GueltigBis < b.GueltigAb ? "„Gültig bis“ liegt vor „gültig ab“." : null);
        var doppelt = b.Belegarten.Where(art => andere.Any(a => a.Waehrung == b.Waehrung && a.Belegarten.Contains(art) && Ueberschneidet(a, b))).Select(art => Belegaufbau.Art(art, Belegsprache.De)).ToList();
        Feld("belegarten", doppelt.Count == 0 ? null : $"Im selben Zeitraum ist schon eine andere Bankverbindung vorbelegt für: {string.Join(", ", doppelt)}.");
        Feld("immerNennen", b.ImmerNennen && andere.Count(a => a.ImmerNennen) >= Belegfuss.MaxBanken ? $"Mehr als {Belegfuss.MaxBanken} Bankverbindungen passen nicht in den Seitenfuß." : null);
        return fehler;
    }

    private static bool Ueberschneidet(Bank a, Bank b) => !(a.GueltigBis < b.GueltigAb) && !(b.GueltigBis < a.GueltigAb);
}
