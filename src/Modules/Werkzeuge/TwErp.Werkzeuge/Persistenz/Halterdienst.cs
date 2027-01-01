using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;
using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Persistenz;

/// <summary>
/// Zusammenbauen, Messen, Einsetzen, Entladen und Melden an gekennzeichneten Haltern. Bestand, Halter und Verlauf ändern sich in einer Transaktion. Gesperrt wird immer in derselben Reihenfolge: Schlüssel, Halter, Magazin, Komponenten, Lagerorte.
/// </summary>
internal sealed class Halterdienst(WerkzeugeDbContext db, Werkzeugdienst dienst, INummernkreise nummern, IBerechtigungen rechte, IServiceProvider dienste)
{
    public const string Was = "Halter";
    private const string Bewegungswort = "Buchung";
    private const int VerlaufMax = 50;
    private const decimal RestMax = 999_999m;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    // ---- Bewegungen ----

    public async Task<(IResult? Problem, string Kennzeichen)> MontierenAsync(Montageeingabe e, CancellationToken ct)
    {
        var vergeben = Werkzeugregeln.Leer(e.Kennzeichen) is null;
        if (!vergeben && Halterregeln.Kennzeichen(e.Kennzeichen) is null)
        {
            return (Antworten.Ungueltig(Was, "kennzeichen", "Großbuchstaben, Ziffern und Bindestrich, mindestens eine Ziffer, höchstens 20 Zeichen."), "");
        }
        if (Messfehler(e.LaengeMm, e.RadiusMm, e.Rest) is { Count: > 0 } falsch)
        {
            return (Antworten.Ungueltig(Was, falsch), "");
        }
        if (vergeben && e.Schluessel is { } da && await db.Exemplarbewegungen.AsNoTracking().Where(b => b.Schluessel == da).Join(db.Exemplare, b => b.ExemplarId, x => x.Id, (b, x) => x.Kennzeichen).FirstOrDefaultAsync(ct) is { } schon)
        {
            return (null, schon);
        }
        var kennzeichen = vergeben ? await KennzeichenAsync(ct) : Halterregeln.Kennzeichen(e.Kennzeichen)!;
        return await BewegenAsync(kennzeichen, e.Schluessel, e.Version, Exemplarbewegungsart.Montiert, e.Bezug, vergeben ? Fund.Vergeben : Fund.Anlegen, async (h, b) =>
        {
            if (h.Zustand != Exemplarzustand.Zerlegt)
            {
                return Antworten.InVerwendung(Was, $"In {h.Kennzeichen} steckt noch {h.Komplettwerkzeug}. Bitte zuerst zerlegen.", "ist nicht leer");
            }
            var nummer = Werkzeugregeln.Leer(e.Komplettwerkzeug)?.ToUpperInvariant();
            if (await db.Komplettwerkzeuge.AsNoTracking().Include(t => t.Stueckliste).FirstOrDefaultAsync(t => t.Nummer == nummer, ct) is not { } typ)
            {
                return Antworten.Ungueltig(Was, "komplettwerkzeug", nummer is null ? "Bitte das Komplettwerkzeug wählen." : $"Das Komplettwerkzeug {nummer} gibt es nicht.");
            }
            if (typ.Gesperrt)
            {
                return Antworten.InVerwendung("Komplettwerkzeug", $"{typ.Nummer} ist gesperrt und wird nicht mehr zusammengebaut.", "ist gesperrt");
            }
            if (!e.Bestaetigt && await AbweichungAsync(e.LaengeMm, e.RadiusMm, e.Rest, typ, ct) is { } abweichung)
            {
                return abweichung;
            }
            var bedarf = typ.Stueckliste.OrderBy(z => z.Reihenfolge).GroupBy(z => z.KomponenteId).Select((g, i) => new ExemplarteilEintrag { Id = Guid.CreateVersion7(), ExemplarId = h.Id, KomponenteId = g.Key, Menge = g.Sum(z => z.Menge), Reihenfolge = i + 1 }).ToList();
            var (problem, neueSchneide) = await EntnehmenAsync(bedarf, e.Teile, e.LagerortId, b, ct);
            if (problem is not null)
            {
                return problem;
            }
            foreach (var teil in bedarf)
            {
                h.Teile.Add(teil);
                db.Entry(teil).State = EntityState.Added;
            }
            (h.Zustand, h.KomplettwerkzeugId, h.Komplettwerkzeug, h.LagerortId) = (Exemplarzustand.Bereit, typ.Id, typ.Nummer, e.LagerortId);
            Messen(h, e.LaengeMm, e.RadiusMm, e.Messquelle);
            // Nur was gerade neu aus dem Schrank kommt, hat sicher den vollen Stand.
            Reststand(h, e.Rest ?? (neueSchneide ? typ.Standgroesse ?? (await dienst.KlasseAsync(typ.Klasse, ct)).Standgroesse : null));
            return null;
        }, ct);
    }

    public Task<(IResult? Problem, string Kennzeichen)> MessenAsync(string kennzeichen, Messeingabe e, CancellationToken ct) =>
        BewegenAsync(kennzeichen, e.Schluessel, e.Version, Exemplarbewegungsart.Gemessen, null, Fund.Muss, async (h, _) =>
        {
            if (Messfehler(e.LaengeMm, e.RadiusMm, e.Rest) is { Count: > 0 } falsch)
            {
                return Antworten.Ungueltig(Was, falsch);
            }
            if (h.Zustand is not (Exemplarzustand.Bereit or Exemplarzustand.InMaschine))
            {
                return NichtBrauchbar(h);
            }
            if (!e.Bestaetigt && await AbweichungAsync(e.LaengeMm, e.RadiusMm, e.Rest == h.Rest ? null : e.Rest, await TypAsync(h, ct), ct) is { } abweichung)
            {
                return abweichung;
            }
            if ((h.LaengeMm, h.RadiusMm) != (e.LaengeMm, e.RadiusMm))
            {
                Messen(h, e.LaengeMm, e.RadiusMm, e.Messquelle);
            }
            if (h.Rest != e.Rest)
            {
                Reststand(h, e.Rest);
            }
            return null;
        }, ct);

    public Task<(IResult? Problem, string Kennzeichen)> LadenAsync(string kennzeichen, Ladeeingabe e, CancellationToken ct) =>
        BewegenAsync(kennzeichen, e.Schluessel, e.Version, Exemplarbewegungsart.Eingesetzt, e.Bezug, Fund.Muss, async (h, _) =>
        {
            if (Werkzeugregeln.Leer(e.Arbeitsplatz) is not { Length: <= 20 } arbeitsplatz)
            {
                return Antworten.Ungueltig(Was, "arbeitsplatz", "Bitte die Maschine wählen.");
            }
            if (e.Platz is not { } platz)
            {
                return Antworten.Ungueltig(Was, "platz", "Bitte den Platz antippen.");
            }
            if (Werkzeugregeln.Leer(e.StattFuer)?.Length > 100 || Werkzeugregeln.Leer(e.Statt)?.Length > Werkzeugregeln.NummerMaxLaenge)
            {
                return Antworten.Ungueltig(Was, "statt", "Diese Angabe ist zu lang.");
            }
            if (h.Zustand is not (Exemplarzustand.Bereit or Exemplarzustand.InMaschine))
            {
                return NichtBrauchbar(h);
            }
            if ((await TypAsync(h, ct)).Gesperrt)
            {
                return Antworten.InVerwendung("Komplettwerkzeug", $"{h.Komplettwerkzeug} ist gesperrt und wird nicht mehr eingesetzt.", "ist gesperrt");
            }
            if ((h.Arbeitsplatz, h.Platz) == (arbeitsplatz, platz))
            {
                return Antworten.Ungueltig(Was, "platz", "Dort steckt es schon.");
            }
            await db.MagazineSperrenAsync([h.Arbeitsplatz, arbeitsplatz], ct);
            if (await PlatzfehlerAsync(arbeitsplatz, platz, h.Id, ct) is { } belegt)
            {
                return belegt;
            }
            h.Fest = h.Fest && h.Arbeitsplatz == arbeitsplatz;
            (h.Zustand, h.LagerortId, h.Arbeitsplatz, h.Platz, h.Eingetragen) = (Exemplarzustand.InMaschine, null, arbeitsplatz, platz, e.Eingetragen);
            var statt = Werkzeugregeln.Leer(e.Statt)?.ToUpperInvariant();
            var abweichend = statt is not null && statt != h.Komplettwerkzeug && Werkzeugregeln.Leer(e.StattFuer) is not null;
            (h.Statt, h.StattFuer, h.StattGeklaert) = abweichend ? (statt, e.StattFuer!.Trim(), false) : (null, null, false);
            return null;
        }, ct);

    public Task<(IResult? Problem, string Kennzeichen)> EintragenAsync(string kennzeichen, Bestaetigung e, CancellationToken ct) =>
        BewegenAsync(kennzeichen, e.Schluessel, e.Version, Exemplarbewegungsart.Eingetragen, null, Fund.Muss, (h, _) =>
        {
            if (h.Zustand != Exemplarzustand.InMaschine)
            {
                return Task.FromResult<IResult?>(Antworten.InVerwendung(Was, "Es steckt in keiner Maschine.", "nicht möglich"));
            }
            h.Eingetragen = true;
            return Task.FromResult<IResult?>(null);
        }, ct);

    public Task<(IResult? Problem, string Kennzeichen)> EntladenAsync(string kennzeichen, Entladeeingabe e, CancellationToken ct) =>
        BewegenAsync(kennzeichen, e.Schluessel, e.Version, e.Ziel == Entladeziel.Bereit ? Exemplarbewegungsart.Entladen : Exemplarbewegungsart.Zerlegt, e.Bezug, Fund.Muss, async (h, b) =>
        {
            if (e.Ziel is not { } ziel || !Enum.IsDefined(ziel))
            {
                return Antworten.Ungueltig(Was, "ziel", "Bitte antippen, wohin das Werkzeug geht.");
            }
            if (h.Zustand == Exemplarzustand.Zerlegt)
            {
                return NichtBrauchbar(h);
            }
            await db.MagazineSperrenAsync([h.Arbeitsplatz], ct);
            if (ziel == Entladeziel.Bereit)
            {
                if (h.Zustand == Exemplarzustand.Verschlissen)
                {
                    return NichtBrauchbar(h);
                }
                if (await OrtfehlerAsync(e.LagerortId, h.LagerortId, ct) is { } falsch)
                {
                    return falsch;
                }
                Leeren(h);
                (h.Zustand, h.LagerortId) = (Exemplarzustand.Bereit, e.LagerortId);
                return null;
            }
            if (await ZurueckgebenAsync(h, ziel, e, b, ct) is { } problem)
            {
                return problem;
            }
            foreach (var teil in h.Teile.ToList())
            {
                db.Remove(teil);
            }
            Leeren(h);
            (h.Zustand, h.KomplettwerkzeugId, h.Komplettwerkzeug, h.LagerortId) = (Exemplarzustand.Zerlegt, null, null, null);
            (h.LaengeMm, h.RadiusMm, h.GemessenAm, h.Messquelle, h.Rest, h.RestAm) = (null, null, null, null, null, null);
            return null;
        }, ct);

    /// <summary>Wer am Maschinen-PC den Platz antippt, hat keine Karte in der Hand: Was dort gerade läuft, trägt den Verbrauch.</summary>
    public async Task<(IResult? Problem, string Kennzeichen)> MeldenAsync(string kennzeichen, Meldeeingabe e, CancellationToken ct)
    {
        var bezug = e.Bezug ?? (await db.Exemplare.AsNoTracking().Where(h => h.Kennzeichen == kennzeichen).Select(h => h.Arbeitsplatz).FirstOrDefaultAsync(ct) is { } maschine ? await LaufenderAsync(maschine, ct) : null);
        return await BewegenAsync(kennzeichen, e.Schluessel, e.Version, e.Grund ?? default, bezug, Fund.Muss, async (h, b) =>
        {
            if (e.Grund is not (Exemplarbewegungsart.Bruch or Exemplarbewegungsart.Verschlissen or Exemplarbewegungsart.SchneideGedreht or Exemplarbewegungsart.PlatteGewechselt))
            {
                return Antworten.Ungueltig(Was, "grund", "Bitte antippen, was passiert ist.");
            }
            var grund = e.Grund.Value;
            var ausgefallen = grund is Exemplarbewegungsart.Bruch or Exemplarbewegungsart.Verschlissen;
            if (h.Zustand == Exemplarzustand.Zerlegt || (ausgefallen && h.Zustand == Exemplarzustand.Verschlissen))
            {
                return NichtBrauchbar(h);
            }
            var typ = await TypAsync(h, ct);
            return ausgefallen ? await VerbrauchtAsync(h, typ, grund, b, ct) : await WechselnAsync(h, typ, grund, e, b, ct);
        }, ct);
    }

    /// <summary>Der Arbeitsgang, der an der Maschine läuft; bei mehreren wird nicht geraten.</summary>
    private async Task<Bezugseingabe?> LaufenderAsync(string maschine, CancellationToken ct)
    {
        List<Objektbezug> laufend = [];
        foreach (var quelle in dienste.GetServices<IRuestauftraege>())
        {
            laufend.AddRange((await quelle.WartendeAsync(maschine, 2, ct)).Where(a => a.Laeuft).Select(a => a.Bezug));
        }
        return laufend is [{ } einer] ? new(einer.Modul, einer.Objektart, einer.Schluessel, TrotzEnde: true) : null;
    }

    private async Task<IResult?> VerbrauchtAsync(ExemplarEintrag h, KomplettwerkzeugEintrag typ, Exemplarbewegungsart grund, ExemplarbewegungEintrag b, CancellationToken ct)
    {
        var (komponenten, bestand) = await SperrenAsync([.. h.Teile.Select(t => t.KomponenteId)], ct);
        foreach (var teil in h.Teile.ToList())
        {
            var k = komponenten[teil.KomponenteId];
            if (!Halterregeln.Schneidet((await dienst.KlasseAsync(k.Klasse, ct)).Art))
            {
                continue;
            }
            // Beim Zusammenbauen ist das Teil schon als verbraucht gebucht; die Meldung hält fest, wann und wofür es ausgefallen ist.
            dienst.Eintragen(k, bestand[k.Id], grund == Exemplarbewegungsart.Bruch ? Buchungsart.Bruch : Buchungsart.Verschleiss, new(null, null, teil.Menge), Guid.CreateVersion7(), 0, 0, null, Bezug(b), null, b.Id);
            if (grund == Exemplarbewegungsart.Bruch)
            {
                h.Teile.Remove(teil);
                db.Remove(teil);
            }
        }
        h.Zustand = Exemplarzustand.Verschlissen;
        Reststand(h, 0);
        db.Veroeffentlichen(new ExemplarVerschlissen(h.Kennzeichen, typ.Nummer, grund == Exemplarbewegungsart.Bruch, h.Arbeitsplatz, h.Platz, b.BezugModul is null ? null : new Objektbezug(b.BezugModul, b.BezugObjektart!, b.BezugSchluessel!)));
        return null;
    }

    /// <summary>Schneide gedreht oder Platte gewechselt: Das Werkzeug bleibt montiert und fängt neu an, auch wenn es gerade als verbraucht gemeldet war.</summary>
    private async Task<IResult?> WechselnAsync(ExemplarEintrag h, KomplettwerkzeugEintrag typ, Exemplarbewegungsart grund, Meldeeingabe e, ExemplarbewegungEintrag b, CancellationToken ct)
    {
        var platten = await WechselbarAsync(h, typ, ct);
        var montiert = platten.All(p => h.Teile.Exists(t => t.KomponenteId == p.KomponenteId));
        if (platten.Count == 0 || (grund == Exemplarbewegungsart.SchneideGedreht && !montiert))
        {
            return Antworten.InVerwendung(Was, platten.Count == 0 ? "An diesem Werkzeug lässt sich keine Schneide wechseln. Bitte entladen und neu zusammenbauen." : "Die Platte ist gebrochen. Bitte „Platte gewechselt“ antippen.", "nicht möglich");
        }
        var neueSchneide = true;
        if (grund == Exemplarbewegungsart.PlatteGewechselt)
        {
            (var problem, neueSchneide) = await EntnehmenAsync(platten, e.Teile, null, b, ct);
            if (problem is not null)
            {
                return problem;
            }
            foreach (var p in platten.Where(p => !h.Teile.Exists(t => t.KomponenteId == p.KomponenteId)))
            {
                h.Teile.Add(p);
                db.Entry(p).State = EntityState.Added;
            }
            // Beim Bruch ist jede Schneide heraus, auch die, die sich am montierten Werkzeug nicht wechseln lässt.
            if (!montiert && await FehlendeSchneideAsync(h, typ, ct) is { } fehlt)
            {
                return Antworten.InVerwendung(Was, $"Nach dem Bruch fehlt auch {fehlt}. Bitte entladen und neu zusammenbauen.", "nicht möglich");
            }
        }
        h.Zustand = h.Platz is null ? Exemplarzustand.Bereit : Exemplarzustand.InMaschine;
        // Wie beim Zusammenbauen: Eine gebrauchte oder schon entnommene Platte hat keinen sicheren Stand.
        Reststand(h, neueSchneide ? typ.Standgroesse ?? (await dienst.KlasseAsync(typ.Klasse, ct)).Standgroesse : null);
        return null;
    }

    /// <summary>Nimmt die letzte Bewegung zurück: Halter und Bestand stehen danach wie davor. Eigene von heute darf jeder, der rüstet; alles andere, wer den Bestand korrigieren darf.</summary>
    public Task<(IResult? Problem, string Kennzeichen)> ZuruecknehmenAsync(string kennzeichen, Halterruecknahme e, CancellationToken ct) =>
        BewegenAsync(kennzeichen, e.Schluessel, null, Exemplarbewegungsart.Zurueckgenommen, null, Fund.Muss, async (h, neu) =>
        {
            if (await LetzteAsync(h.Id, ct) is not { } b || b.Id != e.Bewegung)
            {
                return Antworten.InVerwendung(Bewegungswort, "Es geht nur für die letzte Buchung, und die ist eine andere. Bitte neu laden.", "hat sich geändert");
            }
            if (!Selbst(b) && !await rechte.HatAsync(WerkzeugeBerechtigungen.BestandKorrigieren, ct))
            {
                return Endpunktschutz.KeineBerechtigung(dienste, WerkzeugeBerechtigungen.BestandKorrigieren, "Zurücknehmen geht nur für eigene Buchungen von heute. Alles andere macht der Meister oder Werkzeugverwalter.");
            }
            var vorher = JsonSerializer.Deserialize<Halterstand>(b.Vorher, Json)!;
            await db.MagazineSperrenAsync([h.Arbeitsplatz, vorher.Arbeitsplatz], ct);
            if (vorher is { Arbeitsplatz: { } arbeitsplatz, Platz: { } platz } && await PlatzfehlerAsync(arbeitsplatz, platz, h.Id, ct) is { } belegt)
            {
                return belegt;
            }
            if (await GegenbuchenAsync(b, neu, vorher.LagerortId, ct) is { } problem)
            {
                return problem;
            }
            Wiederherstellen(h, vorher);
            (neu.StornoZuId, neu.BezugModul, neu.BezugObjektart, neu.BezugSchluessel) = (b.Id, b.BezugModul, b.BezugObjektart, b.BezugSchluessel);
            return null;
        }, ct);

    private async Task<IResult?> GegenbuchenAsync(ExemplarbewegungEintrag b, ExemplarbewegungEintrag neu, Guid? lagerort, CancellationToken ct)
    {
        var buchungen = await db.Buchungen.AsNoTracking().Where(x => x.ExemplarbewegungId == b.Id).OrderBy(x => x.Id).ToListAsync(ct);
        var (komponenten, bestand) = await SperrenAsync([.. buchungen.Select(x => x.KomponenteId)], ct);
        var gesperrt = await dienst.OrteFesthaltenAsync([.. buchungen.SelectMany(x => new[] { x.VonLagerortId, x.NachLagerortId }).Append(lagerort).OfType<Guid>().Distinct()], ct);
        if (lagerort is { } ort && gesperrt[ort])
        {
            return Antworten.InVerwendung(Bewegungswort, "Der Platz, an dem es lag, ist inzwischen gesperrt.", "nicht möglich");
        }
        if ((await dienst.GezaehltAsync(buchungen, ct)).Count > 0)
        {
            return Antworten.InVerwendung(Bewegungswort, "Im Schrank ist inzwischen gezählt worden, der gezählte Bestand gilt.", "nicht möglich");
        }
        foreach (var x in buchungen)
        {
            var k = komponenten[x.KomponenteId];
            var zurueck = new Bewegung(Werkzeugdienst.Platz(x.VonLagerortId, x.VonZustand), Werkzeugdienst.Platz(x.NachLagerortId, x.NachZustand), x.Menge).Umgekehrt;
            if (zurueck.Von is { } aus && (Werkzeugdienst.Am(bestand[k.Id], aus)?.Menge ?? 0) < zurueck.Menge)
            {
                return Antworten.InVerwendung(Bewegungswort, $"{k.Nummer} liegt nicht mehr dort. Bitte zuerst die spätere Buchung zurücknehmen oder zählen.", "nicht möglich");
            }
            if (zurueck.Nach is { } hin && gesperrt[hin.Lagerort])
            {
                return Antworten.InVerwendung(Bewegungswort, $"Der Platz von {k.Nummer} ist inzwischen gesperrt.", "nicht möglich");
            }
            dienst.Eintragen(k, bestand[k.Id], x.Art, zurueck, Guid.CreateVersion7(), -x.Verbrauch, 0, null, Werkzeugdienst.Bezug(x.BezugModul, x.BezugObjektart, x.BezugSchluessel), x.Id, neu.Id);
        }
        return null;
    }

    public async Task<IResult?> FestAsync(string kennzeichen, bool fest, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        if (await db.HalterSperrenAsync(kennzeichen, ct) is not { } h)
        {
            return Antworten.NichtGefunden(Was, kennzeichen);
        }
        if (h.Platz is null)
        {
            return Antworten.InVerwendung(Was, "Es steckt in keiner Maschine.", "nicht möglich");
        }
        if (h.Fest != fest)
        {
            h.Fest = fest;
            Antworten.NaechsteVersion(db, h, h.Version);
            if (await Antworten.SichernAsync(db, Was, ct) is { } problem)
            {
                return problem;
            }
        }
        await transaktion.CommitAsync(ct);
        return null;
    }

    // ---- Ablauf ----

    private enum Fund
    {
        /// <summary>Der Halter muss bekannt sein.</summary>
        Muss,

        /// <summary>Ein unbekannter wird angelegt.</summary>
        Anlegen,

        /// <summary>Das Kennzeichen ist gerade vergeben; noch einmal gesendet gilt der Halter vom ersten Mal.</summary>
        Vergeben,
    }

    /// <summary>Sperrt den Halter, führt aus und hängt die Bewegung mit dem Stand davor an. Dieselbe Bewegung noch einmal gesendet ändert nichts und gilt als gelungen.</summary>
    private async Task<(IResult? Problem, string Kennzeichen)> BewegenAsync(string kennzeichen, Guid? schluessel, int? version, Exemplarbewegungsart art, Bezugseingabe? bezug, Fund fund, Func<ExemplarEintrag, ExemplarbewegungEintrag, Task<IResult?>> tun, CancellationToken ct)
    {
        if (schluessel is not { } einmal || einmal == Guid.Empty)
        {
            return (Antworten.Ungueltig(Bewegungswort, "schluessel", "Der Schlüssel der Buchung fehlt."), kennzeichen);
        }
        if (Werkzeugdienst.Bezugsfehler(bezug) is { } unvollstaendig)
        {
            return (unvollstaendig, kennzeichen);
        }
        // Entladen wird meist erst nach dem Ende, und Verbrauch kommt dabei nicht dazu: Da wäre die Rückfrage nur im Weg.
        if (art is not (Exemplarbewegungsart.Zurueckgenommen or Exemplarbewegungsart.Entladen or Exemplarbewegungsart.Zerlegt) && await dienst.EndeAsync(bezug, einmal, ct) is { } beendet)
        {
            return (beendet, kennzeichen);
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        await db.SchluesselSperrenAsync(einmal, ct);
        if (await db.Exemplarbewegungen.AsNoTracking().Where(x => x.Schluessel == einmal).Join(db.Exemplare, x => x.ExemplarId, h => h.Id, (x, h) => new { x.Art, h.Kennzeichen }).FirstOrDefaultAsync(ct) is { } schon)
        {
            return schon.Art == art && (fund == Fund.Vergeben || schon.Kennzeichen == kennzeichen) ? (null, schon.Kennzeichen)
                : (Antworten.InVerwendung(Bewegungswort, "Unter diesem Schlüssel ist schon etwas anderes gebucht.", "nicht möglich"), kennzeichen);
        }
        var h = await db.HalterSperrenAsync(kennzeichen, ct);
        var neu = h is null;
        if (h is null)
        {
            if (fund == Fund.Muss)
            {
                return (Antworten.NichtGefunden(Was, kennzeichen), kennzeichen);
            }
            h = new() { Id = Guid.CreateVersion7(), Kennzeichen = kennzeichen, Zustand = Exemplarzustand.Zerlegt, ErstelltAm = dienst.Jetzt, Version = 1 };
            db.Exemplare.Add(h);
        }
        else if (version is { } v && v != h.Version)
        {
            return (Antworten.Konflikt(Was, h.Version), kennzeichen);
        }
        var stand = await db.Exemplarbewegungen.Where(x => x.ExemplarId == h.Id).MaxAsync(x => (int?)x.Stand, ct) ?? 0;
        var b = new ExemplarbewegungEintrag
        {
            Id = Guid.CreateVersion7(),
            ExemplarId = h.Id,
            Stand = stand + 1,
            Schluessel = einmal,
            Art = art,
            Vorher = Vorher(h),
            BezugModul = Werkzeugregeln.Leer(bezug?.Modul),
            BezugObjektart = Werkzeugregeln.Leer(bezug?.Objektart),
            BezugSchluessel = Werkzeugregeln.Leer(bezug?.Schluessel),
            Zeit = dienst.Jetzt,
            Tag = dienst.Heute,
            Von = dienst.Benutzer,
        };
        var typVorher = h.Komplettwerkzeug;
        if (await tun(h, b) is { } abgelehnt)
        {
            return (abgelehnt, kennzeichen);
        }
        (b.Komplettwerkzeug, b.LagerortId, b.Arbeitsplatz, b.Platz) = (h.Komplettwerkzeug ?? typVorher, h.LagerortId, h.Arbeitsplatz, h.Platz);
        db.Exemplarbewegungen.Add(b);
        h.GeaendertAm = dienst.Jetzt;
        if (!neu)
        {
            Antworten.NaechsteVersion(db, h, h.Version);
        }
        if (await Antworten.SichernOderKonfliktAsync(db, Was, ct) is { } problem)
        {
            return (problem, kennzeichen);
        }
        await transaktion.CommitAsync(ct);
        if (art is Exemplarbewegungsart.Bruch or Exemplarbewegungsart.Zurueckgenommen)
        {
            dienste.GetService<IAufgabenanstoss>()?.Anstossen(h.MandantNummer, Bruchaufgabe.Definition.Kennung, [h.Kennzeichen]);
        }
        return (null, kennzeichen);
    }

    /// <summary>Der Kreis kann hinter dem Bestand liegen, z. B. nach dem Einspielen einer Sicherung.</summary>
    private async Task<string> KennzeichenAsync(CancellationToken ct)
    {
        while (true)
        {
            var kennzeichen = (await nummern.NaechsteAsync(Halterregeln.Kreis, ct)).Text;
            if (!await db.Exemplare.AnyAsync(x => x.Kennzeichen == kennzeichen, ct))
            {
                return kennzeichen;
            }
        }
    }

    private async Task<(Dictionary<Guid, KomponenteEintrag> Komponenten, Dictionary<Guid, List<BestandEintrag>> Bestand)> SperrenAsync(List<Guid> ids, CancellationToken ct)
    {
        var komponenten = (await db.KomponentenSperrenAsync(ids, ct)).ToDictionary(k => k.Id);
        var bestand = (await db.Bestaende.Where(x => ids.Contains(x.KomponenteId)).ToListAsync(ct)).ToLookup(x => x.KomponenteId);
        return (komponenten, komponenten.Keys.ToDictionary(id => id, id => bestand[id].ToList()));
    }

    /// <summary>Bucht je Teil die Entnahme; ohne Lagerort war es schon entnommen und nichts wird gebucht.</summary>
    /// <param name="ablage">Platz des fertigen Werkzeugs, wird mit geprüft; null, wenn es bleibt, wo es ist.</param>
    /// <returns>Ob alle schneidenden Teile gerade neu entnommen sind.</returns>
    private async Task<(IResult? Problem, bool NeueSchneide)> EntnehmenAsync(List<ExemplarteilEintrag> bedarf, IReadOnlyList<Teileingabe>? angaben, Guid? ablage, ExemplarbewegungEintrag b, CancellationToken ct)
    {
        var (komponenten, bestand) = await SperrenAsync(bedarf.ConvertAll(t => t.KomponenteId), ct);
        List<Teileingabe> eingabe = [.. angaben ?? []];
        var gesperrt = await dienst.OrteFesthaltenAsync([.. eingabe.Select(t => t.LagerortId).Append(ablage).OfType<Guid>().Distinct()], ct);
        if (b.Art == Exemplarbewegungsart.Montiert && Ortfehler(ablage, gesperrt) is { } falsch)
        {
            return (falsch, false);
        }
        var fehler = new Dictionary<string, string>();
        var neueSchneide = true;
        foreach (var teil in bedarf)
        {
            var k = komponenten[teil.KomponenteId];
            var i = eingabe.FindIndex(t => t.Komponente == k.Nummer);
            if (i < 0)
            {
                fehler["teile"] = $"Bitte angeben, woher {k.Nummer} kommt.";
                continue;
            }
            var zustand = eingabe[i].Zustand ?? Bestandszustand.Neu;
            var schneidet = Halterregeln.Schneidet((await dienst.KlasseAsync(k.Klasse, ct)).Art);
            neueSchneide &= !schneidet || (eingabe[i].LagerortId is not null && zustand == Bestandszustand.Neu);
            if (eingabe[i].LagerortId is not { } ort)
            {
                continue;
            }
            var von = new Bestandsplatz(ort, zustand);
            var da = Werkzeugdienst.Am(bestand[k.Id], von)?.Menge ?? 0;
            if (!gesperrt.ContainsKey(ort) || zustand is not (Bestandszustand.Neu or Bestandszustand.Gebraucht))
            {
                fehler[$"teile[{i}]"] = $"{k.Nummer}: Bitte einen vorhandenen Platz mit neuen oder gebrauchten Stücken wählen.";
            }
            else if (da < teil.Menge)
            {
                fehler[$"teile[{i}]"] = $"{k.Nummer}: Dort {(da == 0 ? "liegt keines" : $"liegen nur {da}")} ({Werkzeugregeln.Text(zustand)}), gebraucht werden {teil.Menge}.";
            }
            else
            {
                var bewegung = new Bewegung(von, null, teil.Menge);
                dienst.Eintragen(k, bestand[k.Id], Buchungsart.Entnahme, bewegung, Guid.CreateVersion7(), Buchungsregeln.Verbrauch(Buchungsart.Entnahme, bewegung), 0, null, Bezug(b), null, b.Id);
            }
        }
        return (fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null, neueSchneide);
    }

    /// <summary>Zerlegen: Alles geht gebraucht zurück, die Schneide dahin, wo das Ziel sagt. Was sie verbraucht hat, ist schon beim Zusammenbauen gebucht.</summary>
    private async Task<IResult?> ZurueckgebenAsync(ExemplarEintrag h, Entladeziel ziel, Entladeeingabe e, ExemplarbewegungEintrag b, CancellationToken ct)
    {
        var (komponenten, bestand) = await SperrenAsync([.. h.Teile.Select(t => t.KomponenteId)], ct);
        List<Teileingabe> eingabe = [.. e.Teile ?? []];
        var gesperrt = await dienst.OrteFesthaltenAsync([.. eingabe.Select(t => t.LagerortId).Append(e.LagerortId).OfType<Guid>().Distinct()], ct);
        var fehler = new Dictionary<string, string>();
        foreach (var teil in h.Teile.OrderBy(t => t.Reihenfolge))
        {
            var k = komponenten[teil.KomponenteId];
            var schneidet = Halterregeln.Schneidet((await dienst.KlasseAsync(k.Klasse, ct)).Art);
            var i = eingabe.FindIndex(t => t.Komponente == k.Nummer);
            var zustand = (i < 0 ? null : eingabe[i].Zustand) ?? (!schneidet ? Bestandszustand.Gebraucht : ziel switch { Entladeziel.ZumSchleifen => Bestandszustand.ZumSchleifen, Entladeziel.Schrott => Bestandszustand.Schrott, _ => Bestandszustand.Gebraucht });
            if (((i < 0 ? null : eingabe[i].LagerortId) ?? e.LagerortId) is not { } ort || !gesperrt.TryGetValue(ort, out var zu) || zu)
            {
                fehler[i < 0 ? "lagerort" : $"teile[{i}]"] = $"{k.Nummer}: Bitte einen Platz wählen, der nicht gesperrt ist.";
            }
            else if (zustand is not (Bestandszustand.Gebraucht or Bestandszustand.ZumSchleifen or Bestandszustand.Schrott))
            {
                fehler[$"teile[{i}]"] = $"{k.Nummer}: Zurück geht es gebraucht, zum Schleifen oder als Schrott.";
            }
            else
            {
                dienst.Eintragen(k, bestand[k.Id], Buchungsart.Rueckgabe, new(null, new(ort, zustand), teil.Menge), Guid.CreateVersion7(), 0, 0, null, Bezug(b), null, b.Id);
            }
        }
        return fehler.Count > 0 ? Antworten.Ungueltig(Was, fehler) : null;
    }

    private async Task<IResult?> PlatzfehlerAsync(string arbeitsplatz, int platz, Guid eigener, CancellationToken ct)
    {
        if (await db.Magazine.AsNoTracking().Where(m => m.Arbeitsplatz == arbeitsplatz).Select(m => (int?)m.Plaetze).FirstOrDefaultAsync(ct) is not { } plaetze)
        {
            return Antworten.InVerwendung("Magazin", $"Für {arbeitsplatz} ist noch kein Magazin eingerichtet (WZ27).", "fehlt");
        }
        if (platz < 1 || platz > plaetze)
        {
            return Antworten.Ungueltig(Was, "platz", $"Das Magazin von {arbeitsplatz} hat die Plätze 1 bis {plaetze}.");
        }
        return await db.Exemplare.AsNoTracking().Where(x => x.Arbeitsplatz == arbeitsplatz && x.Platz == platz && x.Id != eigener).Select(x => x.Kennzeichen).FirstOrDefaultAsync(ct) is { } anderer
            ? Antworten.InVerwendung("Platz", $"Auf Platz {platz} steckt {anderer}. Bitte zuerst entladen oder einen anderen Platz wählen.", "ist belegt") : null;
    }

    private async Task<IResult?> OrtfehlerAsync(Guid? lagerort, Guid? bisher, CancellationToken ct) => lagerort is not null && lagerort == bisher ? Antworten.Ungueltig(Was, "lagerort", "Dort liegt es schon.")
        : Ortfehler(lagerort, lagerort is { } l ? await dienst.OrteFesthaltenAsync([l], ct) : []);

    private static IResult? Ortfehler(Guid? lagerort, Dictionary<Guid, bool> gesperrt) => lagerort is not { } l ? Antworten.Ungueltig(Was, "lagerort", "Bitte wählen, wo das Werkzeug liegt.")
        : !gesperrt.TryGetValue(l, out var zu) ? Antworten.Ungueltig(Was, "lagerort", "Diesen Platz gibt es nicht mehr.") : zu ? Antworten.Ungueltig(Was, "lagerort", "Dieser Platz ist gesperrt. Bitte einen anderen wählen.") : null;

    private static IResult NichtBrauchbar(ExemplarEintrag h) => h.Zustand == Exemplarzustand.Zerlegt ? Antworten.InVerwendung(Was, $"{h.Kennzeichen} ist leer. Bitte zuerst zusammenbauen.", "ist leer")
        : Antworten.InVerwendung(Was, $"{h.Kennzeichen} ist verschlissen gemeldet. Bitte zerlegen oder die Schneide wechseln.", "ist verschlissen");

    private Task<KomplettwerkzeugEintrag> TypAsync(ExemplarEintrag h, CancellationToken ct) => db.Komplettwerkzeuge.AsNoTracking().Include(t => t.Stueckliste).SingleAsync(t => t.Id == h.KomplettwerkzeugId, ct);

    /// <summary>Teile, deren Schneide sich am montierten Werkzeug wechseln lässt; nach einem Bruch die der Stückliste.</summary>
    private async Task<List<ExemplarteilEintrag>> WechselbarAsync(ExemplarEintrag h, KomplettwerkzeugEintrag typ, CancellationToken ct)
    {
        var ids = h.Teile.Select(t => t.KomponenteId).Concat(typ.Stueckliste.Select(z => z.KomponenteId)).Distinct().ToList();
        var klassen = await db.Komponenten.AsNoTracking().Where(k => ids.Contains(k.Id)).Select(k => new { k.Id, k.Klasse }).ToListAsync(ct);
        var wechselbar = new HashSet<Guid>();
        foreach (var k in klassen)
        {
            if (Halterregeln.Wechselbar((await dienst.KlasseAsync(k.Klasse, ct)).Art))
            {
                wechselbar.Add(k.Id);
            }
        }
        List<ExemplarteilEintrag> montiert = [.. h.Teile.Where(t => wechselbar.Contains(t.KomponenteId))];
        return montiert.Count > 0 ? montiert : [.. typ.Stueckliste.Where(z => wechselbar.Contains(z.KomponenteId)).OrderBy(z => z.Reihenfolge).GroupBy(z => z.KomponenteId)
            .Select(g => new ExemplarteilEintrag { Id = Guid.CreateVersion7(), ExemplarId = h.Id, KomponenteId = g.Key, Menge = g.Sum(z => z.Menge), Reihenfolge = g.First().Reihenfolge })];
    }

    private async Task<string?> FehlendeSchneideAsync(ExemplarEintrag h, KomplettwerkzeugEintrag typ, CancellationToken ct)
    {
        var fehlen = typ.Stueckliste.OrderBy(z => z.Reihenfolge).Select(z => z.KomponenteId).Where(id => !h.Teile.Exists(t => t.KomponenteId == id)).ToList();
        foreach (var k in await db.Komponenten.AsNoTracking().Where(k => fehlen.Contains(k.Id)).OrderBy(k => k.Nummer).Select(k => new { k.Nummer, k.Bezeichnung, k.Klasse }).ToListAsync(ct))
        {
            if (Halterregeln.Schneidet((await dienst.KlasseAsync(k.Klasse, ct)).Art))
            {
                return $"{k.Nummer} {k.Bezeichnung}";
            }
        }
        return null;
    }

    private static Dictionary<string, string> Messfehler(decimal? laenge, decimal? radius, decimal? rest)
    {
        var fehler = new Dictionary<string, string>();
        if (laenge is <= 0 or > Werkzeugregeln.MassMax)
        {
            fehler["laengeMm"] = "Bitte die gemessene Länge in mm eintragen, größer als 0.";
        }
        if (radius is < 0 or > Werkzeugregeln.MassMax)
        {
            fehler["radiusMm"] = "Bitte den gemessenen Radius in mm eintragen, 0 oder mehr.";
        }
        if (rest is < 0 or > RestMax)
        {
            fehler["rest"] = "Bitte den Reststand eintragen, 0 oder mehr.";
        }
        return fehler;
    }

    /// <summary>400 mit <c>warnungen</c>: Der Benutzer sieht noch einmal hin und schickt den Wert dann bestätigt.</summary>
    private async Task<IResult?> AbweichungAsync(decimal? laenge, decimal? radius, decimal? rest, KomplettwerkzeugEintrag typ, CancellationToken ct)
    {
        var warnungen = Halterregeln.Messabweichung(laenge, radius, typ.LaengeMm, typ.LaengeToleranzMm, typ.DurchmesserMm, typ.DurchmesserToleranzMm);
        if (rest is not null && await dienst.KlasseAsync(typ.Klasse, ct) is { Standgroessenart: { } art } klasse && Halterregeln.Restabweichung(rest, typ.Standgroesse ?? klasse.Standgroesse, art) is { } zuViel)
        {
            warnungen["rest"] = zuViel;
        }
        return warnungen.Count == 0 ? null
            : Results.ValidationProblem(warnungen.ToDictionary(w => w.Key, w => new[] { w.Value }), detail: string.Join(" ", warnungen.Values), title: "Wert weicht ab", extensions: new Dictionary<string, object?> { ["warnungen"] = warnungen.Values });
    }

    private void Messen(ExemplarEintrag h, decimal? laenge, decimal? radius, Messquelle? quelle)
    {
        var gemessen = laenge is not null || radius is not null;
        // Neue Maße muss der Werker neu in die Steuerung eintragen.
        (h.LaengeMm, h.RadiusMm, h.GemessenAm, h.Messquelle, h.Eingetragen) = (laenge, radius, gemessen ? dienst.Jetzt : null, gemessen ? quelle ?? Messquelle.Hand : null, false);
    }

    private void Reststand(ExemplarEintrag h, decimal? rest) => (h.Rest, h.RestAm) = (rest, rest is null ? null : dienst.Jetzt);

    private static void Leeren(ExemplarEintrag h) => (h.Arbeitsplatz, h.Platz, h.Eingetragen, h.Fest, h.Statt, h.StattFuer, h.StattGeklaert) = (null, null, false, false, null, null, false);

    private static Bezugseingabe? Bezug(ExemplarbewegungEintrag b) => Werkzeugdienst.Bezug(b.BezugModul, b.BezugObjektart, b.BezugSchluessel);

    private static Halterstand Stand(ExemplarEintrag h) => new(h.Zustand, h.KomplettwerkzeugId, h.Komplettwerkzeug, h.LagerortId, h.Arbeitsplatz, h.Platz, h.LaengeMm, h.RadiusMm, h.GemessenAm, h.Messquelle, h.Rest, h.RestAm, h.Eingetragen, h.Fest, h.Statt, h.StattFuer, h.StattGeklaert,
        [.. h.Teile.OrderBy(t => t.Reihenfolge).Select(t => new Standteil(t.KomponenteId, t.Menge, t.Reihenfolge))]);

    /// <summary>Momentaufnahme vor einer Bewegung.</summary>
    internal static string Vorher(ExemplarEintrag h) => JsonSerializer.Serialize(Stand(h), Json);

    private void Wiederherstellen(ExemplarEintrag h, Halterstand s)
    {
        (h.Zustand, h.KomplettwerkzeugId, h.Komplettwerkzeug, h.LagerortId, h.Arbeitsplatz, h.Platz) = (s.Zustand, s.KomplettwerkzeugId, s.Komplettwerkzeug, s.LagerortId, s.Arbeitsplatz, s.Platz);
        (h.LaengeMm, h.RadiusMm, h.GemessenAm, h.Messquelle, h.Rest, h.RestAm) = (s.LaengeMm, s.RadiusMm, s.GemessenAm, s.Messquelle, s.Rest, s.RestAm);
        (h.Eingetragen, h.Fest, h.Statt, h.StattFuer, h.StattGeklaert) = (s.Eingetragen, s.Fest, s.Statt, s.StattFuer, s.StattGeklaert);
        foreach (var weg in h.Teile.Where(t => !s.Teile.Any(x => x.KomponenteId == t.KomponenteId)).ToList())
        {
            h.Teile.Remove(weg);
            db.Remove(weg);
        }
        foreach (var fehlt in s.Teile.Where(x => !h.Teile.Exists(t => t.KomponenteId == x.KomponenteId)).Select(x => new ExemplarteilEintrag { Id = Guid.CreateVersion7(), ExemplarId = h.Id, KomponenteId = x.KomponenteId, Menge = x.Menge, Reihenfolge = x.Reihenfolge }).ToList())
        {
            h.Teile.Add(fehlt);
            db.Entry(fehlt).State = EntityState.Added;
        }
    }

    /// <summary>Letzte Bewegung, die gilt: weder zurückgenommen noch selbst eine Rücknahme.</summary>
    private Task<ExemplarbewegungEintrag?> LetzteAsync(Guid halter, CancellationToken ct) =>
        db.Exemplarbewegungen.AsNoTracking().Where(b => b.ExemplarId == halter && b.StornoZuId == null && !db.Exemplarbewegungen.Any(s => s.StornoZuId == b.Id)).OrderByDescending(b => b.Stand).FirstOrDefaultAsync(ct);

    private bool Selbst(ExemplarbewegungEintrag b) => b.Von == dienst.Benutzer && b.Tag == dienst.Heute;

    // ---- Ausgabe ----

    public static string Platztext(string arbeitsplatz, int platz) => string.Create(CultureInfo.InvariantCulture, $"{arbeitsplatz}, Platz {platz}");

    public async Task<IReadOnlyList<Halterzeile>> ZeilenAsync(IReadOnlyCollection<ExemplarEintrag> halter, CancellationToken ct)
    {
        var ids = halter.Select(h => h.KomplettwerkzeugId).OfType<Guid>().Distinct().ToList();
        var typen = await db.Komplettwerkzeuge.AsNoTracking().Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Bezeichnung, t.Klasse, t.Gesperrt }).ToDictionaryAsync(t => t.Id, ct);
        var orte = await dienst.OrteAsync(halter.Select(h => h.LagerortId).OfType<Guid>(), ct);
        var klassen = (await dienst.KlassenAsync(ct)).ToDictionary(k => k.Schluessel, StringComparer.Ordinal);
        return [.. halter.Select(h =>
        {
            var typ = h.KomplettwerkzeugId is { } id ? typen.GetValueOrDefault(id) : null;
            return new Halterzeile(h.Kennzeichen, h.Version, h.Zustand, h.Komplettwerkzeug, typ?.Bezeichnung, h.LagerortId is { } l ? orte.GetValueOrDefault(l) : null, h.Arbeitsplatz, h.Platz, h.LaengeMm, h.RadiusMm, h.Rest, h.RestAm, typ is null ? null : klassen.GetValueOrDefault(typ.Klasse)?.Standgroessenart,
                h.Eingetragen, h.Fest, typ?.Gesperrt == true, h.Zustand is Exemplarzustand.Bereit or Exemplarzustand.InMaschine && typ?.Gesperrt == false);
        })];
    }

    public async Task<Halterausgabe?> AusgabeAsync(string kennzeichen, CancellationToken ct)
    {
        if (await db.Exemplare.AsNoTracking().Include(x => x.Teile).FirstOrDefaultAsync(x => x.Kennzeichen == kennzeichen, ct) is not { } h)
        {
            return null;
        }
        var typ = h.KomplettwerkzeugId is null ? null : await TypAsync(h, ct);
        var klasse = typ is null ? null : await dienst.KlasseAsync(typ.Klasse, ct);
        var orte = await dienst.OrteAsync(new[] { h.LagerortId }.OfType<Guid>(), ct);
        var (teile, nachschliffe) = await TeileAsync(h.Id, h.Teile, ct);
        var platten = typ is null ? [] : (await TeileAsync(h.Id, await WechselbarAsync(h, typ, ct), ct)).Teile;
        var schneideFehlt = typ is not null && !teile.Any(t => t.Schneidet);
        Halterzeile? naechstes = null;
        if (h.Zustand == Exemplarzustand.Verschlissen)
        {
            // Erst was schon in derselben Maschine steckt, dann was bereitliegt; der größte Reststand zuerst.
            var gleiche = await db.Exemplare.AsNoTracking().Where(x => x.KomplettwerkzeugId == h.KomplettwerkzeugId && x.Id != h.Id && (x.Zustand == Exemplarzustand.Bereit || (x.Zustand == Exemplarzustand.InMaschine && x.Arbeitsplatz == h.Arbeitsplatz))).ToListAsync(ct);
            naechstes = gleiche.OrderBy(x => x.Zustand == Exemplarzustand.InMaschine ? 0 : 1).ThenByDescending(x => x.Rest ?? 0).ThenBy(x => x.Kennzeichen, StringComparer.Ordinal).FirstOrDefault() is { } n ? (await ZeilenAsync([n], ct))[0] : null;
        }
        return new(h.Kennzeichen, h.Version, h.Zustand, Halterregeln.Text(h.Zustand), h.Komplettwerkzeug, typ?.Bezeichnung, typ?.Gesperrt == true, h.LagerortId, h.LagerortId is { } l ? orte.GetValueOrDefault(l) : null, h.Arbeitsplatz, h.Platz, h.LaengeMm, h.RadiusMm, h.GemessenAm, h.Messquelle,
            typ?.LaengeMm, typ?.LaengeToleranzMm, typ?.DurchmesserMm / 2, typ?.DurchmesserToleranzMm / 2, h.Rest, h.RestAm, typ?.Standgroesse ?? klasse?.Standgroesse, klasse?.Standgroessenart, h.Eingetragen, h.Fest, h.StattGeklaert ? null : h.Statt, platten,
            Halterregeln.Vorschlag(h.Zustand == Exemplarzustand.Verschlissen, schneideFehlt, h.Rest, nachschliffe), teile, await VerlaufAsync(h, ct), naechstes);
    }

    private async Task<(IReadOnlyList<Halterteil> Teile, int? Nachschliffe)> TeileAsync(Guid halter, List<ExemplarteilEintrag> montiert, CancellationToken ct)
    {
        var ids = montiert.ConvertAll(t => t.KomponenteId);
        var komponenten = await db.Komponenten.AsNoTracking().Where(k => ids.Contains(k.Id)).ToDictionaryAsync(k => k.Id, ct);
        var bestand = await dienst.BestandAsync(ids, ct);
        var herkunft = (await db.Buchungen.AsNoTracking().Where(b => ids.Contains(b.KomponenteId) && b.Art == Buchungsart.Entnahme && b.VonLagerortId != null && db.Exemplarbewegungen.Any(x => x.Id == b.ExemplarbewegungId && x.ExemplarId == halter))
            .OrderByDescending(b => b.Zeit).Join(db.Lagerorte.Where(o => !o.Gesperrt), b => b.VonLagerortId, o => o.Id, (b, o) => new { b.KomponenteId, o.Id }).ToListAsync(ct)).DistinctBy(b => b.KomponenteId).ToDictionary(b => b.KomponenteId, b => b.Id);
        var teile = new List<Halterteil>();
        int? nachschliffe = null;
        foreach (var t in montiert.OrderBy(t => t.Reihenfolge))
        {
            var k = komponenten[t.KomponenteId];
            var schneidet = Halterregeln.Schneidet((await dienst.KlasseAsync(k.Klasse, ct)).Art);
            nachschliffe = schneidet ? Math.Max(nachschliffe ?? 0, k.HoechsteNachschliffe ?? 0) : nachschliffe;
            // War es schon entnommen, liegt es dort, wo die meisten liegen.
            Guid? rueckort = herkunft.TryGetValue(k.Id, out var ort) ? ort : bestand[k.Id].Where(b => b.Zustand is Bestandszustand.Neu or Bestandszustand.Gebraucht).OrderByDescending(b => b.Menge).FirstOrDefault()?.LagerortId;
            teile.Add(new(k.Nummer, k.Bezeichnung, k.Kurztext, t.Menge, schneidet, rueckort, [.. bestand[k.Id]]));
        }
        return (teile, nachschliffe);
    }

    private async Task<IReadOnlyList<Halterbewegung>> VerlaufAsync(ExemplarEintrag h, CancellationToken ct)
    {
        var bewegungen = await db.Exemplarbewegungen.AsNoTracking().Where(b => b.ExemplarId == h.Id).OrderByDescending(b => b.Stand).Take(VerlaufMax).ToListAsync(ct);
        var zurueck = bewegungen.Select(b => b.StornoZuId).OfType<Guid>().ToHashSet();
        var orte = await dienst.OrteAsync(bewegungen.Select(b => b.LagerortId).OfType<Guid>(), ct);
        var bezuege = await dienst.BezuegeAsync(bewegungen.Select(Bezug), ct);
        var (ruesten, korrigieren) = (await rechte.HatAsync(WerkzeugeBerechtigungen.RuestenBuchen, ct), await rechte.HatAsync(WerkzeugeBerechtigungen.BestandKorrigieren, ct));
        var letzte = bewegungen.Find(b => b.StornoZuId is null && !zurueck.Contains(b.Id))?.Id;
        return [.. bewegungen.Select(b => new Halterbewegung(b.Id, b.Art, Halterregeln.Text(b.Art), b.Komplettwerkzeug, b.Platz is { } p ? Platztext(b.Arbeitsplatz!, p) : b.LagerortId is { } l ? orte.GetValueOrDefault(l) : null, Bezug(b) is { } bezug ? bezuege.GetValueOrDefault(bezug) : null, b.Zeit,
            korrigieren || b.Von == dienst.Benutzer ? b.Von : null, zurueck.Contains(b.Id), ruesten && b.Id == letzte && (korrigieren || Selbst(b))))];
    }
}
