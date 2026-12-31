using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Fertigung.Persistenz;

/// <param name="Schluessel">Vom Gerät erzeugt; derselbe bucht nur einmal.</param>
/// <param name="Charge">Gescannter Code oder getippte Nummer; null bei Material ohne Chargenpflicht.</param>
/// <param name="Material">Position; null = die passende.</param>
/// <param name="Menge">In der Einheit der Position; null = der offene Bedarf.</param>
/// <param name="Grund">Nötig, wenn mehr zugeordnet wird, als von der Charge frei ist.</param>
internal sealed record Zuordnungseingabe(Guid Schluessel, int? Karte = null, string? Charge = null, Guid? Material = null, decimal? Menge = null, string? Grund = null);

/// <param name="Menge">In der Einheit der Charge, wenn sie keine Maße hat; bei Material ohne Charge in der Einheit der Position.</param>
/// <param name="DickeMm">Tatsächliche Dicke.</param>
internal sealed record Resteingabe(Guid Schluessel, string? Charge = null, Guid? Material = null, decimal? Menge = null, decimal? LaengeMm = null, decimal? BreiteMm = null, decimal? DickeMm = null);

/// <param name="Verbraucht">Wie viele der gemeldeten Stück aus dieser Charge sind; Pflicht, sobald Stück gemeldet sind. Ihr Material bleibt zugeordnet.</param>
/// <param name="Gemeldet">Gemeldete Stück, die das Gerät bei der Frage zeigte; sind es inzwischen mehr, stimmt die Antwort nicht mehr.</param>
internal sealed record Ruecknahmeeingabe(Guid Schluessel, string? Grund = null, int? Verbraucht = null, int? Gemeldet = null);

/// <summary>
/// Chargen zuordnen, Reste zurücklegen und beides zurücknehmen. Wie bei der Rückmeldung sperrt jede Buchung zuerst den Auftrag und dann die Charge; doppelt Gescanntes und erneut Gesendetes bucht einmal.
/// Was daraus im Modul Material entsteht (Fertigungslos, Reststück), gleicht <see cref="Losabgleich"/> danach ab.
/// </summary>
internal sealed class Materialdienst(FertigungDbContext db, Fertigungsdienst dienst, Losabgleich abgleich, IAktuellerBenutzer benutzer, IBerechtigungen rechte, IServiceProvider dienste)
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly IReadOnlyDictionary<string, string> KeineFehler = new Dictionary<string, string>();

    public async Task<Rueckmeldeergebnis> ZuordnenAsync(string nummer, Zuordnungseingabe e, CancellationToken ct)
    {
        if (Eingaben(e.Schluessel, e.Grund, e.Menge) is { } falsch)
        {
            return falsch;
        }
        if (await SchonGebuchtAsync(e.Schluessel, ct) is { } schon)
        {
            return schon;
        }
        var charge = Fertigungsregeln.Leer(e.Charge);
        var code = Scancode.Lies(charge);
        if (code is { Art: not Scancode.Charge })
        {
            return Falsch("charge", $"Das ist ein Code für „{Scancode.Arten[code.Art]}“. Bitte den Aufkleber am Material scannen.");
        }
        // Alles aus anderen Modulen lesen, bevor die Zeile gesperrt ist: So hält eine Buchung nie zwei Verbindungen.
        if (await db.Voll.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } vorher)
        {
            return NichtGefunden("Diesen Auftrag gibt es nicht.");
        }
        Chargenlage? lage = null;
        if (charge is not null)
        {
            var chargen = dienste.GetRequiredService<IChargen>();
            // Eine Charge kann selbst mit „CH“ beginnen; der Code auf dem Aufkleber geht vor.
            lage = code is null ? await chargen.LageAsync(charge, ct) : await chargen.LageAsync(code.Schluessel, ct) ?? await chargen.LageAsync(charge, ct);
            if (lage is null)
            {
                return Falsch("charge", $"Die Charge {code?.Schluessel ?? charge} gibt es nicht.");
            }
        }
        var artikel = await dienst.ArtikelAsync(vorher, ct);
        var einwand = lage is null ? null : await EinwandAsync(vorher, lage, artikel, ct);

        Rueckmeldeergebnis ergebnis;
        await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
        {
            var a = (await db.SperrenAsync(vorher.Id, ct))!;
            if (await SchonGebuchtAsync(e.Schluessel, ct) is { } inzwischen)
            {
                return inzwischen;
            }
            if (!Fertigungsregeln.Meldbar(a.Status))
            {
                return Gesperrt($"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}{(a.Status == Fertigungsstatus.Angelegt ? " und noch nicht freigegeben" : "")}.");
            }
            if (a.Halte.Count > 0)
            {
                return Gesperrt($"Der Auftrag ist angehalten: {string.Join(" ", a.Halte.Select(h => h.Grund))}");
            }
            if (e.Karte is { } karte && Rueckmeldedienst.Kartenbefund(a, karte) is { } ungueltig)
            {
                return Gesperrt(ungueltig);
            }
            // Dieselbe Teilenummer, aber inzwischen ein anderer Index: Die Prüfung von eben gilt nicht mehr.
            if ((a.Artikel, a.ArtikelIndex) != (vorher.Artikel, vorher.ArtikelIndex))
            {
                return new(Meldebefund.Veraltet, null, null, "Der Auftrag hat sich eben geändert. Bitte neu scannen.", KeineFehler);
            }
            var (m, passt) = Position(a, e.Material, lage);
            if (m is null)
            {
                return passt;
            }
            if (lage is null && m.Artikel is { } pflicht && artikel.GetValueOrDefault(pflicht)?.Chargenpflichtig == true)
            {
                return Falsch("charge", $"{m.Bezeichnung} ist chargenpflichtig. Bitte den Aufkleber am Material scannen.");
            }
            if (lage is null && m.Artikel is { } sorte && artikel.GetValueOrDefault(sorte)?.Rezyklat is "Rezyklat" or "Mahlgut" && a.NurNeuware(artikel))
            {
                return Gesperrt($"{m.Bezeichnung} ist Regenerat. Für diesen Auftrag ist nur Neuware erlaubt.");
            }
            if (einwand is not null)
            {
                return Gesperrt(einwand);
            }
            var soll = Soll(m, a.Fertigungsmenge);
            var gebucht = a.Gebucht.Where(x => x.MaterialId == m.Id && x.Art == Materialbuchung.Einsatz).ToList();
            var buchung = Neu(a, e.Schluessel, Materialbuchung.Einsatz, m.Id, m.Artikel ?? m.Bezeichnung);
            (buchung.Karte, buchung.Grund) = (e.Karte, Fertigungsregeln.Leer(e.Grund));
            if (lage is null)
            {
                var menge = e.Menge ?? soll.Soll - gebucht.Sum(x => x.Menge);
                if (menge <= 0m)
                {
                    return e.Menge is null ? new(Meldebefund.Schongebucht, gebucht.LastOrDefault()?.Id, null, "Der Bedarf ist schon zugeordnet.", KeineFehler) : Falsch("menge", "Die Menge muss größer als 0 sein.");
                }
                (buchung.Menge, buchung.Einheit, buchung.MasseKg) = (Materialregel.Gerundet(menge), soll.Einheit, Materialregel.Gerundet(menge * (soll.KgJe ?? 0m)));
            }
            else
            {
                var c = lage.Charge;
                if (a.Fertigungslos is { } los && (c.Nummer == los || lage.Vorfahren.Contains(los)))
                {
                    return Gesperrt($"Charge {c.Nummer} ist aus diesem Auftrag entstanden.");
                }
                await db.ChargeSperrenAsync(c.Nummer, ct);
                var frei = await FreiAsync(lage, ct);
                var menge = new Chargenmenge(c.Menge.Wert, c.Menge.Einheit, c.MasseKg, frei);
                // Auch in einer anderen Position: Ein zweiter Scan desselben Aufklebers bucht nie von selbst.
                var schonDa = a.NettoKg(c.Nummer) > Materialregel.RundungKg ? a.Gebucht.LastOrDefault(x => x.Charge == c.Nummer && x.Art == Materialbuchung.Einsatz) : null;
                var was = e.Menge is { } vonHand ? Materialregel.VonHand(soll, vonHand, menge) : Materialregel.Vorschlag(soll, gebucht.Sum(x => x.Menge), NettoKg(a, m.Id), menge);
                if (was is null)
                {
                    return e.Menge is not null ? Falsch("menge", $"{soll.Einheit} lässt sich hier nicht in kg rechnen. Bitte ohne Menge zuordnen; dann gehört die ganze Charge zum Auftrag.")
                        : schonDa is not null ? new(Meldebefund.Schongebucht, schonDa.Id, null, $"Charge {c.Nummer} ist diesem Auftrag schon zugeordnet.", KeineFehler)
                        : frei <= Materialregel.RundungKg ? Falsch("menge", $"Charge {c.Nummer} ist rechnerisch aufgebraucht. {await AbgebrochenAsync(c.Nummer, ct)}Ist noch etwas da, bitte Menge und Grund angeben.")
                        : soll.SollKg is { } kg && NettoKg(a, m.Id) + Materialregel.RundungKg >= kg ? Falsch("menge", "Der Bedarf ist schon zugeordnet. Wie viel wird aus dieser Charge zusätzlich gebraucht?")
                        : Falsch("menge", $"Rechnerisch sind von Charge {c.Nummer} noch {Zahl(frei)} kg frei; das reicht für keinen Zuschnitt. Ist mehr da, bitte Menge und Grund angeben.");
                }
                if (e.Menge is null && schonDa is not null)
                {
                    var offen = soll.KgJe is { } je && je > 0m ? soll.Soll - (NettoKg(a, m.Id) / je) : soll.Soll - gebucht.Sum(x => x.Menge);
                    var fehlt = Neu(a, e.Schluessel, Materialbuchung.Einsatz, m.Id, m.Bezeichnung);
                    (fehlt.Menge, fehlt.Einheit) = (soll.Zuschnitte ? Math.Ceiling(offen - 0.001m) : Math.Round(offen, 3), soll.Einheit);
                    return Falsch("menge", $"Charge {c.Nummer} ist schon zugeordnet; der Scan hat nichts gebucht. Für {m.Bezeichnung} {(fehlt.Menge == 1m ? "fehlt" : "fehlen")} noch {Menge(fehlt, soll.Zuschnitte)}. Wie viel kommt aus dieser Charge dazu?");
                }
                if (was.MasseKg <= 0m)
                {
                    return Falsch("menge", "Die Menge muss größer als 0 sein.");
                }
                if (was.Ueber && buchung.Grund is null)
                {
                    return Falsch("grund", $"Rechnerisch sind von Charge {c.Nummer} noch {Zahl(Math.Max(0m, frei))} kg frei. Bitte kurz angeben, warum es mehr ist.");
                }
                (buchung.Charge, buchung.Menge, buchung.Einheit, buchung.MasseKg) = (c.Nummer, was.Menge, was.Einheit, was.MasseKg);
            }
            var text = buchung.Charge is { } gewaehlt ? $"Charge {gewaehlt} zugeordnet: {Menge(buchung, soll.Zuschnitte)}." : $"{m.Bezeichnung} zugeordnet: {Menge(buchung, soll.Zuschnitte)}.";
            Buche(a, buchung);
            ergebnis = await SichernAsync(a, buchung, text, transaktion, ct);
        }
        return await NacharbeitAsync(vorher.Id, ergebnis);
    }

    public async Task<Rueckmeldeergebnis> RestAsync(string nummer, Resteingabe e, CancellationToken ct)
    {
        if (Eingaben(e.Schluessel, null, e.Menge) is { } falsch)
        {
            return falsch;
        }
        if (await SchonGebuchtAsync(e.Schluessel, ct) is { } schon)
        {
            return schon;
        }
        if (await db.Voll.AsNoTracking().FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } vorher)
        {
            return NichtGefunden("Diesen Auftrag gibt es nicht.");
        }
        Chargenlage? lage = null;
        Restbefund? befund = null;
        string? restnummer = null;
        if (Fertigungsregeln.Leer(e.Charge) is { } genannt)
        {
            var chargen = dienste.GetRequiredService<IChargen>();
            var charge = Scancode.Lies(genannt) is { Art: Scancode.Charge } code ? code.Schluessel : genannt;
            lage = await chargen.LageAsync(charge, ct);
            if (lage is null || vorher.NettoKg(lage.Charge.Nummer) <= Materialregel.RundungKg)
            {
                return Falsch("charge", $"Charge {charge} ist diesem Auftrag nicht zugeordnet.");
            }
            befund = await chargen.RestPruefenAsync(lage.Charge.Nummer, e.Menge, e.LaengeMm, e.BreiteMm, e.DickeMm, ct);
            if (befund.Fehler.Count > 0)
            {
                return new(Meldebefund.Ungueltig, null, null, null, befund.Fehler.ToDictionary(f => f.Key is "laenge" or "breite" or "dicke" ? f.Key + "Mm" : f.Key, f => f.Value));
            }
            restnummer = await chargen.NummerAsync(ct);
        }
        Rueckmeldeergebnis ergebnis;
        await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
        {
            var a = (await db.SperrenAsync(vorher.Id, ct))!;
            if (await SchonGebuchtAsync(e.Schluessel, ct) is { } inzwischen)
            {
                return inzwischen;
            }
            if (Zu(a) is { } zu)
            {
                return zu;
            }
            MaterialeinsatzEintrag buchung;
            if (lage is null)
            {
                var einsatz = a.Gebucht.Where(x => x.Charge is null && x.MaterialId == e.Material).ToList();
                if (einsatz.Count == 0)
                {
                    return Falsch("charge", "Bitte wählen, wovon der Rest ist.");
                }
                var da = einsatz.Sum(x => x.Art == Materialbuchung.Einsatz ? x.Menge : -x.Menge);
                if (e.Menge is not { } menge || menge <= 0m || menge > da)
                {
                    return Falsch("menge", $"Eine Menge bis {Zahl(da)} {Einheiten.Anzeige(einsatz[0].Einheit)}.");
                }
                buchung = Neu(a, e.Schluessel, Materialbuchung.Rest, e.Material, einsatz[0].Material);
                (buchung.Menge, buchung.Einheit) = (menge, einsatz[0].Einheit);
                buchung.MasseKg = einsatz.Where(x => x.Art == Materialbuchung.Einsatz).Sum(x => x.Menge) is > 0m and var alle ? Materialregel.Gerundet(menge * einsatz.Where(x => x.Art == Materialbuchung.Einsatz).Sum(x => x.MasseKg) / alle) : 0m;
                buchung.AbzugKg = buchung.MasseKg;
            }
            else
            {
                var c = lage.Charge.Nummer;
                await db.ChargeSperrenAsync(c, ct);
                var einsatzKg = a.NettoKg(c);
                var frei = await FreiAsync(lage, ct);
                if (einsatzKg <= Materialregel.RundungKg)
                {
                    return Falsch("charge", $"Charge {c} ist diesem Auftrag nicht mehr zugeordnet.");
                }
                if (Materialregel.Restabzug(befund!.MasseKg, frei, einsatzKg) is not { } abzug)
                {
                    return Falsch(Chargenlage.Restart(lage.Form) == Restmass.Menge ? "menge" : "laengeMm", $"Der Rest wiegt {Zahl(befund.MasseKg)} kg; von Charge {c} können höchstens {Zahl(Math.Max(0m, frei) + einsatzKg)} kg übrig sein.");
                }
                // Steckt die Charge in mehreren Positionen, kommt der Rest von der mit dem größten Einsatz.
                var m = a.Gebucht.Where(x => x.Charge == c && x.Art == Materialbuchung.Einsatz).OrderByDescending(x => a.Gebucht.Where(y => y.Charge == c && y.MaterialId == x.MaterialId).Sum(y => y.Art == Materialbuchung.Einsatz ? y.MasseKg : -y.AbzugKg)).First();
                buchung = Neu(a, e.Schluessel, Materialbuchung.Rest, m.MaterialId, m.Material);
                (buchung.Charge, buchung.Restcharge, buchung.Menge, buchung.Einheit, buchung.MasseKg, buchung.AbzugKg) = (c, restnummer, befund.Menge, befund.Einheit, befund.MasseKg, abzug);
                (buchung.LaengeMm, buchung.BreiteMm, buchung.DickeMm, buchung.Masse) = (e.LaengeMm, e.BreiteMm, e.DickeMm, Fertigungsregeln.Leer(befund.Text));
            }
            Buche(a, buchung);
            ergebnis = await SichernAsync(a, buchung, restnummer is null ? $"Rest zurückgelegt: {Zahl(buchung.Menge)} {Einheiten.Anzeige(buchung.Einheit)}." : $"Reststück {restnummer} angelegt. Bitte den Aufkleber drucken und anbringen.", transaktion, ct);
        }
        return await NacharbeitAsync(vorher.Id, ergebnis);
    }

    /// <summary>
    /// Nimmt eine Zuordnung oder einen Rest zurück. Wer sich verscannt hat, darf das selbst, solange nichts gefertigt gemeldet ist; danach entscheidet, wer Rückmeldungen berichtigen darf.
    /// </summary>
    public async Task<Rueckmeldeergebnis> ZuruecknehmenAsync(Guid id, Ruecknahmeeingabe e, CancellationToken ct)
    {
        if (Eingaben(e.Schluessel, e.Grund, null) is { } falsch)
        {
            return falsch;
        }
        if (await SchonGebuchtAsync(e.Schluessel, ct) is { } schon)
        {
            return schon;
        }
        if (await db.Einsaetze.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) is not { Art: not Materialbuchung.Storno } alt)
        {
            return NichtGefunden("Diese Zuordnung gibt es nicht.");
        }
        var darf = await rechte.HatAsync(FertigungBerechtigungen.Korrigieren, ct);
        var chargen = dienste.GetService<IChargen>();
        var rest = alt.Restcharge is { } r && chargen is not null ? await chargen.LageAsync(r, ct) : null;
        var sperre = alt.Charge is { } eingesetzt && chargen is not null && await chargen.LageAsync(eingesetzt, ct) is { } lage ? Sperrabgleich.Sperrtext(lage) : null;
        Rueckmeldeergebnis ergebnis;
        await using (var transaktion = await db.Database.BeginTransactionAsync(ct))
        {
            var a = (await db.SperrenAsync(alt.FertigungsauftragId, ct))!;
            if (await SchonGebuchtAsync(e.Schluessel, ct) is { } inzwischen)
            {
                return inzwischen;
            }
            if (a.Gebucht.All(x => x.Id != id))
            {
                return new(Meldebefund.Schongebucht, id, null, "Das ist schon zurückgenommen.", KeineFehler);
            }
            if (Zu(a) is { } zu)
            {
                return zu;
            }
            var gemeldet = a.Gemeldet > 0;
            if (gemeldet && !darf)
            {
                return Gesperrt("Es sind schon Teile gemeldet. Das kann nur noch der Meister zurücknehmen.");
            }
            if (gemeldet && Fertigungsregeln.Leer(e.Grund) is null)
            {
                return Falsch("grund", "Bitte kurz angeben, warum die Zuordnung falsch ist.");
            }
            if (e.Gemeldet is { } gesehen && gesehen != a.Gemeldet)
            {
                return Gesperrt($"Inzwischen sind {a.Gemeldet} Stück gemeldet. Bitte noch einmal zurücknehmen und neu angeben, wie viele davon daraus sind.");
            }
            if (alt.Charge is { } quelle)
            {
                await db.ChargeSperrenAsync(quelle, ct);
            }
            if (alt.Art == Materialbuchung.Einsatz && a.Gebucht.FirstOrDefault(x => x.Art == Materialbuchung.Rest && x.Charge == alt.Charge && (alt.Charge is not null || x.MaterialId == alt.MaterialId)) is { } davon)
            {
                return Gesperrt($"Davon ist schon ein Rest zurückgelegt{(davon.Restcharge is { } n ? $" ({n})" : "")}. Bitte zuerst den Rest zurücknehmen.");
            }
            if (alt.Restcharge is { } stueck)
            {
                await db.ChargeSperrenAsync(stueck, ct);
                if (rest?.HatFolgechargen == true || await db.GebuchteEinsaetze.AnyAsync(x => x.Charge == stueck, ct))
                {
                    return Gesperrt($"Reststück {stueck} ist schon weiterverwendet.");
                }
            }
            var (bleibt, einwand) = gemeldet && alt is { Art: Materialbuchung.Einsatz, Charge: not null } ? Verbraucht(a, alt, e.Verbraucht) : (0m, null);
            if (einwand is not null)
            {
                return Falsch("verbraucht", einwand);
            }
            var gegen = Neu(a, e.Schluessel, Materialbuchung.Storno, alt.MaterialId, alt.Material);
            (gegen.Storniert, gegen.Grund, gegen.Charge, gegen.Restcharge) = (alt.Id, Fertigungsregeln.Leer(e.Grund), alt.Charge, alt.Restcharge);
            (gegen.Menge, gegen.Einheit, gegen.MasseKg, gegen.AbzugKg) = (-alt.Menge, alt.Einheit, -alt.MasseKg, -alt.AbzugKg);
            Buche(a, gegen);
            var text = "Zurückgenommen.";
            if (bleibt > 0m)
            {
                // Die gefertigten Teile behalten ihre Herkunft: Zurück geht nur, was noch nicht verarbeitet ist.
                var teil = Neu(a, Guid.CreateVersion7(), Materialbuchung.Einsatz, alt.MaterialId, alt.Material);
                (teil.Charge, teil.Einheit, teil.Karte) = (alt.Charge, alt.Einheit, alt.Karte);
                (teil.Menge, teil.MasseKg) = (Materialregel.Gerundet(alt.Menge * bleibt), Materialregel.Gerundet(alt.MasseKg * bleibt));
                teil.Grund = Fertigungsdienst.Kurz($"{e.Verbraucht} Stück sind daraus gefertigt. {Fertigungsregeln.Leer(e.Grund)}", Fertigungsregeln.GrundMaxLaenge);
                Buche(a, teil);
                text = $"Zurückgenommen bis auf {Zahl(teil.MasseKg)} kg für {e.Verbraucht} Stück. "
                    + (sperre is null ? "Bitte jetzt die andere Charge scannen."
                        : $"{sperre} Weil Teile daraus sind, bleibt der Auftrag angehalten. Die Arbeitsvorbereitung bricht ihn in CO02 ab und legt für den Rest in CO01 einen neuen an.");
            }
            ergebnis = await SichernAsync(a, gegen, text, transaktion, ct);
        }
        return await NacharbeitAsync(alt.FertigungsauftragId, ergebnis);
    }

    /// <summary>Welcher Anteil der Zuordnung in schon gefertigten Stück steckt. Ist die Charge mehrfach zugeordnet, tragen zuerst die anderen Zuordnungen.</summary>
    private static (decimal Bleibt, string? Einwand) Verbraucht(FertigungsauftragEintrag a, MaterialeinsatzEintrag alt, int? stueck)
    {
        var gemeldet = a.Gemeldet;
        if (stueck is not { } n || n < 0 || n > gemeldet)
        {
            return (0m, $"Es sind schon {gemeldet} Stück gemeldet. Wie viele davon sind aus Charge {alt.Charge}? 0, wenn sie nie verwendet wurde.");
        }
        if (n == 0)
        {
            return (0m, null);
        }
        var andere = a.Gebucht.Where(x => x.Id != alt.Id && x.Charge == alt.Charge && x.MaterialId == alt.MaterialId && x.Art == Materialbuchung.Einsatz).ToList();
        var soll = a.Material.Find(m => m.Id == alt.MaterialId) is { } position ? Soll(position, n) : null;
        // Ohne Gewicht je Stück gilt der Anteil an der geplanten Menge.
        var anteil = alt.MasseKg <= 0m ? 1m
            : soll?.KgJe is { } je ? ((soll.Soll * je) - andere.Sum(x => x.MasseKg)) / alt.MasseKg
            : (((alt.MasseKg + andere.Sum(x => x.MasseKg)) * n / Math.Max(a.Fertigungsmenge, gemeldet)) - andere.Sum(x => x.MasseKg)) / alt.MasseKg;
        return anteil * alt.MasseKg >= alt.MasseKg - Materialregel.RundungKg ? (0m, $"Für {n} Stück ist diese Zuordnung ganz verbraucht; es ist nichts übrig, was zurückkönnte.") : (Math.Max(0m, anteil), null);
    }

    /// <summary>Der Aufkleber des Rests ist gedruckt; erst dann lässt sich der Arbeitsgang fertig melden.</summary>
    public async Task<bool> GedrucktAsync(Guid id, CancellationToken ct)
    {
        var jetzt = dienst.Jetzt;
        return await db.Einsaetze.Where(e => e.Id == id && e.Art == Materialbuchung.Rest).ExecuteUpdateAsync(s => s.SetProperty(e => e.GedrucktAm, e => e.GedrucktAm ?? jetzt), ct) == 1;
    }

    // ---- Prüfungen ----

    /// <summary>Warum diese Charge nicht in diesen Auftrag darf; ohne Kundennamen, denn das liest jeder am Terminal.</summary>
    private async Task<string?> EinwandAsync(FertigungsauftragEintrag a, Chargenlage lage, IReadOnlyDictionary<string, ArtikelInfo> artikel, CancellationToken ct)
    {
        var c = lage.Charge;
        if (Sperrabgleich.Sperrtext(lage) is { } gesperrt)
        {
            return gesperrt;
        }
        var forderungen = Fertigungsjson.Lies<List<Kundenforderung>>(a.Forderungen) ?? [];
        if (c.RezyklatAnteilProzent > 0m)
        {
            var neuware = a.NurNeuware(artikel) || (a.Partner is { } kunde && dienste.GetService<IKundenRezyklatpruefung>() is { } pruefung && !(await pruefung.PruefeChargeAsync(new(kunde, Artikel: a.Artikel), c.Nummer, ct)).Zulaessig);
            if (neuware)
            {
                return Sperrabgleich.Regenerattext(c);
            }
        }
        return Materialregel.VerlangtesZeugnis(forderungen, a.Zeugnis) is { } verlangt && !Materialregel.ZeugnisGenuegt(verlangt, lage.Zeugnisse.Select(z => z.Art))
            ? $"Dieser Auftrag verlangt ein Zeugnis {verlangt}; an Charge {c.Nummer} hängt keines. Die Arbeitsvorbereitung kann es in MSC2 eintragen." : null;
    }

    /// <summary>Position, zu der die Charge passt: zuerst eine, die noch etwas braucht.</summary>
    private static (MaterialEintrag? Position, Rueckmeldeergebnis Sonst) Position(FertigungsauftragEintrag a, Guid? gewaehlt, Chargenlage? lage)
    {
        var positionen = a.Material.OrderBy(m => m.Zeile).ToList();
        if (gewaehlt is { } id)
        {
            positionen = positionen.FindAll(m => m.Id == id);
            if (positionen.Count == 0)
            {
                return (null, Falsch("material", "Dieses Material gibt es am Auftrag nicht mehr."));
            }
        }
        if (lage is null)
        {
            return gewaehlt is null ? (null, Falsch("material", "Bitte das Material wählen.")) : (positionen[0], null!);
        }
        var c = lage.Charge;
        var passend = positionen.FindAll(m => m.Artikel is { } artikel ? artikel == c.Artikel && (m.ArtikelIndex is null || m.ArtikelIndex == c.ArtikelIndex) : Materialregel.GleicherWerkstoff(m.Werkstoff, lage.Werkstoff));
        if (passend.Count == 0)
        {
            var index = positionen.Exists(m => m.Artikel == c.Artikel) ? $" mit Index {c.ArtikelIndex ?? "–"}" : "";
            return (null, Gesperrt(positionen.Count == 0 ? "Zu diesem Auftrag ist kein Material genannt. Die Arbeitsvorbereitung kann es in CO02 ergänzen."
                : $"Falsches Material: Charge {c.Nummer} ist {c.Artikel} {lage.Bezeichnung}{index}. Gebraucht {(positionen.Count == 1 ? "wird" : "werden")} {string.Join(" oder ", positionen.Take(3).Select(m => m.Artikel is { } n ? $"{n} {m.Bezeichnung}" : m.Bezeichnung))}."));
        }
        var platte = Chargenlage.Restart(lage.Form) == Restmass.Platte;
        string? Zuklein(MaterialEintrag m) => Materialregel.ZuKlein(m.TeileJeZuschnitt is null ? null : m.Masse, platte, lage.LaengeMm, lage.BreiteMm, lage.DickeMm);
        if (passend.TrueForAll(m => Zuklein(m) is not null))
        {
            return (null, Gesperrt($"Charge {c.Nummer} ist zu klein: {Zuklein(passend[0])}"));
        }
        passend = passend.FindAll(m => Zuklein(m) is null);
        return (passend.Find(m => m.Bedarf(a.Fertigungsmenge) is var b && (b.Kg is { } kg ? NettoKg(a, m.Id) + Materialregel.RundungKg < kg : !a.Gebucht.Any(x => x.MaterialId == m.Id))) ?? passend[0], null!);
    }

    /// <summary>Masse der Charge ohne alles, was Folgechargen von Hand und Aufträge daraus genommen haben. Kann negativ sein, wenn mit Grund überbucht ist.</summary>
    private async Task<decimal> FreiAsync(Chargenlage lage, CancellationToken ct)
    {
        var c = lage.Charge.Nummer;
        var gebucht = await db.GebuchteEinsaetze.AsNoTracking().Where(e => e.Charge == c).GroupBy(e => e.Art).Select(g => new { g.Key, Kg = g.Sum(e => e.MasseKg), Abzug = g.Sum(e => e.AbzugKg) }).ToListAsync(ct);
        return lage.Charge.MasseKg - lage.VonHandVerwendetKg - gebucht.Sum(g => g.Kg - g.Abzug);
    }

    /// <summary>Material eines abgebrochenen Auftrags bleibt ihm zugeordnet, bis es jemand zurücknimmt; das zuerst, statt die Charge zu überbuchen.</summary>
    private async Task<string> AbgebrochenAsync(string charge, CancellationToken ct) =>
        await (from e in db.GebuchteEinsaetze.AsNoTracking() where e.Charge == charge && e.Art == Materialbuchung.Einsatz join a in db.Fertigungsauftraege on e.FertigungsauftragId equals a.Id where a.Status == Fertigungsstatus.Abgebrochen orderby a.Nummer select a.Nummer).FirstOrDefaultAsync(ct) is { } nummer
            ? $"Sie ist noch dem abgebrochenen Auftrag {nummer} zugeordnet: dort zurücknehmen, wenn das Material frei ist. " : "";

    public static Materialsoll Soll(MaterialEintrag m, int fertigungsmenge) => m.Bedarf(fertigungsmenge) is var b ? new(b.Menge, b.Kg, m.TeileJeZuschnitt is null ? m.Einheit : "STK", m.TeileJeZuschnitt is not null) : null!;

    public static decimal NettoKg(FertigungsauftragEintrag a, Guid material) => a.Gebucht.Where(x => x.MaterialId == material).Sum(x => x.Art == Materialbuchung.Einsatz ? x.MasseKg : -x.AbzugKg);

    private static Rueckmeldeergebnis? Eingaben(Guid schluessel, string? grund, decimal? menge) =>
        schluessel == Guid.Empty ? Falsch("schluessel", "Der Schlüssel der Meldung fehlt.")
        : grund?.Length > Fertigungsregeln.GrundMaxLaenge ? Falsch("grund", $"Höchstens {Fertigungsregeln.GrundMaxLaenge} Zeichen.")
        : menge is < 0m or > Fertigungsregeln.MengeMax ? Falsch("menge", $"Eine Menge bis {Fertigungsregeln.MengeMax}.") : null;

    /// <summary>Nach einem Abbruch darf man noch aufräumen: Das Material liegt ja weiter in der Halle.</summary>
    private static Rueckmeldeergebnis? Zu(FertigungsauftragEintrag a) =>
        Fertigungsregeln.Meldbar(a.Status) || a.Status == Fertigungsstatus.Abgebrochen ? null : Gesperrt($"Der Auftrag ist {Fertigungsregeln.Text(a.Status)}. Es lässt sich nichts mehr ändern.");

    // ---- Buchen ----

    private MaterialeinsatzEintrag Neu(FertigungsauftragEintrag a, Guid schluessel, Materialbuchung art, Guid? position, string material) => new()
    {
        Id = Guid.CreateVersion7(),
        Schluessel = schluessel,
        FertigungsauftragId = a.Id,
        MaterialId = position,
        Art = art,
        Material = material,
        Zeit = dienst.Jetzt,
        Melder = benutzer.Name,
    };

    private void Buche(FertigungsauftragEintrag a, MaterialeinsatzEintrag e)
    {
        a.Einsaetze.Add(e);
        db.Einsaetze.Add(e);
        a.Version++;
        a.GeaendertAm = e.Zeit;
        // Los, Reste und Sperren gleicht der Lauf danach ab; stirbt der Server vorher, holt es der Nachholer nach.
        a.AbgleichOffen |= e.Charge is not null;
        // Steht auf der Karte schon eine Charge, muss sie stimmen; eine Karte ohne Charge bleibt gültig.
        var chargen = Fertigungsdienst.Kartenchargen(a);
        if (a.Karten.Exists(k => k is { ErsetztAm: null, Chargen: not null } && k.Chargen != chargen))
        {
            a.KartenUngueltig(e.Zeit);
        }
        db.Veroeffentlichen(new MaterialZugeordnet(e.Id, e.Art, e.Storniert, a.Nummer, e.Material, e.Charge, e.Menge, e.Einheit, e.MasseKg, e.Restcharge));
    }

    private async Task<Rueckmeldeergebnis> SichernAsync(FertigungsauftragEintrag a, MaterialeinsatzEintrag e, string text, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaktion, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            await transaktion.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            // Derselbe Schlüssel zugleich an zwei Aufträgen: Die Sperre greift je Auftrag, der eindeutige Index über alle.
            await transaktion.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return await SchonGebuchtAsync(e.Schluessel, ct) ?? throw new InvalidOperationException("Die Zuordnung ließ sich nicht buchen.", ex);
        }
        return new(Meldebefund.Gebucht, e.Id, a.Version, text, KeineFehler);
    }

    /// <summary>Ab hier ist gebucht: Bricht die Verbindung ab, läuft der Rest trotzdem zu Ende.</summary>
    private async Task<Rueckmeldeergebnis> NacharbeitAsync(Guid auftrag, Rueckmeldeergebnis ergebnis)
    {
        // Hat jemand die Charge zwischen Prüfung und Buchung gesperrt, hält der Auftrag dabei an.
        await abgleich.VersuchenAsync(auftrag);
        return ergebnis;
    }

    private async Task<Rueckmeldeergebnis?> SchonGebuchtAsync(Guid schluessel, CancellationToken ct) =>
        await db.Einsaetze.AsNoTracking().Where(e => e.Schluessel == schluessel).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct) is { } id ? new(Meldebefund.Schongebucht, id, null, "Schon gebucht.", KeineFehler) : null;

    private static Rueckmeldeergebnis NichtGefunden(string text) => new(Meldebefund.NichtGefunden, null, null, text, KeineFehler);

    private static Rueckmeldeergebnis Falsch(string feld, string text) => new(Meldebefund.Ungueltig, null, null, null, new Dictionary<string, string> { [feld] = text });

    private static Rueckmeldeergebnis Gesperrt(string text) => new(Meldebefund.Gesperrt, null, null, text, KeineFehler);

    private static string Menge(MaterialeinsatzEintrag e, bool zuschnitte) =>
        $"{Zahl(e.Menge)} {(zuschnitte && e.Einheit == "STK" ? e.Menge == 1m ? "Zuschnitt" : "Zuschnitte" : Einheiten.Anzeige(e.Einheit))}{(e.MasseKg > 0m && !string.Equals(e.Einheit, "KG", StringComparison.OrdinalIgnoreCase) ? $", {Zahl(e.MasseKg)} kg" : "")}";

    private static string Zahl(decimal wert) => wert.ToString("#,0.###", De);
}
