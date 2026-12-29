using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Material.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Stand der Angaben beim Ausgeben. Folgebelege übernehmen ihn, statt den Artikel noch einmal zu fragen.</summary>
internal sealed record GespeicherteAngaben(IReadOnlyList<string> Zeilen, IReadOnlyList<Artikelangabe> Angaben, string? Katalogstand)
{
    /// <summary>Bezeichnung im Beleg; null in Angeboten bis v2026.12.25, dort gilt die der Position.</summary>
    public string? Titel { get; init; }

    // Ohne Namen für Aufzählungen: So stehen die Angaben schon in ausgegebenen Angeboten.
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web);

    public string AlsJson() => JsonSerializer.Serialize(this, Format);

    public static GespeicherteAngaben? Aus(string? json) => json is null ? null : JsonSerializer.Deserialize<GespeicherteAngaben>(json, Format);
}

/// <summary>Angaben einer Position für Beleg und Bildschirm.</summary>
/// <param name="Unuebersetzt">Freie Texte, die auf dem englischen Beleg deutsch blieben.</param>
internal sealed record Positionsstand(GespeicherteAngaben Angaben, IReadOnlyList<FehlendePositionsangabe> Fehlend, IReadOnlyList<string> Unuebersetzt, IReadOnlyList<Angabenabweichung> Abweichungen)
{
    /// <summary>Dickentoleranz ohne Vereinbarung an der Position; null, wenn es für diese Ware keine gibt.</summary>
    public Dickentoleranz? Dickenvorgabe { get; init; }

    public static Positionsstand Leer { get; } = Nur([]);

    public static Positionsstand Nur(IReadOnlyList<string> zeilen) => new(new(zeilen, [], null), [], [], []);
}

/// <summary>
/// Fragt das Modul Material, was unter der Bezeichnung steht und was fehlt (docs/konzepte/belegangaben.md). Welche Angabe Pflicht ist, entscheidet nur der Katalog
/// dort; die Position ergänzt, was am Einzelfall hängt. Kosten, Lieferanten und Fremdbearbeiter kennt der Vertrag nicht.
/// </summary>
internal sealed partial class Angebotsangaben(IServiceProvider dienste)
{
    /// <summary>Freie Position mit Zeichnung: ein Teil nach Zeichnung, über dessen Fertigung hier niemand etwas weiß.</summary>
    private const string FreiesTeil = "fertigteil-sonstig";

    private static readonly (string Angabe, string Feld)[] Uebersteuerbar = [("werkstoff", "werkstoff"), ("beschichtung", "oberflaeche"), ("plattenoberflaeche", "oberflaeche"), ("gewicht", "gewichtKg")];

    /// <summary>Je Position der heutige Stand; für eine ausgegebene Version der gespeicherte.</summary>
    public async Task<IReadOnlyDictionary<Guid, Positionsstand>> LesenAsync(AngebotEintrag a, CancellationToken ct)
    {
        if (a.Status != Angebotsstatus.Entwurf)
        {
            return a.Positionen.ToDictionary(p => p.Id, p => GespeicherteAngaben.Aus(p.Angaben) is { } damals ? new(damals, [], [], []) : OhneStamm(p, a.Englisch));
        }
        var stand = a.Positionen.ToDictionary(p => p.Id, p => p.Art == Angebotspositionsart.Einmalkosten ? Positionsstand.Leer : OhneStamm(p, a.Englisch));
        var teile = a.Geordnet.Where(p => p.Art is Angebotspositionsart.Kalkulation or Angebotspositionsart.Zuschnitt or Angebotspositionsart.Artikel || (p.Art == Angebotspositionsart.Frei && p.Zeichnungsnummer is not null)).ToList();
        if (teile.Count == 0 || dienste.GetService<IPositionsangaben>() is not { } material)
        {
            return stand;
        }
        // Die zweite Hälfte fragt dasselbe ohne die Werte der Position: So zeigt der Entwurf, wo er vom Artikel abweicht.
        var eigene = teile.Where(p => p.Art != Angebotspositionsart.Zuschnitt && p.Artikel is not null && (p.Werkstoff is not null || p.Oberflaeche is not null || p.GewichtKg is not null)).ToList();
        var ergebnis = await material.AngabenAsync([.. teile.Select(p => Anfrage(a, p, mitEigenen: true)), .. eigene.Select(p => Anfrage(a, p, mitEigenen: false))], ct);
        for (var i = 0; i < teile.Count; i++)
        {
            var e = ergebnis[i];
            var j = eigene.IndexOf(teile[i]);
            stand[teile[i].Id] = new(new(e.Zeilen, e.Angaben, e.Katalogstand) { Titel = e.Titel }, [.. e.Fehlend, .. e.Fehlend.Any(f => f.Kennung == "rezyklat") ? [] : RezyklatOffen(teile[i]), .. await RezyklatWiderspruchAsync(teile[i], ct), .. await DickeOffenAsync(teile[i], ct)], e.Unuebersetzt, j < 0 ? [] : Abweichungen(teile[i], e, ergebnis[teile.Count + j])) { Dickenvorgabe = e.Dickenvorgabe };
        }
        return stand;
    }

    private static Positionsanfrage Anfrage(AngebotEintrag a, PositionEintrag p, bool mitEigenen)
    {
        var zeilen = a.Zeilen(p);
        var einheit = zeilen.Count > 0 ? zeilen[0].Einheit : null;
        if (p.Art == Angebotspositionsart.Zuschnitt)
        {
            return new(Belegzweck.Angebot, p.Artikel)
            {
                Englisch = a.Englisch,
                Vorlage = p.Artikel is null ? "zuschnitt" : null,
                Bezeichnung = Titel(a, p),
                Partner = a.Partner,
                Menge = zeilen is [var stueck] ? stueck.Menge : null,
                Einheit = einheit,
                Preiseinheit = einheit,
                Zuschnitt = p is { LaengeMm: { } laenge, BreiteMm: { } breite } ? new(laenge, breite, p.StaerkeMm ?? p.AusgangsdickeMm, p.Kante, Dickentoleranz.Aus(p.DickentoleranzMm, p.DickentoleranzMinusMm), p.MasstoleranzMm) : null,
                Material = p is { Artikel: null, Werkstoff: { } werkstoff } ? new(werkstoff, p.Sorte, p.Farbe, p.Rezyklat, p.StaerkeMm < p.AusgangsdickeMm ? "Gehobelt" : p.Oberflaeche) : null,
                KundenSachnummer = p.KundenSachnummer,
            };
        }
        return new(Belegzweck.Angebot, p.Artikel, p.ArtikelIndex)
        {
            Englisch = a.Englisch,
            Vorlage = p.Artikel is null ? FreiesTeil : null,
            Bezeichnung = Titel(a, p),
            Partner = a.Partner,
            Menge = zeilen is [var eine] ? eine.Menge : null,
            Einheit = einheit,
            Preiseinheit = einheit,
            WerkstoffText = mitEigenen ? p.Werkstoff : null,
            OberflaecheText = mitEigenen ? p.Oberflaeche : null,
            GewichtKg = mitEigenen ? p.GewichtKg : null,
            Dickentoleranz = Dickentoleranz.Aus(p.DickentoleranzMm, p.DickentoleranzMinusMm),
            Zeichnungsnummer = p.Zeichnungsnummer,
            KundenSachnummer = p.KundenSachnummer,
        };
    }

    /// <summary>Ohne Plattenartikel weiß niemand, ob es Neuware ist; der Beleg darf es nicht behaupten.</summary>
    private static IEnumerable<FehlendePositionsangabe> RezyklatOffen(PositionEintrag p) => p is { Art: Angebotspositionsart.Zuschnitt, Artikel: null, Rezyklat: null }
        ? [new("rezyklat", "Neuware oder Regenerat", null, null)] : [];

    /// <summary>
    /// Verlangt ist Neuware, die Platte oder Sorte ist aber Regenerat (oder umgekehrt): Das hält das Ausgeben an, auch mit einem Preis von Hand. Beides nennt sonst der Beleg, und eins davon stimmt nicht.
    /// </summary>
    private async Task<IReadOnlyList<FehlendePositionsangabe>> RezyklatWiderspruchAsync(PositionEintrag p, CancellationToken ct)
    {
        if (p is not { Art: Angebotspositionsart.Zuschnitt, Rezyklat: { } verlangt })
        {
            return [];
        }
        bool? neuware = null;
        var was = "";
        if (p.Artikel is { } nummer)
        {
            was = $"Platte {nummer}";
            neuware = dienste.GetService<IArtikelAuskunft>() is { } stamm && await stamm.LesenAsync([nummer], ct) is [var platte, ..] ? platte.Rezyklat == Neuware : null;
        }
        else if (p is { Werkstoff: { } werkstoff, Sorte: { } sorte })
        {
            was = $"Sorte {sorte}";
            neuware = dienste.GetService<IWerkstoffAuskunft>() is { } stamm ? await stamm.SorteIstNeuwareAsync(werkstoff, sorte, ct) : null;
        }
        return neuware is { } ist && ist != (verlangt == Neuware)
            ? [new("rezyklat", $"{(ist ? "Regenerat" : Neuware)} (verlangt, die {was} ist {(ist ? Neuware : "Regenerat")})", null, null)] : [];
    }

    private const string Neuware = "Neuware";

    /// <summary>Kennung in <see cref="FehlendePositionsangabe"/>: Die Toleranz weicht ab, und niemand hat die Platte bestimmt.</summary>
    public const string Ausgangsdicke = "ausgangsdicke";

    private async Task<IReadOnlyList<FehlendePositionsangabe>> DickeOffenAsync(PositionEintrag p, CancellationToken ct) =>
        p is { Art: Angebotspositionsart.Zuschnitt, Werkstoff: not null, AusgangsdickeMm: null } && dienste.GetService<IToleranzvorgaben>() is { } toleranzen
        && await toleranzen.AusgangsdickePruefenAsync(Dickentoleranz.Aus(p.DickentoleranzMm, p.DickentoleranzMinusMm), p.Oberflaeche ?? "Gehobelt", ct)
            ? [new(Ausgangsdicke, "Dicke der Platte (andere Toleranz als die Vorgabe)", null, null)] : [];

    public static string Titel(AngebotEintrag a, PositionEintrag p) => a.Englisch ? p.BezeichnungEn ?? p.Bezeichnung : p.Bezeichnung;

    private static List<Angabenabweichung> Abweichungen(PositionEintrag p, Positionsangaben mit, Positionsangaben ohne)
    {
        static string? Text(Positionsangaben a, string kennung) => a.Angaben.FirstOrDefault(x => x.Kennung == kennung)?.Text;
        bool Gesetzt(string feld) => feld switch { "werkstoff" => p.Werkstoff is not null, "oberflaeche" => p.Oberflaeche is not null, _ => p.GewichtKg is not null };
        // Weiß der Artikel nichts, ist die Angabe an der Position keine Abweichung, sondern die einzige Quelle.
        return [.. Uebersteuerbar.Where(u => Gesetzt(u.Feld)).Select(u => (u.Feld, Hier: Text(mit, u.Angabe), Dort: Text(ohne, u.Angabe)))
            .Where(x => x.Hier is not null && x.Dort is not null && x.Hier != x.Dort).Select(x => new Angabenabweichung(x.Feld, x.Hier!, x.Dort!))];
    }

    /// <summary>Leistungen ohne Zeichnung, Belege aus der Zeit vor dem Katalog und der Betrieb ohne das Modul Material: was an der Position steht.</summary>
    private static Positionsstand OhneStamm(PositionEintrag p, bool en) => Positionsstand.Nur([.. new[]
    {
        Verbinde(p.Werkstoff, p.Oberflaeche),
        Verbinde(p.Zeichnungsnummer is { } z && !Zeichnungsindex.IstOhne(p.ArtikelIndex) ? $"{(en ? "Drawing" : "Zeichnung")} {z}{(p.ArtikelIndex is { } i ? $", {(en ? "revision" : "Index")} {i}" : "")}" : null,
            p.KundenSachnummer is { } s ? $"{(en ? "Your part no." : "Ihre Sachnummer")} {s}" : null),
        p.GewichtKg is { } kg ? $"{(en ? kg.ToString("#,##0.######", CultureInfo.InvariantCulture) : Angebotstext.Zahl(kg))}\u00a0kg/{(en ? "pc" : "Stk")}" : null,
    }.OfType<string>()]);

    private static string? Verbinde(params string?[] teile) => teile.OfType<string>().ToList() is { Count: > 0 } l ? string.Join(" · ", l) : null;

    /// <summary>Bis v2026.12.23 stand der Bezug von Einmalkosten nur im Text; eine neue Version löst ihn in den Verweis auf.</summary>
    public static int? AlterBezug(string? text) => text is not null && Bezugstext().Match(text) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"^Einmalkosten zu Position ([0-9]{1,5})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Bezugstext();
}
