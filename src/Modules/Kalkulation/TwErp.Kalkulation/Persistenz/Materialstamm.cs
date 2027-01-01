using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Persistenz;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Verbindung zum Modul Material (optional, T4): ergänzt Materialpositionen aus Artikel, Werkstoff und Materialpreis (<see cref="Materialpreise"/>), lässt das Gewicht
/// rechnen (F9) und prüft Artikel und Index des Teils. Was schon in der Position steht, bleibt „Stand von damals“ (B7); nur das Gewicht
/// folgt immer aus Maß und Dichte der Position.
/// </summary>
internal static class Materialstamm
{
    private static bool MitDatenbank(IServiceProvider dienste) => dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert;

    public static async Task<IReadOnlyDictionary<string, ArtikelInfo>> ArtikelAsync(IServiceProvider dienste, IEnumerable<string?> nummern, CancellationToken ct)
    {
        var gesucht = nummern.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return gesucht.Count == 0 || !MitDatenbank(dienste) || dienste.GetService<IArtikelAuskunft>() is not { } auskunft
            ? new Dictionary<string, ArtikelInfo>()
            : (await auskunft.LesenAsync(gesucht, ct)).ToDictionary(a => a.Nummer, StringComparer.Ordinal);
    }

    public static async Task<IReadOnlyDictionary<string, WerkstoffInfo>> WerkstoffeAsync(IServiceProvider dienste, IEnumerable<string?> nummern, CancellationToken ct)
    {
        var gesucht = nummern.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return gesucht.Count == 0 || !MitDatenbank(dienste) || dienste.GetService<IWerkstoffAuskunft>() is not { } auskunft
            ? new Dictionary<string, WerkstoffInfo>()
            : (await auskunft.LesenAsync(gesucht, ct)).ToDictionary(w => w.Nummer, StringComparer.Ordinal);
    }

    /// <summary>
    /// Materialpositionen rechenbar machen. Beim Sichern (<paramref name="bisher"/> bzw. <paramref name="sichern"/>) sind gesperrte und
    /// archivierte Artikel nur zulässig, wenn die Kalkulation sie schon verwendet.
    /// </summary>
    /// <param name="ohnePreisErlaubt">Eine Position ohne Preis ist kein Fehler (Vorlage, die noch jemand ergänzt).</param>
    /// <returns>Den ergänzten Auftrag oder eine Meldung.</returns>
    public static async Task<(Kalkulationsauftrag Auftrag, string? Fehler)> ErgaenzenAsync(Kalkulationsauftrag auftrag, Kalkulationsauftrag? bisher, bool sichern, IServiceProvider dienste, CancellationToken ct, bool ohnePreisErlaubt = false)
    {
        if (auftrag.Materialpositionen is not { Count: > 0 } positionen || positionen.Any(p => p is null))
        {
            return (auftrag, auftrag.Materialpositionen?.Any(p => p is null) == true ? "Eine Materialposition ist leer." : null);
        }
        var artikel = await ArtikelAsync(dienste, positionen.Select(p => Leer(p.Artikel)), ct);
        var werkstoffnummern = positionen.Select(p => Leer(p.Werkstoff) ?? (Leer(p.Artikel) is { } a ? artikel.GetValueOrDefault(a)?.Werkstoff : null)).ToList();
        var werkstoffe = await WerkstoffeAsync(dienste, werkstoffnummern, ct);
        var rechner = dienste.GetService<IHalbzeugrechner>();
        var mitStamm = sichern && dienste.GetService<IArtikelAuskunft>() is not null;
        var alte = bisher?.Materialpositionen ?? [];
        var ergebnis = new List<Materialposition>(positionen.Count);
        foreach (var (p, i) in positionen.Select((p, i) => (p, i)))
        {
            var wer = $"Materialposition {i + 1}";
            var info = Leer(p.Artikel) is { } nummer ? artikel.GetValueOrDefault(nummer) : null;
            var schonVerwendet = alte.Any(b => b.Artikel == Leer(p.Artikel));
            if (mitStamm && Leer(p.Artikel) is { } gesucht && !schonVerwendet)
            {
                if (info is null)
                {
                    return (auftrag, $"{wer}: Den Artikel {gesucht} gibt es im Stamm nicht.");
                }
                if (info.Gesperrt || info.Status == "Archiviert")
                {
                    return (auftrag, $"{wer}: Artikel {gesucht} ist {(info.Gesperrt ? "gesperrt" : "archiviert")}; einen anderen wählen.");
                }
            }
            var neu = Ergaenzt(p, info, werkstoffnummern[i] is { } w ? werkstoffe.GetValueOrDefault(w) : null, werkstoffnummern[i], alte);
            if (neu.Endstaerke is { } end && end < neu.Mass1 && info?.Oberflaeche == "Pressblank")
            {
                return (auftrag, $"{wer}: Die Platte {info.Nummer} ist pressblank und wird nicht gehobelt. Für {end.ToString("0.###", CultureInfo.GetCultureInfo("de-DE"))} mm eine gehobelte Platte wählen.");
            }
            if (neu.Art == Materialart.Zuschnitt && neu.Form is { } form && rechner is not null)
            {
                var g = rechner.Zuschnitt(form, new Artikelmasse(neu.Mass1, neu.Mass2, neu.Mass3, neu.Laenge, neu.Breite), neu.DichteGcm3 ?? 0m);
                if (g.Fehler.Count > 0 && neu.Einheit == "KG")
                {
                    return (auftrag, $"{wer}: {string.Join(" ", g.Fehler.Values)}");
                }
                neu = neu with { KgJeZuschnitt = g.Fehler.Count > 0 ? null : g.Kg, Gewichtsweg = g.Fehler.Count > 0 ? null : g.Rechenweg };
            }
            ergebnis.Add(neu);
        }
        // Erst jetzt stehen Maße und Gewicht fest, mit denen sich ein Preis je m² oder m umrechnen lässt.
        var offen = Enumerable.Range(0, ergebnis.Count).Where(i => ergebnis[i] is { PreisEuro: null, Beigestellt: false }).ToList();
        foreach (var (i, preis) in offen.Zip(await Materialpreise.FindenAsync([.. offen.Select(i => ergebnis[i])], dienste, ct)))
        {
            if (preis?.PreisEuro is not null)
            {
                ergebnis[i] = preis.Auf(ergebnis[i]);
            }
            else if (preis?.Meldung is { } grund && !ohnePreisErlaubt)
            {
                return (auftrag, $"Materialposition {i + 1}: Der Preis fehlt. {grund}");
            }
        }
        return (auftrag with { Materialpositionen = ergebnis }, null);
    }

    private static Materialposition Ergaenzt(Materialposition p, ArtikelInfo? info, WerkstoffInfo? werkstoff, string? werkstoffnummer, IReadOnlyList<Materialposition> alte)
    {
        var zuschnitt = p.Art == Materialart.Zuschnitt;
        // Maße aus dem Artikel nur zusammen mit der Form: sonst mischten sich Ø und Dicke.
        var ausArtikel = zuschnitt && Leer(p.Form) is null && info is { Form: not ("Teil" or "Granulat" or "Pulver" or "Profil") };
        var nachweis = zuschnitt ? Leer(p.Verschnittnachweis) : null;
        var neu = p with
        {
            Artikel = Leer(p.Artikel),
            Werkstoff = werkstoffnummer,
            Bezeichnung = Leer(p.Bezeichnung) ?? info?.Bezeichnung ?? werkstoff?.Bezeichnung ?? "",
            Form = !zuschnitt ? null : ausArtikel ? info!.Form : Leer(p.Form),
            Mass1 = !zuschnitt ? null : p.Mass1 ?? (ausArtikel ? info!.Masse?.Mass1 : null),
            Mass2 = !zuschnitt ? null : p.Mass2 ?? (ausArtikel ? info!.Masse?.Mass2 : null),
            Mass3 = !zuschnitt ? null : p.Mass3 ?? (ausArtikel ? info!.Masse?.Mass3 : null),
            Laenge = zuschnitt ? p.Laenge : null,
            Breite = zuschnitt ? p.Breite : null,
            Endstaerke = zuschnitt ? p.Endstaerke : null,
            KgJeZuschnitt = zuschnitt ? p.KgJeZuschnitt : null,
            Gewichtsweg = null,
            TeileJeZuschnitt = zuschnitt ? p.TeileJeZuschnitt : 1,
            MengeJeTeil = zuschnitt ? 1m : p.MengeJeTeil,
            DichteGcm3 = p.DichteGcm3 is > 0 ? p.DichteGcm3 : info?.DichteGcm3 is > 0 ? info.DichteGcm3 : werkstoff?.DichteGcm3,
            Einheit = Leer(p.Einheit)?.ToUpperInvariant() ?? "KG",
            Verschnittnachweis = nachweis?[..Math.Min(nachweis.Length, Materialposition.VerschnittnachweisMaxLaenge)],
            Verschnittmenge = nachweis is not null && p.Verschnittmenge is > 0 ? p.Verschnittmenge : null,
        };
        if (neu.Beigestellt)
        {
            return neu with { PreisEuro = null, Preisherkunft = Preisherkunft.Manuell, Preisstand = null, Preisnachweis = null, Preisstichtag = null };
        }
        // Preis von Hand: der Stand ist der Tag der Eingabe und bleibt, solange der Preis bleibt.
        return neu.Preisherkunft == Preisherkunft.Manuell && neu.PreisEuro is { } preis
            ? neu with { Preisstand = alte.FirstOrDefault(b => b.PreisEuro == preis && b.Preisherkunft == Preisherkunft.Manuell && b.Bezeichnung == neu.Bezeichnung)?.Preisstand ?? neu.Preisstand ?? Heute(), Preisnachweis = null, Preisstichtag = null }
            : neu with { Preisnachweis = Materialpreise.Gekuerzt(Leer(neu.Preisnachweis)) };
    }

    /// <summary>Form, Maße, Werkstoff und Dichte aus dem Stamm in die Positionen, ohne Prüfung: genug, um nach dem Preis zu fragen.</summary>
    public static async Task<IReadOnlyList<Materialposition>> MasseErgaenzenAsync(IReadOnlyList<Materialposition> positionen, IServiceProvider dienste, CancellationToken ct)
    {
        var artikel = await ArtikelAsync(dienste, positionen.Select(p => Leer(p.Artikel)), ct);
        ArtikelInfo? Info(Materialposition p) => Leer(p.Artikel) is { } n ? artikel.GetValueOrDefault(n) : null;
        var werkstoffe = await WerkstoffeAsync(dienste, positionen.Select(p => Leer(p.Werkstoff) ?? Info(p)?.Werkstoff), ct);
        return [.. positionen.Select(p => (Position: p, Info: Info(p), Werkstoff: Leer(p.Werkstoff) ?? Info(p)?.Werkstoff))
            .Select(x => Ergaenzt(x.Position, x.Info, x.Werkstoff is { } w ? werkstoffe.GetValueOrDefault(w) : null, x.Werkstoff, []))];
    }

    public static DateOnly Heute() => Betriebsuhr.Heute();

    /// <summary>
    /// Teil prüfen und ergänzen: Artikel und Index müssen im Stamm stehen und der Index darf nicht gesperrt sein (F4); ein Bezug, den die
    /// Kalkulation schon hat, bleibt gültig. Zeichnungsnummer und Kunde kommen aus dem Artikel.
    /// </summary>
    /// <returns>Den Teilbezug oder Meldungen am Feld.</returns>
    public static async Task<(Teilbezug? Teil, Dictionary<string, string[]>? Fehler)> TeilAsync(Teilbezug? teil, Teilbezug? bisher, IServiceProvider dienste, CancellationToken ct)
    {
        static (Teilbezug?, Dictionary<string, string[]>?) Schlecht(string feld, string meldung) => (null, new() { [feld] = [meldung] });
        var kunde = Leer(teil?.Kunde);
        if (kunde?.Length > KalkulationEintrag.TextMaxLaenge)
        {
            return Schlecht("kunde", $"Der Kunde darf höchstens {KalkulationEintrag.TextMaxLaenge} Zeichen haben.");
        }
        if (Leer(teil?.Artikel) is not { } nummer)
        {
            return teil?.OhneArtikel == true
                ? (new Teilbezug(Zeichnungsnummer: Gekuerzt(teil.Zeichnungsnummer), Kunde: kunde, OhneArtikel: true), null)
                : Schlecht("artikel", "Der Artikel fehlt. Ein neues Zeichnungsteil in MM05 erfassen oder „Ohne Artikel“ wählen.");
        }
        var index = Leer(teil!.Index);
        if (nummer.Length > KalkulationEintrag.ArtikelMaxLaenge || index?.Length > KalkulationEintrag.IndexMaxLaenge)
        {
            return Schlecht(nummer.Length > KalkulationEintrag.ArtikelMaxLaenge ? "artikel" : "index", "Zu lang.");
        }
        if (dienste.GetService<IArtikelAuskunft>() is null)
        {
            return index is null ? Schlecht("index", "Der Zeichnungsindex fehlt.") : (new Teilbezug(nummer, index, Gekuerzt(teil.Zeichnungsnummer), kunde), null);
        }
        var info = (await ArtikelAsync(dienste, [nummer], ct)).GetValueOrDefault(nummer);
        var bleibt = bisher?.Artikel == nummer;
        if (info is null)
        {
            return bleibt ? (teil with { Kunde = kunde, OhneArtikel = false }, null) : Schlecht("artikel", $"Den Artikel {nummer} gibt es nicht.");
        }
        if (!bleibt && (info.Gesperrt || info.Status == "Archiviert"))
        {
            return Schlecht("artikel", $"Artikel {nummer} ist {(info.Gesperrt ? "gesperrt" : "archiviert")}.");
        }
        if (!info.Zeichnungsteil && info.Indizes is not { Count: > 0 })
        {
            return Schlecht("artikel", $"Artikel {nummer} ist kein Zeichnungsteil und hat keinen Index.");
        }
        if (index is null)
        {
            return Schlecht("index", "Der Zeichnungsindex fehlt.");
        }
        var zeile = info.Indizes?.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase));
        if (!(bleibt && string.Equals(bisher!.Index, index, StringComparison.OrdinalIgnoreCase)))
        {
            if (zeile is null)
            {
                return Schlecht("index", $"Den Index {index} gibt es am Artikel {nummer} nicht.");
            }
            if (zeile.Status == "Gesperrt")
            {
                return Schlecht("index", $"Der Index {index} ist gesperrt; einen freigegebenen oder den in Arbeit wählen.");
            }
        }
        return (new Teilbezug(nummer, zeile?.Index ?? index, Gekuerzt(info.Zeichnungsnummer), kunde ?? Gekuerzt(info.Kunde)), null);
    }

    private static string? Gekuerzt(string? text) => Leer(text) is { } t ? t[..Math.Min(t.Length, KalkulationEintrag.TextMaxLaenge)] : null;

    internal static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
