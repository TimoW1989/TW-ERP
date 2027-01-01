using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;

namespace TwErp.Qualitaet.Persistenz;

/// <summary>
/// 8D-Bericht über den Belegdienst. Er stellt nur zusammen, was an Reklamation, Befund und Maßnahmen schon steht, und nennt nie Kosten. Die Vorschau trägt den Aufdruck „Entwurf“; ausgegeben liegt jede Fassung unveränderlich im <c>dms</c>.
/// </summary>
internal static class Reklamationsbericht
{
    private const string Was = Reklamationsdienst.Was;
    private const string Offen = "noch offen";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static async Task<IResult> Vorschau(string nummer, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, IServiceProvider dienste, CancellationToken ct)
    {
        if (await ReklamationEndpunkte.LadenAsync(db, nummer, ct) is not { } r)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck)
        {
            return OhneDruck();
        }
        var ergebnis = await druck.ErzeugenAsync(await ZusammenstellenAsync(r, Belegzustand.Entwurf, r.Berichtversion + 1, dienst, katalog, dienste, ct), ct);
        return ergebnis.Pdf is { } pdf ? new Pdfantwort(pdf, ergebnis.Dateiname ?? $"{r.Nummer}.pdf") : Unmoeglich(ergebnis);
    }

    /// <summary>Gibt den Bericht aus und legt ihn ab. Hat sich seit dem letzten nichts geändert, bleibt es bei dem.</summary>
    public static async Task<IResult> Ausgeben(string nummer, Versionseingabe e, QualitaetDbContext db, Befunddienst dienst, Katalogdienst katalog, IServiceProvider dienste, CancellationToken ct)
    {
        if (await ReklamationEndpunkte.LadenAsync(db, nummer, ct) is not { } gesehen)
        {
            return Antworten.NichtGefunden(Was, nummer);
        }
        if (gesehen.Version != e.Version)
        {
            return Antworten.Konflikt(Was, gesehen.Version);
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck || dienste.GetService<IDokumentablage>() is not { } ablage)
        {
            return OhneDruck();
        }
        var bezug = new Objektbezug(QualitaetModule.Kennung, ReklamationEintrag.Objektart, nummer);
        if (gesehen.Berichtversion > 0 && dienste.GetService<IDokumente>() is { } dokumente)
        {
            var gleich = await druck.ErzeugenAsync(await ZusammenstellenAsync(gesehen, Belegzustand.Endgueltig, gesehen.Berichtversion, dienst, katalog, dienste, ct), ct);
            if ((await dokumente.ZuAsync(bezug, ct)).Any(d => d.Id == gesehen.Dokument && d.Versionen.Any(v => v.Sha256 == gleich.Pruefsumme)))
            {
                return await ReklamationEndpunkte.Lesen(nummer, db, dienst, katalog, ct);
            }
        }
        var version = gesehen.Berichtversion + 1;
        var ergebnis = await druck.ErzeugenAsync(await ZusammenstellenAsync(gesehen, Belegzustand.Endgueltig, version, dienst, katalog, dienste, ct), ct);
        if (ergebnis.Pdf is not { } pdf)
        {
            return Unmoeglich(ergebnis);
        }
        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        var r = (await db.ReklamationSperrenAsync(nummer, ct))!;
        if (r.Version != e.Version)
        {
            return Antworten.Konflikt(Was, r.Version);
        }
        await using var inhalt = new MemoryStream(pdf, writable: false);
        var abgelegt = await ablage.AblegenAsync(new(bezug, ergebnis.Dateiname ?? $"{nummer}_V{version}.pdf", Dokumentart.Reklamationsbericht), inhalt, ct);
        if (abgelegt.Dokument is not { } dokument || dokument.Versionen.FirstOrDefault(v => v.Sha256 == ergebnis.Pruefsumme) is not { } datei)
        {
            return Results.Problem(title: "Bericht nicht ausgegeben", detail: $"Das PDF ließ sich nicht ablegen. {abgelegt.Meldung}".TrimEnd(), statusCode: abgelegt.Befund == Ablagebefund.KeinRecht ? StatusCodes.Status403Forbidden : StatusCodes.Status409Conflict);
        }
        (r.Dokument, r.Dokumentversion, r.Berichtversion, r.BerichtAm) = (dokument.Id, datei.Nummer, version, dienst.Jetzt);
        Antworten.NaechsteVersion(db, r, e.Version);
        if (await Antworten.SichernOderKonfliktAsync(db, Was, ct) is { } problem)
        {
            return problem;
        }
        await transaktion.CommitAsync(ct);
        return await ReklamationEndpunkte.Lesen(nummer, db, dienst, katalog, ct);
    }

    private static IResult OhneDruck() => Antworten.InVerwendung(Was, "Belegdruck und Dokumente sind nicht installiert.", "gibt es nicht als PDF");

    private static IResult Unmoeglich(Druckergebnis e) => Results.Problem(title: "Bericht nicht möglich", detail: string.Join(" ", e.Fehler), statusCode: StatusCodes.Status400BadRequest);

    private static async Task<Beleg> ZusammenstellenAsync(ReklamationEintrag r, Belegzustand zustand, int version, Befunddienst dienst, Katalogdienst katalog, IServiceProvider dienste, CancellationToken ct)
    {
        var kunde = r is { Richtung: Reklamationsrichtung.Kunde, Partner: { } partner } && dienste.GetService<IKundenAuskunft>() is { } kunden ? await kunden.LesenAsync(partner, ct) : null;
        var person = dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis ? (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Anmeldename == dienst.Benutzer) : null;
        Dictionary<string, string> teile = [];
        foreach (var artikel in r.Befunde.Select(b => b.Artikel).OfType<string>().Distinct())
        {
            if (await dienst.ArtikelAsync(artikel, ct) is { } a)
            {
                teile[artikel] = a.Bezeichnung;
            }
        }
        return Beleg(r, zustand, version, Anschrift(r, kunde), person, await katalog.TexteAsync(ct), teile, dienst.Heute);
    }

    /// <summary>Ohne vollständige Adresse steht nur der Name da.</summary>
    internal static IReadOnlyList<string> Anschrift(ReklamationEintrag r, KundeInfo? k)
    {
        if (k?.Rechnungsadresse is not { } a || string.IsNullOrWhiteSpace(a.Ort))
        {
            return [k?.Name ?? r.Partnername ?? "Interne Reklamation"];
        }
        var empfaenger = Qualitaetsregeln.Leer(a.Empfaenger);
        return [.. new[] { empfaenger ?? k.Name, empfaenger is null ? k.Name2 : null, a.Strasse, a.Zusatz, $"{a.Plz} {a.Ort}".Trim(), a.Land == "DE" ? null : a.Land }.Select(Qualitaetsregeln.Leer).OfType<string>()];
    }

    /// <param name="fehler">Bezeichnung je Fehlerart.</param>
    /// <param name="teile">Bezeichnung je Artikel.</param>
    internal static Beleg Beleg(ReklamationEintrag r, Belegzustand zustand, int version, IReadOnlyList<string> anschrift, Personeninfo? person, IReadOnlyDictionary<string, string> fehler, IReadOnlyDictionary<string, string> teile, DateOnly heute)
    {
        IReadOnlyList<string> Massnahmen(Massnahmenart art) => r.Massnahmen.Where(m => m.Art == art && m.Status != Massnahmenstatus.Entfallen).OrderBy(m => m.Nr).SelectMany(Massnahme).ToList() is { Count: > 0 } zeilen ? zeilen : [Offen];
        var pruefungen = r.Massnahmen.Where(m => m.Status is not (Massnahmenstatus.Entfallen or Massnahmenstatus.Offen) && m.PruefenAm is not null).OrderBy(m => m.Nr).SelectMany(Wirkung).ToList();
        return new(Belegart.Reklamationsbericht, r.Nummer, heute)
        {
            Version = version,
            Zustand = zustand,
            Anschrift = anschrift,
            Partner = r.Partner,
            Kontakt = person is null ? null : new(person.Name, person.Telefon, person.EMail),
            Bezug =
            [
                .. r.Fremdreferenz is { } f ? [new Belegangabe("Ihre Nummer", f)] : Array.Empty<Belegangabe>(),
                .. r.Auftrag is { } a ? [new Belegangabe("Auftrag", a)] : Array.Empty<Belegangabe>(),
                new("Eingang", Tag(r.Eingang)),
            ],
            Positionen =
            [
                new("D1", "Team", Zeilen(r.Team), []),
                new("D2", "Problem", [.. r.Befunde.Where(b => b.Status != Befundstatus.Zurueckgenommen).OrderBy(b => b.Nummer, StringComparer.Ordinal).SelectMany(b => Problem(b, fehler, teile)).DefaultIfEmpty(Offen)], []),
                new("D3", "Sofortmaßnahmen", Massnahmen(Massnahmenart.Sofort), []),
                new("D4", "Ursache", Zeilen(r.Ursache), []),
                new("D5", "Abstellmaßnahmen", Massnahmen(Massnahmenart.Abstellen), []),
                new("D6", "Wirksamkeit", pruefungen.Count > 0 ? pruefungen : [Offen], []),
                new("D7", "Vorbeugung", Massnahmen(Massnahmenart.Vorbeugen), []),
                new("D8", "Abschluss", [.. Zeilen(r.Abschluss), .. r.AbgeschlossenAm is { } am ? [$"Abgeschlossen am {Tag(Betriebsuhr.Tag(am))}."] : Array.Empty<string>()], []),
            ],
            Konditionen = new() { Nettopreise = false },
        };
    }

    private static string Tag(DateOnly tag) => tag.ToString("dd.MM.yyyy", De);

    private static string[] Zeilen(string? text) => Qualitaetsregeln.Leer(text) is { } t ? t.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [Offen];

    private static IEnumerable<string> Problem(BefundEintrag b, IReadOnlyDictionary<string, string> fehler, IReadOnlyDictionary<string, string> teile)
    {
        var teil = b.Artikel is null ? null : $"Artikel {b.Artikel}{(teile.TryGetValue(b.Artikel, out var name) ? $" {name}" : "")}{(b.ArtikelIndex is null ? "" : $", Index {b.ArtikelIndex}")}";
        string?[] kopf = [teil, b.Charge is null ? null : $"Charge {b.Charge}", b.Menge is > 0 and { } menge ? $"{menge.ToString("N0", De)} Stück" : null];
        if (string.Join(" · ", kopf.OfType<string>()) is { Length: > 0 } zeile)
        {
            yield return zeile;
        }
        yield return fehler.GetValueOrDefault(b.Fehlerart, b.Fehlerart);
        foreach (var z in b.Beschreibung is null ? [] : Zeilen(b.Beschreibung))
        {
            yield return z;
        }
    }

    /// <summary>Wer verantwortlich ist, bleibt im Haus: Der Kunde spricht mit der Person im Kopf des Berichts.</summary>
    private static IEnumerable<string> Massnahme(MassnahmeEintrag m) => [.. Zeilen(m.Text), m.ErledigtAm is { } am ? $"Erledigt am {Tag(Betriebsuhr.Tag(am))}" : $"Geplant bis {Tag(m.Frist)}"];

    private static IEnumerable<string> Wirkung(MassnahmeEintrag m) => m.Wirksam is { } wirksam
        ? [$"{Kurz(m)}: {(wirksam ? "wirksam" : "nicht wirksam")}{(m.GeprueftAm is { } am ? $", geprüft am {Tag(Betriebsuhr.Tag(am))}" : "")}", .. Zeilen(m.Pruefergebnis)]
        : [$"{Kurz(m)}: Prüfung am {Tag(m.PruefenAm!.Value)}"];

    private static string Kurz(MassnahmeEintrag m) => Qualitaetsregeln.Kurz(m.Text.ReplaceLineEndings(" "), 80);
}
