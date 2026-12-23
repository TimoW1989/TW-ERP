using System.Globalization;
using System.Text.Json;
using TwErp.Kalkulation.Domain.Fremdleistungen;

namespace TwErp.Kalkulation.Domain.Baugruppen;

/// <summary>
/// Teil einer Baugruppe: Verweis auf eine Version seiner Kalkulation und deren Eingaben als Kopie („Stand von damals“, B7). Es geht mit seinen
/// Herstellkosten in die Baugruppe ein, Verwaltung, Vertrieb, Gewinn und Skonto rechnet nur die Wurzel (Konzept Kalkulation-Ausbau, Frage 3).
/// </summary>
/// <param name="Nummer">Kalkulationsnummer des Teils.</param>
/// <param name="Menge">Bedarf je Baugruppe in Stück.</param>
/// <param name="Status">Status der Version bei der Übernahme; nur <see cref="Versionsstatus.Freigegeben"/> steht fest.</param>
/// <param name="Auftrag">Kopie der Eingaben (<see cref="Baugruppenregeln.Kopie"/>), selbst wieder mit Unterteilen. Der Server führt sie; beim Sichern genügt der Verweis.</param>
/// <param name="Teilschema">Schema, mit dem das Teil bis zu den Herstellkosten rechnet.</param>
/// <param name="Kalkulation">Schlüssel der Version, nur zum Öffnen.</param>
public sealed record Unterteil(
    int Nummer,
    int Versionsnummer,
    int Menge = 1,
    Versionsstatus Status = Versionsstatus.InArbeit,
    DateTimeOffset? UebernommenAm = null,
    Kalkulationsauftrag? Auftrag = null,
    Kalkulationsschema? Teilschema = null,
    Guid? Kalkulation = null)
{
    /// <summary>„12/2“.</summary>
    public string Kennung() => string.Create(CultureInfo.InvariantCulture, $"{Nummer}/{Versionsnummer}");

    /// <summary>„12/2 Lasche“.</summary>
    public string Name() => Auftrag is null ? Kennung() : $"{Kennung()} {Auftrag.Bezeichnung}";
}

/// <summary>Kosten eines Unterteils für seinen Bedarf in einer Staffelmenge der Baugruppe, ungerundet; Herstellkosten einschließlich seiner eigenen Unterteile.</summary>
/// <param name="Menge">Je Baugruppe.</param>
/// <param name="Bedarf">Gute Teile für alle Baugruppen einschließlich deren Mehrmenge.</param>
/// <param name="Fertigungsmenge">Bedarf und Mehrmenge des Teils.</param>
/// <param name="HerstellkostenJeStueck">Je benötigtes Teil (Herstellkosten / Bedarf).</param>
public sealed record Unterteilkosten(
    int Nummer,
    int Versionsnummer,
    string Bezeichnung,
    int Menge,
    int Bedarf,
    int Fertigungsmenge,
    decimal Materialkosten,
    decimal Fertigungskosten,
    decimal Fremdkosten,
    decimal Herstellkosten,
    decimal HerstellkostenJeStueck,
    IReadOnlyList<Unterteilkosten> Unterteile);

/// <summary>Regeln des Baugruppenbaums: Grenzen, Schutz vor Kreisen, Kopie eines Teils und Vergleich zweier Stände.</summary>
public static class Baugruppenregeln
{
    /// <summary>Ebenen unter der Wurzel.</summary>
    public const int TiefeMax = 8;

    /// <summary>Unterteile im ganzen Baum.</summary>
    public const int KnotenMax = 200;

    public const int MengeMax = 10_000;

    /// <summary>
    /// Kopie der Eingaben eines Teils: nur, was seine Herstellkosten bestimmt. Losgröße, Staffel, Preiseinheit und Kunde gibt die Baugruppe vor, Sätze hinter
    /// den Herstellkosten (Gewinn …) gehören nicht hinein, Bearbeitungselemente bleiben an der Kalkulation des Teils.
    /// </summary>
    public static Kalkulationsauftrag Kopie(Kalkulationsauftrag auftrag, Kalkulationsschema schema)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(schema);
        var zeilen = HerstellkostenZeilen(schema);
        return auftrag with
        {
            Losgroesse = 1,
            Staffelmengen = null,
            Preiseinheit = 1,
            Schema = schema.Bezug,
            Teil = auftrag.Teil is null ? null : auftrag.Teil with { Kunde = null },
            Saetze = [.. auftrag.Saetze.Where(s => zeilen.Contains(s.Zeile))],
            Arbeitsgaenge = [.. auftrag.Arbeitsgaenge.Select(a => a with
            {
                Detail = null,
                Baustein = null,
                // Bei einer Staffel hängt der Preis an der Menge; der gesicherte gilt für die alte Losgröße.
                Fremd = a.Fremd is { Staffel: { Count: > 0 } s } f ? f with { PreisEuro = s[0].PreisEuro } : a.Fremd,
            })],
        };
    }

    /// <summary>Zeilen des Schemas, die in die Herstellkosten einfließen.</summary>
    public static IReadOnlySet<string> HerstellkostenZeilen(Kalkulationsschema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var zeilen = schema.Zeilen.ToDictionary(z => z.Nummer, StringComparer.Ordinal);
        var gefunden = new HashSet<string>(StringComparer.Ordinal);
        var offen = new Stack<string>(schema.Zeilen.Where(z => z.Rolle == Schemarolle.Herstellkosten).Select(z => z.Nummer));
        while (offen.TryPop(out var nummer))
        {
            if (gefunden.Add(nummer) && zeilen.TryGetValue(nummer, out var z))
            {
                foreach (var b in z.Basis ?? [])
                {
                    offen.Push(b);
                }
            }
        }
        return gefunden;
    }

    /// <summary>Meldung zum ersten Fehler des Baums oder null. Einen Kreis erkennt die Kalkulationsnummer, gleich in welcher Version.</summary>
    /// <param name="wurzel">Nummer der Baugruppe selbst; null, solange sie keine hat.</param>
    public static string? Pruefe(Kalkulationsauftrag auftrag, int? wurzel = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        var knoten = 0;
        return Ebene(auftrag, wurzel is { } w ? [w] : [], 1);

        string? Ebene(Kalkulationsauftrag a, IReadOnlyList<int> pfad, int tiefe)
        {
            var hier = new HashSet<int>();
            foreach (var u in a.Unterteile ?? [])
            {
                if (u is null)
                {
                    return "Ein Unterteil ist leer.";
                }
                if (pfad.Contains(u.Nummer))
                {
                    return $"Kreis: Kalkulation {u.Nummer} enthält sich selbst ({string.Join(" → ", pfad.Append(u.Nummer))}).";
                }
                if (u.Menge is < 1 or > MengeMax)
                {
                    return $"Unterteil {u.Name()}: Die Menge je Baugruppe muss zwischen 1 und {MengeMax.ToString("N0", De)} liegen.";
                }
                if (!hier.Add(u.Nummer))
                {
                    return $"Unterteil {u.Name()} steht doppelt in der Baugruppe; stattdessen die Menge erhöhen.";
                }
                if (u.Auftrag is null || u.Teilschema is null)
                {
                    return $"Unterteil {u.Kennung()}: Die Kalkulation des Teils fehlt.";
                }
                if (tiefe > TiefeMax)
                {
                    return $"Die Baugruppe hat mehr als {TiefeMax} Ebenen.";
                }
                if (++knoten > KnotenMax)
                {
                    return $"Die Baugruppe hat mehr als {KnotenMax} Unterteile.";
                }
                if (Ebene(u.Auftrag, [.. pfad, u.Nummer], tiefe + 1) is { } fehler)
                {
                    return fehler;
                }
            }
            return null;
        }
    }

    /// <summary>Alle Unterteile des Baums, jedes vor seinen eigenen.</summary>
    public static IEnumerable<Unterteil> Alle(Kalkulationsauftrag? auftrag) =>
        (auftrag?.Unterteile ?? []).SelectMany(u => Alle(u.Auftrag).Prepend(u));

    /// <summary>Rechnen beide Stände gleich? Verglichen wird der Inhalt; Status, Zeitpunkt der Übernahme und Versionsnummern der tieferen Teile zählen nicht.</summary>
    public static bool Gleich(Unterteil a, Unterteil b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return JsonElement.DeepEquals(Inhalt(a), Inhalt(b));
    }

    private static JsonElement Inhalt(Unterteil u) => JsonSerializer.SerializeToElement(Neutral(u with { Menge = 1 }), JsonSerializerOptions.Web);

    private static Unterteil Neutral(Unterteil u) => u with
    {
        Versionsnummer = 0,
        Status = Versionsstatus.InArbeit,
        UebernommenAm = null,
        Kalkulation = null,
        Teilschema = u.Teilschema is null ? null : u.Teilschema with { Bezeichnung = null },
        // Fehlende und leere Listen sind dasselbe.
        Auftrag = u.Auftrag is null ? null : u.Auftrag with { Materialpositionen = u.Auftrag.Materialpositionen ?? [], Staffelmengen = null, Unterteile = [.. (u.Auftrag.Unterteile ?? []).Select(Neutral)] },
    };

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
}

/// <summary>Kosten der Unterteile eines Knotens (Konzept 3.2, 3.4): Bedarf = Fertigungsmenge der Baugruppe × Menge je Baugruppe, darauf die Mehrmenge des Teils.</summary>
internal static class Unterteilrechnung
{
    /// <param name="Kosten">Je Unterteil, in der Reihenfolge des Auftrags.</param>
    /// <param name="Einmalkosten">Separate Einmalkosten aller Ebenen, Beträge ohne Zuschlag; je Teil einmal.</param>
    internal sealed record Ergebnis(IReadOnlyList<Unterteilkosten> Kosten, IReadOnlyList<EinmalkostenAusweis> Einmalkosten, IReadOnlyList<string> Hinweise);

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <param name="nF">Fertigungsmengen der Baugruppe je Los; jedes Los der Baugruppe ist ein Los des Teils.</param>
    internal static Ergebnis Berechne(IReadOnlyList<Unterteil>? unterteile, IReadOnlyList<int> nF)
    {
        List<Unterteilkosten> kosten = [];
        List<EinmalkostenAusweis> einmal = [];
        List<string> hinweise = [];
        foreach (var u in unterteile ?? [])
        {
            var e = Teil(u, nF);
            kosten.Add(new(u.Nummer, u.Versionsnummer, u.Auftrag!.Bezeichnung, u.Menge, e.Losgroesse, e.Mengen.Fertigungsmenge, e.Materialkosten, e.Fertigungskosten,
                e.Arbeitsgaenge.Sum(a => a.Fremdkosten), e.Herstellkosten, e.HerstellkostenJeStueck, e.Unterteile ?? []));
            // Vorrichtung und Werkzeug eines mehrfach verbauten Teils gibt es nur einmal.
            var bekannt = einmal.Select(x => x.Teil).ToHashSet(StringComparer.Ordinal);
            einmal.AddRange(e.EinmalkostenSeparat.Select(x => x with { Teil = x.Teil ?? u.Name() }).Where(x => !bekannt.Contains(x.Teil)));
            hinweise.AddRange(e.Hinweise.Select(h => $"{u.Name()}: {h}"));
        }
        return new(kosten, einmal, hinweise);
    }

    private static Kalkulationsergebnis Teil(Unterteil u, IReadOnlyList<int> nF)
    {
        // Lose der Baugruppe sind bis auf das letzte gleich groß, also auch die des Teils.
        var (bedarf, los) = (nF.Sum(n => (long)n * u.Menge), (long)nF[0] * u.Menge);
        if (bedarf > Rechenkern.Grenzen.Menge)
        {
            throw new ArgumentException($"Unterteil {u.Name()}: Der Bedarf von {bedarf.ToString("N0", De)} Stück ist zu groß.");
        }
        try
        {
            return Rechenkern.BerechneTeil(Fremdstaffel.Anwenden(u.Auftrag!, (int)los), (int)bedarf, (int)los, u.Teilschema!);
        }
        catch (ArgumentException ex)
        {
            var grund = ex.Message.Split(" (Parameter")[0];
            throw new ArgumentException(grund.StartsWith("Unterteil ", StringComparison.Ordinal) ? grund : $"Unterteil {u.Name()}: {grund}", ex);
        }
    }
}
