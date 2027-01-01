using System.Text.RegularExpressions;

namespace TwErp.ArchitectureTests;

/// <summary>
/// „Heute“ und das Jahr kommen nur aus <c>Betriebsuhr</c> (Deutschland), nie aus der Zeitzone des Rechners oder aus UTC: Sonst entsteht zwischen
/// 0 und 2 Uhr das Datum von gestern. Gesucht wird im Quelltext; in der Oberfläche zählt die Uhr des Browsers, aber kein abgeschnittener ISO-Text.
/// </summary>
public sealed partial class KalendertagTests
{
    /// <summary>Ausnahmen: Datei (Ende des Pfads), ein Stück der Zeile, Grund. Was nichts mehr trifft, muss hier weg.</summary>
    private static readonly (string Datei, string Zeile, string Grund)[] Ausnahmen =
    [
        ("Kalender/Betriebsuhr.cs", "Europe/Berlin", "die Regel selbst"),
        ("Kalender/Betriebsuhr.cs", "ConvertTime(zeitpunkt, Zone)", "die Regel selbst"),
        ("Domain/Arbeitszeit.cs", "zone)", "bekommt die Zone übergeben, im Betrieb Betriebsuhr.Zone"),
        ("Domain/Arbeitszeit.cs", "FromDateTime(ort.DateTime)", "schon in der übergebenen Zone"),
        ("Anfragen/Positionszeile.cs", "DateOnly.FromDateTime(datum)", "Datum aus dem Text der Anfrage, kein Zeitpunkt"),
        ("Anfragen/Positionszeile.cs", "ISOWeek.ToDateTime", "Kalenderwoche aus dem Text, kein Zeitpunkt"),
        ("Anfragen/Textdaten.cs", "ISOWeek.ToDateTime", "Kalenderwoche aus dem Text, kein Zeitpunkt"),
        ("20261223223609_Abschluss.cs", "versendet_am::date + 9", "ausgelieferte Migration, bleibt unverändert"),
        ("20261229131633_Materialeinsatz.cs", "AT TIME ZONE 'Europe/Berlin')::date", "ausgelieferte Migration, rechnet mit deutscher Zeit"),
    ];

    // Zeitzone des Rechners, eigene Zonen, Datum aus einem Zeitpunkt; in SQL alles, was die Zeitzone der Sitzung nimmt.
    [GeneratedRegex(@"\bDateTime\.(Now|Today)\b|\bDateTimeOffset\.Now\b|\bGetLocalNow\b|\b(To)?Local(DateTime|Time|TimeZone)\b|\bTimeZoneInfo\.(Local\b|FindSystemTimeZoneById|ConvertTime(FromUtc|BySystemTimeZoneId)?\()|\bDateOnly\.FromDateTime\(|\b(UtcNow|UtcDateTime|GetUtcNow\(\)|\w+Am|jetzt|Jetzt)(\.Value)?\.(Date|Year|Month|Day|DayOfWeek|DayOfYear)\b|\b(current_date|localtimestamp|CURRENT_DATE|LOCALTIMESTAMP)\b|::date\b|\bdate_trunc\(", RegexOptions.CultureInvariant)]
    private static partial Regex Server();

    [GeneratedRegex(@"\b(\w+(Am|Seit)|iso|zeit|zeitpunkt|toISOString\(\))[?!]?(\.(slice|substring)\(0, ?(4|7|10)\)|\.split\('T'\))|\btoISOString\(\)|\bgetUTC(Date|Day|Month|FullYear)\(", RegexOptions.CultureInvariant)]
    private static partial Regex Oberflaeche();

    private static IEnumerable<(string Datei, int Nr, string Zeile)> Zeilen(string ordner, params string[] endungen) =>
        Directory.EnumerateFiles(Path.Combine(Modullandschaft.Wurzel, ordner), "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Modullandschaft.Wurzel, f).Replace('\\', '/'))
            .Where(f => endungen.Any(e => f.EndsWith(e, StringComparison.Ordinal)) && !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains(".test.", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(Path.Combine(Modullandschaft.Wurzel, f)).Select((z, i) => (f, i + 1, z)));

    private static bool IstAusnahme((string Datei, int Nr, string Zeile) x, (string Datei, string Zeile, string Grund) a) =>
        x.Datei.EndsWith("/" + a.Datei, StringComparison.Ordinal) && x.Zeile.Contains(a.Zeile, StringComparison.Ordinal);

    [Fact]
    public void Heute_kommt_nur_aus_der_Betriebsuhr()
    {
        // Der Betriebsdienst schreibt Protokolle und Sicherungsnamen bewusst in der Ortszeit des Rechners; Fachliches kennt er nicht.
        var treffer = Zeilen("src", ".cs", ".sql").Where(x => !x.Datei.StartsWith("src/Betrieb/", StringComparison.Ordinal) && Server().IsMatch(x.Zeile)).ToList();
        var neu = treffer.Where(x => !Ausnahmen.Any(a => IstAusnahme(x, a))).Select(x => $"{x.Datei}:{x.Nr}").ToList();
        Assert.True(neu.Count == 0, $"Datum oder Jahr nur über Betriebsuhr.Heute(zeit) und Betriebsuhr.Tag(zeitpunkt) bilden: {string.Join(", ", neu)}");
        Assert.DoesNotContain(Ausnahmen, a => !treffer.Any(x => IstAusnahme(x, a)));
    }

    [Fact]
    public void Oberflaeche_schneidet_kein_Datum_aus_einem_Zeitpunkt()
    {
        var treffer = Zeilen("web/src", ".ts", ".tsx").Where(x => Oberflaeche().IsMatch(x.Zeile)).Select(x => $"{x.Datei}:{x.Nr}").ToList();
        Assert.True(treffer.Count == 0, $"Ein Zeitpunkt vom Server ist UTC; formatTag oder isoDate(new Date(…)) aus lib/datum.ts verwenden: {string.Join(", ", treffer)}");
    }

    [Theory]
    [InlineData("var j = DateTime.Now.Year;")]
    [InlineData("DateOnly.FromDateTime(eintrag.ErstelltAm.UtcDateTime)")]
    [InlineData("var jahr = zeit.GetUtcNow().Year;")]
    [InlineData("var heute = _zeit.GetLocalNow();")]
    [InlineData("var tag = charge.ErstelltAm.Date;")]
    [InlineData("zeitpunkt.LocalDateTime")]
    [InlineData("TimeZoneInfo.Local")]
    [InlineData("where gueltig_ab <= current_date")]
    [InlineData("now()::date")]
    public void Muster_erkennt_Serverstellen(string zeile) => Assert.Matches(Server(), zeile);

    [Theory]
    [InlineData("var jahr = Betriebsuhr.Heute(zeit).Year;")]
    [InlineData("eintrag.GeaendertAm = zeit.GetUtcNow();")]
    [InlineData("where erstellt_am < now()")]
    public void Muster_laesst_Erlaubtes_durch(string zeile) => Assert.DoesNotMatch(Server(), zeile);

    [Theory]
    [InlineData("formatDate(a.freigegebenAm.slice(0, 10))", true)]
    [InlineData("gespeichert?.erstelltAm.slice(0, 10)", true)]
    [InlineData("new Date().toISOString().slice(0, 10)", true)]
    [InlineData("formatTag(a.freigegebenAm)", false)]
    [InlineData("zahlen.sort().slice(0, 10)", false)]
    public void Muster_der_Oberflaeche(string zeile, bool treffer) => Assert.Equal(treffer, Oberflaeche().IsMatch(zeile));
}
