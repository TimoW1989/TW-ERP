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

    /// <summary>Gesetzt: Ein Mensch stellt diese Rückfrage am Objekt, und die Antwort kommt zu ihm zurück. Sonst legt das Modul die Aufgabe selbst an.</summary>
    public Rueckfrageart? Rueckfrage { get; init; }
}

/// <summary>Was beim Stellen und Beantworten einer Rückfrage dieses Typs gilt.</summary>
public sealed record Rueckfrageart
{
    /// <summary>Entscheidungen zur Wahl; leer, wenn ein Text die Antwort ist.</summary>
    public IReadOnlyList<Rueckfrageoption> Optionen { get; init; } = [];

    /// <summary>Beschriftung des Tages, den der Fragende nennen muss, z. B. „Wunschtermin“; null = ohne Tag.</summary>
    public string? Datumsfeld { get; init; }

    /// <summary>Am Gerät in der Werkstatt (CO11) mit großen Knöpfen.</summary>
    public bool AmTerminal { get; init; }

    /// <summary>Häufige Anliegen; am Terminal sendet das Antippen die Frage.</summary>
    public IReadOnlyList<string> Stichworte { get; init; } = [];

    /// <summary>
    /// Recht, das zum Antworten nötig ist, wenn die Entscheidung am Objekt etwas bewirkt, z. B. Termine zusagen. Ohne dieses Recht ist niemand Empfänger, auch nicht als Vertreter; null = antworten darf, wer Aufgaben bearbeiten darf.
    /// </summary>
    public string? Antwortrecht { get; init; }

    /// <summary>Rolle, die jede Frage zur Kenntnis bekommt.</summary>
    public string? ZurKenntnis { get; init; }
}

/// <summary>Eine Entscheidung, z. B. „Zugesagt“.</summary>
/// <param name="Kennung">Klein und stabil; steht im Ereignis.</param>
public sealed record Rueckfrageoption(string Kennung, string Bezeichnung)
{
    /// <summary>Die Entscheidung nennt einen Tag.</summary>
    public bool MitDatum { get; init; }

    /// <summary>Der Tag muss ein anderer sein als der gefragte, sonst wäre es eine Zusage.</summary>
    public bool AndererTag { get; init; }

    /// <summary>Ohne Begründung geht sie nicht.</summary>
    public bool BrauchtText { get; init; }

    /// <summary>Was danach am Objekt zu tun ist, z. B. „Termin im Auftrag übernehmen“; null = mit dem Lesen erledigt.</summary>
    public string? Folge { get; init; }
}
