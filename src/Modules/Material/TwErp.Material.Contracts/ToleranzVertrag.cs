namespace TwErp.Material.Contracts;

/// <summary>Zulässige Abweichung der Dicke in mm, beide Werte ohne Vorzeichen: −0/+4 ist (0, 4).</summary>
public sealed record Dickentoleranz(decimal MinusMm, decimal PlusMm)
{
    /// <summary>Aus den zwei Feldern eines Vorgangs. Fehlt die Abweichung nach unten, gilt die nach oben auch dort (±).</summary>
    public static Dickentoleranz? Aus(decimal? plus, decimal? minus) => (plus, minus) switch
    {
        (null, null) => null,
        ({ } p, null) => new(p, p),
        _ => new(minus.Value, plus ?? 0m),
    };
}

/// <summary>Toleranzen, die für Kunststoffplatten und Zuschnitte ohne andere Vereinbarung gelten (gepflegt in OMB1), eine Stelle für alle Module.</summary>
public interface IToleranzvorgaben
{
    /// <param name="oberflaeche">„Gehobelt“ oder „Pressblank“.</param>
    /// <returns>null, wenn es zu dieser Oberfläche keine Vorgabe gibt.</returns>
    Task<Dickentoleranz?> DickeAsync(string? oberflaeche, CancellationToken ct = default);

    /// <summary>Norm für Länge und Breite eines Zuschnitts, z. B. „DIN ISO 2768-m“.</summary>
    Task<string> LaengeBreiteAsync(CancellationToken ct = default);

    /// <summary>
    /// Vereinbart ein gehobelter Zuschnitt eine andere Dickentoleranz als die Vorgabe, kann er eine dickere Platte brauchen. Welche, entscheidet der Mensch: Eine Hobelzugabe kennt das Programm nicht.
    /// </summary>
    Task<bool> AusgangsdickePruefenAsync(Dickentoleranz? vereinbart, string? oberflaeche, CancellationToken ct = default);

    /// <summary>
    /// Meldung, wenn eine Platte mit dieser Oberfläche die Toleranz nicht einhalten kann, sonst null: Pressblank kommt aus der Presse, wie es ist; enger als die Vorgabe geht nur gehobelt.
    /// </summary>
    Task<string?> NichtLieferbarAsync(Dickentoleranz? vereinbart, string? oberflaeche, CancellationToken ct = default);
}
