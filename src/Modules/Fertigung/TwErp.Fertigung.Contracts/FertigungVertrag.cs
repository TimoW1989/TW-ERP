using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Fertigung.Contracts;

/// <summary>Feldberechtigungen der Fertigung für sensible Felder in Verträgen (<see cref="FeldrechtAttribute"/>).</summary>
public static class FertigungFeldrechte
{
    /// <summary>Rüst-, Stück- und Sollzeiten und die Abweichung davon.</summary>
    public const string VorgabezeitSehen = "fertigung.vorgabezeit.sehen";

    /// <summary>Kunde, Kundenauftrag und Bestellnummer.</summary>
    public const string KundeSehen = "fertigung.kunde.sehen";

    /// <summary>Wer eine Rückmeldung abgegeben hat.</summary>
    public const string MelderSehen = "fertigung.melder.sehen";
}

public enum Fertigungsart
{
    Kunde,
    Lager,
    Muster,
}

public enum Fertigungsstatus
{
    Angelegt,
    Freigegeben,
    InArbeit,

    /// <summary>Der letzte Arbeitsgang ist fertig gemeldet.</summary>
    Fertig,

    /// <summary>Keine Rückmeldung mehr möglich.</summary>
    Abgeschlossen,
    Abgebrochen,
}

public enum Gangstatus
{
    Offen,
    Laeuft,
    Unterbrochen,
    Fertig,

    /// <summary>Wird bei diesem Auftrag nicht gebraucht.</summary>
    Entfallen,
}

/// <summary>Wohin eine gemeldete Menge zählt.</summary>
public enum Mengentopf
{
    Gut,
    Ausschuss,
    Nacharbeit,

    /// <summary>Noch nicht entschieden, z. B. gesperrt bis zur Prüfung.</summary>
    Klaerung,
}

public enum Meldungsart
{
    Start,

    /// <summary>Das Rüsten ist fertig, ab jetzt wird gefertigt.</summary>
    RuestenFertig,
    Teilmenge,
    Unterbrechung,
    Stoerung,
    Fertig,

    /// <summary>Menge aus der Klärung ist entschieden.</summary>
    Klaerung,

    /// <summary>Gegenbuchung zu einer früheren Meldung.</summary>
    Storno,
}

/// <summary>Wofür die Zeit einer Meldung zählt.</summary>
public enum Zeitphase
{
    Ruesten,
    Fertigen,

    /// <summary>Rüsten und Fertigen in einem gemeldet.</summary>
    Ungetrennt,
}

public enum Meldequelle
{
    Mensch,
    Maschine,
}

/// <summary>Wofür ein Grund steht.</summary>
public enum Grundart
{
    Ausschuss,
    Nacharbeit,
    Klaerung,
    Unterbrechung,
    Stoerung,
}

/// <summary>Gemeldete Stück je Topf.</summary>
public sealed record Mengenstand(int Gut, int Ausschuss, int Nacharbeit, int Klaerung)
{
    public static Mengenstand Leer { get; } = new(0, 0, 0, 0);

    /// <summary>Alles, was der Arbeitsgang bearbeitet hat.</summary>
    public int Summe => Gut + Ausschuss + Nacharbeit + Klaerung;
}

/// <summary>Arbeitsgang eines Fertigungsauftrags.</summary>
/// <param name="Id">Bleibt gleich, auch wenn davor ein Arbeitsgang eingefügt wird.</param>
/// <param name="Nummer">Z. B. „0020“; wird nie neu vergeben.</param>
/// <param name="Kalkulation">Herkunft, zusammen mit Version und <paramref name="Kalkulationszeile"/>; null bei von Hand eingefügten.</param>
/// <param name="Programm">Name des Maschinenprogramms.</param>
/// <param name="Werkzeugliste">Schlüssel der Werkzeugliste; mit <paramref name="Werkzeuglistenversion"/> der Stand von damals.</param>
/// <param name="Pruefmitteltyp">Prüfmittel, das für diesen Arbeitsgang gebraucht wird.</param>
/// <param name="IstRuestenMin">Gemessen, ohne Pausen.</param>
public sealed record ArbeitsgangInfo(Guid Id, string Nummer, string Bezeichnung, string? Arbeitsplatz, bool Fremd, Gangstatus Status, int Sollmenge, Mengenstand Mengen,
    int? Kalkulation, int? Kalkulationsversion, int? Kalkulationszeile, string? Programm, string? Werkzeugliste, int? Werkzeuglistenversion, string? Pruefmitteltyp,
    [property: Feldrecht(FertigungFeldrechte.VorgabezeitSehen)] decimal RuestzeitMin,
    [property: Feldrecht(FertigungFeldrechte.VorgabezeitSehen)] decimal SollzeitMin,
    decimal IstRuestenMin, decimal IstFertigenMin, decimal IstUngetrenntMin);

/// <summary>Forderung des Kunden, wie sie beim Anlegen galt.</summary>
/// <param name="Art">Kennung der Vorgabe, z. B. <c>Zeugnis</c>.</param>
/// <param name="Wert">Gespeicherter Wert, z. B. <c>A31Charge</c>.</param>
public sealed record Kundenforderung(string Art, string Wert, string Text);

/// <summary>Fertigungsauftrag für andere Module, ohne Kosten.</summary>
/// <param name="Halt">Klartext der offenen Haltgründe; leer = kein Halt.</param>
public sealed record FertigungsauftragInfo(string Nummer, Fertigungsart Art, Fertigungsstatus Status, string? Artikel, string? Index, string Bezeichnung, int Menge, int Fertigungsmenge, DateOnly? Endtermin,
    [property: Feldrecht(FertigungFeldrechte.KundeSehen)] string? Auftrag,
    [property: Feldrecht(FertigungFeldrechte.KundeSehen)] int? Auftragsposition,
    [property: Feldrecht(FertigungFeldrechte.KundeSehen)] int? Einteilung,
    IReadOnlyList<string> Halt, IReadOnlyList<Kundenforderung> Forderungen, IReadOnlyList<ArbeitsgangInfo> Arbeitsgaenge);

/// <summary>Fertigungsaufträge des aktiven Mandanten.</summary>
public interface IFertigungsauftragAuskunft
{
    Task<FertigungsauftragInfo?> LesenAsync(string nummer, CancellationToken ct = default);

    /// <summary>Alle Fertigungsaufträge zu einem Kundenauftrag, auch abgebrochene.</summary>
    Task<IReadOnlyList<FertigungsauftragInfo>> ZuAuftragAsync(string auftrag, CancellationToken ct = default);
}

/// <summary>Menge einer Rückmeldung außer „gut“.</summary>
/// <param name="Grund">Schlüssel aus dem Grundkatalog; Pflicht außer bei „gut“.</param>
public sealed record Mengenzeile(Mengentopf Topf, int Menge, string? Grund = null);

/// <summary>Eine Meldung am Arbeitsgang.</summary>
/// <param name="Schluessel">Vom meldenden Gerät erzeugt und beim erneuten Senden gleich: Dieselbe Meldung bucht nie zweimal.</param>
/// <param name="Stand">Version des Arbeitsgangs, die der Meldende gesehen hat; null bei Maschinen.</param>
/// <param name="Zeilen">Mengen bei <see cref="Meldungsart.Teilmenge"/> und <see cref="Meldungsart.Fertig"/>.</param>
/// <param name="Grund">Schlüssel des Grundes bei Unterbrechung und Störung.</param>
/// <param name="Mehrgrund">Warum mehr gemeldet wird, als der Arbeitsgang davor geliefert hat.</param>
/// <param name="Materialgrund">Warum mehr gemeldet wird, als Material zugeordnet ist.</param>
/// <param name="DauerMin">Zeit als Zahl, wo nur „fertig“ gemeldet wird.</param>
/// <param name="Sammelgang">Schlüssel des Sammelgangs (Nest, Ofencharge, Pressung), der mehrere Arbeitsgänge zusammen meldet.</param>
/// <param name="Karte">Nummer der gescannten Karte; eine ungültige wird abgewiesen.</param>
/// <param name="Person">Nur wenn der Arbeitsgang sie verlangt.</param>
/// <param name="Angaben">Werte zusätzlicher Felder (<see cref="IRueckmeldemaske"/>), je Feld und Teil.</param>
public sealed record Rueckmeldeauftrag(Guid Schluessel, Guid Arbeitsgang, Meldungsart Art, int? Stand = null, IReadOnlyList<Mengenzeile>? Zeilen = null, string? Grund = null, string? Mehrgrund = null, decimal? DauerMin = null,
    string? Bemerkung = null, Guid? Sammelgang = null, int? Karte = null, [property: Feldrecht(FertigungFeldrechte.MelderSehen)] string? Person = null, IReadOnlyList<Maskenwert>? Angaben = null, Meldequelle Quelle = Meldequelle.Mensch, string? Materialgrund = null);

public enum Meldebefund
{
    Gebucht,

    /// <summary>Dieselbe Meldung war schon gebucht; es bleibt dabei.</summary>
    Schongebucht,

    /// <summary>Jemand anderes hat inzwischen gemeldet; <see cref="Rueckmeldeergebnis.Stand"/> nennt den neuen Stand.</summary>
    Veraltet,

    /// <summary>Halt, ungültige Karte, Prüfung offen oder eine andere Regel lässt die Meldung nicht zu.</summary>
    Gesperrt,

    /// <summary>Eine Angabe fehlt oder passt nicht; <see cref="Rueckmeldeergebnis.Fehler"/> nennt sie je Feld.</summary>
    Ungueltig,
    NichtGefunden,
}

/// <param name="Stand">Version des Arbeitsgangs nach der Meldung oder, wenn sie nicht gebucht ist, die geltende.</param>
public sealed record Rueckmeldeergebnis(Meldebefund Befund, Guid? Meldung, int? Stand, string? Text, IReadOnlyDictionary<string, string> Fehler);

/// <summary>Rückmelden am Arbeitsgang. Läuft mit den Rechten des Aufrufers und ist beliebig oft wiederholbar.</summary>
public interface IRueckmeldung
{
    Task<Rueckmeldeergebnis> MeldenAsync(Rueckmeldeauftrag meldung, CancellationToken ct = default);
}

public enum Haltbefund
{
    Gesetzt,

    /// <summary>Genau dieser Halt stand schon; nichts geändert.</summary>
    Unveraendert,
    Aufgehoben,
    NichtGefunden,

    /// <summary>Der Auftrag ist abgeschlossen oder abgebrochen.</summary>
    Erledigt,
}

/// <summary>Anhalten und Klären für andere Module, z. B. nach einem Prüfbefund. Jeder Befehl ist wiederholbar.</summary>
public interface IFertigungshalt
{
    /// <summary>Hält den Auftrag an. Je Auslöser gibt es höchstens einen Halt; ein anderer Grund ersetzt den alten.</summary>
    /// <param name="ausloeser">Objekt, wegen dem der Auftrag ruht; nur mit ihm lässt sich der Halt wieder lösen.</param>
    Task<Haltbefund> SetzenAsync(string nummer, Objektbezug ausloeser, string grund, CancellationToken ct = default);

    /// <summary>Löst den Halt dieses Auslösers; andere bleiben bestehen.</summary>
    Task<Haltbefund> AufhebenAsync(string nummer, Objektbezug ausloeser, CancellationToken ct = default);

    /// <summary>Verschiebt gutgemeldete Stück eines Arbeitsgangs in die Klärung.</summary>
    /// <param name="schluessel">Vom Aufrufer erzeugt; derselbe Schlüssel bucht nur einmal.</param>
    /// <param name="grund">Schlüssel aus dem Grundkatalog, Art <see cref="Grundart.Klaerung"/>.</param>
    Task<Rueckmeldeergebnis> InKlaerungAsync(Guid schluessel, Guid arbeitsgang, int menge, string grund, Objektbezug ausloeser, CancellationToken ct = default);

    /// <summary>Entscheidet Stück aus der Klärung: gut, Ausschuss oder Nacharbeit.</summary>
    /// <param name="ausloeser">Objekt, das entscheidet. Sein eigener Halt steht guten Stück nicht im Weg, jeder andere schon.</param>
    Task<Rueckmeldeergebnis> KlaerenAsync(Guid schluessel, Guid arbeitsgang, Mengenzeile entscheidung, Objektbezug? ausloeser = null, CancellationToken ct = default);
}
