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
    public Task<IReadOnlyDictionary<Guid, Positionsstand>> LesenAsync(AuftragEintrag a, CancellationToken ct) => LesenAsync([a], false, ct);

    /// <summary>Alle Positionen mehrerer Aufträge auf einmal.</summary>
    /// <param name="nurFehlendAmArtikel">Für Listen und Aufgaben: ohne die Prüfungen am Zuschnitt, die nur den Vertrieb betreffen.</param>
    public async Task<IReadOnlyDictionary<Guid, Positionsstand>> LesenAsync(IReadOnlyList<AuftragEintrag> auftraege, bool nurFehlendAmArtikel, CancellationToken ct)
    {
        var stand = auftraege.SelectMany(a => a.Positionen, (a, p) => (a, p)).ToDictionary(x => x.p.Id, x => Vorhanden(x.a, x.p));
        if (dienste.GetService<IPositionsangaben>() is not { } material)
        {
            return stand;
        }
        var teile = auftraege.Where(a => a.Status == Auftragsstatus.Erfasst).SelectMany(a => a.Geordnet, (a, p) => (Auftrag: a, Position: p))
            .Where(x => Auftragspreise.HatFundpreis(x.Position) || (x.Position.Art == Auftragspositionsart.Frei && x.Position.Zeichnungsnummer is not null)).ToList();
        var ergebnis = teile.Count == 0 ? [] : await material.AngabenAsync([.. teile.Select(x => Anfrage(x.Auftrag, x.Position))], ct);
        for (var i = 0; i < teile.Count; i++)
        {
            var (p, e) = (teile[i].Position, ergebnis[i]);
            stand[p.Id] = new(new(e.Zeilen, e.Angaben, e.Katalogstand, e.Titel), nurFehlendAmArtikel ? [.. e.Fehlend] : [.. e.Fehlend, .. await ZuschnittOffenAsync(p, e, ct)], e.Unuebersetzt);
        }
        return stand;
    }

    private static Positionsstand Vorhanden(AuftragEintrag a, PositionEintrag p) => GespeicherteAngaben.Aus(p.Angaben) is { } damals ? new(damals, [], [])
        : new(new(p.Art == Auftragspositionsart.Einmalkosten ? [] : OhneStamm(a, p), [], null, null), [], []);

    /// <summary>
    /// Nach der Bestätigung bleiben die Angaben, wie sie bestätigt wurden. Nur was mit der Menge rechnet („gesamt 58,13 kg“, Gebinde), gehört zur neuen Menge. Ob eine Angabe das tut,
    /// zeigt der Vergleich derselben Auskunft für beide Mengen.
    /// </summary>
    public async Task<string?> ZurMengeAsync(AuftragEintrag a, PositionEintrag vorher, PositionEintrag p, CancellationToken ct)
    {
        if (GespeicherteAngaben.Aus(p.Angaben) is not { Angaben.Count: > 0 } damals || dienste.GetService<IPositionsangaben>() is not { } material)
        {
            return p.Angaben;
        }
        var heute = await material.AngabenAsync([Anfrage(a, vorher), Anfrage(a, p)], ct);
        var (zeilen, angaben) = (damals.Zeilen.ToList(), damals.Angaben.ToList());
        foreach (var neu in heute[1].Angaben)
        {
            var i = angaben.FindIndex(x => x.Kennung == neu.Kennung);
            if (i < 0 || heute[0].Angaben.FirstOrDefault(x => x.Kennung == neu.Kennung) is not { } alt || alt.Text == neu.Text)
            {
                continue;
            }
            var text = angaben[i].Text;
            var zeile = zeilen.FindIndex(z => z.Contains(text, StringComparison.Ordinal));
            if (zeile >= 0)
            {
                zeilen[zeile] = zeilen[zeile].Replace(text, neu.Text, StringComparison.Ordinal);
            }
            angaben[i] = angaben[i] with { Text = neu.Text };
        }
        return (damals with { Zeilen = zeilen, Angaben = angaben }).AlsJson();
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
            Zeugnis = Zeugnis(a, p),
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
                // Mit Grund ein anderes Teil zugeordnet: Bestätigt wird dieses, mit seiner Zeichnung; was bestellt war, nennt der Abweichungsblock.
                Zeichnungsnummer = p.Artikelgrund is null ? p.Zeichnungsnummer : null,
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

    /// <summary>„3.1“ allein sagt niemandem etwas; ein ausgeschriebener Text bleibt, wie er ist.</summary>
    private static string? Zeugnis(AuftragEintrag a, PositionEintrag p) => p.Zeugnis is { } z && !z.Any(char.IsLetter) ? $"{(a.Englisch ? "Certificate" : "Zeugnis")} {z}" : p.Zeugnis;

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
            Verbinde(p.Zeichnungsnummer is { } nr && !Zeichnungsindex.IstOhne(p.ArtikelIndex) ? $"{(en ? "Drawing" : "Zeichnung")} {nr}{(p.ArtikelIndex is { } i ? $", {(en ? "revision" : "Index")} {i}" : "")}" : null, p.KundenSachnummer is { } s ? $"{(en ? "Your part no." : "Ihre Sachnummer")} {s}" : null),
            Zeugnis(a, p),
        }.OfType<string>()];
    }

    private static string? Verbinde(params string?[] teile) => teile.OfType<string>().ToList() is { Count: > 0 } l ? string.Join(" · ", l) : null;
}
