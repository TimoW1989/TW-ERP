using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Standardwerte für Kunden (OBB8) unter <c>/api/partner/einstellung</c>.</summary>
internal static class EinstellungEndpunkte
{
    private const string Was = "Partnereinstellung";

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", async (PartnerDbContext db, CancellationToken ct) => Results.Ok(Ausgabe(await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct)))).Berechtigung(PartnerBerechtigungen.KonditionenSehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(PartnerBerechtigungen.BedingungAendern);
        api.MapGet("/einstellung/aenderungen", async (PartnerDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
            Results.Ok(await db.Einstellungen.Select(e => e.MandantNummer).FirstOrDefaultAsync(ct) is { } mandant
                ? await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, mandant), rechte, ct)
                : [])).Berechtigung(PartnerBerechtigungen.KonditionenSehen);
    }

    /// <summary>Mindestauftragswert der Kunden ohne eigenen Wert.</summary>
    public static async Task<decimal> StandardAsync(PartnerDbContext db, CancellationToken ct) =>
        await db.Einstellungen.Select(e => (decimal?)e.MindestauftragswertEuro).FirstOrDefaultAsync(ct) ?? Mindestwert.StandardAbWerk;

    private static EinstellungAusgabe Ausgabe(EinstellungEintrag? e) => new(e?.MindestauftragswertEuro ?? Mindestwert.StandardAbWerk, e?.Version ?? 0);

    private static async Task<IResult> Aendern(EinstellungEingabe e, PartnerDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        if (e.MindestauftragswertEuro is not { } betrag || !Mindestwert.Gueltig(betrag))
        {
            return Antworten.Ungueltig(Was, "mindestauftragswertEuro", Mindestwert.Fehlertext);
        }
        if (satz is null)
        {
            satz = new EinstellungEintrag { Id = Guid.CreateVersion7(), Version = 1 };
            db.Einstellungen.Add(satz);
        }
        else
        {
            Antworten.NaechsteVersion(db, satz, e.Version);
        }
        satz.MindestauftragswertEuro = betrag;
        satz.GeaendertAm = DateTimeOffset.UtcNow;
        try
        {
            return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(Ausgabe(satz));
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Antworten.Konflikt(Was, null);
        }
    }
}
