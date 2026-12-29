using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Tenancy;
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
        api.MapGet("/einstellung/aenderungen", async (PreiseDbContext db, IMandantKontext mandant, IBerechtigungen rechte, CancellationToken ct) =>
            Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter("Preiseinstellung", mandant.Nummer), rechte, ct))).Berechtigung(PreiseBerechtigungen.ListeSehen);
    }

    /// <summary>Einstellung des Mandanten oder die Vorgaben ab Werk (dann mit Version 0).</summary>
    public static async Task<EinstellungEintrag> LesenAsync(PreiseDbContext db, CancellationToken ct) => await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    private static EinstellungAusgabe Ausgabe(EinstellungEintrag e) => new(e.AbgelaufenesKundenblatt, e.FreigabeDurchAndere, e.Basisvorgabe, e.Rundung, e.Mindermenge, e.Mindermengenpauschale, e.VorwarnzeitTage, e.FreigabeProzent, e.Version);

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
        if (e.Rundung is not { } rundung || !Enum.IsDefined(rundung))
        {
            fehler["rundung"] = "Bitte aus der Liste wählen.";
        }
        if (e.Mindermenge is not { } mindermenge || !Enum.IsDefined(mindermenge))
        {
            fehler["mindermenge"] = "Bitte aus der Liste wählen.";
        }
        else if (mindermenge == Mindermengenart.Pauschale && (e.Mindermengenpauschale is not (> 0 and <= Zuschlagsregeln.BetragMax) || decimal.Round(e.Mindermengenpauschale.Value, 2) != e.Mindermengenpauschale))
        {
            fehler["mindermengenpauschale"] = "Einen Betrag größer als 0 mit höchstens zwei Nachkommastellen angeben.";
        }
        if (e.VorwarnzeitTage is < 1 or > Preisblattfrist.VorwarnzeitMax)
        {
            fehler["vorwarnzeitTage"] = $"1 bis {Preisblattfrist.VorwarnzeitMax} Tage.";
        }
        if (e.FreigabeProzent is { } prozent && (prozent is < 0 or > 100 || decimal.Round(prozent, 2) != prozent))
        {
            fehler["freigabeProzent"] = "0 bis 100 % mit höchstens zwei Nachkommastellen; 100 schaltet die Prüfung ab.";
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
        (satz.Rundung, satz.Mindermenge) = (e.Rundung!.Value, e.Mindermenge!.Value);
        satz.Mindermengenpauschale = satz.Mindermenge == Mindermengenart.Pauschale ? e.Mindermengenpauschale : null;
        satz.VorwarnzeitTage = e.VorwarnzeitTage ?? satz.VorwarnzeitTage;
        satz.FreigabeProzent = e.FreigabeProzent ?? satz.FreigabeProzent;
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
