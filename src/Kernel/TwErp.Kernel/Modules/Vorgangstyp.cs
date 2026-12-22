namespace TwErp.Kernel.Modules;

/// <summary>
/// Vorgangstyp, den ein Modul besitzt (Zielmodell „Vorgänge“). Das Modul <c>vorgang</c> führt daraus Aufgaben; Rolle, Frist und
/// Eskalation sind Vorgaben und dort je Mandant änderbar.
/// </summary>
/// <param name="Kennung"><c>&lt;modul&gt;.&lt;objekt&gt;.&lt;anlass&gt;</c>, stabil.</param>
/// <param name="Bezeichnung">Was zu tun ist, z. B. „Artikel freigeben“.</param>
/// <param name="Objektart">Art des Bezugsobjekts im eigenen Modul, z. B. <c>Artikel</c>.</param>
/// <param name="Sehen">Recht, das am Objekt zum Ansehen nötig ist. Ohne dieses Recht erscheint die Aufgabe nirgends.</param>
/// <param name="Rolle">Zuständige Rolle.</param>
public sealed record Vorgangstyp(string Kennung, string Bezeichnung, string Objektart, string Sehen, string Rolle)
{
    /// <summary>Frist in Arbeitsstunden ab dem Anlegen, wenn die Aufgabe keine eigene mitbringt.</summary>
    public int FristStunden { get; init; } = 16;

    /// <summary>Die Frist ist ein Termin des Objekts (z. B. Prüfdatum), keine Bearbeitungszeit; dann ist <see cref="FristStunden"/> nur Rückfall.</summary>
    public bool FristAmObjekt { get; init; }

    /// <summary>Arbeitsstunden nach Fristablauf bis zur Eskalation an die nächste Rolle; 0 = nie.</summary>
    public int EskalationStunden { get; init; } = 8;

    /// <summary>„Erledigt sich selbst, sobald …“; null, wenn nur ein Mensch die Aufgabe abschließt.</summary>
    public string? ErledigtSichSobald { get; init; }
}
