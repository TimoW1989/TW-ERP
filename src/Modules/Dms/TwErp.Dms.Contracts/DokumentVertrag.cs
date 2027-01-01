using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;

namespace TwErp.Dms.Contracts;

/// <summary>
/// Art eines Dokuments. Zeichnung und STEP beschreiben das Teil und sind an einem freigegebenen Objekt festgeschrieben. Angebot, Auftragsbestätigung und 8D-Bericht sind
/// ausgegebene Belege: Sie legt nur ein Modul ab (<see cref="IDokumentablage"/>), nie ein Benutzer, und danach ändert, ersetzt oder entfernt ihn niemand.
/// </summary>
public enum Dokumentart
{
    Zeichnung,
    Step,
    Zeugnis,
    EMail,
    Sonstiges,
    Angebot,

    /// <summary>Bestellung des Kunden.</summary>
    Bestellung,
    Auftragsbestaetigung,

    /// <summary>8D-Bericht zu einer Reklamation, wie er hinausging.</summary>
    Reklamationsbericht,
}

/// <summary>Verweis auf eine bestimmte Version; nur das speichern andere Module (Leitplanke F2: keine Dateikopien).</summary>
public sealed record Dokumentverweis(Guid Dokument, int Version);

/// <summary>Eine Version eines Dokuments; Versionen bleiben unverändert erhalten.</summary>
/// <param name="Sha256">Prüfsumme des Inhalts (hexadezimal, klein).</param>
/// <param name="Grund">Begründung, wenn die Version eine festgeschriebene ersetzt hat.</param>
public sealed record DokumentversionInfo(int Nummer, string Dateiname, string Inhaltstyp, long Groesse, string Sha256, DateTimeOffset AbgelegtAm, string AbgelegtVon, string? Grund);

/// <summary>Ein nicht entferntes Dokument am Objekt, neueste Version zuerst.</summary>
public sealed record DokumentInfo(Guid Id, Dokumentart Art, IReadOnlyList<DokumentversionInfo> Versionen);

/// <summary>
/// Auskunft: Dokumente an einem Objekt (nur Angaben, keine Inhalte). Rechte prüft hier niemand: Wer die Angaben ausgibt, hat das Objekt
/// dem Benutzer schon gezeigt. Inhalte gibt es nur über die Endpunkte des Moduls mit Rechteprüfung.
/// </summary>
public interface IDokumente
{
    Task<IReadOnlyList<DokumentInfo>> ZuAsync(Objektbezug objekt, CancellationToken ct = default);

    /// <summary>Jüngste Version der Zeichnung zu einem Artikelindex; null, wenn der Index fehlt oder keine Zeichnung trägt.</summary>
    async Task<(Guid Dokument, DokumentversionInfo Version)?> ZeichnungAsync(string? artikel, string? index, CancellationToken ct = default)
    {
        if (artikel is null || index is null)
        {
            return null;
        }
        var zeichnung = (await ZuAsync(new("material", "Artikelindex", $"{artikel}/{index}"), ct)).FirstOrDefault(d => d.Art == Dokumentart.Zeichnung && d.Versionen.Count > 0);
        return zeichnung?.Versionen.MaxBy(v => v.Nummer) is { } v ? (zeichnung.Id, v) : null;
    }
}

/// <summary>Eine Datei an ein Objekt legen.</summary>
/// <param name="Dateiname">Wie vom Benutzer geliefert; wird gesäubert, Pfade fallen weg.</param>
/// <param name="Art">Ohne Angabe aus Dateityp und Name vorgeschlagen; bei einer neuen Version zählt die Art des Dokuments.</param>
/// <param name="Dokument">Neue Version genau dieses Dokuments. Ohne Angabe wird es bei gleichem Dateinamen eine neue Version, sonst ein neues Dokument.</param>
/// <param name="Stand">Stand des Dokuments, den der Benutzer gesehen hat (nur mit <paramref name="Dokument"/>).</param>
/// <param name="Grund">Pflicht, wenn damit eine festgeschriebene Datei ersetzt wird.</param>
public sealed record Ablageauftrag(Objektbezug Objekt, string Dateiname, Dokumentart? Art = null, Guid? Dokument = null, int? Stand = null, string? Grund = null);

public enum Ablagebefund
{
    Angelegt,
    NeueVersion,

    /// <summary>Genau diese Datei liegt schon am Objekt; nichts geändert.</summary>
    Vorhanden,

    /// <summary>Datei oder Angabe nicht zulässig (Typ, Größe, Name, fehlender Grund).</summary>
    Ungueltig,
    ZuGross,

    /// <summary>Objekt oder Dokument gibt es nicht, oder der Benutzer darf es nicht sehen.</summary>
    NichtGefunden,
    KeinRecht,
    Konflikt,
}

/// <param name="Dokument">Dokument danach; null, wenn nichts abgelegt ist.</param>
/// <param name="Feld">Betroffene Angabe bei <see cref="Ablagebefund.Ungueltig"/> (datei, dateiname, grund).</param>
/// <param name="Meldung">Klartext, wenn nichts abgelegt ist.</param>
public sealed record Ablageergebnis(Ablagebefund Befund, DokumentInfo? Dokument, string? Feld = null, string? Meldung = null);

/// <summary>Kommando: Dateien ablegen, im Namen und mit den Rechten des angemeldeten Benutzers. Idempotent je Inhalt und Objekt.</summary>
public interface IDokumentablage
{
    Task<Ablageergebnis> AblegenAsync(Ablageauftrag auftrag, Stream inhalt, CancellationToken ct = default);

    /// <summary>
    /// Das besitzende Modul hat das Objekt gelöscht: seine Dokumente gelten als entfernt, ausgegebene Belege bleiben. Sonst tauchten sie an einem später
    /// angelegten Objekt mit demselben Schlüssel wieder auf (z. B. Index B gelöscht und neu angelegt).
    /// </summary>
    Task ObjektGeloeschtAsync(Objektbezug objekt, string grund, CancellationToken ct = default);

    /// <summary>
    /// Das besitzende Modul hat den Schlüssel des Objekts geändert (z. B. Index nachgereicht): seine Dokumente ziehen mit allen Versionen um.
    /// Idempotent. Gibt es am Ziel schon ein Dokument gleichen Namens, bekommt das umgezogene einen Zusatz; nichts wird überschrieben.
    /// </summary>
    Task UmhaengenAsync(Objektbezug von, Objektbezug nach, CancellationToken ct = default);
}

/// <summary>
/// Dateien, zu denen es noch kein Objekt gibt (Zeichnungen einer Anfrage vor dem Anlegen). Jede liegt für sich unter
/// <see cref="Bezug"/>, sichtbar nur für den, der sie hochgeladen hat, und wird nach einer Frist gelöscht, wenn niemand sie übernimmt.
/// </summary>
public interface IDokumenteingang
{
    public const string Modul = "dms";
    public const string Objektart = "Eingang";

    /// <summary>Platz im Eingang; die Kennung vergibt der Aufrufer.</summary>
    static Objektbezug Bezug(Guid eingang) => new(Modul, Objektart, eingang.ToString());

    /// <summary>
    /// Legt die Datei nach denselben Regeln wie <see cref="IDokumentablage.AblegenAsync"/> an das Ziel und räumt den Platz im Eingang. Lehnt das
    /// Ziel sie ab, bleibt sie dort. Mit <paramref name="kunde"/> merkt sich das Auslesen, wo die bestätigten Werte auf der Zeichnung stehen;
    /// gelingt das nicht, bleibt die Übernahme gültig.
    /// </summary>
    Task<Ablageergebnis> UebernehmenAsync(Guid eingang, Objektbezug ziel, string? kunde = null, IReadOnlyDictionary<Zeichnungsfeld, string>? bestaetigt = null, CancellationToken ct = default);
}

/// <summary>Was der angemeldete Benutzer mit dem Objekt und seinen Dokumenten darf.</summary>
/// <param name="Schluessel">Schlüssel in der Schreibweise des Stamms.</param>
/// <param name="Bezeichnung">Für Meldungen, z. B. „Artikel 50000001, Index B“.</param>
/// <param name="DarfSehen">false: das Objekt samt Dokumenten ist für den Benutzer nicht da.</param>
/// <param name="Festgeschrieben">Grund als Satzteil („Index B ist freigegeben“), wenn Zeichnung und STEP nicht mehr still austauschbar sind.</param>
/// <param name="DarfFestesAendern">Der Benutzer darf festgeschriebene Dateien trotzdem mit Begründung ersetzen oder entfernen.</param>
public sealed record Dokumentobjektinfo(string Schluessel, string Bezeichnung, bool DarfSehen, bool DarfAblegen, string? Festgeschrieben = null, bool DarfFestesAendern = false);

/// <summary>
/// Objektart, an der Dokumente hängen können. Das besitzende Modul meldet sie an und entscheidet über die Rechte; ohne Anmeldung nimmt
/// das Modul Dokumente nichts an und gibt nichts heraus.
/// </summary>
[Erweiterungspunkt]
public interface IDokumentobjekt
{
    string Modul { get; }

    string Objektart { get; }

    /// <summary>Objekt im Mandanten der Sitzung; null, wenn es keines mit diesem Schlüssel gibt.</summary>
    Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default);
}
