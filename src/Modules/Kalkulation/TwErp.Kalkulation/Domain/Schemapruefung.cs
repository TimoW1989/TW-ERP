using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain;

/// <summary>Fehler eines Schemas am Feld (B8): <c>kennung</c>, <c>zeilen</c> oder <c>zeilen[i].basis</c> usw.</summary>
public sealed record Schemafehler(string Feld, string Meldung);

/// <summary>
/// Prüfungen eines Kalkulationsschemas vor dem Aktivieren und vor jeder Rechnung (Konzept 4.1): Zeilennummern eindeutig,
/// Basen und Summen nennen nur frühere Zeilen (damit zyklenfrei), jede elementare Kostenart genau einmal, Rollen
/// Herstellkosten und Verkaufspreis genau einmal, jede Kosten- und Zuschlagszeile fließt genau einmal in den Verkaufspreis
/// ein (keine Kosten unter dem Tisch, keine doppelt), Sätze in den Wertgrenzen.
/// </summary>
public static partial class Schemapruefung
{
    public const int KennungMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 100;
    public const int NummerMaxLaenge = 10;
    public const int MaxZeilen = 60;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_-]*$")]
    private static partial Regex Kennungsformat();

    [GeneratedRegex("^[0-9A-Za-z.]+$")]
    private static partial Regex Nummernformat();

    /// <summary>Alle Fehler des Schemas; leer = gültig.</summary>
    public static IReadOnlyList<Schemafehler> Pruefe(Kalkulationsschema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var fehler = new List<Schemafehler>();
        void F(string feld, string meldung) => fehler.Add(new(feld, meldung));

        if (string.IsNullOrWhiteSpace(schema.Kennung) || schema.Kennung.Length > KennungMaxLaenge || !Kennungsformat().IsMatch(schema.Kennung))
        {
            F("kennung", $"Die Kennung braucht 1 bis {KennungMaxLaenge} Zeichen: Großbuchstaben, Ziffern, Binde- oder Unterstrich (z. B. LOHNARBEIT).");
        }
        if (string.IsNullOrWhiteSpace(schema.Bezeichnung) || schema.Bezeichnung.Length > BezeichnungMaxLaenge)
        {
            F("bezeichnung", $"Die Bezeichnung fehlt oder ist länger als {BezeichnungMaxLaenge} Zeichen.");
        }
        var zeilen = schema.Zeilen ?? [];
        if (zeilen.Count == 0)
        {
            F("zeilen", "Das Schema hat keine Zeilen.");
            return fehler;
        }
        if (zeilen.Count > MaxZeilen)
        {
            F("zeilen", $"Das Schema hat mehr als {MaxZeilen} Zeilen.");
            return fehler;
        }

        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i];
            var feld = $"zeilen[{i}]";
            if (z is null)
            {
                F(feld, "Leere Zeile.");
                continue;
            }
            var nr = z.Nummer?.Trim() ?? "";
            var name = nr.Length == 0 ? $"Zeile {i + 1}" : $"Zeile {nr}";
            if (nr.Length == 0 || nr.Length > NummerMaxLaenge || !Nummernformat().IsMatch(nr))
            {
                F($"{feld}.nummer", $"{name}: Die Zeilennummer braucht 1 bis {NummerMaxLaenge} Ziffern oder Buchstaben.");
            }
            else if (!index.TryAdd(nr, i))
            {
                F($"{feld}.nummer", $"Zeile {nr} gibt es zweimal.");
            }
            if (string.IsNullOrWhiteSpace(z.Bezeichnung) || z.Bezeichnung.Length > BezeichnungMaxLaenge)
            {
                F($"{feld}.bezeichnung", $"{name}: Die Bezeichnung fehlt oder ist länger als {BezeichnungMaxLaenge} Zeichen.");
            }
            PruefeZeile(z, i, feld, name, zeilen, index, F);
        }

        PruefeKostenarten(zeilen, F);
        PruefeRollen(zeilen, F);
        if (fehler.Count == 0)
        {
            PruefeFluss(zeilen, index, F);
        }
        return fehler;
    }

    private static void PruefeZeile(Schemazeilenvorgabe z, int i, string feld, string name, IReadOnlyList<Schemazeilenvorgabe> zeilen, Dictionary<string, int> frueher, Action<string, string> f)
    {
        var basis = z.Basis ?? [];
        var kostenarten = z.Kostenarten ?? [];
        var brauchtBasis = z.Typ is Zeilentyp.ZuschlagVomHundert or Zeilentyp.ZuschlagImHundert or Zeilentyp.Summe;
        if (brauchtBasis && basis.Count == 0)
        {
            f($"{feld}.basis", $"{name}: Die Basis fehlt (frühere Zeilen, z. B. 10, 20).");
        }
        if (!brauchtBasis && basis.Count > 0)
        {
            f($"{feld}.basis", $"{name}: Diese Zeilenart hat keine Basis.");
        }
        foreach (var b in basis)
        {
            var nr = b?.Trim() ?? "";
            if (!frueher.TryGetValue(nr, out var j) || j >= i)
            {
                f($"{feld}.basis", zeilen.Any(x => x?.Nummer?.Trim() == nr)
                    ? $"{name}: Basis {nr} ist keine frühere Zeile (Vorwärtsbezug oder Zyklus)."
                    : $"{name}: Basis {nr} gibt es nicht.");
            }
            else if (zeilen[j].Typ == Zeilentyp.EinmalkostenSeparat)
            {
                f($"{feld}.basis", $"{name}: Basis {nr} ist „Einmalkosten separat“ und gehört nicht zum Stückpreis.");
            }
        }
        if (basis.Select(b => b?.Trim()).Distinct(StringComparer.Ordinal).Count() != basis.Count)
        {
            f($"{feld}.basis", $"{name}: Eine Basiszeile ist doppelt genannt.");
        }

        if (z.Typ == Zeilentyp.Kostenart && kostenarten.Count == 0)
        {
            f($"{feld}.kostenarten", $"{name}: Mindestens eine Kostenart wählen.");
        }
        if (z.Typ != Zeilentyp.Kostenart && kostenarten.Count > 0)
        {
            f($"{feld}.kostenarten", $"{name}: Nur Kostenart-Zeilen haben Kostenarten.");
        }

        switch (z.Typ)
        {
            case Zeilentyp.ZuschlagImHundert when z.SatzProzent is < 0 or >= 100:
                f($"{feld}.satzProzent", $"{name}: Ein Satz im Hundert muss zwischen 0 und unter 100 % liegen.");
                break;
            case Zeilentyp.ZuschlagVomHundert or Zeilentyp.EinmalkostenSeparat when z.SatzProzent < 0 || z.SatzProzent > Rechenkern.Grenzen.Prozent:
                f($"{feld}.satzProzent", $"{name}: Der Satz muss zwischen 0 und {Rechenkern.Grenzen.Prozent.ToString("N0", De)} % liegen.");
                break;
            case Zeilentyp.Festbetrag when z.BetragEuro < 0 || z.BetragEuro > Rechenkern.Grenzen.Betrag:
                f($"{feld}.betragEuro", $"{name}: Der Festbetrag muss zwischen 0 und {Rechenkern.Grenzen.Betrag.ToString("N0", De)} € liegen.");
                break;
            default:
                break;
        }
        if (!z.HatSatz && (z.SatzProzent != 0 || z.Uebersteuerbar))
        {
            f($"{feld}.satzProzent", $"{name}: Diese Zeilenart hat keinen Satz.");
        }
        if (z.Typ == Zeilentyp.EinmalkostenSeparat && z.Rolle != Schemarolle.Keine)
        {
            f($"{feld}.rolle", $"{name}: „Einmalkosten separat“ trägt keine Rolle.");
        }
    }

    private static void PruefeKostenarten(IReadOnlyList<Schemazeilenvorgabe> zeilen, Action<string, string> f)
    {
        var fundorte = Kostenarten.Elementar.ToDictionary(k => k, _ => new List<string>());
        foreach (var z in zeilen.Where(z => z?.Typ == Zeilentyp.Kostenart))
        {
            foreach (var teil in (z.Kostenarten ?? []).SelectMany(Kostenarten.Teile))
            {
                fundorte[teil].Add(z.Nummer?.Trim() ?? "?");
            }
        }
        foreach (var (art, orte) in fundorte)
        {
            if (orte.Count == 0)
            {
                f("zeilen", $"Kostenart „{Kostenarten.Bezeichnung(art)}“ fehlt: sie muss in genau einer Kostenart-Zeile stehen, sonst fallen Kosten unter den Tisch.");
            }
            else if (orte.Count > 1)
            {
                f("zeilen", $"Kostenart „{Kostenarten.Bezeichnung(art)}“ steht mehrfach (Zeilen {string.Join(", ", orte)}) und würde doppelt gezählt.");
            }
        }
    }

    private static void PruefeRollen(IReadOnlyList<Schemazeilenvorgabe> zeilen, Action<string, string> f)
    {
        foreach (var rolle in Enum.GetValues<Schemarolle>().Where(r => r != Schemarolle.Keine))
        {
            var mit = zeilen.Select((z, i) => (z, i)).Where(x => x.z?.Rolle == rolle).ToList();
            if (mit.Count > 1)
            {
                f($"zeilen[{mit[1].i}].rolle", $"Die Rolle „{Rollenname(rolle)}“ darf nur einmal vorkommen (Zeilen {string.Join(", ", mit.Select(x => x.z.Nummer))}).");
            }
            else if (mit.Count == 0 && rolle is Schemarolle.Herstellkosten or Schemarolle.Verkaufspreis)
            {
                f("zeilen", $"Die Rolle „{Rollenname(rolle)}“ fehlt; genau eine Zeile muss sie tragen.");
            }
        }
    }

    /// <summary>
    /// Fluss in den Verkaufspreis: Vielfachheit m(VK) = 1, jede Summe gibt ihre Vielfachheit an ihre Basiszeilen weiter.
    /// Kosten-, Zuschlags- und Festbetragszeilen brauchen m = 1 (0 = fällt unter den Tisch, &gt; 1 = doppelt); eine Summe
    /// ohne Fluss in den Preis ist nur erlaubt, wenn sie als Zuschlagsbasis dient.
    /// </summary>
    private static void PruefeFluss(IReadOnlyList<Schemazeilenvorgabe> zeilen, Dictionary<string, int> index, Action<string, string> f)
    {
        var vk = zeilen.Select((z, i) => (z, i)).Single(x => x.z.Rolle == Schemarolle.Verkaufspreis).i;
        var vielfach = new int[zeilen.Count];
        vielfach[vk] = 1;
        for (var i = vk; i >= 0; i--)
        {
            if (zeilen[i].Typ == Zeilentyp.Summe && vielfach[i] > 0)
            {
                foreach (var b in zeilen[i].Basis)
                {
                    vielfach[index[b.Trim()]] += vielfach[i];
                }
            }
        }
        var alsBasis = zeilen.SelectMany(z => z.Basis).Select(b => b.Trim()).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i];
            if (i == vk || z.Typ == Zeilentyp.EinmalkostenSeparat)
            {
                continue;
            }
            var feld = $"zeilen[{i}]";
            if (z.Typ == Zeilentyp.Summe)
            {
                if (vielfach[i] == 0 && !alsBasis.Contains(z.Nummer.Trim()))
                {
                    f(feld, $"Zeile {z.Nummer} fließt in keine spätere Zeile ein.");
                }
                continue;
            }
            if (vielfach[i] == 0)
            {
                f(feld, $"Zeile {z.Nummer} fließt nicht in den Verkaufspreis ein (keine Summe bis zur Zeile {zeilen[vk].Nummer} enthält sie).");
            }
            else if (vielfach[i] > 1)
            {
                f(feld, $"Zeile {z.Nummer} geht {vielfach[i]}-mal in den Verkaufspreis ein und würde doppelt gezählt.");
            }
        }
    }

    /// <summary>Anzeigename einer Rolle.</summary>
    public static string Rollenname(Schemarolle rolle) => rolle switch
    {
        Schemarolle.Barverkaufspreis => "Barverkaufspreis",
        Schemarolle.Fertigungskosten => "Fertigungskosten",
        Schemarolle.Herstellkosten => "Herstellkosten",
        Schemarolle.Materialkosten => "Materialkosten",
        Schemarolle.Selbstkosten => "Selbstkosten",
        Schemarolle.Verkaufspreis => "Verkaufspreis",
        _ => "keine",
    };
}
