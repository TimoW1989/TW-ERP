using System.Globalization;
using TwErp.Kalkulation.Domain.Baugruppen;
using TwErp.Kernel.Mengen;

namespace TwErp.Kalkulation.Domain;

/// <summary>
/// Rechenkern der Kalkulation, Regelwerk 2 (Konzept Kalkulation-Ausbau 3.2–3.6): reine Funktion
/// <c>Berechne(Mengengerüst, Schema, Sätze) → Ergebnis</c>. Alle Beträge sind <c>decimal</c>, je Los bzw. je Staffelmenge
/// und ungerundet (F8, R1); gerundet wird nur die Anzeige jeder Zeile und der Belegwert (Preis je Preiseinheit, R2–R4).
/// Zuschläge rechnen auf die ungerundete Basis, Summen addieren ungerundete Zeilen.
/// </summary>
public static class Rechenkern
{
    /// <summary>Version der Rechenregeln; steht in jedem Ergebnis und Schnappschuss (Regelwerk 1 = <see cref="Regelwerk1"/>).</summary>
    public const int Regelwerk = 2;

    /// <summary>Kennung der Ergebniszeile mit den Unterteilen einer Baugruppe; keine Zeile des Schemas.</summary>
    public const string UnterteileZeile = "UT";

    /// <summary>Zulässige Preiseinheiten in Stück (R3).</summary>
    public static IReadOnlyList<int> Preiseinheiten { get; } = [1, 10, 100, 1000];

    /// <summary>Wertgrenzen der Eingaben; innerhalb rechnet der Kern ohne Überlauf (auch Generatoren der Eigenschaftstests halten sie ein).</summary>
    public static class Grenzen
    {
        public const int Menge = 10_000_000;
        public const decimal Betrag = 1_000_000_000m;
        public const decimal ZeitMin = 1_000_000m;
        public const decimal SatzEuro = 100_000m;
        public const decimal Prozent = 1_000m;
        public const decimal Bedienanteil = 10m;
        public const decimal GewichtOderFlaeche = 100_000m;
        public const int Einstellteile = 1_000_000;
    }

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Eine Staffelmenge = ein Fertigungslos; ohne Schema rechnet <see cref="Standardschema.Vorlage"/> (STANDARD 1).</summary>
    public static Kalkulationsergebnis Berechne(Kalkulationsauftrag auftrag, Kalkulationsschema? schema = null) =>
        Berechne(auftrag, auftrag?.Losgroesse ?? 0, auftrag?.Losgroesse ?? 0, schema);

    /// <summary>Staffelmenge <paramref name="menge"/>, gefertigt in Losen zu <paramref name="fertigungslos"/> Stück (das letzte kann kleiner sein).</summary>
    public static Kalkulationsergebnis Berechne(Kalkulationsauftrag auftrag, int menge, int fertigungslos, Kalkulationsschema? schema = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        if (Baugruppenregeln.Pruefe(auftrag) is { } baum)
        {
            throw new ArgumentException(baum, nameof(auftrag));
        }
        return Knoten(auftrag, menge, fertigungslos, schema ?? Standardschema.Vorlage, wurzel: true);
    }

    /// <summary>Unterteil einer Baugruppe; der Baum ist schon geprüft.</summary>
    internal static Kalkulationsergebnis BerechneTeil(Kalkulationsauftrag auftrag, int menge, int fertigungslos, Kalkulationsschema schema) =>
        Knoten(auftrag, menge, fertigungslos, schema, wurzel: false);

    private static Kalkulationsergebnis Knoten(Kalkulationsauftrag auftrag, int menge, int fertigungslos, Kalkulationsschema schema, bool wurzel)
    {
        Pruefe(auftrag, menge, fertigungslos);
        var saetze = Saetze(auftrag, schema);
        try
        {
            return Rechne(auftrag, menge, fertigungslos, schema, saetze, wurzel);
        }
        catch (OverflowException)
        {
            throw new ArgumentException("Die Werte sind zu groß zum Rechnen.", nameof(auftrag));
        }
    }

    /// <summary>Staffelpreise: je Menge ein Los, aufsteigend und ohne Dubletten.</summary>
    public static IReadOnlyList<Staffelstufe> Staffel(Kalkulationsauftrag auftrag, IEnumerable<int> mengen, Kalkulationsschema? schema = null)
    {
        ArgumentNullException.ThrowIfNull(mengen);
        return [.. mengen.Distinct().Order().Select(m =>
        {
            var e = Berechne(auftrag, m, m, schema);
            var fremd = e.Arbeitsgaenge.Sum(a => a.Fremdkosten);
            return new Staffelstufe(m, e.Herstellkosten, fremd, e.Preiseinheit, e.PreisJePreiseinheit, e.Positionswert, e.VerkaufspreisExakt, Cent(e.Selbstkosten * e.Preiseinheit / m));
        })];
    }

    /// <summary>
    /// Wirksamer Satz je Schemazeile mit Satz: Übersteuerung der Kalkulation oder Satzvorgabe des Schemas. Übersteuert
    /// werden darf nur eine Zeile, die das Schema als übersteuerbar kennzeichnet, und nur in den Wertgrenzen.
    /// </summary>
    public static IReadOnlyDictionary<string, (decimal Wert, Satzherkunft Herkunft)> Saetze(Kalkulationsauftrag auftrag, Kalkulationsschema schema)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(schema);
        if (Schemapruefung.Pruefe(schema) is [var erster, ..])
        {
            throw new ArgumentException($"Schema {schema.Bezug} ist ungültig: {erster.Meldung}", nameof(schema));
        }
        var ergebnis = schema.Zeilen.Where(z => z.HatSatz).ToDictionary(z => z.Nummer, z => (z.Vorgabe, Satzherkunft.Schema), StringComparer.Ordinal);
        foreach (var s in auftrag.Saetze)
        {
            var zeile = schema.Zeilen.FirstOrDefault(z => z.Nummer == s?.Zeile);
            if (s is null || zeile is null || !zeile.HatSatz)
            {
                throw new ArgumentException($"Satz für Zeile {s?.Zeile}: Schema {schema.Bezug} hat keine solche Zeile mit Satz.", nameof(auftrag));
            }
            var name = $"Zeile {zeile.Nummer} {zeile.Bezeichnung}";
            if (!zeile.Uebersteuerbar)
            {
                throw new ArgumentException($"{name}: Der Satz ist im Schema nicht übersteuerbar.", nameof(auftrag));
            }
            if (zeile.Typ == Zeilentyp.ZuschlagImHundert && s.Wert is < 0 or >= 100)
            {
                throw new ArgumentException($"{name}: Der Satz muss zwischen 0 und unter 100 % liegen.", nameof(auftrag));
            }
            Bereich(s.Wert, zeile.Typ == Zeilentyp.Festbetrag ? Grenzen.Betrag : Grenzen.Prozent, zeile.Typ == Zeilentyp.Festbetrag ? $"{name}: Festbetrag" : $"{name}: Satz");
            ergebnis[zeile.Nummer] = (s.Wert, Satzherkunft.Uebersteuert);
        }
        return ergebnis;
    }

    /// <summary>Kaufmännisch auf Cent (Anzeige und Belegwert), wie überall (<see cref="Geldrundung"/>).</summary>
    public static decimal Cent(decimal betrag) => Geldrundung.Cent(betrag);

    /// <summary>Fertigungsmenge eines Loses: n + Einstellteile + ⌈n × Ausschuss %⌉.</summary>
    public static int Fertigungsmenge(int los, int einstellteile, decimal ausschussProzent) =>
        checked(los + einstellteile + (int)Math.Ceiling(los * ausschussProzent / 100m));

    /// <summary>Losgrößen einer Staffelmenge: ⌈m / n⌉ Lose, das letzte mit dem Rest.</summary>
    public static IReadOnlyList<int> Lose(int menge, int fertigungslos)
    {
        var anzahl = (menge + fertigungslos - 1) / fertigungslos;
        return [.. Enumerable.Range(0, anzahl).Select(i => i < anzahl - 1 ? fertigungslos : menge - (fertigungslos * (anzahl - 1)))];
    }

    private sealed record Kostenblock(decimal Betrag, List<string> Weg);

    private static Kalkulationsergebnis Rechne(Kalkulationsauftrag a, int m, int n, Kalkulationsschema schema, IReadOnlyDictionary<string, (decimal Wert, Satzherkunft Herkunft)> saetze, bool wurzel)
    {
        var lose = Lose(m, n);
        var nF = lose.Select(l => Fertigungsmenge(l, a.Einstellteile, a.AusschussProzent)).ToList();
        var summeNF = nF.Sum();
        var anzahlLose = lose.Count;
        var hinweise = new List<string>();

        var kosten = Enum.GetValues<Kostenart>().ToDictionary(k => k, _ => new Kostenblock(0m, []));
        void Buche(Kostenart k, decimal betrag, string? weg)
        {
            var b = kosten[k];
            kosten[k] = b with { Betrag = b.Betrag + betrag };
            if (weg is not null)
            {
                b.Weg.Add(weg);
            }
        }

        // Material je Staffelmenge: Positionen mit ganzen Zuschnitten je Los, dazu pauschal MEK je Stück × Σ nF (Preis.Je des Kerns, F7).
        var positionen = a.Materialpositionen ?? [];
        var material = positionen.Select(p => Materialrechnung.Berechne(p, nF, m)).ToList();
        foreach (var (p, b) in positionen.Zip(material))
        {
            Buche(Kostenart.Material, b.KostenJeLos, $"{b.Bezeichnung}: {b.Kostenweg}");
            if (b.AbtragMm > Materialrechnung.HinweisAbtragMm)
            {
                hinweise.Add($"Material „{b.Bezeichnung}“: Abtrag {Zahl(b.AbtragMm.Value)} mm ist groß, Pressen statt Hobeln prüfen.");
            }
            else if (b.AbtragMm is { } abtrag)
            {
                hinweise.Add($"Material „{b.Bezeichnung}“: {Zahl(p.Endstaerke!.Value)} mm aus {Zahl(p.Mass1!.Value)} mm, Abtrag {Zahl(abtrag)} mm beidseitig hobeln; Material nach Ausgangsdicke.");
            }
            if (b.FreiePlaetze > 0)
            {
                hinweise.Add($"Material „{b.Bezeichnung}“: {Zahl(b.Zuschnitte!.Value)} {(b.Zuschnitte == 1 ? "Zuschnitt" : "Zuschnitte")}, {b.FreiePlaetze} {(b.FreiePlaetze == 1 ? "Platz bleibt" : "Plätze bleiben")} frei.");
            }
        }
        if (positionen.Count == 0 || a.MaterialeinzelkostenJeStueck != 0m)
        {
            Buche(Kostenart.Material, Je(new Preis(a.MaterialeinzelkostenJeStueck, 1m, "STK"), summeNF, "STK"),
                $"{Eur(a.MaterialeinzelkostenJeStueck)} je Stk × {Stk(summeNF)}" + (string.IsNullOrWhiteSpace(a.MaterialHinweis) ? "" : $" ({a.MaterialHinweis.Trim()})"));
        }

        var agKosten = new List<Arbeitsgangkosten>();
        var teileJeZuschnitt = Materialrechnung.TeileJeZuschnitt(positionen);
        foreach (var ag in a.Arbeitsgaenge)
        {
            agKosten.Add(ag.Fremd is { } f ? Fremd(a, ag, f, nF, m, hinweise, Buche) : Eigen(ag, Laufmenge(ag, nF, teileJeZuschnitt), summeNF, anzahlLose, m, Buche));
        }

        // Einmalkosten: umgelegt in die Kostenart, separat als eigene Zeile außerhalb des Preises.
        var separatZeile = schema.Zeilen.FirstOrDefault(z => z.Typ == Zeilentyp.EinmalkostenSeparat);
        var separatSatz = separatZeile is null ? 0m : saetze[separatZeile.Nummer].Wert;
        var separat = new List<EinmalkostenAusweis>();
        var unterteile = Unterteilrechnung.Berechne(a.Unterteile, nF);
        hinweise.AddRange(unterteile.Hinweise);
        if (wurzel && Baugruppenregeln.Alle(a).GroupBy(u => u.Nummer).Where(g => g.Count() > 1).Select(g => g.First().Name()).ToList() is { Count: > 0 } mehrfach)
        {
            hinweise.Add($"Mehrfach verbaut: {string.Join(", ", mehrfach)}. Rüsten und umgelegte Einmalkosten zählen je Verwendung.");
        }
        foreach (var e in a.Einmalkosten)
        {
            var faktorLose = e.JeLos ? anzahlLose : 1;
            var betrag = e.BetragEuro * faktorLose;
            var losText = e.JeLos ? $" × {anzahlLose} {(anzahlLose == 1 ? "Los" : "Lose")}" : "";
            switch (e.Verrechnung)
            {
                case Verrechnung.Separat:
                    var zuschlag = betrag * separatSatz / 100m;
                    separat.Add(new(e.Art, e.Bezeichnung, e.Eigentum, betrag, separatSatz, zuschlag, Cent(betrag + zuschlag)));
                    break;
                case Verrechnung.Amortisation when e.Amortisationsmenge is { } amort && amort > m:
                    Buche(Kostenart.EinmalkostenUmgelegt, betrag * m / amort, $"{e.Bezeichnung}: {Eur(e.BetragEuro)}{losText} × {Stk(m)} / {Stk(amort)}");
                    hinweise.Add($"Einmalkosten „{e.Bezeichnung}“ anteilig umgelegt ({Stk(m)} von {Stk(amort)}); der Rest bleibt Risiko des Hauses.");
                    break;
                case Verrechnung.Amortisation:
                    Buche(Kostenart.EinmalkostenUmgelegt, betrag, $"{e.Bezeichnung}: {Eur(e.BetragEuro)}{losText} (Amortisationsmenge erreicht)");
                    hinweise.Add($"Einmalkosten „{e.Bezeichnung}“: Amortisationsmenge nicht größer als die Menge, voll umgelegt.");
                    break;
                default:
                    Buche(Kostenart.EinmalkostenUmgelegt, betrag, $"{e.Bezeichnung}: {Eur(e.BetragEuro)}{losText} × {Stk(m)} / {Stk(m)}");
                    break;
            }
        }

        // Einmalkosten der Unterteile weist die Baugruppe aus, mit ihrem eigenen Zuschlag statt dem des Teils.
        foreach (var e in unterteile.Einmalkosten)
        {
            var zuschlag = e.BetragEuro * separatSatz / 100m;
            separat.Add(e with { ZuschlagProzent = separatSatz, ZuschlagEuro = zuschlag, Angebotswert = Cent(e.BetragEuro + zuschlag) });
        }

        var zeilen = Interpretiere(schema, saetze, kosten, new Mengenangabe(m, n, anzahlLose, summeNF), a.Preiseinheit, unterteile.Kosten);
        decimal? Rolle(Schemarolle r) => zeilen.SingleOrDefault(z => z.Rolle == r)?.Zeile.Exakt;
        var vk = Rolle(Schemarolle.Verkaufspreis)!.Value;
        var hk = Rolle(Schemarolle.Herstellkosten)!.Value;

        var preis = Cent(vk * a.Preiseinheit / m);
        var positionswert = Geldrundung.Positionswert(preis, m, a.Preiseinheit);
        var vorschlag = PreiseinheitVorschlag(vk / m);
        int? abweichenderVorschlag = vorschlag > a.Preiseinheit ? vorschlag : null;
        if (wurzel && abweichenderVorschlag is { } v)
        {
            hinweise.Add($"Preis unter {(v == 1000 ? "0,10" : "1,00")}\u00a0€ je Stück: Preiseinheit {v.ToString("N0", De)} Stk vorgeschlagen.");
        }

        return new Kalkulationsergebnis(
            Regelwerk, a.Bezeichnung, m, new Mengenangabe(m, n, anzahlLose, summeNF), a.Preiseinheit,
            $"{schema.Kennung} {schema.Version}",
            [.. zeilen.Select(z => z.Zeile)],
            agKosten,
            Rolle(Schemarolle.Materialkosten) ?? kosten[Kostenart.Material].Betrag,
            kosten[Kostenart.Ruesten].Betrag + kosten[Kostenart.Laufen].Betrag + kosten[Kostenart.Verbrauch].Betrag,
            hk, hk / m, Rolle(Schemarolle.Selbstkosten) ?? hk, vk,
            preis, positionswert, positionswert - vk, abweichenderVorschlag, separat, hinweise, schema.Bezeichnung, material,
            unterteile.Kosten.Count == 0 ? null : unterteile.Kosten,
            wurzel && Materialpassung.Warnungen(a) is { Count: > 0 } warnungen ? warnungen : null);
    }

    /// <summary>Wie oft te anfällt: je Teil nF, sonst je Los aufgerundet auf ganze Zuschnitte bzw. Aufspannungen.</summary>
    public static int Laufmenge(Arbeitsgang ag, IReadOnlyList<int> nF, int? teileJeZuschnitt)
    {
        ArgumentNullException.ThrowIfNull(ag);
        ArgumentNullException.ThrowIfNull(nF);
        return ag.Zeitbezug switch
        {
            Zeitbezug.JeZuschnitt => nF.Sum(n => Materialrechnung.Zuschnitte(n, teileJeZuschnitt ?? 1)),
            Zeitbezug.JeAufspannung => nF.Sum(n => Materialrechnung.Zuschnitte(n, ag.TeileJeAufspannung ?? 1)),
            _ => nF.Sum(),
        };
    }

    /// <summary>R7: unter 1 € je Stück Preiseinheit 100, unter 0,10 € Preiseinheit 1000.</summary>
    public static int PreiseinheitVorschlag(decimal preisJeStueck) => preisJeStueck switch
    {
        < 0.10m => 1000,
        < 1m => 100,
        _ => 1,
    };

    private static Arbeitsgangkosten Eigen(Arbeitsgang ag, int laufmenge, int summeNF, int anzahlLose, int m, Action<Kostenart, decimal, string?> buche)
    {
        var ruestsatz = ag.MaschinensatzEuro + ag.EnergieBereitschaftEuro + ag.RuestlohnWirksam();
        var laufsatz = ag.MaschinensatzEuro + ag.EnergieBetriebEuro + (ag.LohnsatzEuro * ag.Bedienanteil);
        // Erst multiplizieren, dann durch 60 teilen: so bleiben runde Minutenwerte exakt.
        var ruesten = anzahlLose * ag.RuestzeitMin * ruestsatz / 60m;
        var laufen = laufmenge * ag.StueckzeitMin * laufsatz / 60m;
        var verbrauch = summeNF * ag.VerbrauchJeStueckEuro;
        var losFaktor = anzahlLose == 1 ? "" : $"{anzahlLose} × ";
        var rKern = $"{losFaktor}{Zahl(ag.RuestzeitMin)} min / 60 × ({Zahl2(ag.MaschinensatzEuro)} + {Zahl2(ag.EnergieBereitschaftEuro)} + {Zahl2(ag.RuestlohnWirksam())}) €/h";
        var anzahl = Zahl(laufmenge) + ag.Zeitbezug switch
        {
            Zeitbezug.JeZuschnitt => laufmenge == 1 ? " Zuschnitt" : " Zuschnitte",
            Zeitbezug.JeAufspannung => laufmenge == 1 ? " Aufspannung" : " Aufspannungen",
            _ => "",
        };
        var lKern = $"{anzahl} × {Zahl(ag.StueckzeitMin)} min / 60 × ({Zahl2(ag.MaschinensatzEuro)} + {Zahl2(ag.EnergieBetriebEuro)} + {Zahl2(ag.LohnsatzEuro)} × {Zahl(ag.Bedienanteil)}) €/h";
        var vKern = $"{Zahl(summeNF)} × {Eur(ag.VerbrauchJeStueckEuro)}";
        buche(Kostenart.Ruesten, ruesten, $"{ag.Nummer}: {rKern}");
        buche(Kostenart.Laufen, laufen, $"{ag.Nummer}: {lKern}");
        // Getrennt nach Maschine, Lohn und Energie für Schemata mit eigener Lohn- oder Energiezeile (z. B. FGK auf Lohn).
        var tr = $"{losFaktor}{Zahl(ag.RuestzeitMin)} min / 60";
        var te = $"{anzahl} × {Zahl(ag.StueckzeitMin)} min / 60";
        buche(Kostenart.RuestenMaschine, anzahlLose * ag.RuestzeitMin * ag.MaschinensatzEuro / 60m, $"{ag.Nummer}: {tr} × {Zahl2(ag.MaschinensatzEuro)} €/h");
        buche(Kostenart.RuestenLohn, anzahlLose * ag.RuestzeitMin * ag.RuestlohnWirksam() / 60m, $"{ag.Nummer}: {tr} × {Zahl2(ag.RuestlohnWirksam())} €/h");
        buche(Kostenart.RuestenEnergie, anzahlLose * ag.RuestzeitMin * ag.EnergieBereitschaftEuro / 60m, ag.EnergieBereitschaftEuro == 0m ? null : $"{ag.Nummer}: {tr} × {Zahl2(ag.EnergieBereitschaftEuro)} €/h");
        buche(Kostenart.LaufenMaschine, laufmenge * ag.StueckzeitMin * ag.MaschinensatzEuro / 60m, $"{ag.Nummer}: {te} × {Zahl2(ag.MaschinensatzEuro)} €/h");
        buche(Kostenart.LaufenLohn, laufmenge * ag.StueckzeitMin * ag.LohnsatzEuro * ag.Bedienanteil / 60m, $"{ag.Nummer}: {te} × {Zahl2(ag.LohnsatzEuro)} €/h × {Zahl(ag.Bedienanteil)}");
        buche(Kostenart.LaufenEnergie, laufmenge * ag.StueckzeitMin * ag.EnergieBetriebEuro / 60m, ag.EnergieBetriebEuro == 0m ? null : $"{ag.Nummer}: {te} × {Zahl2(ag.EnergieBetriebEuro)} €/h");
        buche(Kostenart.Verbrauch, verbrauch, ag.VerbrauchJeStueckEuro == 0m ? null : $"{ag.Nummer}: {vKern}");
        var summe = ruesten + laufen + verbrauch;
        var zeit = ((anzahlLose * ag.RuestzeitMin) + (laufmenge * ag.StueckzeitMin)) / m;
        return new(ag.Nummer, ag.Bezeichnung, false, zeit, ruesten, laufen, verbrauch, 0m, summe, summe / m, false,
            $"Rüsten {rKern}; Laufen {lKern}" + (ag.VerbrauchJeStueckEuro == 0m ? "" : $"; Verbrauch {vKern}"));
    }

    private static Arbeitsgangkosten Fremd(Kalkulationsauftrag a, Arbeitsgang ag, Fremdbezug f, IReadOnlyList<int> nF, int m, List<string> hinweise, Action<Kostenart, decimal, string?> buche)
    {
        var (einheit, jeStueck, text) = f.Basis switch
        {
            Abrechnungsbasis.JeKg => ("KG", a.FertiggewichtKg ?? 0m, "kg"),
            Abrechnungsbasis.JeM2 => ("M2", a.OberflaecheM2 ?? 0m, "m²"),
            Abrechnungsbasis.Pauschal => ("STK", 0m, "pauschal"),
            _ => ("STK", 1m, "Stk"),
        };
        var summe = 0m;
        var greift = false;
        var wege = new List<string>();
        foreach (var los in nF)
        {
            var bezug = f.Basis == Abrechnungsbasis.Pauschal ? 1m : los * jeStueck;
            var wert = Je(new Preis(f.PreisEuro, 1m, einheit), bezug, einheit);
            var mindest = wert < f.MindestpreisEuro;
            greift |= mindest;
            summe += Math.Max(wert, f.MindestpreisEuro) + f.TransportEuro;
            var bezugText = f.Basis switch
            {
                Abrechnungsbasis.Pauschal => "pauschal",
                Abrechnungsbasis.JeStueck => $"{Zahl(los)} Stk",
                _ => $"{Zahl(los)} × {Zahl(jeStueck)} {text}",
            };
            wege.Add($"max({bezugText} × {Eur(f.PreisEuro)} = {Eur(wert)}; {Eur(f.MindestpreisEuro)}) + {Eur(f.TransportEuro)}" + (mindest ? " → Mindestpreis" : ""));
        }
        var weg = $"{ag.Nummer} {ag.Bezeichnung}: {string.Join(" | ", wege)}";
        buche(Kostenart.Fremdleistung, summe, weg);
        if (greift)
        {
            hinweise.Add($"Fremdarbeitsgang {ag.Nummer} {ag.Bezeichnung}: Mindestpreis greift.");
        }
        return new(ag.Nummer, ag.Bezeichnung, true, 0m, 0m, 0m, 0m, summe, summe, summe / m, greift, string.Join(" | ", wege));
    }

    private sealed record Interpretiert(Schemazeile Zeile, Schemarolle Rolle);

    /// <summary>Schema auswerten: Kostenart-Zeilen aus dem Mengengerüst, Zuschläge auf die ungerundete Basis, Summen ungerundet.</summary>
    private static List<Interpretiert> Interpretiere(Kalkulationsschema schema, IReadOnlyDictionary<string, (decimal Wert, Satzherkunft Herkunft)> saetze,
        IReadOnlyDictionary<Kostenart, Kostenblock> kosten, Mengenangabe mengen, int pe, IReadOnlyList<Unterteilkosten> unterteile)
    {
        var m = mengen.Menge;
        var werte = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var ergebnis = new List<Interpretiert>();
        foreach (var z in schema.Zeilen.Where(z => z.Typ != Zeilentyp.EinmalkostenSeparat))
        {
            decimal exakt;
            decimal? basis = null;
            decimal? satz = null;
            string? weg;
            decimal? rundung = null;
            Satzherkunft? herkunft = z.HatSatz ? saetze[z.Nummer].Herkunft : null;
            switch (z.Typ)
            {
                case Zeilentyp.Kostenart:
                    exakt = z.Kostenarten.Sum(k => kosten[k].Betrag);
                    var teile = z.Kostenarten.SelectMany(k => kosten[k].Weg).ToList();
                    weg = teile.Count == 0 ? null : string.Join("; ", teile);
                    break;
                case Zeilentyp.ZuschlagVomHundert:
                    basis = z.Basis.Sum(b => werte[b]);
                    satz = saetze[z.Nummer].Wert;
                    exakt = basis.Value * satz.Value / 100m;
                    weg = $"{Zahl(satz.Value)} % von {Zeilenliste(z.Basis)}";
                    break;
                case Zeilentyp.ZuschlagImHundert:
                    basis = z.Basis.Sum(b => werte[b]);
                    satz = saetze[z.Nummer].Wert;
                    exakt = (basis.Value / (1m - (satz.Value / 100m))) - basis.Value;
                    weg = $"{Zahl(satz.Value)} % im Hundert: {Eur(basis.Value)} / {Zahl(1m - (satz.Value / 100m))} − {Eur(basis.Value)}";
                    break;
                case Zeilentyp.Festbetrag:
                    var betrag = saetze[z.Nummer].Wert;
                    (exakt, weg) = z.Bezug switch
                    {
                        Festbetragsbezug.JeStueck => (betrag * m, $"{Eur(betrag)} je Stk × {Stk(m)}"),
                        Festbetragsbezug.JeLos => (betrag * mengen.Lose, $"{Eur(betrag)} je Los × {mengen.Lose} {(mengen.Lose == 1 ? "Los" : "Lose")}"),
                        _ => (betrag, $"{Eur(betrag)} je Staffelmenge"),
                    };
                    break;
                default:
                    exakt = z.Basis.Sum(b => werte[b]);
                    weg = string.Join(" + ", z.Basis);
                    var differenz = Cent(exakt) - z.Basis.Sum(b => Cent(werte[b]));
                    rundung = differenz == 0m ? null : differenz;
                    break;
            }
            if (z.Rolle == Schemarolle.Herstellkosten && unterteile.Count > 0)
            {
                // Unterteile gehen mit ihren Herstellkosten ein, ohne Zuschlag; jedes Schema hat genau eine Zeile dafür, deshalb brauchen sie keine eigene.
                var summe = unterteile.Sum(u => u.Herstellkosten);
                ergebnis.Add(new(new Schemazeile(UnterteileZeile, "Unterteile (Herstellkosten)", ZeilenArt.Position, Cent(summe), summe, summe * pe / m,
                    Rechenweg: string.Join("; ", unterteile.Select(u => $"{u.Bezeichnung}: {Stk(u.Bedarf)} × {Eur(u.HerstellkostenJeStueck)}"))), Schemarolle.Keine));
                exakt += summe;
                weg = weg is null ? UnterteileZeile : $"{weg} + {UnterteileZeile}";
                var differenz = Cent(exakt) - z.Basis.Sum(b => Cent(werte[b])) - Cent(summe);
                rundung = z.Typ != Zeilentyp.Summe || differenz == 0m ? null : differenz;
            }
            werte[z.Nummer] = exakt;
            var art = z.Rolle == Schemarolle.Verkaufspreis ? ZeilenArt.Ergebnis : z.Zwischensumme ? ZeilenArt.Zwischensumme : ZeilenArt.Position;
            ergebnis.Add(new(new Schemazeile(z.Nummer, z.Bezeichnung, art, Cent(exakt), exakt, exakt * pe / m, basis, satz, weg, rundung, herkunft), z.Rolle));
        }
        return ergebnis;
    }

    private static string Zeilenliste(IReadOnlyList<string> zeilen) =>
        zeilen.Count == 1 ? $"Zeile {zeilen[0]}" : $"Zeilen {string.Join(" + ", zeilen)}";

    private static decimal Je(Preis preis, decimal menge, string einheit)
    {
        var e = preis.Je(new Menge(menge, einheit));
        return e.Ok ? e.Wert : throw new ArgumentException(e.Fehler);
    }

    private static string Eur(decimal betrag) => betrag.ToString("#,##0.00##", De) + "\u00a0€";

    private static string Zahl(decimal wert) => wert.ToString("#,##0.####", De);

    private static string Zahl2(decimal wert) => wert.ToString("#,##0.00##", De);

    private static string Stk(int menge) => menge.ToString("N0", De) + " Stk";

    private static void Pruefe(Kalkulationsauftrag auftrag, int menge, int fertigungslos)
    {
        if (menge <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(menge), menge, "Losgröße muss größer 0 sein.");
        }
        if (menge > Grenzen.Menge)
        {
            throw new ArgumentOutOfRangeException(nameof(menge), menge, $"Losgröße darf höchstens {Grenzen.Menge.ToString("N0", De)} Stück sein.");
        }
        if (fertigungslos <= 0 || fertigungslos > menge)
        {
            throw new ArgumentOutOfRangeException(nameof(fertigungslos), fertigungslos, "Das Fertigungslos muss größer 0 und höchstens die Menge sein.");
        }
        if (auftrag.Arbeitsgaenge is null || auftrag.Einmalkosten is null || auftrag.Saetze is null)
        {
            throw new ArgumentException("Arbeitsgänge, Einmalkosten und Sätze müssen angegeben sein (Listen dürfen leer sein).", nameof(auftrag));
        }
        if (!Preiseinheiten.Contains(auftrag.Preiseinheit))
        {
            throw new ArgumentException("Die Preiseinheit muss 1, 10, 100 oder 1.000 Stück sein.", nameof(auftrag));
        }
        Bereich(auftrag.MaterialeinzelkostenJeStueck, Grenzen.Betrag, "Materialeinzelkosten");
        Bereich(auftrag.FertiggewichtKg ?? 0m, Grenzen.GewichtOderFlaeche, "Fertiggewicht");
        Bereich(auftrag.OberflaecheM2 ?? 0m, Grenzen.GewichtOderFlaeche, "Oberfläche");
        if (auftrag.Einstellteile < 0 || auftrag.Einstellteile > Grenzen.Einstellteile)
        {
            throw new ArgumentException($"Einstellteile müssen zwischen 0 und {Grenzen.Einstellteile.ToString("N0", De)} liegen.", nameof(auftrag));
        }
        if (auftrag.AusschussProzent is < 0 or >= 100)
        {
            throw new ArgumentException("Ausschuss muss zwischen 0 und unter 100 % liegen.", nameof(auftrag));
        }
        foreach (var (p, i) in (auftrag.Materialpositionen ?? []).Select((p, i) => (p, i)))
        {
            if (Materialrechnung.Pruefe(p, i + 1) is { } einwand)
            {
                throw new ArgumentException(einwand, nameof(auftrag));
            }
        }
        foreach (var ag in auftrag.Arbeitsgaenge)
        {
            var wer = $"Arbeitsgang {ag.Nummer}";
            if (ag.Fremd is { } f)
            {
                Bereich(f.PreisEuro, Grenzen.Betrag, $"{wer}: Preis");
                Bereich(f.MindestpreisEuro, Grenzen.Betrag, $"{wer}: Mindestpreis");
                Bereich(f.TransportEuro, Grenzen.Betrag, $"{wer}: Transport");
                if (f.LieferzeitAt is < 0)
                {
                    throw new ArgumentException($"{wer}: Die Lieferzeit darf nicht negativ sein.", nameof(auftrag));
                }
                if (f.Basis == Abrechnungsbasis.JeKg && auftrag.FertiggewichtKg is not > 0)
                {
                    throw new ArgumentException($"{wer}: Abrechnung je kg braucht das Fertiggewicht je Stück.", nameof(auftrag));
                }
                if (f.Basis == Abrechnungsbasis.JeM2 && auftrag.OberflaecheM2 is not > 0)
                {
                    throw new ArgumentException($"{wer}: Abrechnung je m² braucht die Oberfläche je Stück.", nameof(auftrag));
                }
                continue;
            }
            Bereich(ag.RuestzeitMin, Grenzen.ZeitMin, $"{wer}: Rüstzeit");
            Bereich(ag.StueckzeitMin, Grenzen.ZeitMin, $"{wer}: Stückzeit");
            Bereich(ag.MaschinensatzEuro, Grenzen.SatzEuro, $"{wer}: Maschinensatz");
            Bereich(ag.LohnsatzEuro, Grenzen.SatzEuro, $"{wer}: Lohnsatz");
            Bereich(ag.RuestlohnsatzEuro ?? 0m, Grenzen.SatzEuro, $"{wer}: Rüstlohnsatz");
            Bereich(ag.EnergieBetriebEuro, Grenzen.SatzEuro, $"{wer}: Energie Betrieb");
            Bereich(ag.EnergieBereitschaftEuro, Grenzen.SatzEuro, $"{wer}: Energie Bereitschaft");
            Bereich(ag.VerbrauchJeStueckEuro, Grenzen.Betrag, $"{wer}: Verbrauchsmaterial");
            Bereich(ag.Bedienanteil, Grenzen.Bedienanteil, $"{wer}: Bedienanteil");
            if (ag.Zeitbezug == Zeitbezug.JeZuschnitt && Materialrechnung.TeileJeZuschnitt(auftrag.Materialpositionen) is null)
            {
                throw new ArgumentException($"{wer}: Eine Zeit je Zuschnitt braucht eine Materialposition mit Zuschnitt.", nameof(auftrag));
            }
            if (ag.Zeitbezug == Zeitbezug.JeAufspannung && ag.TeileJeAufspannung is not (>= 1 and <= Materialrechnung.TeileJeZuschnittMax))
            {
                throw new ArgumentException($"{wer}: Teile je Aufspannung fehlen (mindestens 1).", nameof(auftrag));
            }
        }
        foreach (var e in auftrag.Einmalkosten)
        {
            Bereich(e.BetragEuro, Grenzen.Betrag, $"Einmalkosten „{e.Bezeichnung}“");
            if (e.Verrechnung == Verrechnung.Amortisation && e.Amortisationsmenge is not > 0)
            {
                throw new ArgumentException($"Einmalkosten „{e.Bezeichnung}“: Amortisation braucht eine Amortisationsmenge größer 0.", nameof(auftrag));
            }
        }
    }

    private static void Bereich(decimal wert, decimal max, string name)
    {
        if (wert < 0)
        {
            throw new ArgumentException($"{name} darf nicht negativ sein.", nameof(wert));
        }
        if (wert > max)
        {
            throw new ArgumentException($"{name} ist zu groß (höchstens {max.ToString("N0", De)}).", nameof(wert));
        }
    }
}
