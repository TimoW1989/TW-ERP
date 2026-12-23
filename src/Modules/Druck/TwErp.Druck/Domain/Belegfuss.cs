using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Freie Texte des Briefkopfs (OVT1), neben den Feldern der Firmendaten.</summary>
internal sealed record Vorlage(string? Absenderzeile = null, string? Kopfzeilen = null, string? Zusatz = null, string? ZusatzEn = null);

/// <summary>Macht aus Firmendaten und Bankverbindungen den Briefkopf eines Belegs, in seiner Sprache.</summary>
internal static class Belegfuss
{
    /// <summary>Mehr Banken passen nicht auf die Seite.</summary>
    public const int MaxBanken = 3;

    public static Briefkopf Briefkopf(Firmendaten f, IReadOnlyList<Bank> banken, Vorlage vorlage, Logo? logo, Beleg beleg)
    {
        var de = beleg.Sprache == Belegsprache.De;
        var regel = Rechtsformregel.Zu(f.Rechtsform);
        List<string> spalten =
        [
            Zeilen(f.Firma, f.Strasse, Ortszeile(f, de), Mit(de ? "Telefon" : "Phone", f.Telefon, " "), f.EMail, f.Internet),
            Zeilen(
                [
                    Mit(de ? "Sitz" : "Registered office", f.Sitz),
                    Register(f.Registergericht, f.Registernummer, de),
                    .. Personen(f.Vertretung.Where(v => !v.Komplementaerin && !regel.MitKomplementaerin), beleg.Sprache),
                    Mit(de ? "Vorsitz des Aufsichtsrats" : "Chair of the supervisory board", f.Aufsichtsrat),
                    // Eine der beiden genügt; die Steuernummer steht nur da, wenn es keine USt-IdNr. gibt.
                    f.UstIdNr is not null ? Mit(de ? "USt-IdNr." : "VAT ID", f.UstIdNr) : Mit(de ? "Steuernummer" : "Tax number", f.Steuernummer),
                    Mit(de ? "W-IdNr." : "Business ID", f.WirtschaftsIdNr),
                ]),
            // Zwei Spalten für Banken: Neben Firma und Register passen nur zwei ungeteilte IBAN, die dritte steht unter der zweiten.
            .. Banken(banken, beleg).Select(b => Zeilen(
                b.Name, "IBAN " + Kennnummern.IbanLesbar(b.Iban), Mit("BIC", b.Bic, "\u00A0"),
                b.Inhaber is { } inhaber && inhaber != f.Firma ? Mit(de ? "Inhaber" : "Account holder", inhaber) : null,
                b.Waehrung == "EUR" ? null : Mit(de ? "Währung" : "Currency", b.Waehrung)))
                .Select((text, i) => (text, Spalte: Math.Min(i, 1))).GroupBy(x => x.Spalte).Select(g => string.Join("\n\n", g.Select(x => x.text))),
        ];
        var zusatz = de ? vorlage.Zusatz : vorlage.ZusatzEn ?? vorlage.Zusatz;
        return new(
            f.Firma ?? $"[Firma fehlt, {Pruefliste.Tcode}]",
            vorlage.Absenderzeile ?? Verbunden(" · ", f.Firma, f.Strasse, Verbunden(" ", f.Plz, f.Ort)),
            vorlage.Kopfzeilen,
            [.. spalten.Where(s => s.Length > 0)],
            logo)
        {
            Adressen = [.. new[] { f.EMail, f.Internet }.OfType<string>()],
            Fusszeilen = [.. new[] { regel.MitKomplementaerin ? Komplementaerin(f, beleg.Sprache) : null, de ? f.Agb : f.AgbEn ?? f.Agb, zusatz }.OfType<string>()],
        };
    }

    /// <summary>
    /// Zuerst die Bank für diesen Beleg: passende Währung, dann die Vorbelegung der Belegart, dann der Standard, dann die jüngste. Danach die
    /// übrigen gültigen, die immer genannt werden. So greift eine neue Bankverbindung an ihrem ersten gültigen Tag von selbst.
    /// </summary>
    public static IReadOnlyList<Bank> Banken(IReadOnlyList<Bank> alle, Beleg beleg)
    {
        List<Bank> gueltig =
        [
            .. alle.Where(b => b.Gilt(beleg.Datum))
                .OrderByDescending(b => b.Waehrung == beleg.Waehrung).ThenByDescending(b => b.Belegarten.Contains(beleg.Art)).ThenByDescending(b => b.Standard)
                .ThenByDescending(b => b.GueltigAb ?? DateOnly.MinValue).ThenBy(b => b.Iban, StringComparer.Ordinal).ThenBy(b => b.Waehrung, StringComparer.Ordinal),
        ];
        return [.. gueltig.Where((b, i) => i == 0 || b.ImmerNennen).Take(MaxBanken)];
    }

    private static string Komplementaerin(Firmendaten f, Belegsprache sprache)
    {
        var de = sprache == Belegsprache.De;
        var k = f.Komplementaerin;
        return Mit(de ? "Persönlich haftende Gesellschafterin" : "General partner",
            Verbunden(" · ",
            [
                k.Firma, Mit(de ? "Sitz" : "Registered office", k.Sitz), Register(k.Registergericht, k.Registernummer, de),
                .. Personen(f.Vertretung.Where(v => v.Komplementaerin), sprache),
                Mit(de ? "Vorsitz des Aufsichtsrats" : "Chair of the supervisory board", k.Aufsichtsrat),
            ])) ?? "";
    }

    private static IEnumerable<string?> Personen(IEnumerable<Vertreter> personen, Belegsprache sprache) =>
        personen.GroupBy(p => p.Funktion).Select(g => Mit(g.Key.Text(sprache), string.Join(", ", g.Select(p => p.Name))));

    private static string? Register(string? gericht, string? nummer, bool de) => Mit(de ? "Registergericht" : "Register court", Verbunden(", ", gericht, nummer));

    private static string? Ortszeile(Firmendaten f, bool de) => Verbunden(" ", f.Plz, f.Ort) is { } ort ? de ? ort : ort + ", Germany" : null;

    private static string? Mit(string bezeichnung, string? wert, string trenner = ": ") => wert is null ? null : bezeichnung + trenner + wert;

    private static string? Verbunden(string trenner, params string?[] teile) => string.Join(trenner, teile.Where(t => !string.IsNullOrEmpty(t))) is { Length: > 0 } text ? text : null;

    private static string Zeilen(params string?[] zeilen) => string.Join('\n', zeilen.Where(z => !string.IsNullOrEmpty(z)));
}
