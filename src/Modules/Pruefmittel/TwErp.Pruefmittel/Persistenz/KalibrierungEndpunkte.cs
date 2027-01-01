using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Data;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>Kalibriervorgänge: erfassen, bewerten, stornieren (PM02, PM13).</summary>
internal static class KalibrierungEndpunkte
{
    private const string Was = KalibriervorgangEintrag.Objektart;
    private static readonly DateOnly Frueheste = new(1990, 1, 1);
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static void MapKalibrierungen(this RouteGroupBuilder api)
    {
        api.MapPost("/pruefmittel/{nummer}/kalibrierungen", Erfassen).Berechtigung(PruefmittelBerechtigungen.Erfassen).PrueftSelbst(PruefmittelBerechtigungen.Abschliessen);
        var g = api.MapGroup("/kalibrierungen/{vorgang}");
        g.MapGet("", Lesen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        g.MapPut("", Aendern).Berechtigung(PruefmittelBerechtigungen.Erfassen).PrueftSelbst(PruefmittelBerechtigungen.Abschliessen);
        g.MapPost("/storno", Stornieren).Berechtigung(PruefmittelBerechtigungen.Abschliessen);
        g.MapGet("/aenderungen", Aenderungen).Berechtigung(PruefmittelBerechtigungen.Sehen);
    }

    private static async Task<IResult> Lesen(string vorgang, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct) => await ProtokollEndpunkte.AusgabeAsync(vorgang, db, dienst, ct) is { } a ? Results.Ok(a) : Antworten.NichtGefunden(Was, vorgang);

    private static async Task<IResult> Aenderungen(string vorgang, PruefmittelDbContext db, IBerechtigungen rechte, CancellationToken ct) =>
        await db.Vorgaenge.AsNoTracking().Where(x => x.Nummer == vorgang).Select(x => (DateTimeOffset?)x.ErfasstAm).FirstOrDefaultAsync(ct) is { } seit
            ? Results.Ok(await Aenderungsprotokoll.LesenAsync(db, new AenderungFilter(Was, vorgang, Von: seit), rechte, ct)) : Antworten.NichtGefunden(Was, vorgang);

    private static async Task<IResult> Erfassen(string nummer, Vorgangseingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, INummernkreise nummern, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (await AblehnungAsync(e, rechte, dienste, ct) is { } nein)
        {
            return nein;
        }
        // Vorab prüfen, damit eine Ablehnung keine Nummer verbraucht.
        var bisher = await db.Pruefmittel.AsNoTracking().FirstOrDefaultAsync(p => p.Nummer == nummer, ct);
        if (bisher is null)
        {
            return Antworten.NichtGefunden(Pruefmitteldienst.Was, nummer);
        }
        if (bisher.Version != e.Version)
        {
            return Antworten.Konflikt(Pruefmitteldienst.Was, bisher.Version);
        }
        if (Einwand(bisher, e, dienst.Heute) is { } einwand)
        {
            return einwand;
        }
        var sendung = e.Weg is Kalibrierweg.Extern or Kalibrierweg.ExternAkkreditiert ? Pruefmittelregeln.Leer(e.Sendung) : null;
        if (sendung is not null && await db.Positionen.AsNoTracking().Include(x => x.Sendung).FirstOrDefaultAsync(x => x.PruefmittelId == bisher.Id && x.Sendung!.Nummer == sendung, ct) is var gehoert && Sendungseinwand(gehoert, e) is { } falsch)
        {
            return falsch;
        }
        var kosten = await rechte.HatAsync(PruefmittelFeldrechte.KostenSehen, ct);
        var v = new KalibriervorgangEintrag { Id = Guid.CreateVersion7(), Nummer = (await nummern.NaechsteAsync(Pruefmittelregeln.Vorgangskreis, ct)).Text, ErfasstVon = dienst.Benutzer, ErfasstAm = dienst.Jetzt, Version = 1 };
        var (problem, akte) = await dienst.SchreibenAsync(nummer, e.Version, a =>
        {
            if (Einwand(a.Mittel, e, dienst.Heute) is { } jetzt)
            {
                return jetzt;
            }
            var position = sendung is null ? null : a.Positionen.Find(x => x.Sendung!.Nummer == sendung);
            if (sendung is not null && Sendungseinwand(position, e) is { } nicht)
            {
                return nicht;
            }
            (v.PruefmittelId, v.Sendung) = (a.Mittel.Id, sendung);
            Uebernehmen(v, e, a, kosten);
            db.Vorgaenge.Add(v);
            a.Vorgaenge.Add(v);
            if (e.Abschliessen)
            {
                Abschliessen(db, dienst, a, v);
            }
            return null;
        }, ct);
        return problem ?? Results.Created($"/api/pruefmittel/kalibrierungen/{v.Nummer}", new { Vorgang = v.Nummer, Pruefmittel = await dienst.AusgabeAsync(akte!, ct) });
    }

    private static async Task<IResult> Aendern(string vorgang, Vorgangseingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (await AblehnungAsync(e, rechte, dienste, ct) is { } nein)
        {
            return nein;
        }
        var kosten = await rechte.HatAsync(PruefmittelFeldrechte.KostenSehen, ct);
        return await SchreibenAsync(vorgang, e.Version, db, dienst, (a, v) =>
        {
            if (v.Status is Vorgangsstatus.Abgeschlossen or Vorgangsstatus.Storniert)
            {
                return Fest(v);
            }
            if (v.MitProtokoll)
            {
                return Antworten.InVerwendung(Was, "Das Urteil kommt aus den Messwerten. Ändern lässt es sich nur im Messprotokoll (PM11).", "hat ein Messprotokoll");
            }
            if (Einwand(a.Mittel, e, dienst.Heute) is { } einwand)
            {
                return einwand;
            }
            if (v.Sendung is { } sendung && Sendungseinwand(a.Positionen.Find(x => x.Sendung!.Nummer == sendung), e) is { } falsch)
            {
                return falsch;
            }
            Uebernehmen(v, e, a, kosten);
            if (e.Abschliessen)
            {
                Abschliessen(db, dienst, a, v);
            }
            return null;
        }, ct);
    }

    /// <summary>Nimmt einen Vorgang zurück; Status und Fälligkeit stehen danach so, als hätte es ihn nie gegeben.</summary>
    private static async Task<IResult> Stornieren(string vorgang, Grundeingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (Pruefmittelregeln.Leer(e.Grund) is not { Length: <= Pruefmittelregeln.GrundMaxLaenge } grund)
        {
            return Antworten.Ungueltig(Was, "grund", "Bitte kurz angeben, was an dem Vorgang falsch ist.");
        }
        return await SchreibenAsync(vorgang, e.Version, db, dienst, (a, v) =>
        {
            if (v.Status == Vorgangsstatus.Storniert)
            {
                return Fest(v);
            }
            (v.Status, v.Stornogrund, v.StorniertVon, v.StorniertAm) = (Vorgangsstatus.Storniert, grund, dienst.Benutzer, dienst.Jetzt);
            ProtokollEndpunkte.Eigene(db, a, v);
            Pruefmitteldienst.NeuRechnen(a);
            return null;
        }, ct);
    }

    private static async Task<IResult> SchreibenAsync(string vorgang, int version, PruefmittelDbContext db, Pruefmitteldienst dienst, Func<Akte, KalibriervorgangEintrag, IResult?> tun, CancellationToken ct)
    {
        var nummer = await db.Vorgaenge.AsNoTracking().Where(v => v.Nummer == vorgang).Join(db.Pruefmittel, v => v.PruefmittelId, p => p.Id, (v, p) => p.Nummer).FirstOrDefaultAsync(ct);
        if (nummer is null)
        {
            return Antworten.NichtGefunden(Was, vorgang);
        }
        var (problem, _) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            var v = a.Vorgaenge.Single(x => x.Nummer == vorgang);
            if (v.Version != version)
            {
                return Antworten.Konflikt(Was, v.Version);
            }
            if (tun(a, v) is { } abgelehnt)
            {
                return abgelehnt;
            }
            Antworten.NaechsteVersion(db, v, version);
            return null;
        }, ct);
        return problem ?? Results.Ok(await ProtokollEndpunkte.AusgabeAsync(vorgang, db, dienst, ct));
    }

    internal static IResult Fest(KalibriervorgangEintrag v) => Antworten.InVerwendung(Was, v.Status == Vorgangsstatus.Storniert ? "Der Vorgang ist schon storniert." : v.Status == Vorgangsstatus.Erfasst ? "Das Messprotokoll ist schon eingereicht. Zum Ändern zuerst „Weiter messen“." : "Der Vorgang ist abgeschlossen. Einen Fehler nimmt nur ein Storno zurück.", "lässt sich nicht mehr ändern");

    private static async Task<IResult?> AblehnungAsync(Vorgangseingabe e, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct) =>
        e.Abschliessen && !await rechte.HatAsync(PruefmittelBerechtigungen.Abschliessen, ct) ? Endpunktschutz.KeineBerechtigung(dienste, PruefmittelBerechtigungen.Abschliessen) : null;

    private static IResult? Einwand(PruefmittelEintrag p, Vorgangseingabe e, DateOnly heute) =>
        p.Status == Pruefmittelstatus.Ausgemustert ? PruefmittelEndpunkte.Geht("Das Prüfmittel ist ausgemustert.")
        : p.Klasse == Pruefmittelklasse.Hilfsmittel ? PruefmittelEndpunkte.Geht("Ein Hilfsmittel wird nicht kalibriert. Soll es für die Abnahme gelten, zuerst die Klasse ändern.")
        : Pruefen(p, e, heute) is { Count: > 0 } fehler ? Antworten.Ungueltig(Was, fehler) : null;

    /// <summary>Eine Kalibrierung vor dem Versand kann nicht die aus dem Labor sein: Sie höbe die Sperre nach dem Rücklauf auch nicht auf.</summary>
    private static IResult? Sendungseinwand(PositionEintrag? x, Vorgangseingabe e) =>
        x is not { Stand: Positionsstand.Unterwegs or Positionsstand.Zurueck or Positionsstand.NichtZurueck, Sendung.Versandtag: { } versand } ? Antworten.Ungueltig(Was, "sendung", "Mit dieser Sendung war das Prüfmittel nicht beim Labor.")
        : e.Datum < versand ? Antworten.Ungueltig(Was, "datum", $"Das Prüfmittel ist erst am {Versandregeln.Tag(versand)} ans Labor gegangen. Bitte den Tag aus dem Zeugnis eintragen.") : null;

    /// <summary>Beim Erfassen genügen Datum, Art und Weg; bewerten heißt: Urteil und größte Abweichung stehen da und passen zusammen.</summary>
    internal static Dictionary<string, string> Pruefen(PruefmittelEintrag p, Vorgangseingabe e, DateOnly heute)
    {
        var f = new Dictionary<string, string>();
        if (e.Art is not { } art || !Enum.IsDefined(art))
        {
            f["art"] = "Bitte die Art wählen.";
        }
        else if (art == Kalibrierart.Erstpruefung && p.FaelligAm is not null)
        {
            // Mit ihr entfiele die Frage nach den Teilen, die seit der letzten guten Kalibrierung geprüft worden sind.
            f["art"] = "Das Prüfmittel ist schon in Gebrauch. Bitte „Regelmäßig“ oder „Außer der Reihe“ wählen.";
        }
        if (e.Weg is not { } weg || !Enum.IsDefined(weg) || weg == Kalibrierweg.Keiner)
        {
            f["weg"] = "Bitte wählen, wie kalibriert worden ist.";
        }
        else if (weg == Kalibrierweg.NurZwischenpruefung && p.Weg != weg)
        {
            f["weg"] = "Für dieses Prüfmittel ist eine Kalibrierung vorgesehen. Eine Zwischenprüfung bitte beim Anlass wählen.";
        }
        if (e.Datum is not { } datum || datum > heute || datum < Frueheste)
        {
            f["datum"] = "Bitte einen Tag bis heute eintragen.";
        }
        Stammpruefung.Text(f, "pruefer", e.Pruefer);
        Stammpruefung.Text(f, "zeugnisnummer", e.Zeugnisnummer);
        Stammpruefung.Text(f, "rueckwirkung", e.Rueckwirkung, Pruefmittelregeln.BemerkungMaxLaenge);
        Stammpruefung.Text(f, "bemerkung", e.Bemerkung, Pruefmittelregeln.BemerkungMaxLaenge);
        if (e.GroessteAbweichung is < -Pruefmittelregeln.MassMax or > Pruefmittelregeln.MassMax)
        {
            f["groessteAbweichung"] = "Dieser Wert ist zu groß.";
        }
        if (e.KostenEuro is < 0m or > Pruefmittelregeln.WertMax)
        {
            f["kostenEuro"] = "Ein Betrag von 0 bis 99.999.999,99 €.";
        }
        foreach (var (feld, urteil) in new[] { ("vorgefunden", e.Vorgefunden), ("hinterlassen", e.Hinterlassen) })
        {
            if (urteil is { } u && !Enum.IsDefined(u))
            {
                f[feld] = "Bestanden oder nicht bestanden.";
            }
        }
        if (!e.Abschliessen)
        {
            return f;
        }
        if (p.IntervallMonate is null)
        {
            f["intervallMonate"] = "Bitte zuerst am Prüfmittel das Intervall eintragen, sonst gibt es keine nächste Fälligkeit.";
        }
        if (Pruefmittelregeln.Leer(e.Pruefer) is null)
        {
            f.TryAdd("pruefer", "Bitte angeben, wer kalibriert hat.");
        }
        if (e.Weg is Kalibrierweg.Extern or Kalibrierweg.ExternAkkreditiert && Pruefmittelregeln.Leer(e.Zeugnisnummer) is null)
        {
            f.TryAdd("zeugnisnummer", "Bitte die Nummer des Zeugnisses eintragen.");
        }
        if (e.Vorgefunden is not { } vorgefunden)
        {
            f.TryAdd("vorgefunden", "Bitte bewerten: Wie war es, bevor jemand etwas daran geändert hat?");
            return f;
        }
        if (vorgefunden == Kalibrierurteil.Bestanden && e.Hinterlassen == Kalibrierurteil.NichtBestanden)
        {
            f.TryAdd("hinterlassen", "Es war in Ordnung und ist es jetzt nicht mehr? Dann bitte „vorgefunden“ prüfen.");
        }
        if (vorgefunden == Kalibrierurteil.NichtBestanden && e.Hinterlassen is null)
        {
            f.TryAdd("hinterlassen", "Bitte wählen, ob es nach dem Justieren bestanden hat.");
        }
        if (p.Fehlergrenze is { } grenze)
        {
            if (e.GroessteAbweichung is not { } abweichung)
            {
                f.TryAdd("groessteAbweichung", "Bitte die größte Abweichung aus dem Protokoll oder Zeugnis eintragen.");
            }
            else if (vorgefunden == Kalibrierurteil.Bestanden && Pruefmittelregeln.UeberGrenze(abweichung, grenze, p.MessbereichBis))
            {
                f.TryAdd("groessteAbweichung", $"{abweichung.ToString("0.######", De)} {p.Einheit} liegt über der Fehlergrenze von {grenze.Bei(p.MessbereichBis ?? 0m).ToString("0.######", De)} {p.Einheit}. Das ist nicht bestanden.");
            }
        }
        if (vorgefunden == Kalibrierurteil.NichtBestanden && e.Art != Kalibrierart.Erstpruefung && Pruefmittelregeln.Leer(e.Rueckwirkung) is null)
        {
            f.TryAdd("rueckwirkung", "Bitte angeben, was mit den Teilen ist, die seit der letzten guten Kalibrierung damit geprüft worden sind.");
        }
        return f;
    }

    private static void Uebernehmen(KalibriervorgangEintrag v, Vorgangseingabe e, Akte a, bool kosten)
    {
        var p = a.Mittel;
        (v.Art, v.Weg, v.Datum) = (e.Art!.Value, e.Weg!.Value, e.Datum!.Value);
        (v.Pruefer, v.Zeugnisnummer, v.Bemerkung) = (Pruefmittelregeln.Leer(e.Pruefer), Pruefmittelregeln.Leer(e.Zeugnisnummer), Pruefmittelregeln.Leer(e.Bemerkung));
        (v.Vorgefunden, v.Hinterlassen) = (e.Vorgefunden, e.Hinterlassen ?? (e.Vorgefunden == Kalibrierurteil.Bestanden ? e.Vorgefunden : null));
        v.Rueckwirkung = e.Vorgefunden == Kalibrierurteil.NichtBestanden ? Pruefmittelregeln.Leer(e.Rueckwirkung) : null;
        (v.GroessteAbweichung, v.Einheit, v.Fehlergrenze) = (e.GroessteAbweichung, p.Einheit, p.Fehlergrenze?.Bei(p.MessbereichBis ?? 0m));
        if (!kosten)
        {
            return;
        }
        if (v.Sendung is { } sendung)
        {
            // Oft kommt die Rechnung erst später: Ein leeres Feld löscht nicht, was in PM31 schon verteilt ist.
            var position = a.Positionen.Find(x => x.Sendung!.Nummer == sendung)!;
            position.KostenEuro = e.KostenEuro ?? position.KostenEuro;
            return;
        }
        v.KostenEuro = e.KostenEuro;
    }

    internal static void Abschliessen(PruefmittelDbContext db, Pruefmitteldienst dienst, Akte a, KalibriervorgangEintrag v)
    {
        (v.Status, v.AbgeschlossenVon, v.AbgeschlossenAm) = (Vorgangsstatus.Abgeschlossen, dienst.Benutzer, dienst.Jetzt);
        var zaehlt = v.Art != Kalibrierart.Zwischenpruefung || v.Weg == Kalibrierweg.NurZwischenpruefung;
        v.NaechsteFaelligkeit = zaehlt && v.Hinterlassen == Kalibrierurteil.Bestanden ? Pruefmittelregeln.Faelligkeit(v.Datum, a.Mittel.IntervallMonate!.Value) : null;
        Pruefmitteldienst.NeuRechnen(a, zurueck: true);
        db.Veroeffentlichen(new KalibrierungAbgeschlossen(v.Nummer, a.Mittel.Nummer, v.Art, v.Datum, v.Vorgefunden!.Value, v.Hinterlassen!.Value, v.GroessteAbweichung, v.Einheit, v.NaechsteFaelligkeit));
    }
}
