using System.Globalization;
using System.Text.Json.Serialization;
using TwErp.Kalkulation.Domain.Folgen;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>Angabe einer Position, die den Preis bestimmt. Alles andere (Bezeichnung, Bemerkung, Sachnummer, Termine) löst keine Nachkalkulation aus.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Kalkulationsangabe>))]
public enum Kalkulationsangabe
{
    Mengen,
    Index,
    Werkstoff,
    Oberflaeche,
    Beistellung,
}

/// <summary>Weg einer Nachkalkulation. Ohne Eintrag hat niemand eine verlangt.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Nachkalkulationsstand>))]
public enum Nachkalkulationsstand
{
    /// <summary>Der Vertrieb hat sie verlangt; er kann sie noch zurücknehmen.</summary>
    Angefragt,

    /// <summary>Der Kalkulator arbeitet daran.</summary>
    Begonnen,

    /// <summary>Die neue Fassung ist frei.</summary>
    Freigegeben,
}

/// <summary>Angaben, auf denen eine Kalkulation beruht bzw. die der Kunde jetzt anfragt.</summary>
/// <param name="Mengen">Aufsteigend, die Hauptmenge eingeschlossen.</param>
public sealed record Rechengrundlage(string Index, string? Werkstoff, string? Oberflaeche, bool Beigestellt, IReadOnlyList<int> Mengen, int Hauptmenge);

/// <summary>Stand vor einer Nachkalkulation: wohin die Rücknahme zurückkehrt und womit der Kalkulator vergleicht.</summary>
/// <param name="Version">Version der Kalkulation, die bis dahin gilt.</param>
/// <param name="Index">Ihr Index; <paramref name="Mengen"/> ihre Staffel mit der Hauptmenge.</param>
public sealed record Nachkalkulationsvorher(Positionsstand Stand, Rechengrundlage? Grundlage, int Version, string? Index, IReadOnlyList<int> Mengen, int Hauptmenge);

/// <summary>Eine geänderte Angabe, alt gegen neu in Klartext.</summary>
public sealed record Angabenaenderung(Kalkulationsangabe Was, string Alt, string Neu)
{
    /// <summary>„Mengen 10 / 50 Stk → 80 / 200 Stk“.</summary>
    [JsonIgnore]
    public string Text => $"{Nachkalkulationsregeln.Name(Was)} {Alt} → {Neu}";
}

/// <summary>
/// Regeln „Vertrieb ändert Mengen, Kalkulator rechnet nach“ ohne Persistenz. Verglichen wird, was angefragt ist, mit dem, was kalkuliert ist: Eine Menge, zu der es
/// schon einen Preis gibt, braucht keine neue Fassung, auch wenn sie jetzt die Hauptmenge ist.
/// </summary>
public static class Nachkalkulationsregeln
{
    /// <summary>Vorgeschlagene Frist in Arbeitstagen (Annahme).</summary>
    public const int FristTage = 2;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static string Name(Kalkulationsangabe was) => was switch
    {
        Kalkulationsangabe.Mengen => "Mengen",
        Kalkulationsangabe.Index => "Index",
        Kalkulationsangabe.Werkstoff => "Werkstoff",
        Kalkulationsangabe.Oberflaeche => "Oberfläche",
        _ => "Material",
    };

    /// <summary>„10 / 50 / 1.000 Stk“.</summary>
    public static string Mengentext(IEnumerable<int> mengen) => $"{string.Join(" / ", mengen.Order().Select(m => m.ToString("#,##0", De)))} Stk";

    /// <summary>Angefragte Mengen, zu denen es weder einen Preis gibt noch die schon beim Kalkulieren angefragt waren.</summary>
    /// <param name="grundlage">Angaben zur Zeit der Kalkulation; null = unbekannt, dann zählt nur die Kalkulation.</param>
    public static IReadOnlyList<int> NeueMengen(Rechengrundlage? grundlage, IReadOnlyCollection<int> kalkuliert, Rechengrundlage angefragt)
    {
        ArgumentNullException.ThrowIfNull(kalkuliert);
        ArgumentNullException.ThrowIfNull(angefragt);
        return [.. angefragt.Mengen.Where(m => !kalkuliert.Contains(m) && grundlage?.Mengen.Contains(m) != true)];
    }

    /// <summary>Was sich seit der Kalkulation geändert hat; leer = die Preise gelten.</summary>
    /// <param name="index">Index der verglichenen Version.</param>
    /// <param name="kalkuliert">Staffelmengen der verglichenen Version mit ihrer Hauptmenge.</param>
    public static IReadOnlyList<Angabenaenderung> Abweichungen(Rechengrundlage? grundlage, string? index, IReadOnlyCollection<int> kalkuliert, Rechengrundlage angefragt)
    {
        ArgumentNullException.ThrowIfNull(kalkuliert);
        ArgumentNullException.ThrowIfNull(angefragt);
        List<Angabenaenderung> l = [];
        if (NeueMengen(grundlage, kalkuliert, angefragt).Count > 0)
        {
            l.Add(new(Kalkulationsangabe.Mengen, Mengentext(kalkuliert), Mengentext(angefragt.Mengen)));
        }
        if (!Zeichnungsindex.IstOffen(angefragt.Index) && !Gleich(angefragt.Index, index) && !(grundlage is not null && Gleich(angefragt.Index, grundlage.Index)))
        {
            l.Add(new(Kalkulationsangabe.Index, grundlage?.Index ?? index ?? "–", angefragt.Index));
        }
        if (grundlage is not null)
        {
            Text(Kalkulationsangabe.Werkstoff, grundlage.Werkstoff, angefragt.Werkstoff);
            Text(Kalkulationsangabe.Oberflaeche, grundlage.Oberflaeche, angefragt.Oberflaeche);
            if (grundlage.Beigestellt != angefragt.Beigestellt)
            {
                l.Add(new(Kalkulationsangabe.Beistellung, Beistellung(grundlage.Beigestellt), Beistellung(angefragt.Beigestellt)));
            }
        }
        return l;

        void Text(Kalkulationsangabe was, string? alt, string? neu)
        {
            if (!Gleich(alt, neu))
            {
                l.Add(new(was, string.IsNullOrWhiteSpace(alt) ? "ohne Angabe" : alt.Trim(), string.IsNullOrWhiteSpace(neu) ? "ohne Angabe" : neu.Trim()));
            }
        }
    }

    private static string Beistellung(bool beigestellt) => beigestellt ? "vom Kunden beigestellt" : "von uns beschafft";

    /// <summary>Schreibweise zählt nicht: Leerzeichen und Groß-/Kleinschreibung sind keine andere Angabe.</summary>
    private static bool Gleich(string? a, string? b) => string.Equals(Form(a), Form(b), StringComparison.OrdinalIgnoreCase);

    private static string Form(string? text) => string.Concat((text ?? "").Where(z => !char.IsWhiteSpace(z)));

    /// <summary>Frist nach dem Betriebskalender, aber nicht nach der Angebotsfrist und nie in der Vergangenheit.</summary>
    public static DateOnly Frist(DateOnly heute, DateOnly vorschlag, DateOnly? angebotsfrist)
    {
        var frist = angebotsfrist < vorschlag ? angebotsfrist.Value : vorschlag;
        return frist < heute ? heute : frist;
    }

    /// <summary>Wonach der Kalkulator vor der Freigabe sehen muss; leer = nur Rüstkosten und Material verteilen sich anders.</summary>
    public static IReadOnlyList<string> Pruefpunkte(Kalkulationsauftrag auftrag, IReadOnlyList<Angabenaenderung> aenderungen, IReadOnlyCollection<int> kalkuliert, IReadOnlyCollection<int> angefragt)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(aenderungen);
        ArgumentNullException.ThrowIfNull(kalkuliert);
        ArgumentNullException.ThrowIfNull(angefragt);
        List<string> l = [];
        foreach (var a in aenderungen)
        {
            if (a.Was switch
            {
                Kalkulationsangabe.Index => $"Index {a.Alt} → {a.Neu}: Zeichnungsänderung prüfen.",
                Kalkulationsangabe.Oberflaeche => $"Oberfläche {a.Alt} → {a.Neu}: Arbeitsgang und Fremdleistung anpassen.",
                Kalkulationsangabe.Werkstoff => $"Werkstoff {a.Alt} → {a.Neu}: Material, Preis und Schnittwerte prüfen.",
                Kalkulationsangabe.Beistellung => $"Material {a.Alt} → {a.Neu}: Materialpositionen prüfen.",
                _ => null,
            } is { } text)
            {
                l.Add(text);
            }
        }
        if (kalkuliert.Count == 0 || angefragt.Count == 0)
        {
            return l;
        }
        if (angefragt.Max() > kalkuliert.Max() || angefragt.Min() < kalkuliert.Min())
        {
            l.Add($"Angefragt sind Mengen außerhalb von {Mengentext(new[] { kalkuliert.Min(), kalkuliert.Max() }.Distinct())}: Verfahren, Vorrichtung und Zeiten prüfen.");
        }
        foreach (var ag in auftrag.Arbeitsgaenge.Where(a => a.Fremd is { Staffel: null or { Count: 0 } }))
        {
            l.Add($"Arbeitsgang {ag.Nummer} {ag.Bezeichnung}: Der Fremdpreis hat keine Staffel und gilt für jede Menge gleich.");
        }
        return l;
    }

    /// <summary>
    /// Angaben der Position in die Kalkulation übernehmen, alles andere bleibt. Der Werkstoff wechselt nur, wenn er im Stamm steht und einen Preis hat; sonst bleibt das
    /// Material stehen und die Liste nennt es, denn ein fremder Preis fiele nicht auf.
    /// </summary>
    /// <param name="ziel">Werkstoff der Position aus dem Stamm; nur bei geändertem Werkstoff oder wieder eigenem Material nötig.</param>
    public static (Kalkulationsauftrag Auftrag, IReadOnlyList<string> Offen) Uebertragen(Kalkulationsauftrag auftrag, IReadOnlyList<Angabenaenderung> aenderungen, Rechengrundlage angefragt, Zielwerkstoff? ziel)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(aenderungen);
        ArgumentNullException.ThrowIfNull(angefragt);
        List<string> offen = [];
        bool Anders(Kalkulationsangabe was) => aenderungen.Any(a => a.Was == was);
        if (Anders(Kalkulationsangabe.Mengen))
        {
            auftrag = auftrag with { Losgroesse = angefragt.Hauptmenge, Staffelmengen = Staffelregeln.Mengen(angefragt.Hauptmenge, angefragt.Mengen) };
        }
        if (Anders(Kalkulationsangabe.Index) && auftrag.Teil is { } teil)
        {
            auftrag = auftrag with { Teil = teil with { Index = angefragt.Index } };
        }
        var positionen = (auftrag.Materialpositionen ?? []).ToList();
        // Das Rohteil ist der erste Zuschnitt; Kaufteile und weitere Positionen bestimmt die Angabe am Teil nicht.
        var rohteil = positionen.FindIndex(p => p.Art == Materialart.Zuschnitt);
        if (rohteil < 0)
        {
            return (auftrag, offen);
        }
        var p = positionen[rohteil];
        if (Anders(Kalkulationsangabe.Beistellung))
        {
            p = angefragt.Beigestellt ? p with { Beigestellt = true, PreisEuro = null, Preisherkunft = Preisherkunft.Manuell, Preisstand = null, Preisnachweis = null, Preisstichtag = null } : Beschafft(p);
        }
        if (Anders(Kalkulationsangabe.Werkstoff) && ziel?.Nummer != p.Werkstoff)
        {
            p = Gewechselt(p);
        }
        positionen[rohteil] = p;
        return (auftrag with { Materialpositionen = positionen }, offen);

        Materialposition Beschafft(Materialposition alt)
        {
            if (!alt.Beigestellt)
            {
                return alt;
            }
            if (ziel is { Nummer: { } nummer, PreisEuro: not null } && (nummer == alt.Werkstoff || Anders(Kalkulationsangabe.Werkstoff)))
            {
                return alt with { Beigestellt = false, Einheit = "KG", PreisEuro = ziel.PreisEuro, Preisherkunft = ziel.Preisherkunft, Preisstand = ziel.Preisstand, Preisnachweis = ziel.Preisnachweis, Preisstichtag = ziel.Preisstichtag };
            }
            offen.Add($"Das Material beschaffen jetzt wir, ein Materialpreis fehlt: Bei „{alt.Bezeichnung}“ die Beistellung aufheben und den Preis eintragen.{ziel?.Preisgrund}");
            return alt;
        }

        Materialposition Gewechselt(Materialposition alt)
        {
            if (ziel?.Nummer is null)
            {
                offen.Add($"Werkstoff „{angefragt.Werkstoff ?? "ohne Angabe"}“ steht nicht im Stamm: Material von Hand ändern, gerechnet ist weiter mit {alt.Bezeichnung}.");
                return alt;
            }
            if (ziel.PreisEuro is null && !alt.Beigestellt)
            {
                offen.Add($"Zu {ziel.Klartext} fehlt der Materialpreis: Material und Preis von Hand ändern, gerechnet ist weiter mit {alt.Bezeichnung}.{ziel.Preisgrund}");
                return alt;
            }
            return Materialanpassung.MitWerkstoff(alt, ziel, []);
        }
    }
}
