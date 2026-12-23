using Microsoft.Extensions.Caching.Memory;

namespace TwErp.Kernel.Data;

/// <summary>
/// Hält die von EF Core übersetzten Abfragen aller Module. Der eingebaute Speicher fasst 10.240 Einheiten; ein Datenmodell belegt 100, eine Abfrage 10
/// und ihr SQL noch einmal 10. Rund 830 Abfragestellen passen da nicht alle hinein: Ist er voll, übersetzt EF dieselbe Abfrage bei jedem Aufruf neu
/// (10 bis 40 ms statt unter 1 ms), und zwar dauerhaft und ohne jede Meldung. Belegt wird nur, was die Abfragen brauchen.
/// Je Host einer: In den Datenbanktests teilten sich sonst alle Hosts eines Laufs den eingebauten, dort trat der Fall ein.
/// </summary>
public sealed class Uebersetzungsspeicher() : MemoryCache(new MemoryCacheOptions { SizeLimit = Einheiten })
{
    public const long Einheiten = 100_000;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // EF merkt sich den Speicher über den Host hinaus.
            Clear();
        }
        base.Dispose(disposing);
    }
}
