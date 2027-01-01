using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Listen;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Prüfmittel unter <c>/api/pruefmittel/pruefmittel</c>: Stamm mit Plan, Meldung, Übersteuern, Etikett.</summary>
internal static class PruefmittelEndpunkte
{
    private const string Was = Pruefmitteldienst.Was;
    private const int EtikettenMax = 100;

    public static void MapPruefmittel(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/pruefmittel");
        g.MapGet("", Pruefmittelliste.Suchen).Seitenweise<Pruefmittelzeile>(Pruefmittelliste.Sortierung).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapPost("", Anlegen).Berechtigung(PruefmittelBerechtigungen.Anlegen);
        g.MapGet("/etiketten.pdf", Etiketten).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapGet("/{nummer}", Lesen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapPut("/{nummer}", Aendern).Berechtigung(PruefmittelBerechtigungen.Aendern).PrueftSelbst(PruefmittelBerechtigungen.Freigeben);
        g.MapPost("/{nummer}/sperren", Sperren).Berechtigung(PruefmittelBerechtigungen.Sperren);
        g.MapPost("/{nummer}/freigeben", Freigeben).Berechtigung(PruefmittelBerechtigungen.Freigeben);
        g.MapPost("/{nummer}/ausmustern", Ausmustern).Berechtigung(PruefmittelBerechtigungen.Aendern);
        g.MapPost("/{nummer}/uebersteuern", Uebersteuern).Berechtigung(PruefmittelBerechtigungen.Uebersteuern);
        g.MapGet("/{nummer}/aenderungen", Aenderungen).Berechtigung(PruefmittelBerechtigungen.Sehen);
    }

    private static async Task<IResult> Lesen(string nummer, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct) =>
        await db.Pruefmittel.AsNoTracking().Include(p => p.Messpunkte).FirstOrDefaultAsync(p => p.Nummer == nummer, ct) is { } p ? Results.Ok(await dienst.AusgabeAsync(await dienst.AkteAsync(p, ct), ct)) : Antworten.NichtGefunden(Was, nummer);

    private static async Task<IResult> Aenderungen(string nummer, PruefmittelDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Pruefmittel.AsNoTracking().Where(x => x.Nummer == nummer).Select(x => (DateTimeOffset?)x.ErstelltAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(PruefmittelEintrag.Objektart, nummer, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, nummer);

    // ---- Stamm ----

    private static async Task<IResult> Anlegen(Stammeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, INummernkreise nummern, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var p = new PruefmittelEintrag { Id = Guid.CreateVersion7(), ErstelltVon = dienst.Benutzer, ErstelltAm = dienst.Jetzt, GeaendertAm = dienst.Jetzt, Version = 1 };
        var fehler = await PruefenAsync(e, null, db, dienst, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        Uebernehmen(p, e, await KundeAsync(db, e, null, ct), await rechte.HatAsync(PruefmittelFeldrechte.KostenSehen, ct));
        // Aus den Betriebsmitteln übernommene Nummern können dem Kreis zuvorgekommen sein.
        do
        {
            p.Nummer = (await nummern.NaechsteAsync(Pruefmittelregeln.Nummernkreis, ct)).Text;
        }
        while (await db.Pruefmittel.AnyAsync(x => x.Nummer == p.Nummer, ct));
        var akte = new Akte(p, [], []);
        Pruefmitteldienst.NeuRechnen(akte);
        db.Pruefmittel.Add(p);
        dienst.StatusMelden(p);
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Created($"/api/pruefmittel/pruefmittel/{p.Nummer}", await dienst.AusgabeAsync(akte, ct));
    }

    /// <summary>Die Klasse entscheidet, ob überwacht wird: Sie ändert nur, wer auch freigeben darf.</summary>
    private static async Task<IResult> Aendern(string nummer, Stammeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var bisher = await db.Pruefmittel.AsNoTracking().Include(p => p.Messpunkte).FirstOrDefaultAsync(p => p.Nummer == nummer, ct);
        if (bisher is null)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (bisher.Version != e.Version)
        {
            return Antworten.Konflikt(Was, bisher.Version);
        }
        var fehler = await PruefenAsync(e, bisher, db, dienst, dienste, ct);
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        if (e.Klasse != bisher.Klasse && !await rechte.HatAsync(PruefmittelBerechtigungen.Freigeben, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, PruefmittelBerechtigungen.Freigeben, "Die Klasse entscheidet, ob das Prüfmittel überwacht wird. Ändern darf sie nur, wer Prüfmittel freigeben darf.");
        }
        var kunde = await KundeAsync(db, e, bisher, ct);
        var kosten = await rechte.HatAsync(PruefmittelFeldrechte.KostenSehen, ct);
        var (problem, akte) = await dienst.SchreibenAsync(nummer, e.Version, a =>
        {
            Uebernehmen(a.Mittel, e, kunde, kosten);
            Pruefmitteldienst.NeuRechnen(a);
            return null;
        }, ct);
        return problem ?? Results.Ok(await dienst.AusgabeAsync(akte!, ct));
    }

    private static Task<(Partnerangabe Angabe, string? Fehler)> KundeAsync(PruefmittelDbContext db, Stammeingabe e, PruefmittelEintrag? bisher, CancellationToken ct) => e.Eigentum == Pruefmitteleigentum.Kunde
        ? Partnerangabe.PruefenAsync(db.Partnerverzeichnis, new(e.Kunde, e.Partner), bisher is null ? null : new(bisher.Kunde, bisher.Partner), Partnerbezugsart.Kunde, ct)
        : Task.FromResult<(Partnerangabe, string?)>((new(null, null), null));

    private static async Task<Dictionary<string, string>> PruefenAsync(Stammeingabe e, PruefmittelEintrag? bisher, PruefmittelDbContext db, Pruefmitteldienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = Stammpruefung.Pruefen(e, bisher, dienst.Heute, await dienst.TypenAsync(ct));
        if ((await KundeAsync(db, e, bisher, ct)).Fehler is { } kunde)
        {
            fehler["kunde"] = kunde;
        }
        if (Pruefmittelregeln.Leer(e.Arbeitsplatz) is { } platz && platz != bisher?.Arbeitsplatz && dienste.GetService<IArbeitsplatzAuskunft>() is { } plaetze && !(await plaetze.LesenAsync([platz], ct)).ContainsKey(platz))
        {
            fehler["arbeitsplatz"] = $"Den Arbeitsplatz {platz} gibt es nicht.";
        }
        // Dasselbe Gerät zweimal aufgenommen hieße: Eine Sperre träfe nur die eine Nummer.
        if (Pruefmittelregeln.Leer(e.Seriennummer) is { } serie && !fehler.ContainsKey("seriennummer"))
        {
            var (hersteller, eigene, typ) = (Pruefmittelregeln.Leer(e.Hersteller), bisher?.Nummer, Pruefmittelregeln.Leer(e.Typ));
            if (await db.Pruefmittel.AsNoTracking().Where(p => p.Seriennummer == serie && p.Hersteller == hersteller && p.Typ == typ && p.Nummer != eigene).Select(p => p.Nummer).FirstOrDefaultAsync(ct) is { } doppelt)
            {
                fehler["seriennummer"] = $"Dieses Gerät gibt es schon als {doppelt}.";
            }
        }
        return fehler;
    }

    private static void Uebernehmen(PruefmittelEintrag p, Stammeingabe e, (Partnerangabe Angabe, string? Fehler) kunde, bool kosten)
    {
        var hilfsmittel = e.Klasse == Pruefmittelklasse.Hilfsmittel;
        (p.Bezeichnung, p.Typ, p.Klasse) = (e.Bezeichnung!.Trim(), Pruefmittelregeln.Leer(e.Typ), e.Klasse!.Value);
        (p.Hersteller, p.Modell, p.Seriennummer) = (Pruefmittelregeln.Leer(e.Hersteller), Pruefmittelregeln.Leer(e.Modell), Pruefmittelregeln.Leer(e.Seriennummer));
        (p.MessbereichVon, p.MessbereichBis, p.Einheit, p.Aufloesung) = (e.MessbereichVon, e.MessbereichBis, Pruefmittelregeln.Leer(e.Einheit), e.Aufloesung);
        (p.FehlergrenzeFest, p.FehlergrenzeJeLaenge) = (e.FehlergrenzeFest, e.FehlergrenzeFest is null || e.FehlergrenzeJeLaenge == 0m ? null : e.FehlergrenzeJeLaenge);
        (p.Einschraenkung, p.Arbeitsplatz, p.Standort) = (Pruefmittelregeln.Leer(e.Einschraenkung), Pruefmittelregeln.Leer(e.Arbeitsplatz), Pruefmittelregeln.Leer(e.Standort));
        p.Eigentum = e.Eigentum ?? Pruefmitteleigentum.Eigen;
        if (p.Partner != kunde.Angabe.Partner)
        {
            p.PartnerLauf = null;
        }
        (p.Kunde, p.Partner) = (kunde.Angabe.Text, kunde.Angabe.Partner);
        p.Mitarbeiter = p.Eigentum == Pruefmitteleigentum.Mitarbeiter ? Pruefmittelregeln.Leer(e.Mitarbeiter) : null;
        p.Fremdkennzeichnung = p.Eigentum == Pruefmitteleigentum.Eigen ? null : Pruefmittelregeln.Leer(e.Fremdkennzeichnung);
        p.AngeschafftAm = e.AngeschafftAm;
        if (kosten)
        {
            p.AnschaffungswertEuro = e.AnschaffungswertEuro;
        }
        p.Bemerkung = Pruefmittelregeln.Leer(e.Bemerkung);
        (p.Weg, p.IntervallMonate, p.Labor) = hilfsmittel ? (Kalibrierweg.Keiner, null, null) : (e.Weg!.Value, e.IntervallMonate, Pruefmittelregeln.Leer(e.Labor));
        if (hilfsmittel)
        {
            p.Plan = Kalibrierplan.Leer;
        }
        else if (e.Plan is { } plan)
        {
            p.Plan = Stammpruefung.Bereinigt(plan);
        }
    }

    // ---- Status ----

    private static async Task<IResult> Sperren(string nummer, Meldeeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var text = Pruefmittelregeln.Leer(e.Text);
        if (e.Grund is not { } grund || !Enum.IsDefined(grund))
        {
            return Antworten.Ungueltig("Meldung", "grund", "Bitte antippen, was passiert ist.");
        }
        if (text?.Length > Pruefmittelregeln.GrundMaxLaenge || (grund == Sperrgrund.Sonstiges && text is null))
        {
            return Antworten.Ungueltig("Meldung", "text", text is null ? "Bitte kurz beschreiben, was passiert ist." : $"Höchstens {Pruefmittelregeln.GrundMaxLaenge} Zeichen.");
        }
        var ausleihe = e.Ausgabe is { } id ? await db.Ausleihen.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.ZurueckAm != null, ct) : null;
        var (problem, akte) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            if (a.Mittel.Status == Pruefmittelstatus.Ausgemustert)
            {
                return Geht("Das Prüfmittel ist ausgemustert und darf ohnehin nicht benutzt werden.");
            }
            dienst.Melden(a, grund, text, null);
            if (ausleihe is { } x && x.PruefmittelId == a.Mittel.Id)
            {
                x.Rueckgabe = Rueckgabeart.Auffaellig;
                db.Update(x);
            }
            return null;
        }, ct);
        return problem ?? Results.Ok(await dienst.AusgabeAsync(akte!, ct));
    }

    /// <summary>
    /// Hilfsmittel werden hier wieder frei. Überwachte kommen aus „verloren“, „außer Haus“ und „ausgemustert“ nur bis „gesperrt“ zurück: Frei macht sie allein eine Kalibrierung.
    /// </summary>
    private static async Task<IResult> Freigeben(string nummer, Grundeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (Grund(e.Grund) is not { } grund)
        {
            return Antworten.Ungueltig(Was, "grund", "Bitte kurz begründen.");
        }
        var (problem, akte) = await dienst.SchreibenAsync(nummer, e.Version, a =>
        {
            var p = a.Mittel;
            if (a.Unterwegs is { Sendung: { } sendung })
            {
                return Geht($"Das Prüfmittel ist mit {sendung.Nummer} unterwegs. Bitte in PM31 den Rücklauf buchen.");
            }
            if (p.Klasse == Pruefmittelklasse.Hilfsmittel)
            {
                if (p.Status == Pruefmittelstatus.Frei)
                {
                    return Geht("Das Hilfsmittel ist schon frei.");
                }
                a.Meldungen.ForEach(m => m.FreigegebenAm ??= dienst.Jetzt);
                p.Status = Pruefmittelstatus.Frei;
                Pruefmitteldienst.NeuRechnen(a, zurueck: true);
            }
            else if (p.Status is Pruefmittelstatus.Verloren or Pruefmittelstatus.AusserHaus or Pruefmittelstatus.Ausgemustert)
            {
                // Die Meldung „verloren“ ist erledigt, an ihre Stelle tritt die, die bis zur Kalibrierung sperrt.
                a.Meldungen.Where(m => m.Grund == Sperrgrund.Verloren).ToList().ForEach(m => m.FreigegebenAm ??= dienst.Jetzt);
                p.Status = Pruefmittelstatus.Gesperrt;
                dienst.Melden(a, Sperrgrund.Sonstiges, "Wieder da, erst kalibrieren", null);
            }
            else
            {
                return Geht("Ein überwachtes Prüfmittel wird nur durch eine bestandene Kalibrierung wieder frei.");
            }
            Aenderungsprotokoll.Hinweis(db, PruefmittelEintrag.Objektart, p.Nummer, grund);
            return null;
        }, ct);
        return problem ?? Results.Ok(await dienst.AusgabeAsync(akte!, ct));
    }

    private static async Task<IResult> Ausmustern(string nummer, Grundeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (Grund(e.Grund) is not { } grund)
        {
            return Antworten.Ungueltig(Was, "grund", "Bitte kurz angeben, warum es ausgemustert wird.");
        }
        var (problem, akte) = await dienst.SchreibenAsync(nummer, e.Version, a =>
        {
            if (a.Mittel.Status == Pruefmittelstatus.Ausgemustert)
            {
                return Geht("Das Prüfmittel ist schon ausgemustert.");
            }
            (a.Mittel.Status, a.Mittel.Sperrtext) = (Pruefmittelstatus.Ausgemustert, grund);
            if (a.Unterwegs is { } position)
            {
                // Beim Labor verschrottet: Auf den Rücklauf wartet niemand mehr.
                position.Stand = Positionsstand.NichtZurueck;
            }
            if (a.Ausleihe is { } ausleihe)
            {
                (ausleihe.ZurueckAm, ausleihe.ZurueckVon) = (dienst.Jetzt, dienst.Benutzer);
            }
            Aenderungsprotokoll.Hinweis(db, PruefmittelEintrag.Objektart, a.Mittel.Nummer, $"Ausgemustert: {grund}");
            return null;
        }, ct);
        return problem ?? Results.Ok(await dienst.AusgabeAsync(akte!, ct));
    }

    /// <summary>Eine abgelaufene Frist für wenige Tage übergehen. Eine Sperre lässt sich so nicht aufheben.</summary>
    private static async Task<IResult> Uebersteuern(string nummer, Uebersteuereingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (Grund(e.Grund) is not { } grund)
        {
            return Antworten.Ungueltig(Was, "grund", "Bitte kurz begründen, warum das Prüfmittel trotzdem benutzt werden muss.");
        }
        var einstellung = await dienst.EinstellungAsync(ct);
        var (problem, akte) = await dienst.SchreibenAsync(nummer, e.Version, a =>
        {
            var p = a.Mittel;
            if (dienst.UebersteuerbarBis(p, einstellung) is not { } hoechstens)
            {
                return Geht(p.Status != Pruefmittelstatus.Frei ? $"Das Prüfmittel ist {Pruefmittelregeln.Text(p.Status)}. Übersteuern lässt sich nur eine abgelaufene Frist." : p.FaelligAm < dienst.Heute ? "Die Tage zum Übersteuern sind aufgebraucht. Bitte kalibrieren." : "Die Frist ist nicht abgelaufen.");
            }
            if (e.Bis is not { } bis || bis < dienst.Heute || bis > hoechstens)
            {
                return Antworten.Ungueltig(Was, "bis", $"Ein Tag von heute bis {hoechstens:dd.MM.yyyy}.");
            }
            (p.UebersteuertSeit, p.UebersteuertBis, p.UebersteuertGrund, p.UebersteuertVon) = (p.GeltendesSeit ?? dienst.Heute, bis, grund, dienst.Benutzer);
            return null;
        }, ct);
        return problem ?? Results.Ok(await dienst.AusgabeAsync(akte!, ct));
    }

    private static string? Grund(string? text) => Pruefmittelregeln.Leer(text) is { Length: <= Pruefmittelregeln.GrundMaxLaenge } g ? g : null;

    internal static IResult Geht(string text) => Antworten.InVerwendung(Was, text, "lässt das nicht zu");

    // ---- Etikett ----

    private static async Task<IResult> Etiketten(string[]? nummern, PruefmittelDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        if (dienste.GetService<IEtikettdruck>() is not { } druck)
        {
            return Results.Problem(title: "Kein Druck eingerichtet", detail: "Das Modul Belegdruck fehlt.", statusCode: StatusCodes.Status409Conflict);
        }
        var mittel = nummern is { Length: > 0 and <= EtikettenMax } ? await db.Pruefmittel.AsNoTracking().Where(p => nummern.Contains(p.Nummer)).OrderBy(p => p.Nummer).ToListAsync(ct) : [];
        if (mittel.Count == 0)
        {
            return Results.Problem(title: "Kein Etikett", detail: $"Bitte 1 bis {EtikettenMax} vorhandene Prüfmittel auswählen.", statusCode: StatusCodes.Status404NotFound);
        }
        var datei = await druck.ErzeugenAsync([.. mittel.Select(Etikett)], ct);
        return new Pdfantwort(datei.Pdf, datei.Dateiname);
    }

    /// <summary>Nur Angaben aus dem System (Leitplanke F1). Gesperrt geht vor, der Termin steht nur an freien.</summary>
    internal static Pruefetikett Etikett(PruefmittelEintrag p)
    {
        // Alte, von Hand vergebene Nummern können Zeichen haben, die ein Scanner nicht wiedergibt: dann nur Klartext.
        var code = new Scancode(Scancode.Pruefmittel, p.Nummer).Text;
        var (art, monat) = p switch
        {
            { Status: Pruefmittelstatus.Ungeprueft } => (Etikettart.Ungeprueft, null),
            { Status: not Pruefmittelstatus.Frei } => (Etikettart.Gesperrt, null),
            { Klasse: Pruefmittelklasse.Hilfsmittel } => (Etikettart.NichtFuerAbnahme, null),
            { Klasse: Pruefmittelklasse.Normal } => (Etikettart.NurZumKalibrieren, p.FaelligAm),
            _ => (Etikettart.Termin, p.FaelligAm),
        };
        return new(p.Nummer, Scancode.Lies(code)?.Schluessel == p.Nummer ? code : null, p.Bezeichnung, art, monat, p.Einschraenkung);
    }
}
