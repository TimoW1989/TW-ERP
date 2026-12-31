using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace TwErp.Auslesen;

/// <summary>
/// Schutz unter macOS, nur für die Entwicklung: Diese Datei wird nur für osx-arm64 übersetzt, und dafür lässt sich kein Paket veröffentlichen (csproj). Der Prozess legt
/// sich eine Sandbox des Systems an (kein Netz, kein Schreiben, Lesen nur im Programm- und Systembereich) und begrenzt Rechenzeit und Speicher. Die Schnittstelle dafür
/// gilt bei Apple als veraltet, und die Speichergrenze überwacht der Prozess selbst; für den Betrieb reicht beides nicht.
/// </summary>
internal static partial class Schutz
{
    /// <param name="mitTexterkennung">Darf das mitgelieferte tesseract starten; es erbt die Sandbox.</param>
    [SupportedOSPlatform("macos")]
    private static bool MacEinrichten(bool mitTexterkennung)
    {
        // system.sb gehört zum System und erlaubt, was jedes Programm zum Laufen braucht (Systembibliotheken, Zufall, /dev/null).
        var profil = $"""
            (version 1)
            (deny default)
            (import "system.sb")
            (allow sysctl-read)
            (allow file-read-metadata)
            (allow file-read* file-map-executable {Unterordner(AppContext.BaseDirectory)} {Unterordner(Laufzeitordner())})
            (allow process-info* (target self))
            (allow signal (target self))
            {(mitTexterkennung ? $"(allow process-fork) (allow process-exec* (literal {Zeichenkette(Pdfium.Beiwerk("tesseract"))}))" : "")}
            """;
        if (sandbox_init(profil, 0, out var fehler) != 0)
        {
            Console.Error.WriteLine(Marshal.PtrToStringUTF8(fehler));
            return false;
        }
        // Ohne RLIMIT_DATA: macOS nimmt keinen Wert an, der unter dem schon Belegten liegt. Das übernimmt der Wächter.
        if (!Grenze(0 /* CPU */, "TWERP_AUSLESEN_SEKUNDEN", 1) || !Setzen(4 /* CORE */, 0))
        {
            return false;
        }
        Speicherwaechter();
        return true;
    }

    /// <summary>macOS setzt keine Speichergrenze durch, deshalb sieht ein eigener Thread nach. Er endet, wenn der Prozess zu tesseract wird: Für die Texterkennung gilt nur die Rechenzeit.</summary>
    private static void Speicherwaechter()
    {
        if (!long.TryParse(Environment.GetEnvironmentVariable("TWERP_AUSLESEN_MEGABYTE"), out var megabyte))
        {
            return;
        }
        var waechter = new Thread(() =>
        {
            while (Environment.WorkingSet < megabyte * 1024 * 1024)
            {
                Thread.Sleep(50);
            }
            SofortBeenden(Endwert.InternerFehler);
        })
        { IsBackground = true, Priority = ThreadPriority.Highest };
        waechter.Start();
    }

    private static string Unterordner(string ordner) => $"(subpath {Zeichenkette(ordner)})";

    /// <summary>Die Sandbox vergleicht mit dem Pfad ohne Verknüpfungen (/tmp heißt dort /private/tmp).</summary>
    private static string Zeichenkette(string pfad)
    {
        var echt = realpath(pfad, 0);
        var text = echt == 0 ? pfad : Marshal.PtrToStringUTF8(echt)!;
        return $"\"{text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }

    /// <summary>Einen Socket anzulegen lässt die Sandbox zu, ihn zu benutzen nicht: Dann heißt der Fehler EPERM, sonst nimmt nur niemand ab.</summary>
    private static bool MacNetzMoeglich()
    {
        var fd = socket(2, 1, 0);
        if (fd < 0)
        {
            return false;
        }
        byte[] ziel = [16, 2, 0, 9, 127, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0];
        var moeglich = connect(fd, ziel, ziel.Length) == 0 || Marshal.GetLastPInvokeError() != 1;
        _ = close(fd);
        return moeglich;
    }

    [LibraryImport("libSystem.dylib", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int sandbox_init(string profil, ulong merkmale, out nint fehler);

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint realpath(string pfad, nint puffer);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int connect(int fd, byte[] ziel, int laenge);

    [LibraryImport("libc", EntryPoint = "_exit")]
    private static partial void SofortBeenden(int endwert);
}
