using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IZuschnittvorgaben"/>: die Werte des Mandanten, ohne eigene die der Auslieferung.</summary>
internal sealed class Zuschnittvorgabendienst(MaterialDbContext db) : IZuschnittvorgaben
{
    public async Task<Zuschnittvorgaben> LesenAsync(CancellationToken ct = default) => Wirksam(await db.Zuschnittvorgaben.AsNoTracking().FirstOrDefaultAsync(ct));

    internal static Zuschnittvorgaben Wirksam(ZuschnittvorgabeEintrag? e) => e is null
        ? Zuschnittregeln.Auslieferung
        : new(e.FugeMm, e.FugeGrenzdickeMm, e.FugeDickMm, e.FesteFugeMm, e.RestKurzMm, e.RestLangMm, e.BesaeumrandMm, e.HobelzugabeMm, e.AufmassMm, e.TeileabstandMm, e.Drehen, e.PressrandMm, e.KlemmrandMm);
}

/// <summary>Ein fehlender Pflichtwert ist ein Fehler am Feld, kein stiller Standard.</summary>
internal sealed record ZuschnittvorgabenEingabe(decimal? FugeMm, decimal? FugeGrenzdickeMm, decimal? FugeDickMm, decimal? FesteFugeMm, decimal? RestKurzMm, decimal? RestLangMm,
    decimal? BesaeumrandMm, decimal? HobelzugabeMm, decimal? AufmassMm, decimal? TeileabstandMm, bool Drehen = true, int Version = 0,
    decimal? PressrandMm = null, decimal? KlemmrandMm = null);

/// <param name="Auslieferung">Es gibt noch keine eigenen Werte.</param>
internal sealed record ZuschnittvorgabenAusgabe(Zuschnittvorgaben Vorgaben, bool Auslieferung, int Version);

/// <summary>Pflege der Zuschnittvorgaben (OMB2) unter <c>/api/material/zuschnittvorgaben</c>.</summary>
internal static class ZuschnittvorgabenEndpunkte
{
    private const string Was = "Zuschnittvorgaben";

    public static void MapZuschnittvorgaben(this RouteGroupBuilder api)
    {
        api.MapGet("/zuschnittvorgaben", async (MaterialDbContext db, CancellationToken ct) => Results.Ok(Ausgabe(await db.Zuschnittvorgaben.AsNoTracking().FirstOrDefaultAsync(ct))))
            .Berechtigung(MaterialBerechtigungen.ZuschnittvorgabeAendern);
        api.MapPut("/zuschnittvorgaben", Aendern).Berechtigung(MaterialBerechtigungen.ZuschnittvorgabeAendern);
        api.MapGet("/zuschnittvorgaben/aenderungen", async (MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
            Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, db.MandantFuerFilter), rechte, ct)))
            .Berechtigung(MaterialBerechtigungen.ZuschnittvorgabeAendern);
    }

    private static async Task<IResult> Aendern(ZuschnittvorgabenEingabe e, MaterialDbContext db, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        decimal Pflicht(string feld, decimal? wert)
        {
            if (wert is null)
            {
                fehler[feld] = "Bitte ausfüllen.";
            }
            return wert ?? 1m;
        }
        var neu = new Zuschnittvorgaben(Pflicht("fugeMm", e.FugeMm), Pflicht("fugeGrenzdickeMm", e.FugeGrenzdickeMm), Pflicht("fugeDickMm", e.FugeDickMm), e.FesteFugeMm,
            Pflicht("restKurzMm", e.RestKurzMm), Pflicht("restLangMm", e.RestLangMm), Pflicht("besaeumrandMm", e.BesaeumrandMm), Pflicht("hobelzugabeMm", e.HobelzugabeMm),
            e.AufmassMm, e.TeileabstandMm, e.Drehen, Pflicht("pressrandMm", e.PressrandMm), Pflicht("klemmrandMm", e.KlemmrandMm));
        foreach (var (feld, meldung) in Zuschnittregeln.Pruefe(neu))
        {
            fehler.TryAdd(feld, meldung);
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var zeile = await db.Zuschnittvorgaben.FirstOrDefaultAsync(ct);
        if ((zeile?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt(Was, zeile?.Version ?? 0);
        }
        if (zeile is null)
        {
            zeile = new ZuschnittvorgabeEintrag { MandantNummer = db.MandantFuerFilter };
            db.Zuschnittvorgaben.Add(zeile);
        }
        (zeile.FugeMm, zeile.FugeGrenzdickeMm, zeile.FugeDickMm, zeile.FesteFugeMm) = (neu.FugeMm, neu.FugeGrenzdickeMm, neu.FugeDickMm, neu.FesteFugeMm);
        (zeile.RestKurzMm, zeile.RestLangMm, zeile.BesaeumrandMm, zeile.HobelzugabeMm) = (neu.RestKurzMm, neu.RestLangMm, neu.BesaeumrandMm, neu.HobelzugabeMm);
        (zeile.AufmassMm, zeile.TeileabstandMm, zeile.Drehen, zeile.PressrandMm, zeile.KlemmrandMm) = (neu.AufmassMm, neu.TeileabstandMm, neu.Drehen, neu.PressrandMm, neu.KlemmrandMm);
        zeile.GeaendertAm = DateTimeOffset.UtcNow;
        zeile.Version = e.Version + 1;
        return await Antworten.SichernAsync(db, Was, "fugeMm", "Die Vorgaben wurden gleichzeitig angelegt; neu laden.", ct) ?? Results.Ok(Ausgabe(zeile));
    }

    private static ZuschnittvorgabenAusgabe Ausgabe(ZuschnittvorgabeEintrag? e) => new(Zuschnittvorgabendienst.Wirksam(e), e is null, e?.Version ?? 0);
}
