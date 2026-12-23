using System.Globalization;
using TwErp.Angebot.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Setzt aus einer gespeicherten Angebotsversion den Beleg zusammen. Es kommen nur gespeicherte Werte hinein, nichts wird neu gerechnet: Die Summe im PDF ist
/// die am Bildschirm. Woher ein Preis stammt, der Ausgangspreis und der Nachlass stehen nicht im Beleg.
/// </summary>
internal static class Angebotsbeleg
{
    public const string Nettohinweis = "Alle Preise sind Nettopreise zuzüglich gesetzlicher Umsatzsteuer, soweit sie anfällt.";

    public static Beleg Erzeugen(AngebotEintrag a, Belegzustand zustand, IPositionsangaben angaben) => new(Belegart.Angebot, a.Nummer, a.Angebotsdatum)
    {
        Version = a.Versionsnummer,
        Zustand = zustand,
        Sprache = Belegsprache.De,
        Waehrung = a.Waehrung,
        Anschrift = a.Anschrift.Split('\n', StringSplitOptions.RemoveEmptyEntries),
        Bezug = [.. Bezug(a)],
        Kopftext = a.Kopftext,
        Positionen = [.. a.Geordnet.Select(p => Position(a, p, angaben))],
        Summe = [.. Summe(a)],
        Fusstext = Fusstext(a),
    };

    private static IEnumerable<Belegangabe> Bezug(AngebotEintrag a)
    {
        yield return new("Gültig bis", Angebotstext.Tag(a.GueltigBis));
        if (a.Kundenreferenz is { } referenz)
        {
            yield return new("Ihre Anfrage", referenz);
        }
        if (a.Anfrage is { } anfrage)
        {
            yield return new("Unsere Referenz", anfrage.ToString(CultureInfo.InvariantCulture));
        }
        if (a.Partner is { } partner)
        {
            yield return new("Kundennummer", partner);
        }
        if (a.Ansprechpartner is { } person)
        {
            yield return new("Zu Händen", person);
        }
        if (a.Betreuer is { } betreuer)
        {
            yield return new("Bearbeitung", betreuer);
        }
    }

    private static Belegposition Position(AngebotEintrag a, PositionEintrag p, IPositionsangaben angaben)
    {
        List<string> zeilen = [.. angaben.Angaben(p).Zeilen];
        if (p.Text is { } text)
        {
            zeilen.AddRange(text.Split('\n').Where(z => z.Trim().Length > 0));
        }
        var mengen = a.Zeilen(p);
        // Nur im Entwurf möglich: Ausgeben lässt sich ein Angebot erst mit allen Preisen.
        zeilen.AddRange(mengen.Where(z => z.Preis is null).Select(z => $"{Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)}: Preis offen"));
        var lieferzeit = p.LieferzeitAt switch { null => null, 0 => "ab Lager", 1 => "1 Arbeitstag", { } t => $"{t} Arbeitstage" };
        return new(p.Nummer.ToString(CultureInfo.InvariantCulture), p.Bezeichnung, zeilen,
            [.. mengen.Where(z => z.Preis is not null).Select(z => new Mengenzeile(new(z.Menge, z.Einheit), new(z.Preis!.Value, z.Preiseinheit, z.Einheit), z.Wert!.Value, lieferzeit))]);
    }

    private static IEnumerable<Summenzeile> Summe(AngebotEintrag a)
    {
        if (a.Netto is not { } netto)
        {
            yield break;
        }
        yield return new("Summe netto", netto, Summenart.Positionen);
        if (a is { Steuer: { } steuer, Steuersatz: { } satz, Endbetrag: { } endbetrag })
        {
            yield return new($"Umsatzsteuer {Angebotstext.Zahl(satz)}\u00a0%", steuer);
            yield return new("Endbetrag", endbetrag, Summenart.Ergebnis);
        }
    }

    private static string Fusstext(AngebotEintrag a) => string.Join('\n', new[]
    {
        a.Endbetrag is null ? Nettohinweis : null,
        a.Zahlungsbedingung is { } z ? $"Zahlung: {z}" : null,
        a.Lieferbedingung is { } l ? $"Lieferung: {l}" : null,
        a.Fusstext is { } t ? "\n" + t : null,
    }.OfType<string>());
}
