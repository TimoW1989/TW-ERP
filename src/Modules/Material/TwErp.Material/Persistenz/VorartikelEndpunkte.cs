using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Ansicht der Arbeitsliste MM05.</summary>
public enum Vorartikelansicht
{
    Offen,
    Archivvorschlag,
    Archiviert,
}

/// <summary>Einzelne Anlage in MM05; Felder wie <see cref="Vorartikelauftrag"/>, Prüfung am Feld.</summary>
public sealed record VorartikelEingabe(string? Kunde, string? Zeichnungsnummer, string? Index, string? Bezeichnung, string? Vorlage, string? Werkstoff = null, string? KundenSachnummer = null);

/// <summary>Ergebnis der Anlage: Befund, Artikelnummer, Index und Hinweise.</summary>
public sealed record VorartikelAntwort(string Befund, string Artikel, string Index, string Status, IReadOnlyList<string> Hinweise);

/// <summary>Zeile der Arbeitsliste. <paramref name="Fehlend"/>: was zur Freigabe noch fehlt (leer = freigebbar).</summary>
public sealed record Vorartikelzeile(Guid Id, string Nummer, string Bezeichnung, string? Kunde, string? Zeichnungsnummer, string? Index, string? Indexstatus, int WeitereIndizes,
    string? VorlageBezeichnung, string? Werkstoff, string? KundenSachnummer, bool Gesperrt, IReadOnlyList<string> Fehlend, DateTimeOffset ZuletztAm, int Version);

/// <summary>Arbeitsliste mit Zählern je Ansicht und der Archivfrist des Mandanten.</summary>
public sealed record Vorartikelliste(IReadOnlyList<Vorartikelzeile> Zeilen, int Gesamt, int Offen, int Archivvorschlag, int Archiviert, int ArchivfristMonate, int EinstellungVersion);

/// <summary>Was zur Freigabe fehlt (Feld → Klartext) und Hinweise; <paramref name="Freigebbar"/> = nichts fehlt.</summary>
public sealed record Freigabestand(bool Freigebbar, IReadOnlyDictionary<string, string> Fehlend, IReadOnlyList<string> Hinweise);

/// <summary>
/// Freigabe zum Auftrag; <paramref name="Index"/> = bestellter Index, leer = der aktuelle. <paramref name="IndexFreigeben"/>: den
/// Index (ohne Angabe den jüngsten in Arbeit) im selben Schritt freigeben, braucht <c>material.index.freigeben</c>.
/// </summary>
public sealed record Freigabeauftrag(int Version, string? Index = null, bool IndexFreigeben = false);

public sealed record Artikelversion(Guid Id, int Version);

public sealed record Archivauftrag(IReadOnlyList<Artikelversion>? Artikel);

public sealed record Archivergebnis(IReadOnlyList<string> Archiviert, IReadOnlyList<string> Uebersprungen);

public sealed record MaterialeinstellungEingabe(int ArchivfristMonate, int Version);

/// <summary>
/// Vorartikel unter <c>/api/material/vorartikel</c> (Arbeitsliste MM05, Anlage, Archiv) und der Statuswechsel am Artikel:
/// <c>…/artikel/{id}/freigabe</c>, <c>/freigeben</c>, <c>/wiederaufnehmen</c> (Konzept Anfragebearbeitung 3).
/// </summary>
internal static class VorartikelEndpunkte
{
    private const string Was = "Artikel";
    private const int Hoechstens = 200;

    public static void MapVorartikel(this RouteGroupBuilder api)
    {
        api.MapGet("/vorartikel", Liste).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen);
        api.MapPost("/vorartikel", Anlegen).Berechtigung(MaterialBerechtigungen.VorartikelAnlegen);
        api.MapPost("/vorartikel/archivieren", Archivieren).Berechtigung(MaterialBerechtigungen.ArtikelArchivieren);
        api.MapPut("/vorartikel/einstellung", Einstellung).Berechtigung(MaterialBerechtigungen.ArtikelArchivieren);
        api.MapGet("/artikel/{id:guid}/freigabe", Freigabe).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/artikel/{id:guid}/freigeben", Freigeben).Berechtigung(MaterialBerechtigungen.ArtikelFreigeben).PrueftSelbst(MaterialBerechtigungen.IndexFreigeben);
        api.MapPost("/artikel/{id:guid}/wiederaufnehmen", Wiederaufnehmen).Berechtigung(MaterialBerechtigungen.ArtikelArchivieren);
    }

    private static async Task<IResult> Anlegen(VorartikelEingabe e, IVorartikel vorartikel, CancellationToken ct)
    {
        var r = await vorartikel.AnlegenOderFindenAsync(
            new Vorartikelauftrag(e.Kunde ?? "", e.Zeichnungsnummer ?? "", e.Index ?? "", e.Bezeichnung ?? "", e.Vorlage ?? "", e.Werkstoff, e.KundenSachnummer), ct);
        if (r.Befund == Vorartikelbefund.Abgelehnt)
        {
            return Antworten.Ungueltig("Vorartikel", r.Fehler);
        }
        var antwort = new VorartikelAntwort(r.Befund.ToString(), r.Artikel!, r.Index!, r.Status!, r.Hinweise);
        return r.Befund == Vorartikelbefund.Angelegt ? Results.Created($"/api/material/artikel?nummer={r.Artikel}", antwort) : Results.Ok(antwort);
    }

    /// <summary>
    /// Arbeitsliste, höchstens 200 Zeilen (mit Gesamtzahl): offene mit der jüngsten Anfrage zuerst, Archivvorschläge mit der
    /// ältesten. Vorgeschlagen wird, was seit der Frist weder angefragt noch geändert wurde und in keinem Beleg offen ist.
    /// </summary>
    private static async Task<IResult> Liste(string? suche, Vorartikelansicht? ansicht, MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, CancellationToken ct)
    {
        var einstellung = await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new EinstellungEintrag();
        var grenze = Vorartikelregeln.Archivgrenze(DateTimeOffset.UtcNow, einstellung.ArchivfristMonate);
        var alle = db.Artikel.AsNoTracking();
        var offen = alle.Where(a => a.Status == nameof(Artikelstatus.Vorartikel));
        var vorschlag = offen.Where(a => a.GeaendertAm < grenze && (a.AngefragtAm == null || a.AngefragtAm < grenze));
        var archiviert = alle.Where(a => a.Status == nameof(Artikelstatus.Archiviert));
        var belegt = await BelegtAsync(verwendung, await vorschlag.Select(a => a.Nummer).ToListAsync(ct), ct);
        vorschlag = vorschlag.Where(a => !belegt.Contains(a.Nummer));

        var abfrage = (ansicht ?? Vorartikelansicht.Offen) switch
        {
            Vorartikelansicht.Archivvorschlag => vorschlag.OrderBy(a => a.AngefragtAm ?? a.GeaendertAm).ThenBy(a => a.Nummer).AsQueryable(),
            Vorartikelansicht.Archiviert => archiviert.OrderByDescending(a => a.GeaendertAm).ThenByDescending(a => a.Nummer),
            _ => offen.OrderByDescending(a => a.AngefragtAm ?? a.GeaendertAm).ThenByDescending(a => a.Nummer),
        };
        foreach (var wort in Suchtext.Woerter(suche))
        {
            abfrage = abfrage.Where(await ArtikelEndpunkte.PasstAsync(db, wort, ct));
        }
        var gesamt = await abfrage.CountAsync(ct);
        var artikel = await abfrage.Take(Hoechstens).Include(a => a.Einheiten).Include(a => a.Indizes).ToListAsync(ct);
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        return Results.Ok(new Vorartikelliste([.. artikel.Select(a => Zeile(a, werkstoffe))], gesamt,
            await offen.CountAsync(ct), await vorschlag.CountAsync(ct), await archiviert.CountAsync(ct), einstellung.ArchivfristMonate, einstellung.Version));
    }

    private static async Task<HashSet<string>> BelegtAsync(IEnumerable<IArtikelverwendung> verwendung, IReadOnlyCollection<string> nummern, CancellationToken ct)
    {
        var belegt = new HashSet<string>(StringComparer.Ordinal);
        foreach (var v in verwendung)
        {
            belegt.UnionWith((await v.VerwendungAsync(nummern, ct)).Keys);
        }
        return belegt;
    }

    private static Vorartikelzeile Zeile(ArtikelEintrag a, IReadOnlyDictionary<Guid, WerkstoffEintrag> werkstoffe)
    {
        var w = a.WerkstoffId is { } id ? werkstoffe.GetValueOrDefault(id) : null;
        var neuester = a.Indizes.OrderByDescending(i => i.ErstelltAm).ThenByDescending(i => i.Index, StringComparer.Ordinal).FirstOrDefault();
        var vorlage = Artikelvorlagen.Finde(a.Vorlage);
        var feldfehler = vorlage is null ? [] : Artikelvorlagen.Pruefe(vorlage, Artikelpruefung.Vorlagenwerte(Artikelpruefung.EingabeAus(a, w?.Nummer), w?.Art == nameof(Werkstoffart.Kunststoff)));
        var fehlend = a.Status == nameof(Artikelstatus.Vorartikel)
            ? Vorartikelregeln.Freigabehindernisse(Artikelstatus.Vorartikel, a.Gesperrt, feldfehler, HatStueckgewicht(ArtikelEndpunkte.Umrechnung(a)), [.. a.Indizes], null)
            : [];
        return new(a.Id, a.Nummer, a.Bezeichnung, a.Kunde, a.Zeichnungsnummer, neuester?.Index, neuester?.Status.ToString(), Math.Max(0, a.Indizes.Count - 1),
            vorlage?.Bezeichnung, w?.Bezeichnung, a.KundenSachnummer, a.Gesperrt, [.. fehlend.Keys.Select(Kurz)], a.AngefragtAm > a.GeaendertAm ? a.AngefragtAm.Value : a.GeaendertAm, a.Version);
    }

    /// <summary>Kurzname des fehlenden Feldes für die Liste; den ganzen Satz zeigt der Artikel.</summary>
    private static string Kurz(string feld) => feld switch
    {
        "werkstoff" => "Werkstoff",
        "stueckgewichtKg" => "Stückgewicht",
        "index" => "Indexfreigabe",
        "zeichnungsnummer" => "Zeichnungsnummer",
        "gesperrt" => "Sperre aufheben",
        _ => feld,
    };

    /// <summary>Stückgewicht von Hand oder über eine Umrechnung Stk ↔ kg.</summary>
    internal static bool HatStueckgewicht(Artikelumrechnung u) => Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", u).Ok;

    private static async Task<ArtikelEintrag?> LadenAsync(MaterialDbContext db, Guid id, CancellationToken ct) =>
        await db.Artikel.Include(x => x.Einheiten).Include(x => x.Indizes).FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <summary>Alle Regeln einer Neuanlage plus Stückgewicht und freigegebener Index; Hinweise auf dieselbe Zeichnung bei anderen Kunden.</summary>
    private static async Task<(Dictionary<string, string> Fehlend, List<string> Hinweise)> FreigabestandAsync(ArtikelEintrag a, string? index, MaterialDbContext db, IZaehleinheiten zaehleinheiten, CancellationToken ct)
    {
        var werkstoff = a.WerkstoffId is { } w ? await db.Werkstoffe.AsNoTracking().Where(x => x.Id == w).Select(x => x.Nummer).FirstOrDefaultAsync(ct) : null;
        var (fehler, _) = await Artikelpruefung.PruefeAsync(db, await ArtikelEndpunkte.ZaehleinheitenAsync(zaehleinheiten, ct), Artikelpruefung.EingabeAus(a, werkstoff), a, ct, freigabe: true);
        return (Vorartikelregeln.Freigabehindernisse(Enum.Parse<Artikelstatus>(a.Status), a.Gesperrt, fehler, HatStueckgewicht(ArtikelEndpunkte.Umrechnung(a)), [.. a.Indizes], index),
            await Vorartikeldienst.FremdeAsync(db, a.KundeSchluessel, a.ZeichnungSchluessel, a.Id, ct));
    }

    private static async Task<IResult> Freigabe(Guid id, string? index, MaterialDbContext db, IZaehleinheiten zaehleinheiten, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        var (fehlend, hinweise) = await FreigabestandAsync(a, index, db, zaehleinheiten, ct);
        return Results.Ok(new Freigabestand(fehlend.Count == 0, fehlend, hinweise));
    }

    /// <summary>Vorartikel → Freigegeben mit Ereignis <see cref="ArtikelFreigegeben"/> in derselben Transaktion; ab jetzt ist die Vorlage fest.</summary>
    private static async Task<IResult> Freigeben(Guid id, Freigabeauftrag e, MaterialDbContext db, IZaehleinheiten zaehleinheiten, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (e.IndexFreigeben && !await rechte.HatAsync(MaterialBerechtigungen.IndexFreigeben, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, MaterialBerechtigungen.IndexFreigeben);
        }
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (e.IndexFreigeben)
        {
            ArtikelindexEndpunkte.MitArtikelFreigeben(db, a, e.Index);
        }
        var (fehlend, _) = await FreigabestandAsync(a, e.Index, db, zaehleinheiten, ct);
        if (fehlend.Count > 0)
        {
            return Antworten.Ungueltig("Freigabe", fehlend);
        }
        var index = a.Indizes.FirstOrDefault(i => string.Equals(i.Index, e.Index?.Trim(), StringComparison.OrdinalIgnoreCase))?.Index
            ?? a.Zeichnungsindex ?? a.Indizes.First(i => i.Status == Indexstatus.Freigegeben).Index;
        a.Status = nameof(Artikelstatus.Freigegeben);
        a.GeaendertAm = DateTimeOffset.UtcNow;
        db.Veroeffentlichen(new ArtikelFreigegeben(a.Nummer, index));
        return await SichernAsync(db, a, e.Version, ct);
    }

    private static async Task<IResult> Wiederaufnehmen(Guid id, Freigabeauftrag e, MaterialDbContext db, CancellationToken ct)
    {
        if (await LadenAsync(db, id, ct) is not { } a)
        {
            return Antworten.NichtGefunden(Was, id);
        }
        if (a.Version != e.Version)
        {
            return Antworten.Konflikt(Was, a.Version);
        }
        if (!Vorartikelregeln.DarfWechseln(Enum.Parse<Artikelstatus>(a.Status), Artikelstatus.Vorartikel))
        {
            return Antworten.Ungueltig(Was, "status", $"Artikel {a.Nummer} ist nicht archiviert.");
        }
        a.Status = nameof(Artikelstatus.Vorartikel);
        a.GeaendertAm = DateTimeOffset.UtcNow;
        a.AngefragtAm = a.GeaendertAm;
        return await SichernAsync(db, a, e.Version, ct);
    }

    private static async Task<IResult> SichernAsync(MaterialDbContext db, ArtikelEintrag a, int version, CancellationToken ct)
    {
        Antworten.NaechsteVersion(db, a, version);
        return await ArtikelEndpunkte.SichernAsync(db, a, ct)
            ?? Results.Ok(ArtikelEndpunkte.Ausgabe(a, await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct)));
    }

    /// <summary>
    /// Ausgewählte Artikel archivieren: Vorartikel und freigegebene ohne Chargen und Belege. Was nicht geht, bleibt mit Grund
    /// stehen; wurde einer inzwischen geändert, wird nichts archiviert (409).
    /// </summary>
    private static async Task<IResult> Archivieren(Archivauftrag e, MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, CancellationToken ct)
    {
        var auswahl = (e.Artikel ?? []).DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.Version);
        if (auswahl.Count is 0 or > Hoechstens)
        {
            return Antworten.Ungueltig("Archivieren", "artikel", auswahl.Count == 0 ? "Keine Artikel ausgewählt." : $"Höchstens {Hoechstens} Artikel auf einmal archivieren.");
        }
        var ids = auswahl.Keys.ToList();
        var artikel = await db.Artikel.Where(a => ids.Contains(a.Id)).OrderBy(a => a.Nummer).ToListAsync(ct);
        var mitChargen = await db.Chargen.AsNoTracking().Where(c => ids.Contains(c.ArtikelId)).Select(c => c.ArtikelId).Distinct().ToListAsync(ct);
        List<string> archiviert = [], uebersprungen = [];
        foreach (var a in artikel)
        {
            if (a.Version != auswahl[a.Id])
            {
                return Antworten.Konflikt($"{Was} {a.Nummer}", a.Version);
            }
            var grund = !Vorartikelregeln.DarfWechseln(Enum.Parse<Artikelstatus>(a.Status), Artikelstatus.Archiviert) ? $"{a.Nummer} ist schon archiviert."
                : mitChargen.Contains(a.Id) ? $"{a.Nummer} hat Chargen; sperren statt archivieren."
                : await Artikelpruefung.BelegeAsync(db, verwendung, a, ct) is { } belege ? $"{belege}."
                : null;
            if (grund is not null)
            {
                uebersprungen.Add(grund);
                continue;
            }
            a.Status = nameof(Artikelstatus.Archiviert);
            a.GeaendertAm = DateTimeOffset.UtcNow;
            Antworten.NaechsteVersion(db, a, a.Version);
            archiviert.Add(a.Nummer);
        }
        return await Antworten.SichernAsync(db, Was, ct) ?? Results.Ok(new Archivergebnis(archiviert, uebersprungen));
    }

    private static async Task<IResult> Einstellung(MaterialeinstellungEingabe e, MaterialDbContext db, CancellationToken ct)
    {
        if (e.ArchivfristMonate is < Vorartikelregeln.ArchivfristMin or > Vorartikelregeln.ArchivfristMax)
        {
            return Antworten.Ungueltig("Einstellung", "archivfristMonate", $"Die Frist liegt zwischen {Vorartikelregeln.ArchivfristMin} und {Vorartikelregeln.ArchivfristMax} Monaten.");
        }
        var zeile = await db.Einstellungen.FirstOrDefaultAsync(ct);
        if ((zeile?.Version ?? 0) != e.Version)
        {
            return Antworten.Konflikt("Einstellung", zeile?.Version);
        }
        if (zeile is null)
        {
            zeile = new EinstellungEintrag { MandantNummer = db.MandantFuerFilter };
            db.Einstellungen.Add(zeile);
        }
        zeile.ArchivfristMonate = e.ArchivfristMonate;
        zeile.GeaendertAm = DateTimeOffset.UtcNow;
        zeile.Version = e.Version + 1;
        return await Antworten.SichernAsync(db, "Einstellung", "archivfristMonate", "Die Einstellung wurde gleichzeitig angelegt; neu laden.", ct) ?? Results.NoContent();
    }
}
