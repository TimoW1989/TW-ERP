using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Prüft am Entwurf, ob eine zweite Person freigeben muss und ob ihre Freigabe noch gilt. Die Preisgrenze liest er unabhängig vom Recht des angemeldeten Benutzers, denn sie muss auch für den Vertrieb
/// sperren; heraus kommt sie nur für den, der sie sehen darf. Alle anderen erfahren von ihr erst am gesicherten Stand und ohne Einzelheit, denn jeder gesicherte Preis steht im Protokoll; beim
/// Rechnen hängt nichts von ihr ab.
/// </summary>
internal sealed class Freigabedienst(IServiceProvider dienste, IBerechtigungen rechte, IAktuellerBenutzer benutzer)
{
    public const string NichtSelbst = "Sie haben an diesem Angebot mitgearbeitet. Freigeben muss eine andere Person.";

    private readonly Dictionary<(int, int), KalkulationInfo?> _kalkulationen = [];

    private async Task<KalkulationInfo?> KalkulationAsync(int nummer, int version, CancellationToken ct)
    {
        if (!_kalkulationen.TryGetValue((nummer, version), out var info))
        {
            _kalkulationen[(nummer, version)] = info = dienste.GetService<IKalkulationAuskunft>() is { } auskunft ? await auskunft.LesenAsync(nummer, version, ct) : null;
        }
        return info;
    }

    /// <summary>Alles, wonach sich die Freigabe richtet, zum jetzigen Stand. Alternativen und Wunschpositionen gehören dazu: Auch sie kann der Kunde bestellen.</summary>
    public async Task<Freigabefall> FallAsync(AngebotEintrag a, CancellationToken ct)
    {
        List<Freigabezeile> zeilen = [];
        foreach (var p in a.Geordnet)
        {
            var k = p is { Art: Angebotspositionsart.Kalkulation, Kalkulation: { } nummer, Kalkulationsversion: { } version } ? await KalkulationAsync(nummer, version, ct) : null;
            foreach (var z in a.Zeilen(p))
            {
                if (z.Preis is not { } preis)
                {
                    continue;
                }
                // Wie der Preis selbst auf Cent zur Preiseinheit des Angebots; sonst schlüge schon die Rundung an.
                // In fremder Währung lässt sich weder die Grenze noch der kalkulierte Preis vergleichen; dann entscheidet immer eine zweite Person. Entwürfe aus v2026.12.30 tragen dort noch die Euro-Zahl als Ausgangspreis.
                var ausgang = p.Kalkulation is null || Angebotsdienst.InEuro(a) ? z.Ausgangspreis : null;
                var grenze = Angebotsdienst.InEuro(a) && k?.Staffel.FirstOrDefault(s => s.Menge == z.Menge)?.Preisgrenze is { } g ? Preisrechnung.Ausgang(g / k.Preiseinheit, z.Preiseinheit) : (decimal?)null;
                zeilen.Add(new(p.Id, p.Nummer, z.Menge, z.Einheit, z.Preiseinheit, preis, z.Wert ?? 0m, ausgang, grenze, p.Art == Angebotspositionsart.Kalkulation && grenze is null && (ausgang is not null || !Angebotsdienst.InEuro(a))));
            }
        }
        var kunde = a.Partner is { } partner && dienste.GetService<IKundenAuskunft>() is { } kunden ? await kunden.LesenAsync(partner, ct) : null;
        return new(a.Angebotswert, Math.Max(a.Angebotswert, a.Hoechstwert()), zeilen, a.GueltigBis.DayNumber - a.Angebotsdatum.DayNumber, a.Partner,
            Angebotsdienst.Zahlungsbedingungen(kunde) is { Count: > 0 } laut && !laut.Contains(a.Zahlungsbedingung ?? "") ? a.Zahlungsbedingung ?? "" : null, Angebotsdienst.InEuro(a) ? null : a.Waehrung);
    }

    /// <summary>Stand für die Ausgabe; nur ein Entwurf wird geprüft, danach steht fest, wer freigegeben hat.</summary>
    /// <param name="vorschau">Gerechnet, nicht gesichert.</param>
    public async Task<Freigabeausgabe> StandAsync(AngebotEintrag a, EinstellungEintrag einstellung, bool vorschau, CancellationToken ct)
    {
        IReadOnlyList<string> texte = [], geaendert = [];
        bool sperrt = false, spaeter = false;
        if (a.Status == Angebotsstatus.Entwurf)
        {
            var grenze = await rechte.HatAsync(KalkulationFeldrechte.Preisgrenze, ct);
            (var gruende, geaendert, sperrt) = await PruefeAsync(a, einstellung, ct, ohnePreisgrenze: vorschau && !grenze);
            texte = grenze ? [.. gruende.SelectMany(g => g.Preisgrenzen.Count > 0 ? g.Preisgrenzen.Select(Preisgrenztext) : [g.Text])]
                // Wer entscheidet, muss alle Gründe kennen, auch ohne die Grenze selbst.
                : await rechte.HatAsync(AngebotBerechtigungen.Freigeben, ct) ? [.. gruende.Select(g => g.Text)] : Freigaberegel.Neutral(gruende);
            // Hängt nur daran, dass ein Preis unter dem kalkulierten liegt, nicht an der Grenze.
            spaeter = vorschau && !grenze && !sperrt && a.Positionen.Any(p => p.Art == Angebotspositionsart.Kalkulation && a.Zeilen(p).Any(z => z.Preis < z.Ausgangspreis || (z.Preis is not null && z.Ausgangspreis is null)));
        }
        var offen = a is { Status: Angebotsstatus.Entwurf, Freigabe: Freigabestatus.Angefordert };
        var darf = offen && await rechte.HatAsync(AngebotBerechtigungen.Freigeben, ct);
        var selbst = Mitgearbeitet(a, einstellung);
        var niemand = offen && (selbst || !darf) && einstellung.VierAugen && dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis
            && (await Freigeber.LesenAsync(verzeichnis, ct)).All(p => Freigaberegel.Mitgearbeitet(p.Anmeldename, a.Bearbeiter, a.FreigabeAngefordertVon));
        var hindernis = niemand ? Freigeber.Niemand : darf && selbst ? NichtSelbst : null;
        return new(texte, sperrt, a.Freigabe, geaendert, a.FreigabeAngefordertVon, a.FreigabeAngefordertAm, a.FreigabeBitte, a.FreigabeVon, a.FreigabeAm, a.FreigabeText, darf && hindernis is null, hindernis, spaeter);
    }

    private static string Preisgrenztext(Freigabezeile z)
    {
        var ort = $"Position {z.Nummer}, {Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)}";
        var je = z.Preiseinheit == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $" je {z.Preiseinheit}");
        return z.Preisgrenze is { } g ? $"{ort}: {Angebotstext.Betrag(z.Preis)}\u00a0€{je} unter der Preisgrenze {Angebotstext.Betrag(g)}\u00a0€"
            : z.Ausgangspreis is null ? $"{ort}: Kalkuliert ist in EUR; die Preisgrenze lässt sich mit einem Preis in anderer Währung nicht vergleichen" : $"{ort}: Die Preisgrenze ist nicht lesbar, der Preis liegt unter dem kalkulierten";
    }

    /// <summary>Gründe, was seit der Freigabe schlechter geworden ist, und ob das Ausgeben gesperrt ist.</summary>
    /// <param name="ohnePreisgrenze">Als gäbe es sie nicht: für Antworten, die nirgends vermerkt sind.</param>
    public async Task<(IReadOnlyList<Freigabegrund> Gruende, IReadOnlyList<string> Verschlechtert, bool Sperrt)> PruefeAsync(AngebotEintrag a, EinstellungEintrag einstellung, CancellationToken ct, bool ohnePreisgrenze = false)
    {
        var fall = await FallAsync(a, ct);
        var erteilt = a.Freigabe == Freigabestatus.Erteilt ? Angebotsjson.Lies<Freigabefall>(a.Freigabestand) : null;
        if (ohnePreisgrenze)
        {
            (fall, erteilt) = (fall.OhnePreisgrenze(), erteilt?.OhnePreisgrenze());
        }
        var gruende = Freigaberegel.Gruende(fall, einstellung.Grenzen);
        var schlechter = gruende.Count > 0 && erteilt is not null ? Freigaberegel.Verschlechtert(erteilt, fall, einstellung.Grenzen) : [];
        return (gruende, schlechter, gruende.Count > 0 && (erteilt is null || schlechter.Count > 0));
    }

    /// <summary>
    /// Nach jeder Änderung am Entwurf: Wer geändert hat, gibt nicht mehr frei; eine Freigabe, die nicht mehr passt, und eine Bitte, die sich erledigt hat, fallen weg.
    /// </summary>
    public async Task NachAenderungAsync(AngebotDbContext db, AngebotEintrag a, EinstellungEintrag einstellung, CancellationToken ct)
    {
        if (a.Status != Angebotsstatus.Entwurf)
        {
            return;
        }
        Bearbeitet(a);
        var (gruende, schlechter, sperrt) = await PruefeAsync(a, einstellung, ct);
        if (sperrt && db.ChangeTracker.Entries<MengenzeileEintrag>().Any(z => z.State == EntityState.Added || z.Property(x => x.Preis).IsModified))
        {
            // Wer die Grenze durch Probieren sucht, hinterlässt hier jeden Versuch. Auch aus anderen Gründen: Stünde der Eintrag nur unter der Preisgrenze da, verriete er sie.
            Aenderungsprotokoll.Hinweis(db, AngebotEintrag.Art, a.Kennung, $"Freigabe nötig: {string.Join("; ", Freigaberegel.Neutral(gruende))}.");
        }
        if (a.Freigabe is Freigabestatus.Keine or Freigabestatus.Abgelehnt)
        {
            return;
        }
        if (gruende.Count == 0 && a.Freigabe == Freigabestatus.Angefordert)
        {
            a.Freigabe = Freigabestatus.Keine;
            Aenderungsprotokoll.Hinweis(db, AngebotEintrag.Art, a.Kennung, "Freigabe nicht mehr nötig: Das Angebot liegt jetzt in den Grenzen.");
        }
        else if (schlechter.Count > 0)
        {
            Aenderungsprotokoll.Hinweis(db, AngebotEintrag.Art, a.Kennung, $"Die Freigabe von {a.FreigabeVon} gilt nicht mehr: {string.Join("; ", schlechter)}.");
            (a.Freigabe, a.Freigabestand, a.FreigabeVon, a.FreigabeAm, a.FreigabeText) = (Freigabestatus.Keine, null, null, null, null);
        }
    }

    /// <summary>Merkt sich den angemeldeten Benutzer als Bearbeiter.</summary>
    public void Bearbeitet(AngebotEintrag a)
    {
        if (!a.Bearbeiter.Contains(benutzer.Name))
        {
            a.Bearbeiter = [.. a.Bearbeiter, benutzer.Name];
        }
    }

    public bool Mitgearbeitet(AngebotEintrag a, EinstellungEintrag einstellung) => einstellung.VierAugen && Freigaberegel.Mitgearbeitet(benutzer.Name, a.Bearbeiter, a.FreigabeAngefordertVon);
}

/// <summary>Freigabe durch eine zweite Person unter <c>/api/angebot/angebote/{id}/freigabe</c>.</summary>
internal static class FreigabeEndpunkte
{
    private const string Was = AngebotEintrag.Art;

    public static void MapFreigabe(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/angebote/{id:guid}/freigabe");
        g.MapPost("/anfordern", Anfordern).Berechtigung(AngebotBerechtigungen.Ausgeben);
        g.MapPost("/entscheiden", Entscheiden).Berechtigung(AngebotBerechtigungen.Freigeben);
    }

    /// <summary>Legt das fertige Angebot der zweiten Person vor. Ändern lässt es sich weiter; entschieden wird immer über den Stand, den sie gerade sieht.</summary>
    private static async Task<IResult> Anfordern(Guid id, Versionseingabe e, AngebotDbContext db, IAktuellerBenutzer benutzer, Angebotsdienst dienst, Freigabedienst freigabe, CancellationToken ct)
    {
        var a = await AngebotEndpunkte.LadeAsync(db, id, ct);
        if (AngebotEndpunkte.Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        if (Angebotsregeln.Leer(e.Grund)?.Length > Angebotsregeln.GrundMaxLaenge)
        {
            return Antworten.Ungueltig(Was, "grund", $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.");
        }
        if (await dienst.FehlendesAsync(a!, Angebotsdienst.Heute(), ct) is { Count: > 0 } fehlend)
        {
            return Results.Problem(title: "Angebot noch nicht vollständig", detail: string.Join(" ", fehlend), statusCode: StatusCodes.Status400BadRequest);
        }
        var (gruende, _, sperrt) = await freigabe.PruefeAsync(a!, await dienst.EinstellungAsync(ct), ct);
        if (!sperrt)
        {
            return Antworten.InVerwendung(Was, gruende.Count == 0 ? "Das Angebot liegt in den Grenzen und lässt sich gleich ausgeben." : "Das Angebot ist schon freigegeben und lässt sich ausgeben.", "braucht keine Freigabe");
        }
        if (a!.Freigabe == Freigabestatus.Angefordert)
        {
            return Antworten.InVerwendung(Was, "Die Freigabe ist schon angefordert.", "wartet auf die Freigabe");
        }
        (a.Freigabe, a.FreigabeAngefordertVon, a.FreigabeAngefordertVonId, a.FreigabeAngefordertAm, a.FreigabeBitte) = (Freigabestatus.Angefordert, dienst.Benutzername, benutzer.Id, DateTimeOffset.UtcNow, Angebotsregeln.Leer(e.Grund));
        (a.Freigabestand, a.FreigabeVon, a.FreigabeAm, a.FreigabeText) = (null, null, null, null);
        Aenderungsprotokoll.Hinweis(db, Was, a.Kennung, $"Freigabe angefordert: {string.Join("; ", Freigaberegel.Neutral(gruende))}.");
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    private static async Task<IResult> Entscheiden(Guid id, Freigabeentscheidung e, AngebotDbContext db, Angebotsdienst dienst, Freigabedienst freigabe, CancellationToken ct)
    {
        var a = await AngebotEndpunkte.LadeAsync(db, id, ct);
        if (AngebotEndpunkte.Unveraenderlich(a, id, e.Version) is { } problem)
        {
            return problem;
        }
        if (a!.Freigabe != Freigabestatus.Angefordert)
        {
            return Antworten.InVerwendung(Was, "Zu diesem Angebot ist keine Freigabe angefordert.", "wartet nicht auf eine Freigabe");
        }
        var einstellung = await dienst.EinstellungAsync(ct);
        if (freigabe.Mitgearbeitet(a, einstellung))
        {
            return Results.Problem(title: "Nicht freigegeben", detail: Freigabedienst.NichtSelbst, statusCode: StatusCodes.Status403Forbidden);
        }
        var text = Angebotsregeln.Leer(e.Grund);
        if (e.Freigeben is null || text?.Length > Angebotsregeln.GrundMaxLaenge || (e.Freigeben == false && text is null))
        {
            return e.Freigeben is null ? Antworten.Ungueltig(Was, "freigeben", "Bitte freigeben oder ablehnen.") : Antworten.Ungueltig(Was, "grund", text is null ? "Bitte sagen, was sich ändern muss." : $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.");
        }
        var ja = e.Freigeben.Value;
        (a.Freigabe, a.FreigabeVon, a.FreigabeAm, a.FreigabeText) = (ja ? Freigabestatus.Erteilt : Freigabestatus.Abgelehnt, dienst.Benutzername, DateTimeOffset.UtcNow, text);
        a.Freigabestand = ja ? Angebotsjson.Schreibe(await freigabe.FallAsync(a, ct)) : null;
        return await FertigAsync(db, a, e.Version, dienst, ct);
    }

    private static async Task<IResult> FertigAsync(AngebotDbContext db, AngebotEintrag a, int gelesen, Angebotsdienst dienst, CancellationToken ct)
    {
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, gelesen);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(await dienst.AusgabeAsync(a, ct));
    }
}
