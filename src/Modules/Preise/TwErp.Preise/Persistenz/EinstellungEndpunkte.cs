using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Einstellungen der Preisfindung unter <c>/api/preise/einstellung</c>.</summary>
internal static class EinstellungEndpunkte
{
    private const string Was = "Einstellung";

    public static void MapEinstellung(this RouteGroupBuilder api)
    {
        api.MapGet("/einstellung", async (PreiseDbContext db, CancellationToken ct) => Results.Ok(Ausgabe(await LesenAsync(db, ct)))).Berechtigung(PreiseBerechtigungen.ListeSehen);
        api.MapPut("/einstellung", Aendern).Berechtigung(PreiseBerechtigungen.RegelAendern);
    }

    /// <summary>Einstellung des Mandanten oder die Vorgaben ab Werk (dann mit Version 0).</summary>
    public static async Task<EinstellungEintrag> LesenAsync(PreiseDbContext db, CancellationToken ct) => await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    private static EinstellungAusgabe Ausgabe(EinstellungEintrag e) => new(e.AbgelaufenesKundenblatt, e.FreigabeDurchAndere, e.Basisvorgabe, e.Version);

    private static async Task<IResult> Aendern(EinstellungEingabe e, PreiseDbContext db, CancellationToken ct)
    {
        var satz = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((satz?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, satz?.Version);
        }
        var fehler = new Dictionary<string, string>();
        if (e.AbgelaufenesKundenblatt is not { } abgelaufen || !Enum.IsDefined(abgelaufen))
        {
            fehler["abgelaufenesKundenblatt"] = "Bitte aus der Liste wählen.";
        }
        if (e.Basisvorgabe is not { } basis || !Listenregeln.Basen.Contains(basis))
        {
            fehler["basisvorgabe"] = "Bitte aus der Liste wählen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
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
        (satz.AbgelaufenesKundenblatt, satz.FreigabeDurchAndere, satz.Basisvorgabe) = (e.AbgelaufenesKundenblatt!.Value, e.FreigabeDurchAndere ?? false, e.Basisvorgabe!);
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
