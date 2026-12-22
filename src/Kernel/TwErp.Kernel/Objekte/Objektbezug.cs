using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Objekte;

/// <summary>
/// Verweis auf ein Geschäftsobjekt eines beliebigen Moduls über seinen fachlichen Schlüssel (Zielmodell „Objektbezug“), z. B.
/// <c>material</c> / <c>Artikel</c> / <c>50000005</c>. Kein Fremdschlüssel: das Objekt kann inzwischen fehlen.
/// </summary>
public sealed record Objektbezug(string Modul, string Objektart, string Schluessel);

/// <summary>Anzeige eines Objekts für den angemeldeten Benutzer.</summary>
/// <param name="Bezeichnung">Klartext, z. B. „50000005 Halteplatte AlMgSi1“.</param>
/// <param name="Transaktion">Transaktion, mit der dieser Benutzer das Objekt öffnet, z. B. <c>MM05 50000005</c>; null ohne Seite.</param>
public sealed record Objektanzeige(string Bezeichnung, string? Transaktion);

/// <summary>
/// Löst Objekte des eigenen Moduls für die Anzeige auf (Aufgabenliste, später Dokumente und Belegfluss). Das Ergebnis enthält nur, was
/// es gibt <b>und</b> der angemeldete Benutzer am Objekt sehen darf; alles andere fehlt.
/// </summary>
[Erweiterungspunkt]
public interface IObjektbezugAufloeser
{
    /// <summary>Kennung des Moduls, dessen Objekte er kennt.</summary>
    string Modul { get; }

    Task<IReadOnlyDictionary<string, Objektanzeige>> AufloesenAsync(string objektart, IReadOnlyCollection<string> schluessel, CancellationToken ct = default);
}
