using System.Globalization;
using TwErp.Auftrag.Domain;
using TwErp.Druck.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Eine Abweichung zwischen Bestellung und Auftrag, wie Seite und Beleg sie zeigen.</summary>
/// <param name="Id">null = berechnet; nur Termine.</param>
/// <param name="Position">null = am ganzen Auftrag.</param>
internal sealed record Abweichungszeile(Guid? Id, int? Position, Abweichungsmerkmal Merkmal, string? LautBestellung, string? UnserWert, decimal? LautZahl, int LautJe, decimal? UnserZahl, int UnserJe, string? Einheit, DateOnly? LautTag, DateOnly? UnserTag,
    decimal? Betragsdifferenz, decimal? ProzentDifferenz, Abweichungsentscheidung Entscheidung, string? Abweichungsgrund, string? Von, DateTimeOffset? Am);

/// <summary>Alle Abweichungen eines Auftrags: die erfassten und dazu die Termine, die das System aus Wunsch und Zusage selbst ermittelt.</summary>
internal static class Abweichungsliste
{
    /// <param name="termine">Versandtag je Position, wie er im Beleg steht.</param>
    public static IReadOnlyList<Abweichungszeile> Von(AuftragEintrag a, IReadOnlyDictionary<Guid, DateOnly> termine)
    {
        List<Abweichungszeile> l = [];
        foreach (var x in a.Abweichungen)
        {
            var p = a.Positionen.FirstOrDefault(p => p.Id == x.PositionId);
            var preis = x is { Merkmal: Abweichungsmerkmal.Preis, LautZahl: not null, UnserZahl: not null };
            l.Add(new(x.Id, x.Positionsnummer, x.Merkmal, x.LautBestellung, x.UnserWert, x.LautZahl, x.LautJe, x.UnserZahl, x.UnserJe, Abgleichregel.AlsZahl(x.Merkmal) ? p?.Einheit : null, null, null,
                preis && p is not null ? Abgleichregel.Differenz(x.LautZahl!.Value, x.LautJe, x.UnserZahl!.Value, x.UnserJe, p.Menge) : null,
                preis ? Abgleichregel.Prozent(x.LautZahl!.Value, x.LautJe, x.UnserZahl!.Value, x.UnserJe) : null, x.Entscheidung, x.Grund, x.Von, x.Am));
        }
        foreach (var p in a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)))
        {
            if (a.Zu(p) is not [{ Wunschtermin: { } wunsch } t, ..])
            {
                continue;
            }
            var zugesagt = termine.TryGetValue(p.Id, out var tag) ? tag : (DateOnly?)null;
            if (zugesagt is { } z ? z != wunsch : Termindienst.NachMaterialeingang(p))
            {
                l.Add(new(null, p.Nummer, Abweichungsmerkmal.Termin, null, null, null, 1, null, 1, null, wunsch, zugesagt, null, null, Abweichungsentscheidung.UnserWertBleibt, null, t.ZugesagtVon, t.ZugesagtAm));
            }
        }
        return [.. l.OrderBy(x => x.Position ?? int.MaxValue).ThenBy(x => x.Merkmal)];
    }

    /// <summary>
    /// Was in der Auftragsbestätigung steht: nur, wo unser Wert gilt. Übernommenes steht ohnehin in der Position, Offenes hält die Bestätigung an, und Gründe bleiben intern.
    /// </summary>
    /// <param name="englisch">Übersetzt bekannte Werte für den englischen Beleg; Unbekanntes bleibt, wie es dasteht.</param>
    public static IReadOnlyList<Belegabweichung> FuerBeleg(AuftragEintrag a, IReadOnlyList<Abweichungszeile> zeilen, Func<string, string?>? englisch = null)
    {
        string T(string deutsch, string englisch) => a.Englisch ? englisch : deutsch;
        List<Belegabweichung> l = [];
        foreach (var x in zeilen.Where(x => x.Entscheidung == Abweichungsentscheidung.UnserWertBleibt))
        {
            var p = a.Positionen.FirstOrDefault(p => p.Nummer == x.Position);
            Abweichungswert Wert(decimal? zahl, int je, string? text, DateOnly? tag) => (x.Merkmal, zahl, p) switch
            {
                (Abweichungsmerkmal.Preis, { } betrag, { } ware) => new(Preis: new(betrag, je, ware.Einheit)),
                (Abweichungsmerkmal.Menge, { } menge, { } ware) => new(Menge: new(menge, ware.Einheit)),
                (Abweichungsmerkmal.Termin, _, _) when tag is null => new(p?.LieferzeitAt is { } tage ? T($"{tage} Arbeitstage ab Eingang des beigestellten Materials", $"{tage} working days from receipt of the material supplied by you") : null),
                (Abweichungsmerkmal.Termin, _, _) => new(Tag: tag),
                (Abweichungsmerkmal.Oberflaeche or Abweichungsmerkmal.Werkstoff, _, _) when text is not null => new(a.Englisch ? englisch?.Invoke(text) ?? text : AlsText(text)),
                _ => new(text),
            };
            l.Add(new(x.Position?.ToString(CultureInfo.InvariantCulture), Name(x.Merkmal, a.Englisch), Wert(x.LautZahl, x.LautJe, x.LautBestellung, x.LautTag), Wert(x.UnserZahl, x.UnserJe, x.UnserWert, x.UnserTag)));
        }
        return l;
    }

    /// <summary>Eigene Werte ohne Übersetzung; was der Kunde geschrieben hat, kann schon englisch sein und zählt nicht.</summary>
    public static IEnumerable<string> Unuebersetzt(IReadOnlyList<Abweichungszeile> zeilen, Func<string, string?> englisch) =>
        zeilen.Where(x => x is { Entscheidung: Abweichungsentscheidung.UnserWertBleibt, Merkmal: Abweichungsmerkmal.Oberflaeche or Abweichungsmerkmal.Werkstoff, UnserWert: not null } && englisch(x.UnserWert) is null)
            .Select(x => $"„{x.UnserWert}“ in Position {x.Position}");

    /// <summary>Am Zuschnitt steht die Kennung der Oberfläche („Gehobelt“); im Satz schreibt man sie klein.</summary>
    private static string AlsText(string wert) => wert is "Gehobelt" or "Pressblank" ? wert.ToLowerInvariant() : wert;

    private static string Name(Abweichungsmerkmal merkmal, bool englisch)
    {
        var (deutsch, en) = merkmal switch
        {
            Abweichungsmerkmal.Preis => ("Preis", "Price"),
            Abweichungsmerkmal.Menge => ("Menge", "Quantity"),
            Abweichungsmerkmal.Zeichnung => ("Zeichnung", "Drawing"),
            Abweichungsmerkmal.Index => ("Zeichnungsindex", "Drawing revision"),
            Abweichungsmerkmal.Werkstoff => ("Werkstoff", "Material"),
            Abweichungsmerkmal.Oberflaeche => ("Oberfläche", "Surface"),
            Abweichungsmerkmal.Termin => ("Termin", "Date"),
            Abweichungsmerkmal.Zahlungsbedingung => ("Zahlungsbedingung", "Terms of payment"),
            Abweichungsmerkmal.Lieferbedingung => ("Lieferbedingung", "Terms of delivery"),
            _ => ("Sonstiges", "Other"),
        };
        return englisch ? en : deutsch;
    }
}
