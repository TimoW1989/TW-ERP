using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;
using TwErp.Kalkulation.Domain.Anfragen;
using Xunit.Abstractions;

namespace TwErp.Dms.Tests;

/// <summary>
/// Testbestand erfundener Anfragen (Ordner <c>Anfragen</c>) mit Sollwerten: von der Datei über den echten Leseprozess bis zu den vorgeschlagenen Werten.
/// Gezählt wird je Feld richtig, falsch, leer und „nur angeboten“. Ein falscher vorbelegter Wert ist der schlimmste Ausgang; dafür gibt es keine Toleranz,
/// die nicht hier einzeln steht.
/// Alle Bestände dienten inzwischen zum Verfeinern der Regeln; ihre Quote sagt nur, dass nichts zurückfällt. Was unbekannte Mails erwarten lässt, sagt allein die erste Messung eines neuen Bestands
/// (Zahlen im Konzept Anfragebearbeitung, Abschnitt 11.11). Wer das wieder wissen will, schreibt neue Mails und misst sie, bevor eine Regel geändert wird.
/// </summary>
[Collection(nameof(LeseprozessTests))]
public sealed class AnfragebestandTests(ITestOutputHelper ausgabe) : IDisposable
{
    private static readonly DateOnly Heute = new(2027, 1, 12);

    private readonly Leseprozess _prozess = new(new(120, 1024, 10, 2), NullLogger<Leseprozess>.Instance);

    public void Dispose() => _prozess.Dispose();

    private sealed record Soll(string? Ref, string? Frist, string? Termin, string? Mengen, string? Person, string? Firma, IReadOnlyList<Dictionary<string, string>> Teile);

    private sealed class Zaehler
    {
        public Dictionary<string, int[]> Felder { get; } = [];

        public List<string> Faelle { get; } = [];

        /// <param name="soll">null = nichts zu lesen; „?“ = im Text mehrdeutig, vorbelegen wäre falsch.</param>
        public void Zaehle(string datei, string feld, string? soll, IReadOnlyList<Textwert>? werte)
        {
            var ist = werte is [{ Stufe: not Verlaesslichkeit.Unsicher } w, ..] ? w.Wert : null;
            var angeboten = werte is { Count: > 0 } && ist is null;
            if (soll is null && werte is not { Count: > 0 })
            {
                return;
            }
            var spalte = soll == "?" ? ist is null ? angeboten ? 3 : 2 : 1
                : ist is not null ? soll is not null && Form(ist) == Form(soll) ? 0 : 1
                : soll is null ? 4 : angeboten && werte!.Any(x => Form(x.Wert) == Form(soll)) ? 3 : 2;
            if (!Felder.TryGetValue(feld, out var z))
            {
                Felder[feld] = z = new int[5];
            }
            z[spalte]++;
            if (spalte is 1 or 2)
            {
                Faelle.Add($"{(spalte == 1 ? "FALSCH" : "leer  ")} {datei} {feld}: soll „{soll}“, ist „{(werte is null ? "" : string.Join(" | ", werte.Select(x => $"{x.Wert} ({x.Stufe})")))}“");
            }
        }

        private static string Form(string t) => string.Concat(t.ToLowerInvariant().Where(char.IsLetterOrDigit));
    }

    private async Task<Zaehler> MessenAsync(string sollname)
    {
        var ordner = Path.Combine(AppContext.BaseDirectory, "Anfragen");
        var alle = JsonSerializer.Deserialize<Dictionary<string, Soll>>(await File.ReadAllTextAsync(Path.Combine(ordner, sollname)), JsonSerializerOptions.Web)!;
        var z = new Zaehler();
        foreach (var (name, soll) in alle)
        {
            var datei = Directory.GetFiles(ordner, name + ".*").Single();
            var typ = Path.GetExtension(datei)[1..];
            var lesung = await _prozess.LesenAsync(await File.ReadAllBytesAsync(datei), typ, Erkennungsart.Auto);
            Assert.Equal((name, Leseabbruch.Keiner, Rohbefund.Gelesen), (name, lesung.Abbruch, lesung.Dokument?.Befund));
            var brief = lesung.Dokument!.Mail is null;
            // Ein nicht erkannter Brief bliebe Unterlage: Alles darin zählt als leer.
            var unerkannt = brief && !Tabellenleser.IstAnschreiben(lesung.Dokument);
            if (unerkannt)
            {
                z.Faelle.Add($"leer   {name} gilt nicht als Anschreiben");
            }
            var s = unerkannt ? new(Auslesestand.OhneAngaben, null, null, [], [], []) : brief ? Tabellenleser.Lesen(lesung.Dokument) : Mailregeln.Auswerten(lesung.Dokument.Mail!, 50_000_000);
            var a = Anfragetext.Lesen(s.Zeilen, s.Kopf, Heute, brief ? Path.GetFileName(datei) : "Mail", anhaenge: [.. s.Anhaenge.Select(x => x.Dateiname)], texterkennung: s.Texterkennung);
            IReadOnlyList<Textwert>? Kopf(string feld) => a.Kopf.GetValueOrDefault(feld);
            z.Zaehle(name, "Referenz", soll.Ref, Kopf("kundenreferenz"));
            z.Zaehle(name, "Frist", soll.Frist, Kopf("angebotsfrist"));
            z.Zaehle(name, "Wunschtermin", soll.Termin, Kopf("wunschtermin"));
            z.Zaehle(name, "Mengen für alle", soll.Mengen, Kopf("mengen"));
            z.Zaehle(name, "Ansprechperson", soll.Person, Kopf("ansprechpartner"));
            z.Zaehle(name, "Firma", soll.Firma, Kopf("firma"));
            var offen = a.Positionen.ToList();
            foreach (var teil in soll.Teile)
            {
                var ist = offen.Find(p => Gleich(p, teil, "zeichnungsnummer")) ?? (teil.ContainsKey("zeichnungsnummer") ? null : offen.Find(p => Gleich(p, teil, "bezeichnung")));
                if (ist is not null)
                {
                    offen.Remove(ist);
                }
                foreach (var feld in (string[])["zeichnungsnummer", "index", "bezeichnung", "werkstoff", "menge", "wunschtermin"])
                {
                    z.Zaehle(name, feld, teil.GetValueOrDefault(feld), ist?.Felder.GetValueOrDefault(feld));
                }
            }
            z.Zaehle(name, "Teile zu viel", null, null);
            foreach (var p in offen)
            {
                z.Zaehle(name, "Teile zu viel", null, [new(string.Join(" ", p.Felder.Select(f => $"{f.Key}={f.Value[0].Wert}")), Verlaesslichkeit.Sicher, "", "")]);
            }
        }
        ausgabe.WriteLine($"{sollname}: {alle.Count} Schriftstücke");
        ausgabe.WriteLine($"{"Feld",-20}{"richtig",8}{"falsch",8}{"leer",8}{"angeb.",8}{"zusätzl.",9}");
        foreach (var (feld, n) in z.Felder)
        {
            ausgabe.WriteLine($"{feld,-20}{n[0],8}{n[1],8}{n[2],8}{n[3],8}{n[4],9}");
        }
        z.Faelle.ForEach(ausgabe.WriteLine);
        return z;
    }

    private static bool Gleich(Textposition p, Dictionary<string, string> soll, string feld) =>
        soll.TryGetValue(feld, out var s) && p.Felder.TryGetValue(feld, out var w) && string.Equals(w[0].Wert, s, StringComparison.OrdinalIgnoreCase);

    [LeseprozessTheory]
    [InlineData("soll.json")]
    [InlineData("gegenprobe.json")]
    [InlineData("dritte.json")]
    [InlineData("briefe.json")]
    [InlineData("vierte.json")]
    public async Task Trefferquote(string sollname)
    {
        var z = await MessenAsync(sollname);
        var summe = Enumerable.Range(0, 5).Select(i => z.Felder.Values.Sum(n => n[i])).ToArray();
        ausgabe.WriteLine($"Zusammen: richtig {summe[0]}, falsch {summe[1]}, leer {summe[2]}, angeboten {summe[3]}");
        Assert.True(summe[1] == 0, $"{summe[1]} falsch");
    }
}
