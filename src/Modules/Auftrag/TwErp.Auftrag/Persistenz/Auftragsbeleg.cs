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

    // Beispieltexte ab Version 2. Sie sagen, was der Beleg ist, und nichts über Rechte oder Kosten.
    private const string GeaendertDe = "Sie erhalten den geänderten Auftrag. Es gilt der folgende Stand.";
    private const string GeaendertEn = "Please find below the amended order as it now stands.";
    private const string StorniertDe = "Der Auftrag ist storniert. Die folgenden Positionen liefern wir nicht.";
    private const string StorniertEn = "The order is cancelled. We will not deliver the following items.";

    /// <summary>Auftragsbestätigung ab Version 2: der geänderte Auftrag mit dem Vergleich zur vorigen Version. Abweichungen von der Bestellung nannte schon die erste.</summary>
    /// <param name="vergleich">Ohne Preisrecht nie aufrufen; er nennt Preise.</param>
    public static Beleg Geaendert(AuftragEintrag a, DateOnly datum, Belegzustand zustand, IReadOnlyDictionary<Guid, Positionsstand> angaben, IReadOnlyDictionary<Guid, DateOnly> termine, BestaetigungEintrag vorige, IReadOnlyList<Aenderungszeile> vergleich, IReadOnlyList<string> deutsch)
    {
        ArgumentNullException.ThrowIfNull(vorige);
        var weg = vergleich.Where(z => z.Merkmal == Aenderungsmerkmal.Storno).Select(z => z.Position!.Value).ToHashSet();
        var ganz = a.Status == Auftragsstatus.Storniert;
        return Erzeugen(a, datum, zustand, angaben, termine, [], deutsch) with
        {
            Version = vorige.Nummer + 1,
            Ersetzt = new(vorige.Nummer, vorige.Datum),
            Aenderungen = [.. vergleich.Select(z => new Belegaenderung(z.Position?.ToString(CultureInfo.InvariantCulture), Name(z, a.Englisch), Wert(z.Alt, a.Englisch, z.Merkmal, false), Wert(z.Neu, a.Englisch, z.Merkmal, true)))],
            Kopftext = ganz ? a.Englisch ? StorniertEn : StorniertDe : a.Englisch ? GeaendertEn : GeaendertDe,
            Positionen = [.. a.Geordnet.Where(p => p.Status != Positionsstatus.Storniert || weg.Contains(p.Nummer)).Select(p => p.Status == Positionsstatus.Storniert ? Storniert(a, p) : Position(a, p, angaben[p.Id], termine))],
            Summe = ganz ? [] : [.. Summe(a)],
        };
    }

    private static Belegposition Storniert(AuftragEintrag a, PositionEintrag p) => new(p.Nummer.ToString(CultureInfo.InvariantCulture), Auftragsangaben.Titel(a, p),
        [p.Art == Auftragspositionsart.Text ? a.Englisch ? "Cancelled" : "Storniert" : $"{(a.Englisch ? "Cancelled" : "Storniert")}: {Mengentext(a, p.Menge, p.Einheit)}"], []);

    private static string Mengentext(AuftragEintrag a, decimal menge, string einheit) => $"{(a.Englisch ? menge.ToString("#,##0.######", CultureInfo.InvariantCulture) : Auftragsregeln.Zahl(menge))}\u00a0{Einheit(einheit, a.Englisch)}";

    private static string Einheit(string kennung, bool englisch) => englisch && kennung == "STK" ? "pcs" : Einheiten.Anzeige(kennung);

    private static string Name(Aenderungszeile z, bool englisch)
    {
        var (de, en) = z.Merkmal switch
        {
            Aenderungsmerkmal.NeuePosition => ("Neue Position", "New item"),
            Aenderungsmerkmal.Storno => ("Storniert", "Cancelled"),
            Aenderungsmerkmal.Artikel => ("Artikel", "Article"),
            Aenderungsmerkmal.Index => ("Zeichnungsindex", "Drawing revision"),
            Aenderungsmerkmal.Menge => ("Menge", "Quantity"),
            Aenderungsmerkmal.Termin => ("Versand am", "Dispatch date"),
            Aenderungsmerkmal.Preis => ("Preis", "Price"),
            Aenderungsmerkmal.Laufzeit => ("Laufzeit bis", "Valid until"),
            Aenderungsmerkmal.Zuschlag => (z.Bezeichnung ?? "Zuschlag", z.Bezeichnung ?? "Surcharge"),
            _ => ("Summe netto", "Net total"),
        };
        return englisch ? en : de;
    }

    private static Abweichungswert Wert(Aenderungswert? w, bool englisch, Aenderungsmerkmal merkmal, bool neu) => w switch
    {
        null => new(merkmal == Aenderungsmerkmal.Storno && neu ? englisch ? "cancelled" : "storniert" : null),
        { Betrag: { } betrag, Einheit: { } einheit } => new(Preis: new(betrag, w.Je, einheit)),
        { Betrag: { } betrag } => new(Betrag: betrag),
        { Menge: { } menge, Einheit: { } einheit } => new(Menge: new(menge, einheit)),
        { Teile: { } teile } => new(string.Join("; ", teile.Select(t => $"{(englisch ? t.Menge.ToString("#,##0.######", CultureInfo.InvariantCulture) : Auftragsregeln.Zahl(t.Menge))}\u00a0{Einheit(w.Einheit ?? "", englisch)}: {(t.Tag is { } tag ? Auftragsregeln.Tag(tag, englisch) : "–")}"))),
        { Tag: { } tag } => new(Tag: tag),
        _ => new(w.Text),
    };

    /// <param name="termine">Zugesagter Versandtag je Einteilung; im Entwurf der Vorschlag.</param>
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
            Positionen = [.. a.Geordnet.Where(p => p.Status != Positionsstatus.Storniert).Select(p => Position(a, p, angaben[p.Id], termine))],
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
        if (a is { Art: Auftragsart.Rahmen, LaufzeitVon: { } von, LaufzeitBis: { } bis })
        {
            yield return new(T("Rahmenauftrag", "Blanket order"), $"{T("gültig vom", "valid from")} {Auftragsregeln.Tag(von, a.Englisch)} {T("bis", "to")} {Auftragsregeln.Tag(bis, a.Englisch)}");
        }
        if (a.Abrufnummer is { } abruf)
        {
            yield return new(T("Ihr Abruf", "Your call-off"), abruf);
        }
        if (a.Rahmen is { } rahmen)
        {
            yield return new(T("Unser Rahmenauftrag", "Our blanket order"), rahmen);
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

    private static Belegposition Position(AuftragEintrag a, PositionEintrag p, Positionsstand stand, IReadOnlyDictionary<Guid, DateOnly> termine)
    {
        var teile = a.Zu(p);
        DateOnly? termin = teile.Count > 0 && termine.TryGetValue(teile[0].Id, out var erster) ? erster : null;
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
        if (a.Art == Auftragsart.Rahmen && Auftragsregeln.Liefert(p.Art) && p.LieferzeitAt is { } jeAbruf)
        {
            zeilen.Add(T($"Lieferzeit je Abruf {jeAbruf} Arbeitstage", $"Delivery time per call-off {jeAbruf} working days"));
        }
        if (p.Beistellung)
        {
            zeilen.Add(T("Material wird von Ihnen beigestellt", "Material supplied by you"));
        }
        var liefert = Auftragsregeln.Liefert(p.Art);
        if (p.Mindestabruf is { } mindestens)
        {
            zeilen.Add($"{T("Mindestabrufmenge", "Minimum call-off quantity")} {Mengentext(a, mindestens, p.Einheit)}");
        }
        if (liefert && teile.Count > 1)
        {
            zeilen.AddRange(teile.Where(t => termine.ContainsKey(t.Id)).Select(t => $"{Mengentext(a, t.Menge, p.Einheit)} {T("Versand am", "dispatch date")} {Auftragsregeln.Tag(termine[t.Id], a.Englisch)}{(AbWerk(a.Lieferbedingung) ? T(" ab Werk", " ex works") : "")}"));
        }
        else if (liefert && termin is { } tag)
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
            Lieferzeit = liefert && termin is null && p.LieferzeitAt is { } tage && a.Art != Auftragsart.Rahmen ? new(tage, p.Beistellung ? Lieferbeginn.Materialeingang : Lieferbeginn.Auftragsbestaetigung) : null,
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
