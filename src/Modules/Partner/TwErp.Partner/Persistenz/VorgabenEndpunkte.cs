using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;

namespace TwErp.Partner.Persistenz;

/// <summary>Kundenvorgaben pflegen, die wirksame ermitteln und die Rezyklatprüfung für einen Kunden.</summary>
internal static class VorgabenEndpunkte
{
    private const string Was = "Vorgabe";

    /// <summary>Recht des Moduls Material: das Ergebnis nennt den Rezyklatanteil einer Charge und ihre Herkunft.</summary>
    private const string RezyklatPruefen = "material.rezyklat.pruefen";

    public static void MapVorgaben(this RouteGroupBuilder api)
    {
        api.MapPost("/{id:guid}/vorgaben", (Guid id, VorgabeEingabe e, PartnerDbContext db, IAktuellerBenutzer b, IServiceProvider d, CancellationToken ct) => SichernAsync(id, null, e, db, b, d, ct)).Berechtigung(PartnerBerechtigungen.VorgabeAendern);
        api.MapPut("/{id:guid}/vorgaben/{vorgabe:guid}", (Guid id, Guid vorgabe, VorgabeEingabe e, PartnerDbContext db, IAktuellerBenutzer b, IServiceProvider d, CancellationToken ct) => SichernAsync(id, vorgabe, e, db, b, d, ct))
            .Berechtigung(PartnerBerechtigungen.VorgabeAendern);
        api.MapPost("/{id:guid}/vorgaben/{vorgabe:guid}/entfernen", Entfernen).Berechtigung(PartnerBerechtigungen.VorgabeAendern);
        api.MapGet("/{id:guid}/vorgaben/wirksam", Wirksam).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapGet("/hinweise", Hinweise).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapGet("/rezyklat/pruefung", Pruefen).Berechtigung(PartnerBerechtigungen.StammSehen);
    }

    /// <summary>Alle Zeilen des Partners, nach Art und Geltung; mit Vorschlag, was am Artikel zu tun ist.</summary>
    public static async Task<IReadOnlyList<VorgabeAusgabe>> AusgabenAsync(Guid partner, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var zeilen = await db.Vorgaben.AsNoTracking().Where(v => v.PartnerId == partner).ToListAsync(ct);
        if (zeilen.Count == 0)
        {
            return [];
        }
        var adressen = await PartnerAuskunft.AdressnamenAsync(db, partner, ct);
        var ohneChargen = await OhneChargenpflichtAsync(zeilen, dienste, ct);
        return
        [
            .. zeilen.Select(v => (Eintrag: v, Zeile: PartnerAuskunft.Zeile(v))).OrderBy(x => x.Zeile.Art).ThenBy(x => Vorgaben.Geltung(x.Zeile)).ThenBy(x => x.Zeile.Lieferadresse).ThenBy(x => x.Zeile.Artikel, StringComparer.Ordinal)
                .ThenBy(x => x.Zeile.GueltigAb).Select(x =>
                {
                    var (v, z, d) = (x.Eintrag, x.Zeile, Vorgaben.Definition(x.Zeile.Art));
                    return new VorgabeAusgabe(v.Id, z.Art, d.Bezeichnung, z.Wert, Vorgaben.Werttext(z.Art, z.Wert), z.Zusatz, z.Lieferadresse, z.Artikel, Vorgaben.Geltung(z), PartnerAuskunft.Herkunft(z.Lieferadresse, z.Artikel, adressen),
                        z.GueltigAb, z.Quelle, d.Automatisch, d.Pruefpunkt,
                        z.Art == Vorgabeart.Zeugnis && z.Artikel is not null && Vorgaben.VerlangtChargen(z.Wert) && ohneChargen.Contains(z.Artikel)
                            ? $"Artikel {z.Artikel} führt keine Chargen. Für dieses Zeugnis am Artikel „chargenpflichtig“ einschalten." : null,
                        v.GeaendertVon, v.GeaendertAm, v.Version);
                }),
        ];
    }

    /// <summary>Artikel aus Zeugnisvorgaben, die nicht chargenpflichtig sind (Leitplanke F12); leer ohne Material oder bei ausgeschalteter Automatik.</summary>
    private static async Task<HashSet<string>> OhneChargenpflichtAsync(List<VorgabeEintrag> zeilen, IServiceProvider dienste, CancellationToken ct)
    {
        List<string> nummern = [.. zeilen.Where(v => v.Art == nameof(Vorgabeart.Zeugnis)).Select(v => v.Artikel).OfType<string>().Distinct()];
        return nummern.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } artikel && await dienste.GetRequiredService<IAutomatiken>().IstAktivAsync(Partnerautomatiken.Chargenpflicht.Kennung, ct)
            ? [.. (await artikel.LesenAsync(nummern, ct)).Where(a => !a.Chargenpflichtig).Select(a => a.Nummer)]
            : [];
    }

    private static async Task<IResult> SichernAsync(Guid id, Guid? vorgabe, VorgabeEingabe e, PartnerDbContext db, IAktuellerBenutzer benutzer, IServiceProvider dienste, CancellationToken ct)
    {
        var p = await db.Partner.AsNoTracking().Include(x => x.Rollen).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return Antworten.NichtGefunden(PartnerEndpunkte.Was, id);
        }
        var v = vorgabe is { } gesucht ? await db.Vorgaben.FirstOrDefaultAsync(x => x.Id == gesucht && x.PartnerId == id, ct) : null;
        if (v is null && vorgabe is { } fehlt)
        {
            return Antworten.NichtGefunden(Was, fehlt);
        }
        if (v is not null && v.Version != e.Version)
        {
            return Antworten.Konflikt(Was, v.Version);
        }

        var artikel = v is null ? Partnerregeln.Leer(e.Artikel) : v.Artikel;
        var adresse = v is null ? e.Lieferadresse : v.Lieferadresse;
        var (zusatz, quelle) = (Partnerregeln.Leer(e.Zusatz), Partnerregeln.Leer(e.Quelle));
        var fehler = new Dictionary<string, string>();
        var art = v is null ? e.Art : Enum.Parse<Vorgabeart>(v.Art);
        string? wert = null;
        if (p.Rollen.All(r => r.Rolle != nameof(Partnerrolle.Kunde)))
        {
            fehler["art"] = "Vorgaben gibt es nur für Partner mit der Rolle Kunde.";
        }
        else if (art is null)
        {
            fehler["art"] = "Die Art der Vorgabe fehlt.";
        }
        else
        {
            (wert, var ungueltig) = Vorgaben.Lies(art.Value, e.Wert);
            if (ungueltig is not null)
            {
                fehler["wert"] = ungueltig;
            }
            else if (wert == Vorgaben.RezyklatErlaubt && art == Vorgabeart.Rezyklat && quelle is null)
            {
                fehler["quelle"] = "Regenerat erlauben braucht eine Quelle, z. B. die Freigabe des Kunden mit Datum.";
            }
            else if (art == Vorgabeart.Verpackung && wert == "Sonstige" && zusatz is null)
            {
                fehler["zusatz"] = "Bitte die Verpackung beschreiben.";
            }
        }
        if (v is null && artikel is not null && adresse is not null)
        {
            fehler["artikel"] = "Eine Vorgabe gilt für eine Lieferadresse oder für einen Artikel, nicht für beides.";
        }
        else if (v is null && artikel is not null && dienste.GetService<IArtikelAuskunft>() is { } auskunft && (await auskunft.LesenAsync([artikel], ct)).Count == 0)
        {
            fehler["artikel"] = $"Den Artikel {artikel} gibt es für diesen Mandanten nicht.";
        }
        if (v is null && adresse is { } nr && !await db.Adressen.AnyAsync(a => a.PartnerId == id && a.Nummer == nr && (a.Art == nameof(Adressart.Liefer) || a.Art == nameof(Adressart.Haupt)), ct))
        {
            fehler["lieferadresse"] = "Bitte eine Liefer- oder Hauptadresse des Kunden wählen.";
        }
        if (zusatz?.Length > Vorgaben.ZusatzMaxLaenge)
        {
            fehler["zusatz"] = $"Höchstens {Vorgaben.ZusatzMaxLaenge} Zeichen.";
        }
        if (quelle?.Length > Vorgaben.QuelleMaxLaenge)
        {
            fehler["quelle"] = $"Höchstens {Vorgaben.QuelleMaxLaenge} Zeichen.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }

        var jetzt = DateTimeOffset.UtcNow;
        if (v is null)
        {
            v = new VorgabeEintrag { Id = Guid.CreateVersion7(), PartnerId = id, PartnerNummer = p.Nummer, Art = art!.Value.ToString(), Lieferadresse = adresse, Artikel = artikel, ErstelltAm = jetzt, Version = 1 };
            db.Vorgaben.Add(v);
        }
        else
        {
            Antworten.NaechsteVersion(db, v, e.Version);
        }
        v.Wert = wert!;
        v.Zusatz = zusatz;
        v.Quelle = quelle;
        v.GueltigAb = e.GueltigAb ?? (vorgabe is null ? PartnerAuskunft.Heute() : v.GueltigAb);
        v.GeaendertVon = benutzer.Name;
        v.GeaendertAm = jetzt;
        db.Veroeffentlichen(new VorgabeGeaendert(p.Nummer, v.Art, v.Lieferadresse, v.Artikel));
        return await Antworten.SichernAsync(db, Was, "gueltigAb", "Diese Vorgabe gibt es mit gleicher Geltung und gleichem Beginn schon. Bitte die vorhandene ändern.", ct)
            ?? await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    /// <summary>Entfernt eine Zeile; der Grund steht im Änderungsprotokoll.</summary>
    private static async Task<IResult> Entfernen(Guid id, Guid vorgabe, Grundeingabe e, PartnerDbContext db, IServiceProvider dienste, CancellationToken ct)
    {
        var v = await db.Vorgaben.FirstOrDefaultAsync(x => x.Id == vorgabe && x.PartnerId == id, ct);
        if (v is null)
        {
            return Antworten.NichtGefunden(Was, vorgabe);
        }
        if (v.Version != e.Version)
        {
            return Antworten.Konflikt(Was, v.Version);
        }
        if (TeilEndpunkte.Grundfehler(e.Grund) is { } fehler)
        {
            return Antworten.Ungueltig(Was, "grund", fehler);
        }
        var z = PartnerAuskunft.Zeile(v);
        db.Vorgaben.Remove(v);
        db.Veroeffentlichen(new VorgabeGeaendert(v.PartnerNummer, v.Art, v.Lieferadresse, v.Artikel));
        Aenderungsprotokoll.Hinweis(db, "Vorgabe", v.Protokollschluessel,
            $"Entfernt: {Vorgaben.Werttext(z.Art, z.Wert)} {PartnerAuskunft.Herkunft(z.Lieferadresse, z.Artikel, [])}. Grund: {e.Grund!.Trim()}");
        return await Antworten.SichernAsync(db, Was, ct) ?? await PartnerEndpunkte.LesenAsync(id, db, dienste, ct);
    }

    private static async Task<IResult> Wirksam(Guid id, int? lieferadresse, string? artikel, DateOnly? stichtag, PartnerDbContext db, IKundenAuskunft kunden, CancellationToken ct) =>
        await db.Partner.Where(p => p.Id == id).Select(p => p.Nummer).FirstOrDefaultAsync(ct) is { } nummer
            ? Results.Ok(await kunden.VorgabenAsync(new(nummer, lieferadresse, Partnerregeln.Leer(artikel), stichtag), ct))
            : Antworten.NichtGefunden(PartnerEndpunkte.Was, id);

    /// <summary>
    /// Was an einem Beleg dieses Kunden zu beachten ist: Sperre, Ersetzung und „kein Rezyklat“, mit <paramref name="artikel"/> gleich gegen das
    /// Material des Artikels geprüft (nur mit dem Recht dazu). Bei einem Artikel aus Metall entfällt er: Rezyklat gibt es nur bei Kunststoff.
    /// 204 ohne solchen Kunden.
    /// </summary>
    private static async Task<IResult> Hinweise(string? nummer, string? artikel, IKundenAuskunft kunden, IKundenRezyklatpruefung pruefung, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (Partnerregeln.Leer(nummer) is not { } gesucht || await kunden.LesenAsync(gesucht, ct) is not { } k)
        {
            return Results.NoContent();
        }
        var meldungen = new List<Partnerhinweis>();
        if (k.ErsetztFuer is not null)
        {
            meldungen.Add(new("Ersetzt", false, $"Partner {gesucht} ist ersetzt durch {k.Nummer} {k.Kurzname}."));
        }
        // Die nächste Stufe, die nicht frei ist: Wer schon beim Angebot gewarnt wird, braucht den Auftrag nicht noch einmal.
        foreach (var vorhaben in new[] { Vorhaben.Angebot, Vorhaben.Auftrag, Vorhaben.Lieferschein })
        {
            if (await kunden.PruefeAsync(k.Nummer, vorhaben, ct) is { Zulaessigkeit: not Zulaessigkeit.Frei, Meldung: { } meldung })
            {
                meldungen.Add(new("Sperre", true, meldung));
                break;
            }
        }
        var teil = Partnerregeln.Leer(artikel);
        if ((await kunden.VorgabenAsync(new(k.Nummer, null, teil), ct)).FirstOrDefault(v => v.Art == Vorgabeart.Rezyklat && v.Wert == Vorgaben.RezyklatGesperrt) is { } rezyklat
            && await WerkstoffartAsync(teil, dienste, ct) is null or "Kunststoff")
        {
            var befund = teil is not null && await rechte.HatAsync(RezyklatPruefen, ct) ? await pruefung.PruefeArtikelAsync(new(k.Nummer, null, teil), ct) : null;
            meldungen.Add(befund is { Zulaessig: false }
                ? new("Rezyklat", true, $"Der Kunde nimmt kein Regenerat ({rezyklat.Herkunft}): {befund.Begruendung}")
                : new("Rezyklat", false, $"Der Kunde nimmt kein Regenerat ({rezyklat.Herkunft})."));
        }
        return Results.Ok(new Partnerhinweise(k.Nummer, k.Name, k.Kurzname, meldungen));
    }

    /// <summary>Art des Werkstoffs, der dem Artikel zugeordnet ist („Stahl“, „Kunststoff“); null, wenn sie nicht feststeht.</summary>
    private static async Task<string?> WerkstoffartAsync(string? artikel, IServiceProvider dienste, CancellationToken ct) =>
        artikel is not null && dienste.GetService<IArtikelAuskunft>() is { } stamm && dienste.GetService<IWerkstoffAuskunft>() is { } werkstoffe
        && await stamm.LesenAsync([artikel], ct) is [{ Werkstoff: { } nummer }, ..] && await werkstoffe.LesenAsync([nummer], ct) is [var w, ..] ? w.Art : null;

    /// <summary>Rezyklatprüfung einer Charge oder eines Artikels für einen Kunden (MSC3, BP02).</summary>
    private static async Task<IResult> Pruefen(string? kunde, string? charge, string? artikel, int? lieferadresse, IKundenRezyklatpruefung pruefung, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        if (!await rechte.HatAsync(RezyklatPruefen, ct))
        {
            return Endpunktschutz.KeineBerechtigung(dienste, RezyklatPruefen);
        }
        if (Partnerregeln.Leer(kunde) is not { } k)
        {
            return Antworten.Ungueltig("Regeneratprüfung", "kunde", "Der Kunde fehlt.");
        }
        var (c, a) = (Partnerregeln.Leer(charge), Partnerregeln.Leer(artikel));
        if (c is null && a is null)
        {
            return Antworten.Ungueltig("Regeneratprüfung", "charge", "Eine Charge oder einen Artikel angeben.");
        }
        var bezug = new Kundenbezug(k, lieferadresse, a);
        return Results.Ok(c is not null ? await pruefung.PruefeChargeAsync(bezug, c, ct) : await pruefung.PruefeArtikelAsync(bezug, ct));
    }
}
