using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Dokumente an der Kalkulation, Schlüssel = Kalkulationsnummer. Hier liegen Lieferantenangebote mit Einkaufspreisen: sehen und ablegen
/// nur mit <c>kalkulation.details.sehen</c> (wie Sätze und Kosten), ablegen zusätzlich mit dem Recht zu ändern.
/// </summary>
internal sealed class KalkulationDokumente(KalkulationDbContext db, IBerechtigungen rechte) : IDokumentobjekt
{
    public const string Art = "Kalkulation";

    public string Modul => KalkulationModule.Kennung;

    public string Objektart => Art;

    public async Task<Dokumentobjektinfo?> FindeAsync(string schluessel, CancellationToken ct = default)
    {
        if (!int.TryParse(schluessel, NumberStyles.None, CultureInfo.InvariantCulture, out var nummer) || !await db.Kalkulationen.AnyAsync(k => k.Nummer == nummer, ct))
        {
            return null;
        }
        var sehen = await rechte.HatAsync(KalkulationBerechtigungen.Sehen, ct) && await rechte.HatAsync(KalkulationBerechtigungen.Details, ct);
        return new(nummer.ToString(CultureInfo.InvariantCulture), $"Kalkulation {nummer}", sehen, sehen && await rechte.HatAsync(KalkulationBerechtigungen.Aendern, ct));
    }

    /// <summary>Nach dem Löschen der Kalkulation gelten ihre Dokumente als entfernt.</summary>
    public static Task GeloeschtAsync(IServiceProvider dienste, int nummer, CancellationToken ct) =>
        dienste.GetService<IDokumentablage>()?.ObjektGeloeschtAsync(new Objektbezug(KalkulationModule.Kennung, Art, nummer.ToString(CultureInfo.InvariantCulture)), $"Kalkulation {nummer} gelöscht", ct)
        ?? Task.CompletedTask;
}
