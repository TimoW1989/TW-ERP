using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Material.Domain;

/// <summary>Packmittel aus der Umrechnung des Artikels: 1 Sack = 25 kg.</summary>
public sealed record Gebindeangabe(string Bezeichnung, decimal Inhalt, string Einheit);

/// <summary>Was der Artikel (oder das Material ohne Artikel) zu den Angaben beiträgt. Reine Werte, damit die Regeln ohne Datenbank prüfbar sind.</summary>
/// <param name="Nummer">Artikelnummer; null ohne Artikel.</param>
/// <param name="Werkstoffname">Üblicher Name nach <see cref="Artikelbezeichnung.Werkstoffname"/>; null = nicht zugeordnet.</param>
/// <param name="Werkstoffnamen">Alle Namen des Werkstoffs für den Vergleich mit dem Text der Zeichnung.</param>
/// <param name="Eigentuemer">Partnernummer des Kunden, dem das Zeichnungsteil gehört; sie entscheidet nur über die Kunden-Sachnummer.</param>
public sealed record Belegartikel(string? Nummer, string? Vorlage)
{
    public Werkstoffart? Werkstoffart { get; init; }

    /// <summary>Zuletzt angelegter Index in Arbeit, solange kein Index freigegeben ist; sonst null. Dann fehlt keine Angabe, sondern die Freigabe.</summary>
    public string? IndexInArbeit { get; init; }

    public string? Werkstoffname { get; init; }

    public string? Werkstoffnummer { get; init; }

    public IReadOnlyList<string?> Werkstoffnamen { get; init; } = [];

    public string? WerkstoffText { get; init; }

    public string? OberflaecheText { get; init; }

    public string? Zustand { get; init; }

    public string? Sorte { get; init; }

    public string? Farbe { get; init; }

    /// <summary>null = nicht bekannt; dann fehlt die Angabe, statt Neuware zu behaupten.</summary>
    public Rezyklatart? Rezyklat { get; init; } = Rezyklatart.Neuware;

    public Oberflaeche? Oberflaeche { get; init; }

    public string? Ausfuehrung { get; init; }

    public string? Beschichtung { get; init; }

    public string? Farbton { get; init; }

    public Glanzgrad? Glanzgrad { get; init; }

    public string? Norm { get; init; }

    public string? Hersteller { get; init; }

    public string? HerstellerTeilenummer { get; init; }

    public string? Zeichnungsnummer { get; init; }

    public string? KundenSachnummer { get; init; }

    public string? Eigentuemer { get; init; }

    /// <summary>Plattenartikel eines Standardzuschnitts; dort stehen Material und Oberfläche.</summary>
    public string? Ausgangsartikel { get; init; }

    public Halbzeugform Form { get; init; } = Halbzeugform.Teil;

    public Masse Masse { get; init; } = new();

    public decimal? Endstaerke { get; init; }

    public decimal? DickentoleranzMm { get; init; }

    /// <summary>Vorgaben des Mandanten; gelten für Kunststoffplatten und Zuschnitte daraus, wenn weder Position noch Artikel eine Toleranz nennt.</summary>
    public Toleranzvorgaben? Toleranzvorgaben { get; init; }

    public Kantenausfuehrung? Kanten { get; init; }

    public decimal DichteGcm3 { get; init; }

    public Artikelumrechnung? Umrechnung { get; init; }

    public bool Chargenpflichtig { get; init; }

    public Gebindeangabe? Gebinde { get; init; }
}

/// <summary>
/// Setzt die Angaben einer Position zusammen: Katalog und Regeln (<see cref="Belegkatalog"/>) auf Artikel und Position angewandt, dazu die höchstens drei Zeilen
/// und was fehlt. Gerechnet wird ungerundet; gerundet wird nur im Text (F7–F9).
/// </summary>
public static class Belegangaben
{
    /// <summary>So viele Chargen stehen in der Zeile; mehr gehören in die Anlage.</summary>
    public const int ChargenInZeile = 4;

    /// <summary>Vorlage, deren Regeln gelten: Mit Zuschnittmaßen ist jede Platte ein Zuschnitt; ältere Artikel ohne Vorlage folgen ihrer Art.</summary>
    public static string? Vorlage(Positionsanfrage p, string? amArtikel, Artikelart? art, Halbzeugform form)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.Zuschnitt is not null ? Belegkatalog.Zuschnittvorlage
            : amArtikel is not null ? amArtikel
            : art is null ? Artikelvorlagen.Finde(p.Vorlage)?.Kennung
            : Artikelvorlagen.AusBestand(art.Value, form, Rezyklatart.Neuware) ?? art switch
            {
                Artikelart.Standardzuschnitt => Belegkatalog.Zuschnittvorlage,
                Artikelart.Fertigteil => "fertigteil-sonstig",
                Artikelart.Baugruppe => "montagebaugruppe",
                Artikelart.Handelsware => "handelsware",
                Artikelart.Dienstleistung => "nebenleistung",
                _ => null,
            };
    }

    /// <summary>„Platte PE 1000 natur REIN 20 mm“ heißt beim Kunden „Platte PE 1000 natur 20 mm“; dass es Neuware ist, steht darunter.</summary>
    private static string? Titel(string? bezeichnung, string? sorte) => bezeichnung is null || !Sortenregeln.Gleich(sorte, Hauswort) ? bezeichnung
        : string.Join(' ', bezeichnung.Split(' ').Where(w => w != Hauswort)) is { Length: > 0 } ohne ? ohne : bezeichnung;

    /// <summary>Sortenname für Neuware, den nur der Betrieb kennt.</summary>
    private const string Hauswort = "REIN";

    public static Positionsangaben Erzeugen(Positionsanfrage p, Belegartikel a, IReadOnlyList<Belegregel> regeln, string katalogstand)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(regeln);
        var quelle = new Quelle(p, a, regeln);
        List<Artikelangabe> angaben = [];
        List<FehlendePositionsangabe> fehlend = [];
        foreach (var regel in regeln)
        {
            var stufe = regel.Stufe(p.Zweck);
            var angabe = Belegkatalog.Finde(regel.Angabe);
            if (angabe is null || stufe is Angabenstufe.Entfaellt or Angabenstufe.Intern || angabe.Quelle == Angabenquelle.Betriebsintern || !quelle.Betrifft(angabe.Kennung))
            {
                continue;
            }
            var (text, grund) = quelle.Text(angabe.Kennung);
            if (text is not null)
            {
                angaben.Add(new(angabe.Kennung, p.Englisch ? angabe.BeschriftungEn : angabe.Beschriftung, text, stufe, angabe.Zeile, angabe.Anschluss));
            }
            if (grund is not null || (text is null && (stufe == Angabenstufe.Pflicht || (stufe == Angabenstufe.Bedingt && quelle.Bedingung(angabe.Kennung)))))
            {
                fehlend.Add(Fehlt(angabe, grund, a));
            }
        }
        return new(angaben, Zeilen(angaben, p.Bezeichnung), fehlend, [.. quelle.Unuebersetzt.Distinct(StringComparer.Ordinal)], katalogstand) { Dickenvorgabe = quelle.OhneVereinbarung, Titel = Titel(p.Bezeichnung, a.Sorte) };
    }

    /// <summary>
    /// Zeilen in der Reihenfolge der Angaben, je Zeile getrennt mit „ · “. Form und Querschnitt entfallen, wenn sie wörtlich in der Bezeichnung stehen; jede andere
    /// Angabe wird gedruckt.
    /// </summary>
    public static IReadOnlyList<string> Zeilen(IReadOnlyList<Artikelangabe> angaben, string? bezeichnung = null)
    {
        ArgumentNullException.ThrowIfNull(angaben);
        List<string> zeilen = [];
        for (var zeile = 1; zeile <= 3; zeile++)
        {
            var text = "";
            foreach (var a in angaben.Where(a => a.Zeile == zeile && !Doppelt(a, bezeichnung)))
            {
                text += text.Length == 0 ? a.Text : (a.Anschluss ? " " : " · ") + a.Text;
            }
            if (text.Length > 0)
            {
                zeilen.Add(text);
            }
        }
        return zeilen;
    }

    /// <summary>Ganze Gebinde und was lose bleibt; angefangene werden nie stillschweigend aufgerundet.</summary>
    public static (decimal Anzahl, decimal Lose) Gebinde(decimal menge, decimal inhalt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inhalt);
        var anzahl = Math.Floor(menge / inhalt);
        return (anzahl, menge - (anzahl * inhalt));
    }

    private static bool Doppelt(Artikelangabe a, string? bezeichnung) =>
        a.Kennung == "form" && bezeichnung is not null && bezeichnung.Contains(a.Text, StringComparison.OrdinalIgnoreCase);

    private static FehlendePositionsangabe Fehlt(Belegangabe angabe, string? grund, Belegartikel a)
    {
        if (angabe.Kennung == "zeichnung" && a.IndexInArbeit is { } index)
        {
            return new(angabe.Kennung, $"{angabe.Beschriftung} (Index {index} ist in Arbeit, die Arbeitsvorbereitung muss ihn freigeben)", null, a.Nummer);
        }
        // Material und Oberfläche eines Standardzuschnitts pflegt man an seiner Platte.
        var anPlatte = angabe.Kennung is "werkstoff" or "farbe" or "rezyklat" or "plattenoberflaeche" ? a.Ausgangsartikel : null;
        var artikel = angabe.Quelle is Angabenquelle.Artikel or Angabenquelle.Gerechnet ? anPlatte ?? a.Nummer : null;
        var feld = angabe.Kennung switch
        {
            "plattenoberflaeche" when a.Form == Halbzeugform.Blech => "ausfuehrung",
            "beschichtung" or "werkstoff" => angabe.Kennung,
            _ => angabe.Feld,
        };
        return new(angabe.Kennung, grund ?? angabe.Beschriftung, artikel is null || feld is null ? null : $"#/t/MM02?artikel={Uri.EscapeDataString(artikel)}&feld={feld}", artikel);
    }

    /// <summary>Texte einer Position; je Aufruf von <see cref="Erzeugen"/> eine.</summary>
    private sealed class Quelle(Positionsanfrage p, Belegartikel a, IReadOnlyList<Belegregel> regeln)
    {
        private readonly bool en = p.Englisch;
        private readonly Positionszuschnitt? z = p.Zuschnitt;

        public List<string> Unuebersetzt { get; } = [];

        private bool Kunststoff => a.Werkstoffart == Domain.Werkstoffart.Kunststoff;

        private string? Werkstofftextangabe => Leer(p.WerkstoffText) ?? Leer(a.WerkstoffText);

        private decimal? Dicke => z is not null ? z.DickeMm ?? a.Masse.Mass1 : a.Endstaerke ?? a.Masse.Mass1;

        private Toleranzvorgaben? Vorgaben => a.Form == Halbzeugform.Platte && Kunststoff ? a.Toleranzvorgaben : null;

        /// <summary>Was dünner ist als seine Platte, ist gehobelt, gleich was an der Platte steht.</summary>
        private Dickentoleranz? Dickenvorgabe => Vorgaben is not { } v || (Dicke < a.Masse.Mass1 ? Domain.Oberflaeche.Gehobelt : a.Oberflaeche) is not { } o ? null
            : o == Domain.Oberflaeche.Gehobelt && GanzePlatte ? (Dicke is { } d ? v.Platte.Zu(d) : null) : v.Dicke(o);

        private bool GanzePlatte => z is null && a.Vorlage != Belegkatalog.Zuschnittvorlage;

        /// <summary>Was gilt, wenn die Position keine eigene Dickentoleranz nennt.</summary>
        public Dickentoleranz? OhneVereinbarung => Dickentoleranz.Aus(a.DickentoleranzMm, null) ?? Dickenvorgabe;

        private decimal? Laenge => z?.LaengeMm ?? a.Masse.Laenge;

        private decimal? Breite => z?.BreiteMm ?? a.Masse.Breite;

        private decimal? Stueckzahl => p.Stueckzahl ?? (p.Einheit is "STK" ? p.Menge : null);

        /// <summary>
        /// Farbe und Neuware gibt es nur bei Kunststoff und bei Rohstoffen. Beim Zuschnitt nach Maß ist der Artikel unsere Platte; eine eigene Nummer hat nur der
        /// Standardzuschnitt.
        /// </summary>
        public bool Betrifft(string kennung) => kennung switch
        {
            "farbe" or "rezyklat" => Kunststoff || a.Vorlage is "granulat" or "masterbatch" or "eigenmischung" or Artikelvorlagen.Mahlgut,
            "artikelnummer" => z is null || a.Ausgangsartikel is not null,
            Belegkatalog.Plattennummer => z is not null,
            _ => true,
        };

        public bool Bedingung(string kennung) => kennung switch
        {
            "charge" => a.Chargenpflichtig,
            "flaeche" => p.Preiseinheit == "M2",
            "gewicht" => p.Preiseinheit == "KG",
            "bezugsteil" or "umfang" => true,
            _ => false,
        };

        /// <returns>Gedruckter Text und, wenn er so nicht genügt, der Klartext dazu.</returns>
        public (string? Text, string? Grund) Text(string kennung) => kennung switch
        {
            "werkstoff" => Werkstoff(),
            "charge" => Charge(),
            _ => (Einfach(kennung), null),
        };

        private string? Einfach(string kennung) => kennung switch
        {
            "bezugsteil" => Leer(p.Bezugsteil) is { } teil ? $"{(en ? "For" : "Zu")} {teil}" : null,
            "umfang" => Leer(p.Umfang),
            "zustand" => Zustand(),
            "farbe" => Farbe(),
            "farbton" => Leer(a.Farbe) is { } ton ? $"{(en ? "Colour" : "Farbton")} {T(ton)}" : null,
            "rezyklat" => a.Rezyklat switch
            {
                null => null,
                Rezyklatart.Neuware => en ? "virgin grade" : "Neuware",
                Rezyklatart.Rezyklat => en ? "recycled material" : "Regenerat",
                _ => en ? "regrind, 100 % recycled" : "Mahlgut, 100 % Regenerat",
            },
            "glanzgrad" => a.Glanzgrad is { } g ? Belegworte.Glanzgrad(g, en) : null,
            "plattenoberflaeche" => a.Form == Halbzeugform.Blech ? T(a.Ausfuehrung) : a.Oberflaeche switch
            {
                Domain.Oberflaeche.Gehobelt => en ? "planed on both sides" : "beidseitig gehobelt",
                Domain.Oberflaeche.Pressblank => en ? "as pressed" : "pressblank",
                _ => null,
            },
            "norm" => Leer(a.Norm) ?? (a.Vorlage == "handelsware" ? Herstellertyp() : null),
            "ausfuehrung" => T(a.Ausfuehrung),
            "beschichtung" => Beschichtung(),
            // Bei Handelsware ohne Norm steht der Hersteller schon an ihrer Stelle.
            "herstellertyp" => a.Vorlage == "handelsware" && Leer(a.Norm) is null ? null : Herstellertyp(),
            "zeichnung" => Zeichnung(),
            "form" => Form(),
            "masse" => Masse(),
            "dickentoleranz" => (z?.Dickentoleranz ?? p.Dickentoleranz ?? OhneVereinbarung) is { } t ? Toleranzvorgaben.Text(t, en) : null,
            "laenge" => Laenge is { } l ? $"{(en ? "Length" : "Länge")} {Belegworte.Zahl(l, en, "#,##0.###")} mm" : null,
            "kanten" => Kanten(),
            "stueckzahl" => Stueckzahl is { } n ? $"{Belegworte.Zahl(n, en, "#,##0.###")} {Stk}" : p.Einheit is "STK" ? Stk : null,
            "kundenSachnummer" => Sachnummer() is { } s ? $"{(en ? "Your part no." : "Ihre Sachnummer")} {s}" : null,
            "kundenbestellung" => Leer(p.Kundenbestellung) is { } b ? $"{(en ? "Your order" : "Ihre Bestellung")} {b}" : null,
            "flaeche" => Flaeche(),
            "gewicht" => Gewicht(),
            "gebinde" => Gebinde(),
            "zeugnis" => T(p.Zeugnis),
            "artikelnummer" => a.Nummer is { } nummer ? $"{(en ? "Art. no." : "Art.-Nr.")} {nummer}" : null,
            Belegkatalog.Plattennummer => (a.Ausgangsartikel ?? a.Nummer) is { } platte ? $"{(en ? "from sheet" : "aus Platte")} {platte}" : null,
            _ => null,
        };

        private string Stk => en ? "pcs" : "Stk";

        private string JeStk => en ? "/pc" : "/Stk";

        private string Gesamt => en ? "total" : "gesamt";

        private (string? Text, string? Grund) Werkstoff()
        {
            var text = Werkstofftextangabe;
            var nurText = text is not null && (a.Werkstoffname is null || Werkstofftext.Zustand(text, a.Werkstoffnamen) is null);
            if (nurText && (a.Werkstoffname is null || p.Zweck is Belegzweck.Angebot or Belegzweck.Lieferantenanfrage))
            {
                // Entschieden 23.12.2026: Der Text genügt bis zum Angebot; danach muss der Werkstoff zugeordnet sein.
                var genuegt = p.Zweck is Belegzweck.Angebot or Belegzweck.Lieferantenanfrage || regeln.First(r => r.Angabe == "werkstoff").Stufe(p.Zweck) != Angabenstufe.Pflicht;
                return ($"{(en ? "Material as per drawing" : "Werkstoff laut Zeichnung")}: {text}", genuegt ? null : $"Werkstoff aus dem Stamm (auf der Zeichnung steht „{text}“)");
            }
            if (a.Werkstoffname is not { } name)
            {
                return (null, null);
            }
            if (!Kunststoff)
            {
                return (a.Werkstoffnummer is not { } nummer || name.Contains(nummer, StringComparison.OrdinalIgnoreCase) || Name(a.Werkstoffart) ? name : $"{name} ({nummer})", null);
            }
            if (regeln.Any(r => r.Angabe == "farbe"))
            {
                return (name, null);
            }
            var zusatz = Farbe();
            var ganz = zusatz is null && text is not null ? text : string.Join(' ', new[] { name, zusatz }.OfType<string>());
            return (a.Rezyklat is null or Rezyklatart.Neuware || regeln.Any(r => r.Angabe == "rezyklat") ? ganz : $"{ganz} ({(en ? "recycled" : "Regenerat")})", null);
        }

        /// <summary>Edelstahl und Aluminium heißen schon nach ihrer Nummer.</summary>
        private static bool Name(Werkstoffart? art) => art is Domain.Werkstoffart.Edelstahl or Domain.Werkstoffart.Aluminium;

        private string? Zustand() => Kunststoff || a.Werkstoffname is null ? null : Leer(a.Zustand) ?? Zeichnungstext.Zustand(Werkstofftextangabe, a.Werkstoffnamen);

        /// <summary>Farbe und Sorte ohne Doppelung. Für Neuware steht kein Hauswort; das sagt schon die nächste Angabe.</summary>
        private string? Farbe()
        {
            var (farbe, sorte) = (Leer(a.Farbe), Sortenregeln.Gleich(a.Sorte, Hauswort) ? null : Leer(a.Sorte));
            var doppelt = farbe is not null && sorte is not null && Sortenregeln.Schluessel(sorte).Contains(Sortenregeln.Schluessel(farbe), StringComparison.Ordinal);
            var name = farbe is null ? sorte : sorte is null || (doppelt && Sortenregeln.Gleich(sorte, farbe)) ? farbe : doppelt ? sorte : $"{farbe} {sorte}";
            return T(name);
        }

        private string? Beschichtung()
        {
            var art = T(a.Beschichtung);
            var ton = Leer(a.Farbton) is { } f ? T(f) : null;
            if (art is null && ton is null && a.Glanzgrad is null)
            {
                return T(Leer(p.OberflaecheText) ?? a.OberflaecheText);
            }
            var name = string.Join(' ', new[] { art, ton }.OfType<string>());
            var grad = a.Glanzgrad is { } g ? Belegworte.Glanzgrad(g, en) : null;
            return string.Join(", ", new[] { name.Length == 0 ? null : name, grad }.OfType<string>());
        }

        private string? Herstellertyp()
        {
            var (hersteller, typ) = (Leer(a.Hersteller), Leer(a.HerstellerTeilenummer));
            return typ is null ? null : hersteller is null ? $"{(en ? "Type" : "Typ")} {typ}" : $"{(en ? "Manufacturer" : "Hersteller")} {hersteller}, {(en ? "type" : "Typ")} {typ}";
        }

        private string? Zeichnung()
        {
            var nummer = Leer(p.Zeichnungsnummer) ?? Leer(a.Zeichnungsnummer);
            // Ohne Index ist unklar, welcher Stand gilt (F5): Dann zählt die Angabe als fehlend.
            return nummer is null || Leer(p.Index) is not { } index || Zeichnungsindex.IstOhne(index) ? null : $"{(en ? "Drawing" : "Zeichnung")} {nummer}, {(en ? "revision" : "Index")} {index}";
        }

        private string? Form()
        {
            var m = a.Masse;
            return a.Form switch
            {
                Halbzeugform.StangeRund when m.Mass1 is { } d => $"Ø {Z(d)}",
                Halbzeugform.StangeSechskant when m.Mass1 is { } sw => $"{(en ? "AF" : "SW")} {Z(sw)}",
                Halbzeugform.StangeVierkant when m.Mass1 is { } b => $"{Z(b)} × {Z(m.Mass2 ?? b)}",
                Halbzeugform.Flach when m is { Mass1: { } b, Mass2: { } h } => $"{Z(b)} × {Z(h)}",
                Halbzeugform.Rohr when m is { Mass1: { } d, Mass2: { } s } => $"Ø {Z(d)} × {Z(s)}",
                Halbzeugform.RohrRechteck when m is { Mass1: { } b, Mass2: { } h, Mass3: { } s } => $"{Z(b)} × {Z(h)} × {Z(s)}",
                // Der Querschnitt eines Profils steht auf seiner Zeichnung.
                Halbzeugform.Profil => en ? "Section" : "Profil",
                _ => null,
            };
        }

        /// <summary>Länge × Breite × Dicke, die Dicke als Endstärke (entschieden 23.12.2026).</summary>
        private string? Masse()
        {
            if (Laenge is not { } l || Breite is not { } b || Dicke is not { } d)
            {
                return null;
            }
            // Ganze Platten haben ihr Format, nur Zuschnitte werden auf Länge und Breite gesägt.
            var toleranz = z?.MasstoleranzMm is { } t ? $"± {Z(t)}" : a.Vorlage == Belegkatalog.Zuschnittvorlage ? Vorgaben?.LaengeBreite : null;
            return toleranz is null ? $"{Z(l)} × {Z(b)} × {Z(d)} mm" : $"{Z(l)} × {Z(b)} ({toleranz}) × {Z(d)} mm";
        }

        private string Kanten()
        {
            var art = Enum.TryParse<Kantenausfuehrung>(z?.Kanten, out var k) ? k : a.Kanten ?? Kantenausfuehrung.Saegerau;
            return art switch
            {
                Kantenausfuehrung.Gefast => en ? "edges chamfered" : "Kanten gefast",
                Kantenausfuehrung.Gehobelt => en ? "edges planed" : "Kanten gehobelt",
                _ => en ? "edges as sawn" : "Kanten sägerau",
            };
        }

        private string? Sachnummer() => Leer(p.KundenSachnummer) ?? (a.Eigentuemer is not null && a.Eigentuemer == p.Partner ? Leer(a.KundenSachnummer) : null);

        private string? Flaeche()
        {
            if (Laenge is not { } l || Breite is not { } b)
            {
                return null;
            }
            var je = l * b / 1_000_000m;
            string M2(decimal wert, int stellen = 2) => Belegworte.Zahl(wert, en, je < 0.1m ? "#,##0.0000" : stellen == 3 ? "#,##0.000" : "#,##0.00") + " m²";
            var genau = M2(je, Belegworte.Stellen(je, Stueckzahl));
            // Zählt die Position in m², steht die Gesamtfläche schon in der Mengenspalte; beim Zuschnitt mit Stückpreis genügt die Fläche je Stück.
            return Stueckzahl is { } n && n != 1m && p.Einheit is not "M2" && (z is null || p.Preiseinheit is "M2") ? $"{genau}{JeStk}, {Gesamt} {M2(n * je)}" : $"{genau}{JeStk}";
        }

        /// <summary>Gewicht je Stück bzw. je m und gesamt; gesamt aus dem ungerundeten Stückgewicht, dieses mit so vielen Stellen, dass es dazu passt.</summary>
        private string? Gewicht()
        {
            string Kg(decimal wert, decimal? anzahl = null) => Belegworte.Gewicht(wert, en, Belegworte.Stellen(wert, anzahl)) + " kg";
            if (z is not null || a.Form is not (Halbzeugform.Granulat or Halbzeugform.Pulver))
            {
                if (z is null && p.Einheit == "M" && Je("M") is { } jeMeter)
                {
                    return p.Menge is { } m ? $"{Kg(jeMeter)}/m, {Gesamt} {Kg(m * jeMeter)}" : $"{Kg(jeMeter)}/m";
                }
                if (JeStueck() is { } je)
                {
                    return Stueckzahl is { } n && n != 1m ? $"{Kg(je, n)}{JeStk}, {Gesamt} {Kg(n * je)}" : $"{Kg(je)}{JeStk}";
                }
                if (z is null && Je("M") is { } meter)
                {
                    return $"{Kg(meter)}/m";
                }
            }
            return p.Einheit == "KG" && p.Menge is { } kg ? $"{Gesamt} {Kg(kg)}" : null;
        }

        private decimal? JeStueck() => z is null ? Je("STK") ?? p.GewichtKg
            : a.DichteGcm3 > 0m && Dicke is { } d ? Halbzeuggeometrie.KgJeStueck(z.LaengeMm, z.BreiteMm, d, a.DichteGcm3) : null;

        private decimal? Je(string einheit) =>
            a.Umrechnung is { } u && Umrechner.Umrechnen(new Menge(1m, einheit), "KG", u) is { Ok: true, Wert.Wert: > 0m and var kg } ? kg : null;

        private string? Gebinde()
        {
            if (a.Gebinde is not { Inhalt: > 0m } g)
            {
                return null;
            }
            var (zu, wort, einheit) = (en ? "of" : "zu", en ? "Packaging" : "Gebinde", Einheiten.Anzeige(g.Einheit));
            string M(decimal wert) => $"{Belegworte.Zahl(wert, en, "#,##0.###")} {einheit}";
            if (p.Menge is not { } menge || Umrechner.Umrechnen(new Menge(menge, p.Einheit ?? g.Einheit), g.Einheit, a.Umrechnung) is not { Ok: true } inBasis)
            {
                return $"{wort}: {g.Bezeichnung} {zu} {M(g.Inhalt)}";
            }
            var (anzahl, rest) = Belegangaben.Gebinde(inBasis.Wert.Wert, g.Inhalt);
            var lose = rest == 0m ? "" : $"{(en ? " and" : " und")} {M(rest)} {(en ? "loose" : "lose")}";
            return $"{wort}: {Belegworte.Zahl(anzahl, en, "#,##0")} {g.Bezeichnung} {zu} {M(g.Inhalt)}{lose}";
        }

        private (string? Text, string? Grund) Charge()
        {
            if (p.Chargen.Count == 0)
            {
                return (null, null);
            }
            var grund = p.Menge is { } menge && p.Chargen.Sum(c => c.Menge) != menge
                ? $"Die Teilmengen der Chargen ergeben {Belegworte.Zahl(p.Chargen.Sum(c => c.Menge), false)} statt {Belegworte.Zahl(menge, false)}" : null;
            if (p.Chargen.Count > ChargenInZeile)
            {
                return (en ? "Batches see annex" : "Chargen siehe Anlage", grund);
            }
            var einheit = p.Einheit is null ? "" : " " + (p.Einheit == "STK" ? Stk : Einheiten.Anzeige(p.Einheit));
            return (p.Chargen is [var eine] ? $"{(en ? "Batch" : "Charge")} {eine.Nummer}"
                : $"{(en ? "Batches" : "Chargen")} {string.Join(", ", p.Chargen.Select(c => $"{c.Nummer} ({Belegworte.Zahl(c.Menge, en)}{einheit})"))}", grund);
        }

        private string Z(decimal wert) => Belegworte.Zahl(wert, en);

        /// <summary>Freier Text; auf Englisch nur, wenn jedes Wort bekannt ist, sonst deutsch und gemeldet.</summary>
        private string? T(string? text)
        {
            if (Leer(text) is not { } t || !en)
            {
                return Leer(text);
            }
            if (Belegworte.Englisch(t) is { } englisch)
            {
                return englisch;
            }
            Unuebersetzt.Add(t);
            return t;
        }

        private static string? Leer(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}
