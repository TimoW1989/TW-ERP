namespace TwErp.Partner.Domain.Import;

/// <summary>Bedeutung einer Spalte beim Einlesen von Partnern.</summary>
internal enum Importfeld
{
    Ignorieren,
    Name,
    Name2,
    Kurzname,
    Strasse,
    Hausnummer,
    Plz,
    Ort,
    Land,
    Telefon,
    EMail,
    UstIdNr,
    Steuernummer,
    Debitorennummer,
    Kreditorennummer,
    Zahlungsbedingung,
    Lieferbedingung,
    Rolle,
    Bemerkung,
    Ansprechpartner,
    AnsprechpartnerTelefon,
    AnsprechpartnerEMail,
    Mindestauftragswert,
}

/// <param name="Hilfe">Was in der Spalte steht, für die Seite und die Vorlage.</param>
/// <param name="Person">Personenbezogen: nie von selbst zugeordnet und nie gemerkt.</param>
internal sealed record Importfeldinfo(Importfeld Feld, string Text, string Hilfe, bool Person = false);

/// <param name="Person">Die Überschrift klingt nach einer Person; deshalb bleibt die Spalte ohne ausdrückliche Zuordnung ungelesen.</param>
internal sealed record Spaltenvorschlag(Importfeld Feld, bool Person);

/// <summary>Überschriften erkennen und Zuordnungen merken.</summary>
internal static class Importspalten
{
    public static IReadOnlyList<Importfeldinfo> Felder { get; } =
    [
        new(Importfeld.Name, "Name", "Firma, Pflicht"),
        new(Importfeld.Name2, "Name 2", "Zusatz zum Namen"),
        new(Importfeld.Kurzname, "Kurzname", "für Listen; leer = aus dem Namen"),
        new(Importfeld.Strasse, "Straße", "mit oder ohne Hausnummer"),
        new(Importfeld.Hausnummer, "Hausnummer", "wird an die Straße gehängt"),
        new(Importfeld.Plz, "PLZ", "fehlende Null vorn wird bei deutschen PLZ ergänzt"),
        new(Importfeld.Ort, "Ort", "auch „12345 Musterstadt“"),
        new(Importfeld.Land, "Land", "Kürzel oder Name; leer = Deutschland"),
        new(Importfeld.Telefon, "Telefon", "Zentrale der Firma"),
        new(Importfeld.EMail, "E-Mail", "Adresse der Firma"),
        new(Importfeld.UstIdNr, "USt-IdNr.", "z. B. DE und 9 Ziffern"),
        new(Importfeld.Steuernummer, "Steuernummer", ""),
        new(Importfeld.Debitorennummer, "Debitorennummer", "bisherige Kundennummer, eindeutig"),
        new(Importfeld.Kreditorennummer, "Kreditorennummer", "bisherige Lieferantennummer, eindeutig"),
        new(Importfeld.Zahlungsbedingung, "Zahlungsbedingung", "Schlüssel aus OBB8"),
        new(Importfeld.Lieferbedingung, "Lieferbedingung", "Schlüssel aus OBB8"),
        new(Importfeld.Mindestauftragswert, "Mindestauftragswert", "nur Kunden, netto in €; leer = Standard, 0 = keiner"),
        new(Importfeld.Rolle, "Rolle", "Kunde, Lieferant, Fremdbearbeiter, Spediteur; mehrere mit Komma"),
        new(Importfeld.Bemerkung, "Bemerkung", ""),
        new(Importfeld.Ansprechpartner, "Ansprechpartner", "Name der Person", Person: true),
        new(Importfeld.AnsprechpartnerTelefon, "Telefon der Person", "", Person: true),
        new(Importfeld.AnsprechpartnerEMail, "E-Mail der Person", "", Person: true),
    ];

    /// <summary>Spalten der Vorlage zum Herunterladen: ohne Personen, die kommen nur auf ausdrücklichen Wunsch dazu.</summary>
    public static IReadOnlyList<Importfeld> Vorlage { get; } = [.. Felder.Where(f => !f.Person && f.Feld != Importfeld.Hausnummer).Select(f => f.Feld)];

    private static readonly Dictionary<string, Importfeld> Bekannt = new (Importfeld Feld, string[] Namen)[]
    {
        (Importfeld.Name, ["name", "name1", "firma", "firma1", "firmenname", "firmenbezeichnung", "kunde", "kundenname", "lieferant", "lieferantenname", "partner", "company", "companyname", "unternehmen"]),
        (Importfeld.Name2, ["name2", "firma2", "namenszusatz", "zusatz", "firmenzusatz"]),
        (Importfeld.Kurzname, ["kurzname", "kurzbezeichnung", "suchbegriff", "suchname", "matchcode"]),
        (Importfeld.Strasse, ["strasse", "str", "strassenr", "strassehausnummer", "strasseundhausnummer", "strasseundnr", "strassehausnr", "anschrift", "adresse", "street"]),
        (Importfeld.Hausnummer, ["hausnummer", "hausnr", "hnr"]),
        (Importfeld.Plz, ["plz", "postleitzahl", "zip", "zipcode", "postcode"]),
        (Importfeld.Ort, ["ort", "stadt", "city", "plzort", "plzundort"]),
        (Importfeld.Land, ["land", "laendercode", "laenderkennzeichen", "laenderkuerzel", "lkz", "staat", "country"]),
        (Importfeld.Telefon, ["telefon", "telefon1", "telefonnummer", "telefonnr", "tel", "telnr", "zentrale", "telefonzentrale", "phone"]),
        (Importfeld.EMail, ["email", "mail", "emailadresse", "emailfirma"]),
        (Importfeld.UstIdNr, ["ustidnr", "ustid", "ustidentnr", "ustidentnummer", "umsatzsteuerid", "umsatzsteueridentifikationsnummer", "vatid", "vat", "uid", "uidnummer"]),
        (Importfeld.Steuernummer, ["steuernummer", "steuernr", "stnr"]),
        (Importfeld.Debitorennummer, ["debitorennummer", "debitornummer", "debitorennr", "debitornr", "debitor", "kundennummer", "kundennr", "kdnr", "kundnr"]),
        (Importfeld.Kreditorennummer, ["kreditorennummer", "kreditornummer", "kreditorennr", "kreditornr", "kreditor", "lieferantennummer", "lieferantennr", "liefnr"]),
        (Importfeld.Zahlungsbedingung, ["zahlungsbedingung", "zahlungsbedingungen", "zahlungsziel"]),
        (Importfeld.Lieferbedingung, ["lieferbedingung", "lieferbedingungen", "incoterm", "incoterms"]),
        (Importfeld.Mindestauftragswert, ["mindestauftragswert", "mindestauftragswertnetto", "mindestauftrag"]),
        (Importfeld.Rolle, ["rolle", "rollen", "partnerart", "partnertyp"]),
        (Importfeld.Bemerkung, ["bemerkung", "bemerkungen", "notiz", "notizen", "kommentar"]),
    }.SelectMany(g => g.Namen, (g, name) => (g.Feld, Name: name)).ToDictionary(x => x.Name, x => x.Feld, StringComparer.Ordinal);

    /// <summary>Wortteile, die auf eine Person deuten.</summary>
    private static readonly string[] Personenteile =
        ["ansprech", "kontakt", "vorname", "nachname", "familienname", "anrede", "geburt", "mobil", "handy", "privat", "durchwahl", "sachbearbeiter", "geschaeftsfuehrer", "inhaber", "contact", "person"];

    /// <summary>Überschrift ohne Umlaute, Leer- und Satzzeichen.</summary>
    public static string Schluessel(string? kopf) => string.Concat(Namensform.Falten(kopf).Where(char.IsLetterOrDigit));

    /// <summary>Vorschlag je Überschrift; jede Bedeutung nur einmal, die erste gewinnt.</summary>
    public static IReadOnlyList<Spaltenvorschlag> Erkennen(IReadOnlyList<string> kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        var vergeben = new HashSet<Importfeld>();
        return
        [
            .. kopf.Select(k =>
            {
                var s = Schluessel(k);
                if (Array.Exists(Personenteile, t => s.Contains(t, StringComparison.Ordinal)))
                {
                    return new Spaltenvorschlag(Importfeld.Ignorieren, true);
                }
                return new(Bekannt.TryGetValue(s, out var feld) && vergeben.Add(feld) ? feld : Importfeld.Ignorieren, false);
            }),
        ];
    }

    /// <summary>
    /// Trägt die Zeile Überschriften? Zwei bekannte genügen, auch solche für Personen; eine allein nur ohne Ziffern in der Zeile und wenn sie nicht
    /// auch ein Wert sein kann („Kunde“ in der Spalte Rolle).
    /// </summary>
    public static bool IstKopf(IReadOnlyList<string> zeile)
    {
        var bekannt = zeile.Zip(Erkennen(zeile)).Where(x => x.Second.Feld != Importfeld.Ignorieren || x.Second.Person).Select(x => x.First).ToList();
        return bekannt.Count >= 2 || (bekannt.Count == 1 && !zeile.Any(z => z.Any(char.IsAsciiDigit)) && !Importleser.IstRolle(bekannt[0]));
    }

    /// <summary>Personenbezogene Zuordnungen gelten nur für den Lauf, in dem jemand sie trifft.</summary>
    public static Importfeld ZumMerken(Importfeld feld) => Felder.FirstOrDefault(f => f.Feld == feld) is { Person: true } ? Importfeld.Ignorieren : feld;
}
