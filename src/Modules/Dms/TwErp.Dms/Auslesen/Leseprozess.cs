using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Dms.Auslesen;

/// <summary>Einstellungen aus <c>Auslesen:…</c>.</summary>
/// <param name="Sekunden">Zeit je Dokument samt Texterkennung.</param>
/// <param name="MaxSeiten">Weitere Seiten bleiben ungelesen; das Schriftfeld steht auf den ersten.</param>
/// <param name="Gleichzeitig">So viele Dokumente werden zugleich gelesen, weitere warten.</param>
internal sealed record Ausleseoptionen(int Sekunden, int Megabyte, int MaxSeiten, int Gleichzeitig)
{
    public static Ausleseoptionen Lesen(IConfiguration k) => new(
        Math.Clamp(k.GetValue("Auslesen:Sekunden", 90), 5, 600),
        Math.Clamp(k.GetValue("Auslesen:MaxSpeicherMegabyte", 1024), 256, 8192),
        Math.Clamp(k.GetValue("Auslesen:MaxSeiten", 5), 1, 50),
        Math.Clamp(k.GetValue("Auslesen:Gleichzeitig", 2), 1, 16));
}

internal enum Leseabbruch
{
    Keiner,

    /// <summary>Programm fehlt oder der Schutz lässt sich auf diesem System nicht einrichten.</summary>
    NichtVerfuegbar,
    ZuLange,

    /// <summary>Der Prozess ist abgestürzt, hat die Speichergrenze erreicht oder Unsinn geliefert.</summary>
    Fehlgeschlagen,
}

/// <param name="Nachlesungen">Zweiter Blick der Texterkennung auf einzelne Felder der ersten Seite.</param>
internal sealed record Leseergebnis(Leseabbruch Abbruch, Rohdokument? Dokument, IReadOnlyList<Nachlesung> Nachlesungen);

/// <summary>Graustufenbild vom Leseprozess.</summary>
internal sealed record Seitenbild(byte[] Punkte, int Breite, int Hoehe, int Dpi)
{
    /// <summary>Bereich in mm mit weißem Rand; null, wenn er außerhalb liegt oder zu klein ist.</summary>
    public Seitenbild? Ausschnitt(Flaeche mm)
    {
        var f = Dpi / 25.4;
        const int rand = 20;
        var (x1, y1) = (Math.Clamp((int)(mm.X * f), 0, Breite), Math.Clamp((int)(mm.Y * f), 0, Hoehe));
        var (b, h) = (Math.Clamp((int)(mm.Rechts * f), 0, Breite) - x1, Math.Clamp((int)(mm.Unten * f), 0, Hoehe) - y1);
        if (b < 8 || h < 8)
        {
            return null;
        }
        var ziel = new byte[(b + (2 * rand)) * (h + (2 * rand))];
        Array.Fill(ziel, (byte)255);
        for (var y = 0; y < h; y++)
        {
            Array.Copy(Punkte, ((y1 + y) * Breite) + x1, ziel, ((y + rand) * (b + (2 * rand))) + rand, b);
        }
        return new(ziel, b + (2 * rand), h + (2 * rand), Dpi);
    }

    /// <summary>Weniger dunkle Fläche als ein kleiner Gedankenstrich (0,1 mm²), Reste von Linien am Rand nicht gezählt.</summary>
    public bool Unbedruckt()
    {
        const int rand = 20;
        var innen = rand + (int)(0.8 * Dpi / 25.4);
        var dunkel = 0;
        for (var y = innen; y < Hoehe - innen; y++)
        {
            for (var x = innen; x < Breite - innen; x++)
            {
                dunkel += Punkte[(y * Breite) + x] < 150 ? 1 : 0;
            }
        }
        return dunkel < 0.1 * Dpi * Dpi / (25.4 * 25.4);
    }
}

internal enum Erkennungsart
{
    /// <summary>Texterkennung nur auf Seiten ohne Text.</summary>
    Auto,
    Immer,
}

internal interface ILeseprozess
{
    /// <param name="typ">pdf, png, jpeg, step, eml oder msg, am Inhalt erkannt.</param>
    Task<Leseergebnis> LesenAsync(byte[] datei, string typ, Erkennungsart erkennung, CancellationToken ct = default);

    /// <summary>Eine Seite als PNG in Graustufen, wie ein Betrachter sie zeigt; null, wenn es kein Bild gibt.</summary>
    Task<byte[]?> SeiteAsync(byte[] datei, string typ, int seite, CancellationToken ct = default);

    /// <summary>Bytes eines Mailanhangs; null, wenn es ihn nicht gibt oder er größer ist als <paramref name="maxBytes"/>.</summary>
    /// <param name="typ">eml oder msg.</param>
    Task<byte[]?> AnhangAsync(byte[] datei, string typ, int nummer, long maxBytes, CancellationToken ct = default);
}

/// <summary>
/// Liest eine fremde Datei in einem eigenen, eingeschränkten Prozess. Absturz, Hänger und übergroße Antworten enden hier als
/// <see cref="Leseabbruch"/>; der Host öffnet die Datei selbst nie.
/// </summary>
internal sealed partial class Leseprozess(Ausleseoptionen optionen, ILogger<Leseprozess> log) : ILeseprozess, IDisposable
{
    private const int OhneSchutz = 77;

    private static readonly TimeSpan Bildfrist = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _plaetze = new(optionen.Gleichzeitig);

    private readonly SemaphoreSlim _bildplaetze = new(optionen.Gleichzeitig);

    /// <summary>Ordner mit dem Programm; im Betrieb der Programmordner des Hosts.</summary>
    internal string Ordner { get; init; } = AppContext.BaseDirectory;

    private string Programm => Path.Combine(Ordner, OperatingSystem.IsWindows() ? "twerp-auslesen.exe" : "twerp-auslesen");

    public void Dispose()
    {
        _plaetze.Dispose();
        _bildplaetze.Dispose();
    }

    public async Task<Leseergebnis> LesenAsync(byte[] datei, string typ, Erkennungsart erkennung, CancellationToken ct = default)
    {
        if (!File.Exists(Programm))
        {
            ProgrammFehlt(log);
            return new(Leseabbruch.NichtVerfuegbar, null, []);
        }
        await _plaetze.WaitAsync(ct);
        try
        {
            var uhr = Stopwatch.StartNew();
            using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
            frist.CancelAfter(TimeSpan.FromSeconds(optionen.Sekunden));
            // Eigener Thread: Die Ein- und Ausgabe eines Prozesses blockiert.
            var ergebnis = await Task.Factory.StartNew(() => Lesen(datei, typ, erkennung, frist.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            ct.ThrowIfCancellationRequested();
            Gelesen(log, typ, datei.Length, ergebnis.Abbruch, uhr.ElapsedMilliseconds);
            return ergebnis;
        }
        finally
        {
            _plaetze.Release();
        }
    }

    public Task<byte[]?> SeiteAsync(byte[] datei, string typ, int seite, CancellationToken ct = default) => HolenAsync(datei, ["seite", typ, seite.ToString(CultureInfo.InvariantCulture)], aus =>
    {
        if (aus.ReadByte() != Leserahmen.Bild)
        {
            return null;
        }
        var (breite, hoehe) = (aus.ReadInt32(), aus.ReadInt32());
        if (breite < 1 || hoehe < 1 || (long)breite * hoehe > Leserahmen.MaxAnzeigepunkte)
        {
            return null;
        }
        var punkte = GC.AllocateUninitializedArray<byte>(breite * hoehe);
        aus.BaseStream.ReadExactly(punkte);
        return Graupng.Schreiben(punkte, breite, hoehe);
    }, ct);

    public Task<byte[]?> AnhangAsync(byte[] datei, string typ, int nummer, long maxBytes, CancellationToken ct = default) => HolenAsync(datei, ["anhang", typ, nummer.ToString(CultureInfo.InvariantCulture)], aus =>
    {
        // Ein Anhang kann nicht größer sein als die Mail, in der er steckt.
        if (aus.ReadByte() != Leserahmen.Anhang || aus.ReadInt32() is not (>= 0 and var laenge) || laenge > Math.Min(datei.Length, maxBytes))
        {
            return null;
        }
        var inhalt = GC.AllocateUninitializedArray<byte>(laenge);
        aus.BaseStream.ReadExactly(inhalt);
        return inhalt;
    }, ct);

    /// <summary>Ein kurzer Auftrag ohne Texterkennung, der genau ein Ergebnis liefert.</summary>
    private async Task<byte[]?> HolenAsync(byte[] datei, string[] auftrag, Func<BinaryReader, byte[]?> lesen, CancellationToken ct)
    {
        if (!File.Exists(Programm))
        {
            ProgrammFehlt(log);
            return null;
        }
        // Eigene Plätze: Wer eine Zeichnung ansieht, wartet nicht auf die Texterkennung der übrigen.
        await _bildplaetze.WaitAsync(ct);
        try
        {
            using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
            frist.CancelAfter(Bildfrist);
            var ergebnis = await Task.Factory.StartNew(() => Holen(datei, auftrag, lesen, frist.Token), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            ct.ThrowIfCancellationRequested();
            return ergebnis;
        }
        finally
        {
            _bildplaetze.Release();
        }
    }

    private byte[]? Holen(byte[] datei, string[] auftrag, Func<BinaryReader, byte[]?> lesen, CancellationToken frist)
    {
        try
        {
            using var prozess = GeschuetzterProzess.Starten(Programm, auftrag, new(Bildfrist, optionen.Megabyte));
            using var abbruch = frist.Register(prozess.Beenden);
            using var ein = new BinaryWriter(prozess.Eingabe);
            using var aus = new BinaryReader(prozess.Ausgabe);
            ein.Write((long)datei.Length);
            ein.Write(datei);
            ein.Flush();
            return lesen(aus);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            return null;
        }
        catch (Exception e) when (e is Win32Exception or PlatformNotSupportedException)
        {
            SchutzFehlt(log, e);
            return null;
        }
    }

    private Leseergebnis Lesen(byte[] datei, string typ, Erkennungsart erkennung, CancellationToken frist)
    {
        var grenzen = new Prozessgrenzen(TimeSpan.FromSeconds(optionen.Sekunden), optionen.Megabyte);
        try
        {
            using var prozess = GeschuetzterProzess.Starten(Programm,
                ["lesen", "--typ", typ, "--seiten", optionen.MaxSeiten.ToString(CultureInfo.InvariantCulture), "--erkennung", erkennung == Erkennungsart.Immer ? "immer" : "auto"], grenzen);
            using var abbruch = frist.Register(prozess.Beenden);
            try
            {
                var bilder = new List<Seitenbild>();
                var dokument = Gespraech(prozess, datei, grenzen, bilder, frist);
                return new(Leseabbruch.Keiner, dokument, Nachlesen(dokument, bilder, grenzen, frist));
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidDataException or ObjectDisposedException)
            {
                var ohneSchutz = !frist.IsCancellationRequested && prozess.Endwert(TimeSpan.FromSeconds(2)) == OhneSchutz;
                if (ohneSchutz)
                {
                    SchutzFehlt(log, null);
                }
                return new(frist.IsCancellationRequested ? Leseabbruch.ZuLange : ohneSchutz ? Leseabbruch.NichtVerfuegbar : Leseabbruch.Fehlgeschlagen, null, []);
            }
        }
        catch (Exception e) when (e is Win32Exception or PlatformNotSupportedException)
        {
            SchutzFehlt(log, e);
            return new(Leseabbruch.NichtVerfuegbar, null, []);
        }
    }

    private Rohdokument Gespraech(GeschuetzterProzess prozess, byte[] datei, Prozessgrenzen grenzen, List<Seitenbild> bilder, CancellationToken frist)
    {
        using var ein = new BinaryWriter(prozess.Eingabe);
        using var aus = new BinaryReader(prozess.Ausgabe);
        ein.Write((long)datei.Length);
        ein.Write(datei);
        ein.Flush();
        for (var anzahl = 0; ; anzahl++)
        {
            switch (aus.ReadByte())
            {
                case Leserahmen.Bild when anzahl < optionen.MaxSeiten * Leserahmen.MaxBilderJeSeite:
                    var (breite, hoehe, dpi, art) = (aus.ReadInt32(), aus.ReadInt32(), aus.ReadInt32(), aus.ReadInt32());
                    if (breite < 1 || hoehe < 1 || (long)breite * hoehe > Leserahmen.MaxBildpunkte || dpi is < 20 or > 1200 || art != Leserahmen.ArtVerstreut)
                    {
                        throw new InvalidDataException();
                    }
                    var punkte = GC.AllocateUninitializedArray<byte>(breite * hoehe);
                    aus.BaseStream.ReadExactly(punkte);
                    if (anzahl < Leserahmen.MaxBilderJeSeite / 2)
                    {
                        bilder.Add(new(punkte, breite, hoehe, dpi)); // genügt für die erste Seite in allen vier Lagen
                    }
                    var text = Erkennen(new(punkte, breite, hoehe, dpi), art, grenzen, frist);
                    ein.Write(text?.Length ?? -1);
                    ein.Write(text ?? []);
                    ein.Flush();
                    break;
                case Leserahmen.Ende when aus.ReadInt32() is var laenge and > 0 and <= Rohgrenzen.MaxAusgabeBytes:
                    var json = GC.AllocateUninitializedArray<byte>(laenge);
                    aus.BaseStream.ReadExactly(json);
                    return Rohpruefung.Geprueft(JsonSerializer.Deserialize<Rohdokument>(json, Rohgrenzen.Json), optionen.MaxSeiten) ?? throw new InvalidDataException();
                default:
                    throw new InvalidDataException();
            }
        }
    }

    /// <summary>
    /// Einzelne Felder noch einmal für sich lesen: Allein gestellte Zeichen wie der Index gehen auf der ganzen Seite oft unter, und zwei
    /// gleiche Lesungen tragen weiter als eine. Reicht die Zeit nicht, bleibt es bei der ersten Lesung.
    /// </summary>
    private List<Nachlesung> Nachlesen(Rohdokument dokument, List<Seitenbild> bilder, Prozessgrenzen grenzen, CancellationToken frist)
    {
        var nachlesungen = new List<Nachlesung>();
        if (dokument.Seiten is not [{ Bild: >= 0 } seite, ..] || seite.Bild >= bilder.Count)
        {
            return nachlesungen;
        }
        foreach (var stelle in Schriftfeldleser.Nachlesestellen(dokument))
        {
            if (bilder[seite.Bild].Ausschnitt(stelle.Bereich) is { } ausschnitt && Erkennen(ausschnitt, stelle.Art, grenzen, frist) is { } text)
            {
                nachlesungen.Add(Nachlesung.Aus(stelle, System.Text.Encoding.UTF8.GetString(text), ausschnitt.Unbedruckt()));
            }
        }
        return nachlesungen;
    }

    /// <summary>Texterkennung in einem zweiten Prozess: Er sieht nur gerechnete Bildpunkte, nie die Datei. Null, wenn sie scheitert.</summary>
    private byte[]? Erkennen(Seitenbild bild, int art, Prozessgrenzen grenzen, CancellationToken frist)
    {
        try
        {
            using var prozess = OperatingSystem.IsWindows()
                ? GeschuetzterProzess.Starten(Path.Combine(Ordner, "auslesen", "tesseract.exe"), Leserahmen.Erkennungsargumente(art, bild.Dpi), grenzen, nachladen: true)
                : GeschuetzterProzess.Starten(Programm, ["texterkennung", art.ToString(CultureInfo.InvariantCulture), bild.Dpi.ToString(CultureInfo.InvariantCulture)], grenzen, nachladen: true);
            using var abbruch = frist.Register(prozess.Beenden);
            prozess.Eingabe.Write(Leserahmen.AlsBmp(bild.Punkte, bild.Breite, bild.Hoehe));
            prozess.Eingabe.Dispose();
            using var text = new MemoryStream();
            var puffer = new byte[32 * 1024];
            for (int gelesen; (gelesen = prozess.Ausgabe.Read(puffer)) > 0;)
            {
                text.Write(puffer, 0, gelesen);
                if (text.Length > Leserahmen.MaxErgebnisBytes)
                {
                    return null;
                }
            }
            return prozess.Endwert(TimeSpan.FromSeconds(5)) == 0 ? text.ToArray() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Auslesen nicht verfügbar: twerp-auslesen fehlt im Programmordner.")]
    private static partial void ProgrammFehlt(ILogger log);

    [LoggerMessage(Level = LogLevel.Error, Message = "Auslesen nicht verfügbar: Der Schutz des Leseprozesses lässt sich auf diesem System nicht einrichten; es wird nichts ungeschützt gelesen.")]
    private static partial void SchutzFehlt(ILogger log, Exception? fehler);

    [LoggerMessage(Level = LogLevel.Information, Message = "Dokument ausgelesen: {Typ}, {Bytes} Bytes, Abbruch {Abbruch}, {Millisekunden} ms")]
    private static partial void Gelesen(ILogger log, string typ, int bytes, Leseabbruch abbruch, long millisekunden);
}
