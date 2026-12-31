using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>
/// Schutz, unter dem der Leseprozess arbeitet. Windows: Der Host startet ihn mit eingeschränktem Zugriffstoken in einem Job; hier wird
/// das Anlauftoken abgelegt und die Wirkung geprüft. Linux: Der Prozess schränkt sich selbst ein (kein Netz, kein Schreiben, Lesen nur im Programm- und Systembereich) und
/// startet sich dann neu, damit die Grenzen für alle Threads gelten, bevor das erste Byte der Datei gelesen ist. macOS: nur im Entwicklungsbuild
/// (SchutzMacos.cs, ENTWICKLUNG_MACOS); in den Builds für Windows und Linux ist nichts davon enthalten.
/// </summary>
internal static partial class Schutz
{
    private const string Kennzeichen = "TWERP_AUSLESEN_GESCHUETZT";

    /// <summary>true, wenn weitergearbeitet werden darf. Auf Linux kehrt der erste Aufruf bei Erfolg nicht zurück.</summary>
    public static bool Einrichten(string[] args)
    {
        if (OperatingSystem.IsWindows())
        {
            // Der erste Thread hat bis hier ein Anlauftoken. Danach geht keine Datei mehr auf, deshalb jetzt alles laden.
            Vorladen();
            return RevertToSelf();
        }
#if ENTWICKLUNG_MACOS
        if (OperatingSystem.IsMacOS())
        {
            if (!MacEinrichten(mitTexterkennung: args is ["selbsttest"]))
            {
                return false;
            }
            Pdfium.FPDF_InitLibrary();
            return true;
        }
#endif
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return false;
        }
        if (Environment.GetEnvironmentVariable(Kennzeichen) == "1")
        {
            Pdfium.FPDF_InitLibrary();
            return true;
        }
        return LinuxEinschraenken() && Neustarten(args);
    }

    /// <summary>Alle verwalteten und nativen Bibliotheken laden, die dieser Prozess je braucht.</summary>
    private static void Vorladen()
    {
        var offen = new Stack<Assembly>([typeof(Schutz).Assembly]);
        var fertig = new List<string>();
        while (offen.TryPop(out var assembly))
        {
            foreach (var name in assembly.GetReferencedAssemblies())
            {
                if (!fertig.Contains(name.Name!))
                {
                    fertig.Add(name.Name!);
                    try
                    {
                        offen.Push(Assembly.Load(name));
                    }
                    catch (IOException)
                    {
                        // Verweis der Laufzeit auf etwas, das nicht ausgeliefert ist
                    }
                }
            }
        }
        NativeLibrary.Load("bcrypt.dll");
        NativeLibrary.Load("ws2_32.dll"); // nur für die Gegenprobe
        Pdfium.FPDF_InitLibrary();
    }

    /// <summary>Linux: Texterkennung unter demselben Schutz an die Stelle dieses Prozesses setzen. Kehrt nur nach einem Fehler zurück.</summary>
    public static void AlsTexterkennung(int art, int dpi)
    {
#if ENTWICKLUNG_MACOS
        if (OperatingSystem.IsMacOS() && MacEinrichten(mitTexterkennung: true) && chdir(Pdfium.Beiwerk("")) == 0)
        {
            _ = execve("./tesseract", ["tesseract", .. Leserahmen.Erkennungsargumente(art, dpi), null], ["OMP_THREAD_LIMIT=1", null]);
        }
#endif
        if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64 && LinuxEinschraenken() && chdir(Pdfium.Beiwerk("")) == 0)
        {
            _ = execve("./tesseract", ["tesseract", .. Leserahmen.Erkennungsargumente(art, dpi), null], ["OMP_THREAD_LIMIT=1", null]);
        }
    }

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int chdir(string pfad);

    /// <summary>Gegenprobe, bevor etwas gelesen wird; dazu gehört, dass sich kein Socket öffnen lässt.</summary>
    public static bool IstWirksam()
    {
        if (OperatingSystem.IsWindows())
        {
            return OpenProcessToken(GetCurrentProcess(), 0x0008 /* TOKEN_QUERY */, out var token)
                && IsTokenRestricted(token) && IsProcessInJob(GetCurrentProcess(), 0, out var imJob) && imJob && !WindowsSocketMoeglich();
        }
#if ENTWICKLUNG_MACOS
        if (OperatingSystem.IsMacOS())
        {
            return !MacNetzMoeglich();
        }
#endif
        return socket(2, 1, 0) < 0;
    }

    /// <summary>
    /// Versucht nach dem Einrichten, was ein übernommener Prozess versuchen würde, und nennt, was gelang. Für Tests und zur Prüfung einer
    /// Installation; gelesen wird höchstens ein Byte der genannten Datei.
    /// </summary>
    public static string Probe(string fremdeDatei, string ordner)
    {
        static bool Gelingt(Action versuch)
        {
            try
            {
                versuch();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }
        var gelungen = new List<string>();
#if ENTWICKLUNG_MACOS
        var netz = MacNetzMoeglich();
#else
        var netz = OperatingSystem.IsWindows() ? WindowsSocketMoeglich() : socket(2, 1, 0) >= 0;
#endif
        if (netz)
        {
            gelungen.Add("socket");
        }
        if (Gelingt(() => File.OpenRead(fremdeDatei).Dispose()))
        {
            gelungen.Add("lesen");
        }
        if (Gelingt(() => File.WriteAllText(Path.Combine(ordner, "schutzprobe.txt"), "x")))
        {
            gelungen.Add("schreiben");
        }
        if (OperatingSystem.IsWindows() && Gelingt(() => System.Diagnostics.Process.Start(Environment.ProcessPath!, "--version").Dispose()))
        {
            gelungen.Add("prozess");
        }
        return gelungen.Count == 0 ? "nichts" : string.Join(',', gelungen);
    }

    private static unsafe bool WindowsSocketMoeglich()
    {
        var angaben = stackalloc byte[512];
        if (WSAStartup(0x202, (nint)angaben) != 0)
        {
            return false;
        }
        return WSASocketW(2, 1, 6, 0, 0, 0) != -1;
    }

    [LibraryImport("ws2_32.dll")]
    private static partial int WSAStartup(ushort fassung, nint angaben);

    [LibraryImport("ws2_32.dll")]
    private static partial nint WSASocketW(int familie, int art, int protokoll, nint angaben, uint gruppe, uint merkmale);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RevertToSelf();

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint prozess, uint zugriff, out nint token);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsTokenRestricted(nint token);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsProcessInJob(nint prozess, nint job, [MarshalAs(UnmanagedType.Bool)] out bool ergebnis);

    // --- Linux: Landlock (Dateien, TCP), seccomp (Sockets, Eingriffe in andere Prozesse), Ressourcengrenzen ---

    private const int LandlockErstellen = 444, LandlockRegel = 445, LandlockAnwenden = 446;
    private const ulong DateiAusfuehren = 1 << 0, DateiSchreiben = 1 << 1, DateiLesen = 1 << 2, OrdnerLesen = 1 << 3;

    [SupportedOSPlatform("linux")]
    private static unsafe bool LinuxEinschraenken()
    {
        var fassung = syscall(LandlockErstellen, 0, 0, 1 /* LANDLOCK_CREATE_RULESET_VERSION */);
        if (fassung < 1 || prctl(38 /* PR_SET_NO_NEW_PRIVS */, 1, 0, 0, 0) != 0)
        {
            return false;
        }
        // Alle Dateirechte, die der Kern kennt, sind verboten, soweit unten nicht erlaubt; ab Fassung 4 auch TCP.
        var alle = fassung switch { 1 => (1UL << 13) - 1, 2 => (1UL << 14) - 1, < 5 => (1UL << 15) - 1, _ => (1UL << 16) - 1 };
        var merkmale = stackalloc ulong[3];
        merkmale[0] = alle;
        merkmale[1] = fassung >= 4 ? 3UL : 0;
        merkmale[2] = fassung >= 6 ? 3UL : 0;
        var laenge = fassung switch { < 4 => 8, < 6 => 16, _ => 24 };
        var regeln = (int)syscall(LandlockErstellen, (nint)merkmale, laenge, 0);
        if (regeln < 0)
        {
            return false;
        }
        const ulong ordner = DateiAusfuehren | DateiLesen | OrdnerLesen;
        string[] lesbar = [AppContext.BaseDirectory, Laufzeitordner(), "/usr", "/lib", "/lib64", "/proc", "/sys"];
        foreach (var pfad in lesbar)
        {
            Erlauben(regeln, pfad, ordner);
        }
        foreach (var pfad in (string[])["/etc/ld.so.cache", "/etc/localtime", "/dev/urandom", "/dev/random", "/dev/zero"])
        {
            Erlauben(regeln, pfad, DateiLesen);
        }
        Erlauben(regeln, "/dev/null", DateiLesen | DateiSchreiben);
        return syscall(LandlockAnwenden, regeln, 0, 0) == 0 && OhneSockets() && Grenzen();
    }

    /// <summary>Wurzel der .NET-Laufzeit; im ausgelieferten Paket der Programmordner selbst.</summary>
    private static string Laufzeitordner()
    {
        var ordner = RuntimeEnvironment.GetRuntimeDirectory().TrimEnd('/');
        return ordner.Contains("/shared/", StringComparison.Ordinal) ? ordner[..ordner.IndexOf("/shared/", StringComparison.Ordinal)] : ordner;
    }

    private static unsafe void Erlauben(int regeln, string pfad, ulong rechte)
    {
        var fd = open(pfad, 0x200000 | 0x80000 /* O_PATH | O_CLOEXEC */);
        if (fd < 0)
        {
            return; // gibt es hier nicht, bleibt also verboten
        }
        var regel = stackalloc byte[12];
        BinaryPrimitives.WriteUInt64LittleEndian(new(regel, 8), rechte);
        BinaryPrimitives.WriteInt32LittleEndian(new(regel + 8, 4), fd);
        _ = syscall4(LandlockRegel, regeln, 1 /* PATH_BENEATH */, (nint)regel, 0);
        _ = close(fd);
    }

    /// <summary>seccomp-Filter: keine Sockets jeder Art, kein Zugriff auf andere Prozesse, kein io_uring (umginge den Filter).</summary>
    private static unsafe bool OhneSockets()
    {
        int[] verboten = [41 /* socket */, 42 /* connect */, 62 /* kill */, 101 /* ptrace */, 310, 311 /* process_vm_* */, 321 /* bpf */, 323 /* userfaultfd */, 425 /* io_uring_setup */];
        const uint erlaubt = 0x7fff0000, abgelehnt = 0x00050000 | 1 /* EPERM */, beenden = 0x80000000;
        var befehle = new List<(ushort Code, byte Ja, byte Nein, uint K)>
        {
            (0x20, 0, 0, 4), // Architektur laden
            (0x15, 1, 0, 0xC000003E),
            (0x06, 0, 0, beenden),
            (0x20, 0, 0, 0), // Nummer des Systemaufrufs
            (0x35, (byte)(verboten.Length + 1), 0, 0x40000000), // x32-Aufrufe
        };
        for (var i = 0; i < verboten.Length; i++)
        {
            befehle.Add((0x15, (byte)(verboten.Length - i), 0, (uint)verboten[i]));
        }
        befehle.Add((0x06, 0, 0, erlaubt));
        befehle.Add((0x06, 0, 0, abgelehnt));

        var filter = stackalloc byte[8 * befehle.Count];
        for (var i = 0; i < befehle.Count; i++)
        {
            var ziel = new Span<byte>(filter + (8 * i), 8);
            BinaryPrimitives.WriteUInt16LittleEndian(ziel, befehle[i].Code);
            ziel[2] = befehle[i].Ja;
            ziel[3] = befehle[i].Nein;
            BinaryPrimitives.WriteUInt32LittleEndian(ziel[4..], befehle[i].K);
        }
        var programm = stackalloc nint[2];
        programm[0] = befehle.Count; // unsigned short, danach Füllbytes
        programm[1] = (nint)filter;
        return prctl(22 /* PR_SET_SECCOMP */, 2 /* FILTER */, (nint)programm, 0, 0) == 0;
    }

    /// <summary>Rechenzeit, Speicher und kein Speicherabzug; die Werte gibt der Host in der Umgebung vor.</summary>
    private static bool Grenzen() =>
        Grenze(0 /* CPU */, "TWERP_AUSLESEN_SEKUNDEN", 1) && Grenze(2 /* DATA */, "TWERP_AUSLESEN_MEGABYTE", 1024 * 1024) && Setzen(4 /* CORE */, 0);

    private static bool Grenze(int art, string name, ulong faktor) =>
        !ulong.TryParse(Environment.GetEnvironmentVariable(name), out var wert) || Setzen(art, wert * faktor);

    private static unsafe bool Setzen(int art, ulong wert)
    {
        var grenze = stackalloc ulong[2] { wert, wert };
        return setrlimit(art, (nint)grenze) == 0;
    }

    private static bool Neustarten(string[] args)
    {
        var umgebung = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().Select(e => $"{e.Key}={e.Value}").Append(Kennzeichen + "=1");
        _ = execve(Environment.ProcessPath!, [Environment.ProcessPath!, .. args, null], [.. umgebung, null]);
        return false; // nur nach einem Fehler
    }

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint syscall(nint nummer, nint a, nint b, nint c);

    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static partial nint syscall4(nint nummer, nint a, nint b, nint c, nint d);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int prctl(int art, nint a, nint b, nint c, nint d);

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int open(string pfad, int art);

    [LibraryImport("libc")]
    private static partial int close(int fd);

    [LibraryImport("libc")]
    private static partial int socket(int familie, int art, int protokoll);

    [LibraryImport("libc")]
    private static partial int setrlimit(int art, nint grenze);

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int execve(string pfad, string?[] argumente, string?[] umgebung);
}
