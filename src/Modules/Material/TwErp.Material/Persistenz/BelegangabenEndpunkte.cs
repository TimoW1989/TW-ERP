using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Regel einer Angabe: Stufen in der Reihenfolge der Spalten; die Stelle in der Liste ist die Reihenfolge im Druck.</summary>
public sealed record BelegregelEingabe(string? Angabe, IReadOnlyList<Angabenstufe>? Stufen);

public sealed record BelegangabenEingabe(IReadOnlyList<BelegregelEingabe>? Regeln, int Version = 0);

/// <param name="Fest">Je Spalte: Der Server lässt keine andere Stufe zu.</param>
public sealed record BelegregelAusgabe(string Angabe, string Beschriftung, int Zeile, string Bedingung, IReadOnlyList<string> Stufen, IReadOnlyList<string> Vorgabe, IReadOnlyList<bool> Fest);

/// <param name="Angepasst">Der Mandant weicht von der Vorgabe ab.</param>
public sealed record BelegvorlageAusgabe(string Vorlage, string Bezeichnung, bool Angepasst, int Version, IReadOnlyList<BelegregelAusgabe> Regeln);

/// <summary>Vorschau mit noch nicht gesicherten Regeln.</summary>
public sealed record BelegvorschauEingabe(IReadOnlyList<BelegregelEingabe>? Regeln, Belegzweck Zweck, bool Englisch = false);

public sealed record BelegvorschauAusgabe(string Bezeichnung, IReadOnlyList<string> Zeilen);

/// <summary>Pflege der Belegangaben je Vorlage (OMB1) unter <c>/api/material/belegangaben</c>.</summary>
internal static class BelegangabenEndpunkte
{
    private const string Was = "Belegangaben";

    public static void MapBelegangaben(this RouteGroupBuilder api)
    {
        api.MapGet("/belegangaben", Liste).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapGet("/belegangaben/{vorlage}", Lesen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/belegangaben/{vorlage}/vorschau", Vorschau).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPut("/belegangaben/{vorlage}", Aendern).Berechtigung(MaterialBerechtigungen.BelegangabeAendern);
        api.MapDelete("/belegangaben/{vorlage}", Zuruecksetzen).Berechtigung(MaterialBerechtigungen.BelegangabeAendern);
        api.MapGet("/belegangaben/{vorlage}/aenderungen", Aenderungen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
    }

    private static async Task<IResult> Liste(MaterialDbContext db, CancellationToken ct)
    {
        var angepasst = await db.Belegvorlagen.AsNoTracking().Where(b => b.Angaben.Any()).Select(b => b.Vorlage).ToListAsync(ct);
        return Results.Ok(new
        {
            Belegarten = Belegkatalog.Spalten.Select(z => z.ToString()),
            Stufen = Enum.GetNames<Angabenstufe>(),
            Vorlagen = Artikelvorlagen.Alle.Select(v => new { Vorlage = v.Kennung, v.Bezeichnung, Art = v.Art.ToString(), Angepasst = angepasst.Contains(v.Kennung) }),
        });
    }

    private static async Task<IResult> Lesen(string vorlage, MaterialDbContext db, CancellationToken ct) =>
        Artikelvorlagen.Finde(vorlage) is { } v ? Results.Ok(Ausgabe(v, await LadenAsync(db, v.Kennung, ct))) : Unbekannt(vorlage);

    private static async Task<IResult> Vorschau(string vorlage, BelegvorschauEingabe eingabe, Toleranzdienst toleranzen, CancellationToken ct)
    {
        if (Artikelvorlagen.Finde(vorlage) is not { } v)
        {
            return Unbekannt(vorlage);
        }
        var (regeln, fehler) = Regeln(v.Kennung, eingabe.Regeln);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var (muster, artikel) = Belegmuster.Fuer(v.Kennung, eingabe.Zweck, eingabe.Englisch);
        return Results.Ok(new BelegvorschauAusgabe(muster.Bezeichnung!, Belegangaben.Erzeugen(muster, artikel with { Toleranzvorgaben = await toleranzen.AlleAsync(ct) }, Belegkatalog.Wirksam(v.Kennung, regeln), "").Zeilen));
    }

    private static async Task<IResult> Aendern(string vorlage, BelegangabenEingabe eingabe, MaterialDbContext db, CancellationToken ct)
    {
        if (Artikelvorlagen.Finde(vorlage) is not { } v)
        {
            return Unbekannt(vorlage);
        }
        var (regeln, fehler) = Regeln(v.Kennung, eingabe.Regeln);
        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : await SichernAsync(db, v, Belegkatalog.Wirksam(v.Kennung, regeln), eingabe.Version, ct);
    }

    private static async Task<IResult> Zuruecksetzen(string vorlage, int? version, MaterialDbContext db, CancellationToken ct) =>
        Artikelvorlagen.Finde(vorlage) is { } v ? await SichernAsync(db, v, Belegkatalog.Vorgabe(v.Kennung), version ?? 0, ct) : Unbekannt(vorlage);

    private static async Task<IResult> Aenderungen(string vorlage, MaterialDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        Artikelvorlagen.Finde(vorlage) is { } v ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, v.Kennung), rechte, ct)) : Unbekannt(vorlage);

    /// <summary>Gleicht der neue Stand der Vorgabe, bleibt keine Angabe gespeichert; so folgt die Vorlage künftigen Vorgaben.</summary>
    private static async Task<IResult> SichernAsync(MaterialDbContext db, Artikelvorlage v, IReadOnlyList<Belegregel> regeln, int version, CancellationToken ct)
    {
        var eintrag = await LadenAsync(db, v.Kennung, ct);
        if ((eintrag?.Version ?? 0) != version)
        {
            return Antworten.Konflikt(Was, eintrag?.Version ?? 0);
        }
        if (eintrag is null)
        {
            eintrag = new BelegvorlageEintrag { Id = Guid.CreateVersion7(), Vorlage = v.Kennung };
            db.Belegvorlagen.Add(eintrag);
            eintrag.Version = 1;
        }
        else
        {
            Antworten.NaechsteVersion(db, eintrag, version);
        }
        eintrag.GeaendertAm = DateTimeOffset.UtcNow;
        var vorgabe = Belegkatalog.Vorgabe(v.Kennung);
        var wieVorgabe = regeln.Count == vorgabe.Count && regeln.Zip(vorgabe).All(x => x.First.Gleich(x.Second));
        foreach (var weg in eintrag.Angaben.Where(a => wieVorgabe || regeln.All(r => r.Angabe != a.Angabe)).ToList())
        {
            eintrag.Angaben.Remove(weg);
        }
        foreach (var (regel, i) in wieVorgabe ? [] : regeln.Select((r, i) => (r, i)))
        {
            var zeile = eintrag.Angaben.FirstOrDefault(a => a.Angabe == regel.Angabe);
            if (zeile is null)
            {
                zeile = new BelegangabeEintrag { Id = Guid.CreateVersion7(), BelegvorlageId = eintrag.Id };
                eintrag.Angaben.Add(zeile);
            }
            zeile.Setzen(regel, i);
        }
        return await Antworten.SichernAsync(db, Was, "regeln", "Die Vorlage wurde gerade von jemand anderem angepasst; neu laden.", ct) ?? Results.Ok(Ausgabe(v, eintrag));
    }

    private static (IReadOnlyList<Belegregel> Regeln, Dictionary<string, string> Fehler) Regeln(string vorlage, IReadOnlyList<BelegregelEingabe>? eingabe)
    {
        IReadOnlyList<Belegregel> regeln = [.. (eingabe ?? []).Select(r => new Belegregel(r.Angabe ?? "", r.Stufen ?? []))];
        return (regeln, Belegkatalog.Pruefe(vorlage, regeln));
    }

    private static Task<BelegvorlageEintrag?> LadenAsync(MaterialDbContext db, string vorlage, CancellationToken ct) =>
        db.Belegvorlagen.Include(b => b.Angaben).FirstOrDefaultAsync(b => b.Vorlage == vorlage, ct);

    private static BelegvorlageAusgabe Ausgabe(Artikelvorlage v, BelegvorlageEintrag? eintrag)
    {
        var vorgabe = Belegkatalog.Vorgabe(v.Kennung).ToDictionary(r => r.Angabe);
        return new(v.Kennung, v.Bezeichnung, eintrag?.Angaben.Count > 0, eintrag?.Version ?? 0, [.. Positionsangabendienst.Wirksam(v.Kennung, eintrag).Regeln.Select(r =>
        {
            var a = Belegkatalog.Finde(r.Angabe)!;
            var ab = vorgabe[r.Angabe].Stufen;
            // Fest ist, was sich weder drucken noch abschwächen lässt; „Entfällt“ probt beides.
            return new BelegregelAusgabe(r.Angabe, a.Beschriftung, a.Zeile, a.Bedingung, [.. r.Stufen.Select(s => s.ToString())], [.. ab.Select(s => s.ToString())],
                [.. ab.Select(s => Belegkatalog.Grenze(v.Kennung, r.Angabe, s, Angabenstufe.Entfaellt) is not null)]);
        })]);
    }

    private static IResult Unbekannt(string vorlage) =>
        Results.Problem(title: "Vorlage nicht gefunden", detail: $"Die Vorlage „{vorlage}“ gibt es nicht.", statusCode: StatusCodes.Status404NotFound);
}
