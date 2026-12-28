using TwErp.Kernel.Ereignisse;

namespace TwErp.Angebot.Contracts;

/// <summary>Position in einem Ereignis des Angebots, ohne Preis.</summary>
/// <param name="Index">Zeichnungsindex; immer zusammen mit dem Artikel (Leitplanke F5).</param>
public sealed record Angebotsteil(int Position, string? Artikel, string? Index, int? Kalkulation, int? Kalkulationsversion);

/// <summary>Eine Version ist beim Kunden; frühere Versionen sind damit abgelöst.</summary>
/// <param name="Kunde">Partnernummer; null, solange der Kunde nur als Name dasteht.</param>
[Ereignis("angebot.angebot.versendet", 1)]
public sealed record AngebotVersendet(string Nummer, int Version, int? Anfrage, string? Kunde, IReadOnlyList<Angebotsteil> Positionen) : IEreignis;

/// <summary>Der Kunde hat bestellt.</summary>
/// <param name="Teilweise">Nicht alle angebotenen Positionen.</param>
/// <param name="Positionen">Nur die bestellten.</param>
[Ereignis("angebot.angebot.angenommen", 1)]
public sealed record AngebotAngenommen(string Nummer, int Version, int? Anfrage, string? Kunde, bool Teilweise, IReadOnlyList<Angebotsteil> Positionen) : IEreignis;

/// <summary>Der Kunde bestellt nichts davon.</summary>
/// <param name="Grund">Schlüssel des Absagegrunds, z. B. <c>Preis</c>.</param>
[Ereignis("angebot.angebot.abgesagt", 1)]
public sealed record AngebotAbgesagt(string Nummer, int Version, int? Anfrage, string? Kunde, string Grund, IReadOnlyList<Angebotsteil> Positionen) : IEreignis;

/// <summary>Annahme oder Absage war ein Irrtum und ist zurückgenommen; das Angebot ist wieder offen.</summary>
[Ereignis("angebot.angebot.geoeffnet", 1)]
public sealed record AngebotGeoeffnet(string Nummer, int Version, int? Anfrage, string? Kunde) : IEreignis;

/// <summary>Bestellte Position.</summary>
/// <param name="Menge">Darf fehlen, wenn nur eine Menge angeboten ist. Zwischen zwei Staffeln gilt der Preis der erreichten; unter der kleinsten nur bei Zuschnitten und Artikeln einer aus der Preisliste, sonst keiner.</param>
public sealed record Annahmeposition(int Position, decimal? Menge = null);

/// <summary>Bestellung des Kunden zu einer Version des Angebots.</summary>
/// <param name="Bestellnummer">Pflicht, außer bei einer Bestellung am Telefon.</param>
/// <param name="Bestelldatum">Tag der Bestellung; nicht in der Zukunft.</param>
/// <param name="Positionen">Alternativen: höchstens eine je Gruppe. Einmalkosten kommen mit ihrem Teil. Was fehlt, ist nicht bestellt.</param>
public sealed record Annahmeauftrag(string Nummer, int Version, string? Bestellnummer, DateOnly Bestelldatum, IReadOnlyList<Annahmeposition> Positionen)
{
    /// <summary>Am Telefon bestellt; dann ist <see cref="Besteller"/> Pflicht und die Bestellnummer nicht.</summary>
    public bool Telefonisch { get; init; }

    public string? Besteller { get; init; }

    /// <summary>Die abgelegte Bestellung im Modul Dokumente; nur der Verweis (Leitplanke F2).</summary>
    public Guid? Dokument { get; init; }

    public int? Dokumentversion { get; init; }

    /// <summary>Der Kunde bestellt den Rest vielleicht später: Er bleibt bis zum Ablauf des Angebots bestellbar und im Nachfassen.</summary>
    public bool RestOffen { get; init; }

    /// <summary>Warum der Kunde den Rest nicht bestellt: Schlüssel aus <see cref="IAngebotAnnahme.Absagegruende"/>. Pflicht, wenn eine Position fehlt und der Rest nicht offen bleibt.</summary>
    public string? Restgrund { get; init; }

    public string? Resttext { get; init; }

    /// <summary>Warum trotz Warnung angenommen wird. Pflicht, sobald es Warnungen gibt.</summary>
    public string? Entscheidung { get; init; }

    /// <summary>Schlüssel der Warnungen, die der Benutzer gesehen hat; kommt eine dazu, fragt der Dienst noch einmal.</summary>
    public IReadOnlyList<string> GeseheneWarnungen { get; init; } = [];
}

public enum Annahmeausgang
{
    Angenommen,

    /// <summary>Diese Bestellung war schon erfasst; nichts geändert.</summary>
    Vorhanden,

    /// <summary>Es gibt Warnungen ohne Entscheidung: zeigen, Grund erfragen, noch einmal aufrufen.</summary>
    EntscheidungNoetig,
    Ungueltig,

    /// <summary>Entwurf, abgelöst, abgesagt oder mit einer anderen Bestellung angenommen.</summary>
    NichtMoeglich,

    /// <summary>Jemand hat das Angebot gleichzeitig geändert.</summary>
    Konflikt,
    NichtGefunden,

    /// <summary>Der angemeldete Benutzer darf Angebote nicht abschließen; sonst steht nichts im Ergebnis.</summary>
    KeinRecht,
}

/// <param name="Schluessel">Bleibt gleich, solange der Anlass derselbe ist.</param>
/// <param name="Position">null = zum ganzen Angebot.</param>
/// <param name="NurBestaetigen">Gesehen genügt, eine Begründung braucht es nicht: ein anderer Preis, den der Kunde kennen muss.</param>
public sealed record Annahmewarnung(string Schluessel, string Text, int? Position = null, bool NurBestaetigen = false);

/// <summary>Bestellte Position mit dem Preis, der für sie gilt.</summary>
/// <param name="Artikel">Beim Zuschnitt die Platte.</param>
/// <param name="Preis">Je <paramref name="Preiseinheit"/> auf Cent.</param>
/// <param name="AngeboteneMenge">Erreichte Staffel.</param>
/// <param name="Hinweis">Die Menge war so nicht angeboten.</param>
/// <param name="Mengenhinweis">Nur intern, nie im Beleg: Eine größere angebotene Menge kostet insgesamt weniger.</param>
public sealed record AngenommenePosition(int Position, string Bezeichnung, string? Artikel, string? Index, decimal Menge, string Einheit, decimal Preis, int Preiseinheit, decimal Wert, decimal AngeboteneMenge, int? LieferzeitAt,
    int? Kalkulation, int? Kalkulationsversion, string? Hinweis, string? Mengenhinweis = null);

/// <param name="Fehler">Je Feld, z. B. <c>bestellnummer</c> oder <c>position.20</c>.</param>
/// <param name="Positionen">Nur bei <see cref="Annahmeausgang.Angenommen"/> und <see cref="Annahmeausgang.Vorhanden"/>.</param>
public sealed record Annahmeergebnis(Annahmeausgang Ausgang, string? Meldung, IReadOnlyDictionary<string, string> Fehler, IReadOnlyList<Annahmewarnung> Warnungen, IReadOnlyList<AngenommenePosition> Positionen, bool Teilweise);

/// <summary>
/// Annahme eines Angebots (Kommando des Moduls <c>angebot</c>), auch eine weitere Bestellung zum offenen Rest, damit eine Bestellung nur einmal erfasst wird, gleich ob in VA22 oder beim Anlegen des Auftrags. Eigene Transaktion; ein zweiter Aufruf
/// mit derselben Bestellung ändert nichts. Prüft das Recht des angemeldeten Benutzers, Angebote abzuschließen; das Ergebnis enthält Preise.
/// </summary>
public interface IAngebotAnnahme
{
    /// <summary>Wählbare Gründe: Schlüssel und Text. Mit „Sonstiges“ ist der Freitext Pflicht.</summary>
    IReadOnlyDictionary<string, string> Absagegruende { get; }

    Task<Annahmeergebnis> AnnehmenAsync(Annahmeauftrag auftrag, CancellationToken ct = default);
}
