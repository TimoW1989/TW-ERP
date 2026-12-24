using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

internal enum Pruefstufe
{
    /// <summary>Ohne sie kein endgültiger Beleg.</summary>
    Pflicht,

    /// <summary>Wird gemeldet, hält nichts auf.</summary>
    Hinweis,
}

/// <summary>Womit geprüft wird. Ohne Beleg (Pflege in OX02) bleiben Punkte offen, die nur der Beleg erfüllt.</summary>
internal sealed record Pruefstoff(Firmendaten Firma, bool MitBank, Beleg? Beleg)
{
    public Rechtsformregel Regel { get; } = Rechtsformregel.Zu(Firma.Rechtsform);
}

/// <summary>Eine Zeile der Prüfliste.</summary>
/// <param name="Belegarten">null = jede.</param>
/// <param name="Rechtsformen">null = jede.</param>
/// <param name="Feld">Feld der Pflegeseite; null, wenn die Angabe vom Beleg kommt.</param>
internal sealed record Pruefpunkt(string Bezeichnung, Func<Rechtsformregel, Belegart, string> Grundlage, Pruefstufe Stufe, IReadOnlyList<Belegart>? Belegarten, Func<Rechtsformregel, bool>? Rechtsformen, string? Feld, Func<Pruefstoff, bool> Erfuellt)
{
    public bool Gilt(Belegart art, Rechtsformregel regel) => (Belegarten is null || Belegarten.Contains(art)) && (Rechtsformen is null || Rechtsformen(regel));

    /// <summary>„fehlt“ passte nicht zu „Firma mit dem Zusatz …“; der Text nennt die Angabe, der Aufrufer sagt, dass sie fehlt.</summary>
    public string Text(Rechtsformregel regel) => Bezeichnung.Replace("{Zusatz}", regel.Beispiel, StringComparison.Ordinal);
}

/// <summary>
/// Pflichtangaben je Belegart als Daten: Geschäftsbriefe nach Rechtsform, Rechnungen nach § 14 UStG. Technische Umsetzung, keine
/// Rechtsberatung. Bedingte Fälle (§ 14a UStG, Kleinbeträge, Kleinunternehmer) entscheidet das Modul, das die Rechnung baut.
/// </summary>
internal static class Pruefliste
{
    /// <summary>Transaktionscode der Pflegeseite.</summary>
    public const string Tcode = "OX02";

    /// <summary>So viele Lücken genügen, um den Fehler zu finden.</summary>
    private const int MaxLuecken = 40;

    private static readonly Belegart[] Abrechnung = [Belegart.Rechnung, Belegart.Gutschrift];

    public static IReadOnlyList<Pruefpunkt> Punkte { get; } =
    [
        Firma("Firma", "firma", s => s.Firma.Firma is not null, (r, art) => r.Form == Rechtsform.Sonstige ? Absender(art) : r.Grundlage),
        Firma("Rechtsform im Namen der Firma ({Zusatz})", "firma", s => s.Regel.Benannt(s.Firma.Firma), nur: r => r.Bezeichnung is not null),
        Firma("Straße und Hausnummer", "strasse", s => s.Firma.Strasse is not null, (_, art) => Absender(art)),
        Firma("Postleitzahl", "plz", s => s.Firma.Plz is not null, (_, art) => Absender(art)),
        Firma("Ort", "ort", s => s.Firma.Ort is not null, (_, art) => Absender(art)),
        Firma("Sitz", "sitz", s => s.Firma.Sitz is not null, nur: r => r.Register is not null),
        Firma("Registergericht", "registergericht", s => s.Firma.Registergericht is not null, nur: r => r.Register is not null),
        Firma("Registernummer", "registernummer", s => s.Firma.Registernummer is not null, nur: r => r.Register is not null),
        Firma("Vertretung mit Vor- und Zunamen", "vertretung", s => s.Firma.Vertretung.Any(v => !v.Komplementaerin && s.Regel.Funktionen.Contains(v.Funktion)), nur: r => r.VertretungPflicht),
        Firma("Vorsitz des Aufsichtsrats", "aufsichtsrat", s => s.Firma.Aufsichtsrat is not null, nur: r => r.AufsichtsratPflicht),
        Firma("Firma der Komplementärin mit Rechtsform", "komplFirma", s => Rechtsformregel.KomplementaerinBenannt(s.Firma.Komplementaerin.Firma), nur: r => r.MitKomplementaerin),
        Firma("Sitz der Komplementärin", "komplSitz", s => s.Firma.Komplementaerin.Sitz is not null, nur: r => r.MitKomplementaerin),
        Firma("Registergericht der Komplementärin", "komplRegistergericht", s => s.Firma.Komplementaerin.Registergericht is not null, nur: r => r.MitKomplementaerin),
        Firma("Registernummer der Komplementärin", "komplRegisternummer", s => s.Firma.Komplementaerin.Registernummer is not null, nur: r => r.MitKomplementaerin),
        Firma("Geschäftsführung der Komplementärin", "komplVertretung", s => s.Firma.Vertretung.Any(v => v.Komplementaerin), nur: r => r.MitKomplementaerin),
        Firma("USt-IdNr. oder Steuernummer", "ustIdNr", s => (s.Firma.UstIdNr ?? s.Firma.Steuernummer) is not null, (_, _) => "§ 14 Abs. 4 Nr. 2 UStG", arten: Abrechnung),
        Firma("Bankverbindung, die am Belegdatum gilt", "bank", s => s.MitBank, (_, _) => "für die Zahlung", arten: [Belegart.Rechnung, Belegart.Mahnung], stufe: Pruefstufe.Hinweis),
        Firma("Verweis auf die AGB", "agb", s => s.Firma.Agb is not null, (_, _) => "nur, wenn AGB verwendet werden", arten: [Belegart.Angebot, Belegart.Auftragsbestaetigung], stufe: Pruefstufe.Hinweis),
        Vom("Empfänger mit Anschrift", "§ 14 Abs. 4 Nr. 1 UStG", Abrechnung, MitEmpfaenger),
        Vom("Empfänger mit Anschrift", "Geschäftsbrief", [.. Enum.GetValues<Belegart>().Except([.. Abrechnung, Belegart.Preisliste])], MitEmpfaenger),
        // Eine Preisliste rechnet nichts ab: Es genügt, für wen sie gilt.
        Vom("Empfänger", "für wen die Preise gelten", [Belegart.Preisliste], MitEmpfaenger),
        Vom("Belegnummer, Datum und Positionen mit Menge", "§ 14 Abs. 4 Nr. 3 bis 5 UStG", Abrechnung, b => !string.IsNullOrWhiteSpace(b.Nummer) && b.Positionen.Any(p => p.Mengen.Count > 0)),
        Vom("Zeitpunkt der Lieferung oder Leistung", "§ 14 Abs. 4 Nr. 6 UStG", Abrechnung, b => Hat(b, Belegpflicht.Leistungszeitpunkt)),
        Vom("Entgelt, Steuersatz und Steuerbetrag oder Grund der Befreiung", "§ 14 Abs. 4 Nr. 7 und 8 UStG", Abrechnung, b => Hat(b, Belegpflicht.Steuerausweis)),
        Vom("Bezug auf die Rechnung", "§ 31 Abs. 5 UStDV", [Belegart.Gutschrift], b => Hat(b, Belegpflicht.Rechnungsbezug)),
        Vom("Bezug auf die Rechnung", "Zuordnung der Forderung", [Belegart.Mahnung], b => Hat(b, Belegpflicht.Rechnungsbezug)),
        Vom("Tag der Lieferung", "Leistungszeitpunkt der Rechnung", [Belegart.Lieferschein], b => Hat(b, Belegpflicht.Leistungszeitpunkt), Pruefstufe.Hinweis),
    ];

    public static IEnumerable<Pruefpunkt> Fuer(Belegart art, Rechtsformregel regel) => Punkte.Where(p => p.Gilt(art, regel));

    /// <summary>Offene Punkte des Belegs.</summary>
    public static IReadOnlyList<Pruefpunkt> Offen(Belegart art, Pruefstoff stoff) => [.. Fuer(art, stoff.Regel).Where(p => !p.Erfuellt(stoff))];

    public static FehlendeAngabe AlsFehlend(Pruefpunkt p, Rechtsformregel regel, Belegart art) => new(p.Text(regel), p.Grundlage(regel, art), p.Feld is { } feld ? $"#/t/{Tcode}?feld={feld}" : null);

    /// <summary>Was laut Aufrufer am Beleg und an den Positionen fehlt; kein Punkt der Liste, die die Firmendaten zeigen.</summary>
    public static IReadOnlyList<FehlendeAngabe> OffenePositionen(Beleg b) => [.. b.Fehlend, .. b.Positionen.SelectMany(p => p.Fehlend).Take(MaxLuecken)];

    /// <summary>Pflege der fehlenden Angabe als Transaktionscode, wenn das Sprungziel einen nennt.</summary>
    public static string? Pflege(FehlendeAngabe a) => a.Sprungziel is { } ziel && ziel.StartsWith("#/t/", StringComparison.Ordinal) ? ziel[4..].Split('?')[0] : null;

    /// <summary>Ein englischer Beleg druckt sonst den deutschen Satz.</summary>
    public static IReadOnlyList<FehlendeAngabe> OhneUebersetzung(Beleg b, Firmendaten firma, Vorlage vorlage) => b.Sprache == Belegsprache.De ? [] :
    [
        .. firma.Agb is not null && firma.AgbEn is null ? [new FehlendeAngabe("englischer Verweis auf die AGB", "Beleg in einer Sprache", $"#/t/{Tcode}?feld=agbEn")] : Array.Empty<FehlendeAngabe>(),
        .. vorlage.Zusatz is not null && vorlage.ZusatzEn is null ? [new FehlendeAngabe("englischer Zusatz im Seitenfuß", "Beleg in einer Sprache", $"#/t/{Belegsaetze.Tcode}?feld=zusatzEn")] : Array.Empty<FehlendeAngabe>(),
    ];

    public static bool InStueck(Mengenzeile m) => string.Equals(m.Menge.Einheit, "STK", StringComparison.OrdinalIgnoreCase);

    /// <summary>Grundlage aus der Rechtsform, wenn keine eigene genannt ist.</summary>
    private static Pruefpunkt Firma(string bezeichnung, string feld, Func<Pruefstoff, bool> erfuellt, Func<Rechtsformregel, Belegart, string>? grundlage = null, IReadOnlyList<Belegart>? arten = null, Func<Rechtsformregel, bool>? nur = null, Pruefstufe stufe = Pruefstufe.Pflicht) =>
        new(bezeichnung, grundlage ?? ((r, _) => r.Grundlage), stufe, arten, nur, feld, erfuellt);

    private static Pruefpunkt Vom(string bezeichnung, string grundlage, IReadOnlyList<Belegart>? arten, Func<Beleg, bool> erfuellt, Pruefstufe stufe = Pruefstufe.Pflicht) =>
        new(bezeichnung, (_, _) => grundlage, stufe, arten, null, null, s => s.Beleg is { } b && erfuellt(b));

    /// <summary>Das Umsatzsteuergesetz verlangt den Absender nur auf Rechnung und Gutschrift.</summary>
    private static string Absender(Belegart art) => Abrechnung.Contains(art) ? "Absender, § 14 Abs. 4 UStG" : "Absender";

    private static bool MitEmpfaenger(Beleg b) => b.Anschrift.Any(z => !string.IsNullOrWhiteSpace(z));

    private static bool Hat(Beleg b, Belegpflicht art) => b.Pflichtangaben.Any(p => p.Art == art && !string.IsNullOrWhiteSpace(p.Wert));
}
