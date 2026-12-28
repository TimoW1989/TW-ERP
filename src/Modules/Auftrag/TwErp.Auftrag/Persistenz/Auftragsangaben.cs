using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Material.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Angaben einer Position für Beleg und Bildschirm.</summary>
/// <param name="Unuebersetzt">Freie Texte, die auf dem englischen Beleg deutsch blieben.</param>
internal sealed record Positionsstand(GespeicherteAngaben Angaben, IReadOnlyList<FehlendePositionsangabe> Fehlend, IReadOnlyList<string> Unuebersetzt);

/// <summary>
/// Fragt das Modul Material, was unter der Bezeichnung steht und was der Auftragsbestätigung noch fehlt (docs/konzepte/belegangaben.md). Zuschnitte nennen immer Material, Oberfläche, Maß und Toleranz.
/// </summary>
internal sealed class Auftragsangaben(IServiceProvider dienste)
{
    /// <summary>Position mit Zeichnung, aber ohne Artikel: ein Teil, über dessen Fertigung hier niemand etwas weiß.</summary>
    private const string FreiesTeil = "fertigteil-sonstig";

    private const string Neuware = "Neuware";

    /// <summary>Je Position der heutige Stand; nach der Auftragsbestätigung der gespeicherte.</summary>
    public async Task<IReadOnlyDictionary<Guid, Positionsstand>> LesenAsync(AuftragEintrag a, CancellationToken ct)
    {
        var stand = a.Positionen.ToDictionary(p => p.Id, p => GespeicherteAngaben.Aus(p.Angaben) is { } damals ? new(damals, [], [])
            : new Positionsstand(new(p.Art == Auftragspositionsart.Einmalkosten ? [] : OhneStamm(a, p), [], null, null), [], []));
        if (a.Status != Auftragsstatus.Erfasst || dienste.GetService<IPositionsangaben>() is not { } material)
        {
            return stand;
        }
        var teile = a.Geordnet.Where(p => Auftragspreise.HatFundpreis(p) || (p.Art == Auftragspositionsart.Frei && p.Zeichnungsnummer is not null)).ToList();
        var ergebnis = teile.Count == 0 ? [] : await material.AngabenAsync([.. teile.Select(p => Anfrage(a, p))], ct);
        for (var i = 0; i < teile.Count; i++)
        {
            var (p, e) = (teile[i], ergebnis[i]);
            stand[p.Id] = new(new(e.Zeilen, e.Angaben, e.Katalogstand, e.Titel), [.. e.Fehlend, .. await ZuschnittOffenAsync(p, e, ct)], e.Unuebersetzt);
        }
        return stand;
    }

    private static Positionsanfrage Anfrage(AuftragEintrag a, PositionEintrag p)
    {
        var z = Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt);
        var anfrage = new Positionsanfrage(Belegzweck.Auftragsbestaetigung, p.Artikel, p.Art == Auftragspositionsart.Zuschnitt ? null : p.ArtikelIndex)
        {
            Englisch = a.Englisch,
            Bezeichnung = Titel(a, p),
            Partner = a.Partner,
            Menge = p.Menge,
            Einheit = p.Einheit,
            Preiseinheit = p.Einheit,
            KundenSachnummer = p.KundenSachnummer,
            Zeugnis = p.Zeugnis,
        };
        return p.Art == Auftragspositionsart.Zuschnitt && z is not null
            ? anfrage with
            {
                Vorlage = p.Artikel is null ? "zuschnitt" : null,
                Zuschnitt = z is { LaengeMm: { } laenge, BreiteMm: { } breite } ? new(laenge, breite, z.StaerkeMm ?? z.AusgangsdickeMm, z.Kante, z.Toleranz(), z.MasstoleranzMm) : null,
                Material = p.Artikel is null && z.Werkstoff is { } werkstoff ? new(werkstoff, z.Sorte, z.Farbe, z.Rezyklat, z.StaerkeMm < z.AusgangsdickeMm ? "Gehobelt" : z.Oberflaeche) : null,
            }
            : anfrage with
            {
                Vorlage = p.Artikel is null ? FreiesTeil : null,
                WerkstoffText = p.Werkstoff,
                OberflaecheText = p.Oberflaeche,
                GewichtKg = p.GewichtKg,
                Dickentoleranz = z?.Toleranz(),
                Zeichnungsnummer = p.Zeichnungsnummer,
            };
    }

    /// <summary>Dieselben Prüfungen wie im Angebot: Neuware oder Regenerat offen oder im Widerspruch, Platte bei abweichender Toleranz nicht bestimmt.</summary>
    private async Task<IReadOnlyList<FehlendePositionsangabe>> ZuschnittOffenAsync(PositionEintrag p, Positionsangaben e, CancellationToken ct)
    {
        if (p.Art != Auftragspositionsart.Zuschnitt || Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) is not { } z)
        {
            return [];
        }
        List<FehlendePositionsangabe> l = [];
        if (p.Artikel is null && z.Rezyklat is null && !e.Fehlend.Any(f => f.Kennung == "rezyklat"))
        {
            l.Add(new("rezyklat", "Neuware oder Regenerat", null, null));
        }
        if (z.Rezyklat is { } verlangt)
        {
            var (was, ist) = p.Artikel is { } nummer
                ? ($"Platte {nummer}", dienste.GetService<IArtikelAuskunft>() is { } stamm && await stamm.LesenAsync([nummer], ct) is [var platte, ..] ? platte.Rezyklat == Neuware : (bool?)null)
                : ($"Sorte {z.Sorte}", z is { Werkstoff: { } werkstoff, Sorte: { } sorte } && dienste.GetService<IWerkstoffAuskunft>() is { } werkstoffe ? await werkstoffe.SorteIstNeuwareAsync(werkstoff, sorte, ct) : null);
            if (ist is { } neuware && neuware != (verlangt == Neuware))
            {
                l.Add(new("rezyklat", $"{(neuware ? "Regenerat" : Neuware)} (verlangt, die {was} ist {(neuware ? Neuware : "Regenerat")})", null, null));
            }
        }
        if (z is { Werkstoff: not null, AusgangsdickeMm: null } && dienste.GetService<IToleranzvorgaben>() is { } toleranzen && await toleranzen.AusgangsdickePruefenAsync(z.Toleranz(), z.Oberflaeche ?? "Gehobelt", ct))
        {
            l.Add(new("ausgangsdicke", "Dicke der Platte (andere Toleranz als die Vorgabe)", null, null));
        }
        return l;
    }

    public static string Titel(AuftragEintrag a, PositionEintrag p) => a.Englisch ? p.BezeichnungEn ?? p.Bezeichnung : p.Bezeichnung;

    /// <summary>Leistungen ohne Zeichnung und der Betrieb ohne das Modul Material: was an der Position steht.</summary>
    private static List<string> OhneStamm(AuftragEintrag a, PositionEintrag p)
    {
        var en = a.Englisch;
        string Mass(decimal mm) => mm.ToString("#,##0.###", en ? CultureInfo.InvariantCulture : Auftragsregeln.De);
        var z = p.Art == Auftragspositionsart.Zuschnitt ? Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) : null;
        return [.. new[]
        {
            Verbinde(z is null ? p.Werkstoff : Verbinde(z.Werkstoff, z.Sorte, z.Farbe), z is null ? p.Oberflaeche : z.Oberflaeche),
            z is { LaengeMm: { } l, BreiteMm: { } b } ? $"{Mass(l)} × {Mass(b)}{((z.StaerkeMm ?? z.AusgangsdickeMm) is { } d ? $" × {Mass(d)}" : "")}\u00a0mm" : null,
            Verbinde(p.Zeichnungsnummer is { } nr ? $"{(en ? "Drawing" : "Zeichnung")} {nr}{(p.ArtikelIndex is { } i ? $", {(en ? "revision" : "Index")} {i}" : "")}" : null, p.KundenSachnummer is { } s ? $"{(en ? "Your part no." : "Ihre Sachnummer")} {s}" : null),
            p.Zeugnis is { } zeugnis ? $"{(en ? "Certificate" : "Zeugnis")}: {zeugnis}" : null,
        }.OfType<string>()];
    }

    private static string? Verbinde(params string?[] teile) => teile.OfType<string>().ToList() is { Count: > 0 } l ? string.Join(" · ", l) : null;
}
