using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>Kunde des neuen Angebots.</summary>
/// <param name="Gleicher">Derselbe wie im alten, auch wenn der Satz inzwischen zusammengeführt ist.</param>
internal sealed record Kopierkunde(string? Partner, string Name, bool Gleicher, KundeInfo? Info, Vorhabenbefund? Befund);

/// <param name="Angebot">Fertig gerechnet, ohne Nummer.</param>
internal sealed record Kopie(AngebotEintrag Angebot, IReadOnlyList<string> Hinweise, IReadOnlyList<Kopieposition> Positionen, int Handpreise);

/// <summary>
/// Baut aus einem Angebot ein neues. Vorschau und Anlegen gehen denselben Weg, damit das Angebot wird, was die Vorschau gezeigt hat. Übernommen wird, was angeboten ist; Preise, Lieferzeit, Bedingungen und Texte
/// entstehen für den heutigen Tag und den Kunden neu.
/// </summary>
internal sealed class Kopierdienst(IServiceProvider dienste, IBerechtigungen rechte, IAktuellerBenutzer benutzer, Angebotsdienst dienst, Angebotspreise preise)
{
    /// <summary>Kunde der Eingabe oder die Meldung am Feld.</summary>
    public async Task<(Kopierkunde? Kunde, string? Feld, string? Fehler)> KundeAsync(AngebotEintrag vorlage, KopieEingabe e, CancellationToken ct)
    {
        var (partner, name) = (Angebotsregeln.Leer(e.Partner), Angebotsregeln.Leer(e.Kunde));
        if (partner is null && name?.Length > Angebotsregeln.KundeMaxLaenge)
        {
            return (null, "kunde", $"Höchstens {Angebotsregeln.KundeMaxLaenge} Zeichen.");
        }
        var bleibt = partner is null && (name is null || (vorlage.Partner is null && name == vorlage.Kunde));
        if (bleibt)
        {
            (partner, name) = (vorlage.Partner, vorlage.Kunde);
        }
        if (partner is null)
        {
            return (new(null, name!, bleibt, null, null), null, null);
        }
        var kunden = dienste.GetService<IKundenAuskunft>();
        if (kunden is null || await kunden.LesenAsync(partner, ct) is not { } info)
        {
            // Ohne das Modul Partner bleibt das Abbild des alten Angebots; ein gelöschter Kunde fällt mit der Prüfung auf.
            return bleibt && kunden is null ? (new(partner, name!, true, null, null), null, null) : (null, "partner", $"Den Kunden {partner} gibt es nicht.");
        }
        var gleich = bleibt || info.Nummer == vorlage.Partner || (vorlage.Partner is { } alt && info.FruehereNummern.Contains(alt));
        return (new(info.Nummer, info.Kurzname, gleich, info, await kunden.PruefeAsync(partner, Vorhaben.Angebot, ct)), null, null);
    }

    /// <summary>Kopf und Positionen des neuen Angebots.</summary>
    /// <param name="nurAuswahl">Beim Anlegen: nicht gewählte Positionen gar nicht erst rechnen.</param>
    public async Task<Kopie> BauenAsync(AngebotEintrag vorlage, Kopierart art, Kopierkunde kunde, KopieEingabe e, bool nurAuswahl, CancellationToken ct)
    {
        var einstellung = await dienst.EinstellungAsync(ct);
        var a = AngebotEndpunkte.Entwurf(einstellung, dienst);
        (a.BetreuerId, a.Betreuer) = (benutzer.Id, await dienst.PersonennameAsync(ct));
        (a.Herkunft, a.Herkunftsversion, a.Kopierart, a.Altwaehrung) = (vorlage.Nummer, vorlage.Versionsnummer, art, vorlage.Waehrung);
        List<string> hinweise = [];
        await KopfAsync(a, vorlage, art, kunde, hinweise, ct);

        var posten = Angebotsdienst.Kopierposten(vorlage);
        var vorschlag = Kopierregeln.Vorschlag(art, posten).ToDictionary(v => v.Id);
        var gewaehlt = Kopierregeln.Auswahl(posten, e.Positionen is { } nummern ? posten.Where(p => nummern.Contains(p.Nummer)).Select(p => p.Id).ToHashSet() : vorschlag.Values.Where(v => v.Uebernehmen).Select(v => v.Id).ToHashSet());
        var bezuege = Kopierregeln.Bezuege(posten, gewaehlt);

        Dictionary<Guid, PositionEintrag> neue = [];
        Dictionary<Guid, List<string>> meldungen = [];
        foreach (var p in vorlage.Geordnet.Where(p => !nurAuswahl || gewaehlt.Contains(p.Id)))
        {
            var texte = meldungen[p.Id] = [];
            var neu = neue[p.Id] = Angebotsdienst.Anfuegen(a, Position(p, kunde.Gleicher));
            if (p.Text == Angebotsregeln.Absage(vorlage.Englisch))
            {
                neu.Text = Angebotsregeln.Absage(a.Englisch);
            }
            await MengenAsync(a, neu, vorlage, p, vorschlag[p.Id].Restmenge, kunde, e.Handpreise, texte, ct);
            Lieferzeit(p, neu, texte);
        }
        var artikel = await ArtikelAsync(neue.Values, ct);
        foreach (var (id, neu) in neue)
        {
            var alt = posten.First(p => p.Id == id);
            (neu.Zaehlweise, var bezug) = bezuege.TryGetValue(id, out var b) ? b : (alt.Zaehlweise, null);
            neu.BezugId = bezug is { } ziel && neue.TryGetValue(ziel, out var haupt) ? haupt.Id : null;
            if (neu.Zaehlweise != alt.Zaehlweise)
            {
                meldungen[id].Add("Die Hauptposition kommt nicht mit; diese zählt jetzt in die Summe.");
            }
            if (neu.Artikel is { } nummer && artikel.GetValueOrDefault(nummer) is { } stamm)
            {
                meldungen[id].AddRange(Sperren(neu, stamm));
            }
        }
        var positionen = vorlage.Geordnet.Where(p => neue.ContainsKey(p.Id)).Select(p => Ausgabe(a, vorlage, p, neue[p.Id], gewaehlt.Contains(p.Id), vorschlag[p.Id].Grund, meldungen[p.Id])).ToList();
        foreach (var weg in neue.Where(n => !gewaehlt.Contains(n.Key)).Select(n => n.Value))
        {
            foreach (var z in a.Zeilen(weg))
            {
                a.Mengenzeilen.Remove(z);
            }
            a.Positionen.Remove(weg);
        }
        Nummerieren(a);
        if (e.Handpreise)
        {
            // Preise von Hand stammen von ihnen; mit Vier-Augen gibt sie keiner von ihnen frei.
            a.Bearbeiter = [.. vorlage.Bearbeiter.Concat(a.Bearbeiter).Distinct()];
        }
        await dienst.KontaktAsync(a, ct);
        await dienst.TexteAsync(a, ct);
        a.Steuersatz = Angebotsdienst.Steuersatz(einstellung, a.Steuerfall);
        await dienst.RechnenAsync(a, ct);
        return new(a, hinweise, positionen, vorlage.Geordnet.SelectMany(vorlage.Zeilen).Count(z => Handpreis(z) is not null));
    }

    private async Task KopfAsync(AngebotEintrag a, AngebotEintrag vorlage, Kopierart art, Kopierkunde kunde, List<string> hinweise, CancellationToken ct)
    {
        await dienst.KundendatenAsync(a, kunde.Partner, kunde.Name, ct);
        if (kunde.Gleicher)
        {
            if (kunde.Info is not { } info)
            {
                (a.Sprache, a.Waehrung, a.Steuerfall, a.Anschrift, a.Ansprechpartner, a.AnsprechpartnerEMail) =
                    (Angebotsregeln.Belegsprache(vorlage.Sprache), vorlage.Waehrung, vorlage.Steuerfall, vorlage.Anschrift, vorlage.Ansprechpartner, vorlage.AnsprechpartnerEMail);
                (a.Zahlungsbedingung, a.Lieferbedingung) = (vorlage.Zahlungsbedingung, vorlage.Lieferbedingung);
            }
            else
            {
                await dienst.SpracheAsync(a, Angebotsregeln.Belegsprache(vorlage.Sprache), ct);
                // Mit wem gesprochen wurde, zählt mehr als die Vorgabe, solange die Person noch dort ist.
                if (info.Ansprechpartner.FirstOrDefault(p => p.Name == vorlage.Ansprechpartner) is { } person)
                {
                    (a.Ansprechpartner, a.AnsprechpartnerEMail) = (vorlage.Ansprechpartner, Angebotsdienst.Kurz(person.EMail, Angebotsregeln.EmpfaengerMaxLaenge));
                }
            }
            if (art == Kopierart.Offene)
            {
                // Der Rest gehört weiter zu derselben Anfrage; eine Kopie ist ein neues Geschäft.
                (a.Anfrage, a.Kundenreferenz, a.Anfragedatum) = (vorlage.Anfrage, vorlage.Kundenreferenz, vorlage.Anfragedatum);
            }
            else if (vorlage.Anfrage is not null || vorlage.Kundenreferenz is not null)
            {
                hinweise.Add("Bezug zur Anfrage und Anfragenummer des Kunden kommen nicht mit.");
            }
        }
        else
        {
            hinweise.Add($"Für „{kunde.Name}“ gelten dessen Bedingungen, Sprache, Währung und Preise. Kunden-Sachnummern und Anfrage von „{vorlage.Kunde}“ kommen nicht mit.");
        }
        if (vorlage.KopftextEigen || vorlage.FusstextEigen)
        {
            hinweise.Add($"{(vorlage is { KopftextEigen: true, FusstextEigen: true } ? "Eigener Kopf- und Fußtext kommen" : vorlage.KopftextEigen ? "Der eigene Kopftext kommt" : "Der eigene Fußtext kommt")} nicht mit; es gilt der Textbaustein.");
        }
        if (Angebotsregeln.Offen(vorlage.Status) || vorlage.RestGilt(Angebotsdienst.Heute()))
        {
            hinweise.Add($"Angebot {vorlage.Kennung} bleibt offen. Ersetzt das neue es, dort absagen.");
        }
        if (art == Kopierart.Offene && (await dienst.KopienAsync(vorlage.Nummer, ct)).Where(k => k is { Art: Kopierart.Offene, Status: not Angebotsstatus.Verworfen }).Select(k => k.Nummer).ToList() is { Count: > 0 } schon)
        {
            hinweise.Add($"Offene Positionen sind schon in Angebot {string.Join(", ", schon)} übernommen.");
        }
    }

    private static PositionEintrag Position(PositionEintrag p, bool gleicherKunde) => new()
    {
        Art = p.Art,
        Artikel = p.Artikel,
        ArtikelIndex = p.ArtikelIndex,
        Zeichnungsnummer = p.Zeichnungsnummer,
        KundenSachnummer = gleicherKunde ? p.KundenSachnummer : null,
        Bezeichnung = p.Bezeichnung,
        BezeichnungEn = p.BezeichnungEn,
        Artikelart = p.Artikelart,
        Werkstoff = p.Werkstoff,
        Oberflaeche = p.Oberflaeche,
        GewichtKg = p.GewichtKg,
        Beistellung = p.Beistellung,
        Sorte = p.Sorte,
        Farbe = p.Farbe,
        Rezyklat = p.Rezyklat,
        LaengeMm = p.LaengeMm,
        BreiteMm = p.BreiteMm,
        StaerkeMm = p.StaerkeMm,
        AusgangsdickeMm = p.AusgangsdickeMm,
        DickentoleranzMm = p.DickentoleranzMm,
        DickentoleranzMinusMm = p.DickentoleranzMinusMm,
        MasstoleranzMm = p.MasstoleranzMm,
        Kante = p.Kante,
        Eigentum = p.Eigentum,
        // Älteste Angebote nennen das Teil der Einmalkosten im Text; der Verweis steht im Bezug.
        Text = p.Art == Angebotspositionsart.Einmalkosten && Angebotsangaben.AlterBezug(p.Text) is not null ? null : p.Text,
    };

    private async Task MengenAsync(AngebotEintrag a, PositionEintrag neu, AngebotEintrag vorlage, PositionEintrag p, decimal? restmenge, Kopierkunde kunde, bool handpreise, List<string> texte, CancellationToken ct)
    {
        List<(MengenzeileEintrag Alt, MengenzeileEintrag Neu)> zeilen = [];
        foreach (var z in vorlage.Zeilen(p).Take(restmenge is null ? int.MaxValue : 1))
        {
            var zeile = new MengenzeileEintrag
            {
                Id = Guid.CreateVersion7(),
                AngebotId = a.Id,
                PositionId = neu.Id,
                Positionsnummer = neu.Nummer,
                Menge = restmenge ?? z.Menge,
                Einheit = z.Einheit,
                Preiseinheit = z.Preiseinheit,
                Altpreis = z.Preis,
                Altpreiseinheit = z.Preis is null ? null : z.Preiseinheit,
            };
            a.Mengenzeilen.Add(zeile);
            zeilen.Add((z, zeile));
        }
        if (zeilen.Count == 0)
        {
            return;
        }
        if (Angebotspreise.HatListenpreis(neu))
        {
            await ListenpreiseAsync(a, neu, [.. zeilen.Select(z => z.Neu)], zeilen.TrueForAll(z => z.Alt.Preis is null) ? null : zeilen[0].Alt.Preiseinheit, texte, ct);
        }
        else if (p.Kalkulation is not null)
        {
            await KalkulationspreiseAsync(a, neu, p, zeilen, kunde, texte, ct);
        }
        var ohne = 0;
        foreach (var (alt, zeile) in zeilen)
        {
            var hand = Handpreis(alt) is not null;
            // Ein fester Preis gilt für seine Menge und Währung, ein Nachlass in % für jeden Preis.
            var fest = hand && alt.Nachlass is null;
            var passt = handpreise && hand && (fest ? alt.Menge == zeile.Menge && a.Waehrung == vorlage.Waehrung : zeile.Grundpreis is not null);
            zeile.Nachlass = passt ? alt.Nachlass : null;
            zeile.Rechnen(passt && fest ? alt.Preis : null);
            ohne += handpreise && hand && !passt ? 1 : 0;
            neu.Preisgrund = passt ? p.Preisgrund : neu.Preisgrund;
        }
        if (ohne > 0)
        {
            texte.Add(a.Waehrung != vorlage.Waehrung ? $"Der Preis von Hand steht in {vorlage.Waehrung} und kommt nicht mit." : "Der Preis von Hand oder Nachlass passt nicht zur neuen Menge und kommt nicht mit.");
        }
    }

    private async Task ListenpreiseAsync(AngebotEintrag a, PositionEintrag neu, IReadOnlyList<MengenzeileEintrag> zeilen, int? preiseinheit, List<string> texte, CancellationToken ct)
    {
        if (neu is { Art: Angebotspositionsart.Artikel, Artikel: { } nummer })
        {
            var stamm = dienste.GetService<IArtikelAuskunft>() is { } auskunft && await auskunft.LesenAsync([nummer], ct) is [var gefunden, ..] ? gefunden : null;
            if (stamm is null)
            {
                texte.Add($"Den Artikel {nummer} gibt es nicht mehr.");
            }
            else if (stamm.AktuellerIndex != neu.ArtikelIndex)
            {
                texte.Add($"Index {neu.ArtikelIndex ?? "–"} → {stamm.AktuellerIndex ?? "–"}.");
                neu.ArtikelIndex = stamm.AktuellerIndex;
            }
        }
        await preise.HolenAsync(a, neu, zeilen, preiseinheit, ct);
        if (zeilen.Any(z => Preisstand.Aus(z.Preisstand)?.Vereinbart == true))
        {
            texte.Add($"Preis mit „{a.Kunde}“ vereinbart.");
        }
    }

    /// <summary>Preise aus der geltenden freigegebenen Fassung; ohne sie bleibt die Position ohne Preis und sagt, warum.</summary>
    private async Task KalkulationspreiseAsync(AngebotEintrag a, PositionEintrag neu, PositionEintrag p, List<(MengenzeileEintrag Alt, MengenzeileEintrag Neu)> zeilen, Kopierkunde kunde, List<string> texte, CancellationToken ct)
    {
        var nummer = p.Kalkulation!.Value;
        (neu.Kalkulation, neu.Kalkulationsversion) = (nummer, p.Kalkulationsversion);
        if (await dienst.KalkulationAsync(nummer, null, ct) is not { } k)
        {
            texte.Add(await rechte.HatAsync(KalkulationRechte.KalkulationSehen, ct) ? $"Zu Kalkulation {nummer} gibt es keine gültige freigegebene Fassung; die Position kommt ohne Preis."
                : $"Kalkulation {nummer}: Ihnen fehlt das Recht, Kalkulationen zu sehen; die Position kommt ohne Preis.");
            return;
        }
        neu.Kalkulationsversion = k.Version;
        if (k.Version != p.Kalkulationsversion)
        {
            texte.Add($"Kalkulation {nummer}: Fassung {p.Kalkulationsversion} → {k.Version}.");
        }
        if (!string.Equals(k.Index, neu.ArtikelIndex, StringComparison.OrdinalIgnoreCase))
        {
            texte.Add($"Index {neu.ArtikelIndex ?? "–"} → {k.Index}.");
            // Werkstoff, Oberfläche und Gewicht galten nur für die alte Zeichnung.
            (neu.ArtikelIndex, neu.Werkstoff, neu.Oberflaeche, neu.GewichtKg) = (k.Index, null, null, null);
        }
        if (p.Art == Angebotspositionsart.Einmalkosten)
        {
            var bisher = p.Kalkulationsversion is { } v && v != k.Version ? await dienst.KalkulationAsync(nummer, v, ct) : k;
            var fehlt = false;
            foreach (var (alt, zeile) in zeilen)
            {
                var betrag = Einmalkosten(k, bisher, p.Bezeichnung, alt.Grundpreis)?.Angebotswert;
                zeile.Grundpreis = Angebotsdienst.InEuro(a) ? betrag : null;
                fehlt |= betrag is null;
            }
            if (fehlt)
            {
                texte.Add($"„{p.Bezeichnung}“ gibt es in Fassung {k.Version} nicht mehr; ohne Preis.");
            }
            return;
        }
        neu.LieferzeitAt = k.LieferzeitAt;
        foreach (var (_, zeile) in zeilen)
        {
            zeile.Grundpreis = Angebotsdienst.JeEinheit(a, k, zeile.Menge);
        }
        if (p.Kalkulationsversion is { } alteVersion && alteVersion != k.Version && await dienst.KalkulationAsync(nummer, alteVersion, ct) is { } alte
            && k.Einmalkosten.Select(e => e.Bezeichnung).Except(alte.Einmalkosten.Select(e => e.Bezeichnung)).ToList() is { Count: > 0 } dazu)
        {
            texte.Add($"Neu in Fassung {k.Version}, nicht im Angebot: Einmalkosten {string.Join(", ", dazu.Select(d => $"„{d}“"))}.");
        }
        if (!kunde.Gleicher && k.Kunde is { } fuer && fuer != kunde.Name && k.Partner != kunde.Partner)
        {
            texte.Add($"Kalkuliert ist für „{fuer}“.");
        }
    }

    /// <summary>Einmalkosten nach ihrem Namen; ist er im Angebot geändert, über ihren Betrag in der bisherigen Fassung.</summary>
    private static KalkulierteEinmalkosten? Einmalkosten(KalkulationInfo k, KalkulationInfo? bisher, string bezeichnung, decimal? betrag) =>
        k.Einmalkosten.FirstOrDefault(e => e.Bezeichnung == bezeichnung)
        ?? (bisher?.Einmalkosten.Where(e => e.Angebotswert == betrag).ToList() is [var alte] ? k.Einmalkosten.FirstOrDefault(e => e.Bezeichnung == alte.Bezeichnung) : null);

    private static void Lieferzeit(PositionEintrag p, PositionEintrag neu, List<string> texte)
    {
        if (p.LieferzeitAt is { } alt && alt != neu.LieferzeitAt)
        {
            texte.Add(neu.LieferzeitAt is { } jetzt ? $"Lieferzeit {jetzt} statt {alt} Arbeitstage." : $"Lieferzeit neu angeben (bisher {alt} Arbeitstage).");
        }
    }

    private async Task<Dictionary<string, ArtikelInfo>> ArtikelAsync(IEnumerable<PositionEintrag> positionen, CancellationToken ct) =>
        dienste.GetService<IArtikelAuskunft>() is { } stamm ? (await stamm.LesenAsync([.. positionen.Select(p => p.Artikel).OfType<string>().Distinct()], ct)).ToDictionary(x => x.Nummer) : [];

    private static IEnumerable<string> Sperren(PositionEintrag p, ArtikelInfo stamm)
    {
        if (stamm.Gesperrt)
        {
            yield return $"Artikel {stamm.Nummer} ist gesperrt.";
        }
        if (Angebotsdienst.IndexGesperrt(p, stamm))
        {
            yield return $"Index {p.ArtikelIndex} ist gesperrt.";
        }
        if (Angebotsdienst.NeuererIndex(p, stamm) is { } neuer)
        {
            yield return $"Am Artikel gibt es Index {neuer}; der Preis gilt für Index {p.ArtikelIndex}.";
        }
    }

    /// <summary>„3 % Nachlass“, „5 % Aufschlag“ oder „Preis von Hand“; null = unverändert kalkulierter Preis oder Listenpreis.</summary>
    private static string? Handpreis(MengenzeileEintrag z) => z.Nachlass is { } n ? $"{Angebotstext.Prozent(Math.Abs(n))} {(n < 0 ? "Aufschlag" : "Nachlass")}" : z.Abweichend ? "Preis von Hand" : null;

    private static Kopieposition Ausgabe(AngebotEintrag a, AngebotEintrag vorlage, PositionEintrag p, PositionEintrag neu, bool gewaehlt, string? grund, List<string> texte)
    {
        var (alte, zeilen) = (vorlage.Zeilen(p), a.Zeilen(neu));
        return new(p.Nummer, p.Art, p.Bezeichnung, neu.Artikel, neu.ArtikelIndex, neu.Zeichnungsnummer, gewaehlt, grund,
            p.Art == Angebotspositionsart.Einmalkosten ? vorlage.Positionen.FirstOrDefault(x => x.Id == p.BezugId && x.Art != Angebotspositionsart.Einmalkosten)?.Nummer : null, texte,
            [.. zeilen.Select((z, i) => new Kopiemenge(z.Menge, Einheiten.Anzeige(z.Einheit), z.Altpreis, z.Altpreiseinheit ?? z.Preiseinheit, z.Preis, z.Preiseinheit,
                a.Waehrung == vorlage.Waehrung ? Kopierregeln.Aenderung(z.Altpreis, z.Altpreiseinheit ?? 1, z.Preis, z.Preiseinheit) : null, Handpreis(alte[i]), z.Preis is null ? KeinPreis(a, p, z) : null))]);
    }

    private static string KeinPreis(AngebotEintrag a, PositionEintrag p, MengenzeileEintrag z) =>
        Preisstand.Aus(z.Preisstand)?.KeinPreis ?? (p.Kalkulation is null ? "Preis neu angeben." : !Angebotsdienst.InEuro(a) ? Angebotsdienst.NichtInEuro(a) : p.Art == Angebotspositionsart.Einmalkosten ? "Kein Preis." : $"{Angebotstext.Zahl(z.Menge)} {Einheiten.Anzeige(z.Einheit)} sind nicht kalkuliert.");

    private static void Nummerieren(AngebotEintrag a)
    {
        var nummer = 0;
        foreach (var p in a.Geordnet.ToList())
        {
            p.Nummer = nummer += Angebotsregeln.Schritt;
            foreach (var z in a.Zeilen(p))
            {
                z.Positionsnummer = p.Nummer;
            }
        }
    }
}
