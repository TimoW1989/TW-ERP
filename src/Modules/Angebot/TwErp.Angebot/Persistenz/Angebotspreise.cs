using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Zuschläge und interne Hinweise zum heutigen Stand der Positionen.</summary>
/// <param name="Hinweise">Was sich nicht rechnen ließ.</param>
/// <param name="Vorteile">Je Mengenzeile die kleinste größere Menge, mit der das Angebot weniger kostet; nie im Beleg.</param>
internal sealed record Belegstand(IReadOnlyList<Angebotszuschlag> Zuschlaege, IReadOnlyList<string> Hinweise, IReadOnlyDictionary<Guid, Mengenvorteil> Vorteile);

/// <summary>
/// Holt Preise für Zuschnitte und Lagerartikel und die Belegregeln aus dem Modul Preise. Der Browser schickt nie einen Listenpreis: Was hier nicht aus der Auskunft kommt, gilt als Preis von Hand.
/// </summary>
internal sealed class Angebotspreise(IServiceProvider dienste, IBerechtigungen rechte)
{
    private const string OhneRecht = "Für Listenpreise fehlt Ihnen das Recht, Preislisten zu sehen.";

    private IPreisAuskunft? Auskunft => dienste.GetService<IPreisAuskunft>();

    public static bool HatListenpreis(PositionEintrag p) => p.Art is Angebotspositionsart.Zuschnitt or Angebotspositionsart.Artikel;

    /// <summary>Alles, wonach sich der Preis einer Position richtet; ändert es sich, gilt der bisherige nicht mehr.</summary>
    public static (string? Artikel, Zuschnittanfrage? Zuschnitt) Frage(PositionEintrag p) => p.Art == Angebotspositionsart.Zuschnitt
        // Mit Werkstoff sucht die Auskunft die Platte selbst; ohne ihn hat der Benutzer sie vorgegeben.
        ? (p.Werkstoff is null ? p.Artikel : null, new(p.LaengeMm ?? 0m, p.BreiteMm ?? 0m, p.StaerkeMm, p.AusgangsdickeMm, 1, p.Werkstoff, p.Sorte, p.Farbe, p.Oberflaeche, p.DickentoleranzMm, p.Kante, p.DickentoleranzMinusMm, p.Rezyklat))
        : (p.Artikel, null);

    /// <summary>Fragt den Preis dieser Mengenzeilen neu und trägt Grundpreis, Preiseinheit und Stand ein.</summary>
    /// <param name="preiseinheit">null = wie in der Liste; dann gilt die der ersten Antwort für alle Zeilen.</param>
    public async Task<int> HolenAsync(AngebotEintrag a, PositionEintrag p, IReadOnlyList<MengenzeileEintrag> zeilen, int? preiseinheit, CancellationToken ct)
    {
        var darf = await rechte.HatAsync(PreiseRechte.ListeSehen, ct);
        var (artikel, zuschnitt) = Frage(p);
        foreach (var z in zeilen)
        {
            var e = Auskunft is { } auskunft ? await FrageAsync(auskunft, z, preiseinheit) : null;
            if (e?.Preis is { } erster && preiseinheit is null)
            {
                preiseinheit = erster.Preismenge is 1m or 10m or 100m or 1000m ? (int)erster.Preismenge : 1;
                e = erster.Preismenge == preiseinheit ? e : await FrageAsync(Auskunft!, z, preiseinheit);
            }
            z.Preiseinheit = preiseinheit ?? 1;
            if (zuschnitt is not null && p.Werkstoff is not null)
            {
                p.Artikel = e?.Zuschnitt?.Platte;
            }
            var stand = e is null ? Preisstand.Kein(a.Angebotsdatum, "Das Modul Preise ist nicht installiert.") : darf ? Stand(a, e) : Preisstand.Kein(a.Angebotsdatum, OhneRecht);
            z.Grundpreis = stand.KeinPreis is not null ? null : JeEinheit(e!.Preis!, z);
            z.Preisstand = stand.AlsJson();
        }
        return preiseinheit ?? 1;

        Task<Preisergebnis> FrageAsync(IPreisAuskunft auskunft, MengenzeileEintrag z, int? je) =>
            auskunft.PreisAsync(new(a.Angebotsdatum, new Menge(z.Menge, z.Einheit), artikel, a.Partner, zuschnitt is null ? p.ArtikelIndex : null, je, Zuschnitt: zuschnitt), ct);
    }

    /// <summary>
    /// Preis für eine Menge, die nicht angeboten war: dieselbe Ware, derselbe Tag und derselbe Nachlass in %, nur die andere Menge. Ein Preis von Hand galt der angebotenen Menge; hier gilt die Preisliste.
    /// </summary>
    /// <param name="zeile">Angebotene Mengenzeile, an der sich Einheit, Preiseinheit und Nachlass ausrichten.</param>
    public async Task<(Teilmenge? Preis, string? Grund)> TeilmengeAsync(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag zeile, decimal menge, CancellationToken ct)
    {
        if (Auskunft is not { } auskunft)
        {
            return (null, "Das Modul Preise ist nicht installiert.");
        }
        if (!await rechte.HatAsync(PreiseRechte.ListeSehen, ct))
        {
            return (null, OhneRecht);
        }
        // Die angebotene Platte bleibt, auch wenn die Auskunft heute eine andere fände.
        var (artikel, zuschnitt) = Frage(p);
        var e = await auskunft.PreisAsync(new(a.Angebotsdatum, new Menge(menge, zeile.Einheit), artikel ?? p.Artikel, a.Partner, zuschnitt is null ? p.ArtikelIndex : null, zeile.Preiseinheit, Zuschnitt: zuschnitt), ct);
        var stand = Stand(a, e);
        if (stand.KeinPreis is { } grund)
        {
            return (null, grund);
        }
        var z = new MengenzeileEintrag { Menge = menge, Einheit = zeile.Einheit, Preiseinheit = zeile.Preiseinheit, Nachlass = zeile.Nachlass };
        z.Grundpreis = JeEinheit(e.Preis!, z);
        z.Rechnen(null);
        return (new(menge, z.Einheit, z.Preis!.Value, z.Preiseinheit, stand.Mindestpreis), null);
    }

    /// <summary>Zuschläge und Mindestauftragswert zu dem, was der Kunde wirklich bestellt; null = nicht zu rechnen.</summary>
    public async Task<Belegregeln?> BestellregelnAsync(AngebotEintrag a, IReadOnlyList<Bestellposten> bestellt, CancellationToken ct)
    {
        List<Belegposition> ware = [];
        foreach (var b in bestellt)
        {
            var p = a.Positionen.First(x => x.Id == b.Id);
            if (p.Art != Angebotspositionsart.Einmalkosten && Bestellware(a, p, b.Menge, b.Wert) is { } w)
            {
                ware.Add(w);
            }
        }
        return ware.Count == 0 || Auskunft is not { } auskunft ? null : await auskunft.BelegregelnAsync(new(a.Angebotsdatum, ware, a.Partner, a.Waehrung), ct);
    }

    /// <summary>Angebotene Ware, umgerechnet auf die bestellte Menge; null ohne Preis.</summary>
    internal static Belegposition? Bestellware(AngebotEintrag a, PositionEintrag p, decimal menge, decimal wert)
    {
        if (a.Zeilen(p).Where(z => z.Preis is not null).OrderBy(z => z.Menge).ToList() is not { Count: > 0 } zeilen)
        {
            return null;
        }
        var z = zeilen.LastOrDefault(x => x.Menge <= menge) ?? zeilen[0];
        var angeboten = Belegposition(p, z);
        var teil = menge / z.Menge;
        return angeboten with { Positionswert = wert, GewichtKg = angeboten.GewichtKg * teil, Zuschnitte = angeboten.Zuschnitte * teil, Groessere = [] };
    }

    /// <summary>Bei abweichender Dickentoleranz die infrage kommenden Platten mit ihrem Preis; null = nichts zu entscheiden.</summary>
    public async Task<Dickenwahl?> DickenwahlAsync(AngebotEintrag a, PositionEintrag p, bool offen, bool mitPreis, CancellationToken ct)
    {
        if (p is not { Art: Angebotspositionsart.Zuschnitt, Werkstoff: not null } || (p.DickentoleranzMm ?? p.DickentoleranzMinusMm) is null || a.Zeilen(p) is not [var z, ..] || Auskunft is not { } auskunft)
        {
            return null;
        }
        // Ohne Endmaß ist die Platte das Endmaß; eine dickere Wahl darf den Zuschnitt nicht dicker machen.
        var zuschnitt = Frage(p).Zuschnitt! with { StaerkeMm = p.StaerkeMm ?? p.AusgangsdickeMm };
        Task<Preisergebnis> FrageAsync(Zuschnittanfrage mass) => auskunft.PreisAsync(new(a.Angebotsdatum, new Menge(z.Menge, z.Einheit), null, a.Partner, null, z.Preiseinheit, Zuschnitt: mass), ct);
        if ((await FrageAsync(zuschnitt)).Zuschnitt is not { Dickenwahl: { Count: > 0 } dicken })
        {
            return null;
        }
        List<Dickenpreis> wahl = [];
        foreach (var dicke in dicken)
        {
            var e = mitPreis ? await FrageAsync(zuschnitt with { AusgangsdickeMm = dicke }) : null;
            wahl.Add(new(dicke, e is not null && Stand(a, e) is { KeinPreis: null } ? Preisrechnung.Ausgang(JeEinheit(e.Preis!, z), z.Preiseinheit) : null, z.Preiseinheit, p.AusgangsdickeMm == dicke));
        }
        return new(offen, wahl);
    }

    private static Preisstand Stand(AngebotEintrag a, Preisergebnis e)
    {
        var rezyklat = e.Hinweise.FirstOrDefault(h => h.Art == Preishinweisart.RezyklatVorgabe)?.Text;
        IReadOnlyList<string> hinweise = [.. e.Hinweise.Where(h => h.Warnung && h.Art is not (Preishinweisart.RezyklatVorgabe or Preishinweisart.Rundung or Preishinweisart.AusgangsdickePruefen)).Select(h => h.Text)];
        var grund = e.Preis is null ? e.KeinPreis ?? "Es gibt keinen Preis."
            : e.Preis.Waehrung != a.Waehrung ? $"Der Preis steht in {e.Preis.Waehrung}, das Angebot in {a.Waehrung}; umgerechnet wird nicht." : null;
        return new(a.Angebotsdatum, grund is null ? e.Preis!.Herkunft.Text : null, grund is null ? e.Preis!.Herkunft.GueltigBis : null, grund is null ? e.Preis!.Mindestpreis : null, e.Position, grund, hinweise, rezyklat)
        {
            Vorschlag = e.Vorschlag,
            Sperre = e.Hinweise.FirstOrDefault(h => h.Art == Preishinweisart.Plattenformat)?.Text,
            Vereinbart = grund is null && e.Preis!.Herkunft.Quelle == Preisquelle.Vereinbarung,
        };
    }

    private static decimal JeEinheit(Preisangabe preis, MengenzeileEintrag z) =>
        (preis.Mindestpreis is { } mindest ? Preisrechnung.FuerMindestpreis(mindest, z.Menge, z.Preiseinheit) : preis.Betrag) / z.Preiseinheit;

    /// <summary>Preise aller Zuschnitte und Artikel zum Angebotsdatum neu; Nachlässe in % und Preise von Hand bleiben.</summary>
    public async Task AlleHolenAsync(AngebotEintrag a, CancellationToken ct)
    {
        foreach (var p in a.Geordnet.Where(HatListenpreis))
        {
            var zeilen = a.Zeilen(p);
            if (zeilen.Count == 0)
            {
                continue;
            }
            var vonHand = zeilen.ToDictionary(z => z.Id, z => z is { Nachlass: null } && z.Preis != z.Ausgangspreis ? z.Preis : null);
            // Ohne Preis bisher gibt es keine Preiseinheit zu bewahren: Es gilt die der Liste oder Vereinbarung, sonst würde 35,22 je 10 zu 3,52 je Stück.
            await HolenAsync(a, p, zeilen, zeilen.All(z => z.Preis is null) ? null : zeilen[0].Preiseinheit, ct);
            foreach (var z in zeilen)
            {
                z.Nachlass = z.Grundpreis is null ? null : z.Nachlass;
                z.Rechnen(vonHand[z.Id]);
            }
        }
    }

    /// <summary>
    /// Warum Mengenzeilen ohne Preis heute keinen haben. Der gespeicherte Grund ist der vom letzten Holen; seither kann eine Preisliste freigegeben sein.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, string>> GruendeAsync(AngebotEintrag a, CancellationToken ct)
    {
        Dictionary<Guid, string> gruende = [];
        bool? darf = null;
        foreach (var p in a.Geordnet.Where(HatListenpreis))
        {
            foreach (var z in a.Zeilen(p).Where(z => z.Preis is null))
            {
                if (Preisstand.Aus(z.Preisstand) is not { KeinPreis: { } damals } stand)
                {
                    continue;
                }
                if (Auskunft is not { } auskunft || !(darf ??= await rechte.HatAsync(PreiseRechte.ListeSehen, ct)))
                {
                    gruende[z.Id] = damals == OhneRecht ? damals : $"{damals} (Stand {Angebotstext.Tag(stand.Stichtag)})";
                    continue;
                }
                var (artikel, zuschnitt) = Frage(p);
                var e = await auskunft.PreisAsync(new(a.Angebotsdatum, new Menge(z.Menge, z.Einheit), artikel, a.Partner, zuschnitt is null ? p.ArtikelIndex : null, z.Preiseinheit, Zuschnitt: zuschnitt), ct);
                gruende[z.Id] = Stand(a, e).KeinPreis ?? "Beim letzten Holen gab es keinen Preis, inzwischen gibt es einen; „Preise neu holen“ übernimmt ihn.";
            }
        }
        return gruende;
    }

    /// <summary>
    /// Was die Preisauskunft zum Angebotsdatum heute anders sagt als der gespeicherte Stand; null = nichts oder nicht zu sehen. Auch am Tag des Holens:
    /// Eine Liste oder Vereinbarung kann seit dem Morgen neu freigegeben sein.
    /// </summary>
    public Task<string?> AenderungAsync(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag z, CancellationToken ct) => AenderungAsync(a, p, z, a.Angebotsdatum, true, ct);

    /// <summary>Wie oben zu einem anderen Tag, etwa dem der Bestellung; am selben Tag gilt der angebotene Preis.</summary>
    public Task<string?> AenderungAsync(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag z, DateOnly tag, CancellationToken ct) => AenderungAsync(a, p, z, tag, false, ct);

    private async Task<string?> AenderungAsync(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag z, DateOnly tag, bool amSelbenTag, CancellationToken ct)
    {
        if (Auskunft is not { } auskunft || Preisstand.Aus(z.Preisstand) is not { } stand || (!amSelbenTag && stand.Stichtag == tag && stand.KeinPreis is null) || !await rechte.HatAsync(PreiseRechte.ListeSehen, ct))
        {
            return null;
        }
        var (artikel, zuschnitt) = Frage(p);
        var e = await auskunft.PreisAsync(new(tag, new Menge(z.Menge, z.Einheit), artikel, a.Partner, zuschnitt is null ? p.ArtikelIndex : null, z.Preiseinheit, Zuschnitt: zuschnitt), ct);
        var neu = Stand(a, e) is { KeinPreis: null } ? Preisrechnung.Ausgang(JeEinheit(e.Preis!, z), z.Preiseinheit) : (decimal?)null;
        return neu == z.Ausgangspreis ? null
            // Beim letzten Holen gab es keinen: Seither ist eine Liste freigegeben oder eine Vereinbarung angelegt worden.
            : z.Ausgangspreis is null && stand.Stichtag == tag ? $"Für {Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)} gibt es inzwischen einen Preis: {Angebotstext.Betrag(neu!.Value)}{(z.Preiseinheit == 1 ? "" : $" je {z.Preiseinheit}")}. „Preise neu holen“ übernimmt ihn."
            : stand.Stichtag == tag ? $"Der Preis hat sich seit dem Holen geändert: Für {Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)} gilt {(neu is { } jetzt ? Angebotstext.Betrag(jetzt) : "keiner")} statt {(z.Ausgangspreis is { } vorher ? Angebotstext.Betrag(vorher) : "keiner")}{(z.Preiseinheit == 1 ? "" : $" je {z.Preiseinheit}")}. „Preise neu holen“ übernimmt den neuen Stand."
            : $"Preis vom {Angebotstext.Tag(stand.Stichtag)}; am {Angebotstext.Tag(tag)} gilt für {Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)} {(neu is { } n ? Angebotstext.Betrag(n) : "keiner")} statt {(z.Ausgangspreis is { } alt ? Angebotstext.Betrag(alt) : "keiner")}.";
    }

    /// <summary>Zuschläge und Mindermenge zum Angebot, wie sie heute gelten; gerechnet wird im Modul Preise.</summary>
    /// <param name="mitVorteilen">Auch die internen Mengenhinweise.</param>
    public async Task<Belegstand> BelegstandAsync(AngebotEintrag a, bool mitVorteilen, CancellationToken ct)
    {
        List<Angebotszuschlag> zuschlaege = [];
        List<string> hinweise = [];
        Dictionary<Guid, Mengenvorteil> vorteile = [];
        if (Auskunft is not { } auskunft)
        {
            return new(zuschlaege, hinweise, vorteile);
        }
        Task<Belegregeln> RegelnAsync(IEnumerable<(PositionEintrag P, MengenzeileEintrag Z)> ware) =>
            auskunft.BelegregelnAsync(new(a.Angebotsdatum, [.. ware.Select(w => Belegposition(w.P, w.Z))], a.Partner, a.Waehrung), ct);

        var waren = a.Geordnet.Where(p => p.Art is not (Angebotspositionsart.Text or Angebotspositionsart.Einmalkosten)).Select(p => (P: p, Zeilen: a.Zeilen(p), a.Zaehlt(p).Weise)).Where(w => w.Zeilen.Count > 0).ToList();
        var zaehlend = waren.Where(w => w.Weise == Zaehlweise.Normal).ToList();
        var staffel = a.Positionen.Any(p => a.Zaehlt(p).Weise == Zaehlweise.Normal && a.Zeilen(p).Count > 1);
        if (zaehlend.Count > 0 && zaehlend.TrueForAll(w => w.Zeilen.All(z => z.Wert is not null)))
        {
            // Bei einer Staffel stehen die Sätze fest, die Beträge erst mit der Bestellung.
            var regeln = await RegelnAsync(zaehlend.Select(w => (w.P, w.Zeilen.MinBy(z => z.Wert)!)));
            zuschlaege.AddRange(staffel ? Angebotszuschlaege.Saetze(regeln, regeln.Warenwert) : Angebotszuschlaege.Zeilen(regeln));
            hinweise.AddRange(regeln.Hinweise.Select(h => h.Text));
            if (mitVorteilen && !staffel)
            {
                foreach (var v in regeln.Mengenvorteile)
                {
                    vorteile[zaehlend.First(w => w.P.Nummer == v.Position).Zeilen[0].Id] = v;
                }
            }
        }
        foreach (var w in waren.Where(w => w.Weise != Zaehlweise.Normal && w.Zeilen.All(z => z.Wert is not null)))
        {
            var regeln = await RegelnAsync([(w.P, w.Zeilen[0])]);
            zuschlaege.AddRange(Angebotszuschlaege.AnPositionen(w.Zeilen.Count > 1 ? regeln with { Zeilen = [] } : regeln));
        }
        if (mitVorteilen)
        {
            // Wahlmengen und Alternativen stehen je für sich.
            foreach (var (p, z) in waren.Where(w => staffel || w.Weise != Zaehlweise.Normal).SelectMany(w => w.Zeilen.Where(z => z.Wert is not null).Select(z => (w.P, z))))
            {
                if (Belegposition(p, z).Groessere.Count > 0 && (await RegelnAsync([(p, z)])).Mengenvorteile is [var v, ..] && a.Zeilen(p).All(x => x.Menge != v.Menge))
                {
                    vorteile[z.Id] = v;
                }
            }
        }
        return new(zuschlaege, [.. hinweise.Distinct()], vorteile);
    }

    private static Belegposition Belegposition(PositionEintrag p, MengenzeileEintrag z)
    {
        var wert = z.Wert ?? 0m;
        // Ein kalkuliertes oder freies Teil hat keinen Materialpreis; sein Gewicht zählt nur für Zuschläge je kg auf den ganzen Beleg.
        return Preisstand.Aus(z.Preisstand)?.Position is not { } ware
            ? new(p.Nummer, wert, p.GewichtKg is { } kg && z.Einheit == "STK" ? kg * z.Menge : null)
            : ware with { Nr = p.Nummer, Positionswert = wert, Groessere = z is { Nachlass: null } && z.Preis != z.Ausgangspreis ? [] : [.. Mengenhinweis.Umrechnen(ware.Groessere, wert, z.Preiseinheit, z.Nachlass).Select(g => g with { Position = p.Nummer })] };
    }
}
