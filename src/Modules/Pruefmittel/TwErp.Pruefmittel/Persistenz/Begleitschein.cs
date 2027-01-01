using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Persistenz;

/// <summary>
/// Begleitschein zur Sendung über den Belegdienst: Absender, Seitenfuß und Demobeleg wie bei jedem Beleg. Er geht außer Haus und nennt nur Angaben aus dem System, nie Kosten. Abgelegt wird nichts: Mit dem Versand stehen seine Zeilen fest.
/// </summary>
internal static class Begleitschein
{
    private const string Bitte = "Bitte kalibrieren Sie die folgenden Prüfmittel und nennen Sie im Zeugnis je Prüfmittel unsere Nummer.";
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    public static async Task<IResult> Drucken(string nummer, PruefmittelDbContext db, Pruefmitteldienst dienst, IServiceProvider dienste, CancellationToken ct)
    {
        if (await db.Sendungen.AsNoTracking().Include(x => x.Positionen).FirstOrDefaultAsync(x => x.Nummer == nummer, ct) is not { } s)
        {
            return Antworten.NichtGefunden(SendungEndpunkte.Was, nummer);
        }
        if (s.StorniertAm is not null || s.Positionen.Count == 0)
        {
            return Antworten.InVerwendung(SendungEndpunkte.Was, s.StorniertAm is not null ? "Sie ist storniert." : "Sie ist noch leer.", "hat keinen Begleitschein");
        }
        if (dienste.GetService<IBelegdruck>() is not { } druck)
        {
            return Antworten.InVerwendung(SendungEndpunkte.Was, "Der Belegdruck ist nicht installiert.", "gibt es nicht als PDF");
        }
        var ids = s.Positionen.Select(p => p.PruefmittelId).ToList();
        var mittel = s.VersendetAm is not null ? [] : await db.Pruefmittel.AsNoTracking().Include(p => p.Messpunkte).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var typen = (await dienst.TypenAsync(ct)).ToDictionary(t => t.Schluessel, t => t.Bezeichnung, StringComparer.Ordinal);
        var bearbeiter = s.VersendetVon ?? dienst.Benutzer;
        var person = dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis ? (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Anmeldename == bearbeiter) : null;
        var ergebnis = await druck.ErzeugenAsync(Beleg(s, p => p.Angaben ?? Angaben(mittel[p.PruefmittelId], p, typen), person, dienst.Heute), ct);
        return ergebnis.Pdf is { } pdf ? new Pdfantwort(pdf, ergebnis.Dateiname ?? $"{s.Nummer}.pdf")
            : Results.Problem(title: "Begleitschein nicht möglich", detail: string.Join(" ", ergebnis.Fehler), statusCode: StatusCodes.Status400BadRequest);
    }

    internal static Beleg Beleg(SendungEintrag s, Func<PositionEintrag, string> angaben, Personeninfo? person, DateOnly heute) => new(Belegart.Begleitschein, s.Nummer, s.Versandtag ?? heute)
    {
        Zustand = s.VersendetAm is null ? Belegzustand.Entwurf : Belegzustand.Endgueltig,
        Anschrift = [s.Labor ?? "Labor fehlt noch", .. (s.Anschrift ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)],
        Kontakt = person is null ? null : new(person.Name, person.Telefon, person.EMail),
        Bezug = [new("Zurück bis", Versandregeln.Tag(s.Ruecktermin)), new("Prüfmittel", s.Positionen.Count(p => p.Stand != Positionsstand.Storniert).ToString(CultureInfo.InvariantCulture))],
        Kopftext = Bitte,
        Positionen = [.. s.Positionen.Where(p => p.Stand != Positionsstand.Storniert).OrderBy(p => p.Pruefmittel, StringComparer.Ordinal).Select((p, i) => new Belegposition((i + 1).ToString(CultureInfo.InvariantCulture), $"{p.Pruefmittel} {p.Bezeichnung}", angaben(p).Split('\n'), []))],
        Konditionen = new() { Nettopreise = false },
        Fusstext = s.Bemerkung,
    };

    /// <summary>Was das Labor über das Prüfmittel wissen muss, je Zeile eine Angabe.</summary>
    /// <param name="typen">Bezeichnung je Typschlüssel.</param>
    internal static string Angaben(PruefmittelEintrag p, PositionEintrag x, IReadOnlyDictionary<string, string> typen)
    {
        static string Zahl(decimal wert) => wert.ToString("0.######", De);
        List<string?> zeilen =
        [
            Reihe(p.Typ is { } t ? typen.GetValueOrDefault(t, t) : null, Reihe(p.Hersteller, p.Modell, ' '), p.Seriennummer is { } serie ? $"Seriennummer {serie}" : null),
            Reihe(p.MessbereichVon is { } von && p.MessbereichBis is { } bis ? $"Messbereich {Zahl(von)} bis {Zahl(bis)} {p.Einheit}" : null, p.Fehlergrenze is { } g ? $"Fehlergrenze ± {Zahl(g.Bei(p.MessbereichBis ?? 0m))} {p.Einheit}" : null,
                p.Fremdkennzeichnung is { } fremd ? $"Kennzeichnung des Eigentümers {fremd}" : null),
            Versandregeln.Leistung(x.Weg, x.Justieren),
            p.Messpunkte.Count > 0 ? $"Messpunkte: {string.Join(" · ", p.Messpunkte.OrderBy(m => m.Nr).Select(m => Zahl(m.Soll)))} {p.Einheit}" : null,
        ];
        var text = string.Join('\n', zeilen.OfType<string>().Select(z => z.Trim()));
        return text.Length <= Versandregeln.AngabenMaxLaenge ? text : text[..Versandregeln.AngabenMaxLaenge];
    }

    private static string? Reihe(string? a, string? b, string? c) => string.Join(" · ", new[] { a, b, c }.OfType<string>()) is { Length: > 0 } text ? text : null;

    private static string? Reihe(string? a, string? b, char trenner) => string.Join(trenner, new[] { a, b }.OfType<string>()) is { Length: > 0 } text ? text : null;
}
