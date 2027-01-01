using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>
/// Messprotokoll am Tablet (PM11). Jeder Wert wird gleich gesichert; dasselbe noch einmal zu senden ändert nichts, denn in der Halle geht eine Antwort auch einmal verloren.
/// </summary>
internal static class ProtokollEndpunkte
{
    private const string Was = "Messprotokoll";
    private const string NeuMessen = "Bitte das Protokoll verwerfen und mit einem anderen Normal neu messen.";

    public static void MapProtokolle(this RouteGroupBuilder api)
    {
        api.MapGet("/protokolle", Angefangen).Berechtigung(PruefmittelBerechtigungen.Sehen);
        api.MapPost("/pruefmittel/{nummer}/protokoll", Beginnen).Berechtigung(PruefmittelBerechtigungen.Erfassen);
        var g = api.MapGroup("/kalibrierungen/{vorgang}");
        g.MapPut("/protokoll", Sichern).Berechtigung(PruefmittelBerechtigungen.Erfassen).PrueftSelbst(PruefmittelBerechtigungen.Abschliessen);
        g.MapPost("/normale", NormalDazu).Berechtigung(PruefmittelBerechtigungen.Erfassen);
        g.MapDelete("/normale/{normal}", NormalWeg).Berechtigung(PruefmittelBerechtigungen.Erfassen);
        g.MapPost("/verwerfen", Verwerfen).Berechtigung(PruefmittelBerechtigungen.Erfassen);
    }

    private static async Task<IResult> Angefangen(PruefmittelDbContext db, CancellationToken ct) =>
        Results.Ok(await db.Vorgaenge.AsNoTracking().Where(v => v.Status == Vorgangsstatus.InArbeit).OrderBy(v => v.ErfasstAm)
            .Join(db.Pruefmittel, v => v.PruefmittelId, p => p.Id, (v, p) => new Protokollzeile(v.Nummer, p.Nummer, p.Bezeichnung, v.ErfasstVon, v.ErfasstAm, v.Messwerte.Count(m => m.Vorgefunden != null), v.Messwerte.Count)).ToListAsync(ct));

    /// <summary>Beginnt das Protokoll oder setzt das angefangene fort: Zwei Tablets landen so im selben.</summary>
    private static async Task<IResult> Beginnen(string nummer, Protokollbeginn e, PruefmittelDbContext db, Pruefmitteldienst dienst, INummernkreise nummern, CancellationToken ct)
    {
        var p = await db.Pruefmittel.AsNoTracking().Include(x => x.Messpunkte).FirstOrDefaultAsync(x => x.Nummer == nummer, ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(Pruefmitteldienst.Was, nummer);
        }
        var offen = await db.Vorgaenge.AsNoTracking().Where(v => v.PruefmittelId == p.Id && v.Status == Vorgangsstatus.InArbeit).Select(v => v.Nummer).FirstOrDefaultAsync(ct);
        if (offen is null && Messprotokoll.Einwand(p) is { } einwand)
        {
            return PruefmittelEndpunkte.Geht(einwand);
        }
        VerwendetesNormalEintrag? normal = null;
        if (Pruefmittelregeln.Leer(e.Normal) is { } gescannt)
        {
            (normal, var problem) = await NormalAsync(db, gescannt, p.Id, dienst.Heute, ct);
            if (normal is null)
            {
                return Antworten.Ungueltig(Was, "normale", problem!);
            }
        }
        var art = (await dienst.AusgabeAsync(await dienst.AkteAsync(p, ct), ct)).ArtVorschlag;
        // Eine Ablehnung verbraucht keine Nummer; sie fällt nur an, wenn wirklich ein neues Protokoll beginnt.
        var neu = offen is null ? (await nummern.NaechsteAsync(Pruefmittelregeln.Vorgangskreis, ct)).Text : null;
        var vorgang = "";
        var angelegt = false;
        var (nein, _) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            var v = a.Vorgaenge.Find(x => x.Status == Vorgangsstatus.InArbeit);
            if (v is null)
            {
                if (neu is null)
                {
                    return Antworten.Konflikt(Was, null);
                }
                if (Messprotokoll.Einwand(a.Mittel) is { } jetzt)
                {
                    return PruefmittelEndpunkte.Geht(jetzt);
                }
                v = Messprotokoll.Beginnen(a.Mittel, art, neu, dienst.Benutzer, dienst.Jetzt, dienst.Heute);
                db.Vorgaenge.Add(v);
                angelegt = true;
            }
            vorgang = v.Nummer;
            if (normal is not null && !v.Normale.Exists(n => n.Nummer == normal.Nummer))
            {
                v.Normale.Add(normal);
                if (!angelegt)
                {
                    Antworten.NaechsteVersion(db, v, v.Version);
                }
            }
            return null;
        }, ct, nurVorgang: true);
        if (nein is not null)
        {
            return nein;
        }
        var ausgabe = await AusgabeAsync(vorgang, db, dienst, ct);
        return angelegt ? Results.Created($"/api/pruefmittel/kalibrierungen/{vorgang}", ausgabe) : Results.Ok(ausgabe);
    }

    private static async Task<IResult> NormalDazu(string vorgang, Normaleingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (await db.Vorgaenge.AsNoTracking().FirstOrDefaultAsync(v => v.Nummer == vorgang && v.MitProtokoll, ct) is not { } bisher)
        {
            return Antworten.NichtGefunden(Was, vorgang);
        }
        var (normal, problem) = await NormalAsync(db, Pruefmittelregeln.Leer(e.Nummer) ?? "", bisher.PruefmittelId, dienst.Heute, ct);
        return normal is null ? Antworten.Ungueltig(Was, "normale", problem!) : await AendernAsync(vorgang, null, db, dienst, (_, v) =>
        {
            if (v.Normale.Exists(n => n.Nummer == normal.Nummer))
            {
                return false;
            }
            v.Normale.Add(normal);
            return true;
        }, ct);
    }

    /// <summary>Ein irrtümlich gescanntes Normal geht weg. Fällt eines aus, an dem schon gemessen worden ist, bleibt es: Sonst stünde im Nachweis ein anderes als das benutzte.</summary>
    private static async Task<IResult> NormalWeg(string vorgang, string normal, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        if (await db.Vorgaenge.AsNoTracking().FirstOrDefaultAsync(v => v.Nummer == vorgang && v.MitProtokoll, ct) is not { } bisher)
        {
            return Antworten.NichtGefunden(Was, vorgang);
        }
        var (_, problem) = await NormalAsync(db, normal, bisher.PruefmittelId, bisher.Datum, ct);
        return await AendernAsync(vorgang, null, db, dienst, (_, v) => v.Normale.RemoveAll(n => n.Nummer == normal) > 0, ct,
            (_, v) => problem is not null && v.Normale.Exists(n => n.Nummer == normal) && v.Messwerte.Exists(m => (m.Vorgefunden ?? m.Hinterlassen) is not null) ? PruefmittelEndpunkte.Geht($"{normal}: {problem} {NeuMessen}") : null);
    }

    /// <summary>Ein angefangenes Protokoll beiseitelegen. Es bleibt mit seinen Werten als storniert im Verlauf; ein eingereichtes nimmt nur ein Storno zurück.</summary>
    /// <remarks>Mit durchgefallenem Messpunkt nur mit einer Entscheidung über das Prüfmittel: Sonst ginge es stillschweigend zurück in die Halle.</remarks>
    private static Task<IResult> Verwerfen(string vorgang, Verwerfeneingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var grund = Pruefmittelregeln.Leer(e.Grund);
        return AendernAsync(vorgang, e.Version, db, dienst, (a, v) =>
        {
            (v.Status, v.Stornogrund, v.StorniertVon, v.StorniertAm) = (Vorgangsstatus.Storniert, grund ?? "Messprotokoll verworfen", dienst.Benutzer, dienst.Jetzt);
            if (e.Sperren == true && Entscheiden(a, v))
            {
                NichtBestanden(dienst, a, v);
            }
            return true;
        }, ct, (a, v) => grund?.Length > Pruefmittelregeln.GrundMaxLaenge ? Antworten.Ungueltig(Was, "grund", $"Höchstens {Pruefmittelregeln.GrundMaxLaenge} Zeichen.")
            : !Entscheiden(a, v) || e.Sperren == true ? null
            : e.Sperren is null ? Antworten.Ungueltig(Was, "sperren", "Ein Messpunkt ist nicht bestanden. Bitte entscheiden, ob das Prüfmittel gesperrt wird.")
            : grund is null ? Antworten.Ungueltig(Was, "grund", "Bitte kurz begründen, warum es nicht gesperrt wird, z. B. „falsch abgelesen“.")
            : null, nurVorgang: e.Sperren != true);
    }

    /// <summary>Was schon gesperrt ist, bleibt es; dort gibt es nichts zu entscheiden.</summary>
    private static bool Entscheiden(Akte a, KalibriervorgangEintrag v) => a.Mittel.Status is not (Pruefmittelstatus.Gesperrt or Pruefmittelstatus.Verloren or Pruefmittelstatus.Ausgemustert) && Messprotokoll.Durchgefallen(v);

    private static void NichtBestanden(Pruefmitteldienst dienst, Akte a, KalibriervorgangEintrag v) => dienst.Melden(a, Sperrgrund.Unplausibel, $"Messprotokoll {v.Nummer} nicht bestanden", Bezug(v));

    /// <summary>Ändert ein Protokoll in Arbeit unter der Sperre des Prüfmittels. Ohne Version für Schritte, die sich gefahrlos wiederholen lassen.</summary>
    /// <param name="tun">false, wenn schon alles so ist.</param>
    /// <param name="einwand">Warum es hier nicht geht; null = es geht.</param>
    private static async Task<IResult> AendernAsync(string vorgang, int? version, PruefmittelDbContext db, Pruefmitteldienst dienst, Func<Akte, KalibriervorgangEintrag, bool> tun, CancellationToken ct, Func<Akte, KalibriervorgangEintrag, IResult?>? einwand = null, bool nurVorgang = true)
    {
        if (await MittelAsync(vorgang, db, ct) is not { } nummer)
        {
            return Antworten.NichtGefunden(Was, vorgang);
        }
        var (problem, _) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            var v = a.Vorgaenge.Single(x => x.Nummer == vorgang);
            if (version is { } gelesen && gelesen != v.Version)
            {
                return Antworten.Konflikt(Was, v.Version);
            }
            if (v.Status != Vorgangsstatus.InArbeit)
            {
                return KalibrierungEndpunkte.Fest(v);
            }
            if (einwand?.Invoke(a, v) is { } nein)
            {
                return nein;
            }
            if (tun(a, v))
            {
                Antworten.NaechsteVersion(db, v, v.Version);
            }
            return null;
        }, ct, nurVorgang);
        return problem ?? Results.Ok(await AusgabeAsync(vorgang, db, dienst, ct));
    }

    private static Task<string?> MittelAsync(string vorgang, PruefmittelDbContext db, CancellationToken ct) =>
        db.Vorgaenge.AsNoTracking().Where(v => v.Nummer == vorgang && v.MitProtokoll).Join(db.Pruefmittel, v => v.PruefmittelId, p => p.Id, (v, p) => p.Nummer).FirstOrDefaultAsync(ct);

    // ---- Messwerte, Einreichen, Abschließen ----

    private static async Task<IResult> Sichern(string vorgang, Protokolleingabe e, PruefmittelDbContext db, Pruefmitteldienst dienst, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.Schritt == Protokollschritt.Abschliessen && !await rechte.HatAsync(PruefmittelBerechtigungen.Abschliessen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, PruefmittelBerechtigungen.Abschliessen);
        }
        var stand = await db.Vorgaenge.AsNoTracking().Include(v => v.Messwerte).Include(v => v.Normale).AsSplitQuery().FirstOrDefaultAsync(v => v.Nummer == vorgang && v.MitProtokoll, ct);
        if (stand is null || await MittelAsync(vorgang, db, ct) is not { } nummer)
        {
            return Antworten.NichtGefunden(Was, vorgang);
        }
        if (Ungueltig(stand, e) is { Count: > 0 } fehler)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        // Schon so gesichert: Die Antwort ist verloren gegangen, oder jemand hat doppelt getippt.
        if (stand.Status == Ziel(e.Schritt) && Gleich(stand, e))
        {
            return Results.Ok(await AusgabeAsync(vorgang, db, dienst, ct));
        }
        var typen = await dienst.TypenAsync(ct);
        var messtag = Werte(stand, e) ? dienst.Heute : stand.Datum;
        var normale = e.Schritt == Protokollschritt.Messen ? [] : await NormaleErneutAsync(db, stand, messtag, ct);
        var (problem, _) = await dienst.SchreibenAsync(nummer, null, a =>
        {
            var v = a.Vorgaenge.Single(x => x.Nummer == vorgang);
            if (v.Version != e.Version)
            {
                return Antworten.Konflikt(Was, v.Version);
            }
            if (v.Status is not (Vorgangsstatus.InArbeit or Vorgangsstatus.Erfasst))
            {
                return KalibrierungEndpunkte.Fest(v);
            }
            if (Artwahl(a.Mittel, v, e) is { } artfehler)
            {
                return Antworten.Ungueltig(Was, "art", artfehler);
            }
            if (e.Schritt == Protokollschritt.Messen && v.Status == Vorgangsstatus.Erfasst && a.Vorgaenge.Exists(x => x.Status == Vorgangsstatus.InArbeit))
            {
                return PruefmittelEndpunkte.Geht("Für dieses Prüfmittel ist schon ein anderes Messprotokoll angefangen.");
            }
            // Zwischen Beginn und Einreichen gesperrt: Ein Teil der Werte kann von vor dem Sturz stammen. Ein nachgereichter Wert macht auch ein eingereichtes nicht neu.
            if (e.Schritt != Protokollschritt.Messen && (v.Status == Vorgangsstatus.InArbeit || Werte(v, e)) && a.Meldungen.Find(m => m.Zeit > v.ErfasstAm && m.Bezug != Bezug(v) && m.FreigegebenAm is null) is { } meldung)
            {
                return PruefmittelEndpunkte.Geht($"Das Prüfmittel ist während der Messung gesperrt worden ({Lebenslauf.Sperrtext(meldung.Grund, meldung.Text)}). Bitte dieses Protokoll verwerfen und neu messen.");
            }
            v.Weg = Messprotokoll.Weg(a.Mittel);
            Uebernehmen(v, e, messtag);
            if (e.Schritt != Protokollschritt.Messen)
            {
                if (Unfertig(a.Mittel, v, e.Schritt, typen, normale) is { Count: > 0 } fehlt)
                {
                    return Antworten.Ungueltig(Was, fehlt);
                }
                v.Entscheidungsgrund = e.Schritt == Protokollschritt.Abschliessen && Messprotokoll.NichtEindeutig(v) ? Pruefmittelregeln.Leer(e.Entscheidungsgrund) : null;
                Messprotokoll.Bewerten(v);
            }
            if (e.Schritt == Protokollschritt.Abschliessen)
            {
                Eigene(db, a, v);
                KalibrierungEndpunkte.Abschliessen(db, dienst, a, v);
            }
            else
            {
                v.Status = Ziel(e.Schritt);
                if (e.Schritt == Protokollschritt.Einreichen)
                {
                    // Bis zur Bewertung soll niemand mit etwas messen, das gerade durchgefallen ist. Neue Werte heben die Sperre nicht auf: Darüber urteilt, wer abschließt.
                    Pruefmitteldienst.NeuRechnen(a);
                    if (v.Hinterlassen == Kalibrierurteil.NichtBestanden)
                    {
                        NichtBestanden(dienst, a, v);
                    }
                }
            }
            Antworten.NaechsteVersion(db, v, e.Version);
            return null;
        }, ct, nurVorgang: e.Schritt == Protokollschritt.Messen && stand.Status == Vorgangsstatus.InArbeit);
        return problem ?? Results.Ok(await AusgabeAsync(vorgang, db, dienst, ct));
    }

    private static Vorgangsstatus Ziel(Protokollschritt s) => s switch
    {
        Protokollschritt.Abschliessen => Vorgangsstatus.Abgeschlossen,
        Protokollschritt.Einreichen => Vorgangsstatus.Erfasst,
        _ => Vorgangsstatus.InArbeit,
    };

    private static string Bezug(KalibriervorgangEintrag v) => $"{PruefmittelModule.Kennung}/{KalibriervorgangEintrag.Objektart}/{v.Nummer}";

    /// <summary>Nimmt die Meldung zurück, die dieses Protokoll beim Einreichen selbst ausgelöst hat. Nur beim Abschließen und beim Storno: Ab dann zählt sein Ergebnis.</summary>
    internal static void Eigene(PruefmittelDbContext db, Akte a, KalibriervorgangEintrag v)
    {
        var bezug = Bezug(v);
        db.Meldungen.RemoveRange(a.Meldungen.Where(m => m.Bezug == bezug));
        a.Meldungen.RemoveAll(m => m.Bezug == bezug);
    }

    private static bool Gleich(KalibriervorgangEintrag v, Protokolleingabe e) =>
        (e.Art ?? v.Art) == v.Art && Pruefmittelregeln.Leer(e.Pruefer) == v.Pruefer && e.Temperatur == v.Temperatur && e.Feuchte == v.Feuchte && e.Messunsicherheit == v.Messunsicherheit && e.Justiert == v.Justiert
        && (e.Schritt != Protokollschritt.Abschliessen || Pruefmittelregeln.Leer(e.Entscheidungsgrund) == v.Entscheidungsgrund)
        && Pruefmittelregeln.Leer(e.Bemerkung) == v.Bemerkung && Pruefmittelregeln.Leer(e.Rueckwirkung) == v.Rueckwirkung && !Werte(v, e);

    /// <summary>Bringt die Eingabe andere Messwerte mit?</summary>
    private static bool Werte(KalibriervorgangEintrag v, Protokolleingabe e) =>
        (e.Werte ?? []).Any(w => v.Messwerte.Find(m => m.Nr == w.Nr) is { } m && (m.Vorgefunden != w.Vorgefunden || m.Hinterlassen != (e.Justiert ? w.Hinterlassen : null))) || (!e.Justiert && v.Messwerte.Exists(m => m.Hinterlassen is not null));

    /// <summary>Fehler einzelner Felder; Messwerte heißen <c>vorgefunden1</c> oder <c>hinterlassen1</c>.</summary>
    private static Dictionary<string, string> Ungueltig(KalibriervorgangEintrag v, Protokolleingabe e)
    {
        var f = new Dictionary<string, string>();
        if (!Enum.IsDefined(e.Schritt) || (e.Art is { } art && !Enum.IsDefined(art)))
        {
            f["art"] = "Bitte die Art wählen.";
        }
        Stammpruefung.Text(f, "pruefer", e.Pruefer);
        Stammpruefung.Text(f, "entscheidungsgrund", e.Entscheidungsgrund, Pruefmittelregeln.GrundMaxLaenge);
        Stammpruefung.Text(f, "rueckwirkung", e.Rueckwirkung, Pruefmittelregeln.BemerkungMaxLaenge);
        Stammpruefung.Text(f, "bemerkung", e.Bemerkung, Pruefmittelregeln.BemerkungMaxLaenge);
        foreach (var (feld, meldung) in new[] { ("temperatur", Stammpruefung.Temperatur(e.Temperatur)), ("feuchte", Stammpruefung.Feuchte(e.Feuchte)), ("messunsicherheit", Stammpruefung.Unsicherheit(e.Messunsicherheit)) })
        {
            if (meldung is not null)
            {
                f[feld] = meldung;
            }
        }
        if (e.Werte?.Any(w => w is null) == true)
        {
            f["werte"] = "Ein Eintrag der Liste ist leer.";
            return f;
        }
        foreach (var w in e.Werte ?? [])
        {
            if (!v.Messwerte.Exists(m => m.Nr == w.Nr))
            {
                f["werte"] = $"Den Messpunkt {w.Nr} gibt es in diesem Protokoll nicht.";
            }
            foreach (var (feld, wert) in new[] { ("vorgefunden", w.Vorgefunden), ("hinterlassen", w.Hinterlassen) })
            {
                if (Stammpruefung.Messwert(wert) is { } meldung)
                {
                    f[$"{feld}{w.Nr}"] = meldung;
                }
            }
        }
        return f;
    }

    private static string? Artwahl(PruefmittelEintrag p, KalibriervorgangEintrag v, Protokolleingabe e) => (e.Art ?? v.Art) switch
    {
        // Mit ihr entfiele die Frage nach den Teilen, die seit der letzten guten Kalibrierung geprüft worden sind.
        Kalibrierart.Erstpruefung when p.FaelligAm is not null => "Das Prüfmittel ist schon in Gebrauch. Bitte „Regelmäßig“ oder „Außer der Reihe“ wählen.",
        not Kalibrierart.Zwischenpruefung when Messprotokoll.NurZwischenpruefung(p) => "Dieses Prüfmittel muss zum Kalibrieren außer Haus. Hier geht nur eine Zwischenprüfung; die Frist bleibt.",
        _ => null,
    };

    private static void Uebernehmen(KalibriervorgangEintrag v, Protokolleingabe e, DateOnly messtag)
    {
        (v.Art, v.Pruefer, v.Datum) = (e.Art ?? v.Art, Pruefmittelregeln.Leer(e.Pruefer), messtag);
        (v.Temperatur, v.Feuchte, v.Messunsicherheit, v.Justiert) = (e.Temperatur, e.Feuchte, e.Messunsicherheit, e.Justiert);
        (v.Rueckwirkung, v.Bemerkung) = (Pruefmittelregeln.Leer(e.Rueckwirkung), Pruefmittelregeln.Leer(e.Bemerkung));
        foreach (var w in e.Werte ?? [])
        {
            var m = v.Messwerte.Find(x => x.Nr == w.Nr)!;
            (m.Vorgefunden, m.Hinterlassen) = (w.Vorgefunden, w.Hinterlassen);
        }
        if (!v.Justiert)
        {
            v.Messwerte.ForEach(m => m.Hinterlassen = null);
        }
        // Solange gemessen wird, steht kein Urteil im Verlauf.
        (v.Vorgefunden, v.Hinterlassen, v.GroessteAbweichung, v.Fehlergrenze, v.Entscheidungsgrund) = (null, null, null, null, null);
    }

    private static Dictionary<string, string> Unfertig(PruefmittelEintrag p, KalibriervorgangEintrag v, Protokollschritt schritt, IReadOnlyList<Pruefmitteltyp> typen, IReadOnlyDictionary<string, (VerwendetesNormalEintrag? Normal, string? Problem)> normale)
    {
        var f = Messprotokoll.Fehlt(v, typen);
        foreach (var n in v.Normale)
        {
            var (jetzt, problem) = normale.GetValueOrDefault(n.Nummer);
            if (jetzt is null)
            {
                f["normale"] = problem is null ? $"{n.Nummer} ist gerade erst dazugekommen. Bitte noch einmal senden." : $"{n.Nummer}: {problem} {(v.Status == Vorgangsstatus.Erfasst ? "Zuerst „Weiter messen“ antippen. " : "")}{NeuMessen}";
                continue;
            }
            // Ist die Kalibrierung des Normals inzwischen storniert, trägt die davor die Rückführung.
            (n.Kalibrierung, n.Zeugnisnummer, n.Labor, n.KalibriertAm, n.GueltigBis) = (jetzt.Kalibrierung, jetzt.Zeugnisnummer, jetzt.Labor, jetzt.KalibriertAm, jetzt.GueltigBis);
        }
        if (schritt == Protokollschritt.Abschliessen && f.Count == 0)
        {
            if (p.IntervallMonate is null)
            {
                f["intervallMonate"] = "Bitte zuerst am Prüfmittel das Intervall eintragen, sonst gibt es keine nächste Fälligkeit.";
            }
            var gut = Messprotokoll.Vorgefunden(v) == Punkturteil.Bestanden;
            if (!gut && v.Art != Kalibrierart.Erstpruefung && v.Rueckwirkung is null)
            {
                f["rueckwirkung"] = "Bitte angeben, was mit den Teilen ist, die seit der letzten guten Kalibrierung damit geprüft worden sind.";
            }
        }
        return f;
    }

    // ---- Normale ----

    /// <summary>Normal mit seiner Rückführung oder der Grund, warum es nicht geht. Nimmt die Nummer oder den Code vom Etikett.</summary>
    /// <param name="messtag">An diesem Tag muss es in der Frist sein.</param>
    private static async Task<(VerwendetesNormalEintrag? Normal, string? Problem)> NormalAsync(PruefmittelDbContext db, string eingabe, Guid zuKalibrieren, DateOnly messtag, CancellationToken ct)
    {
        var gesucht = Scancode.Lies(eingabe) is { Art: Scancode.Pruefmittel } code ? code.Schluessel : eingabe;
        string[] schreibweisen = [gesucht, gesucht.ToUpperInvariant()];
        var n = await db.Pruefmittel.AsNoTracking().FirstOrDefaultAsync(p => schreibweisen.Contains(p.Nummer), ct);
        if (n is null)
        {
            return (null, $"Das Prüfmittel {gesucht} gibt es nicht.");
        }
        if (n.Id == zuKalibrieren)
        {
            return (null, "Ein Prüfmittel lässt sich nicht gegen sich selbst kalibrieren.");
        }
        if (Pruefmittelregeln.NormalHindernis(n.Stand, messtag) is { } hindernis)
        {
            return (null, hindernis);
        }
        var zeugnis = await db.Vorgaenge.AsNoTracking()
            .Where(v => v.PruefmittelId == n.Id && v.Status == Vorgangsstatus.Abgeschlossen && v.Hinterlassen == Kalibrierurteil.Bestanden && v.Datum <= messtag && (v.Art != Kalibrierart.Zwischenpruefung || v.Weg == Kalibrierweg.NurZwischenpruefung))
            .OrderByDescending(v => v.Datum).ThenByDescending(v => v.AbgeschlossenAm).FirstOrDefaultAsync(ct);
        if (zeugnis is null)
        {
            return (null, "Für dieses Normal ist noch keine Kalibrierung eingetragen. Ohne sein Zeugnis fehlt die Rückführung.");
        }
        // Nach dem Messtag neu kalibriert: Für ihn gilt die Frist des Zeugnisses von damals, nicht die neue.
        var gueltigBis = zeugnis.NaechsteFaelligkeit < n.FaelligAm ? zeugnis.NaechsteFaelligkeit : n.FaelligAm;
        return Pruefmittelregeln.NormalHindernis(n.Stand with { FaelligAm = gueltigBis }, messtag) is { } damals
            ? (null, damals)
            : (new() { Nummer = n.Nummer, Bezeichnung = n.Bezeichnung, Typ = n.Typ, Seriennummer = n.Seriennummer, Kalibrierung = zeugnis.Nummer, Zeugnisnummer = zeugnis.Zeugnisnummer, Labor = zeugnis.Pruefer, KalibriertAm = zeugnis.Datum, GueltigBis = gueltigBis }, null);
    }

    private static async Task<Dictionary<string, (VerwendetesNormalEintrag? Normal, string? Problem)>> NormaleErneutAsync(PruefmittelDbContext db, KalibriervorgangEintrag v, DateOnly messtag, CancellationToken ct)
    {
        var ergebnis = new Dictionary<string, (VerwendetesNormalEintrag?, string?)>(StringComparer.Ordinal);
        foreach (var n in v.Normale)
        {
            ergebnis[n.Nummer] = await NormalAsync(db, n.Nummer, v.PruefmittelId, messtag, ct);
        }
        return ergebnis;
    }

    // ---- Ausgabe ----

    public static async Task<Vorgangsausgabe?> AusgabeAsync(string vorgang, PruefmittelDbContext db, Pruefmitteldienst dienst, CancellationToken ct)
    {
        var v = await db.Vorgaenge.AsNoTracking().Include(x => x.Messwerte).Include(x => x.Normale).AsSplitQuery().FirstOrDefaultAsync(x => x.Nummer == vorgang, ct);
        var p = v is null ? null : await db.Pruefmittel.AsNoTracking().Where(x => x.Id == v.PruefmittelId).Select(x => new { x.Nummer, x.Bezeichnung, x.Seriennummer, x.Status }).FirstOrDefaultAsync(ct);
        if (v is null || p is null)
        {
            return null;
        }
        Protokollausgabe? protokoll = null;
        if (v.MitProtokoll)
        {
            var hindernisse = v.Status is Vorgangsstatus.InArbeit or Vorgangsstatus.Erfasst
                ? (await NormaleErneutAsync(db, v, v.Datum, ct)).Where(n => n.Value.Problem is not null).ToDictionary(n => n.Key, n => n.Value.Problem!) : [];
            protokoll = Messprotokoll.Ausgabe(v, await dienst.TypenAsync(ct), hindernisse);
        }
        var kosten = v.Sendung is { } sendung ? await db.Positionen.AsNoTracking().Where(x => x.PruefmittelId == v.PruefmittelId && x.Sendung!.Nummer == sendung).Select(x => x.KostenEuro).FirstOrDefaultAsync(ct) : v.KostenEuro;
        return new(p.Nummer, p.Bezeichnung, p.Seriennummer, p.Status is Pruefmittelstatus.Gesperrt or Pruefmittelstatus.Verloren, Vorgangszeile.Aus(v, kosten), protokoll);
    }
}
