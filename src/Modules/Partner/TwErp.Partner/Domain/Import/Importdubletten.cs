namespace TwErp.Partner.Domain.Import;

/// <summary>Was mit einer Zeile geschieht.</summary>
internal enum Importbefund
{
    /// <summary>Wird angelegt.</summary>
    Neu,

    /// <summary>Gibt es schon, im Bestand oder weiter oben in der Datei: wird ausgelassen.</summary>
    Vorhanden,

    /// <summary>Könnte es schon geben: Ein Mensch entscheidet, ohne Entscheidung wird nichts angelegt.</summary>
    Pruefen,

    Fehler,
}

/// <summary>Vorhandener Partner oder frühere Zeile der Datei, soweit es dem Vergleich dient.</summary>
/// <param name="Bezeichnung">„100001 Demokunde“ bzw. „Zeile 12“.</param>
internal sealed record Vergleichssatz(string Bezeichnung, string? Nummer, string Namensschluessel, string? Plz, string? Ort, string? UstIdNr, string? Debitorennummer, string? Kreditorennummer, string? Telefon);

internal sealed record Dublettenurteil(Importbefund Befund, string? Grund, string? Partner);

/// <summary>
/// Vergleicht Zeilen mit dem Bestand und untereinander. Dieselbe Datei ein zweites Mal ergibt nur <see cref="Importbefund.Vorhanden"/>: Eine Zeile
/// gilt als vorhanden bei gleicher Buchungsnummer oder gleichem Namen am gleichen Ort. Alles Ähnliche entscheidet ein Mensch.
/// </summary>
internal sealed class Importdubletten
{
    private readonly Dictionary<string, Vergleichssatz> _debitor = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Vergleichssatz> _kreditor = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Vergleichssatz> _ust = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Vergleichssatz> _telefon = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Vergleichssatz>> _name = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Vergleichssatz>> _plz = new(StringComparer.Ordinal);

    public Importdubletten(IEnumerable<Vergleichssatz> bestand)
    {
        ArgumentNullException.ThrowIfNull(bestand);
        foreach (var b in bestand)
        {
            Aufnehmen(b);
        }
    }

    public void Aufnehmen(Vergleichssatz b)
    {
        ArgumentNullException.ThrowIfNull(b);
        if (b.Debitorennummer is not null)
        {
            _debitor.TryAdd(b.Debitorennummer, b);
        }
        if (b.Kreditorennummer is not null)
        {
            _kreditor.TryAdd(b.Kreditorennummer, b);
        }
        if (b.UstIdNr is not null)
        {
            _ust.TryAdd(b.UstIdNr, b);
        }
        if (b.Telefon is not null)
        {
            _telefon.TryAdd(b.Telefon, b);
        }
        Anhaengen(_name, b.Namensschluessel, b);
        if (b.Plz is not null)
        {
            Anhaengen(_plz, b.Plz, b);
        }
    }

    private static void Anhaengen(Dictionary<string, List<Vergleichssatz>> index, string schluessel, Vergleichssatz b)
    {
        if (!index.TryGetValue(schluessel, out var liste))
        {
            index[schluessel] = liste = [];
        }
        liste.Add(b);
    }

    public Dublettenurteil Vergleiche(Importsatz s)
    {
        ArgumentNullException.ThrowIfNull(s);
        // Buchungsnummern sind eindeutig: gleiche Nummer ist dieselbe Firma. In der Datei mit anderem Namen ist es ein Fehler.
        foreach (var (nummer, index, was) in new[] { (s.Debitorennummer, _debitor, "Debitorennummer"), (s.Kreditorennummer, _kreditor, "Kreditorennummer") })
        {
            if (nummer is not null && index.TryGetValue(nummer, out var gleich))
            {
                return gleich.Nummer is null && gleich.Namensschluessel != s.Namensschluessel
                    ? new(Importbefund.Fehler, $"{was} {nummer} steht schon in {gleich.Bezeichnung} mit anderem Namen", null)
                    : new(Importbefund.Vorhanden, $"{was} {nummer} wie {gleich.Bezeichnung}", gleich.Nummer);
            }
        }
        var namensgleich = s.Namensschluessel.Length > 0 && _name.TryGetValue(s.Namensschluessel, out var liste) ? liste : [];
        if (namensgleich.Find(b => b.Plz == s.Plz && b.Ort == s.Ortschluessel) is { } derselbe)
        {
            return new(Importbefund.Vorhanden, $"gleicher Name und Ort wie {derselbe.Bezeichnung}", derselbe.Nummer);
        }
        if (s.UstIdNr is not null && _ust.TryGetValue(s.UstIdNr, out var ust))
        {
            return new(Importbefund.Pruefen, $"gleiche USt-IdNr. wie {ust.Bezeichnung}", ust.Nummer);
        }
        if (namensgleich.Count > 0)
        {
            return new(Importbefund.Pruefen, $"gleicher Name, anderer Ort: {namensgleich[0].Bezeichnung}", namensgleich[0].Nummer);
        }
        if (Kontaktform.Telefonschluessel(s.Telefon, s.Land) is { } telefon && _telefon.TryGetValue(telefon, out var anschluss))
        {
            return new(Importbefund.Pruefen, $"gleiche Telefonnummer wie {anschluss.Bezeichnung}", anschluss.Nummer);
        }
        if (s.Plz is not null && _plz.TryGetValue(s.Plz, out var nachbarn)
            && nachbarn.Select(b => (Satz: b, Wert: Aehnlichkeit.Zwischen(s.Namensschluessel, b.Namensschluessel))).Where(x => x.Wert >= 0.6).OrderByDescending(x => x.Wert).Select(x => x.Satz).FirstOrDefault() is { } aehnlich)
        {
            return new(Importbefund.Pruefen, $"ähnlicher Name, gleiche PLZ: {aehnlich.Bezeichnung}", aehnlich.Nummer);
        }
        return new(Importbefund.Neu, null, null);
    }
}
