using System.Globalization;
using TwErp.Auftrag.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Mengen;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Setzt aus dem gespeicherten Auftrag die Auftragsbestätigung zusammen; nichts wird neu gerechnet. Woher ein Preis stammt, der gefundene Preis und Gründe stehen nie darin.
/// </summary>
internal static class Auftragsbeleg
{
    private const string Einsprachig = "Beleg in einer Sprache";

    /// <param name="termine">Zugesagter Versandtag je Position; im Entwurf der Vorschlag.</param>
    /// <param name="abweichungen">Gegenüber der Bestellung; der Beleg nennt, wo unser Wert gilt.</param>
    /// <param name="deutsch">Bedingungen, die es nur deutsch gibt.</param>
    /// <param name="englisch">Übersetzung bekannter Werte in den Abweichungen.</param>
    public static Beleg Erzeugen(AuftragEintrag a, DateOnly datum, Belegzustand zustand, IReadOnlyDictionary<Guid, Positionsstand> angaben, IReadOnlyDictionary<Guid, DateOnly> termine, IReadOnlyList<Abweichungszeile> abweichungen, IReadOnlyList<string> deutsch, Func<string, string?>? englisch = null) =>
        new(Belegart.Auftragsbestaetigung, a.Nummer, datum)
        {
            Version = 1,
            Zustand = zustand,
            Sprache = a.Englisch ? Belegsprache.En : Belegsprache.De,
            Waehrung = a.Waehrung,
            Anschrift = a.Rechnungsanschrift.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            Partner = a.Partner,
            Kontakt = a.Betreuer is { } betreuer ? new(betreuer, a.BetreuerTelefon, a.BetreuerEMail) : null,
            Bezug = [.. Bezug(a)],
            Kopftext = a.Kopftext,
            Abweichungen = Abweichungsliste.FuerBeleg(a, abweichungen, englisch),
            Positionen = [.. a.Geordnet.Where(p => p.Status != Positionsstatus.Storniert).Select(p => Position(a, p, angaben[p.Id], termine.TryGetValue(p.Id, out var tag) ? tag : null))],
            Summe = [.. Summe(a)],
            Konditionen = new() { Zahlung = a.Zahlungsbedingung, Lieferung = a.Lieferbedingung, Nettopreise = a.Endbetrag is null },
            Fusstext = a.Fusstext,
            Fehlend = [.. deutsch.Select(b => new FehlendeAngabe($"englischer Text der {b}", Einsprachig, null))],
        };

    private static IEnumerable<Belegangabe> Bezug(AuftragEintrag a)
    {
        string T(string deutsch, string englisch) => a.Englisch ? englisch : deutsch;
        var vom = T("vom ", "of ") + Auftragsregeln.Tag(a.Bestelldatum, a.Englisch);
        yield return new(T("Ihre Bestellung", "Your order"), a.Bestellnummer is { } nummer ? $"{nummer} {vom}" : a.Bestellart == Bestellart.Telefonisch ? $"{T("telefonisch", "by phone")} {vom}" : vom);
        if (a is { Bestellart: Bestellart.Telefonisch, Besteller: { } besteller })
        {
            yield return new(T("Bestellt von", "Ordered by"), besteller);
        }
        if (a.Angebot is { } angebot)
        {
            yield return new(T("Unser Angebot", "Our quotation"), $"{angebot}{(a.Angebotsversion is > 1 and var v ? $"/{v}" : "")}");
        }
        yield return new(T("Kundennummer", "Customer no."), a.Partner);
        if (a.Ansprechpartner is { } person)
        {
            yield return new(T("Zu Händen", "Attention"), person);
        }
        if (a.Lieferanschrift is { } lieferung)
        {
            yield return new(T("Lieferanschrift", "Delivery address"), string.Join(", ", lieferung.Split('\n').Select(z => z.Any(char.IsAsciiDigit) ? z.Replace(' ', '\u00a0') : z)));
        }
    }

    /// <summary>„ab Werk“ steht nur dabei, wenn auch die Lieferbedingung es sagt; neben „frei Haus“ klänge es nach Abholung.</summary>
    private static bool AbWerk(string? lieferbedingung) => lieferbedingung is { } l && (l.Contains("ab Werk", StringComparison.OrdinalIgnoreCase) || l.Contains("ex works", StringComparison.OrdinalIgnoreCase) || l.Contains("EXW", StringComparison.OrdinalIgnoreCase));

    private static Belegposition Position(AuftragEintrag a, PositionEintrag p, Positionsstand stand, DateOnly? termin)
    {
        string T(string deutsch, string englisch) => a.Englisch ? englisch : deutsch;
        var nummer = p.Nummer.ToString(CultureInfo.InvariantCulture);
        List<string> zeilen = [];
        if (p.Bestellposition is { } ihre)
        {
            zeilen.Add($"{T("Ihre Bestellposition", "Your order item")} {ihre}");
        }
        zeilen.AddRange(stand.Angaben.Zeilen);
        if (p.Text is { } text)
        {
            zeilen.AddRange(text.Split('\n').Where(z => z.Trim().Length > 0));
        }
        if (p.Beistellung)
        {
            zeilen.Add(T("Material wird von Ihnen beigestellt", "Material supplied by you"));
        }
        var liefert = Auftragsregeln.Liefert(p.Art);
        if (liefert && termin is { } tag)
        {
            zeilen.Add($"{T("Versand am", "Dispatch date")} {Auftragsregeln.Tag(tag, a.Englisch)}{(AbWerk(a.Lieferbedingung) ? T(" ab Werk", " ex works") : "")}");
        }
        if (p.Art != Auftragspositionsart.Text && p.Preis is null)
        {
            zeilen.Add($"{Auftragsregeln.Zahl(p.Menge)} {Einheiten.Anzeige(p.Einheit)}: {T("Preis offen", "price open")}");
        }
        List<FehlendeAngabe> fehlend = [.. stand.Fehlend.Select(f => new FehlendeAngabe($"{f.Klartext} in Position {nummer}", "Belegangaben", f.Sprungziel))];
        if (a.Englisch && p.BezeichnungEn is null)
        {
            fehlend.Add(new($"englische Bezeichnung in Position {nummer}", Einsprachig, null));
        }
        return new(nummer, stand.Angaben.Titel ?? Auftragsangaben.Titel(a, p), zeilen, p is { Preis: { } preis, Wert: { } wert } && p.Art != Auftragspositionsart.Text ? [new(new(p.Menge, p.Einheit), new(preis, p.Preiseinheit, p.Einheit), wert)] : [])
        {
            // Mit zugesagtem Termin sagt eine Lieferzeit in Tagen nichts mehr; ohne beigestelltes Material gibt es nur sie.
            Lieferzeit = liefert && termin is null && p.LieferzeitAt is { } tage ? new(tage, p.Beistellung ? Lieferbeginn.Materialeingang : Lieferbeginn.Auftragsbestaetigung) : null,
            Einmalig = p.Art != Auftragspositionsart.Einmalkosten ? null
                : new(a.Positionen.FirstOrDefault(x => x.Id == p.BezugId)?.Nummer.ToString(CultureInfo.InvariantCulture), p.EigentumKunde switch { true => Eigentum.Kunde, false => Eigentum.Lieferant, _ => null }),
            Fehlend = fehlend,
        };
    }

    private static IEnumerable<Summenzeile> Summe(AuftragEintrag a)
    {
        if (a is not { Netto: { } netto, Warenwert: { } warenwert })
        {
            yield break;
        }
        var zuschlaege = a.Zuschlagsliste;
        if (zuschlaege.Count > 0)
        {
            yield return new(a.Englisch ? "Total of items" : "Summe der Positionen", warenwert, Summenart.Positionen);
            foreach (var z in zuschlaege)
            {
                yield return new(a.Englisch ? z.TextEn : z.Text, z.Betrag);
            }
        }
        yield return new(a.Englisch ? "Net total" : "Summe netto", netto, zuschlaege.Count > 0 ? Summenart.Ergebnis : Summenart.Positionen);
        if (a is { Steuer: { } steuer, Steuersatz: { } satz, Endbetrag: { } endbetrag })
        {
            yield return new($"{(a.Englisch ? "VAT" : "Umsatzsteuer")} {(a.Englisch ? satz.ToString("0.##", CultureInfo.InvariantCulture) : Auftragsregeln.Zahl(satz))}\u00a0%", steuer);
            yield return new(a.Englisch ? "Total amount" : "Endbetrag", endbetrag, Summenart.Ergebnis);
        }
    }
}

/// <param name="Text">Was fehlt, fertig zum Anzeigen.</param>
/// <param name="Sprungziel">Adresse in der Oberfläche (<c>#/…</c>).</param>
internal sealed record Belegmangel(string Text, string? Sprungziel);

/// <summary>Was der Auftrag vom Belegdienst übernimmt.</summary>
internal sealed record Belegausgabe(byte[]? Pdf, string? Pruefsumme, string Dateiname, bool Demobeleg, IReadOnlyList<Belegmangel> Fehlend)
{
    public static Belegausgabe Aus(Druckergebnis e) => new(e.Pdf, e.Pruefsumme, e.Dateiname ?? "", e.Demobeleg,
        [.. e.Fehler.Select(f => new Belegmangel(f, e.Fehlend.FirstOrDefault(x => f.Contains($"{x.Bezeichnung} ({x.Grundlage})", StringComparison.Ordinal))?.Sprungziel))]);
}
