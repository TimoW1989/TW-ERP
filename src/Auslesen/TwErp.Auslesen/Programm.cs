using System.Globalization;
using System.Text;
using System.Text.Json;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>Rückgabewerte an den Host.</summary>
internal static class Endwert
{
    public const int Gut = 0;
    public const int FalscherAufruf = 64;
    public const int InternerFehler = 70;

    /// <summary>Der Schutz (eingeschränkte Rechte, kein Netz) ließ sich nicht einrichten; dann wird nichts gelesen.</summary>
    public const int OhneSchutz = 77;
}

/// <summary>Auftrag aus der Befehlszeile.</summary>
/// <param name="Typ">pdf, png, jpeg, step, eml oder msg; der Host hat ihn am Inhalt erkannt.</param>
/// <param name="ErkennungImmer">Texterkennung auch auf Seiten, die Text enthalten.</param>
internal sealed record Leseauftrag(string Typ, int MaxSeiten, bool Erkennung, bool ErkennungImmer);

/// <summary>
/// Liest genau eine Datei von der Standardeingabe und schreibt Wörter mit Lage, Linien, den STEP-Kopf bzw. die Zeilen einer E-Mail auf die Standardausgabe
/// (<see cref="Leserahmen"/>). Andere Ein- und Ausgaben gibt es nicht: keine Dateinamen, kein Arbeitsordner, kein Netz. Bewertet wird im Host.
/// </summary>
internal static class Programm
{
    private static int Main(string[] args)
    {
        try
        {
            switch (args)
            {
                case ["--version"]:
                    Console.WriteLine(typeof(Programm).Assembly.GetName().Version?.ToString(3));
                    return Endwert.Gut;
                case ["selbsttest"]:
                    return Schutz.Einrichten(args) ? Selbsttest.Laufen() : Endwert.OhneSchutz;
                case ["schutzprobe", var fremdeDatei, var ordner]:
                    if (!Schutz.Einrichten(args))
                    {
                        return Endwert.OhneSchutz;
                    }
                    Console.Write(Schutz.Probe(fremdeDatei, ordner));
                    return Endwert.Gut;
                case ["texterkennung", var art, var dpi]:
                    Schutz.AlsTexterkennung(int.Parse(art, CultureInfo.InvariantCulture), int.Parse(dpi, CultureInfo.InvariantCulture));
                    return Endwert.OhneSchutz;
                case ["lesen", ..] when Auftrag(args[1..]) is { } auftrag:
                    if (!Schutz.Einrichten(args) || !Schutz.IstWirksam())
                    {
                        return Endwert.OhneSchutz;
                    }
                    Antworten(auftrag);
                    return Endwert.Gut;
                case ["seite", ("pdf" or "png" or "jpeg") and var typ, var nummer] when int.TryParse(nummer, NumberStyles.None, CultureInfo.InvariantCulture, out var seite) && seite is >= 1 and <= 100:
                    if (!Schutz.Einrichten(args) || !Schutz.IstWirksam())
                    {
                        return Endwert.OhneSchutz;
                    }
                    Seitenbild(typ, seite);
                    return Endwert.Gut;
                case ["anhang", ("eml" or "msg") and var typ, var nummer] when int.TryParse(nummer, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= Rohgrenzen.MaxAnhaenge:
                    if (!Schutz.Einrichten(args) || !Schutz.IstWirksam())
                    {
                        return Endwert.OhneSchutz;
                    }
                    Anhang(typ, n);
                    return Endwert.Gut;
                default:
                    Console.Error.WriteLine("Aufruf nur durch TW-ERP.");
                    return Endwert.FalscherAufruf;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Nur die Art des Fehlers: Meldungen könnten Inhalte der Datei tragen.
            Console.Error.WriteLine(e.GetType().Name);
            return Endwert.InternerFehler;
        }
    }

    public static Rohdokument Lesen(Leseauftrag auftrag, byte[] datei, Erkenner erkenner) => auftrag.Typ switch
    {
        "step" => StepLeser.Lesen(datei),
        "eml" => MimeLeser.Lesen(datei),
        "msg" => MsgLeser.Lesen(datei),
        "pdf" => PdfLeser.Lesen(datei, auftrag, erkenner),
        "png" or "jpeg" when Bildhuelle.AlsPdf(datei) is { } pdf => PdfLeser.Lesen(pdf, auftrag with { MaxSeiten = 1 }, erkenner),
        _ => new(Rohbefund.NichtUnterstuetzt, 0, []),
    };

    /// <summary>Eine Seite als Graustufenbild; ohne Bild nur <see cref="Leserahmen.Ende"/>.</summary>
    private static void Seitenbild(string typ, int nummer)
    {
        using var ein = new BinaryReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var aus = new BinaryWriter(new BufferedStream(Console.OpenStandardOutput(), 64 * 1024), Encoding.UTF8);
        var datei = Empfangen(ein);
        if ((typ == "pdf" ? datei : Bildhuelle.AlsPdf(datei)) is not { } pdf || PdfLeser.Seitenbild(pdf, nummer) is not { } bild)
        {
            aus.Write(Leserahmen.Ende);
            return;
        }
        aus.Write(Leserahmen.Bild);
        aus.Write(bild.Breite);
        aus.Write(bild.Hoehe);
        aus.Write(bild.Punkte);
    }

    /// <summary>Nur die Bytes des Anhangs; er wird hier nicht geöffnet.</summary>
    private static void Anhang(string typ, int nummer)
    {
        using var ein = new BinaryReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var aus = new BinaryWriter(new BufferedStream(Console.OpenStandardOutput(), 64 * 1024), Encoding.UTF8);
        var datei = Empfangen(ein);
        if ((typ == "eml" ? MimeLeser.Anhang(datei, nummer) : MsgLeser.Anhang(datei, nummer)) is not { } inhalt)
        {
            aus.Write(Leserahmen.Ende);
            return;
        }
        aus.Write(Leserahmen.Anhang);
        aus.Write(inhalt.Length);
        aus.Write(inhalt);
    }

    private static byte[] Empfangen(BinaryReader ein)
    {
        var datei = GC.AllocateUninitializedArray<byte>(checked((int)ein.ReadInt64()));
        ein.BaseStream.ReadExactly(datei);
        return datei;
    }

    private static void Antworten(Leseauftrag auftrag)
    {
        using var ein = new BinaryReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var aus = new BinaryWriter(new BufferedStream(Console.OpenStandardOutput(), 64 * 1024), Encoding.UTF8);
        var datei = Empfangen(ein);
        var ergebnis = Lesen(auftrag, datei, (bild, art) =>
        {
            aus.Write(Leserahmen.Bild);
            aus.Write(bild.Breite);
            aus.Write(bild.Hoehe);
            aus.Write(bild.Dpi);
            aus.Write(art);
            aus.Write(bild.Punkte);
            aus.Flush();
            var laenge = ein.ReadInt32();
            return laenge < 0 ? null : Encoding.UTF8.GetString(ein.ReadBytes(laenge));
        });
        var json = JsonSerializer.SerializeToUtf8Bytes(ergebnis, Rohgrenzen.Json);
        aus.Write(Leserahmen.Ende);
        aus.Write(json.Length);
        aus.Write(json);
    }

    private static Leseauftrag? Auftrag(string[] a)
    {
        if (a is not ["--typ", var typ, "--seiten", var seiten, "--erkennung", var erkennung]
            || !int.TryParse(seiten, NumberStyles.None, CultureInfo.InvariantCulture, out var anzahl) || anzahl is < 1 or > 100
            || erkennung is not ("nie" or "auto" or "immer"))
        {
            return null;
        }
        return new(typ, anzahl, erkennung != "nie", erkennung == "immer");
    }
}
