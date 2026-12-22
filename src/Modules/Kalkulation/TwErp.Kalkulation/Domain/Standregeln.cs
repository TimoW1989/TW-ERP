using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain;

/// <summary>Wann ein übernommener Stand auffällt (Automatisierung 16): Alter von Preisen und Kalkulationen, neuerer Zeichnungsindex.</summary>
public static class Standregeln
{
    /// <summary>Ab diesem Alter weist die Oberfläche auf einen Materialpreis hin (Richtwert, gilt bis zum Modul Preise).</summary>
    public const int PreisAltTage = 90;

    public static int Tage(DateOnly stand, DateOnly heute) => Math.Max(0, heute.DayNumber - stand.DayNumber);

    public static bool Veraltet(DateOnly? stand, DateOnly heute) => stand is { } s && Tage(s, heute) > PreisAltTage;

    /// <summary>
    /// Neuerer, nicht gesperrter Index als der kalkulierte oder null. <paramref name="indizes"/>: der zuletzt angelegte zuerst. Ein am
    /// Artikel unbekannter Index gilt als älter als alle.
    /// </summary>
    public static Artikelindexstand? NeuererIndex(IReadOnlyList<Artikelindexstand>? indizes, string? index) =>
        index is null ? null : indizes?.TakeWhile(i => !string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase)).FirstOrDefault(i => i.Status != "Gesperrt");
}
