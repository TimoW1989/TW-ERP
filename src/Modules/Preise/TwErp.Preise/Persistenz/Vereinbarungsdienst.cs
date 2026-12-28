using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Vertrag <see cref="IPreisvereinbarung"/>; VK19 legt über denselben Weg an.</summary>
internal sealed class Vereinbarungsdienst(PreiseDbContext db, INummernkreise nummern, IBerechtigungen rechte, IAktuellerBenutzer benutzer, PreisAuskunft auskunft, IServiceProvider dienste) : IPreisvereinbarung
{
    private static readonly Dictionary<string, string> Ohne = [];

    private sealed record Pruefung(Vereinbarungsergebnis Ergebnis, VereinbarungEintrag? Eintrag);

    public async Task<IReadOnlyList<Vereinbarungsergebnis>> VorschlagenAsync(IReadOnlyList<Vereinbarungswunsch> wuensche, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(wuensche);
        return await rechte.HatAsync(PreiseRechte.VereinbarungAendern, ct) ? (await PruefeAsync(wuensche, ct)).ConvertAll(p => p.Ergebnis) : KeinRecht(wuensche);
    }

    public async Task<IReadOnlyList<Vereinbarungsergebnis>> AnlegenAsync(IReadOnlyList<Vereinbarungswunsch> wuensche, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(wuensche);
        if (!await rechte.HatAsync(PreiseRechte.VereinbarungAendern, ct))
        {
            return KeinRecht(wuensche);
        }
        for (var versuch = 0; ; versuch++)
        {
            var alle = await PruefeAsync(wuensche, ct);
            if (alle.Exists(p => p.Ergebnis.Befund == Vereinbarungsbefund.Ungueltig))
            {
                return alle.ConvertAll(p => p.Ergebnis);
            }
            var neue = alle.Where(p => p.Eintrag is not null).Select(p => p.Eintrag!).ToList();
            foreach (var v in neue)
            {
                v.Nummer = (await nummern.NaechsteAsync(Vereinbarungsregeln.Nummernkreis, ct)).Text;
                db.Vereinbarungen.Add(v);
            }
            try
            {
                await db.SaveChangesAsync(ct);
                return alle.ConvertAll(p => p.Eintrag is { } e ? p.Ergebnis with { Befund = Vereinbarungsbefund.Angelegt, Vereinbarung = Info(e) } : p.Ergebnis);
            }
            catch (DbUpdateException ex) when (versuch == 0 && Antworten.DoppelterSchluessel(ex) == "ix_vereinbarung_beleg")
            {
                // Jemand hat dieselbe Position gleichzeitig bestätigt: Der zweite Blick findet sie als vorhanden.
                neue.ForEach(v => db.Entry(v).State = EntityState.Detached);
            }
        }
    }

    public async Task<IReadOnlyList<VereinbarungInfo>> ZuAsync(string kunde, string artikel, CancellationToken ct = default)
    {
        IReadOnlyList<string> kunden = dienste.GetService<IKundenAuskunft>() is { } stamm && await stamm.LesenAsync(kunde, ct) is { } k ? [k.Nummer, .. k.FruehereNummern] : [kunde];
        return (await db.Vereinbarungen.AsNoTracking().Where(v => kunden.Contains(v.Kunde) && v.Artikel == artikel && v.Freigabe != Vereinbarungsfreigabe.Wartet && v.Freigabe != Vereinbarungsfreigabe.Zurueckgegeben).OrderByDescending(v => v.GueltigAb).ThenByDescending(v => v.Nummer).ToListAsync(ct)).ConvertAll(Info);
    }

    /// <summary>
    /// Ändert eine Vereinbarung, die noch nicht gilt, und prüft sie neu; was schon gilt, bleibt, wie es ist, und bekommt eine neue daneben. Der Beleg bleibt der, aus dem sie stammt. Das Ergebnis ist
    /// <see cref="Vereinbarungsbefund.Angelegt"/> oder ungültig; gesichert wird im Aufrufer.
    /// </summary>
    internal async Task<Vereinbarungsergebnis> AendernAsync(VereinbarungEintrag v, Vereinbarungswunsch wunsch, CancellationToken ct)
    {
        var p = (await PruefeAsync([wunsch], ct))[0];
        if (p.Eintrag is not { } neu)
        {
            return p.Ergebnis;
        }
        (v.Kunde, v.Kundenname, v.Artikel, v.ArtikelIndex) = (neu.Kunde, neu.Kundenname, neu.Artikel, neu.ArtikelIndex);
        (v.Waehrung, v.Basis, v.Preismenge, v.Staffel) = (neu.Waehrung, neu.Basis, neu.Preismenge, neu.Staffel);
        (v.GueltigAb, v.GueltigBis, v.Bemerkung) = (neu.GueltigAb, neu.GueltigBis, neu.Bemerkung);
        if (v.Belegschluessel is null)
        {
            v.Beleg = neu.Beleg;
        }
        (v.Freigabe, v.Vergleich, v.FreigabeVon, v.FreigabeAm, v.Rueckgabegrund, v.GeaendertAm) = (neu.Freigabe, neu.Vergleich, null, null, null, neu.GeaendertAm);
        v.Bearbeiter = MitBearbeiter(v, benutzer.Name);
        return p.Ergebnis with { Befund = Vereinbarungsbefund.Angelegt, Vereinbarung = Info(v) };
    }

    /// <summary>Wer sie zuletzt bearbeitet hat, steht am Ende.</summary>
    internal static string[] MitBearbeiter(VereinbarungEintrag v, string name) => [.. (v.Bearbeiter.Length > 0 ? v.Bearbeiter : [v.ErstelltVon]).Where(b => !string.Equals(b, name, StringComparison.OrdinalIgnoreCase)), name];

    private static List<Vereinbarungsergebnis> KeinRecht(IReadOnlyList<Vereinbarungswunsch> wuensche) => [.. wuensche.Select(_ => new Vereinbarungsergebnis(Vereinbarungsbefund.KeinRecht, null, Ohne, []))];

    private static VereinbarungInfo Info(VereinbarungEintrag v) => new(v.Nummer, v.Kunde, v.Artikel, v.ArtikelIndex, v.Waehrung, v.Basis, v.Preismenge, [.. v.Stufen.Select(s => new Vereinbarungsstufe(s.AbMenge, s.Preis))],
        v.GueltigAb, v.GueltigBis, v.Beleg, v.Zurueckgezogen)
    { WartetAufFreigabe = v.Offen };

    private async Task<List<Pruefung>> PruefeAsync(IReadOnlyList<Vereinbarungswunsch> wuensche, CancellationToken ct)
    {
        var artikelnummern = wuensche.Select(w => Listenregeln.Leer(w.Artikel)).OfType<string>().Distinct().ToList();
        var artikel = artikelnummern.Count > 0 && dienste.GetService<IArtikelAuskunft>() is { } a ? (await a.LesenAsync(artikelnummern, ct)).ToDictionary(x => x.Nummer, StringComparer.Ordinal) : [];
        var kunden = new Dictionary<string, KundeInfo?>(StringComparer.Ordinal);
        var stamm = dienste.GetService<IKundenAuskunft>();
        foreach (var nummer in wuensche.Select(w => Listenregeln.Leer(w.Kunde)).OfType<string>().Distinct())
        {
            kunden[nummer] = stamm is null ? null : await stamm.LesenAsync(nummer, ct);
        }
        var schluessel = wuensche.Select(w => Belegschluessel(w.Herkunft)).OfType<string>().Distinct().ToList();
        var vorhanden = schluessel.Count == 0 ? [] : await db.Vereinbarungen.AsNoTracking().Where(v => !v.Zurueckgezogen && v.Belegschluessel != null && schluessel.Contains(v.Belegschluessel)).ToListAsync(ct);
        var nummernkreis = kunden.Values.OfType<KundeInfo>().SelectMany(k => k.FruehereNummern.Append(k.Nummer)).Distinct().ToList();
        var bisher = await db.Vereinbarungen.AsNoTracking().Where(v => !v.Zurueckgezogen && v.Freigabe != Vereinbarungsfreigabe.Wartet && v.Freigabe != Vereinbarungsfreigabe.Zurueckgegeben && nummernkreis.Contains(v.Kunde) && artikelnummern.Contains(v.Artikel)).ToListAsync(ct);
        var ergebnis = new List<Pruefung>();
        var imAuftrag = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in wuensche)
        {
            ergebnis.Add(await MitFreigabeAsync(Pruefe(w, artikel, kunden, vorhanden, bisher, imAuftrag), w, ct));
        }
        return ergebnis;
    }

    /// <summary>Misst den Preis am Standardpreis und legt fest, ob er gleich gilt (Konzept Preise, 12a).</summary>
    private async Task<Pruefung> MitFreigabeAsync(Pruefung p, Vereinbarungswunsch w, CancellationToken ct)
    {
        if (p.Eintrag is not { } v)
        {
            return p;
        }
        var stufen = await auskunft.VergleichAsync(v, mitBisher: false, ct);
        v.Freigabe = Preisfreigabe.Stand(stufen);
        if (v.Freigabe == Vereinbarungsfreigabe.Wartet && w.ImBelegFreigegebenVon is null)
        {
            // Der bisherige Preis kostet je Stufe eine eigene Auskunft; er zählt nur, wenn jemand entscheiden muss.
            stufen = await auskunft.VergleichAsync(v, mitBisher: true, ct);
        }
        v.Vergleich = VereinbarungEintrag.AlsJson(stufen);
        if (v.Freigabe != Vereinbarungsfreigabe.Frei && w.ImBelegFreigegebenVon is { } freigeber)
        {
            (v.Freigabe, v.FreigabeVon, v.FreigabeAm) = (Vereinbarungsfreigabe.ImBeleg, freigeber, DateTimeOffset.UtcNow);
            return p;
        }
        return p with { Ergebnis = p.Ergebnis with { Vereinbarung = Info(v), Freigabehinweis = Preisfreigabe.Hinweis(stufen, v.Waehrung, v.Basis) } };
    }

    private Pruefung Pruefe(Vereinbarungswunsch w, Dictionary<string, ArtikelInfo> artikelstamm, Dictionary<string, KundeInfo?> kunden, List<VereinbarungEintrag> vorhanden, List<VereinbarungEintrag> bisher, HashSet<string> imAuftrag)
    {
        var (kundennummer, artikel, index) = (Listenregeln.Leer(w.Kunde), Listenregeln.Leer(w.Artikel), Listenregeln.Leer(w.Index));
        var kunde = kundennummer is null ? null : kunden[kundennummer];
        var belegschluessel = Belegschluessel(w.Herkunft);
        // Zuerst: Eine schon bestätigte Position bleibt vorhanden, auch wenn der Artikel inzwischen archiviert ist. Einen fremden Kunden verrät der Beleg dabei nicht.
        if (belegschluessel is not null && vorhanden.Find(v => v.Belegschluessel == belegschluessel) is { } da && (da.Kunde == kunde?.Nummer || kunde?.FruehereNummern.Contains(da.Kunde) == true))
        {
            return new(new(Vereinbarungsbefund.Vorhanden, Info(da), Ohne, []), null);
        }
        var v = new Vereinbarung(kundennummer, artikel, index, Listenregeln.Leer(w.Waehrung)?.ToUpperInvariant() ?? kunde?.Waehrung ?? "EUR", Listenregeln.Leer(w.Einheit)?.ToUpperInvariant() ?? "", Listenregeln.Kurz(w.Preismenge),
            Listenregeln.Geordnet(w.Stufen.Select(s => new Staffelstufe(s.AbMenge, s.Preis))), w.GueltigAb == default ? null : w.GueltigAb, w.GueltigBis, Listenregeln.Leer(w.Herkunft.Belegart), Listenregeln.Leer(w.Herkunft.Nummer),
            Listenregeln.Leer(w.Bemerkung), w.MaterialgewichtKg, w.Materialbasispreis);
        var fehler = Vereinbarungsregeln.Pruefe(v);
        if (kundennummer is not null && kunde is null)
        {
            fehler["kunde"] = $"Den Kunden {kundennummer} gibt es nicht.";
        }
        else if (kunde?.Sperren.Contains(Sperrart.Stammsatzsperre) == true)
        {
            fehler["kunde"] = $"Kunde {kunde.Nummer} {kunde.Kurzname} ist gesperrt.";
        }
        if (artikel is not null)
        {
            if (artikelstamm.GetValueOrDefault(artikel) is not { Status: not "Archiviert" } info)
            {
                fehler["artikel"] = $"Den Artikel {artikel} gibt es nicht oder er ist archiviert.";
            }
            else if (index is null && info.Zeichnungsteil)
            {
                fehler["index"] = "Den Index angeben: Ein vereinbarter Preis gilt nur für genau einen Stand der Zeichnung.";
            }
            else if (index is not null && info.Indizes?.Any(i => i.Index == index) != true)
            {
                fehler["index"] = $"Den Index {index} gibt es an Artikel {artikel} nicht.";
            }
        }
        if (belegschluessel is not null && !imAuftrag.Add(belegschluessel))
        {
            fehler["beleg"] = "Diese Position kommt zweimal vor.";
        }
        else if (belegschluessel is not null && vorhanden.Exists(x => x.Belegschluessel == belegschluessel))
        {
            fehler["beleg"] = "Zu dieser Position gibt es schon eine Vereinbarung mit einem anderen Kunden.";
        }
        if (fehler.Count > 0)
        {
            return new(new(Vereinbarungsbefund.Ungueltig, null, fehler, []), null);
        }
        var hinweise = new List<string>();
        var verdraengt = new List<Verdraengung>();
        foreach (var x in bisher.Where(x => (x.Kunde == kunde!.Nummer || kunde.FruehereNummern.Contains(x.Kunde)) && x.Artikel == artikel && x.ArtikelIndex == index
            && Vereinbarungsregeln.Ueberschneiden(x.GueltigAb, x.GueltigBis, w.GueltigAb, w.GueltigBis)).OrderByDescending(x => x.GueltigAb).ThenByDescending(x => x.Nummer))
        {
            if (x.GueltigAb <= w.GueltigAb)
            {
                var vergleichbar = x.Basis == v.Einheit && x.Waehrung == v.Waehrung;
                var stufen = vergleichbar ? Vereinbarungsregeln.Vergleiche(x.Stufen, x.Preismenge, v.Staffel, v.Preismenge) : [];
                verdraengt.Add(new(x.Nummer, x.Beleg, x.GueltigAb, x.GueltigBis, stufen, stufen.Any(s => s.Neu > s.Bisher), vergleichbar));
            }
            if (hinweise.Count == 5)
            {
                continue;
            }
            hinweise.Add($"{x.Nummer} ({x.Beleg}) gilt {(x.GueltigBis is { } bis ? $"vom {Preistext.Tag(x.GueltigAb)} bis {Preistext.Tag(bis)}" : $"ab {Preistext.Tag(x.GueltigAb)}")}. An gemeinsamen Tagen gewinnt {(x.GueltigAb > w.GueltigAb ? "sie, weil sie später beginnt" : "die neue")}.");
        }
        if (w.GueltigAb < ListenEndpunkte.Heute())
        {
            hinweise.Add($"Sie gilt schon seit {Preistext.Tag(w.GueltigAb)}, also auch für Bestellungen, die seitdem eingegangen sind.");
        }
        var jetzt = DateTimeOffset.UtcNow;
        var eintrag = new VereinbarungEintrag
        {
            Id = Guid.CreateVersion7(),
            Kunde = kunde!.Nummer,
            Kundenname = kunde.Kurzname,
            Artikel = artikel!,
            ArtikelIndex = index,
            Waehrung = v.Waehrung,
            Basis = v.Einheit,
            Preismenge = v.Preismenge,
            Staffel = VereinbarungEintrag.AlsJson(v.Staffel),
            GueltigAb = w.GueltigAb,
            GueltigBis = w.GueltigBis,
            Beleg = Text(w.Herkunft),
            Belegschluessel = belegschluessel,
            Objektmodul = w.Herkunft.Objekt?.Modul,
            Objektart = w.Herkunft.Objekt?.Objektart,
            Objektschluessel = w.Herkunft.Objekt?.Schluessel,
            MaterialgewichtKg = v.MaterialgewichtKg,
            Materialbasispreis = v.Materialbasispreis,
            Bemerkung = v.Bemerkung,
            Bearbeiter = [benutzer.Name],
            ErstelltVon = benutzer.Name,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
        };
        return new(new(Vereinbarungsbefund.Moeglich, Info(eintrag), Ohne, hinweise) { Verdraengt = verdraengt }, eintrag);
    }

    private static string Text(Vereinbarungsherkunft h) => string.Create(CultureInfo.InvariantCulture, $"{h.Belegart.Trim()} {h.Nummer.Trim()}{(h.Version is { } v ? $"/{v}" : "")}{(Listenregeln.Leer(h.Position) is { } p ? $" Pos. {p}" : "")}");

    private static string? Belegschluessel(Vereinbarungsherkunft h) => Listenregeln.Leer(h.Position) is null || Listenregeln.Leer(h.Nummer) is null || Listenregeln.Leer(h.Belegart) is null ? null
        : string.Create(CultureInfo.InvariantCulture, $"{h.Belegart.Trim()}|{h.Nummer.Trim()}|{h.Version}|{h.Position!.Trim()}");
}
