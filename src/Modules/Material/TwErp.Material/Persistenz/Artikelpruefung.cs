using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Prüfung eines Artikels gegen Art, Vorlage, Platte, Werkstoff und Bestand (für MM01/MM02, Vorartikel, Freigabe, Demodaten).</summary>
internal static class Artikelpruefung
{
    /// <summary>Geprüfte Eingabe: ergänzte Werte (z. B. von der Platte), Werkstoff, Platte und Umrechnung.</summary>
    internal sealed record Plan(ArtikelEingabe Werte, Artikelart Art, Artikelvorlage? Vorlage, WerkstoffEintrag? Werkstoff, ArtikelEintrag? Platte, Artikelumrechnungsergebnis Umrechnung);

    /// <summary>Zwischenstand für die Vorschau, auch wenn noch Felder fehlen.</summary>
    internal sealed class Pruefstand
    {
        public Artikelumrechnungsergebnis? Umrechnung { get; set; }

        /// <summary>Eingabe mit den ergänzten Werten (Vorgaben der Vorlage, Platte, Sorte, Kennzeichen).</summary>
        public ArtikelEingabe? Werte { get; set; }

        public Artikelart? Art { get; set; }

        public WerkstoffEintrag? Werkstoff { get; set; }

        public string? Bezeichnungsvorschlag { get; set; }

        /// <summary>Steht die Sorte im Stamm des Werkstoffs? null = keine Sorte oder kein Kunststoff.</summary>
        public bool? SorteBekannt { get; set; }
    }

    private static string? Leer(string? s) => WerkstoffEndpunkte.Leer(s);

    internal static Masse Masse(ArtikelEingabe e) => new(e.Mass1, e.Mass2, e.Mass3, e.Laenge, e.Breite);

    internal static Masse Masse(ArtikelEintrag a) => new(a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite);

    /// <summary>Maße für Gewicht und Umrechnung (Endstärke statt Nenndicke beim gehobelten Zuschnitt).</summary>
    internal static Masse Rechenmasse(ArtikelEintrag a) => Artikelregeln.Rechenmasse(Masse(a), a.Endstaerke);

    /// <summary>Gespeicherter Artikel als Eingabe, um ihn erneut zu prüfen (Freigabe, Altbestand).</summary>
    internal static ArtikelEingabe EingabeAus(ArtikelEintrag a, string? werkstoffnummer) => new(
        a.Nummer, a.Bezeichnung, Enum.Parse<Artikelart>(a.Art), werkstoffnummer, Enum.Parse<Halbzeugform>(a.Form), a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite,
        a.DichteGcm3, a.Farbe, a.Sorte, Enum.Parse<Rezyklatart>(a.Rezyklat), a.Chargenpflichtig, a.Basiseinheit, a.Lagereinheit, a.Einkaufseinheit, a.Verkaufseinheit,
        [.. a.Einheiten.Where(e => e.Herkunft == nameof(Einheitherkunft.Manuell) && !IstStueckbruecke(a, e.Einheit)).Select(e => new EinheitEingabe(e.Einheit, e.Zaehler, e.Nenner))],
        a.Gesperrt, a.Version, a.Zeichnungsteil, a.Zeichnungsnummer, a.Zeichnungsindex, a.Vorlage,
        a.Oberflaeche is null ? null : Enum.Parse<Oberflaeche>(a.Oberflaeche), a.Ausgangsartikel, a.Endstaerke, a.StueckgewichtKg, a.Kunde, a.KundenSachnummer, a.ErsetztDurch,
        a.DickentoleranzMm, a.Kantenausfuehrung is null ? null : Enum.Parse<Kantenausfuehrung>(a.Kantenausfuehrung), a.HerstellerTeilenummer, a.Sperrgrund, a.Partner ?? "", a.Hersteller,
        Zustand: a.Zustand, Ausfuehrung: a.Ausfuehrung, Beschichtung: a.Beschichtung, Farbton: a.Farbton, Glanzgrad: a.Glanzgrad is null ? null : Enum.Parse<Glanzgrad>(a.Glanzgrad), Norm: a.Norm);

    /// <summary>Diese Umrechnung von Hand entsteht aus dem Stückgewicht und wird nicht noch einmal eingegeben.</summary>
    private static bool IstStueckbruecke(ArtikelEintrag a, string einheit) => a.StueckgewichtKg is not null && einheit == (a.Basiseinheit == "STK" ? "KG" : "STK");

    internal static Vorlagenwerte Vorlagenwerte(ArtikelEingabe e, bool kunststoff) => new(
        e.Form, Masse(e), Leer(e.Werkstoff) is not null, kunststoff, Leer(e.Sorte), Leer(e.Farbe), e.DichteGcm3 is not null, Leer(e.Ausgangsartikel), e.Endstaerke, e.Oberflaeche,
        Leer(e.Zeichnungsnummer), Leer(e.Kunde), Leer(e.KundenSachnummer), e.StueckgewichtKg, e.Rezyklat, e.Chargenpflichtig,
        (e.Einheiten ?? []).Any(b => Einheiten.Finde(b.Einheit)?.Dimension == Dimension.Laenge), Leer(e.Einkaufseinheit),
        e.DickentoleranzMm, e.Kantenausfuehrung, Leer(e.HerstellerTeilenummer), Leer(e.Hersteller),
        Leer(e.Zustand), Leer(e.Ausfuehrung), Leer(e.Beschichtung), Leer(e.Farbton), e.Glanzgrad, Leer(e.Norm));

    /// <summary>
    /// Alle Regeln: Art und Vorlage (nach dem Anlegen bzw. der Freigabe fest), Feldregeln der Vorlage, Platte des Zuschnitts,
    /// Werkstoff des Mandanten (gesperrt nur, wenn er schon am Artikel hing), eindeutige Nummer und Zeichnung. Was einem
    /// Artikel aus der Zeit vor den Vorlagen schon fehlte, darf beim Ändern weiter fehlen.
    /// </summary>
    internal static async Task<(Dictionary<string, string> Fehler, Plan? Plan)> PruefeAsync(
        MaterialDbContext db, Func<string, bool> zaehleinheitBekannt, ArtikelEingabe e, ArtikelEintrag? vorhanden, CancellationToken ct, bool vorartikel = false, bool freigabe = false, Pruefstand? stand = null)
    {
        var fehler = new Dictionary<string, string>();
        // Bei der Freigabe gelten schon die Pflichtfelder des freigegebenen Artikels.
        vorartikel = !freigabe && (vorartikel || vorhanden?.Status == nameof(Artikelstatus.Vorartikel));
        var (kunde, kundenfehler) = await Partnerangabe.PruefenAsync(db.Partnerverzeichnis, new(e.Kunde, e.Partner), vorhanden is null ? null : new(vorhanden.Kunde, vorhanden.Partner), Partnerbezugsart.Kunde, ct);
        e = e with { Kunde = kunde.Text, Partner = kunde.Partner };
        if (kundenfehler is not null)
        {
            fehler["kunde"] = kundenfehler;
        }
        var (vorlage, art) = ArtUndVorlage(fehler, e, vorhanden);
        ArtikelEintrag? platte = null;
        if (vorlage?.Art == Artikelart.Standardzuschnitt)
        {
            (e, platte) = await VonPlatteAsync(db, fehler, e, vorhanden, ct);
        }
        else if (vorlage is not null)
        {
            // Formulare ohne Formauswahl (Fertigteil, Handelsware, Dienstleistung …) und die Vorgaben der Vorlage.
            e = e with
            {
                Form = e.Form ?? vorlage.Formen[0],
                Lagereinheit = Leer(e.Lagereinheit) ?? e.Basiseinheit,
                Oberflaeche = e.Oberflaeche ?? (vorlage.Regel("oberflaeche") == Feldregel.Vorbelegt ? Oberflaeche.Gehobelt : null),
                Zeichnungsteil = e.Zeichnungsteil || vorlage.Regel("zeichnungsnummer") == Feldregel.Pflicht,
            };
        }

        WerkstoffEintrag? werkstoff = null;
        string? werkstoffFehler = null;
        if (!string.IsNullOrWhiteSpace(e.Werkstoff))
        {
            (werkstoff, werkstoffFehler) = await WerkstoffEndpunkte.FindeAsync(db, e.Werkstoff, ct);
            if (werkstoff is { Gesperrt: true } && vorhanden?.WerkstoffId != werkstoff.Id)
            {
                werkstoffFehler = $"Der Werkstoff {werkstoff.Nummer} ist gesperrt und für neue Artikel nicht wählbar.";
            }
        }
        var kunststoff = werkstoff?.Art == nameof(Werkstoffart.Kunststoff);
        // Der Zuschnitt trägt Sorte und Kennzeichen seiner Platte; geprüft wurden sie dort.
        var sorte = kunststoff && platte is null && Leer(e.Sorte) is not null
            ? (await db.Set<SorteEintrag>().AsNoTracking().Where(s => s.WerkstoffId == werkstoff!.Id).ToListAsync(ct)).FirstOrDefault(s => Sortenregeln.Gleich(s.Bezeichnung, e.Sorte))
            : null;
        if (sorte is not null && !Sortenregeln.Gleich(e.Sorte, vorhanden?.Sorte))
        {
            e = e with { Sorte = sorte.Bezeichnung };
        }
        // Ohne Angabe gilt der Vorschlag; am Bestand bleibt das Kennzeichen, solange Werkstoff und Sorte dieselben sind.
        var gleichesMaterial = vorhanden is not null && vorhanden.WerkstoffId == werkstoff?.Id && Sortenregeln.Schluessel(vorhanden.Sorte) == Sortenregeln.Schluessel(e.Sorte);
        e = e with { Rezyklat = e.Rezyklat ?? (gleichesMaterial ? Enum.Parse<Rezyklatart>(vorhanden!.Rezyklat) : Sortenregeln.Vorschlag(vorlage, kunststoff, e.Sorte, sorte?.Neuware)) };
        var form = e.Form ?? vorlage?.Formen[0] ?? Halbzeugform.Teil;
        var bezeichnungsvorschlag = vorlage is null ? null : Artikelbezeichnung.Vorschlag(new(
            vorlage, form, Halbzeuggeometrie.Normieren(form, Masse(e)),
            werkstoff is null ? null : Artikelbezeichnung.Werkstoffname(ArtVon(werkstoff), werkstoff.Nummer, werkstoff.Bezeichnung, werkstoff.Kurzname),
            ArtVon(werkstoff), e.Sorte, e.Farbe, e.Rezyklat.Value, e.Oberflaeche, e.Endstaerke));
        if (vorhanden is null && Leer(e.Bezeichnung) is null)
        {
            // Ohne eigene Bezeichnung gilt beim Anlegen der Vorschlag aus genau den gesicherten Angaben.
            e = e with { Bezeichnung = bezeichnungsvorschlag };
        }

        var manuell = (e.Einheiten ?? []).Select(b => new Bruecke(b.Einheit ?? "", b.Zaehler, b.Nenner)).ToList();
        var (regelfehler, ergebnis) = Artikelregeln.Pruefe(
            new Artikelwerte(e.Nummer, e.Bezeichnung, art, e.Form, e.Form is { } f ? Halbzeuggeometrie.Normieren(f, Masse(e)) : Masse(e), e.DichteGcm3, werkstoff?.DichteGcm3,
                e.Basiseinheit, e.Lagereinheit, e.Einkaufseinheit, e.Verkaufseinheit, manuell, e.Farbe, e.Sorte, e.Zeichnungsteil, e.Zeichnungsnummer, e.Zeichnungsindex, e.Rezyklat,
                e.Endstaerke, e.StueckgewichtKg, e.Kunde, e.KundenSachnummer, e.DickentoleranzMm, e.HerstellerTeilenummer, e.Hersteller,
                e.Zustand, e.Ausfuehrung, e.Beschichtung, e.Farbton, e.Norm),
            zaehleinheitBekannt);
        if (stand is not null)
        {
            stand.Umrechnung = ergebnis;
            (stand.Werte, stand.Art, stand.Werkstoff, stand.Bezeichnungsvorschlag) = (e, art, werkstoff, bezeichnungsvorschlag);
            stand.SorteBekannt = kunststoff && Leer(e.Sorte) is not null ? platte is not null || sorte is not null : null;
        }
        foreach (var (feld, meldung) in regelfehler)
        {
            fehler.TryAdd(feld, meldung);
        }
        if (vorlage is not null)
        {
            var schonVorher = vorhanden is { Vorlage: not null, Status: nameof(Artikelstatus.Freigegeben) }
                ? Artikelvorlagen.Pruefe(vorlage, Vorlagenwerte(EingabeAus(vorhanden, vorhanden.WerkstoffId?.ToString()), kunststoff))
                : [];
            foreach (var (feld, meldung) in Artikelvorlagen.Pruefe(vorlage, Vorlagenwerte(e, kunststoff), vorartikel).Where(x => !schonVorher.ContainsKey(x.Key)))
            {
                fehler.TryAdd(feld, meldung);
            }
        }
        // Bestand bleibt gültig: geprüft wird nur, was neu ist oder sich an Werkstoff, Sorte oder Kennzeichen ändert.
        var wieBisher = gleichesMaterial && vorhanden!.Rezyklat == e.Rezyklat.ToString();
        if (kunststoff && platte is null && !wieBisher && Leer(e.Sorte) is { } name && vorlage?.Regel("sorte") != Feldregel.Entfaellt)
        {
            if (sorte is { Gesperrt: true } && !Sortenregeln.Gleich(vorhanden?.Sorte, sorte.Bezeichnung))
            {
                fehler.TryAdd("sorte", $"Die Sorte {sorte.Bezeichnung} ist gesperrt und für neue Artikel nicht wählbar.");
            }
            if (Sortenregeln.Widerspruch(vorlage, name, sorte?.Neuware, e.Rezyklat.Value) is { } widerspruch)
            {
                fehler.TryAdd(widerspruch.Feld, widerspruch.Meldung);
            }
        }
        if (werkstoffFehler is not null)
        {
            fehler[platte is null ? "werkstoff" : "ausgangsartikel"] = werkstoffFehler;
        }

        if (Vorartikelregeln.Sperrgrundfehler(e.Gesperrt, vorhanden?.Gesperrt == true, e.Sperrgrund) is { } sperrfehler)
        {
            fehler["sperrgrund"] = sperrfehler;
        }

        var nr = Leer(e.Nummer);
        if (vorhanden is not null)
        {
            if (nr is not null && nr != vorhanden.Nummer)
            {
                fehler["nummer"] = $"Die Nummer eines Artikels lässt sich nicht ändern ({vorhanden.Nummer}). Einen neuen Artikel anlegen.";
            }
        }
        else if (nr is not null && !fehler.ContainsKey("nummer") && await db.Artikel.AnyAsync(a => a.Nummer == nr, ct))
        {
            fehler["nummer"] = Doppelt(nr);
        }
        if (e.Zeichnungsteil && (vorhanden is null || vorhanden.Indizes.Count == 0) && string.IsNullOrWhiteSpace(e.Zeichnungsindex))
        {
            fehler.TryAdd("zeichnungsindex", "Zeichnungsteile brauchen einen Index (z. B. A).");
        }
        await ZeichnungPruefenAsync(db, fehler, e, vorhanden, ct);
        await NachfolgerPruefenAsync(db, fehler, e, vorhanden, ct);
        if (vorhanden is not null)
        {
            await VerwendungPruefenAsync(db, fehler, e, vorhanden, werkstoff, ergebnis, ct);
        }
        return (fehler, fehler.Count > 0 || art is null || ergebnis is null ? null : new Plan(e, art.Value, vorlage, werkstoff, platte, ergebnis));
    }

    internal static Werkstoffart? ArtVon(WerkstoffEintrag? w) => Enum.TryParse<Werkstoffart>(w?.Art, out var art) ? art : null;

    internal static string Doppelt(string nummer) => $"Den Artikel {nummer} gibt es schon.";

    /// <summary>
    /// Art aus der Vorlage bzw. fest vom Artikel; Vorlage Pflicht beim Anlegen, am Vorartikel innerhalb der Art änderbar, danach
    /// fest. Ältere Artikel ohne Vorlage dürfen sie einmal nachtragen.
    /// </summary>
    private static (Artikelvorlage? Vorlage, Artikelart? Art) ArtUndVorlage(Dictionary<string, string> fehler, ArtikelEingabe e, ArtikelEintrag? vorhanden)
    {
        var gewaehlt = Artikelvorlagen.Finde(e.Vorlage);
        if (gewaehlt is null && !string.IsNullOrWhiteSpace(e.Vorlage))
        {
            fehler["vorlage"] = $"Die Vorlage „{e.Vorlage}“ gibt es nicht.";
        }
        if (vorhanden is null)
        {
            if (gewaehlt is null)
            {
                fehler.TryAdd("vorlage", e.Art is null ? "Artikelart und Vorlage wählen." : "Die Vorlage fehlt.");
            }
            else if (e.Art is { } a && a != gewaehlt.Art)
            {
                fehler["vorlage"] = $"{gewaehlt.Bezeichnung} gehört zur Artikelart {Artikelarten.Info(gewaehlt.Art).Bezeichnung}.";
            }
            return (gewaehlt, gewaehlt?.Art ?? e.Art);
        }
        var art = Enum.Parse<Artikelart>(vorhanden.Art);
        if (e.Art is { } neu && neu != art)
        {
            fehler["art"] = $"Die Artikelart ist fest: die Nummer {vorhanden.Nummer} stammt aus ihrem Kreis. Neuen Artikel anlegen und diesen mit „Ersetzt durch“ darauf verweisen lassen.";
        }
        var bisher = Artikelvorlagen.Finde(vorhanden.Vorlage);
        if (gewaehlt is null || gewaehlt == bisher)
        {
            return (bisher, art);
        }
        if (gewaehlt.Art != art)
        {
            fehler["vorlage"] = $"{gewaehlt.Bezeichnung} gehört zu einer anderen Artikelart; die Art ist nach dem Anlegen fest.";
            return (bisher, art);
        }
        if (bisher is not null && vorhanden.Status != nameof(Artikelstatus.Vorartikel))
        {
            fehler["vorlage"] = $"Die Vorlage ist seit der Freigabe fest ({bisher.Bezeichnung}).";
            return (bisher, art);
        }
        return (gewaehlt, art);
    }

    /// <summary>
    /// Standardzuschnitt: Werkstoff, Sorte, Farbe, Rezyklat, Dichte, Form, Dicke und Oberfläche kommen von der Platte und sind am
    /// Zuschnitt nicht änderbar (Konzept Artikelanlage 2.2, Plattenbearbeitung 3).
    /// </summary>
    private static async Task<(ArtikelEingabe Eingabe, ArtikelEintrag? Platte)> VonPlatteAsync(
        MaterialDbContext db, Dictionary<string, string> fehler, ArtikelEingabe e, ArtikelEintrag? vorhanden, CancellationToken ct)
    {
        const string Feld = "ausgangsartikel";
        var nummer = Leer(e.Ausgangsartikel);
        var platte = nummer is null ? null : await db.Artikel.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == nummer, ct);
        e = e with { Basiseinheit = Leer(e.Basiseinheit) ?? "STK", Form = Halbzeugform.Platte };
        e = e with { Lagereinheit = Leer(e.Lagereinheit) ?? e.Basiseinheit };
        if (platte is null)
        {
            if (nummer is not null)
            {
                fehler[Feld] = $"Den Artikel {nummer} gibt es für diesen Mandanten nicht.";
            }
            return (e, null);
        }
        if (platte.Art is not (nameof(Artikelart.Halbzeug) or nameof(Artikelart.Eigenhalbzeug)) || platte.Form is not (nameof(Halbzeugform.Platte) or nameof(Halbzeugform.Blech)))
        {
            fehler[Feld] = $"Artikel {nummer} ist keine Platte und kein Blech; ein Zuschnitt braucht einen Plattenartikel.";
            return (e, null);
        }
        if (vorhanden?.AusgangsartikelId != platte.Id && Unverwendbar(platte) is { } grund)
        {
            fehler[Feld] = grund;
        }
        var werkstoff = platte.WerkstoffId is { } id ? await db.Werkstoffe.AsNoTracking().Where(w => w.Id == id).Select(w => w.Nummer).FirstOrDefaultAsync(ct) : null;
        if (e.Endstaerke < platte.Mass1 && platte.Oberflaeche == nameof(Oberflaeche.Pressblank))
        {
            fehler["endstaerke"] = $"Platte {nummer} ist pressblank und wird nicht gehobelt; eine gehobelte Platte als Ausgangsartikel wählen.";
        }
        if (platte is { Laenge: { } pl, Breite: { } pb } && e is { Laenge: { } l, Breite: { } b }
            && (Math.Max(l, b) > Math.Max(pl, pb) || Math.Min(l, b) > Math.Min(pl, pb)))
        {
            fehler["laenge"] = $"{Halbzeuggeometrie.Z(l, 3)} × {Halbzeuggeometrie.Z(b, 3)} mm passt nicht in die Platte {nummer} ({Halbzeuggeometrie.Z(pl, 3)} × {Halbzeuggeometrie.Z(pb, 3)} mm).";
        }
        return (e with
        {
            Werkstoff = werkstoff,
            Form = Enum.Parse<Halbzeugform>(platte.Form),
            Mass1 = platte.Mass1,
            Mass2 = null,
            Mass3 = null,
            // Endstärke gleich der Plattendicke heißt: nicht gehobelt.
            Endstaerke = e.Endstaerke == platte.Mass1 ? null : e.Endstaerke,
            DichteGcm3 = platte.DichteGcm3,
            Farbe = platte.Farbe,
            Sorte = platte.Sorte,
            Rezyklat = Enum.Parse<Rezyklatart>(platte.Rezyklat),
            Oberflaeche = platte.Oberflaeche is { } o ? Enum.Parse<Oberflaeche>(o) : null,
            Chargenpflichtig = e.Chargenpflichtig ?? platte.Chargenpflichtig,
        }, platte);
    }

    /// <summary>Warum sich der Artikel nicht neu verwenden lässt (Charge, Zuschnitt); null = verwendbar.</summary>
    internal static string? Unverwendbar(ArtikelEintrag a) =>
        a.Status == nameof(Artikelstatus.Vorartikel) ? $"Artikel {a.Nummer} ist ein Vorartikel; erst zum Auftrag freigeben (MM05)."
        : a.Status == nameof(Artikelstatus.Archiviert) ? $"Artikel {a.Nummer} ist archiviert."
        : a.Gesperrt ? $"Der Artikel {a.Nummer} ist gesperrt und nicht neu wählbar{(a.ErsetztDurch is { } neu ? $"; ersetzt durch {neu}" : "")}{(a.Sperrgrund is { } grund ? $" (Grund: {grund})" : "")}."
        : null;

    /// <summary>Hindernis nach <see cref="Vorartikelregeln.Loeschhindernis"/> am gespeicherten Artikel (ohne Verwendung).</summary>
    internal static string? Loeschhindernis(ArtikelEintrag a) =>
        Vorartikelregeln.Loeschhindernis(Enum.Parse<Artikelstatus>(a.Status), a.ErstelltAm, a.AngefragtAm, a.Indizes.Select(i => i.FreigegebenAm), DateTimeOffset.UtcNow);

    /// <summary>Je Kunde und Zeichnung ein Artikel; ein anderer Stand ist ein neuer Index am selben Artikel.</summary>
    private static async Task ZeichnungPruefenAsync(MaterialDbContext db, Dictionary<string, string> fehler, ArtikelEingabe e, ArtikelEintrag? vorhanden, CancellationToken ct)
    {
        // Gesperrt und ersetzt: Welcher Artikel gilt, ist entschieden.
        if (Vorartikelregeln.Zeichnungsschluessel(e.Zeichnungsnummer) is not { } zeichnung || (e.Partner is not null && e.Gesperrt && Leer(e.ErsetztDurch) is not null))
        {
            return;
        }
        if ((await Partnerbezug.FindeAsync(db, e.Partner, e.Kunde, [zeichnung], vorhanden?.Id, ct)).GetValueOrDefault(zeichnung) is { } doppelt)
        {
            fehler.TryAdd("zeichnungsnummer", $"Die Zeichnung gibt es für diesen Kunden schon: Artikel {doppelt.Nummer} {doppelt.Bezeichnung} ({doppelt.Zeichnungsnummer}). Dort einen neuen Index anlegen.");
        }
    }

    /// <summary>„Ersetzt durch“ zeigt auf einen anderen, freigegebenen Artikel, ohne im Kreis zu laufen.</summary>
    private static async Task NachfolgerPruefenAsync(MaterialDbContext db, Dictionary<string, string> fehler, ArtikelEingabe e, ArtikelEintrag? vorhanden, CancellationToken ct)
    {
        const string Feld = "ersetztDurch";
        if (Leer(e.ErsetztDurch) is not { } nachfolger || nachfolger == vorhanden?.ErsetztDurch)
        {
            return;
        }
        if (vorhanden is null)
        {
            fehler[Feld] = "Ein neuer Artikel ist noch nicht ersetzt; das Feld leer lassen.";
            return;
        }
        var gesehen = new HashSet<string>(StringComparer.Ordinal) { vorhanden.Nummer };
        for (var naechster = nachfolger; naechster is not null;)
        {
            if (!gesehen.Add(naechster))
            {
                fehler[Feld] = nachfolger == vorhanden.Nummer ? "Ein Artikel kann sich nicht selbst ersetzen." : $"Artikel {nachfolger} wird selbst durch {vorhanden.Nummer} ersetzt; der Verweis liefe im Kreis.";
                return;
            }
            var nummer = naechster;
            var ziel = await db.Artikel.AsNoTracking().Where(a => a.Nummer == nummer).Select(a => new { a.Status, a.ErsetztDurch }).FirstOrDefaultAsync(ct);
            if (nummer == nachfolger && ziel?.Status != nameof(Artikelstatus.Freigegeben))
            {
                fehler[Feld] = ziel is null ? $"Den Artikel {nachfolger} gibt es für diesen Mandanten nicht." : $"Artikel {nachfolger} ist nicht freigegeben.";
                return;
            }
            naechster = ziel?.ErsetztDurch;
        }
    }

    /// <summary>Was Chargen und Standardzuschnitte des Artikels festhalten.</summary>
    private static async Task VerwendungPruefenAsync(MaterialDbContext db, Dictionary<string, string> fehler, ArtikelEingabe e, ArtikelEintrag vorhanden, WerkstoffEintrag? werkstoff,
        Artikelumrechnungsergebnis? ergebnis, CancellationToken ct)
    {
        // Mit Chargen sind Basiseinheit, Oberfläche und Rezyklat-Kennzeichen fest, soweit gespeicherte Chargen sonst nicht mehr passten.
        if (await db.Chargen.AnyAsync(c => c.ArtikelId == vorhanden.Id, ct))
        {
            if (ergebnis is not null && ergebnis.Umrechnung.Basiseinheit != vorhanden.Basiseinheit)
            {
                fehler["basiseinheit"] = $"Der Artikel hat schon Chargen; die Basiseinheit {Einheiten.Anzeige(vorhanden.Basiseinheit)} lässt sich nicht mehr ändern.";
            }
            if (vorhanden.Oberflaeche is not null && e.Oberflaeche?.ToString() != vorhanden.Oberflaeche)
            {
                fehler.TryAdd("oberflaeche", "Der Artikel hat schon Chargen; die andere Oberfläche ist ein eigener Artikel.");
            }
            if (e.Rezyklat == Rezyklatart.Neuware && vorhanden.Rezyklat != nameof(Rezyklatart.Neuware)
                && await db.Chargen.Where(c => c.ArtikelId == vorhanden.Id && c.RezyklatAnteilProzent > 0m).Select(c => c.Nummer).FirstOrDefaultAsync(ct) is { } mitRezyklat)
            {
                fehler.TryAdd("rezyklat", $"Charge {mitRezyklat} enthält Regenerat; der Artikel kann nicht Neuware werden.");
            }
        }
        // Standardzuschnitte tragen eine Kopie dieser Werte: sie dürfen sich an der Platte nicht still ändern.
        if (await db.Artikel.AsNoTracking().Where(a => a.AusgangsartikelId == vorhanden.Id).OrderBy(a => a.Nummer).Select(a => a.Nummer).FirstOrDefaultAsync(ct) is not { } zuschnitt)
        {
            return;
        }
        (string Feld, bool Gleich)[] fest =
        [
            ("werkstoff", werkstoff?.Id == vorhanden.WerkstoffId),
            ("form", e.Form?.ToString() == vorhanden.Form),
            ("mass1", e.Mass1 == vorhanden.Mass1),
            ("dichteGcm3", e.DichteGcm3 == vorhanden.DichteGcm3),
            ("sorte", Leer(e.Sorte) == vorhanden.Sorte),
            ("farbe", Leer(e.Farbe) == vorhanden.Farbe),
            ("rezyklat", e.Rezyklat?.ToString() == vorhanden.Rezyklat),
            ("oberflaeche", e.Oberflaeche?.ToString() == vorhanden.Oberflaeche),
        ];
        foreach (var (feld, _) in fest.Where(f => !f.Gleich))
        {
            fehler.TryAdd(feld, $"Standardzuschnitt {zuschnitt} wird aus dieser Platte gesägt und trägt denselben Wert; für eine andere Ausführung einen neuen Artikel anlegen.");
        }
    }

    /// <summary>Verwendung in Standardzuschnitten und Belegen anderer Module als Satz; null, wenn der Artikel frei ist.</summary>
    /// <param name="auchAbgeschlossene">Zum Löschen zählt jeder Beleg, zum Archivieren nur ein offener.</param>
    internal static async Task<string?> BelegeAsync(MaterialDbContext db, IEnumerable<IArtikelverwendung> verwendung, ArtikelEintrag a, bool auchAbgeschlossene, CancellationToken ct)
    {
        var wo = await db.Artikel.AsNoTracking().Where(x => x.AusgangsartikelId == a.Id).OrderBy(x => x.Nummer).Select(x => "Standardzuschnitt " + x.Nummer).ToListAsync(ct);
        foreach (var v in verwendung)
        {
            if ((auchAbgeschlossene ? await v.BelegeAsync([a.Nummer], ct) : await v.VerwendungAsync([a.Nummer], ct)).TryGetValue(a.Nummer, out var belege))
            {
                wo.AddRange(belege);
            }
        }
        return wo.Count == 0 ? null : $"Artikel {a.Nummer} wird verwendet in {string.Join(", ", wo.Take(5))}{(wo.Count > 5 ? " …" : "")}";
    }
}
