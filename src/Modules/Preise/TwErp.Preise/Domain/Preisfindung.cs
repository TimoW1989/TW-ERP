using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Position, zu der ein Preis gesucht wird.</summary>
/// <param name="Preismenge">null = wie in der Liste, wenn sie dieselbe Einheit hat, sonst 1.</param>
/// <param name="Kundenwaehrung">Währung des Kunden; null ohne Kunde.</param>
/// <param name="Kunde">Wirksame Nummer des Kunden: Seine Blätter gehen denen vor, die noch eine ersetzte Nummer tragen.</param>
public sealed record Preisfall(DateOnly Stichtag, Menge Menge, Preisartikel Artikel, decimal? Preismenge = null, string? Kundenwaehrung = null, string? Kunde = null);

/// <summary>
/// Preisfindung (Konzept Preise, Abschnitt 4) als reine Funktion: gleiche Listen, gleiche Frage, gleiches Ergebnis. Der höhere Rang gewinnt immer, Vereinbarungen zuerst; je Rang
/// gewinnt die Liste mit dem späteren Gültig-ab, darin die genauere Zeile. Findet sich nichts, steht der Grund da, nie eine 0.
/// </summary>
public static class Preisfindung
{
    /// <summary>Ab dieser Abweichung des Positionswerts durch das Runden gibt es einen Hinweis.</summary>
    private const decimal Rundungshinweis = 0.01m;

    /// <param name="ImPreis">Zuschlag, der vor dem Runden in den Preis eingeht.</param>
    private sealed record Preisregeln(Rundungsstufe Rundung, Zuschlagsregel? ImPreis);

    private sealed record Treffer(Preisblatt Blatt, Blattzeile Zeile, Preisquelle Quelle, bool Abgelaufen)
    {
        /// <summary>Wo der Preis steht; eine Vereinbarung hat keine Zeilen.</summary>
        public string Stelle => Blatt.IstVereinbarung ? Blatt.Name : $"{Blatt.Name}, Zeile {Zeile.Nr}";
    }

    /// <summary>Bezeichnung des Schritts im Rechenweg, der die Menge in Kilogramm umrechnet.</summary>
    internal static string GewichtSchritt { get; } = $"Menge in {Einheiten.Anzeige("KG")}";

    /// <summary>So lange nach dem Ende einer Vereinbarung wird noch darauf hingewiesen.</summary>
    private const int VereinbarungErinnernTage = 365;

    /// <param name="Listenanteil">Ungerundeter Preis ohne den Zuschlag im Preis.</param>
    /// <param name="Genau">Mit dem Zuschlag im Preis, vor dem Runden.</param>
    private sealed record Einzelpreis(Staffelstufe Stufe, decimal Basismenge, decimal Listenanteil, decimal Genau, decimal Betrag);

    /// <param name="Listenanteil">Ungerundeter Preis ohne den Zuschlag im Preis.</param>
    /// <param name="Warenwert">Gerundeter Preis × Menge; der Mindestpreis der Zeile kann den Positionswert darüber heben.</param>
    private sealed record Bewertung(Staffelstufe Stufe, decimal Basismenge, decimal Listenanteil, decimal Ungerundet, decimal Betrag, decimal Preismenge, decimal Warenwert, decimal Positionswert);

    /// <param name="blaetter">Freigegebene Versionen der Listen des Kunden und der Standardlisten sowie seine Vereinbarungen, in beliebiger Reihenfolge, auch abgelaufene und künftige.</param>
    /// <param name="teuerung">Geltender Materialteuerungszuschlag; wirkt hier nur, wenn er im Preis steckt statt im Beleg zu stehen.</param>
    public static Preisergebnis Finde(Preisfall fall, IReadOnlyCollection<Preisblatt> blaetter, Ablaufverhalten abgelaufenes = Ablaufverhalten.Standardpreis, Rundungsstufe rundung = Rundungsstufe.Cent,
        Zuschlagsregel? teuerung = null)
    {
        ArgumentNullException.ThrowIfNull(fall);
        ArgumentNullException.ThrowIfNull(blaetter);
        if (fall.Menge.Wert <= 0)
        {
            return Kein("Die Menge muss größer als 0 sein.");
        }
        if (fall.Menge.Wert > Listenregeln.MengeMax)
        {
            return Kein("Die Menge ist zu groß.");
        }
        if (fall.Preismenge is <= 0 or > Listenregeln.PreismengeMax)
        {
            return Kein("Die Preismenge muss größer als 0 und höchstens 1.000.000 sein.");
        }
        var hinweise = new List<Preishinweis>();
        var vereinbart = Vereinbart(fall, Wirksame(blaetter.Where(b => b.IstVereinbarung), fall.Stichtag, fall.Kunde), hinweise);
        var wirksam = Wirksame(blaetter.Where(b => !b.IstVereinbarung), fall.Stichtag, fall.Kunde);
        var gueltig = wirksam.Where(b => !Abgelaufen(b, fall.Stichtag)).ToList();
        var standard = Suche(fall.Artikel, gueltig.Where(b => b.Kunde is null), abgelaufen: false);
        var kundenblatt = Suche(fall.Artikel, gueltig.Where(b => b.Kunde is not null), abgelaufen: false);
        var treffer = vereinbart ?? kundenblatt;
        if (treffer is null && Suche(fall.Artikel, wirksam.Where(b => b.Kunde is not null && Abgelaufen(b, fall.Stichtag)).ToList(), abgelaufen: true) is { } alt)
        {
            var seit = $"{alt.Blatt.Name} seit {Preistext.Tag(alt.Blatt.GueltigBis!.Value)} abgelaufen";
            switch (abgelaufenes)
            {
                case Ablaufverhalten.KeinPreis:
                    return Kein($"{seit}. Bitte erneuern oder zurückziehen.");
                case Ablaufverhalten.Weitergelten:
                    treffer = alt;
                    hinweise.Add(new(Preishinweisart.KundenblattAbgelaufen, $"{seit}; der alte Preis gilt weiter.", true));
                    break;
                default:
                    hinweise.Add(new(Preishinweisart.KundenblattAbgelaufen, standard is null ? $"{seit}." : $"{seit}; es gilt der Standardpreis.", true));
                    break;
            }
        }
        var vomKunden = treffer is not null;
        treffer ??= standard;
        if (treffer is null)
        {
            return new(null, Grund(fall, wirksam, gueltig), hinweise, []);
        }

        // Ein vereinbarter Preis gilt, wie er vereinbart ist: Der Zuschlag im Preis steckt schon darin, und die Rundungsstufe des Hauses ändert ihn nicht.
        var imPreis = teuerung is { ImBeleg: false, Wert: > 0 } && vereinbart is null ? teuerung : null;
        if (imPreis is { Bezug: Zuschlagsbezug.JeKg } && treffer.Blatt.Waehrung != "EUR")
        {
            hinweise.Add(new(Preishinweisart.ZuschlagFehlt, $"{imPreis.Bezeichnung} ist in Euro festgelegt, die Liste steht in {treffer.Blatt.Waehrung}; er ist nicht im Preis enthalten.", true));
            imPreis = null;
        }
        var regeln = new Preisregeln(vereinbart is null ? rundung : Rundungsstufe.Cent, imPreis);
        var bewertet = Bewerte(fall, treffer.Zeile, fall.Menge, regeln);
        if (!bewertet.Ok)
        {
            return new(null, $"{treffer.Stelle}: {bewertet.Fehler}", hinweise, []);
        }
        var b = bewertet.Wert;
        if (fall.Kundenwaehrung is { } w && w != treffer.Blatt.Waehrung)
        {
            hinweise.Add(new(Preishinweisart.Waehrung, $"Der Preis steht in {treffer.Blatt.Waehrung}, der Kunde rechnet in {w}; umgerechnet wird nicht.", true));
        }
        if (Guenstiger(fall, vereinbart is null ? [standard] : [kundenblatt, standard], treffer, b, new(rundung, teuerung is { ImBeleg: false, Wert: > 0 } && treffer.Blatt.Waehrung == "EUR" ? teuerung : null)) is { } besser && vomKunden)
        {
            hinweise.Add(new(Preishinweisart.StandardGuenstiger,
                $"{(besser.Treffer.Blatt.Kunde is null ? "Standardpreis" : "Preis des Kundenblatts")} wäre günstiger: {Preistext.Geld(besser.Wert, treffer.Blatt.Waehrung)} statt {Preistext.Geld(b.Positionswert, treffer.Blatt.Waehrung)} ({besser.Treffer.Stelle}).", false));
        }
        var genau = b.Ungerundet * fall.Menge.Wert / b.Preismenge;
        if (Math.Abs(b.Warenwert - genau) > genau * Rundungshinweis)
        {
            hinweise.Add(new(Preishinweisart.Rundung,
                $"Das Runden auf {Preistext.Geld(b.Betrag, treffer.Blatt.Waehrung)} verändert den Positionswert um mehr als 1 %. Den Preis besser je {Preistext.Menge(b.Preismenge * 100m, fall.Menge.Einheit)} angeben.", true));
        }
        decimal? mindest = b.Positionswert > b.Warenwert ? treffer.Zeile.Mindestpreis : null;
        if (mindest is { } m)
        {
            hinweise.Add(new(Preishinweisart.Mindestpreis, $"Mindestpreis je Position: {Preistext.Geld(m, treffer.Blatt.Waehrung)} statt {Preistext.Geld(b.Warenwert, treffer.Blatt.Waehrung)}.", false));
        }
        var kg = Umrechner.Umrechnen(fall.Menge, "KG", fall.Artikel.Umrechnung, fall.Artikel.Nummer);
        var angabe = new Preisangabe(b.Betrag, b.Ungerundet, b.Preismenge, fall.Menge.Einheit, treffer.Blatt.Waehrung, b.Positionswert, kg.Ok ? kg.Wert.Wert : null, Herkunft(treffer, b.Stufe, mindest, imPreis), mindest);
        return new(angabe, null, hinweise, Rechenweg(fall, treffer, b, regeln),
            Position: new(1, b.Positionswert, angabe.GewichtKg, fall.Artikel.Material) { Groessere = Groessere(fall, treffer, b, regeln) });
    }

    /// <summary>
    /// Je Listennummer die Version, die am Stichtag wirkt: die höchste, deren Gültigkeit begonnen hat. Eine neue Version löst die alte ganz ab, auch wenn sie
    /// selbst schon wieder abgelaufen ist; zurückgezogene stehen nicht in <paramref name="blaetter"/>, dann wirkt wieder die davor.
    /// </summary>
    internal static List<Preisblatt> Wirksame(IEnumerable<Preisblatt> blaetter, DateOnly stichtag, string? kunde = null) =>
        [.. blaetter.Where(b => b.GueltigAb <= stichtag).GroupBy(b => b.Nummer, StringComparer.Ordinal).Select(g => g.MaxBy(b => b.Version)!)
            .OrderByDescending(b => kunde is not null && b.Kunde == kunde).ThenByDescending(b => b.GueltigAb).ThenByDescending(b => b.Nummer, StringComparer.Ordinal)];

    /// <summary>
    /// Rang 1: die Vereinbarung mit dem spätesten Beginn, deren Artikel, Index und Mindestmenge passen. Gibt es nur eine, die nicht passt, sagt ein Hinweis, warum sie nicht gilt.
    /// </summary>
    private static Treffer? Vereinbart(Preisfall fall, List<Preisblatt> vereinbarungen, List<Preishinweis> hinweise)
    {
        // Eine Vereinbarung gilt dem fertigen Teil, nicht einem Zuschnitt aus dieser Platte.
        var alle = fall.Artikel.NachMass ? [] : vereinbarungen.Where(b => b.Zeilen[0].Artikel == fall.Artikel.Nummer).ToList();
        if (alle.Find(b => b.Wartet && b.Zeilen[0].Index == fall.Artikel.Index && !Abgelaufen(b, fall.Stichtag)) is { } wartend)
        {
            hinweise.Add(new(Preishinweisart.VereinbarungGiltNicht, $"{wartend.Name} wartet auf die Freigabe und gilt noch nicht.", true));
        }
        var eigene = alle.Where(b => !b.Wartet).ToList();
        var passend = eigene.Where(b => b.Zeilen[0].Index == fall.Artikel.Index).ToList();
        var gueltig = passend.Where(b => !Abgelaufen(b, fall.Stichtag)).ToList();
        foreach (var b in gueltig)
        {
            var z = b.Zeilen[0];
            var menge = Umrechner.Umrechnen(fall.Menge, z.Basis, fall.Artikel.Umrechnung, fall.Artikel.Nummer);
            // Lässt sich die Menge nicht umrechnen, sagt das später die Bewertung: Still auf einen anderen Preis auszuweichen wäre falsch.
            if (!menge.Ok || menge.Wert.Wert >= z.Staffel[0].AbMenge)
            {
                return new(b, z, Preisquelle.Vereinbarung, false);
            }
        }
        if (gueltig is [var klein, ..])
        {
            var z = klein.Zeilen[0];
            hinweise.Add(new(Preishinweisart.VereinbarungGiltNicht, $"{klein.Name} gilt erst ab {Preistext.Menge(z.Staffel[0].AbMenge, z.Basis)}.", true));
        }
        else if (passend.MaxBy(b => b.GueltigBis) is { GueltigBis: { } bis } alt && bis.AddDays(VereinbarungErinnernTage) >= fall.Stichtag)
        {
            hinweise.Add(new(Preishinweisart.VereinbarungGiltNicht, $"{alt.Name} ist seit {Preistext.Tag(bis)} abgelaufen.", true));
        }
        else if (eigene.Where(b => b.Zeilen[0].Index != fall.Artikel.Index && !Abgelaufen(b, fall.Stichtag)).ToList() is [var andere, ..])
        {
            var index = andere.Zeilen[0].Index;
            var offen = index is not null && fall.Artikel.InArbeit.Contains(index);
            var gefragt = fall.Artikel.Index is { } g ? $", gefragt ist Index {g}" : offen ? "" : ", gefragt ist der Artikel ohne Index";
            hinweise.Add(new(Preishinweisart.VereinbarungGiltNicht, $"{andere.Name} gilt {(index is null ? "ohne Index" : $"für Index {index}")}{gefragt}."
                + (offen ? $" Index {index} ist noch nicht freigegeben. Die Arbeitsvorbereitung muss ihn freigeben, dann gilt der vereinbarte Preis." : ""), true));
        }
        return null;
    }

    /// <summary>Der günstigste Preis eines tieferen Rangs, wenn er unter dem gefundenen liegt; er gilt nicht, wird aber genannt.</summary>
    private static (Treffer Treffer, decimal Wert)? Guenstiger(Preisfall fall, IEnumerable<Treffer?> andere, Treffer gefunden, Bewertung b, Preisregeln regeln)
    {
        (Treffer, decimal)? beste = null;
        foreach (var t in andere.OfType<Treffer>().Where(t => !ReferenceEquals(t, gefunden) && t.Blatt.Waehrung == gefunden.Blatt.Waehrung))
        {
            if (Bewerte(fall, t.Zeile, fall.Menge, regeln) is { Ok: true, Wert.Positionswert: var wert } && wert < (beste?.Item2 ?? b.Positionswert))
            {
                beste = (t, wert);
            }
        }
        return beste;
    }

    private static bool Abgelaufen(Preisblatt b, DateOnly stichtag) => b.GueltigBis < stichtag;

    /// <summary>Erst Artikelzeilen aller Listen, dann Preisgruppen; die Listen stehen in der Reihenfolge ihres Vorrangs.</summary>
    private static Treffer? Suche(Preisartikel artikel, IEnumerable<Preisblatt> blaetter, bool abgelaufen)
    {
        var liste = blaetter.ToList();
        foreach (var b in liste)
        {
            if (b.Zeilen.Where(z => z.Artikel == artikel.Nummer && Verwendbar(z, artikel) && (z.Index is null || z.Index == artikel.Index)).OrderByDescending(z => z.Index is not null).ThenBy(z => z.Nr).FirstOrDefault() is { } z)
            {
                return new(b, z, b.Kunde is null ? Preisquelle.StandardArtikel : Preisquelle.KundeArtikel, abgelaufen);
            }
        }
        foreach (var b in liste)
        {
            if (b.Zeilen.Where(z => z.Gruppe is { } g && Verwendbar(z, artikel) && Passt(g, artikel))
                .OrderByDescending(z => z.Gruppe!.Oberflaeche is not null).ThenBy(z => Spanne(z.Gruppe!)).ThenByDescending(z => z.Gruppe!.Farbe is not null).ThenBy(z => z.Nr).FirstOrDefault() is { } z)
            {
                return new(b, z, b.Kunde is null ? Preisquelle.StandardPreisgruppe : Preisquelle.KundePreisgruppe, abgelaufen);
            }
        }
        return null;
    }

    private static bool Verwendbar(Blattzeile z, Preisartikel a) => !a.NachMass || z.Basis is "KG" or "M2";

    internal static bool Passt(Preisgruppe g, Preisartikel a) =>
        Listenregeln.Gleich(g.Werkstoff, a.Werkstoff) && Listenregeln.Gleich(g.Sorte, a.Sorte) && g.Form == a.Form
        && (g.Farbe is null || Listenregeln.Gleich(g.Farbe, a.Farbe)) && (g.Oberflaeche is null || g.Oberflaeche == a.Oberflaeche)
        && ((g.DickeVon is null && g.DickeBis is null) || (a.DickeMm is { } d && d >= (g.DickeVon ?? 0m) && d <= (g.DickeBis ?? decimal.MaxValue)));

    /// <summary>Breite des Dickenbereichs; offene Enden sind breiter als jede Angabe, „ab 50“ ist enger als „ab 20“.</summary>
    internal static decimal Spanne(Preisgruppe g) => (g.DickeBis ?? Listenregeln.DickeMax * 2) - (g.DickeVon ?? 0m);

    private static Ergebnis<Bewertung> Bewerte(Preisfall fall, Blattzeile zeile, Menge menge, Preisregeln regeln)
    {
        var preismenge = fall.Preismenge ?? (string.Equals(menge.Einheit, zeile.Basis, StringComparison.OrdinalIgnoreCase) ? zeile.Preismenge : 1m);
        var einzeln = Einzeln(fall.Artikel, zeile, menge, preismenge, regeln);
        if (!einzeln.Ok)
        {
            return Ergebnis.Schlecht<Bewertung>(einzeln.Fehler!);
        }
        var e = einzeln.Wert;
        try
        {
            var wert = Geldrundung.Positionswert(e.Betrag, menge.Wert, preismenge);
            return wert > 0
                ? Ergebnis.Gut(new Bewertung(e.Stufe, e.Basismenge, e.Listenanteil, e.Genau, e.Betrag, preismenge, wert, Math.Max(wert, zeile.Mindestpreis ?? 0m)))
                : Ergebnis.Schlecht<Bewertung>("Der Positionswert rundet auf 0; die Menge ist zu klein.");
        }
        catch (OverflowException)
        {
            return Ergebnis.Schlecht<Bewertung>("Die Menge ist zu groß.");
        }
    }

    /// <summary>Preis je Preismenge in der Stufe dieser Menge; die Menge darf 0 sein, dann ist es die erste Stufe.</summary>
    private static Ergebnis<Einzelpreis> Einzeln(Preisartikel artikel, Blattzeile zeile, Menge menge, decimal preismenge, Preisregeln regeln)
    {
        var basis = Umrechner.Umrechnen(menge, zeile.Basis, artikel.Umrechnung, artikel.Nummer);
        if (!basis.Ok)
        {
            return Ergebnis.Schlecht<Einzelpreis>(basis.Fehler!);
        }
        var stufe = Stufe(zeile.Staffel, basis.Wert.Wert);
        var ungerundet = new Preis(stufe.Preis, zeile.Preismenge, zeile.Basis).Je(new Menge(preismenge, menge.Einheit), artikel.Umrechnung, artikel.Nummer);
        if (!ungerundet.Ok)
        {
            return Ergebnis.Schlecht<Einzelpreis>(ungerundet.Fehler!);
        }
        var genau = ungerundet.Wert;
        if (regeln.ImPreis is { } zuschlag)
        {
            if (zuschlag.Bezug == Zuschlagsbezug.Prozent)
            {
                genau += genau * zuschlag.Wert / 100m;
            }
            else if (Umrechner.Umrechnen(new Menge(preismenge, menge.Einheit), "KG", artikel.Umrechnung, artikel.Nummer) is { Ok: true, Wert: var kg })
            {
                genau += zuschlag.Wert * kg.Wert;
            }
            else
            {
                return Ergebnis.Schlecht<Einzelpreis>($"Der {zuschlag.Bezeichnung} gilt je kg, und das Gewicht ist nicht bekannt.");
            }
        }
        var betrag = Geldrundung.Runden(genau, regeln.Rundung);
        return betrag > 0 ? Ergebnis.Gut(new Einzelpreis(stufe, basis.Wert.Wert, ungerundet.Wert, genau, betrag))
            : Ergebnis.Schlecht<Einzelpreis>($"Der Preis je {Preistext.Je(preismenge, menge.Einheit)} rundet auf 0; bitte je {Preistext.Menge(preismenge * 100m, menge.Einheit)} oder mehr anfragen.");
    }

    /// <summary>
    /// Standardpreis zum Vergleich mit einem anderen Preis: dieselbe Zeile, Stufe, Rundung und derselbe Zuschlag im Preis wie in <see cref="Finde"/>, aber ohne Positionswert, damit auch die Stufe ab 0
    /// einen Wert hat. Ein Mindestpreis der Position zählt nicht, er ist kein Preis je Einheit.
    /// </summary>
    /// <param name="blaetter">Freigegebene Listen; Kundenblätter und Vereinbarungen zählen nicht.</param>
    internal static Standardpreis Standard(Preisartikel artikel, DateOnly tag, Menge menge, decimal preismenge, IEnumerable<Preisblatt> blaetter, Rundungsstufe rundung, Zuschlagsregel? teuerung)
    {
        var gueltig = Wirksame(blaetter.Where(b => b is { Kunde: null, IstVereinbarung: false }), tag).Where(b => !Abgelaufen(b, tag));
        if (Suche(artikel, gueltig, abgelaufen: false) is not { } t)
        {
            return Standardpreis.Keiner;
        }
        var imPreis = teuerung is { ImBeleg: false, Wert: > 0 } && (teuerung.Bezug != Zuschlagsbezug.JeKg || t.Blatt.Waehrung == "EUR") ? teuerung : null;
        var e = Einzeln(artikel, t.Zeile, menge, preismenge, new(rundung, imPreis));
        return e.Ok ? new(e.Wert.Betrag, e.Wert.Genau, t.Blatt.Waehrung, t.Stelle, null) : new(null, null, t.Blatt.Waehrung, t.Stelle, e.Fehler);
    }

    /// <summary>Geltende Stufe: die letzte, deren Grenze erreicht ist.</summary>
    internal static Staffelstufe Stufe(IReadOnlyList<Staffelstufe> staffel, decimal basismenge) => staffel.Last(s => s.AbMenge <= basismenge);

    /// <summary>
    /// Größere Mengen, die insgesamt weniger kosten als die gefragte. Innerhalb einer Stufe steigt der Positionswert mit der Menge; es genügt deshalb die erste Menge jeder höheren Stufe.
    /// </summary>
    private static List<Mengenvorteil> Groessere(Preisfall fall, Treffer t, Bewertung jetzt, Preisregeln regeln)
    {
        var liste = new List<Mengenvorteil>();
        foreach (var stufe in t.Zeile.Staffel.Where(s => s.AbMenge > jetzt.Stufe.AbMenge))
        {
            if (ErsteMenge(fall, t.Zeile, stufe.AbMenge) is { } ab && ab.Wert > fall.Menge.Wert && ab.Wert <= Listenregeln.MengeMax && (liste.Count == 0 || liste[^1].Menge < ab.Wert)
                && Bewerte(fall, t.Zeile, ab, regeln) is { Ok: true, Wert: var b } && b.Positionswert < jetzt.Positionswert)
            {
                var kg = Umrechner.Umrechnen(ab, "KG", fall.Artikel.Umrechnung, fall.Artikel.Nummer);
                liste.Add(new(1, ab.Wert, ab.Einheit, b.Positionswert, jetzt.Positionswert - b.Positionswert, t.Blatt.Waehrung, kg.Ok ? kg.Wert.Wert : null, 0m));
            }
        }
        return liste;
    }

    /// <summary>
    /// Kleinste Menge in der gefragten Einheit, die die Grenze erreicht. Gezählt wird ganz: 100 kg sind bei 11,625 kg je Stück neun Stück, nicht 8,6. Sonst auf Tausendstel aufgerundet, damit
    /// sich die Menge eingeben lässt. Probiert wird mit der Rechnung der Preisfindung, weil geteilte Zahlen hauchdünn neben der Grenze liegen können.
    /// </summary>
    private static Menge? ErsteMenge(Preisfall fall, Blattzeile zeile, decimal grenze)
    {
        var einheit = fall.Menge.Einheit;
        var schritt = Einheiten.Finde(einheit) is not { } e || e.Dimension == Dimension.Anzahl ? 1m : 0.001m;
        if (schritt < 1m && string.Equals(einheit, zeile.Basis, StringComparison.OrdinalIgnoreCase))
        {
            return new(grenze, einheit);
        }
        if (Umrechner.Umrechnen(new Menge(grenze, zeile.Basis), einheit, fall.Artikel.Umrechnung, fall.Artikel.Nummer) is not { Ok: true, Wert: var noetig } || noetig.Wert > Listenregeln.MengeMax)
        {
            return null;
        }
        bool Reicht(decimal menge) => Umrechner.Umrechnen(new Menge(menge, einheit), zeile.Basis, fall.Artikel.Umrechnung, fall.Artikel.Nummer) is { Ok: true, Wert: var b } && b.Wert >= grenze;
        var erste = Math.Ceiling(noetig.Wert / schritt) * schritt;
        if (erste > schritt && Reicht(erste - schritt))
        {
            erste -= schritt;
        }
        return Reicht(erste) ? new(erste, einheit) : new(erste + schritt, einheit);
    }

    private static Preisherkunft Herkunft(Treffer t, Staffelstufe stufe, decimal? mindest, Zuschlagsregel? imPreis)
    {
        var (b, z) = (t.Blatt, t.Zeile);
        var gilt = b.GueltigBis is { } bis ? $"{(t.Abgelaufen ? "abgelaufen am" : "gültig bis")} {Preistext.Tag(bis)}" : $"gültig ab {Preistext.Tag(b.GueltigAb)}";
        var staffel = z.Staffel.Count > 1 ? $", Stufe ab {Preistext.Menge(stufe.AbMenge, z.Basis)}" : "";
        return new(t.Quelle, b.Nummer, b.Version, z.Nr, stufe.AbMenge, z.Basis, stufe.Preis, z.Preismenge, b.GueltigAb, b.GueltigBis, $"{t.Stelle}{staffel}, {gilt}{(mindest is { } m ? $", Mindestpreis {Preistext.Geld(m, b.Waehrung)}" : "")}{(imPreis is null ? "" : $", mit {imPreis.Bezeichnung}")}");
    }

    private static List<Preisschritt> Rechenweg(Preisfall fall, Treffer t, Bewertung b, Preisregeln regeln)
    {
        var (einheit, z, w) = (fall.Menge.Einheit, t.Zeile, t.Blatt.Waehrung);
        var schritte = new List<Preisschritt>();
        var gleich = string.Equals(einheit, z.Basis, StringComparison.OrdinalIgnoreCase);
        var jeEinheit = gleich ? 1m : b.Basismenge / fall.Menge.Wert;
        if (!gleich)
        {
            schritte.Add(new($"Menge in {Einheiten.Anzeige(z.Basis)}", $"{Preistext.Menge(fall.Menge.Wert, einheit)} × {Preistext.Menge(jeEinheit, z.Basis)}", Preistext.Menge(b.Basismenge, z.Basis)));
        }
        var listenpreis = $"{Preistext.Geld(b.Stufe.Preis, w)} je {Preistext.Je(z.Preismenge, z.Basis)}";
        schritte.Add(new(t.Blatt.IstVereinbarung ? "Vereinbarter Preis" : "Listenpreis", $"{t.Stelle}, ab {Preistext.Menge(b.Stufe.AbMenge, z.Basis)}", listenpreis));
        var je = Preistext.Je(b.Preismenge, einheit);
        if (!gleich || b.Preismenge != z.Preismenge)
        {
            var faktor = z.Preismenge == 1m ? "" : $" ÷ {Preistext.Zahl(z.Preismenge)}";
            schritte.Add(new($"Preis je {je}", $"{Preistext.Geld(b.Stufe.Preis, w)} × {Preistext.Menge(jeEinheit * b.Preismenge, z.Basis)}{faktor}", Preistext.Geld(b.Listenanteil, w)));
        }
        if (regeln.ImPreis is { } r)
        {
            var kg = Umrechner.Umrechnen(new Menge(b.Preismenge, einheit), "KG", fall.Artikel.Umrechnung);
            schritte.Add(new(r.Bezeichnung, $"{Preistext.Geld(b.Listenanteil, w)} + {(r.Bezug == Zuschlagsbezug.Prozent ? $"{Preistext.Zahl(r.Wert)} %" : $"{Preistext.Geld(r.Wert, w)} je kg × {Preistext.Menge(kg.Wert.Wert, "KG")}")}", Preistext.Geld(b.Ungerundet, w)));
        }
        if (b.Betrag != b.Ungerundet)
        {
            schritte.Add(new("Gerundet", $"kaufmännisch auf {Preistext.Geld(1m / (int)regeln.Rundung, w)}", Preistext.Geld(b.Betrag, w)));
        }
        schritte.Add(new("Positionswert", $"{Preistext.Geld(b.Betrag, w)} × {Preistext.Menge(fall.Menge.Wert, einheit)}{(b.Preismenge == 1m ? "" : $" ÷ {Preistext.Zahl(b.Preismenge)}")}", Preistext.Geld(b.Warenwert, w)));
        if (b.Positionswert > b.Warenwert)
        {
            schritte.Add(new("Mindestpreis", $"{Preistext.Geld(b.Warenwert, w)} liegen darunter", Preistext.Geld(b.Positionswert, w)));
        }
        return schritte;
    }

    private static string Grund(Preisfall fall, List<Preisblatt> wirksam, List<Preisblatt> gueltig)
    {
        var tag = Preistext.Tag(fall.Stichtag);
        if (gueltig.Count == 0)
        {
            return wirksam.Where(b => b.Kunde is null).MaxBy(b => b.GueltigBis) is { } alt
                ? $"Am {tag} gilt keine Preisliste; {alt.Name} ist seit {Preistext.Tag(alt.GueltigBis!.Value)} abgelaufen."
                : $"Am {tag} gilt keine Preisliste.";
        }
        var a = fall.Artikel;
        // Nur beim Zuschnitt nach Maß: Es gibt einen Preis, aber für die ganze Platte.
        if (a.NachMass && Suche(a with { NachMass = false }, gueltig, abgelaufen: false) is { } ganze)
        {
            return $"{ganze.Blatt.Name}, Zeile {ganze.Zeile.Nr} nennt nur einen Preis je {Einheiten.Anzeige(ganze.Zeile.Basis)}. Ein Zuschnitt braucht einen Preis je kg oder m².";
        }
        if (gueltig.SelectMany(b => b.Zeilen.Where(z => z.Artikel == a.Nummer).Select(z => $"{b.Name}, Zeile {z.Nr} (Index {z.Index})")).ToList() is { Count: > 0 } andere)
        {
            return $"Für Artikel {a.Nummer} {(a.Index is null ? "ohne Index" : $"Index {a.Index}")} gibt es keinen Preis, nur für andere: {string.Join("; ", andere)}.";
        }
        var gruppe = a.Werkstoff is null ? "" : $" und keine für {string.Join(", ", new[] { a.Werkstoff, a.Sorte, a.Form, a.Farbe, a.DickeMm is { } d ? Preistext.Menge(d, "MM") : null }.Where(x => x is not null))}";
        var zeile = a.Nummer.Length == 0 ? gruppe.Replace(" und keine für ", "", StringComparison.Ordinal) : $"Artikel {a.Nummer}{gruppe}";
        return $"In {string.Join(", ", gueltig.Select(b => b.Name))} steht keine Zeile für {zeile}.";
    }

    private static Preisergebnis Kein(string grund) => new(null, grund, [], []);
}

/// <summary>Standardpreis je Preismenge einer Menge. Alles null: Es gibt keinen; <paramref name="Fehler"/>: Es gibt einen, er lässt sich aber nicht in die gefragte Einheit umrechnen.</summary>
/// <param name="Betrag">Gerundet, wie ihn die Preisauskunft nennt.</param>
internal sealed record Standardpreis(decimal? Betrag, decimal? Genau, string? Waehrung, string? Stelle, string? Fehler)
{
    public static Standardpreis Keiner { get; } = new(null, null, null, null, null);
}
