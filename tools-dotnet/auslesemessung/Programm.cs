using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TwErp.Dms.Auslesen;
using TwErp.Dms.Contracts;
using TwErp.Dms.Domain.Auslesen;

// Aufruf: auslesemessung <Ordner mit sollwerte.json> [--einzeln]   oder   auslesemessung --seite <Datei.pdf>
//         auslesemessung --paket <Programmordner> <Datei.pdf>   liest mit dem Leseprozess eines fertigen Pakets, eingesperrt wie im Betrieb (freigabe.ps1)
// Zählt je Feld, getrennt nach Text-PDF und Scan: richtig (auch richtig leer), falsch, ausgelassen, falsch und trotzdem „sicher“.
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args is ["--seite", var einzelne])
{
    using var leser = new Leseprozess(new(120, 1024, 5, 4), NullLogger<Leseprozess>.Instance);
    var roh = await leser.LesenAsync(await File.ReadAllBytesAsync(einzelne), "pdf", Erkennungsart.Auto);
    Console.WriteLine($"{roh.Abbruch} {roh.Dokument?.Befund}");
    foreach (var n in roh.Nachlesungen)
    {
        Console.WriteLine($"  zweiter Blick {n.Feld}: „{n.Text}“ {n.Sicherheit} in {n.Bereich.X:F1} {n.Bereich.Y:F1} {n.Bereich.B:F1}x{n.Bereich.H:F1}");
    }
    foreach (var seite in roh.Dokument?.Seiten ?? [])
    {
        Console.WriteLine($"Seite {seite.Nummer}: {seite.Breite:F0}x{seite.Hoehe:F0}, {seite.Quelle}, gedreht {seite.Drehung}, schief {seite.Schiefe}, {seite.Woerter.Count} Wörter, {seite.Linien.Count} Linien");
        foreach (var a in new Blattbild(seite).Abschnitte.OrderBy(a => a.Lage.Y))
        {
            Console.WriteLine($"  {a.Lage.X,6:F1} {a.Lage.Y,6:F1} {a.Lage.B,5:F1}x{a.Lage.H,-5:F1} {a.Sicherheit,3} {a.Text,-40} {(a.Zelle is { } z ? $"[{z.X:F1} {z.Y:F1} {z.B:F1}x{z.H:F1}]" : "-")}");
        }
    }
    return 0;
}
if (args is ["--paket", var paket, var probe])
{
    using var leser = new Leseprozess(new(60, 1024, 1, 1), NullLogger<Leseprozess>.Instance) { Ordner = Path.GetFullPath(paket) };
    var bytes = await File.ReadAllBytesAsync(probe);
    var text = await leser.LesenAsync(bytes, "pdf", Erkennungsart.Auto);
    var scan = await leser.LesenAsync(bytes, "pdf", Erkennungsart.Immer);
    var bild = await leser.SeiteAsync(bytes, "pdf", 1);
    int Woerter(Leseergebnis e) => e.Dokument?.Seiten.Sum(s => s.Woerter.Count) ?? 0;
    Console.WriteLine($"Text: {text.Abbruch}, {Woerter(text)} Wörter; Texterkennung: {scan.Abbruch}, {Woerter(scan)} Wörter; Seitenbild: {bild?.Length ?? 0} Bytes");
    return Woerter(text) > 10 && Woerter(scan) > 10 && bild is not null ? 0 : 1;
}
var ordner = args[0];
var einzeln = args.Contains("--einzeln");
var soll = JsonDocument.Parse(File.ReadAllText(Path.Combine(ordner, "sollwerte.json"))).RootElement.EnumerateArray().ToList();
var felder = new Dictionary<Zeichnungsfeld, string>
{
    [Zeichnungsfeld.Zeichnungsnummer] = "zeichnungsnummer",
    [Zeichnungsfeld.Index] = "index",
    [Zeichnungsfeld.Benennung] = "benennung",
    [Zeichnungsfeld.Werkstoff] = "werkstoff",
    [Zeichnungsfeld.Gewicht] = "gewicht",
    [Zeichnungsfeld.Oberflaeche] = "oberflaeche",
    [Zeichnungsfeld.Allgemeintoleranz] = "toleranz",
    [Zeichnungsfeld.Massstab] = "massstab",
};
using var prozess = new Leseprozess(new(120, 1024, 5, 4), NullLogger<Leseprozess>.Instance);
foreach (var scan in (bool[])[false, true])
{
    var uhr = Stopwatch.StartNew();
    var zaehler = felder.Keys.ToDictionary(f => f, _ => new Zaehler());
    var ausfaelle = 0;
    var ergebnisse = await Task.WhenAll(soll.Select(async s =>
    {
        var datei = s.GetProperty(scan ? "scan" : "datei").GetString()!;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(ordner, datei));
        return (Soll: s, Datei: datei, Roh: await prozess.LesenAsync(bytes, "pdf", Erkennungsart.Auto));
    }));
    foreach (var (s, datei, roh) in ergebnisse)
    {
        if (roh.Dokument is null)
        {
            ausfaelle++;
            Console.WriteLine($"{datei}: {roh.Abbruch}");
            continue;
        }
        var name = s.TryGetProperty("name", out var n) ? n.GetString()! : datei;
        var (gelesen, _, _) = Schriftfeldleser.Auswerten(roh.Dokument, name, [], roh.Nachlesungen);
        foreach (var ergebnis in gelesen)
        {
            var erwartet = s.GetProperty(felder[ergebnis.Feld]).GetString();
            var wert = ergebnis.Vorschlag?.Wert;
            var z = zaehler[ergebnis.Feld];
            z.Alle++;
            var sicher = ergebnis.Vorschlag?.Verlaesslichkeit == Verlaesslichkeit.Sicher;
            if (Gleich(ergebnis.Feld, wert, erwartet))
            {
                z.Richtig++;
                z.RichtigSicher += sicher ? 1 : 0;
                z.Vorhanden += erwartet is null ? 0 : 1;
                z.Unsicher += ergebnis.Vorschlag?.Verlaesslichkeit == Verlaesslichkeit.Unsicher ? 1 : 0;
                continue;
            }
            z.Vorhanden += erwartet is null ? 0 : 1;
            if (wert is null)
            {
                z.Ausgelassen++;
            }
            else
            {
                z.Falsch++;
                z.FalschSicher += sicher ? 1 : 0;
                z.FalschWahrscheinlich += ergebnis.Vorschlag!.Verlaesslichkeit == Verlaesslichkeit.Wahrscheinlich ? 1 : 0;
            }
            if (einzeln)
            {
                var angaben = s.TryGetProperty("art", out var a) ? $"{a.GetString()} {s.GetProperty("lage").GetString()} {(scan ? s.GetProperty("guete").GetString() : "")} {s.GetProperty("schrift").GetString()}" : "";
                Console.WriteLine($"  {datei,-12} {ergebnis.Feld,-18} soll „{erwartet}“ ist „{wert}“ {ergebnis.Stand} {ergebnis.Vorschlag?.Verlaesslichkeit} {ergebnis.Vorschlag?.Hinweis} [{angaben}] {name}");
            }
        }
    }
    Console.WriteLine();
    Console.WriteLine($"{(scan ? "Scan" : "Text-PDF")}: {soll.Count} Dateien, {ausfaelle} Ausfälle, {uhr.ElapsedMilliseconds / soll.Count} ms je Datei (vier zugleich)");
    Console.WriteLine($"{"Feld",-18} {"richtig",12} {"davon sicher",13} {"unsicher",9} {"ausgelassen",12} {"falsch",12} {"wahrsch.",9} {"SICHER",7}");
    foreach (var (feld, z) in zaehler)
    {
        Console.WriteLine($"{feld,-18} {z.Richtig,4} {Quote(z.Richtig, z.Alle),7} {z.RichtigSicher,13} {z.Unsicher,9} {z.Ausgelassen,4} {Quote(z.Ausgelassen, z.Alle),7} {z.Falsch,4} {Quote(z.Falsch, z.Alle),7} {z.FalschWahrscheinlich,9} {z.FalschSicher,7}");
    }
}
return 0;

// Nummer und Index müssen Zeichen für Zeichen stimmen. In den übrigen Feldern zählen fehlende Leerzeichen nicht, beim Gewicht auch nicht Komma statt Punkt.
static bool Gleich(Zeichnungsfeld feld, string? wert, string? erwartet) => wert == erwartet || (wert is not null && erwartet is not null && feld is not (Zeichnungsfeld.Zeichnungsnummer or Zeichnungsfeld.Index)
    && Glatt(feld, wert) == Glatt(feld, erwartet));

static string Glatt(Zeichnungsfeld feld, string wert) => wert.Replace(" ", "", StringComparison.Ordinal) is var w && feld == Zeichnungsfeld.Gewicht ? w.Replace(',', '.') : w;

static string Quote(int teil, int alle) => alle == 0 ? "" : $"{100.0 * teil / alle:F0} %";

internal sealed class Zaehler
{
    public int Alle, Vorhanden, Richtig, RichtigSicher, Unsicher, Ausgelassen, Falsch, FalschWahrscheinlich, FalschSicher;
}
