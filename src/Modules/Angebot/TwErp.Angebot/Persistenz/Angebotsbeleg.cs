using System.Globalization;
using TwErp.Angebot.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Persistenz;

/// <summary>Frühere Version, die der Kunde schon hat.</summary>
internal sealed record Vorversion(int Nummer, DateOnly Datum);

/// <summary>
/// Setzt aus einer gespeicherten Angebotsversion den Beleg zusammen. Es kommen nur gespeicherte Werte hinein, nichts wird neu gerechnet: Die Summe im PDF ist
/// die am Bildschirm. Woher ein Preis stammt, der Ausgangspreis und der Nachlass stehen nicht im Beleg.
/// </summary>
internal static class Angebotsbeleg
{
    private const string Einsprachig = "Beleg in einer Sprache";

    /// <param name="angaben">Je Position (<see cref="Angebotsangaben"/>).</param>
    /// <param name="deutsch">Bedingungen, die es nur deutsch gibt (<see cref="Angebotsdienst.DeutscheBedingungenAsync"/>).</param>
    /// <param name="ersetzt">Zuletzt ausgegebene frühere Version.</param>
    public static Beleg Erzeugen(AngebotEintrag a, Belegzustand zustand, IReadOnlyDictionary<Guid, Positionsstand> angaben, IReadOnlyList<string>? deutsch = null, Vorversion? ersetzt = null) => new(Belegart.Angebot, a.Nummer, a.Angebotsdatum)
    {
        Version = a.Versionsnummer,
        Zustand = zustand,
        Sprache = a.Englisch ? Belegsprache.En : Belegsprache.De,
        Waehrung = a.Waehrung,
        Anschrift = a.Anschrift.Split('\n', StringSplitOptions.RemoveEmptyEntries),
        Partner = a.Partner,
        Kontakt = a.Betreuer is { } betreuer ? new(betreuer, a.BetreuerTelefon, a.BetreuerEMail) : null,
        Bezug = [.. Bezug(a, ersetzt)],
        Kopftext = a.Kopftext,
        Positionen = [.. a.Geordnet.Select(p => Position(a, p, angaben.GetValueOrDefault(p.Id) ?? Positionsstand.Leer))],
        Summe = [.. Summe(a)],
        Konditionen = new() { Zahlung = a.Zahlungsbedingung, Lieferung = a.Lieferbedingung, Nettopreise = a.Endbetrag is null, Zuschlaege = [.. a.Zuschlagsliste.Where(z => z.Ort == Zuschlagsort.Text).Select(z => a.Englisch ? z.TextEn : z.Text)] },
        Fusstext = a.Fusstext,
        Fehlend = [.. (deutsch ?? []).Select(b => new FehlendeAngabe($"englischer Text der {b}", Einsprachig, null))],
    };

    private static IEnumerable<Belegangabe> Bezug(AngebotEintrag a, Vorversion? ersetzt)
    {
        string T(string deutsch, string englisch) => a.Englisch ? englisch : deutsch;
        if (a.Kundenreferenz is not null || a.Anfragedatum is not null)
        {
            // „4711 vom 12.01.2026“: Der Einkäufer findet seine Anfrage über beides.
            var datum = a.Anfragedatum is { } d ? T("vom ", "of ") + Angebotstext.Tag(d, a.Englisch) : null;
            yield return new(T("Ihre Anfrage", "Your enquiry"), string.Join(' ', new[] { a.Kundenreferenz, datum }.OfType<string>()));
        }
        if (ersetzt is { } v)
        {
            yield return new(T("Ersetzt", "Replaces"), $"Version {v.Nummer} {T("vom", "of")} {Angebotstext.Tag(v.Datum, a.Englisch)}");
        }
        yield return new(T("Gültig bis", "Valid until"), Angebotstext.Tag(a.GueltigBis, a.Englisch));
        if (a.Partner is { } partner)
        {
            yield return new(T("Kundennummer", "Customer no."), partner);
        }
        if (a.Ansprechpartner is { } person)
        {
            yield return new(T("Zu Händen", "Attention"), person);
        }
        if (a.Anfrage is { } anfrage)
        {
            yield return new(T("Unsere Referenz", "Our reference"), anfrage.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static Belegposition Position(AngebotEintrag a, PositionEintrag p, Positionsstand stand)
    {
        var nummer = p.Nummer.ToString(CultureInfo.InvariantCulture);
        List<string> zeilen = [.. stand.Angaben.Zeilen];
        if (p.Text is { } text)
        {
            zeilen.AddRange(text.Split('\n').Where(z => z.Trim().Length > 0));
        }
        zeilen.AddRange(a.Zuschlagsliste.Where(z => z.Ort == Zuschlagsort.Position && z.Position == p.Nummer).Select(z => a.Englisch ? z.TextEn : z.Text));
        var mengen = a.Zeilen(p);
        var (zaehlt, zu) = a.Zaehlt(p);
        // Nur im Entwurf möglich: Ausgeben lässt sich ein Angebot erst mit allen Preisen.
        zeilen.AddRange(mengen.Where(z => z.Preis is null).Select(z => $"{Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)}: {(a.Englisch ? "price open" : "Preis offen")}"));
        List<FehlendeAngabe> fehlend = [.. stand.Fehlend.Select(f => new FehlendeAngabe($"{f.Klartext} in Position {nummer}", "Belegangaben", f.Sprungziel))];
        if (a.Englisch && p.BezeichnungEn is null)
        {
            fehlend.Add(new($"englische Bezeichnung in Position {nummer}", Einsprachig, null));
        }
        return new(nummer, stand.Angaben.Titel ?? Angebotsangaben.Titel(a, p), zeilen,
            [.. mengen.Where(z => z.Preis is not null).Select(z => new Mengenzeile(new(z.Menge, z.Einheit), new(z.Preis!.Value, z.Preiseinheit, z.Einheit), z.Wert!.Value))])
        {
            Lieferzeit = p.LieferzeitAt is { } tage ? new(tage, p.Beistellung ? Lieferbeginn.Materialeingang : Lieferbeginn.Auftragsbestaetigung) : null,
            Einmalig = p.Art != Angebotspositionsart.Einmalkosten ? null
                : new(a.Positionen.FirstOrDefault(x => x.Id == p.BezugId)?.Nummer.ToString(CultureInfo.InvariantCulture),
                    p.Eigentum switch { Werkzeugeigentum.Kunde => Eigentum.Kunde, Werkzeugeigentum.Lieferant => Eigentum.Lieferant, _ => null }),
            Fehlend = fehlend,
            Art = zaehlt switch
            {
                Zaehlweise.Normal => Positionsart.Normal,
                Zaehlweise.Alternative when p.Art != Angebotspositionsart.Einmalkosten => Positionsart.Alternative,
                _ => Positionsart.Optional,
            },
            AlternativeZu = p.Art == Angebotspositionsart.Einmalkosten ? null : zu?.Nummer.ToString(CultureInfo.InvariantCulture),
        };
    }

    private static IEnumerable<Summenzeile> Summe(AngebotEintrag a)
    {
        if (a.Netto is not { } netto)
        {
            yield break;
        }
        var zuschlaege = a.Zuschlagsliste.Where(z => z is { Ort: Zuschlagsort.Summe, Betrag: not null }).ToList();
        if (zuschlaege.Count > 0)
        {
            yield return new(a.Englisch ? "Total of items" : "Summe der Positionen", netto - zuschlaege.Sum(z => z.Betrag!.Value), Summenart.Positionen);
            foreach (var z in zuschlaege)
            {
                yield return new(a.Englisch ? z.TextEn : z.Text, z.Betrag!.Value);
            }
        }
        yield return new(a.Englisch ? "Net total" : "Summe netto", netto, zuschlaege.Count > 0 ? Summenart.Ergebnis : Summenart.Positionen);
        if (a is { Steuer: { } steuer, Steuersatz: { } satz, Endbetrag: { } endbetrag })
        {
            yield return new($"{(a.Englisch ? "VAT" : "Umsatzsteuer")} {(a.Englisch ? satz.ToString("0.##", CultureInfo.InvariantCulture) : Angebotstext.Zahl(satz))}\u00a0%", steuer);
            yield return new(a.Englisch ? "Total amount" : "Endbetrag", endbetrag, Summenart.Ergebnis);
        }
    }
}
