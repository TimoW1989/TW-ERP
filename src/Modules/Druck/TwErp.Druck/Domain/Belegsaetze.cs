using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Vorgabetext des Mandanten für eine Stelle; der des Partners geht vor.</summary>
internal sealed record Vorgabetext(Textplatz Platz, Belegsprache Sprache, string? Partner, string Text);

/// <param name="Name">Name der Stelle in Meldungen.</param>
/// <param name="De">Satz ab Werk; null = es gibt keinen, der Betrieb muss ihn hinterlegen.</param>
internal sealed record Satz(Textplatz Platz, string Name, string? De, string? En);

/// <summary>
/// Kurze feste Sätze der Belege. Sie sind keine Rechtsberatung: Jeder lässt sich je Mandant und Partner als Textbaustein (OVT1) ersetzen und gehört vor dem ersten
/// echten Beleg fachkundig geprüft.
/// </summary>
internal static class Belegsaetze
{
    /// <summary>Transaktionscode der Pflegeseite.</summary>
    public const string Tcode = "OVT1";

    public static IReadOnlyList<Satz> Alle { get; } =
    [
        new(Textplatz.Nettohinweis, "Hinweis auf Nettopreise", "Alle Preise sind Nettopreise zuzüglich gesetzlicher Umsatzsteuer, soweit sie anfällt.", "All prices are net, plus statutory VAT where applicable."),
        new(Textplatz.Zahlungsfrist, "Beginn der Zahlungsfrist", "Fristen laufen ab Rechnungsdatum.", "Periods run from the date of invoice."),
        new(Textplatz.Verpackung, "Verpackung", null, null),
        new(Textplatz.Zwischenmengen, "Regel für Zwischenmengen", "Für Mengen zwischen zwei Staffeln gilt der Preis der nächstkleineren angebotenen Menge.", "For quantities between two price breaks, the price of the next lower quantity offered applies."),
        new(Textplatz.Lieferbeginn, "Beginn der Lieferzeit", "ab Auftragsbestätigung", "from order confirmation"),
        new(Textplatz.Materialeingang, "Beginn der Lieferzeit bei Beistellung", "ab Eingang des beigestellten Materials", "from receipt of the material supplied by you"),
        new(Textplatz.EigentumKunde, "Eigentum beim Kunden", "Geht nach vollständiger Bezahlung in Ihr Eigentum über.", "Becomes your property upon full payment."),
        new(Textplatz.Bestellweg, "So wird bestellt", "Zum Bestellen genügt eine Nachricht mit Angebotsnummer, Positionen und Mengen.", "To order, simply send us the quotation number, items and quantities."),
        new(Textplatz.EigentumLieferant, "Eigentum beim Lieferanten", "Bleibt unser Eigentum.", "Remains our property."),
        // Beispieltexte: Sie beschreiben nur die Tabelle und sagen nichts über die rechtliche Wirkung.
        new(Textplatz.Abweichungen, "Hinweis zu Abweichungen von der Bestellung", "In diesen Punkten unterscheidet sich die Bestätigung von Ihrer Bestellung. Bitte prüfen Sie sie.", "In these points our confirmation differs from your order. Please check them."),
        new(Textplatz.Aenderungen, "Hinweis zu Änderungen gegenüber der vorigen Version", "Bitte prüfen Sie die geänderten Punkte. Alles Übrige bleibt, wie wir es bestätigt haben.", "Please check the points that have changed. Everything else remains as confirmed."),
    ];

    public static Satz? Finde(Textplatz platz) => Alle.FirstOrDefault(s => s.Platz == platz);

    public static FehlendeAngabe Englisch(string name) => new($"englischer Text „{name}“", "Beleg in einer Sprache", $"#/t/{Tcode}");
}

/// <summary>Sätze eines Belegs: Textbaustein des Partners, sonst der allgemeine, sonst der ab Werk. Merkt sich, was in der Sprache des Belegs fehlt.</summary>
internal sealed class Satzwahl(Belegsprache sprache, string? partner, IReadOnlyList<Vorgabetext> vorgaben)
{
    private readonly List<FehlendeAngabe> _fehlend = [];

    public IReadOnlyList<FehlendeAngabe> Fehlend => [.. _fehlend.Distinct()];

    /// <summary>null, wenn es für die Stelle keinen Text gibt.</summary>
    public string? Text(Textplatz platz)
    {
        var satz = Belegsaetze.Finde(platz);
        if (Eigen(platz, sprache) is { } eigen)
        {
            return eigen;
        }
        if (sprache == Belegsprache.De)
        {
            return satz?.De;
        }
        // Der Satz ab Werk könnte dem eigenen deutschen widersprechen: Dann fehlt die Übersetzung.
        if (Eigen(platz, Belegsprache.De) is { } deutsch)
        {
            _fehlend.Add(Belegsaetze.Englisch(satz?.Name ?? "Textbaustein"));
            return satz?.En ?? deutsch;
        }
        return satz?.En;
    }

    /// <summary>Kopf- und Fußtext wählt der Aufrufer; bleibt er leer, obwohl es ihn deutsch gibt, fehlt die Übersetzung.</summary>
    public void PruefeFrei(Textplatz platz, string? text, string name)
    {
        if (sprache != Belegsprache.De && Briefkopfregeln.Leer(text) is null && Eigen(platz, Belegsprache.De) is not null && Eigen(platz, sprache) is null)
        {
            _fehlend.Add(Belegsaetze.Englisch(name));
        }
    }

    private string? Eigen(Textplatz platz, Belegsprache s)
    {
        var passend = vorgaben.Where(v => v.Platz == platz && v.Sprache == s && (v.Partner is null || v.Partner == partner)).ToList();
        return Briefkopfregeln.Leer((passend.Find(v => v.Partner is not null) ?? passend.FirstOrDefault())?.Text);
    }
}

/// <summary>Was der Beleg außer den Eingaben des Aufrufers druckt.</summary>
/// <param name="Zeilen">Konditionen unter der Summe: Bezeichnung und Text.</param>
/// <param name="Lieferzeiten">Je Positionsnummer, wenn sie sich unterscheiden; sonst steht sie in den Zeilen.</param>
/// <param name="Eigentum">Je Positionsnummer der Satz zum Eigentum am Werkzeug.</param>
internal sealed record Belegzusatz(IReadOnlyList<Belegangabe> Zeilen, IReadOnlyDictionary<string, string> Lieferzeiten, IReadOnlyDictionary<string, string> Eigentum)
{
    /// <summary>Satz über den Abweichungen von der Bestellung; null ohne Abweichung.</summary>
    public string? Abweichungssatz { get; init; }

    /// <summary>Satz über den Änderungen gegenüber der vorigen Version; null ohne Änderung.</summary>
    public string? Aenderungssatz { get; init; }

    public static Belegzusatz Leer { get; } = new([], new Dictionary<string, string>(), new Dictionary<string, string>());
}

/// <summary>Stellt die Konditionen zusammen und meldet, was dem Empfänger fehlen würde.</summary>
internal static class Konditionenregel
{
    private const string Grundlage = "Konditionen auf jedem Beleg";

    private static readonly string[] Verpackungsworte = ["verpack", "packag", "packing"];

    private static readonly Belegart[] Voll = [Belegart.Angebot, Belegart.Auftragsbestaetigung, Belegart.Bestellung];

    /// <summary>Beleg mit Wahlmengen: eine zählende Position mit mehreren Mengen.</summary>
    public static bool Staffel(Beleg b) => b.Positionen.Any(p => p.Art == Positionsart.Normal && p.Mengen.Count > 1);

    public static (Belegzusatz Zusatz, IReadOnlyList<FehlendeAngabe> Fehlend, IReadOnlyList<string> Hinweise) Erzeugen(Beleg b, IReadOnlyList<Vorgabetext> vorgaben)
    {
        var de = b.Sprache == Belegsprache.De;
        string T(string deutsch, string englisch) => de ? deutsch : englisch;
        var saetze = new Satzwahl(b.Sprache, b.Partner, vorgaben);
        var voll = Voll.Contains(b.Art);
        var k = b.Konditionen;
        List<Belegangabe> zeilen = [];
        List<FehlendeAngabe> fehlend = [];
        List<string> hinweise = [];
        void Zeile(string bezeichnung, string? text)
        {
            if (Briefkopfregeln.Leer(text) is { } t)
            {
                zeilen.Add(new(bezeichnung, t));
            }
        }

        saetze.PruefeFrei(Textplatz.Kopf, b.Kopftext, "Einleitung");
        saetze.PruefeFrei(Textplatz.Fuss, b.Fusstext, "Schluss");

        var liefernd = b.Positionen.Where(p => p.Einmalig is null && p.Mengen.Count > 0).ToList();
        string Dauer(Lieferzeit l) => l.Arbeitstage == 0 ? T("ab Lager", "ex stock")
            : $"{l.Arbeitstage} {(l.Arbeitstage == 1 ? T("Arbeitstag", "working day") : T("Arbeitstage", "working days"))} {saetze.Text(l.Ab == Lieferbeginn.Materialeingang ? Textplatz.Materialeingang : Textplatz.Lieferbeginn)}";
        var einmal = liefernd.Count > 0 && liefernd.All(p => p.Lieferzeit is not null) && liefernd.Select(p => p.Lieferzeit).Distinct().Count() == 1;
        var lieferzeiten = einmal ? [] : liefernd.Where(p => p.Lieferzeit is not null).DistinctBy(p => p.Nummer).ToDictionary(p => p.Nummer, p => Dauer(p.Lieferzeit!));
        // Die Auftragsbestätigung nennt statt der Lieferzeit den zugesagten Termin; ihn prüft das Modul Auftrag.
        if (b.Art == Belegart.Angebot && liefernd.Where(p => p.Lieferzeit is null).Select(p => p.Nummer).ToList() is { Count: > 0 } ohne)
        {
            hinweise.Add($"Nicht angegeben: Lieferzeit in Position {string.Join(", ", ohne.Take(10))}{(ohne.Count > 10 ? " …" : "")}.");
        }

        Zeile(T("Lieferzeit", "Lead time"), einmal ? Dauer(liefernd[0].Lieferzeit!) : lieferzeiten.Count > 0 && liefernd.All(p => p.Lieferzeit is not null) ? T("siehe Positionen", "see items") : null);
        Zeile(T("Zwischenmengen", "Other quantities"), voll && Staffel(b) ? saetze.Text(Textplatz.Zwischenmengen) : null);
        Zeile(T("Zuschläge", "Surcharges"), string.Join('\n', k.Zuschlaege));
        Zeile(T("Zahlung", "Payment"), Briefkopfregeln.Leer(k.Zahlung) is not { } zahlung ? null : MitFrist(zahlung, saetze));
        Zeile(T("Lieferung", "Delivery"), k.Lieferung);
        var verpackung = Briefkopfregeln.Leer(k.Verpackung) ?? (voll && !NenntVerpackung(k.Lieferung) ? saetze.Text(Textplatz.Verpackung) : null);
        Zeile(T("Verpackung", "Packaging"), verpackung);
        Zeile(T("Bestellung", "Ordering"), b.Art == Belegart.Angebot ? saetze.Text(Textplatz.Bestellweg) : null);
        Zeile(T("Preise", "Prices"), voll && k.Nettopreise ? saetze.Text(Textplatz.Nettohinweis) : null);

        if ((voll || b.Art == Belegart.Rechnung) && Briefkopfregeln.Leer(k.Zahlung) is null)
        {
            fehlend.Add(new("Zahlungsbedingung", Grundlage, null));
        }
        if (voll && Briefkopfregeln.Leer(k.Lieferung) is null)
        {
            fehlend.Add(new("Lieferbedingung", Grundlage, null));
        }
        if (voll && verpackung is null && !NenntVerpackung(k.Lieferung))
        {
            fehlend.Add(new("Angabe zur Verpackung, in der Lieferbedingung oder als Textbaustein", Grundlage, $"#/t/{Belegsaetze.Tcode}"));
        }
        if (b.Kontakt is { } kontakt && (kontakt.Telefon is null || kontakt.EMail is null))
        {
            hinweise.Add($"Nicht angegeben: {string.Join(" und ", new[] { kontakt.Telefon is null ? "Durchwahl" : null, kontakt.EMail is null ? "E-Mail" : null }.OfType<string>())} von {kontakt.Name}.");
        }

        var eigentum = b.Positionen.Where(p => p.Einmalig?.Eigentum is not null).DistinctBy(p => p.Nummer)
            .ToDictionary(p => p.Nummer, p => saetze.Text(p.Einmalig!.Eigentum == Eigentum.Kunde ? Textplatz.EigentumKunde : Textplatz.EigentumLieferant)!);
        var abweichungssatz = b.Abweichungen.Count > 0 ? saetze.Text(Textplatz.Abweichungen) : null;
        var aenderungssatz = b.Aenderungen.Count > 0 ? saetze.Text(Textplatz.Aenderungen) : null;
        return (new(zeilen, lieferzeiten, eigentum) { Abweichungssatz = abweichungssatz, Aenderungssatz = aenderungssatz }, [.. fehlend, .. saetze.Fehlend], hinweise);
    }

    /// <summary>„14 Tage 2 % Skonto“ sagt nicht, ab wann. Vorkasse nennt keine Tage und bleibt unverändert.</summary>
    private static string MitFrist(string zahlung, Satzwahl saetze)
    {
        bool Nennt(params string[] worte) => worte.Any(w => zahlung.Contains(w, StringComparison.OrdinalIgnoreCase));
        return !Nennt("tag", "day") || Nennt("rechnungsdatum", "rechnungsstellung", "rechnungserhalt", "rechnungseingang", "date of invoice", "invoice date", "receipt of invoice") || saetze.Text(Textplatz.Zahlungsfrist) is not { } frist
            ? zahlung : $"{zahlung.TrimEnd('.', ' ')}. {frist}";
    }

    private static bool NenntVerpackung(string? text) => text is not null && Verpackungsworte.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
}
