using TwErp.Auftrag.Domain;

namespace TwErp.Auftrag.Tests;

/// <summary>Kurze Aufrufe der Freigaberegel vor der ersten Bestätigung.</summary>
internal static class Freigabe
{
    public static IReadOnlyList<string> Gruende(IReadOnlyList<Preisfall> preise, Freigabegrenzen grenzen, bool zahlungGeaendert, string waehrung = "EUR", bool lieferungGeaendert = false, IReadOnlyList<Entfalleneskosten>? entfallen = null) =>
        Freigaberegel.Gruende(new(preise, zahlungGeaendert, lieferungGeaendert, entfallen), grenzen, waehrung);
}
