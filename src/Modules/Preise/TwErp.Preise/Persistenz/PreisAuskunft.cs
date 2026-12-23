using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Vertrag <see cref="IPreisAuskunft"/>: liest Artikel, Kunde und die passenden Zeilen, entscheidet nichts selbst (<see cref="Preisfindung"/>).</summary>
internal sealed class PreisAuskunft(PreiseDbContext db, IServiceProvider dienste) : IPreisAuskunft
{
    public async Task<Preisergebnis> PreisAsync(Preisanfrage anfrage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(anfrage);
        if (dienste.GetService<IArtikelAuskunft>() is not { } artikelstamm)
        {
            return Kein("Ohne das Modul Material gibt es keine Preisauskunft.");
        }
        if (await artikelstamm.LesenAsync([anfrage.Artikel], ct) is not [{ } info, ..])
        {
            return Kein($"Den Artikel {anfrage.Artikel} gibt es nicht.");
        }
        var artikel = Artikel(info, anfrage.Index);
        if (artikel is null)
        {
            return Kein($"Das Gewicht von Artikel {info.Nummer} vor dem Hobeln lässt sich nicht rechnen; Maße und Dichte prüfen.");
        }

        KundeInfo? kunde = null;
        List<string> kunden = [];
        if (Listenregeln.Leer(anfrage.Kunde) is { } gefragt)
        {
            if (dienste.GetService<IKundenAuskunft>() is not { } kundenstamm)
            {
                return Kein("Ohne das Modul Partner gibt es keine Kundenpreise.");
            }
            kunde = await kundenstamm.LesenAsync(gefragt, ct);
            if (kunde is null)
            {
                return Kein($"Den Kunden {gefragt} gibt es nicht.");
            }
            // Blätter eines ersetzten Satzes gelten weiter, bis sie jemand unter dem neuen erneuert; gleich, nach welcher Nummer gefragt wird.
            kunden = [kunde.Nummer, .. kunde.FruehereNummern];
        }

        var koepfe = await db.Preislisten.AsNoTracking()
            .Where(l => l.Preisart == anfrage.Preisart && l.Status == Listenstatus.Freigegeben && l.GueltigAb <= anfrage.Stichtag && (l.Kunde == null || kunden.Contains(l.Kunde)))
            .ToListAsync(ct);
        var ids = koepfe.ConvertAll(l => l.Id);
        var (nummer, werkstoff, form) = (artikel.Nummer, artikel.Werkstoff, artikel.Form);
        // Vorauswahl, damit große Listen nicht ganz geladen werden; ob eine Zeile passt, entscheidet die Preisfindung.
        var dicke = artikel.DickeMm;
        var zeilen = (await db.Zeilen.AsNoTracking().Where(z => ids.Contains(z.ListeId) && (z.Artikel == nummer
                || (z.Werkstoff == werkstoff && z.Form == form && (z.DickeVon == null || z.DickeVon <= dicke) && (z.DickeBis == null || z.DickeBis >= dicke)))).ToListAsync(ct))
            .ToLookup(z => z.ListeId);
        var einstellung = await EinstellungEndpunkte.LesenAsync(db, ct);
        var ergebnis = Preisfindung.Finde(new(anfrage.Stichtag, anfrage.Menge, artikel, anfrage.Preismenge, kunde?.Waehrung, kunde?.Nummer), [.. koepfe.Select(l => l.ZuDomain(zeilen[l.Id]))],
            einstellung.AbgelaufenesKundenblatt);
        var text = kunde?.ErsetztFuer is { } alt ? $"Kunde {alt} ist durch {kunde.Nummer} {kunde.Kurzname} ersetzt."
            : ergebnis.Preis is { Herkunft: var h } && koepfe.Find(l => l.Nummer == h.Liste && l.Versionsnummer == h.Version) is { Kunde: { } blattkunde } blatt && blattkunde != kunde?.Nummer
                ? $"Kundenblatt {blatt.Kennung} steht noch unter der ersetzten Nummer {blattkunde}."
                : null;
        return text is null ? ergebnis : ergebnis with { Hinweise = [new(Preishinweisart.KundeErsetzt, text, false), .. ergebnis.Hinweise] };
    }

    /// <summary>
    /// Gehobelter Zuschnitt: Bezahlt wird die Platte, aus der er entsteht, also das Gewicht vor dem Hobeln. Der Artikel selbst wiegt weniger; deshalb ersetzt
    /// das gerechnete Gewicht hier seine Umrechnung Stück ↔ kg. null, wenn es sich nicht rechnen lässt: lieber kein Preis als ein zu niedriger.
    /// </summary>
    private Preisartikel? Artikel(ArtikelInfo a, string? index)
    {
        var umrechnung = a.Umrechnung;
        if (a.EndstaerkeMm is not null)
        {
            if (a.Masse is null || dienste.GetService<IHalbzeugrechner>()?.Zuschnitt(a.Form, a.Masse, a.DichteGcm3) is not { Fehler.Count: 0, Kg: > 0 and var kg } || Einheiten.Finde(umrechnung.Basiseinheit)?.Dimension != Dimension.Anzahl)
            {
                return null;
            }
            umrechnung = umrechnung with { Bruecken = [new("KG", kg, 1m), .. umrechnung.Bruecken.Where(b => Einheiten.Finde(b.Einheit)?.Dimension != Dimension.Masse)] };
        }
        return new(a.Nummer, Listenregeln.Leer(index), a.Werkstoff, a.Sorte, a.Form, a.Farbe, a.Oberflaeche, a.NenndickeMm, umrechnung);
    }

    private static Preisergebnis Kein(string grund) => new(null, grund, [], []);
}

/// <summary>Preisauskunft (VK33).</summary>
internal static class AuskunftEndpunkte
{
    private const string Was = "Preisanfrage";

    public static void MapAuskunft(this RouteGroupBuilder api) =>
        api.MapPost("/auskunft", FragenAsync).Berechtigung(PreiseBerechtigungen.ListeSehen);

    private static async Task<IResult> FragenAsync(Auskunftseingabe e, IPreisAuskunft auskunft, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        if (Listenregeln.Leer(e.Artikel) is null)
        {
            fehler["artikel"] = "Der Artikel fehlt.";
        }
        if (e.Menge is null or <= 0 or > Listenregeln.MengeMax)
        {
            fehler["menge"] = "Eine Menge größer als 0 angeben.";
        }
        if (Listenregeln.Leer(e.Einheit) is null)
        {
            fehler["einheit"] = "Die Einheit fehlt.";
        }
        if (e.Preismenge is <= 0 or > Listenregeln.PreismengeMax)
        {
            fehler["preismenge"] = "Die Preismenge muss größer als 0 und höchstens 1.000.000 sein.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var einheit = e.Einheit!.Trim().ToUpperInvariant();
        return Results.Ok(await auskunft.PreisAsync(new(e.Stichtag ?? ListenEndpunkte.Heute(), new Menge(e.Menge!.Value, einheit), e.Artikel!.Trim(), Listenregeln.Leer(e.Kunde), Listenregeln.Leer(e.Index), e.Preismenge), ct));
    }
}
