using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <param name="Position">In der neuen Rechnung; null = am ganzen Auftrag oder nicht übernommen.</param>
/// <param name="Warnung">Vor dem Bestätigen ansehen; sonst nur zur Kenntnis.</param>
internal sealed record Vorlagenhinweis(int? Position, string Text, bool Warnung);

/// <summary>Ein früherer Auftrag als Vorschlag für den nächsten; nichts davon ist gesichert.</summary>
/// <param name="Neu">So, wie er heute wäre: heutiger Preis, aktueller Index, Kundendaten von heute.</param>
/// <param name="Hinweise">Was sich seit damals geändert hat, ohne Preise.</param>
/// <param name="Preishinweise">Dasselbe zu Preis und Zahlungsbedingung.</param>
internal sealed record Auftragsvorlage(string Auftrag, DateOnly Eingang, AuftragAusgabe Neu, IReadOnlyList<Vorlagenhinweis> Hinweise, IReadOnlyList<Vorlagenhinweis> Preishinweise);

/// <summary>
/// Wiederholteil (Konzept Auftrag, Weg B): Positionen eines früheren Auftrags, gerechnet wie eine neue Bestellung. Übernommen wird, was bestellt ist; Preis, Index und Bedingungen gelten von heute, und jeder Unterschied zu damals steht dabei.
/// </summary>
internal sealed class Wiederholung(AuftragDbContext db, Auftragsdienst dienst, Auftragspruefung pruefung, IServiceProvider dienste)
{
    /// <param name="position">Nur diese; ohne Angabe alle.</param>
    public static async Task<IResult> Vorlage(string nummer, int? position, Wiederholung wiederholung, CancellationToken ct) => await wiederholung.ErzeugenAsync(nummer, position, ct);

    private async Task<IResult> ErzeugenAsync(string nummer, int? position, CancellationToken ct)
    {
        if (await dienst.LadeAsync(nummer, true, ct) is not { } alt)
        {
            return Antworten.NichtGefunden(AuftragEndpunkte.Was, nummer);
        }
        var gewaehlt = alt.Geordnet.Where(p => position is null || p.Nummer == position).ToList();
        if (gewaehlt.Count == 0)
        {
            return Antworten.NichtGefunden($"Position im Auftrag {alt.Nummer}", $"{position}");
        }
        List<Vorlagenhinweis> hinweise = [], preishinweise = [];
        var stamm = await dienst.ArtikelAsync(gewaehlt.Select(p => p.Artikel), ct);
        List<PositionEintrag> uebernommen = [];
        foreach (var p in gewaehlt)
        {
            // Eine einzeln gewählte Position will jemand noch einmal, auch wenn sie damals storniert wurde.
            var fehlt = p.Status == Positionsstatus.Storniert && position is null ? "wurde damals storniert"
                : p.Art == Auftragspositionsart.Einmalkosten ? "sind einmalige Kosten"
                : p is { Artikel: { } artikel } && !(p.Art == Auftragspositionsart.Zuschnitt && Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt)?.Werkstoff is not null) && dienste.GetService<IArtikelAuskunft>() is not null && !stamm.ContainsKey(artikel) ? $"Artikel {artikel} gibt es nicht mehr" : null;
            if (fehlt is null)
            {
                uebernommen.Add(p);
            }
            else
            {
                hinweise.Add(new(null, $"Nicht übernommen: {p.Bezeichnung} ({fehlt}).", p.Art != Auftragspositionsart.Einmalkosten && p.Status != Positionsstatus.Storniert));
            }
        }
        var (neu, _, problem) = await AuftragEndpunkte.NeuAsync(new(Partner: alt.Partner, Bestellart: alt.Bestellart, Positionen: [.. uebernommen.Select(Eingabe)]), true, db, dienst, dienste, ct);
        if (problem is not null)
        {
            return problem;
        }
        foreach (var (damals, heute) in uebernommen.Zip(neu!.Geordnet))
        {
            heute.Zeugnis ??= damals.Zeugnis;
            Teil(alt, neu, damals, heute, heute.Artikel is { } nr ? stamm.GetValueOrDefault(nr) : null, hinweise);
            Preis(damals, heute, alt.Waehrung, neu.Waehrung, preishinweise);
        }
        Kopf(alt, neu, position is null, hinweise, preishinweise);
        return Results.Ok(new Auftragsvorlage(alt.Nummer, alt.Eingang, await pruefung.AusgabeAsync(neu, ct), hinweise, preishinweise));
    }

    /// <summary>Was bestellt war, ohne Preis, Index und Termin: Die gelten von heute.</summary>
    private static PositionEingabe Eingabe(PositionEintrag p)
    {
        var z = Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt);
        var artikel = p.Artikel is not null && p.Art != Auftragspositionsart.Zuschnitt;
        return new PositionEingabe(
            Art: artikel ? p.Art == Auftragspositionsart.Fertigteil ? Auftragspositionsart.Fertigteil : Auftragspositionsart.Artikel : p.Art == Auftragspositionsart.Fertigteil ? Auftragspositionsart.Frei : p.Art,
            // Bei einem Zuschnitt nach Werkstoff wählt die Preisauskunft die Platte neu.
            Artikel: p.Art == Auftragspositionsart.Zuschnitt && z?.Werkstoff is not null ? null : p.Artikel,
            Index: artikel ? null : p.ArtikelIndex,
            Bezeichnung: artikel || p.Art == Auftragspositionsart.Zuschnitt ? null : p.Bezeichnung,
            BezeichnungEn: artikel || p.Art == Auftragspositionsart.Zuschnitt ? null : p.BezeichnungEn,
            Zeichnungsnummer: artikel ? null : p.Zeichnungsnummer,
            KundenSachnummer: p.KundenSachnummer,
            Text: p.Text,
            Menge: p.Art == Auftragspositionsart.Text ? null : p.Menge,
            Einheit: p.Einheit,
            Werkstoff: z?.Werkstoff ?? (artikel ? null : p.Werkstoff),
            Oberflaeche: z?.Oberflaeche ?? (artikel ? null : p.Oberflaeche),
            GewichtKg: artikel ? null : p.GewichtKg,
            Sorte: z?.Sorte, Farbe: z?.Farbe, Rezyklat: z?.Rezyklat, LaengeMm: z?.LaengeMm, BreiteMm: z?.BreiteMm, StaerkeMm: z?.StaerkeMm, AusgangsdickeMm: z?.AusgangsdickeMm,
            DickentoleranzMm: z?.DickentoleranzMm, DickentoleranzMinusMm: z?.DickentoleranzMinusMm, MasstoleranzMm: z?.MasstoleranzMm, Kante: z?.Kante,
            // Für einen Artikel sucht der Dienst selbst: erst das Angebot, dann der letzte Auftrag.
            LieferzeitAt: artikel ? null : p.LieferzeitAt,
            Beistellung: p.Beistellung);
    }

    private void Teil(AuftragEintrag alt, AuftragEintrag neu, PositionEintrag damals, PositionEintrag heute, ArtikelInfo? info, List<Vorlagenhinweis> l)
    {
        void Sage(string text, bool warnung = true) => l.Add(new(heute.Nummer, text, warnung));
        if (info is not null && damals.Art != Auftragspositionsart.Zuschnitt)
        {
            if (info.Gesperrt)
            {
                Sage($"Artikel {info.Nummer} ist gesperrt{(info.ErsetztDurch is { } ersatz ? $", ersetzt durch {ersatz}" : "")}.");
            }
            if (heute.ArtikelIndex != damals.ArtikelIndex)
            {
                Sage($"Index {heute.ArtikelIndex ?? "fehlt"} statt {damals.ArtikelIndex ?? "ohne Index"}.");
            }
            if (heute.ArtikelIndex is { } index && info.Indizes?.FirstOrDefault(i => i.Index == index) is { Status: not "Freigegeben" } stand)
            {
                Sage($"Index {index} ist {(stand.Status == "Gesperrt" ? "gesperrt" : "noch nicht freigegeben")}.");
            }
            // Bestellte Zeichnung und bestellter Werkstoff gegen den Stamm von heute; danach, was sich am selben Artikel geändert hat.
            var unterschiede = dienst.Unterschiede(alt, damals, info);
            foreach (var u in unterschiede)
            {
                Sage($"{(u.Merkmal == Abweichungsmerkmal.Zeichnung ? "Zeichnung" : "Werkstoff")} {u.Artikel ?? "fehlt"} statt {u.Bestellt}.");
            }
            if (!unterschiede.Any(u => u.Merkmal == Abweichungsmerkmal.Werkstoff) && Werkstoff(damals) is { } war && Werkstoff(heute) is var ist && war != ist)
            {
                Sage($"Werkstoff {ist ?? "fehlt"} statt {war}.");
            }
        }
        if (damals.Zeugnis != heute.Zeugnis)
        {
            Sage($"Zeugnis {heute.Zeugnis ?? "keines"} statt {damals.Zeugnis ?? "keines"}.", false);
        }
        if (alt.Zu(damals).Count > 1)
        {
            Sage("Damals in Teillieferungen; hier steht die ganze Menge in einer.", false);
        }
        if (damals.Text is not null)
        {
            Sage("Der Text zur Position ist übernommen. Bitte prüfen, ob er noch gilt.", false);
        }
    }

    /// <summary>Werkstoff, mit dem der Artikel in den Auftrag kam (<see cref="Preisstand.Artikelwerkstoff"/>).</summary>
    private static string? Werkstoff(PositionEintrag p) =>
        Preisstand.Aus(p.Preisstand)?.Artikelwerkstoff is { } w && w.StartsWith(p.Artikel + "|", StringComparison.Ordinal) ? w[(p.Artikel!.Length + 1)..] : null;

    private static void Preis(PositionEintrag damals, PositionEintrag heute, string alteWaehrung, string waehrung, List<Vorlagenhinweis> l)
    {
        if (heute.Art == Auftragspositionsart.Text || damals.Preis is not { } war)
        {
            return;
        }
        string Bild(decimal preis, int je, string w) => $"{Auftragsregeln.Betrag(preis)}\u00a0{(w == "EUR" ? "€" : w)} je {(je == 1 ? "" : $"{je} ")}{Einheiten.Anzeige(heute.Einheit)}";
        var vonHand = damals.Preisquelle == Auftragspreisquelle.Hand ? $", damals von Hand{(damals.Preisgrund is { } grund ? $": {grund}" : "")}" : "";
        var alt = Bild(war, damals.Preiseinheit, alteWaehrung);
        if (heute.Preis is not { } ist)
        {
            l.Add(new(heute.Nummer, $"Heute gibt es keinen Preis. Zuletzt {alt}{vonHand}.", true));
        }
        else if (alteWaehrung != waehrung)
        {
            l.Add(new(heute.Nummer, $"Preis {Bild(ist, heute.Preiseinheit, waehrung)}, zuletzt {alt}{vonHand}.", true));
        }
        else if (ist * damals.Preiseinheit != war * heute.Preiseinheit)
        {
            var prozent = Math.Round((ist * damals.Preiseinheit / (war * heute.Preiseinheit) - 1m) * 100m, 1, MidpointRounding.AwayFromZero);
            l.Add(new(heute.Nummer, $"Preis {Bild(ist, heute.Preiseinheit, waehrung)} statt {alt} ({(prozent > 0 ? "+" : prozent < 0 ? "−" : "")}{Auftragsregeln.Zahl(Math.Abs(prozent))}\u00a0%{vonHand}).", true));
        }
    }

    private static void Kopf(AuftragEintrag alt, AuftragEintrag neu, bool ganz, List<Vorlagenhinweis> l, List<Vorlagenhinweis> preise)
    {
        // Wer nur ein Teil übernimmt, hat den Kopf schon vor sich.
        if (!ganz)
        {
            return;
        }
        if (alt.Lieferanschrift != neu.Lieferanschrift)
        {
            l.Add(new(null, $"Lieferung {(neu.Lieferanschrift is null ? "wie Rechnung" : "an die Lieferanschrift aus dem Kundenstamm")}, damals {(alt.Lieferanschrift is { } a ? $"an {a.ReplaceLineEndings(", ")}" : "wie Rechnung")}.", true));
        }
        if (alt.Lieferbedingung != neu.Lieferbedingung)
        {
            l.Add(new(null, $"Lieferbedingung „{neu.Lieferbedingung ?? "keine"}“ statt „{alt.Lieferbedingung ?? "keine"}“.", true));
        }
        if (alt.Zahlungsbedingung != neu.Zahlungsbedingung)
        {
            preise.Add(new(null, $"Zahlungsbedingung „{neu.Zahlungsbedingung ?? "keine"}“ statt „{alt.Zahlungsbedingung ?? "keine"}“.", true));
        }
    }
}
