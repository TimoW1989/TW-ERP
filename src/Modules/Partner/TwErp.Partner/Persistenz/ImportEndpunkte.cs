using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;
using TwErp.Partner.Domain.Import;

namespace TwErp.Partner.Persistenz;

/// <summary>Datei mit den Entscheidungen dazu; Vorschau und Ausführung bekommen dasselbe, der Server hält dazwischen nichts fest.</summary>
/// <param name="Inhalt">Die Datei (Base64).</param>
/// <param name="Zeichensatz">null = erkennen.</param>
/// <param name="MitKopf">Trägt die erste Zeile Überschriften? null = erkennen.</param>
/// <param name="Spalten">Bedeutung je Spalte; null = gemerkt bzw. erkannt.</param>
/// <param name="Rolle">Rolle der Zeilen ohne eigene Angabe.</param>
/// <param name="AktivWennVollstaendig">Rollen, denen nichts fehlt, gleich aktiv anlegen (Bestandskunden).</param>
/// <param name="Anlegen">Zeilennummern der Prüffälle, die trotzdem angelegt werden.</param>
/// <param name="AlleAnlegen">Alle Prüffälle anlegen.</param>
/// <param name="FehlerAuslassen">Fehlerhafte Zeilen auslassen; sonst verhindert eine den ganzen Lauf.</param>
/// <param name="Erwartet">Zahl der neuen Partner aus der Vorschau; weicht sie ab, geschieht nichts.</param>
internal sealed record Importauftrag(string? Dateiname, byte[]? Inhalt, Zeichensatz? Zeichensatz = null, bool? MitKopf = null, IReadOnlyList<Importfeld>? Spalten = null, Partnerrolle Rolle = Partnerrolle.Kunde,
    bool AktivWennVollstaendig = false, IReadOnlyList<int>? Anlegen = null, bool AlleAnlegen = false, bool FehlerAuslassen = false, int? Erwartet = null);

/// <param name="Person">Die Überschrift deutet auf eine Person: bleibt ungelesen, bis jemand sie ausdrücklich zuordnet.</param>
internal sealed record Importspalte(string Kopf, Importfeld Feld, bool Person, IReadOnlyList<string> Beispiele);

/// <param name="Partner">Nummer des vorhandenen Partners bei „vorhanden“ und „prüfen“.</param>
/// <param name="Meldungen">Fehler, die das Anlegen verhindern.</param>
internal sealed record Importvorschauzeile(int Zeile, Importbefund Befund, string? Name, string? Ort, IReadOnlyList<Partnerrolle> Rollen, bool Aktiv, string? Grund, string? Partner, IReadOnlyList<string> Meldungen, IReadOnlyList<string> Hinweise);

/// <param name="Problem">Die Datei oder die Spaltenzuordnung passt noch nicht; dann gibt es keine Zeilen.</param>
/// <param name="Gemerkt">Die Zuordnung stammt aus einem früheren Import mit denselben Überschriften.</param>
/// <param name="Zeilen">Alle Fehler, Prüffälle und vorhandenen Partner, je Art höchstens so viele wie <c>ZeilenJeArt</c>, und die ersten neuen.</param>
internal sealed record Importvorschau(string? Problem, Zeichensatz Zeichensatz, string Trennzeichen, bool MitKopf, bool Gemerkt, IReadOnlyList<Importspalte> Spalten, IReadOnlyList<string> Hinweise,
    int Gesamt, int Neu, int Vorhanden, int Pruefen, int Fehler, IReadOnlyList<Importvorschauzeile> Zeilen);

internal sealed record Importergebnis(Guid Id, int Angelegt, int Vorhanden, int Ausgelassen, string? ErsteNummer, string? LetzteNummer);

internal sealed record Importlaufausgabe(Guid Id, string Dateiname, int Zeilen, int Angelegt, int Vorhanden, int Ausgelassen, string? ErsteNummer, string? LetzteNummer, string AusgefuehrtVon, DateTimeOffset AusgefuehrtAm);

/// <summary>
/// Partner aus einer CSV-Datei (BP08) unter <c>/api/partner/import</c>: Vorschau und Ausführung rechnen dieselbe Auswertung. Ein Lauf legt alles
/// Angekündigte an oder nichts; vorhandene Partner ändert er nie.
/// </summary>
internal static partial class ImportEndpunkte
{
    private const string Was = "Import";
    private const int ZeilenJeArt = 500;
    private const int NeueInVorschau = 50;
    private const int Portion = 200;

    public static void MapImport(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/import").Berechtigung(PartnerBerechtigungen.ImportAusfuehren);
        g.MapPost("/vorschau", async (Importauftrag a, PartnerDbContext db, CancellationToken ct) => Results.Ok(Ausgabe(await AuswertenAsync(a, db, ct))));
        // Die Nummern zieht der Kern über eine eigene Verbindung, während die Sperre des Laufs gilt.
        g.MapPost("", Ausfuehren).ZweiVerbindungen();
        g.MapGet("/laeufe", async (PartnerDbContext db, CancellationToken ct) => Results.Ok(await db.Importlaeufe.AsNoTracking().OrderByDescending(l => l.ErstelltAm).Take(20)
            .Select(l => new Importlaufausgabe(l.Id, l.Dateiname, l.Zeilen, l.Angelegt, l.Vorhanden, l.Ausgelassen, l.ErsteNummer, l.LetzteNummer, l.AusgefuehrtVon, l.ErstelltAm)).ToListAsync(ct)));
    }

    /// <summary>Felder und Zeichensätze zur Auswahl (ohne Datenbank).</summary>
    public static object Stamm() => new
    {
        Felder = Importspalten.Felder.Select(f => new { Wert = f.Feld, f.Text, f.Hilfe, f.Person, Pflicht = f.Feld == Importfeld.Name }),
        Zeichensaetze = new[] { new Auswahl(nameof(Zeichensatz.Utf8), "UTF-8"), new Auswahl(nameof(Zeichensatz.Windows), "Windows (1252)"), new Auswahl(nameof(Zeichensatz.Dos), "DOS (850)"), new Auswahl(nameof(Zeichensatz.Utf16), "UTF-16") },
        Dateileser.MaxZeilen,
        ZeilenJeArt,
    };

    /// <summary>Leere Datei mit den üblichen Überschriften, wie sie deutsche Tabellenprogramme öffnen (UTF-8 mit Kennung, Semikolon).</summary>
    public static IResult Vorlage() => Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(string.Join(';', Importspalten.Vorlage.Select(v => Importspalten.Felder.First(f => f.Feld == v).Text)) + "\r\n")],
        "text/csv; charset=utf-8", "Partner-Vorlage.csv");

    private sealed record Zeile(Importsatz Satz, Dublettenurteil Urteil, IReadOnlyList<string> Meldungen, IReadOnlyList<string> Hinweise, bool Aktiv);

    private sealed record Auswertung(string? Problem, Dateiinhalt Datei, bool MitKopf, bool Gemerkt, IReadOnlyList<Importspalte> Spalten, IReadOnlyList<Zeile> Zeilen);

    private static async Task<Auswertung> AuswertenAsync(Importauftrag a, PartnerDbContext db, CancellationToken ct)
    {
        var datei = Dateileser.Lesen(a.Inhalt ?? [], a.Zeichensatz);
        if (datei.Fehler is not null)
        {
            return new(datei.Fehler, datei, true, false, [], []);
        }
        var mitKopf = a.MitKopf ?? Importspalten.IstKopf(datei.Zeilen[0].Zellen);
        var breite = datei.Zeilen.Max(z => z.Zellen.Count);
        var erste = datei.Zeilen[0].Zellen;
        List<string> kopf = [.. Enumerable.Range(0, breite).Select(i => mitKopf && i < erste.Count && erste[i].Length > 0 ? erste[i] : $"Spalte {i + 1}")];
        List<Dateizeile> daten = [.. mitKopf ? datei.Zeilen.Skip(1) : datei.Zeilen];
        var erkannt = Importspalten.Erkennen(mitKopf ? kopf : [.. kopf.Select(_ => "")]);
        List<Importfeld> felder;
        var gemerkt = false;
        if (a.Spalten is { } gewaehlt)
        {
            felder = [.. Enumerable.Range(0, breite).Select(i => i < gewaehlt.Count ? gewaehlt[i] : Importfeld.Ignorieren)];
        }
        else if (mitKopf && await GemerktAsync(db, kopf, ct) is { } frueher)
        {
            (felder, gemerkt) = (frueher, true);
        }
        else
        {
            felder = [.. erkannt.Select(e => e.Feld)];
        }
        List<Importspalte> spalten = [.. kopf.Select((k, i) => new Importspalte(Gekuerzt(k), felder[i], erkannt[i].Person,
            [.. daten.Where(z => i < z.Zellen.Count && z.Zellen[i].Length > 0).Take(3).Select(z => Gekuerzt(z.Zellen[i]))]))];
        var doppelt = felder.Where(f => f != Importfeld.Ignorieren).GroupBy(f => f).FirstOrDefault(g => g.Count() > 1);
        var problem = daten.Count == 0 ? "Die Datei enthält nur Überschriften."
            : !felder.Contains(Importfeld.Name) ? "Der Name fehlt: Ordnen Sie der Spalte mit dem Firmennamen das Feld „Name“ zu."
            : doppelt is not null ? $"„{Importspalten.Felder.First(f => f.Feld == doppelt.Key).Text}“ ist zwei Spalten zugeordnet."
            : null;
        return problem is not null ? new(problem, datei, mitKopf, gemerkt, spalten, []) : new(null, datei, mitKopf, gemerkt, spalten, await PruefenAsync(daten, felder, a, db, ct));
    }

    private static async Task<List<Zeile>> PruefenAsync(List<Dateizeile> daten, List<Importfeld> felder, Importauftrag a, PartnerDbContext db, CancellationToken ct)
    {
        var bestand = await db.Partner.AsNoTracking().OrderBy(p => p.Nummer)
            .Select(p => new Vergleichssatz(p.Nummer + " " + p.Kurzname, p.Nummer, p.Namensschluessel, p.Plz, p.Ortschluessel, p.UstIdNr, p.Debitorennummer, p.Kreditorennummer, p.Telefonschluessel)).ToListAsync(ct);
        var rollen = (await db.Rollen.AsNoTracking().Join(db.Partner, r => r.PartnerId, p => p.Id, (r, p) => new { p.Nummer, r.Rolle }).ToListAsync(ct)).ToLookup(r => r.Nummer, r => r.Rolle, StringComparer.Ordinal);
        var bedingungen = await db.Bedingungen.AsNoTracking().Where(b => !b.Gesperrt).ToListAsync(ct);
        var vorgaben = bedingungen.Where(b => b.Vorgabe).ToList();
        var vergleich = new Importdubletten(bestand);
        var zeilen = new List<Zeile>(daten.Count);
        foreach (var z in daten)
        {
            var (s, fehler, hinweise) = Importleser.Lesen(z, felder, a.Rolle);
            Pruefe(s, fehler, bedingungen);
            if (fehler.Count > 0)
            {
                zeilen.Add(new(s, new(Importbefund.Fehler, null, null), [.. fehler.Select(f => Meldung(f.Key, f.Value)).Distinct()], hinweise, false));
                continue;
            }
            if (s.EMail is not null && Persoenlich().IsMatch(s.EMail))
            {
                hinweise.Add("Die E-Mail-Adresse der Firma sieht nach einer Person aus");
            }
            var urteil = vergleich.Vergleiche(s);
            if (urteil is { Befund: Importbefund.Vorhanden, Partner: { } nummer } && s.Rollen.Where(r => !rollen[nummer].Contains(r.ToString())).Select(Partnerregeln.Text).ToList() is { Count: > 0 } neu)
            {
                hinweise.Add($"Dem vorhandenen Partner fehlt die Rolle {string.Join(", ", neu)}; am Partner ergänzen");
            }
            if (urteil.Befund == Importbefund.Fehler)
            {
                zeilen.Add(new(s, urteil, [urteil.Grund! + "."], hinweise, false));
                continue;
            }
            // Auch Prüffälle zählen für die folgenden Zeilen: Sonst entstünden aus zwei gleichen Zeilen zwei Partner.
            vergleich.Aufnehmen(new($"Zeile {s.Zeile}", null, s.Namensschluessel, s.Plz, s.Ortschluessel, s.UstIdNr, s.Debitorennummer, s.Kreditorennummer, Kontaktform.Telefonschluessel(s.Telefon, s.Land)));
            var aktiv = a.AktivWennVollstaendig && s.Rollen.All(r => Partnerregeln.Fehlt(r, s is { Strasse: not null, Plz: not null, Ort: not null },
                (s.Zahlungsbedingung ?? Vorgabe(r, BedingungEintrag.Zahlung)) is not null, (s.Lieferbedingung ?? Vorgabe(r, BedingungEintrag.Lieferung)) is not null, UstIdNr.Steuerfallvorschlag(s.Land, s.UstIdNr) is not null).Count == 0);
            zeilen.Add(new(s, urteil, [], hinweise, aktiv));
        }
        return zeilen;

        string? Vorgabe(Partnerrolle rolle, string art) => rolle == Partnerrolle.Kunde ? vorgaben.Find(b => b.Art == art)?.Schluessel : null;
    }

    /// <summary>Dieselben Regeln wie bei der Erfassung von Hand.</summary>
    private static void Pruefe(Importsatz s, Dictionary<string, string> fehler, List<BedingungEintrag> bedingungen)
    {
        void Dazu(Dictionary<string, string> weitere, string vor = "")
        {
            foreach (var (feld, meldung) in weitere)
            {
                fehler.TryAdd(vor + feld, meldung);
            }
        }
        Dazu(PartnerEndpunkte.Pruefe(Kopf(s)));
        if (Adresse(s) is { } adresse)
        {
            Dazu(TeilEndpunkte.Pruefe(adresse));
        }
        if (Person(s) is { } person)
        {
            Dazu(TeilEndpunkte.Pruefe(person, []), "person.");
        }
        if (s.Bemerkung?.Length > Partnerregeln.BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Die Bemerkung hat höchstens {Partnerregeln.BemerkungMaxLaenge} Zeichen.";
        }
        foreach (var (feld, art, wert) in new[] { ("zahlungsbedingung", BedingungEintrag.Zahlung, s.Zahlungsbedingung), ("lieferbedingung", BedingungEintrag.Lieferung, s.Lieferbedingung) })
        {
            if (wert is not null && !bedingungen.Exists(b => b.Art == art && string.Equals(b.Schluessel, wert, StringComparison.OrdinalIgnoreCase)))
            {
                fehler[feld] = $"Die {(art == BedingungEintrag.Zahlung ? "Zahlungs" : "Liefer")}bedingung „{Gekuerzt(wert)}“ gibt es nicht (OBB8).";
            }
        }
    }

    /// <summary>In der Liste steht kein Feld daneben: Allgemeine Meldungen nennen es selbst.</summary>
    private static string Meldung(string feld, string meldung) =>
        !meldung.StartsWith("Höchstens", StringComparison.Ordinal) ? (feld.StartsWith("person.", StringComparison.Ordinal) ? $"Ansprechpartner: {meldung}" : meldung)
        : $"{(feld.StartsWith("person.", StringComparison.Ordinal) ? "Ansprechpartner" : Importspalten.Felder.FirstOrDefault(f => string.Equals(f.Feld.ToString(), feld, StringComparison.OrdinalIgnoreCase))?.Text ?? feld)}: {meldung}";

    private static PartnerEndpunkte.Kopfwerte Kopf(Importsatz s) =>
        new(s.Name, s.Name2, s.Kurzname, s.Land, null, "EUR", s.Telefon, s.EMail, s.UstIdNr, s.Steuernummer, null, s.Debitorennummer, s.Kreditorennummer);

    private static AdresseEingabe? Adresse(Importsatz s) => (s.Strasse ?? s.Plz ?? s.Ort) is null ? null : new(Adressart.Haupt, null, null, s.Strasse, null, s.Plz, s.Ort, s.Land);

    private static AnsprechpartnerEingabe? Person(Importsatz s) => s.Ansprechpartner is null ? null : new(s.Ansprechpartner, null, s.PersonTelefon, null, s.PersonEMail);

    private static string Gekuerzt(string t) => t.Length <= 60 ? t : t[..60] + "…";

    private static Importvorschau Ausgabe(Auswertung w)
    {
        int Zahl(Importbefund b) => w.Zeilen.Count(z => z.Urteil.Befund == b);
        var zeilen = w.Zeilen.GroupBy(z => z.Urteil.Befund).SelectMany(g => g.Take(g.Key == Importbefund.Neu ? NeueInVorschau : ZeilenJeArt)).OrderBy(z => z.Satz.Zeile)
            .Select(z => new Importvorschauzeile(z.Satz.Zeile, z.Urteil.Befund, z.Satz.Name is { } n ? Gekuerzt(n) : null, string.Join(' ', new[] { z.Satz.Plz, z.Satz.Ort }.OfType<string>()) is { Length: > 0 } ort ? Gekuerzt(ort) : null, z.Satz.Rollen, z.Aktiv,
                z.Urteil.Befund == Importbefund.Fehler ? null : z.Urteil.Grund, z.Urteil.Partner, z.Meldungen, z.Hinweise));
        return new(w.Problem, w.Datei.Zeichensatz, w.Datei.Trennzeichen, w.MitKopf, w.Gemerkt, w.Spalten, w.Datei.Hinweise, w.Zeilen.Count, Zahl(Importbefund.Neu), Zahl(Importbefund.Vorhanden), Zahl(Importbefund.Pruefen),
            Zahl(Importbefund.Fehler), [.. zeilen]);
    }

    private static async Task<IResult> Ausfuehren(Importauftrag a, PartnerDbContext db, INummernkreise nummern, IAutomatiken automatiken, IAktuellerBenutzer benutzer, CancellationToken ct)
    {
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        // Ein Import je Mandant: Ein Doppelklick oder zwei Personen mit derselben Datei legten sonst jeden Partner zweimal an.
        var schluessel = string.Join('|', db.Schema, "import", db.MandantFuerFilter);
        if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({schluessel}, 0)) AS \"Value\"").SingleAsync(ct))
        {
            return Antworten.InVerwendung(Was, "Gerade läuft ein anderer Import. Kurz warten und die Vorschau neu laden.", "läuft schon");
        }
        var w = await AuswertenAsync(a, db, ct);
        if (w.Problem is not null)
        {
            return Antworten.Ungueltig(Was, "inhalt", w.Problem);
        }
        var fehlerhaft = w.Zeilen.Count(z => z.Urteil.Befund == Importbefund.Fehler);
        if (fehlerhaft > 0 && !a.FehlerAuslassen)
        {
            return Antworten.Ungueltig(Was, "inhalt", $"{(fehlerhaft == 1 ? "Eine Zeile ist" : $"{fehlerhaft} Zeilen sind")} fehlerhaft. Die Datei berichtigen oder fehlerhafte Zeilen auslassen. Es ist nichts angelegt.");
        }
        var gewaehlt = (a.Anlegen ?? []).ToHashSet();
        var neue = w.Zeilen.Where(z => z.Urteil.Befund == Importbefund.Neu || (z.Urteil.Befund == Importbefund.Pruefen && (a.AlleAnlegen || gewaehlt.Contains(z.Satz.Zeile)))).ToList();
        if (a.Erwartet is { } erwartet && erwartet != neue.Count)
        {
            return Antworten.InVerwendung(Was, $"Der Bestand hat sich seit der Vorschau geändert: Jetzt wären es {neue.Count} neue Partner statt {erwartet}. Die Vorschau neu laden; es ist nichts angelegt.", "nicht ausgeführt");
        }
        if (neue.Count == 0)
        {
            return Antworten.InVerwendung(Was, "Alle Zeilen gibt es schon oder sind ausgelassen; es gibt nichts anzulegen.", "nicht ausgeführt");
        }
        var jetzt = DateTimeOffset.UtcNow;
        var vergeben = await NummernAsync(db, nummern, neue.Count, ct);
        var bedingungen = await db.Bedingungen.AsNoTracking().Where(b => !b.Gesperrt).ToListAsync(ct);
        var vorbelegen = await automatiken.IstAktivAsync(Partnerautomatiken.Vorbelegen.Kennung, ct);
        var dateiname = Path.GetFileName((a.Dateiname ?? "").Replace('\\', '/')).Trim() is { Length: > 0 } d ? d : "Datei";
        dateiname = string.Concat(dateiname.Where(z => !char.IsControl(z) && !char.IsSurrogate(z)));
        dateiname = dateiname.Length <= ImportlaufEintrag.DateinameMaxLaenge ? dateiname : dateiname[..ImportlaufEintrag.DateinameMaxLaenge];
        var lauf = new ImportlaufEintrag
        {
            Id = Guid.CreateVersion7(),
            Dateiname = dateiname,
            Zeilen = w.Zeilen.Count,
            Angelegt = neue.Count,
            Vorhanden = w.Zeilen.Count(z => z.Urteil.Befund == Importbefund.Vorhanden),
            Ausgelassen = w.Zeilen.Count - neue.Count - w.Zeilen.Count(z => z.Urteil.Befund == Importbefund.Vorhanden),
            ErsteNummer = vergeben[0],
            LetzteNummer = vergeben[^1],
            AusgefuehrtVon = benutzer.Name,
            ErstelltAm = jetzt,
            Version = 1,
        };
        db.Importlaeufe.Add(lauf);
        if (w.MitKopf && a.Spalten is not null)
        {
            await MerkenAsync(db, w.Spalten, a.Spalten, w.Datei, jetzt, ct);
        }
        try
        {
            await db.SaveChangesAsync(ct);
            // In Portionen, aber in einer Transaktion: Protokoll und Änderungsverfolgung vergleichen je Sichern alle Sätze miteinander.
            foreach (var portion in neue.Zip(vergeben).Chunk(Portion))
            {
                db.ChangeTracker.Clear();
                foreach (var (z, nummer) in portion)
                {
                    Anlegen(db, z, nummer, bedingungen, vorbelegen, dateiname, jetzt);
                }
                await db.SaveChangesAsync(ct);
            }
        }
        catch (DbUpdateException ex) when (Antworten.DoppelterSchluessel(ex) is not null)
        {
            return Antworten.InVerwendung(Was, "Gerade ist ein Partner mit einer dieser Nummern dazugekommen. Die Vorschau neu laden; es ist nichts angelegt.", "nicht ausgeführt");
        }
        await transaktion.CommitAsync(ct);
        return Results.Ok(new Importergebnis(lauf.Id, lauf.Angelegt, lauf.Vorhanden, lauf.Ausgelassen, lauf.ErsteNummer, lauf.LetzteNummer));
    }

    /// <summary>
    /// Zusammenhängende Nummern auf einmal statt eines Zuges je Zeile. Zieht jemand gleichzeitig eine davon, meldet es der eindeutige Index und der
    /// Lauf legt nichts an.
    /// </summary>
    private static async Task<List<string>> NummernAsync(PartnerDbContext db, INummernkreise nummern, int anzahl, CancellationToken ct)
    {
        var stand = await nummern.StandAsync(Partnerregeln.Nummernkreis, ct);
        var erste = long.Parse(await nummern.VorschauAsync(Partnerregeln.Nummernkreis, ct), NumberStyles.None, CultureInfo.InvariantCulture);
        var belegt = (await db.Partner.AsNoTracking().Select(p => p.Nummer).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var neue = new List<string>(anzahl);
        var n = erste;
        for (; neue.Count < anzahl; n++)
        {
            if (stand.Bis is { } bis && n > bis)
            {
                throw new NummernkreisErschoepftException(stand.Kreis, stand.Bezeichnung, Nummernformat.Formatieren(stand.Format, 0, bis));
            }
            var nummer = Nummernformat.Formatieren(stand.Format, 0, n);
            if (!belegt.Contains(nummer))
            {
                neue.Add(nummer);
            }
        }
        await nummern.NachziehenAsync(Partnerregeln.Nummernkreis, neue[^1], ct);
        return neue;
    }

    private static void Anlegen(PartnerDbContext db, Zeile z, string nummer, List<BedingungEintrag> bedingungen, bool vorbelegen, string dateiname, DateTimeOffset jetzt)
    {
        var s = z.Satz;
        var grund = z.Urteil.Befund == Importbefund.Pruefen ? $"{z.Urteil.Grund}; beim Einlesen von {dateiname} bestätigt" : null;
        var p = new PartnerEintrag { Id = Guid.CreateVersion7(), Nummer = nummer, ErstelltAm = jetzt, Version = 1, Bemerkung = s.Bemerkung, Dublettengrund = grund?.Length > Partnerregeln.GrundMaxLaenge ? grund[..Partnerregeln.GrundMaxLaenge] : grund };
        PartnerEndpunkte.Uebernehmen(p, Kopf(s), jetzt);
        var adressen = new List<AdresseEintrag>();
        if (Adresse(s) is { } adresse)
        {
            var a = new AdresseEintrag { Id = Guid.CreateVersion7(), PartnerId = p.Id, PartnerNummer = nummer, Nummer = 1, Vorgabe = true, ErstelltAm = jetzt, Version = 1 };
            TeilEndpunkte.Uebernehmen(a, adresse, jetzt);
            TeilEndpunkte.OrtMerken(p, a);
            p.Adresszaehler = 1;
            adressen.Add(a);
        }
        string? Schluessel(string art, string? wert, bool vorgabe) => wert is not null
            ? bedingungen.Find(b => b.Art == art && string.Equals(b.Schluessel, wert, StringComparison.OrdinalIgnoreCase))?.Schluessel
            : vorgabe ? bedingungen.Find(b => b.Art == art && b.Vorgabe)?.Schluessel : null;
        foreach (var rolle in s.Rollen)
        {
            var r = new RolleEintrag
            {
                PartnerId = p.Id,
                Rolle = rolle.ToString(),
                Status = Partnerregeln.Anfangsstatus(rolle).ToString(),
                Zahlungsbedingung = Schluessel(BedingungEintrag.Zahlung, s.Zahlungsbedingung, vorbelegen && rolle == Partnerrolle.Kunde),
                Lieferbedingung = Schluessel(BedingungEintrag.Lieferung, s.Lieferbedingung, vorbelegen && rolle == Partnerrolle.Kunde),
                MindestauftragswertEuro = rolle == Partnerrolle.Kunde ? s.MindestauftragswertEuro : null,
            };
            if (z.Aktiv && PartnerEndpunkte.Fehlt(p, r, adressen).Count == 0)
            {
                r.Status = nameof(Rollenstatus.Aktiv);
            }
            p.Rollen.Add(r);
        }
        db.Partner.Add(p);
        db.Adressen.AddRange(adressen);
        if (Person(s) is { } person)
        {
            var k = new AnsprechpartnerEintrag { Id = Guid.CreateVersion7(), PartnerId = p.Id, PartnerNummer = nummer, Nummer = 1, ErstelltAm = jetzt, Version = 1 };
            TeilEndpunkte.Uebernehmen(k, person, s.Land, jetzt);
            p.Personenzaehler = 1;
            db.Ansprechpartner.Add(k);
        }
    }

    // ---------- Gemerkte Spaltenzuordnung ----------

    private static string Kopfschluessel(IEnumerable<string> kopf) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', kopf.Select(Importspalten.Schluessel)))));

    private static async Task<List<Importfeld>?> GemerktAsync(PartnerDbContext db, List<string> kopf, CancellationToken ct)
    {
        var schluessel = Kopfschluessel(kopf);
        if (await db.Importzuordnungen.AsNoTracking().Where(i => i.Kopfschluessel == schluessel).Select(i => i.Spalten).FirstOrDefaultAsync(ct) is not { } text)
        {
            return null;
        }
        var felder = text.Split(',').Select(t => Enum.TryParse<Importfeld>(t, out var f) ? f : Importfeld.Ignorieren).ToList();
        return felder.Count == kopf.Count ? felder : null;
    }

    private static async Task MerkenAsync(PartnerDbContext db, IReadOnlyList<Importspalte> spalten, IReadOnlyList<Importfeld> gewaehlt, Dateiinhalt datei, DateTimeOffset jetzt, CancellationToken ct)
    {
        var erste = datei.Zeilen[0].Zellen;
        var schluessel = Kopfschluessel(spalten.Select((_, i) => i < erste.Count && erste[i].Length > 0 ? erste[i] : $"Spalte {i + 1}"));
        var eintrag = await db.Importzuordnungen.FirstOrDefaultAsync(i => i.Kopfschluessel == schluessel, ct);
        if (eintrag is null)
        {
            eintrag = new ImportzuordnungEintrag { MandantNummer = db.MandantFuerFilter, Kopfschluessel = schluessel };
            db.Importzuordnungen.Add(eintrag);
        }
        eintrag.Spalten = string.Join(',', Enumerable.Range(0, spalten.Count).Select(i => Importspalten.ZumMerken(i < gewaehlt.Count ? gewaehlt[i] : Importfeld.Ignorieren)));
        eintrag.GeaendertAm = jetzt;
    }

    [GeneratedRegex(@"^\p{L}{2,}[._-]\p{L}{2,}@", RegexOptions.CultureInvariant)]
    private static partial Regex Persoenlich();
}
