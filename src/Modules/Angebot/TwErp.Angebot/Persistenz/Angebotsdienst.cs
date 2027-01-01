using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Füllt ein Angebot aus Mappe, Kalkulation und Kundenstamm, übernimmt Eingaben und stellt die Ausgabe zusammen. Fremde Verträge löst er optional auf (T4);
/// Kalkulation und Mappe liest er nur, wenn der angemeldete Benutzer sie sehen darf.
/// </summary>
internal sealed class Angebotsdienst(AngebotDbContext db, IServiceProvider dienste, IBerechtigungen rechte, IAktuellerBenutzer benutzer, Angebotsangaben angaben, Angebotspreise preise, Freigabedienst freigabe)
{
    /// <summary>Ab diesem Alter der Materialpreise weist der Entwurf darauf hin (derselbe Richtwert wie in der Kalkulation).</summary>
    public const int PreisstandAltTage = 90;

    private readonly Dictionary<(int, int?), KalkulationInfo?> _kalkulationen = [];

    private IKundenAuskunft? Kunden => dienste.GetService<IKundenAuskunft>();

    public static DateOnly Heute() => Betriebsuhr.Heute();

    // ---- Fremde Angaben ----

    /// <summary>Version einer Kalkulation, ohne <paramref name="version"/> die geltende; null, wenn es sie nicht gibt oder der Benutzer sie nicht sehen darf.</summary>
    public async Task<KalkulationInfo?> KalkulationAsync(int nummer, int? version, CancellationToken ct)
    {
        if (_kalkulationen.TryGetValue((nummer, version), out var bekannt))
        {
            return bekannt;
        }
        var info = dienste.GetService<IKalkulationAuskunft>() is { } auskunft && await rechte.HatAsync(KalkulationRechte.KalkulationSehen, ct)
            ? version is { } v ? await auskunft.LesenAsync(nummer, v, ct) : await auskunft.FreigegebeneAsync(nummer, ct)
            : null;
        return _kalkulationen[(nummer, version)] = info;
    }

    public async Task<Mappeninfo?> MappeAsync(int anfrage, CancellationToken ct) =>
        dienste.GetService<IAnfragemappe>() is { } mappen && await rechte.HatAsync(KalkulationRechte.AnfrageSehen, ct) ? await mappen.LesenAsync(anfrage, ct) : null;

    public async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => await db.Einstellungen.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();

    // ---- Anlegen ----

    /// <summary>Abbild des Kunden: Anschrift, Ansprechpartner, Bedingungen und Steuerfall. Ohne Partnernummer bleibt es beim Namen der Anfrage.</summary>
    public async Task KundendatenAsync(AngebotEintrag a, string? partner, string name, CancellationToken ct)
    {
        var k = partner is not null && Kunden is { } kunden ? await kunden.LesenAsync(partner, ct) : null;
        var person = k?.Ansprechpartner.FirstOrDefault(p => p.VorgabeAngebot) ?? (k?.Ansprechpartner is [var einziger] ? einziger : null);
        (a.Partner, a.Kunde) = (k?.Nummer ?? partner, Kurz(k?.Kurzname ?? name, Angebotsregeln.KundeMaxLaenge)!);
        (a.Sprache, a.Waehrung, a.Steuerfall) = (Angebotsregeln.Belegsprache(k?.Sprache), k?.Waehrung ?? "EUR", k?.Steuerfall);
        (a.Ansprechpartner, a.AnsprechpartnerEMail) = (Kurz(person?.Name, Angebotsregeln.NameMaxLaenge), Kurz(person?.EMail, Angebotsregeln.EmpfaengerMaxLaenge));
        var (zahlung, lieferung) = Bedingungen(k);
        (a.Zahlungsbedingung, a.Lieferbedingung) = (zahlung.In(a.Englisch), lieferung.In(a.Englisch));
        a.Anschrift = Anschrift(k);
    }

    /// <summary>Wortlaut einer Bedingung im Kundenstamm; ohne englischen steht der deutsche da und hält das Ausgeben auf.</summary>
    private sealed record Bedingung(string? De, string? En)
    {
        public string? In(bool englisch) => englisch ? En ?? De : De;
    }

    private static (Bedingung Zahlung, Bedingung Lieferung) Bedingungen(KundeInfo? k)
    {
        static string? T(string? text) => Kurz(Angebotsregeln.Leer(text), Angebotsregeln.BedingungMaxLaenge);
        return (new(T(k?.Zahlungsbedingung?.Belegtext ?? k?.Zahlungsbedingung?.Bezeichnung), T(k?.Zahlungsbedingung?.BelegtextEn)),
            new(T(k?.Lieferbedingung?.Belegtext ?? k?.Lieferbedingung?.Bezeichnung), T(k?.Lieferbedingung?.BelegtextEn)));
    }

    /// <summary>Zahlungsbedingung laut Kundenstamm, deutsch und englisch; leer, wenn dort keine steht.</summary>
    internal static IReadOnlyList<string> Zahlungsbedingungen(KundeInfo? k) => Bedingungen(k).Zahlung is var z ? [.. new[] { z.De, z.En }.OfType<string>()] : [];

    /// <summary>Bedingungen, die auf dem englischen Beleg wörtlich deutsch aus dem Kundenstamm stehen. Ein von Hand geschriebener Text gilt als übersetzt.</summary>
    public async Task<IReadOnlyList<string>> DeutscheBedingungenAsync(AngebotEintrag a, CancellationToken ct)
    {
        if (!a.Englisch || a.Partner is not { } partner || Kunden is not { } kunden || await kunden.LesenAsync(partner, ct) is not { } k)
        {
            return [];
        }
        var (zahlung, lieferung) = Bedingungen(k);
        static bool Deutsch(string? text, Bedingung b) => text is not null && text == b.De && text != b.En;
        return [.. new[] { Deutsch(a.Zahlungsbedingung, zahlung) ? "Zahlungsbedingung" : null, Deutsch(a.Lieferbedingung, lieferung) ? "Lieferbedingung" : null }.OfType<string>()];
    }

    /// <summary>Wechselt die Sprache des Entwurfs. Was wörtlich aus dem Kundenstamm kam, wechselt mit; eigene Texte bleiben.</summary>
    internal async Task SpracheAsync(AngebotEintrag a, string sprache, CancellationToken ct)
    {
        if (a.Sprache == sprache)
        {
            return;
        }
        var vorher = a.Englisch;
        a.Sprache = sprache;
        foreach (var p in a.Positionen.Where(p => p.Text == Angebotsregeln.Absage(vorher)))
        {
            p.Text = Angebotsregeln.Absage(a.Englisch);
        }
        if (a.Partner is { } partner && Kunden is { } kunden)
        {
            var (zahlung, lieferung) = Bedingungen(await kunden.LesenAsync(partner, ct));
            a.Zahlungsbedingung = a.Zahlungsbedingung == zahlung.In(vorher) ? zahlung.In(a.Englisch) : a.Zahlungsbedingung;
            a.Lieferbedingung = a.Lieferbedingung == lieferung.In(vorher) ? lieferung.In(a.Englisch) : a.Lieferbedingung;
        }
    }

    /// <summary>Name, Durchwahl und E-Mail des Bearbeiters aus dem Benutzerstamm; wer dort fehlt, bleibt wie gespeichert.</summary>
    public async Task KontaktAsync(AngebotEintrag a, CancellationToken ct)
    {
        if (a.BetreuerId is { } id && dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis && (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Id == id) is { } person)
        {
            (a.BetreuerTelefon, a.BetreuerEMail) = (Angebotsregeln.Leer(person.Telefon), Angebotsregeln.Leer(person.EMail));
        }
    }

    /// <summary>Beleg des heutigen Stands; für das Ausgeben mit den Angaben, die danach an den Positionen gespeichert werden.</summary>
    public async Task<(Beleg Beleg, IReadOnlyDictionary<Guid, Positionsstand> Stand)> BelegAsync(AngebotEintrag a, Belegzustand zustand, CancellationToken ct)
    {
        var stand = await angaben.LesenAsync(a, ct);
        var ersetzt = a.Versionsnummer == 1 ? null
            : await db.Angebote.AsNoTracking().Where(v => v.Nummer == a.Nummer && v.Versionsnummer < a.Versionsnummer && v.AusgegebenAm != null).OrderByDescending(v => v.Versionsnummer)
                .Select(v => new Vorversion(v.Versionsnummer, v.Angebotsdatum)).FirstOrDefaultAsync(ct);
        return (Angebotsbeleg.Erzeugen(a, zustand, stand, await DeutscheBedingungenAsync(a, ct), ersetzt), stand);
    }

    /// <summary>Anschrift aus der Rechnungsadresse; leer, solange Straße und Ort fehlen, damit kein halber Empfänger im Beleg steht.</summary>
    internal static string Anschrift(KundeInfo? k)
    {
        if (k?.Rechnungsadresse is not { } r || string.IsNullOrWhiteSpace(r.Ort))
        {
            return "";
        }
        var name = Angebotsregeln.Leer(r.Empfaenger);
        IEnumerable<string?> zeilen = [name ?? k.Name, name is null ? k.Name2 : null, r.Strasse, r.Zusatz, $"{r.Plz} {r.Ort}".Trim(), r.Land == "DE" ? null : Landname(r.Land)];
        return string.Join('\n', zeilen.Select(z => Kurz(Angebotsregeln.Leer(z), Angebotsregeln.AnschriftZeileMaxLaenge)).OfType<string>());
    }

    private static string Landname(string kennung)
    {
        try
        {
            return new RegionInfo(kennung).EnglishName.ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            return kennung;
        }
    }

    /// <summary>Positionen der Mappe: freigegebene mit Preisen und Einmalkosten, nicht machbare als Text. Offene bleiben weg; die Seite nennt sie.</summary>
    public async Task PositionenAusMappeAsync(AngebotEintrag a, Mappeninfo mappe, CancellationToken ct)
    {
        foreach (var p in mappe.Positionen)
        {
            await PositionAusMappeAsync(a, p, ct);
        }
    }

    /// <summary>false, wenn es zu der Position (noch) nichts anzubieten gibt.</summary>
    public async Task<bool> PositionAusMappeAsync(AngebotEintrag a, Mappenposition p, CancellationToken ct)
    {
        if (p.Status == Mappenpositionsstatus.NichtMachbar)
        {
            // Der Grund bleibt intern; ob und wie der Kunde ihn erfährt, entscheidet der Vertrieb im Positionstext.
            var absage = Anfuegen(a, Teil(p, Angebotspositionsart.Text));
            absage.Text = Angebotsregeln.Absage(a.Englisch);
            return true;
        }
        if (!Mappenstand.Anbietbar(p) || await KalkulationAsync(p.Kalkulation!.Value, p.FreigegebeneVersion, ct) is not { } k)
        {
            return false;
        }
        Kalkuliert(a, Teil(p, Angebotspositionsart.Kalkulation), k, p.Mengen, p.LieferzeitAt);
        return true;
    }

    /// <summary>Freigegebene Kalkulation ohne Anfrage als Position: alle kalkulierten Mengen, Einmalkosten daneben.</summary>
    public static void PositionAusKalkulation(AngebotEintrag a, KalkulationInfo k) => Kalkuliert(a, new()
    {
        Art = Angebotspositionsart.Kalkulation,
        Artikel = Angebotsregeln.Leer(k.Artikel),
        ArtikelIndex = Angebotsregeln.Leer(k.Index),
        Zeichnungsnummer = Angebotsregeln.Leer(k.Zeichnungsnummer),
        Bezeichnung = Kurz(k.Bezeichnung, Angebotsregeln.BezeichnungMaxLaenge)!,
    }, k, [.. k.Staffel.Select(s => s.Menge).Order()], null);

    /// <summary>Freigegebene Kalkulation zum Übernehmen, sonst der Grund und wie es weitergeht.</summary>
    public async Task<(KalkulationInfo? Kalkulation, string? Grund)> FreigegebeneAsync(int nummer, CancellationToken ct)
    {
        if (await KalkulationAsync(nummer, null, ct) is { } k)
        {
            return (k, null);
        }
        return (null, await KalkulationsstandAsync(nummer, ct) switch
        {
            null => $"Die Kalkulation {nummer} gibt es nicht.",
            { Verworfen: true } => $"Kalkulation {nummer} ist verworfen. In KA02 eine neue Version anlegen und freigeben, danach hier übernehmen.",
            { OhneArtikel: true } => $"Kalkulation {nummer} ist noch nicht freigegeben und hat keinen Artikel. In KA02 einen Artikel oder Vorartikel eintragen und freigeben, danach hier übernehmen.",
            _ => $"Kalkulation {nummer} ist noch nicht freigegeben. In KA02 freigeben, danach hier übernehmen.",
        });
    }

    public async Task<Kalkulationsstand?> KalkulationsstandAsync(int nummer, CancellationToken ct) => dienste.GetService<IKalkulationAuskunft>() is { } auskunft ? await auskunft.StandAsync(nummer, ct) : null;

    private static void Kalkuliert(AngebotEintrag a, PositionEintrag neu, KalkulationInfo k, IReadOnlyList<int> mengen, int? lieferzeit)
    {
        var position = Anfuegen(a, neu);
        (position.Kalkulation, position.Kalkulationsversion, position.LieferzeitAt) = (k.Nummer, k.Version, lieferzeit ?? k.LieferzeitAt);
        var zeilen = mengen.Take(Angebotsregeln.MengenzeilenMax).Select(menge => (JeEinheit: JeEinheit(k, menge), Menge: (decimal)menge)).ToList();
        var preiseinheit = Preisrechnung.Preiseinheit(zeilen);
        foreach (var (je, menge) in zeilen)
        {
            Anfuegen(a, position, menge, "STK", preiseinheit, InEuro(a) ? je : null);
        }
        foreach (var e in k.Einmalkosten)
        {
            Einmalkosten(a, position, k, e);
        }
    }

    private static PositionEintrag Teil(Mappenposition p, Angebotspositionsart art) => new()
    {
        Art = art,
        Anfrageposition = p.Position,
        Artikel = p.Artikel,
        ArtikelIndex = p.Index,
        Zeichnungsnummer = Angebotsregeln.Leer(p.Zeichnungsnummer),
        KundenSachnummer = p.KundenSachnummer,
        Bezeichnung = p.Bezeichnung,
        // Nur was in der Anfrage laut Zeichnung steht; alles Übrige weiß der Artikel.
        Werkstoff = Kurz(Angebotsregeln.Leer(p.Werkstoff), Angebotsregeln.AngabeMaxLaenge),
        Oberflaeche = Kurz(Angebotsregeln.Leer(p.Oberflaeche), Angebotsregeln.AngabeMaxLaenge),
        GewichtKg = p.GewichtKg,
    };

    private static void Einmalkosten(AngebotEintrag a, PositionEintrag teil, KalkulationInfo k, KalkulierteEinmalkosten e)
    {
        var position = Anfuegen(a, new PositionEintrag
        {
            Art = Angebotspositionsart.Einmalkosten,
            Anfrageposition = teil.Anfrageposition,
            Artikel = teil.Artikel,
            ArtikelIndex = teil.ArtikelIndex,
            Bezeichnung = Kurz(e.Bezeichnung, Angebotsregeln.BezeichnungMaxLaenge)!,
            BezugId = teil.Id,
            Kalkulation = k.Nummer,
            Kalkulationsversion = k.Version,
        });
        Anfuegen(a, position, 1m, "STK", 1, InEuro(a) ? e.Angebotswert : null);
    }

    internal static PositionEintrag Anfuegen(AngebotEintrag a, PositionEintrag p)
    {
        (p.Id, p.AngebotId, p.Nummer) = (Guid.CreateVersion7(), a.Id, Angebotsregeln.NaechsteNummer(a.Positionen.Select(x => x.Nummer)));
        a.Positionen.Add(p);
        return p;
    }

    private static void Anfuegen(AngebotEintrag a, PositionEintrag p, decimal menge, string einheit, int preiseinheit, decimal? jeEinheit)
    {
        var z = new MengenzeileEintrag { Id = Guid.CreateVersion7(), AngebotId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Menge = menge, Einheit = einheit, Preiseinheit = preiseinheit, Grundpreis = jeEinheit };
        z.Rechnen(null);
        a.Mengenzeilen.Add(z);
    }

    /// <summary>Ungerundeter Preis je Stück zu genau dieser Menge; eine nicht kalkulierte Menge bekommt keinen Preis, auch keinen geschätzten.</summary>
    internal static decimal? JeEinheit(KalkulationInfo k, decimal menge) => k.Staffel.FirstOrDefault(s => s.Menge == menge) is { } s ? s.VerkaufspreisUngerundet / s.Menge : null;

    /// <summary>Kalkulationen rechnen in Euro. Umgerechnet wird nirgends: In einer anderen Währung hat ihre Position keinen Ausgangspreis, sonst würden aus 7,34 € stillschweigend 7,34 CHF.</summary>
    internal static bool InEuro(AngebotEintrag a) => a.Waehrung == "EUR";

    internal static string NichtInEuro(AngebotEintrag a) => $"Kalkulation in EUR, Angebot in {a.Waehrung}; umgerechnet wird nicht. Preis in {a.Waehrung} eingeben.";

    /// <summary>
    /// Bis v2026.12.30 kam die Euro-Zahl einer Kalkulation ungerechnet in ein Angebot anderer Währung. Seitdem hat eine solche Zeile keinen Grundpreis; hat sie einen, ist ihr Preis diese Zahl oder mit Nachlass
    /// aus ihr gerechnet. Ein Preis von Hand ist in der Währung des Angebots gemeint.
    /// </summary>
    internal static bool EuroUngerechnet(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag z) =>
        !InEuro(a) && p.Kalkulation is not null && z.Grundpreis is not null && z is not { Abweichend: true, Nachlass: null };

    private static List<string> EuroUngerechnet(AngebotEintrag a) => [.. a.Geordnet.Where(p => a.Zeilen(p).Any(z => EuroUngerechnet(a, p, z)))
        .Select(p => $"Position {p.Nummer}: Kalkulation in EUR, Angebot in {a.Waehrung}. Der Preis ist die nicht umgerechnete Euro-Zahl. Preis in {a.Waehrung} eingeben; „Preise neu holen“ entfernt die alte Zahl.")];

    internal static decimal? JeEinheit(AngebotEintrag a, KalkulationInfo k, decimal menge) => InEuro(a) ? JeEinheit(k, menge) : null;

    // ---- Neuere Kalkulation ----

    /// <summary>Alle Positionen dieser Kalkulation auf die geltende Version umstellen. Nachlässe in % bleiben und wirken auf den neuen Preis, Preise von Hand bleiben stehen.</summary>
    public async Task<bool> NeuereKalkulationAsync(AngebotEintrag a, PositionEintrag anlass, CancellationToken ct)
    {
        if (anlass.Kalkulation is not { } nummer || await KalkulationAsync(nummer, null, ct) is not { } k || k.Version <= anlass.Kalkulationsversion)
        {
            return false;
        }
        var indexwechsel = !string.Equals(k.Index, anlass.ArtikelIndex, StringComparison.OrdinalIgnoreCase);
        var bisher = await KalkulationAsync(nummer, anlass.Kalkulationsversion, ct);
        var mappe = a.Anfrage is { } anfrage ? await MappeAsync(anfrage, ct) : null;
        foreach (var p in a.Positionen.Where(p => p.Kalkulation == nummer).ToList())
        {
            if (p.Art == Angebotspositionsart.Kalkulation && mappe?.Positionen.FirstOrDefault(m => m.Position == p.Anfrageposition) is { } gefragt)
            {
                NeueMengen(a, p, gefragt.Mengen, bisher, k);
            }
            else if (p is { Art: Angebotspositionsart.Kalkulation, Anfrageposition: null } && bisher is not null && a.Zeilen(p).Select(z => z.Menge).Order().SequenceEqual(bisher.Staffel.Select(s => (decimal)s.Menge).Order()))
            {
                // Ohne Anfrage ist die Staffel der Kalkulation die gefragte; wer andere Mengen anbietet, behält sie.
                NeueMengen(a, p, [.. k.Staffel.Select(s => s.Menge).Order()], bisher, k);
            }
            foreach (var z in a.Zeilen(p))
            {
                var vonHand = z is { Abweichend: true, Nachlass: null } ? z.Preis : null;
                z.Grundpreis = Neupreis(a, p, z, k);
                z.Rechnen(vonHand);
            }
            (p.Kalkulationsversion, p.ArtikelIndex) = (k.Version, k.Index);
            // Ein neuer Index kann Werkstoff und Oberfläche ändern: Die Angaben gelten nur für ihre Zeichnung.
            if (indexwechsel && p.Art == Angebotspositionsart.Kalkulation && mappe?.Positionen.FirstOrDefault(m => m.Position == p.Anfrageposition && string.Equals(m.Index, k.Index, StringComparison.OrdinalIgnoreCase)) is { } quelle)
            {
                var neu = Teil(quelle, p.Art);
                (p.Werkstoff, p.Oberflaeche, p.GewichtKg) = (neu.Werkstoff, neu.Oberflaeche, neu.GewichtKg);
            }
            else if (indexwechsel && p is { Art: Angebotspositionsart.Kalkulation, Anfrageposition: null })
            {
                // Ohne Anfrage, etwa in einer Kopie, kennt nur der Artikel die neue Zeichnung.
                (p.Werkstoff, p.Oberflaeche, p.GewichtKg) = (null, null, null);
            }
        }
        return true;
    }

    /// <summary>
    /// Hat der Kunde andere Mengen angefragt und sind sie jetzt kalkuliert, treten sie an die Stelle der bisherigen; gleiche Mengen behalten ihre Zeile. Sonst bleiben die Mengen, wie sie der Vertrieb
    /// gewählt hat. Neue Zeilen erben den Nachlass, wenn er in allen bisherigen gleich war.
    /// </summary>
    private static void NeueMengen(AngebotEintrag a, PositionEintrag p, IReadOnlyList<int> gefragt, KalkulationInfo? bisher, KalkulationInfo neu)
    {
        var zeilen = a.Zeilen(p);
        if (zeilen.Count == 0 || !gefragt.Any(m => JeEinheit(neu, m) is not null && (bisher is null || JeEinheit(bisher, m) is null) && zeilen.All(z => z.Menge != m)))
        {
            return;
        }
        var nachlass = zeilen.Select(z => z.Nachlass).Distinct().ToList() is [var einer] && zeilen.All(z => z.Nachlass is not null || z.Preis == z.Ausgangspreis) ? einer : null;
        var mengen = gefragt.Take(Angebotsregeln.MengenzeilenMax).Select(m => (decimal)m).ToList();
        foreach (var weg in zeilen.Where(z => !mengen.Contains(z.Menge)))
        {
            a.Mengenzeilen.Remove(weg);
        }
        foreach (var menge in mengen.Where(m => zeilen.All(z => z.Menge != m)))
        {
            a.Mengenzeilen.Add(new() { Id = Guid.CreateVersion7(), AngebotId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Menge = menge, Einheit = "STK", Preiseinheit = zeilen[0].Preiseinheit, Nachlass = nachlass });
        }
    }

    private static decimal? Neupreis(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag z, KalkulationInfo k) => !InEuro(a) ? null : p.Art == Angebotspositionsart.Einmalkosten
        ? k.Einmalkosten.FirstOrDefault(e => e.Bezeichnung == p.Bezeichnung)?.Angebotswert
        : JeEinheit(k, z.Menge);

    // ---- Preise und Summe ----

    /// <summary>Zuschläge neu bestimmen und summieren. Der einzige Weg zur Summe eines Entwurfs: Bildschirm, Sichern und PDF zeigen dieselbe.</summary>
    public async Task RechnenAsync(AngebotEintrag a, CancellationToken ct)
    {
        var stand = await preise.BelegstandAsync(a, mitVorteilen: false, ct);
        a.Zuschlaege = stand.Zuschlaege.Count == 0 ? null : Angebotsjson.Schreibe(stand.Zuschlaege);
        a.Summieren();
    }

    /// <summary>Der Kunde rechnet in einer anderen Währung als bisher: Kein Betrag gilt mehr. Kalkulierte und Listenpreise entstehen neu, soweit es sie in ihr gibt; Preise von Hand sind neu anzugeben.</summary>
    public async Task WaehrungGewechseltAsync(AngebotEintrag a, CancellationToken ct)
    {
        foreach (var p in a.Positionen)
        {
            var k = p.Kalkulation is { } nummer && InEuro(a) ? await KalkulationAsync(nummer, p.Kalkulationsversion, ct) : null;
            foreach (var z in a.Zeilen(p))
            {
                (z.Grundpreis, z.Nachlass) = (k is null ? null : Neupreis(a, p, z, k), null);
                z.Rechnen(null);
            }
        }
        await PreiseNeuAsync(a, ct);
    }

    /// <summary>Listenpreise zum Angebotsdatum neu holen, Zuschläge dazu.</summary>
    public async Task PreiseNeuAsync(AngebotEintrag a, CancellationToken ct)
    {
        foreach (var (p, index) in await NeuFreigegebenAsync(a, ct))
        {
            p.ArtikelIndex = index;
        }
        foreach (var p in a.Positionen.Where(p => !InEuro(a) && p.Kalkulation is not null))
        {
            foreach (var z in a.Zeilen(p).Where(z => z.Grundpreis is not null))
            {
                var vonHand = EuroUngerechnet(a, p, z) ? null : z.Preis;
                (z.Grundpreis, z.Nachlass) = (null, null);
                z.Rechnen(vonHand);
            }
        }
        await preise.AlleHolenAsync(a, ct);
        await RechnenAsync(a, ct);
    }

    /// <summary>Lagerartikel, die ohne Index ins Angebot kamen, weil noch keiner freigegeben war, und jetzt einen haben.</summary>
    private async Task<List<(PositionEintrag Position, string Index)>> NeuFreigegebenAsync(AngebotEintrag a, CancellationToken ct)
    {
        var ohne = a.Geordnet.Where(p => p is { Art: Angebotspositionsart.Artikel, Artikel: not null, ArtikelIndex: null }).ToList();
        if (ohne.Count == 0 || dienste.GetService<IArtikelAuskunft>() is not { } stamm)
        {
            return [];
        }
        var jetzt = (await stamm.LesenAsync([.. ohne.Select(p => p.Artikel!).Distinct()], ct)).ToDictionary(x => x.Nummer, x => x.AktuellerIndex, StringComparer.Ordinal);
        return [.. ohne.Select(p => (p, jetzt.GetValueOrDefault(p.Artikel!))).Where(x => x.Item2 is not null).Select(x => (x.p, x.Item2!))];
    }

    // ---- Texte ----

    /// <summary>Kopf- und Fußtext aus den Textbausteinen, solange sie niemand von Hand geändert hat: Ein geändertes „gültig bis“ steht dann auch im Text.</summary>
    public async Task TexteAsync(AngebotEintrag a, CancellationToken ct)
    {
        if (a is { KopftextEigen: true, FusstextEigen: true })
        {
            return;
        }
        var texte = dienste.GetService<IBelegtexte>();
        var werte = new Belegtextwerte(a.Betreuer, a.Kundenreferenz, a.GueltigBis);
        async Task<string?> Vorgabe(Textplatz platz) => texte is null ? null
            : (await texte.PassendeAsync(Belegart.Angebot, platz, a.Englisch ? Belegsprache.En : Belegsprache.De, a.Partner, werte, ct)).FirstOrDefault(t => t.Vorgabe)?.Text;
        if (!a.KopftextEigen)
        {
            a.Kopftext = await Vorgabe(Textplatz.Kopf);
        }
        if (!a.FusstextEigen)
        {
            a.Fusstext = await Vorgabe(Textplatz.Fuss);
        }
    }

    /// <summary>Steuersatz für den Endbetrag: nur mit dem Schalter und nur im Steuerfall „Inland“; sonst bleibt es bei Nettopreisen.</summary>
    public static decimal? Steuersatz(EinstellungEintrag e, string? steuerfall) => e.EndbetragAusweisen && steuerfall == "Inland" ? e.Steuersatz : null;

    // ---- Eingaben ----

    /// <summary>Übernimmt die Eingabe in den Entwurf und rechnet. Bei Fehlern bleibt der Eintrag unbrauchbar und darf nicht gesichert werden.</summary>
    /// <returns>Feldfehler und ob jemand ohne Preisrecht einen Preis geändert hat.</returns>
    public async Task<(Dictionary<string, string> Fehler, bool PreisOhneRecht)> UebernehmenAsync(AngebotEintrag a, AngebotEingabe e, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        await KopfAsync(a, e, fehler, ct);
        var preisgeaendert = await PositionenAsync(a, e.Positionen ?? [], fehler, ct);
        if (e.Sprache is { } sprache)
        {
            if (Angebotsregeln.Sprachen.Contains(sprache))
            {
                await SpracheAsync(a, sprache, ct);
            }
            else
            {
                fehler["sprache"] = "Belege gibt es auf Deutsch und Englisch.";
            }
        }
        await KontaktAsync(a, ct);
        await TexteAsync(a, ct);
        a.Steuersatz = Steuersatz(await EinstellungAsync(ct), a.Steuerfall);
        if (fehler.Count == 0)
        {
            await RechnenAsync(a, ct);
        }
        return (fehler, preisgeaendert && !await rechte.HatAsync(AngebotBerechtigungen.PreisAendern, ct));
    }

    /// <summary>Positionen eines Angebots ohne Anfrage; Kunde und Datum stehen schon fest. Rückgabe wie bei <see cref="UebernehmenAsync"/>.</summary>
    public async Task<(Dictionary<string, string> Fehler, bool PreisOhneRecht)> ErstePositionenAsync(AngebotEintrag a, IReadOnlyList<PositionEingabe> positionen, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        var preisgeaendert = await PositionenAsync(a, positionen, fehler, ct);
        await KontaktAsync(a, ct);
        await TexteAsync(a, ct);
        a.Steuersatz = Steuersatz(await EinstellungAsync(ct), a.Steuerfall);
        if (fehler.Count == 0)
        {
            await RechnenAsync(a, ct);
        }
        return (fehler, preisgeaendert && !await rechte.HatAsync(AngebotBerechtigungen.PreisAendern, ct));
    }

    private async Task KopfAsync(AngebotEintrag a, AngebotEingabe e, Dictionary<string, string> fehler, CancellationToken ct)
    {
        string? Text(string feld, string? wert, int max)
        {
            var t = Angebotsregeln.Leer(wert?.ReplaceLineEndings("\n"));
            if (t?.Length > max)
            {
                fehler[feld] = $"Höchstens {max} Zeichen.";
            }
            return t;
        }
        a.Kundenreferenz = Text("kundenreferenz", e.Kundenreferenz, Angebotsregeln.ReferenzMaxLaenge);
        if (e.Anfragedatum > e.Angebotsdatum)
        {
            fehler["anfragedatum"] = "Die Anfrage liegt nach dem Angebotsdatum.";
        }
        a.Anfragedatum = e.Anfragedatum;
        if (e.Angebotsdatum is not { } datum)
        {
            fehler["angebotsdatum"] = "Das Angebotsdatum fehlt.";
        }
        else if (e.GueltigBis is not { } bis || bis < datum)
        {
            fehler["gueltigBis"] = e.GueltigBis is null ? "„Gültig bis“ fehlt." : "„Gültig bis“ liegt vor dem Angebotsdatum.";
        }
        else if (bis.DayNumber - datum.DayNumber > Angebotsregeln.GueltigkeitMaxTage)
        {
            fehler["gueltigBis"] = $"Höchstens {Angebotsregeln.GueltigkeitMaxTage} Tage nach dem Angebotsdatum.";
        }
        else
        {
            (a.Angebotsdatum, a.GueltigBis) = (datum, bis);
        }
        var anschrift = (e.Anschrift ?? "").ReplaceLineEndings("\n").Split('\n').Select(z => z.Trim()).Where(z => z.Length > 0).ToList();
        if (anschrift.Count > Angebotsregeln.AnschriftZeilenMax || anschrift.Exists(z => z.Length > Angebotsregeln.AnschriftZeileMaxLaenge))
        {
            fehler["anschrift"] = $"Höchstens {Angebotsregeln.AnschriftZeilenMax} Zeilen mit je {Angebotsregeln.AnschriftZeileMaxLaenge} Zeichen.";
        }
        a.Anschrift = string.Join('\n', anschrift);
        // Wer ein Feld nicht sieht, schickt es leer zurück; das ist keine Änderung.
        if (await rechte.HatAsync(PartnerFeldrechte.AnsprechpartnerSehen, ct))
        {
            a.Ansprechpartner = Text("ansprechpartner", e.Ansprechpartner, Angebotsregeln.NameMaxLaenge);
            a.AnsprechpartnerEMail = Text("ansprechpartnerEMail", e.AnsprechpartnerEMail, Angebotsregeln.EmpfaengerMaxLaenge);
        }
        if (await rechte.HatAsync(PartnerFeldrechte.KonditionenSehen, ct))
        {
            a.Zahlungsbedingung = Text("zahlungsbedingung", e.Zahlungsbedingung, Angebotsregeln.BedingungMaxLaenge);
            a.Lieferbedingung = Text("lieferbedingung", e.Lieferbedingung, Angebotsregeln.BedingungMaxLaenge);
        }
        (a.KopftextEigen, a.FusstextEigen) = (e.Kopftext is not null, e.Fusstext is not null);
        if (a.KopftextEigen)
        {
            a.Kopftext = Text("kopftext", e.Kopftext, Angebotsregeln.BelegtextMaxLaenge);
        }
        if (a.FusstextEigen)
        {
            a.Fusstext = Text("fusstext", e.Fusstext, Angebotsregeln.BelegtextMaxLaenge);
        }
    }

    private async Task<bool> PositionenAsync(AngebotEintrag a, IReadOnlyList<PositionEingabe> eingaben, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (eingaben.Count > Angebotsregeln.PositionenMax)
        {
            fehler["positionen"] = $"Höchstens {Angebotsregeln.PositionenMax} Positionen.";
            return false;
        }
        var alt = a.Positionen.ToDictionary(p => p.Id);
        var altezeilen = a.Mengenzeilen.ToDictionary(z => z.Id);
        var vorher = altezeilen.Values.ToDictionary(z => z.Id, z => (z.Preis, z.Ausgangspreis, z.Preiseinheit));
        var einheiten = eingaben.Any(p => p.Mengen is { Count: > 0 }) ? await EinheitenAsync(ct) : [];
        var stellen = new PositionEintrag?[eingaben.Count];
        var geaendert = false;
        var letzte = 0;
        for (var i = 0; i < eingaben.Count; i++)
        {
            var (e, feld) = (eingaben[i], $"positionen[{i}]");
            var p = e.Id is { } id && alt.Remove(id, out var satz) ? satz : null;
            if (p is null)
            {
                if (e.Art is not (Angebotspositionsart.Frei or Angebotspositionsart.Text or Angebotspositionsart.Zuschnitt or Angebotspositionsart.Artikel))
                {
                    fehler[$"{feld}.art"] = "Neue Positionen sind Zuschnitt, Artikel, frei oder Text; kalkulierte kommen aus der Anfrage oder über „Aus Kalkulation“.";
                    continue;
                }
                p = new PositionEintrag { Id = Guid.CreateVersion7(), AngebotId = a.Id, Art = e.Art.Value };
                if (Angebotspreise.HatListenpreis(p) && !await ArtikelAsync(p, e, feld, fehler, ct))
                {
                    continue;
                }
                a.Positionen.Add(p);
                geaendert |= p.Art == Angebotspositionsart.Frei;
            }
            // Vorhandene Nummern bleiben, solange sie zur Reihenfolge passen: Der Kunde spricht von „Position 30“.
            var nummer = e.Nummer is { } n && n > letzte && n <= 99_990 ? n : Angebotsregeln.NaechsteNummer([letzte]);
            letzte = p.Nummer = nummer;
            var frage = Angebotspreise.Frage(p);
            Angaben(p, e, feld, fehler);
            await PlattentoleranzAsync(p, e, feld, fehler, ct);
            geaendert |= await MengenAsync(a, p, e.Mengen ?? [], feld, einheiten, altezeilen, vorher, frage != Angebotspreise.Frage(p), fehler, ct);
            stellen[i] = p;
        }
        Bezuege(eingaben, stellen, fehler);
        foreach (var weg in altezeilen.Values)
        {
            a.Mengenzeilen.Remove(weg);
        }
        foreach (var weg in alt.Values)
        {
            a.Positionen.Remove(weg);
        }
        foreach (var p in a.Positionen.Where(p => p.BezugId is { } bezug && alt.ContainsKey(bezug)))
        {
            p.BezugId = null;
        }
        return geaendert;
    }

    /// <summary>Artikel einer neuen Position: Lagerartikel (Pflicht) oder vorgegebene Platte eines Zuschnitts. Bezeichnung, Zeichnung und Index kommen aus dem Stamm.</summary>
    private async Task<bool> ArtikelAsync(PositionEintrag p, PositionEingabe e, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (Angebotsregeln.Leer(e.Artikel) is not { } nummer)
        {
            if (p.Art == Angebotspositionsart.Artikel)
            {
                fehler[$"{feld}.artikel"] = "Bitte den Artikel wählen.";
            }
            return p.Art == Angebotspositionsart.Zuschnitt;
        }
        if (dienste.GetService<IArtikelAuskunft>() is not { } stamm || await stamm.LesenAsync([nummer], ct) is not [var artikel, ..])
        {
            fehler[$"{feld}.artikel"] = $"Den Artikel {nummer} gibt es nicht.";
            return false;
        }
        p.Artikel = artikel.Nummer;
        if (p.Art == Angebotspositionsart.Artikel)
        {
            (p.Bezeichnung, p.ArtikelIndex, p.Zeichnungsnummer) = (Kurz(artikel.Bezeichnung, Angebotsregeln.BezeichnungMaxLaenge)!, artikel.AktuellerIndex, artikel.Zeichnungsnummer);
        }
        return true;
    }

    /// <summary>Alternative und optionale Positionen an ihre Hauptposition binden; erst danach stehen alle Positionen fest.</summary>
    private static void Bezuege(IReadOnlyList<PositionEingabe> eingaben, PositionEintrag?[] stellen, Dictionary<string, string> fehler)
    {
        for (var i = 0; i < stellen.Length; i++)
        {
            if (stellen[i] is not { Art: not Angebotspositionsart.Einmalkosten } p)
            {
                continue;
            }
            p.Zaehlweise = p.Art == Angebotspositionsart.Text ? Zaehlweise.Normal : eingaben[i].Zaehlweise;
            p.BezugId = null;
            if (p.Zaehlweise == Zaehlweise.Normal || (p.Zaehlweise == Zaehlweise.Optional && eingaben[i].Zu is null))
            {
                continue;
            }
            var zu = eingaben[i].Zu is { } stelle and >= 0 && stelle < stellen.Length && stelle != i ? stellen[stelle] : null;
            if (zu is null or { Art: Angebotspositionsart.Text or Angebotspositionsart.Einmalkosten } || eingaben[eingaben[i].Zu!.Value].Zaehlweise != Zaehlweise.Normal)
            {
                fehler[$"positionen[{i}].zaehlweise"] = "Bitte die Hauptposition wählen: eine Position mit Preis, die selbst in die Summe zählt.";
                continue;
            }
            p.BezugId = zu.Id;
        }
    }

    private static void Angaben(PositionEintrag p, PositionEingabe e, string feld, Dictionary<string, string> fehler)
    {
        string? Text(string name, string? wert, int max)
        {
            var t = Angebotsregeln.Leer(wert?.ReplaceLineEndings("\n"));
            if (t?.Length > max)
            {
                fehler[$"{feld}.{name}"] = $"Höchstens {max} Zeichen.";
            }
            return t;
        }
        // Ein Zuschnitt heißt, was er ist; Material und Maße stehen darunter. Ein neuer Artikel bringt seinen Namen mit.
        p.Bezeichnung = Text("bezeichnung", e.Bezeichnung, Angebotsregeln.BezeichnungMaxLaenge) ?? (p.Art == Angebotspositionsart.Zuschnitt ? ZuschnittDe : e.Id is null ? p.Bezeichnung : "");
        if (p.Bezeichnung.Length == 0)
        {
            fehler[$"{feld}.bezeichnung"] = "Die Bezeichnung fehlt.";
        }
        p.BezeichnungEn = Text("bezeichnungEn", e.BezeichnungEn, Angebotsregeln.BezeichnungMaxLaenge) ?? (p is { Art: Angebotspositionsart.Zuschnitt, Bezeichnung: ZuschnittDe } ? ZuschnittEn : null);
        p.Beistellung = e.Beistellung && p.Art is Angebotspositionsart.Kalkulation or Angebotspositionsart.Frei;
        if (p.Art == Angebotspositionsart.Zuschnitt)
        {
            Zuschnitt(p, e, feld, fehler);
        }
        p.Eigentum = p.Art == Angebotspositionsart.Einmalkosten ? e.Eigentum : null;
        p.Text = Text("text", e.Text, Angebotsregeln.PositionstextMaxLaenge);
        if (p.Text?.Split('\n').Length > Angebotsregeln.PositionstextMaxZeilen)
        {
            fehler[$"{feld}.text"] = $"Höchstens {Angebotsregeln.PositionstextMaxZeilen} Zeilen.";
        }
        p.KundenSachnummer = Text("kundenSachnummer", e.KundenSachnummer, Angebotsregeln.SchluesselMaxLaenge);
        if (p.Art != Angebotspositionsart.Zuschnitt)
        {
            p.Werkstoff = Text("werkstoff", e.Werkstoff, Angebotsregeln.AngabeMaxLaenge);
            p.Oberflaeche = Text("oberflaeche", e.Oberflaeche, Angebotsregeln.AngabeMaxLaenge);
        }
        if (e.GewichtKg is { } kg && (kg is <= 0 or > Angebotsregeln.GewichtMax || decimal.Round(kg, 6) != kg))
        {
            fehler[$"{feld}.gewichtKg"] = kg <= 0 ? "Größer als 0 oder leer lassen." : kg > Angebotsregeln.GewichtMax ? "Das Gewicht ist zu groß." : "Höchstens sechs Nachkommastellen.";
        }
        p.GewichtKg = e.GewichtKg;
        p.Preisgrund = Text("preisgrund", e.Preisgrund, Angebotsregeln.GrundMaxLaenge);
        if (p.Artikel is null && p.Art != Angebotspositionsart.Zuschnitt)
        {
            // Zeichnung und Index eines kalkulierten Teils stehen fest: Der Preis gilt nur für sie.
            p.Zeichnungsnummer = Text("zeichnungsnummer", e.Zeichnungsnummer, Angebotsregeln.SchluesselMaxLaenge);
            p.ArtikelIndex = Text("index", e.Index, Angebotsregeln.SchluesselMaxLaenge);
        }
        if (e.LieferzeitAt is < 0 or > Angebotsregeln.LieferzeitMaxAt)
        {
            fehler[$"{feld}.lieferzeitAt"] = $"Zwischen 0 und {Angebotsregeln.LieferzeitMaxAt} Arbeitstagen.";
        }
        p.LieferzeitAt = e.LieferzeitAt;
    }

    private const string ZuschnittDe = "Zuschnitt aus Platte";
    private const string ZuschnittEn = "Cut-to-size sheet";

    private static void Toleranz(PositionEintrag p, PositionEingabe e, decimal? dicke, string feld, Dictionary<string, string> fehler)
    {
        (p.DickentoleranzMm, p.DickentoleranzMinusMm) = (e.DickentoleranzMm, e.DickentoleranzMinusMm);
        if (Dickentoleranz.Aus(e.DickentoleranzMm, e.DickentoleranzMinusMm) is { } toleranz
            && (new[] { toleranz.PlusMm, toleranz.MinusMm }.Any(t => t < 0 || t >= (dicke ?? Angebotsregeln.MassMax) || decimal.Round(t, 3) != t) || toleranz.PlusMm + toleranz.MinusMm == 0))
        {
            fehler[$"{feld}.dickentoleranzMm"] = "Die Dickentoleranz muss größer als 0 mm und kleiner als die Dicke sein.";
        }
    }

    /// <summary>Eine ganze Platte trägt eine vereinbarte Dickentoleranz wie ein Zuschnitt; andere Ware hat keine.</summary>
    private async Task PlattentoleranzAsync(PositionEintrag p, PositionEingabe e, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        var toleranzen = dienste.GetService<IToleranzvorgaben>();
        async Task LieferbarAsync(string? oberflaeche)
        {
            if (toleranzen is not null && await toleranzen.NichtLieferbarAsync(Dickentoleranz.Aus(p.DickentoleranzMm, p.DickentoleranzMinusMm), oberflaeche, ct) is { } meldung)
            {
                fehler.TryAdd($"{feld}.dickentoleranzMm", meldung);
            }
        }
        if (p.Art == Angebotspositionsart.Zuschnitt)
        {
            await LieferbarAsync(p.Oberflaeche);
            return;
        }
        if (p.Art != Angebotspositionsart.Artikel || Dickentoleranz.Aus(e.DickentoleranzMm, e.DickentoleranzMinusMm) is null)
        {
            (p.DickentoleranzMm, p.DickentoleranzMinusMm) = (null, null);
            return;
        }
        var artikel = p.Artikel is { } nummer && dienste.GetService<IArtikelAuskunft>() is { } stamm ? await stamm.LesenAsync([nummer], ct) is [var gefunden, ..] ? gefunden : null : null;
        if (artikel?.Form != "Platte")
        {
            fehler[$"{feld}.dickentoleranzMm"] = "Eine Dickentoleranz gibt es nur bei Platten.";
            return;
        }
        Toleranz(p, e, artikel.EndstaerkeMm ?? artikel.NenndickeMm, feld, fehler);
        await LieferbarAsync(artikel.Oberflaeche);
    }

    private static void Zuschnitt(PositionEintrag p, PositionEingabe e, string feld, Dictionary<string, string> fehler)
    {
        decimal? Mass(string name, decimal? wert, string? fehlt = null, bool nullErlaubt = false)
        {
            if (wert is null && fehlt is not null)
            {
                fehler[$"{feld}.{name}"] = fehlt;
            }
            else if (wert is < 0 or > Angebotsregeln.MassMax || (wert == 0 && !nullErlaubt) || (wert is { } w && decimal.Round(w, 3) != w))
            {
                fehler[$"{feld}.{name}"] = "Millimeter größer als 0, höchstens drei Nachkommastellen.";
            }
            return wert == 0 ? null : wert;
        }
        string? Schluessel(string name, string? wert, params string[] erlaubt)
        {
            var t = Angebotsregeln.Leer(wert);
            if (t is not null && (erlaubt.Length > 0 ? !erlaubt.Contains(t) : t.Length > Angebotsregeln.SchluesselMaxLaenge))
            {
                fehler[$"{feld}.{name}"] = "Bitte aus der Liste wählen.";
            }
            return t;
        }
        (p.LaengeMm, p.BreiteMm) = (Mass("laengeMm", e.LaengeMm, "Die Länge fehlt."), Mass("breiteMm", e.BreiteMm, "Die Breite fehlt."));
        (p.StaerkeMm, p.AusgangsdickeMm) = (Mass("staerkeMm", e.StaerkeMm), Mass("ausgangsdickeMm", e.AusgangsdickeMm));
        p.MasstoleranzMm = Mass("masstoleranzMm", e.MasstoleranzMm, nullErlaubt: true);
        Toleranz(p, e, p.StaerkeMm ?? p.AusgangsdickeMm, feld, fehler);
        p.Kante = Schluessel("kante", e.Kante, "Saegerau", "Gefast", "Gehobelt");
        p.Oberflaeche = Schluessel("oberflaeche", e.Oberflaeche, "Gehobelt", "Pressblank");
        p.Rezyklat = Schluessel("rezyklat", e.Rezyklat, "Neuware", "Rezyklat");
        (p.Werkstoff, p.Sorte, p.Farbe) = (Schluessel("werkstoff", e.Werkstoff), Schluessel("sorte", e.Sorte), Schluessel("farbe", e.Farbe));
        if (p.Werkstoff is null && p.Artikel is null)
        {
            fehler[$"{feld}.werkstoff"] = "Der Werkstoff fehlt.";
        }
        if (p is { Werkstoff: not null, StaerkeMm: null, AusgangsdickeMm: null })
        {
            fehler[$"{feld}.staerkeMm"] = "Die Dicke fehlt.";
        }
    }

    private async Task<bool> MengenAsync(AngebotEintrag a, PositionEintrag p, IReadOnlyList<MengenzeileEingabe> eingaben, string feld, Dictionary<string, int> einheiten,
        Dictionary<Guid, MengenzeileEintrag> altezeilen, Dictionary<Guid, (decimal? Preis, decimal? Ausgang, int Preiseinheit)> vorher, bool andereWare,
        Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (p.Art == Angebotspositionsart.Text)
        {
            return false;
        }
        var max = p.Art == Angebotspositionsart.Einmalkosten ? 1 : Angebotsregeln.MengenzeilenMax;
        if (eingaben.Count == 0 || eingaben.Count > max)
        {
            fehler[$"{feld}.mengen"] = eingaben.Count == 0 ? "Mindestens eine Menge angeben oder die Position löschen." : $"Höchstens {max} Mengenzeilen.";
            return false;
        }
        var kalkulation = p.Art == Angebotspositionsart.Kalkulation && p.Kalkulation is { } k ? await KalkulationAsync(k, p.Kalkulationsversion, ct) : null;
        // Eine Preiseinheit je Position: Preise je 1 und je 10 nebeneinander liest jeder falsch. Eine neue Menge übernimmt die vorhandene.
        var genannt = eingaben.Select(e => e.Preiseinheit).OfType<int>().Distinct().ToList();
        if (genannt.Count > 1)
        {
            fehler[$"{feld}.mengen"] = "Alle Mengen einer Position haben dieselbe Preiseinheit.";
            return false;
        }
        if (Angebotspreise.HatListenpreis(p))
        {
            return await ListenmengenAsync(a, p, eingaben, genannt is [var je] ? je : null, feld, einheiten, altezeilen, vorher, andereWare, fehler, ct);
        }
        var preiseinheit = genannt is [var gewaehlt] ? gewaehlt
            : Preisrechnung.Preiseinheit(eingaben.Select(e => (kalkulation is null ? null : JeEinheit(kalkulation, e.Menge ?? 0m), e.Menge ?? 0m)));
        var geaendert = false;
        var gesehen = new HashSet<decimal>();
        for (var j = 0; j < eingaben.Count; j++)
        {
            var (e, zf) = (eingaben[j], $"{feld}.mengen[{j}]");
            var z = e.Id is { } id && altezeilen.TryGetValue(id, out var satz) && satz.PositionId == p.Id && altezeilen.Remove(id) ? satz : null;
            var neu = z is null;
            if (z is null)
            {
                z = new MengenzeileEintrag { Id = Guid.CreateVersion7(), AngebotId = a.Id, PositionId = p.Id };
                a.Mengenzeilen.Add(z);
            }
            // Einheit und Menge gehören bei kalkulierten Teilen zur Kalkulation (Stück), bei Einmalkosten ist beides fest.
            var einheit = p.Art == Angebotspositionsart.Frei ? Angebotsregeln.Leer(e.Einheit)?.ToUpperInvariant() ?? "STK" : "STK";
            var menge = p.Art == Angebotspositionsart.Einmalkosten ? 1m : e.Menge ?? 0m;
            if (!MengePasst(menge, einheit, einheiten, gesehen, zf, fehler))
            {
                continue;
            }
            if (neu || z.Menge != menge)
            {
                (z.Altpreis, z.Altpreiseinheit) = (null, null);
                z.Grundpreis = kalkulation is null ? null : JeEinheit(a, kalkulation, menge);
            }
            (z.Positionsnummer, z.Menge, z.Einheit) = (p.Nummer, menge, einheit);
            z.Preiseinheit = preiseinheit;
            // Die alte Euro-Zahl weicht erst einem eigenen Preis; unverändert gesichert bleibt sie beanstandet, statt als Preis von Hand zu gelten.
            if (!InEuro(a) && p.Kalkulation is not null && z.Grundpreis is { } euro && e is { Preis: { } eigen, Nachlass: null or 0m } && Preisrechnung.Preiseinheiten.Contains(preiseinheit) && eigen != Preisrechnung.Ausgang(euro, preiseinheit))
            {
                z.Grundpreis = null;
            }
            geaendert |= PreisUebernehmen(p, z, e, feld, zf, vorher, fehler);
        }
        return geaendert;
    }

    /// <summary>Zuschnitt und Lagerartikel: Der Preis kommt aus der Preisauskunft, aber nur neu, wenn sich Menge oder Ware geändert hat. Sonst bliebe ein Entwurf nicht bei dem Preis, den der Kunde gehört hat.</summary>
    private async Task<bool> ListenmengenAsync(AngebotEintrag a, PositionEintrag p, IReadOnlyList<MengenzeileEingabe> eingaben, int? preiseinheit, string feld, Dictionary<string, int> einheiten,
        Dictionary<Guid, MengenzeileEintrag> altezeilen, Dictionary<Guid, (decimal? Preis, decimal? Ausgang, int Preiseinheit)> vorher, bool andereWare, Dictionary<string, string> fehler, CancellationToken ct)
    {
        List<(MengenzeileEintrag Zeile, MengenzeileEingabe Eingabe, string Feld)> gueltig = [];
        List<MengenzeileEintrag> fragen = [];
        var gesehen = new HashSet<decimal>();
        for (var j = 0; j < eingaben.Count; j++)
        {
            var (e, zf) = (eingaben[j], $"{feld}.mengen[{j}]");
            var z = e.Id is { } id && altezeilen.TryGetValue(id, out var satz) && satz.PositionId == p.Id && altezeilen.Remove(id) ? satz : null;
            var neu = z is null;
            if (z is null)
            {
                z = new MengenzeileEintrag { Id = Guid.CreateVersion7(), AngebotId = a.Id, PositionId = p.Id };
                a.Mengenzeilen.Add(z);
            }
            var einheit = p.Art == Angebotspositionsart.Artikel ? Angebotsregeln.Leer(e.Einheit)?.ToUpperInvariant() ?? "STK" : "STK";
            if (!MengePasst(e.Menge ?? 0m, einheit, einheiten, gesehen, zf, fehler))
            {
                continue;
            }
            if (neu || andereWare || z.Grundpreis is null || z.Menge != e.Menge || z.Einheit != einheit || (preiseinheit is { } je && je != z.Preiseinheit))
            {
                fragen.Add(z);
            }
            if (andereWare || z.Menge != e.Menge || z.Einheit != einheit)
            {
                (z.Altpreis, z.Altpreiseinheit) = (null, null);
            }
            (z.Positionsnummer, z.Menge, z.Einheit) = (p.Nummer, e.Menge!.Value, einheit);
            gueltig.Add((z, e, zf));
        }
        if (fehler.Keys.Any(k => k.StartsWith(feld + ".", StringComparison.Ordinal)))
        {
            return false;
        }
        if (preiseinheit is { } gewaehlt && !Preisrechnung.Preiseinheiten.Contains(gewaehlt))
        {
            fehler[$"{feld}.mengen"] = "Die Preiseinheit ist 1, 10, 100 oder 1.000.";
            return false;
        }
        if (fragen.Count > 0)
        {
            await preise.HolenAsync(a, p, fragen, preiseinheit ?? gueltig.Where(g => !fragen.Contains(g.Zeile)).Select(g => (int?)g.Zeile.Preiseinheit).FirstOrDefault(), ct);
        }
        var geaendert = false;
        foreach (var (z, e, zf) in gueltig)
        {
            geaendert |= PreisUebernehmen(p, z, e, feld, zf, vorher, fehler);
        }
        return geaendert;
    }

    private static bool MengePasst(decimal menge, string einheit, Dictionary<string, int> einheiten, HashSet<decimal> gesehen, string zf, Dictionary<string, string> fehler)
    {
        if (!einheiten.ContainsKey(einheit))
        {
            fehler[$"{zf}.einheit"] = "Bitte aus der Liste wählen.";
        }
        else if (Angebotsregeln.Mengenfehler(menge, einheit) is { } meldung)
        {
            fehler[$"{zf}.menge"] = meldung;
        }
        else if (!gesehen.Add(menge))
        {
            fehler[$"{zf}.menge"] = "Diese Menge steht schon da.";
        }
        else
        {
            return true;
        }
        return false;
    }

    /// <summary>Nachlass oder Preis von Hand auf die Zeile; true, wenn das eine Preisänderung ist.</summary>
    private static bool PreisUebernehmen(PositionEintrag p, MengenzeileEintrag z, MengenzeileEingabe e, string feld, string zf, Dictionary<Guid, (decimal? Preis, decimal? Ausgang, int Preiseinheit)> vorher,
        Dictionary<string, string> fehler)
    {
        if (!Preisrechnung.Preiseinheiten.Contains(z.Preiseinheit))
        {
            fehler[$"{zf}.preiseinheit"] = "1, 10, 100 oder 1.000.";
            return false;
        }
        if (e.Nachlass is { } nachlass && (nachlass is <= -1000m or > 100m || decimal.Round(nachlass, 4) != nachlass || z.Grundpreis is null))
        {
            fehler[$"{zf}.nachlass"] = z.Grundpreis is null ? "Ohne kalkulierten Preis oder Listenpreis gibt es keinen Nachlass; bitte den Preis eingeben." : "Höchstens 100 % mit vier Nachkommastellen.";
            return false;
        }
        if (e.Preis is { } preis && (preis is < 0 or > Angebotsregeln.PreisMax || decimal.Round(preis, 2) != preis))
        {
            fehler[$"{zf}.preis"] = preis < 0 ? "Der Preis ist kleiner als 0." : preis > Angebotsregeln.PreisMax ? "Der Preis ist zu groß." : "Der Preis hat höchstens zwei Nachkommastellen; für kleinere Preise die Preiseinheit wechseln.";
            return false;
        }
        z.Nachlass = e.Nachlass is 0m ? null : e.Nachlass;
        z.Rechnen(e.Preis);
        if (z is { Ausgangspreis: null, Preis: not null } && p.Preisgrund is null)
        {
            fehler[$"{feld}.preisgrund"] = "Woher kommt der Preis? Bitte kurz angeben.";
        }
        // Ein kalkulierter Preis in anderer Preiseinheit oder Menge ist keine Preisänderung; ein Preis von Hand oder ein Nachlass schon.
        var unveraendert = vorher.TryGetValue(z.Id, out var war) && war.Preis == z.Preis && war.Ausgang == z.Ausgangspreis && war.Preiseinheit == z.Preiseinheit;
        return !unveraendert && z.Preis != z.Ausgangspreis;
    }

    /// <summary>Kennung → Nachkommastellen: feste Einheiten und die Zähleinheiten des Mandanten.</summary>
    private async Task<Dictionary<string, int>> EinheitenAsync(CancellationToken ct) => (await AuswahlAsync(ct)).ToDictionary(e => e.Wert, e => e.Nachkommastellen, StringComparer.Ordinal);

    public async Task<IReadOnlyList<Einheitwahl>> AuswahlAsync(CancellationToken ct)
    {
        string[] fest = ["STK", "KG", "T", "M", "M2", "M3", "L", "H", "MIN"];
        var zaehl = dienste.GetService<IZaehleinheiten>() is { } z ? await z.AlleAsync(ct) : [];
        return [.. fest.Select(k => Einheiten.Finde(k)!).Select(e => new Einheitwahl(e.Kennung, e.Anzeige, e.Nachkommastellen)), .. zaehl.Where(e => !fest.Contains(e.Kennung)).Select(e => new Einheitwahl(e.Kennung, e.Bezeichnung, 0))];
    }

    // ---- Ausgabe ----

    /// <param name="vorschau">Gerechnet, nicht gesichert.</param>
    public async Task<AngebotAusgabe> AusgabeAsync(AngebotEintrag a, CancellationToken ct, bool vorschau = false)
    {
        var einstellung = await EinstellungAsync(ct);
        var entwurf = a.Status == Angebotsstatus.Entwurf;
        var einheiten = (await AuswahlAsync(ct)).ToDictionary(e => e.Wert, e => e.Text, StringComparer.Ordinal);
        var artikel = entwurf && dienste.GetService<IArtikelAuskunft>() is { } stamm
            ? (await stamm.LesenAsync([.. a.Positionen.Select(p => p.Artikel).OfType<string>().Distinct()], ct)).ToDictionary(x => x.Nummer) : [];
        var (beleg, stand) = await BelegAsync(a, entwurf ? Belegzustand.Entwurf : Belegzustand.Endgueltig, ct);
        // Auch beim ausgegebenen Angebot: Eine neue Fassung ist der Anlass für die nächste Version.
        var laufend = Angebotsregeln.Laufend(a.Status);
        var mappe = laufend && a.Anfrage is { } anfrage ? await MappeAsync(anfrage, ct) : null;
        var darfPreise = await rechte.HatAsync(PreiseRechte.ListeSehen, ct);
        var mitVorteilen = entwurf && darfPreise && await rechte.HatAsync(AngebotBerechtigungen.Aendern, ct);
        var regeln = entwurf ? await preise.BelegstandAsync(a, mitVorteilen, ct) : null;
        var gruende = entwurf ? await preise.GruendeAsync(a, ct) : null;
        List<PositionAusgabe> positionen = [];
        foreach (var p in a.Geordnet)
        {
            var zeilen = a.Zeilen(p);
            var neuer = laufend ? await NeuerAsync(a, p, zeilen, ct) : null;
            positionen.Add(new(p.Id, p.Nummer, p.Art, p.Anfrageposition, p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.KundenSachnummer, p.Bezeichnung, p.Text, p.LieferzeitAt, p.Kalkulation, p.Kalkulationsversion, p.Preisgrund,
                [.. zeilen.Select(z => Zeile(a, z, p, einheiten, darfPreise, regeln?.Vorteile.GetValueOrDefault(z.Id), gruende?.GetValueOrDefault(z.Id)))], neuer, entwurf ? await PositionshinweiseAsync(a, p, artikel, ct) : [], p.Werkstoff, p.Oberflaeche, p.GewichtKg,
                p.BezeichnungEn, p.Beistellung, p.Eigentum, p.BezugId, stand[p.Id].Angaben.Zeilen, stand[p.Id].Abweichungen,
                p.Zaehlweise, a.Zaehlt(p).Weise == Zaehlweise.Normal, Nachkalkulation(p, neuer, mappe), p.Sorte, p.Farbe, p.Rezyklat, p.LaengeMm, p.BreiteMm, p.StaerkeMm, p.AusgangsdickeMm, p.DickentoleranzMm, p.MasstoleranzMm, p.Kante,
                p.DickentoleranzMinusMm, entwurf ? await preise.DickenwahlAsync(a, p, stand[p.Id].Fehlend.Any(f => f.Kennung == Angebotsangaben.Ausgangsdicke), darfPreise, ct) : null, Antwort(p, zeilen), stand[p.Id].Dickenvorgabe,
                entwurf ? zeilen.Select(z => Preisstand.Aus(z.Preisstand)?.Vorschlag).FirstOrDefault(v => v is not null) : null));
        }
        // Den Mindestauftragswert schützt das Modul Partner; die Zeile würde ihn verraten.
        var mindestwert = await rechte.HatAsync(PartnerFeldrechte.KonditionenSehen, ct);
        var zuschlaege = a.Zuschlagsliste.Where(z => mindestwert || !z.Mindermenge);
        // Der eingegebene Nachlass, nicht der aus dem gerundeten Preis zurückgerechnete: Neben „6 %“ stünde sonst „größter 5,99 %“.
        var abweichungen = a.Mengenzeilen.Select(z => z.Preis is { } preis ? z.Nachlass ?? Preisrechnung.Abweichung(z.Ausgangspreis, preis) : null).OfType<decimal>().ToList();
        var groesste = abweichungen.Where(x => x > 0).Select(x => (decimal?)x).Max();
        var versionen = await db.Angebote.AsNoTracking().Where(v => v.Nummer == a.Nummer).OrderByDescending(v => v.Versionsnummer)
            .Select(v => new VersionKurz(v.Id, v.Versionsnummer, v.Status, v.Angebotsdatum, v.Netto, v.Angebotswert, v.AusgegebenVon, v.AusgegebenAm, v.VersendetAm, v.Aenderungsgrund)).ToListAsync(ct);
        return new(a.Id, a.Nummer, a.Versionsnummer, a.Status, a.Partner, a.Kunde, a.Anfrage, a.Kundenreferenz, a.Betreuer, a.Angebotsdatum, a.GueltigBis, a.Sprache, a.Waehrung, a.Anschrift, a.Ansprechpartner,
            a.AnsprechpartnerEMail, a.Zahlungsbedingung, a.Lieferbedingung, a.Kopftext, a.KopftextEigen, a.Fusstext, a.FusstextEigen, positionen,
            new(a.Netto, positionen.Exists(p => p is { Zaehlt: true, Mengen.Count: > 1 }), a.Angebotswert, a.Steuer, a.Endbetrag), a.Steuersatz,
            new(abweichungen.Count(x => x > 0), groesste is { } g ? Math.Round(g, 2, MidpointRounding.AwayFromZero) : null, abweichungen.Count(x => x < 0), a.Mengenzeilen.Count(z => z is { Ausgangspreis: null, Preis: not null })),
            await freigabe.StandAsync(a, einstellung, vorschau, ct), entwurf ? await HinweiseAsync(a, beleg, stand, regeln!, gruende!, mappe, ct) : [], a.Dokument is { } d ? new(d, a.Dokumentversion ?? 1, a.Pruefsumme, a.Demobeleg) : null,
            Belegfaehig, a.AusgegebenVon, a.AusgegebenAm, a.Versandweg, a.Versandempfaenger, a.VersendetVon, a.VersendetAm, a.Aenderungsgrund, a.Verwerfungsgrund, versionen, a.ErstelltVon, a.GeaendertAm, a.Version,
            a.Anfragedatum, a.BetreuerTelefon, a.BetreuerEMail, a.Netto - a.Zuschlagsliste.Sum(z => z.Betrag ?? 0m),
            [.. zuschlaege.Select(z => new Zuschlagausgabe(z.Ort, z.Text, z.Betrag, z.Position))], a.Zuschlagsliste.Any(z => z is { Mindermenge: true, Betrag: not null }) && !mindestwert,
            Angebotsregeln.Offen(a.Status) && Angebotsregeln.Abgelaufen(a.GueltigBis, Heute()), a.Status == Angebotsstatus.Versendet || a.RestGilt(Heute()) ? a.NachfassenAm : null,
            [.. await db.Nachfassungen.AsNoTracking().Where(n => n.AngebotId == a.Id).OrderByDescending(n => n.Zeit).Select(n => new NachfassungAusgabe(n.Zeit, n.Von, n.Text)).ToListAsync(ct)], await AbschlussAsync(a, positionen, ct), a.OffenerWert(),
            a.Herkunft is { } herkunft ? new(herkunft, a.Herkunftsversion ?? 1, a.Kopierart ?? Kopierart.Alles, null, null) : null, vorschau ? [] : await KopienAsync(a.Nummer, ct), Kopierregeln.HatOffene(Kopierposten(a)), a.RestGilt(Heute()), a.RestOffen && !a.RestGilt(Heute()), Bestellungen(a));
    }

    private static List<Bestellungsausgabe> Bestellungen(AngebotEintrag a) =>
        [.. a.Bestellungen.Select(b => (B: b, Positionen: Abschlussdienst.Angenommen(a, b.Nummer))).Select(x => new Bestellungsausgabe(x.B.Nummer, x.B.Bestellart, x.B.Bestellnummer, x.B.Bestelldatum, x.B.Besteller,
            x.B.Dokument is { } d ? new(d, x.B.Dokumentversion ?? 1, null, false) : null, [.. x.Positionen.Select(p => p.Position)], x.Positionen.Sum(p => p.Wert), x.B.Entscheidung, x.B.Von, x.B.Am))];

    internal static List<Kopierposten> Kopierposten(AngebotEintrag a) =>
        [.. a.Geordnet.Select(p => new Kopierposten(p.Id, p.Nummer, p.Art == Angebotspositionsart.Einmalkosten, p.Zaehlweise, p.BezugId, p.Antwort, p.BestellteMenge, [.. a.Zeilen(p).Select(z => z.Menge)]))];

    /// <summary>Angebote, die aus einer Version dieser Nummer entstanden sind, je Nummer die neueste Version.</summary>
    public async Task<IReadOnlyList<Angebotsverweis>> KopienAsync(string nummer, CancellationToken ct) =>
        [.. (await db.Angebote.AsNoTracking().Where(x => x.Herkunft == nummer).Select(x => new { x.Nummer, x.Versionsnummer, x.Kopierart, x.Status, x.Kunde }).ToListAsync(ct))
            .GroupBy(x => x.Nummer).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.OrderBy(x => x.Status == Angebotsstatus.Verworfen).ThenByDescending(x => x.Versionsnummer).First())
            .Select(x => new Angebotsverweis(x.Nummer, x.Versionsnummer, x.Kopierart ?? Kopierart.Alles, x.Status, x.Kunde))];

    private static Positionsabschluss? Antwort(PositionEintrag p, IReadOnlyList<MengenzeileEintrag> zeilen)
    {
        if (p.Antwort is not { } antwort)
        {
            return null;
        }
        var stufe = p.BestellteStufe is null ? null : zeilen.FirstOrDefault(z => z.Menge == p.BestellteStufe || z.LiesTeilmenge()?.Menge == p.BestellteStufe);
        var ja = stufe?.Bestellpreis(p.BestellteStufe);
        return new(antwort, p.BestellteMenge, ja, stufe?.Preiseinheit, ja is { } preis && p.BestellteMenge is { } menge ? Preisrechnung.Positionswert(preis, menge, stufe!.Preiseinheit) : null,
            p.Absagegrund is { } g ? Abschlussregeln.Grundtext(g) : null, p.Absagetext, antwort == Positionsantwort.Bestellt ? p.Bestellung ?? 1 : null);
    }

    /// <summary>Bestellung oder Absage; null, solange beides fehlt.</summary>
    private async Task<Abschlussausgabe?> AbschlussAsync(AngebotEintrag a, List<PositionAusgabe> positionen, CancellationToken ct)
    {
        if (!Angebotsregeln.Abgeschlossen(a.Status))
        {
            return null;
        }
        var interessent = a.Status != Angebotsstatus.Abgesagt && a.Partner is { } partner && Kunden is { } kunden && await kunden.LesenAsync(partner, ct) is { Status: Rollenstatus.Interessent };
        return new(a.Bestellart, a.Bestellnummer, a.Bestelldatum, a.Besteller, a.Bestelldokument is { } d ? new(d, a.Bestelldokumentversion ?? 1, null, false) : null, a.Status == Angebotsstatus.Abgesagt ? null : positionen.Sum(p => p.Antwort?.Wert ?? 0m),
            a.Absagegrund is { } g ? Abschlussregeln.Grundtext(g) : null, a.Absagetext, a.Entscheidung, a.AbgeschlossenVon, a.AbgeschlossenAm, interessent);
    }

    /// <summary>Nach jeder Änderung am Entwurf, vor dem Sichern.</summary>
    public async Task FreigabeNachAenderungAsync(AngebotEintrag a, CancellationToken ct) => await freigabe.NachAenderungAsync(db, a, await EinstellungAsync(ct), ct);

    /// <summary>Wie weit die Nachkalkulation ist; die neue Fassung mit ihren Preisen nennt <see cref="NeuereKalkulation"/>.</summary>
    private static string? Nachkalkulation(PositionEintrag p, NeuereKalkulation? neuer, Mappeninfo? mappe)
    {
        if (neuer is not null || p.Art != Angebotspositionsart.Kalkulation || mappe?.Positionen.FirstOrDefault(m => m.Position == p.Anfrageposition) is not { } m)
        {
            return null;
        }
        var was = m.GeaenderteAngaben.Count > 0 ? string.Join("; ", m.GeaenderteAngaben) : "Angaben geändert";
        var bis = m.NachkalkulationBis is { } tag ? $", bis {Angebotstext.Tag(tag)}" : "";
        return m.Nachkalkulation switch
        {
            Mappennachkalkulation.Noetig => $"In der Anfrage geändert, noch nicht nachkalkuliert: {was}.",
            Mappennachkalkulation.Angefragt => $"Nachkalkulation angefragt{bis}: {was}.",
            Mappennachkalkulation.Begonnen => $"Nachkalkulation läuft{bis}: {was}.",
            _ => null,
        };
    }

    public bool Belegfaehig => dienste.GetService<IBelegdruck>() is not null && dienste.GetService<Dms.Contracts.IDokumentablage>() is not null;

    private static MengenzeileAusgabe Zeile(AngebotEintrag a, MengenzeileEintrag z, PositionEintrag p, Dictionary<string, string> einheiten, bool darfPreise, Mengenvorteil? vorteil, string? grund)
    {
        var einheit = einheiten.GetValueOrDefault(z.Einheit, z.Einheit);
        var liste = Preisstand.Aus(z.Preisstand);
        var abweichung = z.Preis is { } preis ? Preisrechnung.Abweichung(z.Ausgangspreis, preis) : null;
        return new(z.Id, z.Menge, z.Einheit, einheiten.GetValueOrDefault(z.Einheit, z.Einheit), z.Preiseinheit, z.Ausgangspreis, z.Nachlass, z.Preis, z.Preis / z.Preiseinheit, z.Wert,
            abweichung is null or 0 ? null : Math.Round(abweichung.Value, 2, MidpointRounding.AwayFromZero),
            z.Preis is not null ? null : grund ?? liste?.KeinPreis ?? (p.Kalkulation is null ? "Der Preis fehlt." : !InEuro(a) ? NichtInEuro(a) : $"{Angebotstext.Zahl(z.Menge)} {einheit} sind nicht kalkuliert."),
            darfPreise ? liste?.Herkunft : null,
            vorteil is null ? null : new(vorteil.Menge, $"{Angebotstext.Zahl(vorteil.Menge)} statt {Angebotstext.Zahl(z.Menge)} {einheit} kosten insgesamt {Angebotstext.Betrag(vorteil.Ersparnis)} {vorteil.Waehrung} weniger."),
            z.Altpreis is not { } alt ? null : new(alt, z.Altpreiseinheit ?? 1, a.Altwaehrung ?? a.Waehrung, (a.Altwaehrung ?? a.Waehrung) == a.Waehrung ? Kopierregeln.Aenderung(alt, z.Altpreiseinheit ?? 1, z.Preis, z.Preiseinheit) : null));
    }

    public async Task<NeuereKalkulation?> NeuerAsync(AngebotEintrag a, PositionEintrag p, IReadOnlyList<MengenzeileEintrag> zeilen, CancellationToken ct)
    {
        if (p.Kalkulation is not { } nummer || await KalkulationAsync(nummer, null, ct) is not { } k || k.Version <= p.Kalkulationsversion)
        {
            return null;
        }
        var preise = zeilen.Select(z => (Alt: z.Ausgangspreis, Neu: Neupreis(a, p, z, k) is { } g ? Preisrechnung.Ausgang(g, z.Preiseinheit) : (decimal?)null)).Where(x => x.Alt != x.Neu).ToList();
        static string Preis(decimal? wert) => wert is { } w ? Angebotstext.Betrag(w) : "keiner";
        return new(k.Version, $"neuere Version {k.Version} verfügbar, "
            + (!InEuro(a) ? $"Preis in {a.Waehrung} prüfen" : preise.Count == 0 ? "Preise unverändert" : $"Preis {Preis(preise[0].Alt)} → {Preis(preise[0].Neu)}{(preise.Count > 1 ? $" und {preise.Count - 1} weitere" : "")}"), InEuro(a) && preise.Count == 0);
    }

    /// <summary>Jüngerer Zeichnungsindex als der angebotene; null = keiner. Die Indizes kommen mit dem zuletzt angelegten zuerst.</summary>
    internal static string? NeuererIndex(PositionEintrag p, ArtikelInfo stamm) =>
        p.ArtikelIndex is { } index ? stamm.Indizes?.TakeWhile(i => !string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase)).FirstOrDefault(i => i.Status != "Gesperrt")?.Index : null;

    internal static bool IndexGesperrt(PositionEintrag p, ArtikelInfo stamm) =>
        p.ArtikelIndex is { } index && stamm.Indizes?.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase))?.Status == "Gesperrt";

    private async Task<IReadOnlyList<string>> PositionshinweiseAsync(AngebotEintrag a, PositionEintrag p, Dictionary<string, ArtikelInfo> artikel, CancellationToken ct)
    {
        List<string> hinweise = [];
        if (p.Artikel is { } nr && artikel.GetValueOrDefault(nr) is { } stamm)
        {
            if (stamm.Gesperrt)
            {
                hinweise.Add($"Artikel {nr} ist gesperrt.");
            }
            if (IndexGesperrt(p, stamm))
            {
                hinweise.Add($"Index {p.ArtikelIndex} von Artikel {nr} ist gesperrt.");
            }
            if (NeuererIndex(p, stamm) is { } neuer)
            {
                hinweise.Add($"Am Artikel gibt es Index {neuer}; der Preis gilt für Index {p.ArtikelIndex}.");
            }
        }
        if (p.Art == Angebotspositionsart.Kalkulation && p.Kalkulation is { } k && await KalkulationAsync(k, p.Kalkulationsversion, ct) is { Preisstand: { } stand } && Heute().DayNumber - stand.DayNumber is var tage and > PreisstandAltTage)
        {
            hinweise.Add($"Materialpreise vom {Angebotstext.Tag(stand)} ({tage} Tage alt).");
        }
        var listenpreise = a.Zeilen(p).Select(z => (Zeile: z, Stand: Preisstand.Aus(z.Preisstand))).Where(x => x.Stand is not null).ToList();
        hinweise.AddRange(listenpreise.SelectMany(x => x.Stand!.Hinweise).Distinct());
        if (listenpreise.Select(x => x.Stand!.GueltigBis).Where(bis => bis < a.GueltigBis).Min() is { } ende)
        {
            hinweise.Add($"Der {(listenpreise.Exists(x => x.Stand!.Vereinbart && x.Stand.GueltigBis == ende) ? "vereinbarte Preis" : "Listenpreis")} gilt nur bis {Angebotstext.Tag(ende)}, das Angebot bis {Angebotstext.Tag(a.GueltigBis)}.");
        }
        foreach (var x in listenpreise)
        {
            if (x.Stand!.Mindestpreis is { } mindest)
            {
                hinweise.Add($"{Angebotstext.Zahl(x.Zeile.Menge)} {Einheiten.Anzeige(x.Zeile.Einheit)}: auf den Mindestpreis {Angebotstext.Betrag(mindest)} angehoben.");
            }
        }
        return hinweise;
    }

    /// <summary>Was vor dem Ausgeben zu sehen sein muss: Fehlendes zuerst, dann Warnungen.</summary>
    private async Task<IReadOnlyList<Hinweis>> HinweiseAsync(AngebotEintrag a, Beleg beleg, IReadOnlyDictionary<Guid, Positionsstand> stand, Belegstand regeln, IReadOnlyDictionary<Guid, string> gruende, Mappeninfo? mappe, CancellationToken ct)
    {
        var pruefung = Belegfaehig && a.Mengenzeilen.Count > 0 && a.Anschrift.Length > 0 ? await dienste.GetRequiredService<IBelegdruck>().PruefeAsync(beleg, ct) : null;
        var euro = EuroUngerechnet(a);
        List<Hinweis> l = [.. (await FehlendesAsync(a, Heute(), ct, gruende)).Select(t => new Hinweis(Hinweisart.Fehlt, t, PreiseNeu: euro.Contains(t))),
            .. pruefung is null ? [] : Belegausgabe.Aus(pruefung).Fehlend.Select(f => new Hinweis(Hinweisart.Fehlt, f.Text, Sprungziel: f.Sprungziel))];
        if (a.Partner is null)
        {
            l.Add(new(Hinweisart.Warnung, $"„{a.Kunde}“ ist keinem Kunden im Stamm zugeordnet. {(a.Anfrage is null ? "Im Kopf „Kunde zuordnen“" : "Unter BP09 zuordnen lassen und hier „Kundendaten neu übernehmen“")}, oder die Anschrift eingeben."));
        }
        else if (Kunden is { } kunden)
        {
            if (await kunden.PruefeAsync(a.Partner, Vorhaben.Angebot, ct) is { Zulaessigkeit: not Zulaessigkeit.Frei } befund)
            {
                l.Add(new(befund.Zulaessigkeit == Zulaessigkeit.Gesperrt ? Hinweisart.Fehlt : Hinweisart.Warnung, befund.Meldung ?? "Der Kunde ist gesperrt."));
            }
            if (await kunden.VorgabenAsync(new Kundenbezug(a.Partner), ct) is var vorgaben && vorgaben.FirstOrDefault(v => v.Art == Vorgabeart.Rezyklat) is { } rezyklat
                && await KunststoffAsync(a, ct) is { Count: > 0 } kunststoff)
            {
                l.Add(new(Hinweisart.Warnung, $"Vorgabe des Kunden zum Regenerat: {rezyklat.WertText}. Betrifft Position {string.Join(", ", kunststoff)}."));
            }
        }
        if (a.Anschrift.Length > 0 && !Angebotsregeln.AnschriftVollstaendig(a.Anschrift))
        {
            l.Add(new(Hinweisart.Warnung, "Die Anschrift ist unvollständig: Straße mit Hausnummer oder Ort fehlt. Beim Kunden (BP02) ergänzen und „Kundendaten neu übernehmen“, oder hier eintragen."));
        }
        l.AddRange((await RezyklatAsync(a, ct)).Select(t => new Hinweis(Hinweisart.Warnung, t)));
        l.AddRange(regeln.Hinweise.Select(t => new Hinweis(Hinweisart.Warnung, t)));
        // Der englische Wortlaut zählt nicht: Eine andere Schreibweise des Betrags ist keine Änderung.
        if (!regeln.Zuschlaege.Select(z => z with { TextEn = "" }).SequenceEqual(a.Zuschlagsliste.Select(z => z with { TextEn = "" })))
        {
            l.Add(new(Hinweisart.Warnung, "Zuschläge oder Mindestauftragswert haben sich seit dem letzten Sichern geändert; die Summe zeigt noch den alten Stand.", PreiseNeu: true));
        }
        l.AddRange((await NeuFreigegebenAsync(a, ct)).Select(x => new Hinweis(Hinweisart.Warnung, $"Position {x.Position.Nummer}: Index {x.Index} ist jetzt freigegeben; „Preise neu holen“ übernimmt ihn.", PreiseNeu: true)));
        foreach (var p in a.Geordnet.Where(Angebotspreise.HatListenpreis))
        {
            foreach (var z in a.Zeilen(p))
            {
                if (await preise.AenderungAsync(a, p, z, ct) is { } text)
                {
                    l.Add(new(Hinweisart.Warnung, $"Position {p.Nummer}: {text}", PreiseNeu: true));
                }
            }
        }
        l.AddRange((pruefung?.Hinweise ?? []).Select(h => new Hinweis(Hinweisart.Information, h)));
        List<string> offen = [.. new[] { a.Ansprechpartner is null ? "Ansprechpartner beim Kunden" : null, a.Kundenreferenz is null ? "Anfragenummer des Kunden" : null }.OfType<string>()];
        if (offen.Count > 0)
        {
            l.Add(new(Hinweisart.Information, $"Fehlt im Beleg: {string.Join(", ", offen)}."));
        }
        var ohneBezug = a.Geordnet.Where(p => p is { Art: Angebotspositionsart.Einmalkosten, Eigentum: null }).Select(p => p.Nummer).ToList();
        if (ohneBezug.Count > 0)
        {
            l.Add(new(Hinweisart.Information, $"Position {string.Join(", ", ohneBezug)}: Der Beleg sagt nicht, wem das Bezahlte gehört."));
        }
        if (a.Englisch && a.Geordnet.SelectMany(p => stand[p.Id].Unuebersetzt.Select(t => $"„{t}“ in Position {p.Nummer}")).ToList() is { Count: > 0 } deutsch)
        {
            l.Add(new(Hinweisart.Warnung, $"Steht vermutlich deutsch im englischen Beleg: {string.Join(", ", deutsch)}. An der Position englisch eintragen."));
        }
        // Der Rest eines Angebots lässt Bestelltes mit Absicht weg.
        if (mappe is not null && a.Kopierart != Kopierart.Offene)
        {
            var enthalten = a.Positionen.Select(p => p.Anfrageposition).OfType<int>().ToHashSet();
            foreach (var p in mappe.Positionen.Where(p => !enthalten.Contains(p.Position)))
            {
                l.Add(Mappenstand.Anbietbar(p) ? new(Hinweisart.Information, $"Position {p.Position} der Anfrage ({p.Zeichnungsnummer}) ist freigegeben und fehlt im Angebot.", p.Position)
                    : new(p.Status == Mappenpositionsstatus.NichtMachbar ? Hinweisart.Information : Hinweisart.Warnung, $"Position {p.Position} der Anfrage ({p.Zeichnungsnummer}) fehlt: {Mappenstand.Text(p.Status)}."));
            }
        }
        return l;
    }

    /// <summary>Zuschnitte und Artikel, die nicht zur Rezyklatvorgabe des Kunden passen; Vorgabe und Urteil kommen aus dem Modul Partner (Leitplanke F11). Warnung, keine Sperre.</summary>
    private async Task<IReadOnlyList<string>> RezyklatAsync(AngebotEintrag a, CancellationToken ct)
    {
        List<string> l = [];
        if (a.Partner is not { } kunde)
        {
            return l;
        }
        foreach (var p in a.Geordnet.Where(Angebotspreise.HatListenpreis))
        {
            // Der Satz der Preisauskunft nennt auch die passende Neuware.
            var ausPreis = a.Zeilen(p).Select(z => Preisstand.Aus(z.Preisstand)?.Rezyklat).FirstOrDefault(t => t is not null);
            if (p.Artikel is { } nr)
            {
                if (dienste.GetService<IKundenRezyklatpruefung>() is { } pruefung && await pruefung.PruefeArtikelAsync(new(kunde, Artikel: nr), ct) is var befund
                    && (befund is { Zulaessig: false, Vorgabe: not null } || befund is { AnteilProzent: > 0, Hinweis: not null }))
                {
                    l.Add($"Position {p.Nummer}: {ausPreis ?? befund.Hinweis ?? befund.Begruendung}");
                }
            }
            else if (p.Rezyklat != "Neuware" && ausPreis is not null)
            {
                l.Add($"Position {p.Nummer}: {ausPreis}");
            }
        }
        return l;
    }

    /// <summary>Nummern der Positionen aus Kunststoff; nur dort gibt es Rezyklat. Es gilt der Werkstoff im Angebot, ohne ihn der des Artikels.</summary>
    private async Task<IReadOnlyList<int>> KunststoffAsync(AngebotEintrag a, CancellationToken ct)
    {
        if (dienste.GetService<IWerkstoffAuskunft>() is not { } werkstoffe)
        {
            return [];
        }
        List<int> nummern = [];
        foreach (var p in a.Geordnet.Where(p => p.Art is Angebotspositionsart.Kalkulation or Angebotspositionsart.Frei))
        {
            var werkstoff = p.Werkstoff is { } text ? await werkstoffe.AusTextAsync(text, ct)
                : p.Artikel is { } nr && dienste.GetService<IArtikelAuskunft>() is { } stamm && await stamm.LesenAsync([nr], ct) is [{ Werkstoff: { } nummer }, ..]
                    && await werkstoffe.LesenAsync([nummer], ct) is [var treffer, ..] ? treffer
                : null;
            if (werkstoff?.Art == "Kunststoff")
            {
                nummern.Add(p.Nummer);
            }
        }
        return nummern;
    }

    /// <summary>Ohne diese Angaben gibt es keinen Beleg; dazu Toleranzen, die sich so nicht herstellen lassen.</summary>
    public async Task<List<string>> FehlendesAsync(AngebotEintrag a, DateOnly heute, CancellationToken ct, IReadOnlyDictionary<Guid, string>? gruende = null)
    {
        var l = Fehlendes(a, heute, gruende ?? await preise.GruendeAsync(a, ct));
        if (dienste.GetService<IToleranzvorgaben>() is not { } toleranzen)
        {
            return l;
        }
        foreach (var p in a.Geordnet.Where(p => Angebotspreise.HatListenpreis(p) && Dickentoleranz.Aus(p.DickentoleranzMm, p.DickentoleranzMinusMm) is not null))
        {
            var oberflaeche = p.Oberflaeche;
            if (oberflaeche is null && p.Artikel is { } nummer && dienste.GetService<IArtikelAuskunft>() is { } stamm)
            {
                oberflaeche = await stamm.LesenAsync([nummer], ct) is [var artikel, ..] ? artikel.Oberflaeche : null;
            }
            if (await toleranzen.NichtLieferbarAsync(Dickentoleranz.Aus(p.DickentoleranzMm, p.DickentoleranzMinusMm), oberflaeche, ct) is { } meldung)
            {
                l.Add($"Position {p.Nummer}: {meldung}");
            }
        }
        return l;
    }

    internal static List<string> Fehlendes(AngebotEintrag a, DateOnly heute, IReadOnlyDictionary<Guid, string>? gruende = null)
    {
        List<string> l = [];
        if (a.Anschrift.Length == 0)
        {
            l.Add("Die Anschrift des Kunden fehlt.");
        }
        if (Angebotsregeln.Abgelaufen(a.GueltigBis, heute))
        {
            l.Add($"„Gültig bis“ {Angebotstext.Tag(a.GueltigBis)} ist vorbei.");
        }
        if (a.Mengenzeilen.Count == 0)
        {
            l.Add("Das Angebot hat keine Position mit Preis.");
        }
        l.AddRange(EuroUngerechnet(a));
        var offen = a.Geordnet.Select(p => (P: p, Zeilen: a.Zeilen(p).Where(z => z.Preis is null).ToList())).Where(x => x.Zeilen.Count > 0)
            .Select(x => (x.P.Nummer, Grund: x.Zeilen.Select(z => gruende?.GetValueOrDefault(z.Id)).FirstOrDefault(g => g is not null) ?? (x.P.Kalkulation is not null && !InEuro(a) ? NichtInEuro(a) : null))).ToList();
        l.AddRange(a.Geordnet.Where(Angebotspreise.HatListenpreis).Select(p => (p.Nummer, Grund: a.Zeilen(p).Select(z => Preisstand.Aus(z.Preisstand)?.Unlieferbar).FirstOrDefault(g => g is not null))).Where(x => x.Grund is not null)
            .Select(x => $"Position {x.Nummer}: {x.Grund} Maße prüfen oder eine größere Platte vorgeben. Ein eigens gepresstes Format bewusst als freie Position anbieten."));
        // Die Preisauskunft sagt, was fehlt; nachkalkulieren hilft bei einem Zuschnitt nicht.
        l.AddRange(offen.Where(x => x.Grund is not null).Select(x => $"Preis fehlt bei Position {x.Nummer}: {x.Grund}"));
        var ohne = offen.Where(x => x.Grund is null).Select(x => x.Nummer.ToString(CultureInfo.InvariantCulture)).ToList();
        if (ohne.Count > 0)
        {
            l.Add($"Preis fehlt bei Position {string.Join(", ", ohne)}. Menge entfernen, nachkalkulieren lassen oder den Preis eingeben.");
        }
        return l;
    }

    /// <summary>Name der Person für den Beleg; das Protokoll nennt den Anmeldenamen.</summary>
    public async Task<string> PersonennameAsync(CancellationToken ct) =>
        dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis && benutzer.Id is { } id && (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Id == id) is { } person
            ? Kurz(person.Name, Angebotsregeln.NameMaxLaenge)! : Benutzername;

    public string Benutzername => Kurz(benutzer.Name, Angebotsregeln.NameMaxLaenge)!;

    internal static string? Kurz(string? text, int max) => text is null || text.Length <= max ? text : text[..max];
}

/// <summary>Einheit in der Auswahl freier Positionen.</summary>
internal sealed record Einheitwahl(string Wert, string Text, int Nachkommastellen);
