using System.Globalization;
using TwErp.Kernel.Nummern;
using TwErp.Werkzeuge.Contracts;

namespace TwErp.Werkzeuge.Domain;

/// <summary>Grenzen, Nummernkreise, Bestellmengen und Texte.</summary>
public static class Werkzeugregeln
{
    public const string Komponentenkreis = "werkzeuge.komponente";
    public const string Komponentenformat = "WK-{N:6}";
    public const string Typformat = "T-{N:5}";
    public const string Listenkreis = "werkzeuge.werkzeugliste";
    public const string Listenformat = "WL-{N:5}";

    public const int NummerMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 200;
    public const int TextMaxLaenge = 100;
    public const int KlasseMaxLaenge = 40;
    public const int BemerkungMaxLaenge = 500;
    public const int KuerzelMaxLaenge = 10;
    public const int PlatzMaxLaenge = 10;
    public const int ProgrammMaxLaenge = 100;
    public const int ArbeitsgangMaxLaenge = 10;
    public const int MengeMax = 100_000;
    public const int MerkmaleMax = 15;
    public const int StuecklisteMax = 30;
    public const int ZeilenMax = 200;
    public const int LagerortTiefe = 3;
    public const decimal PreisMax = 999_999.99m;
    public const decimal MassMax = 99_999.999m;

    /// <summary>Nummernbereiche der Komplettwerkzeuge: An der Nummer im Programm ist die Art zu erkennen.</summary>
    public static IReadOnlyList<NummernkreisDefinition> Typkreise { get; } =
    [
        new("werkzeuge.komplettwerkzeug.fraesen", "Komplettwerkzeuge Fräsen", Typformat, 10_001, 19_999),
        new("werkzeuge.komplettwerkzeug.bohren", "Komplettwerkzeuge Bohren, Gewinde, Reiben", Typformat, 20_001, 29_999),
        new("werkzeuge.komplettwerkzeug.drehen", "Komplettwerkzeuge Drehen", Typformat, 30_001, 39_999),
        new("werkzeuge.komplettwerkzeug.sonstige", "Übrige Komplettwerkzeuge", Typformat, 90_001, 99_999),
    ];

    public static string Typkreis(Werkzeugart art) => Typkreise[art switch
    {
        Werkzeugart.Schaftfraeser or Werkzeugart.Planfraeser or Werkzeugart.Traeger => 0,
        Werkzeugart.Bohrer or Werkzeugart.Gewindewerkzeug or Werkzeugart.Reibahle => 1,
        Werkzeugart.Drehhalter or Werkzeugart.Wendeschneidplatte => 2,
        _ => 3,
    }].Kennung;

    public static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>
    /// Meldebestand = Verbrauch je Arbeitstag × (Lieferzeit + Sicherheit), aufgerundet; null ohne Verbrauch.
    /// </summary>
    public static int? Meldebestand(int verbrauch, int arbeitstage, int lieferzeit, int sicherheit) =>
        verbrauch <= 0 || arbeitstage <= 0 ? null : (int)Math.Min(MengeMax, Math.Ceiling((decimal)verbrauch * (lieferzeit + sicherheit) / arbeitstage));

    /// <summary>
    /// Bestellmenge in ganzen Packungen; 0, solange Bestand und Bestelltes über dem Meldebestand liegen. Mit Höchstbestand wird bis dorthin aufgefüllt, sonst zählt die übliche Bestellmenge.
    /// Danach liegt der Bestand in jedem Fall über dem Meldebestand.
    /// </summary>
    public static int Bestellvorschlag(int bestand, int bestellt, int? meldebestand, int? hoechstbestand, int? bestellmenge, int packung)
    {
        var da = bestand + bestellt;
        if (meldebestand is not { } melden || da > melden)
        {
            return 0;
        }
        var bedarf = Math.Max(melden + 1 - da, hoechstbestand is { } h ? h - da : bestellmenge ?? 1);
        var pack = Math.Max(1, packung);
        return (bedarf + pack - 1) / pack * pack;
    }

    /// <summary>So viele gleiche Werkzeuge braucht das Los, wenn jedes neu anfängt.</summary>
    public static int Anzahl(decimal? bedarf, decimal? standgroesse) => bedarf is { } b && standgroesse is > 0m and var s ? Math.Max(1, (int)Math.Min(MengeMax, Math.Ceiling(b / s))) : 1;

    public static string Einheit(Standgroessenart art) => art switch
    {
        Standgroessenart.Zeit => "min",
        Standgroessenart.Weg => "m",
        _ => "Stück",
    };

    public static string Text(Bestandszustand z) => z switch
    {
        Bestandszustand.Neu => "neu",
        Bestandszustand.Gebraucht => "gebraucht",
        Bestandszustand.ZumSchleifen => "zum Schleifen",
        Bestandszustand.BeimSchleifer => "beim Schleifer",
        _ => "Schrott",
    };

    /// <summary>Merkmale in einer Zeile für Listen, Etikett und Suche, z. B. „Ø 12 mm, APMX 26 mm“.</summary>
    public static string Kurztext(IEnumerable<(string Kuerzel, decimal? Zahl, string? Text)> merkmale, IReadOnlyList<Merkmal> klasse)
    {
        ArgumentNullException.ThrowIfNull(merkmale);
        ArgumentNullException.ThrowIfNull(klasse);
        var reihe = klasse.Select((m, i) => (m.Kuerzel, i)).ToDictionary(m => m.Kuerzel, m => m.i, StringComparer.Ordinal);
        return string.Join(", ", merkmale.Where(m => m.Zahl is not null || m.Text is not null).OrderBy(m => reihe.GetValueOrDefault(m.Kuerzel, int.MaxValue)).Select(m =>
        {
            var einheit = klasse.FirstOrDefault(k => k.Kuerzel == m.Kuerzel)?.Einheit;
            var wert = m.Zahl is { } z ? Zahl(z) + (einheit is null ? "" : einheit == "°" ? "°" : $" {einheit}") : m.Text;
            return m.Kuerzel == "DC" ? $"Ø {wert}" : $"{m.Kuerzel} {wert}";
        }));
    }

    public static string Zahl(decimal z) => z.ToString("#,0.######", CultureInfo.GetCultureInfo("de-DE"));
}
