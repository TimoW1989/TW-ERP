using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace TwErp.Betrieb.Plattform;

/// <summary>
/// Liest Auftragsdateien unter Windows. In den Ordner schreibt ein niedriger berechtigtes Konto, gelesen wird als SYSTEM: Deshalb
/// öffnet der Dienst die Datei ausschließend, folgt keiner Umleitung (<c>FILE_FLAG_OPEN_REPARSE_POINT</c>) und prüft am offenen
/// Handle – nicht am Namen –, dass es eine gewöhnliche Datei mit genau einem Verweis ist.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAuftragsablage : IAuftragsablage
{
    private const uint GenericRead = 0x80000000;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;
    private const int FehlerNichtGefunden = 2;
    private const int FehlerFreigabe = 32;

    // FILETIME besteht aus zwei DWORD: ohne Pack = 4 lägen alle Felder nach dem ersten falsch.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Dateiinformation
    {
        public uint Merkmale;
        public long Erstellt;
        public long Gelesen;
        public long Geschrieben;
        public uint Datentraeger;
        public uint GroesseOben;
        public uint GroesseUnten;
        public uint Verweise;
        public uint IndexOben;
        public uint IndexUnten;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle CreateFileW(string name, uint zugriff, uint freigabe, IntPtr sicherheit, uint anlegen, uint merkmale, IntPtr vorlage);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle datei, out Dateiinformation information);

    public byte[]? Lesen(string datei, int maxBytes)
    {
        using var handle = CreateFileW(datei, GenericRead, freigabe: 0, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return Marshal.GetLastPInvokeError() is FehlerFreigabe or FehlerNichtGefunden ? null : throw new BetriebsException("Datei nicht lesbar");
        }
        if (!GetFileInformationByHandle(handle, out var information)
            || ((FileAttributes)information.Merkmale & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0
            || information.Verweise != 1)
        {
            throw new BetriebsException("keine gewöhnliche Datei (Verknüpfung oder Mehrfachverweis)");
        }
        var puffer = new byte[maxBytes + 1];
        var gelesen = RandomAccess.Read(handle, puffer, 0);
        return puffer[..gelesen];
    }
}

/// <summary>Einfache Fassung für Tests und spätere Plattformen: lehnt symbolische Links ab, ohne den Schutz am Handle.</summary>
public sealed class EinfacheAuftragsablage : IAuftragsablage
{
    public byte[]? Lesen(string datei, int maxBytes)
    {
        if (new FileInfo(datei).LinkTarget is not null)
        {
            throw new BetriebsException("keine gewöhnliche Datei (Verknüpfung oder Mehrfachverweis)");
        }
        try
        {
            using var strom = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.None);
            var puffer = new byte[maxBytes + 1];
            return puffer[..strom.ReadAtLeast(puffer, puffer.Length, throwOnEndOfStream: false)];
        }
        catch (IOException)
        {
            return null;
        }
    }
}
