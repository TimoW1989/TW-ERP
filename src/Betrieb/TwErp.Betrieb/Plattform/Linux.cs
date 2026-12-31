using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace TwErp.Betrieb.Plattform;

/// <summary>Was .NET unter Linux nicht anbietet: Besitzer lesen und setzen, umask, Dateien ohne Umleitung öffnen.</summary>
[SupportedOSPlatform("linux")]
internal static class Linux
{
    /// <summary>Feste Suchpfade statt der des Aufrufers: Das Werkzeug läuft als root und startet Programme nur aus Systemordnern.</summary>
    public const string Suchpfad = "/usr/sbin:/usr/bin:/sbin:/bin";

    public const int FehlerNichtGefunden = 2;
    public const int FehlerBelegt = 11;

    private const int OhneFolgen = 0x100; // AT_SYMLINK_NOFOLLOW
    private const int AmDeskriptor = 0x1000; // AT_EMPTY_PATH
    private const int Grundangaben = 0x7ff; // STATX_BASIC_STATS

    /// <summary>Anfang von <c>struct statx</c>; der Rest wird nur mitreserviert (256 Byte).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Statx
    {
        [FieldOffset(16)] public uint Verweise;
        [FieldOffset(20)] public uint Benutzer;
        [FieldOffset(24)] public uint Gruppe;
        [FieldOffset(28)] public ushort Modus;
        [FieldOffset(40)] public ulong Groesse;
        [FieldOffset(112)] public long Geaendert;
    }

    /// <param name="Modus">Art und Rechte wie in <c>st_mode</c>.</param>
    public readonly record struct Angaben(uint Benutzer, uint Gruppe, int Modus, uint Verweise, long Groesse, DateTimeOffset Geaendert)
    {
        public bool IstDatei => (Modus & 0xF000) == 0x8000;

        public bool IstOrdner => (Modus & 0xF000) == 0x4000;

        public bool IstVerknuepfung => (Modus & 0xF000) == 0xA000;

        public UnixFileMode Rechte => (UnixFileMode)(Modus & 0xFFF);
    }

    [DllImport("libc", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int statx(int ordner, [MarshalAs(UnmanagedType.LPUTF8Str)] string pfad, int merkmale, uint maske, out Statx angaben);

    [DllImport("libc", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int lchown([MarshalAs(UnmanagedType.LPUTF8Str)] string pfad, uint benutzer, uint gruppe);

    [DllImport("libc", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string pfad, int art);

    [DllImport("libc", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int flock(SafeFileHandle datei, int art);

    [DllImport("libc")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint umask(uint maske);

    /// <summary>Neue Dateien und Ordner sind für andere lesbar, aber nie änderbar – gleich, was die Shell des Aufrufers einstellt.</summary>
    public static void RechtevorgabeSetzen() => _ = umask(0b000_010_010);

    /// <summary>Angaben zu einem Pfad, ohne einer Verknüpfung zu folgen; null, wenn es ihn nicht gibt.</summary>
    public static Angaben? Lesen(string pfad)
    {
        if (statx(-100 /* AT_FDCWD */, pfad, OhneFolgen, Grundangaben, out var s) != 0)
        {
            return Marshal.GetLastPInvokeError() == FehlerNichtGefunden ? null : throw Fehler("Rechte lesen", pfad);
        }
        return Aus(s);
    }

    public static Angaben Lesen(SafeFileHandle datei) =>
        statx((int)datei.DangerousGetHandle(), "", AmDeskriptor, Grundangaben, out var s) == 0 ? Aus(s) : throw Fehler("Rechte lesen", "Auftragsdatei");

    private static Angaben Aus(in Statx s) => new(s.Benutzer, s.Gruppe, s.Modus, s.Verweise, (long)s.Groesse, DateTimeOffset.FromUnixTimeSeconds(s.Geaendert));

    public static void BesitzerSetzen(string pfad, uint benutzer, uint gruppe)
    {
        if (lchown(pfad, benutzer, gruppe) != 0)
        {
            throw Fehler("Besitzer setzen", pfad);
        }
    }

    /// <summary>Nur lesend, ohne einer Verknüpfung zu folgen und ohne an einer Pipe hängen zu bleiben.</summary>
    public static SafeFileHandle OhneFolgenOeffnen(string pfad) =>
        new(open(pfad, 0x800 /* O_NONBLOCK */ | 0x20000 /* O_NOFOLLOW */ | 0x80000 /* O_CLOEXEC */), ownsHandle: true);

    /// <summary>Ausschließende Sperre, wie .NET sie für <see cref="FileShare.None"/> setzt; falsch, wenn jemand anders sie hält.</summary>
    public static bool Sperren(SafeFileHandle datei) => flock(datei, 2 /* LOCK_EX */ | 4 /* LOCK_NB */) == 0;

    /// <summary>Nummern eines Systembenutzers aus <c>/etc/passwd</c>; null, wenn es ihn nicht gibt.</summary>
    public static (uint Benutzer, uint Gruppe)? Konto(string name) => KontoAus(File.ReadLines("/etc/passwd"), name);

    internal static (uint Benutzer, uint Gruppe)? KontoAus(IEnumerable<string> passwd, string name)
    {
        foreach (var teile in passwd.Select(z => z.Split(':')))
        {
            if (teile.Length > 3 && teile[0] == name)
            {
                return (uint.Parse(teile[2], CultureInfo.InvariantCulture), uint.Parse(teile[3], CultureInfo.InvariantCulture));
            }
        }
        return null;
    }

    /// <summary>Gehört die Nummer einem Benutzer, den das Werkzeug angelegt hat? Dessen Gruppe trägt dieselbe Bezeichnung.</summary>
    public static bool IstDienstkonto(uint nummer) =>
        Layout.Kennungen.Select(k => Umgebungsprofil.Fuer(k).Dienstkonto).Any(n => Konto(n) is { } k && (k.Benutzer == nummer || k.Gruppe == nummer));

    private static BetriebsException Fehler(string was, string pfad) =>
        new($"{was} fehlgeschlagen: {pfad} ({Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}).");
}
