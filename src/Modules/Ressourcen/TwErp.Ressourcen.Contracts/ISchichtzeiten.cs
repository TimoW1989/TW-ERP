namespace TwErp.Ressourcen.Contracts;

/// <summary>Eine Schicht an einem bestimmten Tag, als Zeitpunkte. Über Mitternacht und an Tagen mit Zeitumstellung stimmt die Dauer.</summary>
/// <param name="PauseBeginn">Null ohne Pause. Solange das Schichtmodell nur die Dauer der Pause kennt, liegt sie in der Mitte der Schicht.</param>
public sealed record Schichtfenster(DateTimeOffset Beginn, DateTimeOffset Ende, DateTimeOffset? PauseBeginn, int PauseMinuten)
{
    public DateTimeOffset? PauseEnde => PauseBeginn?.AddMinutes(PauseMinuten);
}

/// <summary>Arbeitszeiten eines Arbeitsplatzes nach Schichtmodell und Betriebskalender, z. B. um Pausen von einer gemessenen Zeit abzuziehen.</summary>
public interface ISchichtzeiten
{
    /// <summary>Schichten, die an einem Arbeitstag von <paramref name="von"/> bis <paramref name="bis"/> beginnen (beide eingeschlossen), der Reihe nach. Leer, wenn es den Arbeitsplatz nicht gibt oder sein Modell keine Schicht hat.</summary>
    Task<IReadOnlyList<Schichtfenster>> FensterAsync(string arbeitsplatz, DateOnly von, DateOnly bis, CancellationToken ct = default);
}
