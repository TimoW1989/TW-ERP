using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Demo;

internal sealed record Demorolle(Partnerrolle Rolle, Rollenstatus Status, string? Zahlung = null, string? Lieferung = null, string? Versandart = null, string? Regelspediteur = null, string? UnsereNummer = null,
    decimal? Mindestbestellwert = null, int? LieferzeitTage = null, string? Verfahren = null, decimal? Mindestauftragswert = null);

internal sealed record Demoadresse(Adressart Art, string? Bezeichnung, string Strasse, string Plz, string Ort, string Land = "DE", string? Anlieferzeiten = null, string? Fahrerhinweis = null, string? RechnungsEMail = null);

internal sealed record Demoperson(string Name, string Aufgaben, string? Telefon, string? EMail, string? VorgabeFuer = null, bool Inaktiv = false);

internal sealed record Demosperre(Sperrart Art, Sperrgrundart Grund, string? Text);

internal sealed record Demovorgabe(Vorgabeart Art, string Wert, int? Lieferadresse = null, string? Artikel = null, string? Zusatz = null, string? Quelle = null);

internal sealed record Demopartner(string Nummer, string Name, string Kurzname, IReadOnlyList<Demorolle> Rollen, IReadOnlyList<Demoadresse> Adressen, IReadOnlyList<Demoperson> Personen)
{
    public string Land { get; init; } = "DE";

    public string? UstIdNr { get; init; }

    public string? Debitorennummer { get; init; }

    public string? Kreditorennummer { get; init; }

    public string? Bemerkung { get; init; }

    public string? ErsetztDurch { get; init; }

    public IReadOnlyList<Demosperre> Sperren { get; init; } = [];

    public IReadOnlyList<Demovorgabe> Vorgaben { get; init; } = [];
}

/// <summary>
/// Frei erfundene Partner des Demomandanten, erkennbar unecht: Namen mit Demo, Muster oder Beispiel, PLZ 00…, Telefon mit Vorwahl 000,
/// E-Mail unter den für Beispiele reservierten Domänen, USt-IdNr. aus einem nicht vergebenen Bereich mit gültiger Prüfziffer.
/// </summary>
internal static class Demostamm
{
    public static IReadOnlyList<(string Schluessel, string Bezeichnung, int Netto, decimal? Skonto, int? SkontoTage, string Text, string TextEn, bool Vorgabe)> Zahlungsbedingungen { get; } =
    [
        ("N30", "30 Tage netto", 30, null, null, "Zahlbar innerhalb von 30 Tagen ohne Abzug.", "Payable within 30 days net.", true),
        ("S14", "14 Tage 2 %, 30 Tage netto", 30, 2m, 14, "Zahlbar innerhalb von 14 Tagen mit 2 % Skonto oder 30 Tagen netto.", "2 % discount within 14 days, 30 days net.", false),
        ("VK", "Vorkasse", 0, null, null, "Lieferung nach Zahlungseingang.", "Delivery after receipt of payment.", false),
    ];

    public static IReadOnlyList<(string Schluessel, string Bezeichnung, string? Ort, string Text, string TextEn, bool Vorgabe)> Lieferbedingungen { get; } =
    [
        ("EXW", "Ab Werk", "Musterstadt", "Ab Werk Musterstadt, ausschließlich Verpackung.", "Ex works Musterstadt, excluding packaging.", true),
        ("FH", "Frei Haus", null, "Frei Haus einschließlich Verpackung.", "Free delivery including packaging.", false),
    ];

    public static IReadOnlyList<Demopartner> Partner { get; } =
    [
        new("100001", "Demokunde 10001 GmbH", "Demokunde 10001",
            [new(Partnerrolle.Kunde, Rollenstatus.Aktiv, "S14", "FH", "Spedition", "100006")],
            [
                new(Adressart.Haupt, null, "Musterstraße 1", "00001", "Musterstadt", RechnungsEMail: "rechnung@kunde1.example.com"),
                new(Adressart.Liefer, "Werk Süd", "Beispielweg 20", "00002", "Beispielhausen", Anlieferzeiten: "Mo–Do 7–15 Uhr, Fr bis 12 Uhr", Fahrerhinweis: "Tor 3, Stapler vorhanden"),
            ],
            [
                new("Erika Beispiel", "Einkauf", "+49 000 10001-11", "einkauf@kunde1.example.com", "Angebot,Auftragsbestaetigung"),
                new("Max Demo", "Technik,Qualitaet", "+49 000 10001-12", "technik@kunde1.example.com", "Reklamation"),
            ])
        {
            UstIdNr = "DE000000100",
            Debitorennummer = "D10001",
            Vorgaben =
            [
                new(Vorgabeart.Rezyklat, Vorgaben.RezyklatGesperrt, Quelle: "Demo-Rahmenvertrag, Abschnitt 4"),
                new(Vorgabeart.Zeugnis, "A31Charge", Artikel: "60000001", Quelle: "Demo-Bestellvorschrift"),
                new(Vorgabeart.Verpackung, "Europalette", Zusatz: "höchstens 600 kg je Palette, Etikett mit Bestellnummer"),
                new(Vorgabeart.Ueberlieferung, "5"),
            ],
        },
        new("100002", "Demokunde 10002 GmbH & Co. KG", "Demokunde 10002",
            [new(Partnerrolle.Kunde, Rollenstatus.Aktiv, "N30", "EXW", "Abholung", Mindestauftragswert: 150m)],
            [new(Adressart.Haupt, null, "Beispielallee 7", "00003", "Demoheim"), new(Adressart.Liefer, "Lager Nord", "Hafenstraße 9", "00004", "Musterhafen")],
            [new("Kim Muster", "Einkauf,Disposition", "+49 000 10002-0", "kim.muster@kunde2.example.com", "Angebot,Auftragsbestaetigung,Rechnung")])
        {
            UstIdNr = "DE000000206",
            Debitorennummer = "D10002",
            Sperren = [new(Sperrart.Auftragssperre, Sperrgrundart.Zahlungsverzug, "Zwei Rechnungen über 60 Tage offen")],
            Vorgaben = [new(Vorgabeart.Rezyklat, Vorgaben.RezyklatGesperrt, Lieferadresse: 2, Quelle: "Demo-Liefervorschrift Lager Nord")],
        },
        new("100003", "Beispiel Fördertechnik e. K.", "Beispiel Fördertechnik", [new(Partnerrolle.Kunde, Rollenstatus.Interessent, "N30", "EXW")],
            [new(Adressart.Haupt, null, "", "00005", "Beispielhausen")], [new("Robin Beispiel", "Geschaeftsfuehrung", "+49 000 10003-1", null)]),
        new("100004", "Muster Stahlhandel GmbH", "Muster Stahlhandel",
            [new(Partnerrolle.Kunde, Rollenstatus.Interessent, "N30", "EXW"), new(Partnerrolle.Lieferant, Rollenstatus.Aktiv, "S14", "FH", UnsereNummer: "K-4711", Mindestbestellwert: 250m, LieferzeitTage: 5)],
            [new(Adressart.Haupt, null, "Walzwerkstraße 12", "00006", "Musterstadt")], [new("Alex Demo", "Einkauf", "+49 000 10004-0", "verkauf@stahl.example.org")])
        {
            UstIdNr = "DE000000409",
            Kreditorennummer = "K70004",
            Bemerkung = "Liefert Stangen und Bleche; hat selbst nach Drehteilen gefragt.",
        },
        new("100005", "Demo Verzinkerei Süd GmbH", "Demo Verzinkerei", [new(Partnerrolle.Fremdbearbeiter, Rollenstatus.Aktiv, "N30", Mindestbestellwert: 80m, LieferzeitTage: 6, Verfahren: "Verzinken,Strahlen")],
            [new(Adressart.Haupt, null, "Zinkweg 3", "00007", "Demoheim", Anlieferzeiten: "Mo–Fr 6–14 Uhr")], [new("Sascha Muster", "Disposition", "+49 000 10005-20", "auftrag@verzinkerei.example.org", "Auftragsbestaetigung")])
        { Kreditorennummer = "K70005" },
        new("100006", "Beispiel Spedition Mitte KG", "Beispiel Spedition", [new(Partnerrolle.Spediteur, Rollenstatus.Aktiv, "N30", LieferzeitTage: 2)],
            [new(Adressart.Haupt, null, "Frachtring 40", "00008", "Musterhafen")], [new("Toni Beispiel", "Disposition", "+49 000 10006-5", "dispo@spedition.example.org")]),
        // EU-Ausland ohne USt-IdNr.: Der Steuerfall bleibt offen, bis sie da ist.
        new("100007", "Demo Maskinfabrik ApS", "Demo Maskinfabrik", [new(Partnerrolle.Kunde, Rollenstatus.Interessent, "N30", "EXW")],
            [new(Adressart.Haupt, null, "Eksempelvej 5", "0000", "Eksempelby", "DK")], [new("Kaya Eksempel", "Einkauf", "+45 00 00 00 07", "indkoeb@maskin.example.net", "Angebot")])
        { Land = "DK" },
        new("100008", "Demokunde 10001 Apparatebau GmbH", "Demokunde 10001 alt", [new(Partnerrolle.Kunde, Rollenstatus.Aktiv, "N30", "EXW")],
            [new(Adressart.Haupt, null, "Musterstraße 1", "00001", "Musterstadt")], [new("Uli Demo", "Einkauf", null, null, Inaktiv: true)])
        { Sperren = [new(Sperrart.Stammsatzsperre, Sperrgrundart.Doppelt, "Früherer Name von 100001")], ErsetztDurch = "100001" },
    ];
}
