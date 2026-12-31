using TwErp.Auftrag.Domain;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Was an einem erfassten Auftrag bei der Arbeitsvorbereitung liegt.</summary>
/// <param name="Av">Ihre offenen Punkte; keiner nennt einen Preis.</param>
/// <param name="Fragen">Positionen mit offener Rückfrage an den Vertrieb: Dort wartet die Arbeitsvorbereitung selbst.</param>
internal sealed record Klaerungslage(IReadOnlyList<OffenerPunkt> Av, IReadOnlySet<int> Fragen)
{
    public bool AvOffen => Av.Any(o => o.Position is not { } p || !Fragen.Contains(p));

    public Wartestelle Wartet(bool beiFreigabe) => Klaerungsregel.Wartet(AvOffen, Fragen.Count > 0, beiFreigabe);
}

/// <summary>Zugesagte und selbst zugesagte Termine samt dem, was daran fehlt.</summary>
/// <param name="Selbst">Tage, die der Vertrieb mit der Bestätigung zusagt, je Einteilung.</param>
/// <param name="Gedruckt">Versandtag je Einteilung, wie er im Beleg steht.</param>
internal sealed record Terminlage(IReadOnlyList<OffenerPunkt> Offen, IReadOnlyDictionary<Guid, DateOnly> Selbst, IReadOnlyDictionary<Guid, DateOnly> Gedruckt);

/// <summary>
/// Prüfliste je Position (Konzept Auftrag, 7). Artikel, Index, Pflichtangaben und Termin ermittelt sie bei jedem Laden neu; gespeichert ist nur, was ein Mensch bestätigt hat. Seite, Liste VA05 und Aufgaben
/// fragen dieselbe Regel, sonst stünde dort, der Auftrag liege woanders.
/// </summary>
internal sealed class Klaerungsdienst(IBerechtigungen rechte, Auftragsdienst dienst, Auftragsangaben angaben, Termindienst termine)
{
    /// <summary>Lage aller übergebenen erfassten Aufträge mit einer Frage an das Modul Material statt einer je Auftrag.</summary>
    public async Task<IReadOnlyDictionary<Guid, Klaerungslage>> LagenAsync(IReadOnlyList<AuftragEintrag> auftraege, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var erfasst = auftraege.Where(a => a.Status == Auftragsstatus.Erfasst).ToList();
        var stamm = await dienst.ArtikelAsync(erfasst.SelectMany(a => a.Positionen).Select(p => p.Artikel), ct);
        var stand = await angaben.LesenAsync(erfasst, nurFehlendAmArtikel: true, ct);
        Dictionary<Guid, Klaerungslage> lagen = [];
        foreach (var a in erfasst)
        {
            lagen[a.Id] = Lage(a, [.. Artikelpunkte(a, stamm, ordnetZu: false, gibtFrei: false, []), .. (await TermineAsync(a, heute, ct)).Offen, .. Angabenpunkte(a, stand), .. Menschenpunkte(a)]);
        }
        return lagen;
    }

    public static Klaerungslage Lage(AuftragEintrag a, IEnumerable<OffenerPunkt> offen) => new([.. offen.Where(o => o.Bei == Wartestelle.Arbeitsvorbereitung)], Fragen(a));

    private static HashSet<int> Fragen(AuftragEintrag a) => [.. Gueltige(a).Where(k => k.Punkt is { Art: Klaerungsart.Rueckfrage, Erledigt: false }).Select(k => k.Position.Nummer)];

    private static IEnumerable<(PositionEintrag Position, KlaerungspunktEintrag Punkt)> Gueltige(AuftragEintrag a) =>
        a.Klaerungspunkte.Join(a.Positionen, k => k.PositionId, p => p.Id, (k, p) => (p, k)).OrderBy(x => x.p.Nummer).ThenBy(x => x.k.Art);

    // ---- Berechnete Punkte ----

    /// <summary>Teil nach Zeichnung ohne Artikel. Was dem Beleg sonst noch fehlt, steht am Artikel und wird erst mit ihm geprüft.</summary>
    private static bool BrauchtArtikel(PositionEintrag p) => p.Artikel is null && (p.Art == Auftragspositionsart.Fertigteil || p is { Art: Auftragspositionsart.Frei, Zeichnungsnummer: not null });

    /// <summary>Farbe und Neuware bringt die Platte mit. Solange sie nicht feststeht, fehlt auch der Preis; der nennt schon, was dafür anzugeben ist.</summary>
    private static bool KommtMitDerPlatte(PositionEintrag p, string angabe) => p is { Art: Auftragspositionsart.Zuschnitt, Artikel: null, Preis: null } && angabe is ("farbe" or "rezyklat");

    public async Task<IReadOnlyList<OffenerPunkt>> ArtikelpunkteAsync(AuftragEintrag a, List<string> hinweise, CancellationToken ct) => Artikelpunkte(a, await dienst.ArtikelAsync(a.Positionen.Select(p => p.Artikel), ct),
        await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct), await rechte.HatAsync(IVorartikel.Freigaberecht, ct), hinweise);

    private static List<OffenerPunkt> Artikelpunkte(AuftragEintrag a, Dictionary<string, ArtikelInfo> stamm, bool ordnetZu, bool gibtFrei, List<string> hinweise)
    {
        List<OffenerPunkt> offen = [];
        foreach (var p in a.Geordnet.Where(BrauchtArtikel))
        {
            var text = $"Position {p.Nummer}: Zu diesem Teil gibt es noch keinen Artikel. ";
            offen.Add(new(Wartestelle.Arbeitsvorbereitung, text + (ordnetZu ? "Bitte anlegen lassen und hier zuordnen." : "Bitte anlegen und hier zuordnen."), p.Nummer, "artikel"));
        }
        foreach (var p in a.Geordnet.Where(p => p.Artikel is not null && p.Art != Auftragspositionsart.Einmalkosten))
        {
            // Vereinbaren lässt sich ein Rahmen, bevor Artikel und Zeichnung freigegeben sind; danach fragt der erste Abruf.
            if (a.Art == Auftragsart.Rahmen)
            {
                continue;
            }
            void Offen(string text, string transaktion = "MM02") => offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: {text}", p.Nummer, null, $"#/t/{transaktion}/{p.Artikel}"));
            if (stamm.GetValueOrDefault(p.Artikel!) is not { } artikel)
            {
                Offen($"Den Artikel {p.Artikel} gibt es nicht mehr.");
                continue;
            }
            if (artikel.Status == "Vorartikel")
            {
                // Der Index wird in derselben Führung mit freigegeben; ihn eigens zu nennen, hieße zwei Punkte für einen Handgriff.
                Offen($"Artikel {p.Artikel} ist noch Vorartikel und muss freigegeben werden.", gibtFrei ? "MM05" : "MM02");
            }
            else if (artikel.Gesperrt || artikel.Status != "Freigegeben")
            {
                var text = $"Artikel {p.Artikel} ist {(artikel.Gesperrt ? "gesperrt" : "archiviert")}{(artikel.ErsetztDurch is { } neu ? $", ersetzt durch {neu}" : "")}.";
                offen.Add(artikel.ErsetztDurch is null ? new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: {text}", p.Nummer, null, $"#/t/MM02/{p.Artikel}") : new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: {text}", p.Nummer, "nachfolger"));
            }
            if (p.Art == Auftragspositionsart.Zuschnitt)
            {
                continue;
            }
            if (p.ArtikelIndex is null)
            {
                if (artikel.Zeichnungsteil)
                {
                    Offen("Der Zeichnungsindex fehlt.");
                }
            }
            else if (artikel.Indizes?.FirstOrDefault(i => string.Equals(i.Index, p.ArtikelIndex, StringComparison.OrdinalIgnoreCase)) is not { } index)
            {
                Offen($"Index {p.ArtikelIndex} gibt es am Artikel nicht.");
            }
            else if (index.Status != "Freigegeben")
            {
                if (artikel.Status != "Vorartikel" || index.Status == "Gesperrt")
                {
                    Offen($"Index {p.ArtikelIndex} ist {(index.Status == "Gesperrt" ? "gesperrt" : "noch nicht freigegeben")}.");
                }
            }
            else if (artikel.AktuellerIndex is { } aktuell && !string.Equals(aktuell, p.ArtikelIndex, StringComparison.OrdinalIgnoreCase))
            {
                hinweise.Add($"Position {p.Nummer}: bestellt ist Index {p.ArtikelIndex}, am Artikel ist {aktuell} aktuell.");
            }
        }
        return offen;
    }

    public async Task<Terminlage> TermineAsync(AuftragEintrag a, DateOnly heute, CancellationToken ct)
    {
        List<OffenerPunkt> offen = [];
        Dictionary<Guid, DateOnly> selbst = [], gedruckt = [];
        foreach (var p in a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)))
        {
            foreach (var t in a.Zu(p))
            {
                if ((t.BestaetigterTermin ?? await termine.SelbstzusageAsync(a, p, t, heute, ct)) is { } tag)
                {
                    gedruckt[t.Id] = tag;
                    if (t.BestaetigterTermin is null)
                    {
                        selbst[t.Id] = tag;
                    }
                    else if (tag < heute && a.Status == Auftragsstatus.Erfasst)
                    {
                        offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: Der zugesagte Termin {Auftragsregeln.Tag(tag)} ist vorbei.", p.Nummer, "termin"));
                    }
                }
                else if (a.Status == Auftragsstatus.Erfasst && !Termindienst.NachMaterialeingang(p))
                {
                    offen.Add(new(Wartestelle.Arbeitsvorbereitung, t.HinfaelligerTermin is { } bisher
                        ? $"Position {p.Nummer}: Termin neu zusagen. Die Zusage {Auftragsregeln.Tag(bisher)} gilt nicht mehr, weil sich die Bestellung geändert hat." : $"Position {p.Nummer}: Termin zusagen.", p.Nummer, "termin"));
                }
            }
        }
        return new(offen, selbst, gedruckt);
    }

    /// <summary>Pflichtangaben des Belegs. Fehlt eine am Artikel, pflegt sie die Arbeitsvorbereitung dort; sonst trägt sie der Vertrieb an der Position ein.</summary>
    public static IEnumerable<OffenerPunkt> Angabenpunkte(AuftragEintrag a, IReadOnlyDictionary<Guid, Positionsstand> stand) => a.Geordnet.Where(p => !BrauchtArtikel(p) && stand.ContainsKey(p.Id))
        .SelectMany(p => stand[p.Id].Fehlend.Where(f => !KommtMitDerPlatte(p, f.Kennung)).Select(f => new OffenerPunkt(f.Artikel is null ? Wartestelle.Vertrieb : Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: {f.Klartext} fehlt.", p.Nummer,
            f.Artikel is null ? f.Kennung : null, f.Sprungziel)));

    // ---- Punkte, die ein Mensch bestätigt ----

    /// <summary>Was davon die Bestätigung anhält. Das Zeugnis hält „Bestätigen“ selbst fest, und eine Fremdleistung meldet die Arbeitsvorbereitung nur, wenn es eine gibt. Nennt der Beleg eine Lieferzeit ab Eingang des Materials, darf auch der Eingang noch offen sein.</summary>
    public static IEnumerable<OffenerPunkt> Menschenpunkte(AuftragEintrag a)
    {
        foreach (var p in a.Geordnet)
        {
            foreach (var art in Verlangt(a, p).Where(art => art is not Klaerungsart.Zeugnis && !(art == Klaerungsart.Beistellung && Termindienst.NachMaterialeingang(p)) && a.Klaerung(p, art) is not { Erledigt: true }))
            {
                yield return new(Klaerungsregel.Bei(art), $"Position {p.Nummer}: {Frage(art)}", p.Nummer, "klaerung");
            }
        }
    }

    private static string Frage(Klaerungsart art) => art switch
    {
        Klaerungsart.Beistellung => "Wann und wie viel Material stellt der Kunde bei?",
        Klaerungsart.Erstmuster => "Der Kunde verlangt Erstmuster vor der Serie, und es ist der erste Auftrag über dieses Teil. Ablauf klären.",
        _ => "Die Arbeitsvorbereitung hat eine Rückfrage.",
    };

    /// <summary>Punkte, die an dieser Position zu klären sind oder geklärt wurden.</summary>
    public static IReadOnlyList<Klaerungsart> Verlangt(AuftragEintrag a, PositionEintrag p)
    {
        List<Klaerungsart> l = [];
        if (!Auftragsregeln.Liefert(p.Art))
        {
            return l;
        }
        // Wann und wie viel Material kommt, klärt jeder Abruf für sich.
        if (a.Art != Auftragsart.Rahmen && p is { Beistellung: true, Materialeingang: null })
        {
            l.Add(Klaerungsart.Beistellung);
        }
        if (p.Zeugnis is not null)
        {
            l.Add(Klaerungsart.Zeugnis);
        }
        if (p.Erstmuster)
        {
            l.Add(Klaerungsart.Erstmuster);
        }
        if (a.Klaerung(p, Klaerungsart.Rueckfrage) is not null)
        {
            l.Add(Klaerungsart.Rueckfrage);
        }
        return l;
    }
}
