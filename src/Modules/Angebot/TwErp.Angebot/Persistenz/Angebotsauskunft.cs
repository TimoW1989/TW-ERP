using Microsoft.EntityFrameworkCore;
using TwErp.Angebot.Contracts;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Angebot.Persistenz;

/// <summary>Auskunft für den Auftrag. Menge und Preis kommen aus denselben Regeln wie die Annahme in VA22 (<see cref="Abschlussdienst"/>).</summary>
internal sealed class Angebotsauskunftsdienst(AngebotDbContext db, IBerechtigungen rechte, Abschlussdienst abschluss) : IAngebotAuskunft
{
    private const int PreiseMax = 5;

    private IQueryable<AngebotEintrag> Lesend => db.Angebote.AsNoTracking().Include(a => a.Positionen).Include(a => a.Mengenzeilen).AsSplitQuery();

    public async Task<Angebotsauskunft?> LesenAsync(string nummer, int? bestellung = null, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct))
        {
            return null;
        }
        // Die bestellte Version, sonst die neueste, die der Kunde hat.
        var a = await Lesend.Where(a => a.Nummer == nummer && a.Status != Angebotsstatus.Entwurf && a.Status != Angebotsstatus.Verworfen)
            .OrderByDescending(a => a.Status == Angebotsstatus.Angenommen || a.Status == Angebotsstatus.TeilweiseAngenommen).ThenByDescending(a => a.Versionsnummer).FirstOrDefaultAsync(ct);
        if (a is null)
        {
            return null;
        }
        var gewaehlt = a.Bestellungen.FirstOrDefault(b => b.Nummer == (bestellung ?? 1));
        if (gewaehlt is null && bestellung is not null)
        {
            return null;
        }
        return new(a.Id, a.Nummer, a.Versionsnummer, a.Bestellt, Angebotsregeln.Text(a.Status), a.Angebotsdatum, a.GueltigBis, a.Partner, a.Kunde, a.Sprache, a.Waehrung, a.Anschrift, a.Ansprechpartner,
            a.AnsprechpartnerEMail, a.Zahlungsbedingung, a.Lieferbedingung, a.Steuerfall, gewaehlt?.Bestellart == Bestellart.Telefonisch, gewaehlt?.Bestellnummer, gewaehlt?.Bestelldatum, gewaehlt?.Besteller, gewaehlt?.Dokument, gewaehlt?.Dokumentversion,
            gewaehlt is null ? [] : Positionen(a, gewaehlt.Nummer), gewaehlt?.Nummer ?? 0, [.. a.Bestellungen.Select(b => new Angebotsbestellung(b.Nummer, b.Bestellnummer, b.Bestelldatum))]);
    }

    private static List<Angebotsposition> Positionen(AngebotEintrag a, int bestellung) =>
        [.. Abschlussdienst.Angenommen(a, bestellung).Select(x => (Annahme: x, P: a.Positionen.First(p => p.Nummer == x.Position))).Select(x => new Angebotsposition(Art(x.P), x.Annahme, x.P.BezeichnungEn, x.P.Zeichnungsnummer,
            x.P.KundenSachnummer, x.P.Text, x.P.Art == Angebotspositionsart.Zuschnitt ? null : x.P.Werkstoff, x.P.Art == Angebotspositionsart.Zuschnitt ? null : x.P.Oberflaeche, x.P.GewichtKg, x.P.Beistellung,
            x.P.Art == Angebotspositionsart.Einmalkosten ? a.Positionen.FirstOrDefault(b => b.Id == x.P.BezugId)?.Nummer : null,
            x.P.Eigentum switch { Werkzeugeigentum.Kunde => true, Werkzeugeigentum.Lieferant => false, _ => null }, Zuschnitt(x.P), Ware(a, x.P, x.Annahme))
            { VorNachlass = VorNachlass(a, x.P, x.Annahme.AngeboteneMenge, x.Annahme.Preis) })];

    /// <summary>Nur zu dem Preis, der so im Angebot steht; für eine andere Menge gilt ein eigener ohne Nachlass. Kalkuliert ist in Euro.</summary>
    private static decimal? VorNachlass(AngebotEintrag a, PositionEintrag p, decimal? stufe, decimal? preis) =>
        p.Kalkulation is null || Angebotsdienst.InEuro(a) ? a.Zeilen(p).FirstOrDefault(z => z.Menge == stufe && z.Preis == preis)?.Ausgangspreis : null;

    private static Angebotsteilart Art(PositionEintrag p) => p.Art switch
    {
        Angebotspositionsart.Kalkulation => Angebotsteilart.Fertigteil,
        Angebotspositionsart.Einmalkosten => Angebotsteilart.Einmalkosten,
        Angebotspositionsart.Zuschnitt => Angebotsteilart.Zuschnitt,
        Angebotspositionsart.Artikel => Angebotsteilart.Artikel,
        _ => Angebotsteilart.Frei,
    };

    private static Angebotszuschnitt? Zuschnitt(PositionEintrag p) =>
        p.Art == Angebotspositionsart.Zuschnitt ? new(p.Werkstoff, p.Sorte, p.Farbe, p.Rezyklat, p.Oberflaeche, p.LaengeMm, p.BreiteMm, p.StaerkeMm, p.AusgangsdickeMm, p.DickentoleranzMm, p.DickentoleranzMinusMm, p.MasstoleranzMm, p.Kante)
        : (p.DickentoleranzMm ?? p.DickentoleranzMinusMm) is not null ? new(null, null, null, null, null, null, null, null, null, p.DickentoleranzMm, p.DickentoleranzMinusMm, null, null)
        : null;

    private static Angebotsware? Ware(AngebotEintrag a, PositionEintrag p, AngenommenePosition x) =>
        p.Art == Angebotspositionsart.Einmalkosten ? null
        : Angebotspreise.Bestellware(a, p, x.Menge, x.Wert) is { } w
            ? new(w.GewichtKg, w.Material?.Werkstoff, w.Material?.Sorte, w.Material?.Form, w.Material?.Farbe, w.Material?.Oberflaeche, w.Material?.DickeMm, w.Zuschnitte, w.Gehobelt) : null;

    public async Task<IReadOnlyList<Angebotsannahme>> AngenommeneAsync(DateOnly seit, int max, CancellationToken ct = default) =>
        !await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct) ? []
            : [.. (await db.Angebote.AsNoTracking().Where(a => (a.Status == Angebotsstatus.Angenommen || a.Status == Angebotsstatus.TeilweiseAngenommen) && a.Bestelldatum >= seit)
                .OrderByDescending(a => a.Bestelldatum).ThenByDescending(a => a.Nummer).Take(max)
                .Select(a => new Angebotsannahme(a.Nummer, a.Versionsnummer, a.Partner, a.Kunde, a.Bestellnummer, a.Bestelldatum, 1)).ToListAsync(ct))
                .Concat(await db.Angebote.AsNoTracking().Where(a => a.Status == Angebotsstatus.Angenommen || a.Status == Angebotsstatus.TeilweiseAngenommen)
                    .SelectMany(a => a.Folgebestellungen.Where(b => b.Bestelldatum >= seit), (a, b) => new { a.Nummer, a.Versionsnummer, a.Partner, a.Kunde, b.Bestellnummer, b.Bestelldatum, Folge = b.Nummer })
                    .OrderByDescending(x => x.Bestelldatum).ThenByDescending(x => x.Nummer).Take(max)
                    .Select(x => new Angebotsannahme(x.Nummer, x.Versionsnummer, x.Partner, x.Kunde, x.Bestellnummer, x.Bestelldatum, x.Folge)).ToListAsync(ct))
                .OrderByDescending(x => x.Bestelldatum).ThenByDescending(x => x.Nummer, StringComparer.Ordinal).ThenByDescending(x => x.Bestellung).Take(max)];

    public async Task<IReadOnlyList<Angebotspreis>> PreiseAsync(IReadOnlyCollection<string> kunden, string artikel, decimal menge, string einheit, CancellationToken ct = default)
    {
        if (kunden.Count == 0 || !await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var angebote = await Lesend.Where(a => a.Partner != null && kunden.Contains(a.Partner)
                && (a.Status == Angebotsstatus.Versendet || a.Status == Angebotsstatus.Angenommen || a.Status == Angebotsstatus.TeilweiseAngenommen)
                && a.Positionen.Any(p => p.Artikel == artikel && (p.Art == Angebotspositionsart.Kalkulation || p.Art == Angebotspositionsart.Artikel)))
            .OrderByDescending(a => a.Angebotsdatum).ThenByDescending(a => a.Nummer).ThenByDescending(a => a.Versionsnummer).Take(PreiseMax).ToListAsync(ct);
        List<Angebotspreis> preise = [];
        foreach (var a in angebote)
        {
            foreach (var p in a.Geordnet.Where(p => p.Artikel == artikel && p.Art is Angebotspositionsart.Kalkulation or Angebotspositionsart.Artikel))
            {
                if (a.Zeilen(p) is not [var erste, ..] || erste.Einheit != einheit)
                {
                    continue;
                }
                var vorschau = await abschluss.VorschauAsync(a, [new(p.Nummer, menge)], ct, alsNeu: true);
                var zeile = vorschau.Positionen.FirstOrDefault(z => z.Position == p.Nummer);
                preise.Add(new(a.Nummer, a.Versionsnummer, p.Nummer, a.Angebotsdatum, a.GueltigBis, p.ArtikelIndex, erste.Einheit, zeile?.Preis, zeile?.Preiseinheit ?? erste.Preiseinheit,
                    zeile is null ? null : a.Zeilen(p).LastOrDefault(z => z.Menge <= menge)?.Menge ?? menge, a.Waehrung, zeile is null ? vorschau.Fehler.Values.FirstOrDefault() ?? "Das Angebot nennt keinen Preis." : null, zeile?.Hinweis,
                    p.LieferzeitAt, p.Kalkulation, p.Kalkulationsversion, a.Status == Angebotsstatus.Versendet || (a.RestOffen && p.Antwort is null), zeile?.Vorschlag?.Text)
                { VorNachlass = VorNachlass(a, p, a.Zeilen(p).LastOrDefault(z => z.Menge <= menge)?.Menge, zeile?.Preis) });
            }
        }
        return [.. preise.Take(PreiseMax)];
    }
}
