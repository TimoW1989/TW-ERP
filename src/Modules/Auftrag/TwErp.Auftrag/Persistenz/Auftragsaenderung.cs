using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Änderung nach der Bestätigung (Konzept Auftrag, 8): Der Antrag rechnet auf einer Kopie, der Auftrag selbst bleibt bis zur Bestätigung unberührt. Preise ändern sich dabei nie still.
/// </summary>
internal sealed partial class Auftragsdienst
{
    /// <summary>Preisgrund, wenn der vereinbarte Preis trotz anderer Menge bleibt; nur intern.</summary>
    public const string PreisWieVereinbart = "Preis bleibt wie vereinbart";

    /// <summary>Der bisherige und der geänderte Auftrag; beide nur gelesen.</summary>
    public async Task<(AuftragEintrag Alt, AuftragEintrag Neu)?> PaarAsync(string nummer, CancellationToken ct) =>
        await LadeAsync(nummer, true, ct) is { } alt && await LadeAsync(nummer, true, ct) is { } neu ? (alt, neu) : null;

    /// <summary>Wendet die Eingabe auf die Kopie <paramref name="neu"/> an. <paramref name="zusage"/>: Termin aus einer Rückfrage; er gilt für die Positionen, deren Wunschtermin auf ihm steht.</summary>
    /// <returns>Die geänderten Positionen, Feldfehler, und ob das Recht für Preise von Hand fehlt.</returns>
    public async Task<(Antragswerte Werte, Dictionary<string, string> Fehler, bool PreisOhneRecht)> AenderungAsync(AuftragEintrag alt, AuftragEintrag neu, AenderungEingabe e, TerminvorschlagEintrag? zusage, bool nurRechnen, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        Text(fehler, "grund", e.Grund, Auftragsregeln.GrundMaxLaenge);
        if (!Enum.IsDefined(e.Ausloeser))
        {
            fehler["ausloeser"] = "Bitte aus der Liste wählen.";
        }
        var eingaben = e.Positionen ?? [];
        if (eingaben.Count + alt.Positionen.Count > Auftragsregeln.PositionenMax + eingaben.Count(x => x.Neu is null) || eingaben.Where(x => x.Neu is null).GroupBy(x => x.Id).Any(g => g.Count() > 1))
        {
            fehler["positionen"] = $"Höchstens {Auftragsregeln.PositionenMax} Positionen, jede nur einmal.";
            return (new([], alt.Zuschlaege, []), fehler, false);
        }
        var artikel = await ArtikelAsync(eingaben.Select(x => Auftragsregeln.Leer(x.Artikel)).Concat(alt.Positionen.Select(p => p.Artikel)), ct);
        List<Antragsposition> zeilen = [];
        var (vonHand, zaehlt) = (false, false);
        for (var i = 0; i < eingaben.Count; i++)
        {
            var (x, feld) = (eingaben[i], $"positionen[{i}]");
            if (x.Neu is not null)
            {
                continue;
            }
            if (alt.Positionen.FirstOrDefault(p => p.Id == x.Id) is not { } vorher)
            {
                fehler[$"{feld}.id"] = "Diese Position gibt es nicht.";
                continue;
            }
            var p = neu.Positionen.First(y => y.Id == vorher.Id);
            var ergebnis = await AendernAsync(alt, neu, vorher, p, x, e, zusage, artikel, feld, fehler, ct);
            vonHand |= ergebnis.VonHand;
            zaehlt |= ergebnis.Zaehlt;
            if (ergebnis.Zeile is { } zeile)
            {
                zeilen.Add(zeile);
            }
        }
        if (eingaben.Any(x => x.Neu is not null))
        {
            var (neue, geaendert) = await ZusaetzlicheAsync(neu, eingaben, nurRechnen, fehler, ct);
            zeilen.AddRange(neue);
            vonHand |= geaendert;
            zaehlt |= neue.Count > 0;
        }
        Laufzeit(alt, neu, e, fehler);
        IReadOnlyList<string> hinweise = [];
        var ueberzogen = 0m;
        if (fehler.Count == 0)
        {
            // Ein neuer Termin allein rechnet nichts neu; der Betrag bleibt auf den Cent.
            await WerkstoffMerkenAsync(neu, ct);
            hinweise = zaehlt ? await preise.ZuschlaegeAsync(neu, ct) : [];
            neu.Rechnen();
            (var fragen, ueberzogen) = await AbrufmengeAsync(neu, e, nurRechnen, fehler, ct);
            hinweise = [.. fragen, .. hinweise];
        }
        return (new(zeilen, neu.Zuschlaege, hinweise, neu.LaufzeitBis == alt.LaufzeitBis ? null : neu.LaufzeitBis, ueberzogen), fehler, vonHand && !await rechte.HatAsync(AuftragBerechtigungen.PreisAendern, ct));
    }

    private async Task<(Antragsposition? Zeile, bool VonHand, bool Zaehlt)> AendernAsync(AuftragEintrag alt, AuftragEintrag neu, PositionEintrag vorher, PositionEintrag p, AenderungPositionEingabe x, AenderungEingabe e, TerminvorschlagEintrag? zusage,
        Dictionary<string, Material.Contracts.ArtikelInfo> artikel, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        var teile = neu.Zu(p);
        var geliefert = teile.Sum(t => t.Geliefert);
        if (p.Status is not (Positionsstatus.Bestaetigt or Positionsstatus.Teilgeliefert) || p.Art == Auftragspositionsart.Text)
        {
            fehler[$"{feld}.id"] = p.Status == Positionsstatus.Storniert ? $"Position {p.Nummer} ist storniert." : p.Art == Auftragspositionsart.Text ? $"Position {p.Nummer} ist ein Text." : $"Position {p.Nummer} ist geliefert und lässt sich nicht mehr ändern. Mehr davon ist eine neue Position.";
            return default;
        }
        var vorherFehler = fehler.Count;
        if (x.Storno is { } grund)
        {
            if (!Enum.IsDefined(grund))
            {
                fehler[$"{feld}.storno"] = "Bitte den Grund wählen.";
                return default;
            }
            p.Stornogrund = Stornotext(grund);
            if (geliefert == 0)
            {
                p.Status = Positionsstatus.Storniert;
                await RahmengrenzenAsync(neu, vorher, p, x, feld, fehler, ct);
                return fehler.Count > vorherFehler ? default : (new(p, teile, Storno: grund), false, true);
            }
            // Geliefertes bleibt bestellt; storniert ist nur, was noch fehlt.
            foreach (var t in teile)
            {
                if (t.Geliefert > 0)
                {
                    t.Menge = t.Geliefert;
                }
                else
                {
                    neu.Einteilungen.Remove(t);
                }
            }
            p.Menge = geliefert;
        }
        else
        {
            Ware(p, x, geliefert, artikel, feld, fehler);
            Teilen(neu, p, x, feld, fehler);
            await RahmengrenzenAsync(neu, vorher, p, x, feld, fehler, ct);
        }
        if (fehler.Count > vorherFehler)
        {
            return default;
        }
        var ware = p.Menge != vorher.Menge || p.Artikel != vorher.Artikel || p.ArtikelIndex != vorher.ArtikelIndex;
        var (preisfrage, vonHand) = await PreisAsync(neu, vorher, p, x, e, ware, feld, fehler, ct);
        p.Rechnen();
        if (p.Artikel != vorher.Artikel || p.ArtikelIndex != vorher.ArtikelIndex)
        {
            p.Angaben = null;
        }
        else if (p.Menge != vorher.Menge)
        {
            p.Angaben = await dienste.GetRequiredService<Auftragsangaben>().ZurMengeAsync(neu, vorher, p, ct);
        }
        var zugesagt = false;
        if (Auftragsregeln.Liefert(p.Art) && x.Storno is null)
        {
            await VorschlagenAsync(alt, neu, vorher, p, ct);
            zugesagt = !ware && zusage is not null && x.Wunschtermin == zusage.Termin && Zusagen(neu, p, zusage);
        }
        var anders = zugesagt || ware || p.Preis != vorher.Preis || p.Preiseinheit != vorher.Preiseinheit || preisfrage || Warentext(alt, vorher) != Warentext(neu, p);
        return anders ? (new(p, neu.Zu(p), PreisBleibt: x.PreisBleibt, Preisfrage: preisfrage, Storno: x.Storno), vonHand, ware || p.Preis != vorher.Preis) : default;
    }

    public static string Stornotext(Stornogrund grund) => grund switch
    {
        Stornogrund.BedarfEntfallen => "Bedarf entfallen",
        Stornogrund.Termin => "Termin",
        Stornogrund.Preis => "Preis",
        Stornogrund.Fehlbestellung => "Fehlbestellung",
        _ => "Sonstiges",
    };

    /// <summary>Menge, Artikel und Index. Weniger als geliefert geht nicht, und was geliefert ist, bleibt dasselbe Teil.</summary>
    private static void Ware(PositionEintrag p, AenderungPositionEingabe x, decimal geliefert, Dictionary<string, Material.Contracts.ArtikelInfo> artikel, string feld, Dictionary<string, string> fehler)
    {
        var nummer = Auftragsregeln.Leer(x.Artikel) ?? p.Artikel;
        var index = Auftragsregeln.Leer(x.Index);
        if (nummer != p.Artikel || (index is not null && !Abgleichregel.Gleich(index, p.ArtikelIndex)))
        {
            var mitArtikel = p.Art is Auftragspositionsart.Fertigteil or Auftragspositionsart.Artikel;
            if (geliefert > 0)
            {
                fehler[$"{feld}.{(nummer != p.Artikel ? "artikel" : "index")}"] = $"Von Position {p.Nummer} ist schon geliefert. Ein anderes Teil oder ein anderer Index ist eine neue Position.";
            }
            else if (!mitArtikel && (p.Art != Auftragspositionsart.Frei || nummer != p.Artikel))
            {
                fehler[$"{feld}.artikel"] = "Hier lässt sich kein anderer Artikel wählen. Bitte die Position stornieren und neu anlegen.";
            }
            else if (!mitArtikel)
            {
                p.ArtikelIndex = Text(fehler, $"{feld}.index", index, Auftragsregeln.SchluesselMaxLaenge);
            }
            else if (nummer is null || artikel.GetValueOrDefault(nummer) is not { } info)
            {
                fehler[$"{feld}.artikel"] = $"Den Artikel {nummer} gibt es nicht.";
            }
            else
            {
                var bekannt = info.Indizes?.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase))?.Index;
                if (index is not null && bekannt is null)
                {
                    fehler[$"{feld}.index"] = $"Index {index} gibt es am Artikel {info.Nummer} nicht.";
                    return;
                }
                if (nummer != p.Artikel)
                {
                    (p.Bezeichnung, p.BezeichnungEn, p.Zeichnungsnummer, p.KundenSachnummer, p.Artikelgrund, p.GewichtKg) = (Auftragsregeln.Kurz(info.Bezeichnung, Auftragsregeln.BezeichnungMaxLaenge)!, null, info.Zeichnungsnummer, null, null, null);
                    (p.Artikel, p.Art, p.Werkstoff, p.Oberflaeche) = (info.Nummer, Artikelart(info), null, null);
                    // Das Angebot nannte ein anderes Teil: Sein Preis gilt hier nicht.
                    (p.Angebotsposition, p.Kalkulation, p.Kalkulationsversion) = (null, null, null);
                    p.ArtikelIndex = bekannt ?? info.AktuellerIndex;
                }
                else
                {
                    p.ArtikelIndex = bekannt;
                }
            }
        }
        if (x.Menge is not { } menge || menge == p.Menge)
        {
            return;
        }
        if (p.Art == Auftragspositionsart.Einmalkosten)
        {
            fehler[$"{feld}.menge"] = "Einmalige Kosten haben immer die Menge 1.";
        }
        else if (Auftragsregeln.Mengenfehler(menge, p.Einheit) is { } meldung)
        {
            fehler[$"{feld}.menge"] = meldung;
        }
        else if (menge < geliefert)
        {
            fehler[$"{feld}.menge"] = $"Geliefert sind schon {Auftragsregeln.Zahl(geliefert)}; weniger geht nicht.";
        }
        else
        {
            p.Menge = menge;
        }
    }

    /// <summary>Teillieferungen und Wunschtermine. Eine Nummer bleibt bei ihrer Teillieferung, denn Folgebelege verweisen darauf.</summary>
    private static void Teilen(AuftragEintrag neu, PositionEintrag p, AenderungPositionEingabe x, string feld, Dictionary<string, string> fehler)
    {
        // Ein Rahmen hat keine Teillieferungen.
        if (!Auftragsregeln.Liefert(p.Art) || neu.Art == Auftragsart.Rahmen)
        {
            return;
        }
        var heute = Heute();
        var teile = neu.Zu(p);
        if (x.Einteilungen is not { Count: > 0 } soll)
        {
            var letzte = teile.LastOrDefault(t => !t.Erledigt) ?? teile[^1];
            var rest = p.Menge - teile.Where(t => t != letzte).Sum(t => t.Menge);
            if (rest <= 0 || rest < letzte.Geliefert)
            {
                fehler[$"{feld}.menge"] = "Diese Menge passt nicht zu den Teillieferungen. Bitte die Teillieferungen anpassen.";
                return;
            }
            letzte.Menge = rest;
            if (x.Wunschtermin is { } wunsch && wunsch != letzte.Wunschtermin)
            {
                if (wunsch < heute)
                {
                    fehler[$"{feld}.wunschtermin"] = "Der Termin liegt in der Vergangenheit.";
                }
                letzte.Wunschtermin = wunsch;
            }
            return;
        }
        if (Lieferregel.Einteilungsfehler(p.Menge, [.. soll.Select(s => s.Menge)], p.Einheit) is { } meldung)
        {
            fehler[$"{feld}.einteilungen"] = meldung;
            return;
        }
        var nummer = teile.Max(t => t.Nummer);
        List<EinteilungEintrag> bleiben = [];
        foreach (var s in soll)
        {
            var t = teile.FirstOrDefault(y => y.Nummer == s.Nummer && !bleiben.Contains(y));
            if (t is null)
            {
                t = new() { Id = Guid.CreateVersion7(), AuftragId = neu.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Nummer = ++nummer };
                neu.Einteilungen.Add(t);
            }
            else if (s.Menge < t.Geliefert || (t.Erledigt && s.Menge != t.Menge))
            {
                fehler[$"{feld}.einteilungen"] = $"Von Teillieferung {t.Nummer} sind schon {Auftragsregeln.Zahl(t.Geliefert)} geliefert; sie lässt sich nicht verkleinern.";
            }
            if (s.Wunschtermin != t.Wunschtermin && s.Wunschtermin < heute)
            {
                fehler[$"{feld}.einteilungen"] = "Ein Termin liegt in der Vergangenheit.";
            }
            (t.Menge, t.Wunschtermin) = (s.Menge!.Value, s.Wunschtermin ?? t.Wunschtermin);
            bleiben.Add(t);
        }
        foreach (var weg in teile.Except(bleiben))
        {
            if (weg.Geliefert > 0)
            {
                fehler[$"{feld}.einteilungen"] = $"Teillieferung {weg.Nummer} ist schon geliefert und lässt sich nicht entfernen.";
            }
            neu.Einteilungen.Remove(weg);
        }
    }

    /// <summary>
    /// Der Preis nach der Änderung. Gilt für die neue Menge ein anderer als vereinbart, bleibt die Frage offen, bis jemand entscheidet. Ohne Preis zum Vergleich gilt dasselbe: Der alte galt für eine andere Menge.
    /// </summary>
    private async Task<(bool Preisfrage, bool VonHand)> PreisAsync(AuftragEintrag neu, PositionEintrag vorher, PositionEintrag p, AenderungPositionEingabe x, AenderungEingabe e, bool ware, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        var handgrund = Text(fehler, $"{feld}.preisgrund", x.Preisgrund, Auftragsregeln.GrundMaxLaenge) ?? Auftragsregeln.Leer(e.Grund) ?? (e.Ausloeser == Aenderungsausloeser.Kunde ? "Änderung auf Wunsch des Kunden" : "Änderung durch uns");
        if (x.VonHand && (x.Preis is not (> 0m and <= Auftragsregeln.PreisMax) || decimal.Round(x.Preis.Value, 2) != x.Preis))
        {
            fehler[$"{feld}.preis"] = "Größer als 0, höchstens zwei Nachkommastellen.";
            return default;
        }
        if (!ware)
        {
            if (!x.VonHand || x.Preis == vorher.Preis)
            {
                return default;
            }
            (p.Preis, p.Preisquelle, p.Preisgrund) = (x.Preis, Auftragspreisquelle.Hand, handgrund);
            return (false, true);
        }
        p.Preisquelle = Auftragspreisquelle.Keine;
        if (p is { Art: Auftragspositionsart.Zuschnitt, Artikel: null })
        {
            p.Preisstand = null;
            await preise.HolenAsync(neu, p, ct);
        }
        else
        {
            await NeuBepreisenAsync(neu, p, ct);
        }
        if (Preisstand.Aus(p.Preisstand) is { } neuerStand && Preisstand.Aus(vorher.Preisstand)?.Artikelwerkstoff is { } werkstoff)
        {
            p.Preisstand = (neuerStand with { Artikelwerkstoff = werkstoff }).AlsJson();
        }
        var (fund, je) = (p.Fundpreis, p.Preiseinheit);
        var gleich = fund is { } f && vorher.Preis is { } b && f * vorher.Preiseinheit == b * je;
        if (!x.VonHand && !gleich && fund is not null && x.PreisBleibt == false)
        {
            return default;
        }
        // Verglichen und gerechnet wird in der Preiseinheit, die in der Bestätigung steht.
        var genau = fund * vorher.Preiseinheit / je;
        p.Fundpreis = genau is { } neuer ? decimal.Round(neuer, 2, MidpointRounding.AwayFromZero) : null;
        Umrechnen(p, je, vorher.Preiseinheit, genau);
        if (x.VonHand && x.Preis != vorher.Preis)
        {
            (p.Preis, p.Preisquelle, p.Preisgrund) = (x.Preis, Auftragspreisquelle.Hand, handgrund);
            return (false, true);
        }
        p.Preis = vorher.Preis;
        if (gleich)
        {
            (p.Preisquelle, p.Preisgrund) = (Fundquelle(p), null);
            return default;
        }
        (p.Preisquelle, p.Preisgrund) = (Auftragspreisquelle.Hand, PreisWieVereinbart);
        return (x.PreisBleibt != true && !x.VonHand, false);
    }

    /// <summary>Was die Freigabe mit dem gefundenen Preis vergleicht, gilt zur selben Preiseinheit wie er, ungerundet: 4,45 je 100 sind 0,0445 je Stück und nicht 0,04.</summary>
    private static void Umrechnen(PositionEintrag p, int von, int nach, decimal? genau)
    {
        p.Preiseinheit = nach;
        if (von == nach || Preisstand.Aus(p.Preisstand) is not { } stand)
        {
            return;
        }
        decimal? Je(decimal? preis) => preis * nach / von;
        p.Preisstand = (stand with { FundGenau = genau == p.Fundpreis ? null : genau, VorNachlass = Je(stand.VorNachlass), Vereinbarung = stand.Vereinbarung is { } v ? v with { Standard = Je(v.Standard) } : null }).AlsJson();
    }

    /// <summary>
    /// Zugesagte Tage nach der Änderung: Wer nichts verlangt, was die Zusage berührt, behält sie. Zuschnitte und Lagerartikel sagt der Vertrieb wie vor der Bestätigung selbst zu, den Rest nennt die Arbeitsvorbereitung.
    /// </summary>
    private async Task VorschlagenAsync(AuftragEintrag alt, AuftragEintrag neu, PositionEintrag vorher, PositionEintrag p, CancellationToken ct)
    {
        var heute = Heute();
        var selbst = (await termine.EinstellungAsync(ct)).Selbst(p.Art);
        foreach (var t in neu.Zu(p).Where(t => !t.Erledigt))
        {
            var bisher = alt.Einteilungen.FirstOrDefault(y => y.Id == t.Id);
            var vonVorn = VonVorn(vorher, p, bisher, t);
            if (bisher is not null && !vonVorn && t.Wunschtermin == bisher.Wunschtermin)
            {
                continue;
            }
            Verschieben(neu, t, null, null, Benutzername);
            if (!selbst || await termine.FruehesterAsync(neu, p, vonVorn ? heute : ErsteBestaetigung(alt), ct) is not { } fruehester)
            {
                continue;
            }
            Verschieben(neu, t, await termine.VorschlagAsync(fruehester < heute ? heute : fruehester, t.Wunschtermin ?? bisher?.BestaetigterTermin, ct), null, Benutzername);
        }
    }

    /// <summary>Den in der Rückfrage zugesagten Tag eintragen; die Arbeitsvorbereitung hat ihn schon genannt und wird nicht noch einmal gefragt. false = er steht schon da.</summary>
    private static bool Zusagen(AuftragEintrag neu, PositionEintrag p, TerminvorschlagEintrag zusage)
    {
        if (neu.Zu(p).LastOrDefault(t => !t.Erledigt) is not { } t || t.Wunschtermin != zusage.Termin || t.BestaetigterTermin == zusage.Termin)
        {
            return false;
        }
        Verschieben(neu, t, zusage.Termin, Terminvorschlaege.Grund(null, zusage.Rueckfrage), zusage.Von);
        return true;
    }

    /// <summary>Mehr Stück, ein anderes Teil oder eine neue Position: Die Lieferzeit beginnt heute. Sonst zählt sie seit der ersten Bestätigung.</summary>
    private static bool VonVorn(PositionEintrag? vorher, PositionEintrag p, EinteilungEintrag? bisher, EinteilungEintrag t) =>
        vorher is null || p.Artikel != vorher.Artikel || p.ArtikelIndex != vorher.ArtikelIndex || (p.Menge > vorher.Menge && (bisher is null || t.Menge > bisher.Menge));

    private static DateOnly ErsteBestaetigung(AuftragEintrag alt) => alt.Bestaetigungen.Select(b => b.Datum).DefaultIfEmpty(Heute()).Min();

    /// <summary>Tag einer Kopie; die Historie entsteht erst, wenn der Antrag bestätigt ist.</summary>
    private static void Verschieben(AuftragEintrag a, EinteilungEintrag t, DateOnly? termin, string? grund, string von)
    {
        Termindienst.Setzen(a, t, termin, grund, von);
        t.Hinweis = grund;
    }

    /// <summary>Positionen, die dazukommen, mit denselben Regeln wie vor der Bestätigung. Ihr Preis richtet sich nach dem Tag des Antrags, nicht nach der alten Bestellung.</summary>
    private async Task<(IReadOnlyList<Antragsposition> Neue, bool VonHand)> ZusaetzlicheAsync(AuftragEintrag neu, IReadOnlyList<AenderungPositionEingabe> eingaben, bool nurRechnen, Dictionary<string, string> fehler, CancellationToken ct)
    {
        var heute = Heute();
        var stellen = Enumerable.Range(0, eingaben.Count).Where(i => eingaben[i].Neu is not null).ToList();
        var dazu = new AuftragEintrag { Id = neu.Id, Partner = neu.Partner, Kunde = neu.Kunde, Waehrung = neu.Waehrung, Sprache = neu.Sprache, Eingang = heute, Bestelldatum = heute, Zuschlagstag = heute, Grenzen = neu.Grenzen, Art = neu.Art };
        Dictionary<string, string> meldungen = [];
        var vonHand = await PositionenAsync(dazu, [.. stellen.Select(i => eingaben[i].Neu! with { Id = null })], nurRechnen, meldungen, ct);
        foreach (var (feld, text) in meldungen)
        {
            var ende = feld.IndexOf(']', StringComparison.Ordinal);
            fehler[ende > 11 && int.TryParse(feld.AsSpan(11, ende - 11), CultureInfo.InvariantCulture, out var nr) ? $"positionen[{stellen[nr]}].neu{feld[(ende + 1)..]}" : feld] = text;
        }
        if (meldungen.Count > 0)
        {
            return ([], vonHand);
        }
        List<Antragsposition> neue = [];
        foreach (var p in dazu.Geordnet.ToList())
        {
            p.Nummer = Auftragsregeln.NaechsteNummer(neu.Positionen.Select(y => y.Nummer));
            p.Status = Positionsstatus.Bestaetigt;
            neu.Positionen.Add(p);
            foreach (var t in dazu.Zu(p))
            {
                t.Positionsnummer = p.Nummer;
                neu.Einteilungen.Add(t);
                if (await termine.SelbstzusageAsync(neu, p, t, heute, ct) is { } tag)
                {
                    Verschieben(neu, t, tag, null, Benutzername);
                }
            }
            neue.Add(new(p, neu.Zu(p), Neu: true));
        }
        return (neue, vonHand);
    }

    // ---- Anwenden ----

    /// <summary>Grund im Terminverlauf, den auch die Arbeitsvorbereitung liest. Der Vermerk am Antrag gehört nicht dorthin: Er nennt oft Preise und ist geschützt.</summary>
    private const string Terminanlass = "Auftragsänderung";

    /// <summary>Schreibt gesicherte Werte in den Auftrag: in eine Kopie zum Ansehen oder in den Auftrag selbst, wenn bestätigt wird. Geliefertes stammt immer aus dem Auftrag, nie aus dem Antrag.</summary>
    /// <returns>Meldung, wenn die Werte nicht mehr passen, weil inzwischen geliefert wurde.</returns>
    public static string? Anwenden(AuftragEintrag a, Antragswerte werte, string von)
    {
        foreach (var w in werte.Positionen)
        {
            var q = w.Position;
            if (w.Neu)
            {
                a.Positionen.Add(q);
                foreach (var t in w.Einteilungen)
                {
                    a.Einteilungen.Add(t);
                }
                continue;
            }
            if (a.Positionen.FirstOrDefault(y => y.Id == q.Id) is not { } p)
            {
                return $"Position {q.Nummer} gibt es nicht mehr.";
            }
            var geliefert = a.Zu(p).Sum(t => t.Geliefert);
            if (p.Status is not (Positionsstatus.Bestaetigt or Positionsstatus.Teilgeliefert) || (geliefert > 0 && (q.Status == Positionsstatus.Storniert || q.Artikel != p.Artikel || q.ArtikelIndex != p.ArtikelIndex)) || geliefert > q.Menge)
            {
                return $"Von Position {p.Nummer} ist inzwischen geliefert worden. Bitte die Änderung anpassen.";
            }
            Uebertragen(q, p);
            if (q.Status == Positionsstatus.Storniert)
            {
                p.Status = Positionsstatus.Storniert;
                foreach (var t in a.Zu(p))
                {
                    t.Erledigt = true;
                    t.Version++;
                }
                continue;
            }
            foreach (var weg in a.Zu(p).Where(t => w.Einteilungen.All(y => y.Id != t.Id)))
            {
                if (weg.Geliefert > 0)
                {
                    return $"Teillieferung {weg.Nummer} zu Position {p.Nummer} ist inzwischen geliefert worden. Bitte die Änderung anpassen.";
                }
                a.Einteilungen.Remove(weg);
            }
            foreach (var s in w.Einteilungen)
            {
                if (a.Einteilungen.FirstOrDefault(t => t.Id == s.Id) is not { } t)
                {
                    a.Einteilungen.Add(s);
                    continue;
                }
                if (t.Geliefert > s.Menge)
                {
                    return $"Von Teillieferung {t.Nummer} zu Position {p.Nummer} ist inzwischen mehr geliefert worden. Bitte die Änderung anpassen.";
                }
                if (t.Menge == s.Menge && t.Wunschtermin == s.Wunschtermin && t.BestaetigterTermin == s.BestaetigterTermin)
                {
                    continue;
                }
                if (t.Wunschtermin != s.Wunschtermin)
                {
                    a.Terminhistorie.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, EinteilungId = t.Id, Art = Terminart.Wunsch, Alt = t.Wunschtermin, Neu = s.Wunschtermin, Grund = Terminanlass, Von = von, Am = DateTimeOffset.UtcNow });
                }
                if (t.BestaetigterTermin != s.BestaetigterTermin)
                {
                    Termindienst.Setzen(a, t, s.BestaetigterTermin, s.Hinweis ?? Terminanlass, s.ZugesagtVon ?? von);
                    t.Hinweis = s.Hinweis;
                }
                (t.Menge, t.Wunschtermin) = (s.Menge, s.Wunschtermin);
                // Bestellt sind jetzt genau die gelieferten: Es fehlt nichts mehr.
                t.Erledigt |= t.Geliefert > 0 && t.Geliefert == t.Menge;
                t.Version++;
            }
        }
        a.LaufzeitBis = werte.LaufzeitBis ?? a.LaufzeitBis;
        a.Zuschlaege = werte.Zuschlaege;
        a.Rechnen();
        return null;
    }

    /// <summary>Alles, was ein Antrag an einer bestehenden Position ändern kann.</summary>
    private static void Uebertragen(PositionEintrag von, PositionEintrag nach)
    {
        (nach.Art, nach.Angebotsposition, nach.Artikel, nach.Artikelgrund, nach.ArtikelIndex) = (von.Art, von.Angebotsposition, von.Artikel, von.Artikelgrund, von.ArtikelIndex);
        (nach.Bezeichnung, nach.BezeichnungEn, nach.Zeichnungsnummer, nach.KundenSachnummer) = (von.Bezeichnung, von.BezeichnungEn, von.Zeichnungsnummer, von.KundenSachnummer);
        (nach.Werkstoff, nach.Oberflaeche, nach.GewichtKg, nach.Angaben, nach.Stornogrund) = (von.Werkstoff, von.Oberflaeche, von.GewichtKg, von.Angaben, von.Stornogrund);
        (nach.Menge, nach.Preis, nach.Preiseinheit, nach.Wert) = (von.Menge, von.Preis, von.Preiseinheit, von.Wert);
        (nach.Preisquelle, nach.Fundpreis, nach.Preisgrund, nach.Preisstand, nach.Kalkulation, nach.Kalkulationsversion) = (von.Preisquelle, von.Fundpreis, von.Preisgrund, von.Preisstand, von.Kalkulation, von.Kalkulationsversion);
    }

    /// <summary>Hat sich an der Ware nichts geändert, gelten Stand und Termine der Arbeitsvorbereitung weiter.</summary>
    public static void Zusagenuebernehmen(AuftragEintrag neu, Antragswerte bisher)
    {
        foreach (var t in bisher.Positionen.SelectMany(w => w.Einteilungen).Where(t => t.BestaetigterTermin is not null))
        {
            if (neu.Einteilungen.FirstOrDefault(y => (y.Positionsnummer, y.Nummer) == (t.Positionsnummer, t.Nummer) && !y.Erledigt) is { } y)
            {
                (y.BestaetigterTermin, y.HinfaelligerTermin, y.Hinweis, y.ZugesagtVon, y.ZugesagtAm) = (t.BestaetigterTermin, null, t.Hinweis, t.ZugesagtVon, t.ZugesagtAm);
            }
        }
    }

    /// <summary>Aufträge mit offenem Antrag, für Aufgaben.</summary>
    public async Task<IReadOnlyList<AuftragEintrag>> MitAntragAsync(IReadOnlyCollection<string>? nummern, CancellationToken ct)
    {
        var abfrage = db.Auftraege.AsNoTracking().Include(a => a.Einteilungen).Include(a => a.Antraege.Where(x => x.Status == AenderungsantragEintrag.Offen)).AsSplitQuery().Where(a => a.Antraege.Any(x => x.Status == AenderungsantragEintrag.Offen));
        return await (nummern is null ? abfrage : abfrage.Where(a => nummern.Contains(a.Nummer))).OrderBy(a => a.Nummer).ToListAsync(ct);
    }

    /// <summary>Aufträge, deren geänderte oder stornierte Fassung bestätigt, aber noch nicht als versendet gemeldet ist, für Aufgaben. Die erste Bestätigung versendet, wer sie gerade ausgibt.</summary>
    public async Task<IReadOnlyList<AuftragEintrag>> UnversendetGeaenderteAsync(IReadOnlyCollection<string>? nummern, CancellationToken ct)
    {
        var abfrage = db.Auftraege.AsNoTracking().Include(a => a.Einteilungen).Include(a => a.Bestaetigungen).Include(a => a.Antraege.Where(x => x.Status == AenderungsantragEintrag.Offen)).AsSplitQuery()
            .Where(a => a.Bestaetigungen.Any(b => b.Nummer > 1 && b.VersendetAm == null && !a.Bestaetigungen.Any(c => c.Nummer > b.Nummer)));
        return await (nummern is null ? abfrage : abfrage.Where(a => nummern.Contains(a.Nummer))).OrderBy(a => a.Nummer).ToListAsync(ct);
    }

    /// <summary>Über- und Unterlieferung und Teillieferung nach den Vorgaben des Kunden; ohne Vorgabe zählt die bestellte Menge genau.</summary>
    public async Task<Liefervorgabe> LiefervorgabeAsync(AuftragEintrag a, string? artikel, CancellationToken ct)
    {
        var vorgaben = Kunden is { } kunden ? await kunden.VorgabenAsync(new(a.Partner, Artikel: artikel), ct) : [];
        decimal Prozent(Vorgabeart art) => vorgaben.FirstOrDefault(v => v.Art == art) is { } v && decimal.TryParse(v.Wert, NumberStyles.Number, CultureInfo.InvariantCulture, out var zahl) ? zahl : 0m;
        return new(Prozent(Vorgabeart.Ueberlieferung), Prozent(Vorgabeart.Unterlieferung), vorgaben.Any(v => v is { Art: Vorgabeart.Teillieferung, Wert: "Gesperrt" }));
    }

    // ---- Was der Antrag verlangt ----

    /// <summary>Was die Arbeitsvorbereitung an einer Position angeht: Ware, Menge, Aufteilung und Wunschtermine, kein Preis und kein zugesagter Tag.</summary>
    private static string Warentext(AuftragEintrag a, PositionEintrag p) => string.Create(CultureInfo.InvariantCulture,
        $"{p.Nummer}|{p.Status == Positionsstatus.Storniert}|{p.Artikel}|{p.ArtikelIndex}|{p.Menge:0.######}|{string.Join(';', a.Zu(p).Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.Menge:0.######}@{t.Wunschtermin:yyyy-MM-dd}")))}");

    public static string Warenstand(AuftragEintrag neu, Antragswerte werte) => Abgleichregel.Stand(werte.Positionen.Select(w => neu.Positionen.First(p => p.Id == w.Position.Id)).OrderBy(p => p.Nummer).Select(p => Warentext(neu, p)));

    /// <summary>
    /// Fragt die Arbeitsvorbereitung, wenn die Änderung ein Teil betrifft, das sie fertigt, wenn storniert wird oder wenn ein Tag fehlt, den der Vertrieb nicht selbst zusagt. Ein geänderter Preis geht sie nichts an.
    /// </summary>
    public async Task<bool> BrauchtStandAsync(AuftragEintrag alt, AuftragEintrag neu, Antragswerte werte, CancellationToken ct)
    {
        // Ein Rahmen beschäftigt die Fertigung nicht; das tun erst seine Abrufe.
        if (neu.Art == Auftragsart.Rahmen)
        {
            return false;
        }
        var einstellung = await termine.EinstellungAsync(ct);
        return werte.Positionen.Any(w =>
        {
            var p = neu.Positionen.First(y => y.Id == w.Position.Id);
            if (!Auftragsregeln.Liefert(p.Art) || (alt.Positionen.FirstOrDefault(y => y.Id == p.Id) is { } vorher && Warentext(alt, vorher) == Warentext(neu, p)))
            {
                return false;
            }
            return w.Storno is not null || !einstellung.Selbst(p.Art) || neu.Zu(p).Any(t => t.BestaetigterTermin is null && !Termindienst.NachMaterialeingang(p));
        });
    }

    /// <summary>Frühester Tag, den die Arbeitsvorbereitung zur Änderung ohne Grund zusagen kann. Ein schon zugesagter Tag gilt weiter, wenn die Lieferzeit nicht neu beginnt; null = lässt sich nicht rechnen.</summary>
    public async Task<DateOnly?> StandfruehesterAsync(AuftragEintrag alt, AuftragEintrag neu, PositionEintrag p, EinteilungEintrag t, CancellationToken ct)
    {
        var heute = Heute();
        var bisher = alt.Einteilungen.FirstOrDefault(y => y.Id == t.Id);
        var vonVorn = VonVorn(alt.Positionen.FirstOrDefault(y => y.Id == p.Id), p, bisher, t);
        if (await termine.FruehesterAsync(neu, p, vonVorn ? heute : ErsteBestaetigung(alt), ct) is not { } tag)
        {
            return null;
        }
        tag = !vonVorn && bisher?.BestaetigterTermin is { } zugesagt && zugesagt < tag ? zugesagt : tag;
        return tag < heute ? heute : tag;
    }

    /// <summary>
    /// Tag, den die Arbeitsvorbereitung mit einem Klick zusagt: der gewünschte, sonst der bisherige, nie früher als möglich und immer ein Arbeitstag. Ohne Lieferzeit gibt es keinen Vorschlag.
    /// </summary>
    public async Task<DateOnly?> StandvorschlagAsync(AuftragEintrag alt, AuftragEintrag neu, PositionEintrag p, EinteilungEintrag t, CancellationToken ct)
    {
        if (await termine.LieferzeitAsync(neu, p, ct) is null)
        {
            return null;
        }
        var fruehester = await StandfruehesterAsync(alt, neu, p, t, ct);
        var tag = t.Wunschtermin ?? alt.Einteilungen.FirstOrDefault(y => y.Id == t.Id)?.BestaetigterTermin ?? fruehester;
        return tag is { } x ? await termine.VorschlagAsync(fruehester ?? Heute(), x, ct) : null;
    }

    /// <summary>Der Auftrag aus Sicht der Freigabe, gemessen am zuerst Vereinbarten. Was frühere Änderungen an Menge oder Teil geändert haben, steht im Vergleich ihrer Bestätigung.</summary>
    /// <param name="alt">Zuletzt bestätigter Stand; für ihn selbst ist <paramref name="a"/> derselbe.</param>
    public static Freigabefall Freigabefall(AuftragEintrag a, AuftragEintrag alt)
    {
        var frueher = alt.Bestaetigungen.SelectMany(b => Auftragsjson.Lies<List<Aenderungszeile>>(b.Aenderungen) ?? [])
            .Where(z => z.Merkmal is Aenderungsmerkmal.Menge or Aenderungsmerkmal.Artikel or Aenderungsmerkmal.Index).Select(z => z.Position).ToHashSet();
        var fall = a.Freigabefall;
        return fall with
        {
            Preise = [.. fall.Preise.Select(f =>
            {
                var p = a.Positionen.First(x => x.Nummer == f.Position);
                var bisher = alt.Positionen.FirstOrDefault(x => x.Id == p.Id);
                var anders = bisher is null || AndereWare(bisher, p);
                return f with { Vereinbart = bisher is null ? null : JeStueckVereinbart(bisher) * f.Preiseinheit, AndereWare = anders || frueher.Contains(p.Nummer), WareGeaendert = anders };
            })],
        };
    }

    private static decimal? JeStueckVereinbart(PositionEintrag p) => p.Vereinbart is { } v ? v / p.VereinbartJe : p.Preis / p.Preiseinheit;

    private static bool AndereWare(PositionEintrag alt, PositionEintrag neu) => alt.Menge != neu.Menge || alt.Artikel != neu.Artikel || alt.ArtikelIndex != neu.ArtikelIndex;

    /// <summary>Jede Zeile, die sich für den Kunden ändert, alt und neu nebeneinander.</summary>
    public static IReadOnlyList<Aenderungszeile> Vergleich(AuftragEintrag alt, AuftragEintrag neu)
    {
        List<Aenderungszeile> l = [];
        if (alt.LaufzeitBis != neu.LaufzeitBis)
        {
            l.Add(new(null, Aenderungsmerkmal.Laufzeit, null, new(Tag: alt.LaufzeitBis), new(Tag: neu.LaufzeitBis)));
        }
        foreach (var p in neu.Geordnet)
        {
            void Zeile(Aenderungsmerkmal merkmal, Aenderungswert? vorher, Aenderungswert? nachher) => l.Add(new(p.Nummer, merkmal, p.Bezeichnung, vorher, nachher));
            Aenderungswert Menge(PositionEintrag x) => new(Menge: x.Menge, Einheit: x.Einheit);
            Aenderungswert? Preis(PositionEintrag x) => x.Preis is { } betrag ? new(Betrag: betrag, Je: x.Preiseinheit, Einheit: x.Einheit) : null;
            if (alt.Positionen.FirstOrDefault(y => y.Id == p.Id) is not { } a)
            {
                Zeile(Aenderungsmerkmal.NeuePosition, null, Menge(p));
                if (p.Art != Auftragspositionsart.Text)
                {
                    Zeile(Aenderungsmerkmal.Preis, null, Preis(p));
                }
                if (Termin(neu, p) is { } tag)
                {
                    Zeile(Aenderungsmerkmal.Termin, null, tag);
                }
                continue;
            }
            if (p.Status == Positionsstatus.Storniert)
            {
                if (a.Status != Positionsstatus.Storniert)
                {
                    Zeile(Aenderungsmerkmal.Storno, Menge(a), null);
                }
                continue;
            }
            if (a.Artikel != p.Artikel)
            {
                Zeile(Aenderungsmerkmal.Artikel, new(Verbinde(a.Artikel, a.Bezeichnung)), new(Verbinde(p.Artikel, p.Bezeichnung)));
            }
            if (a.ArtikelIndex != p.ArtikelIndex)
            {
                Zeile(Aenderungsmerkmal.Index, new(a.ArtikelIndex), new(p.ArtikelIndex));
            }
            if (a.Menge != p.Menge)
            {
                Zeile(Aenderungsmerkmal.Menge, Menge(a), Menge(p));
            }
            if (Termin(alt, a) is var (wann, bisher) && Termin(neu, p) is var (dann, kuenftig) && wann != dann)
            {
                Zeile(Aenderungsmerkmal.Termin, bisher, kuenftig);
            }
            if (a.Preis * p.Preiseinheit != p.Preis * a.Preiseinheit || a.Preis is null != p.Preis is null)
            {
                Zeile(Aenderungsmerkmal.Preis, Preis(a), Preis(p));
            }
        }
        var (vor, nach) = (alt.Zuschlagsliste, neu.Zuschlagsliste);
        foreach (var z in vor.Concat(nach).DistinctBy(z => (z.Text, z.Position)))
        {
            var (x, y) = (vor.FirstOrDefault(v => (v.Text, v.Position) == (z.Text, z.Position)), nach.FirstOrDefault(v => (v.Text, v.Position) == (z.Text, z.Position)));
            if (x?.Betrag != y?.Betrag)
            {
                l.Add(new(null, Aenderungsmerkmal.Zuschlag, neu.Englisch ? z.TextEn : z.Text, x is null ? null : new(Betrag: x.Betrag), y is null ? null : new(Betrag: y.Betrag), z.Mindermenge));
            }
        }
        if (alt.Netto != neu.Netto)
        {
            l.Add(new(null, Aenderungsmerkmal.Netto, null, alt.Netto is { } n ? new(Betrag: n) : null, neu.Netto is { } m ? new(Betrag: m) : null));
        }
        return l;
    }

    private static string? Verbinde(string? nummer, string bezeichnung) => nummer is null ? bezeichnung : $"{nummer} {bezeichnung}";

    private readonly record struct Terminbild(string Schluessel, Aenderungswert Wert)
    {
        public static implicit operator Aenderungswert(Terminbild t) => t.Wert;
    }

    /// <summary>Zugesagter Tag; solange er fehlt, der gewünschte als Text.</summary>
    private static Terminbild? Termin(AuftragEintrag a, PositionEintrag p)
    {
        var teile = a.Zu(p);
        if (teile.Count == 0)
        {
            return null;
        }
        var schluessel = string.Join(';', teile.Select(t => string.Create(CultureInfo.InvariantCulture, $"{(teile.Count > 1 ? t.Menge : 0m):0.######}@{t.BestaetigterTermin:yyyy-MM-dd}{(t.BestaetigterTermin is null ? $"?{t.Wunschtermin:yyyy-MM-dd}" : "")}")));
        return new(schluessel, teile is [var t] ? t.BestaetigterTermin is { } tag ? new(Tag: tag) : new(t.Wunschtermin is { } w ? $"Wunsch {Auftragsregeln.Tag(w)}" : "noch offen")
            : new(Einheit: p.Einheit, Teile: [.. teile.Select(t => new Teiltermin(t.Menge, t.BestaetigterTermin ?? t.Wunschtermin))]));
    }
}
