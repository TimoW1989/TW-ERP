using System.ComponentModel;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TwErp.Dms.Auslesen;

/// <summary>
/// Windows: Prozess mit eingeschränktem Zugriffstoken in einem Job.
/// <list type="bullet">
/// <item>Das Konto des Dienstes gilt im Prozess nur noch für Verbote: Was nur dem Dienst offensteht (Konfiguration mit Verbindungsdaten), bleibt
/// zu. Schreiben geht nirgends (Integrität „niedrig“).</item>
/// <item>Der Leseprozess (<c>nachladen: false</c>) öffnet nach dem Anlauf gar keine Dateien und keine Sockets mehr.</item>
/// <item>Job: Speicher (beendet wird schon bei sieben Achteln), Rechenzeit, ein einziger Prozess; endet der Host, endet auch er.</item>
/// </list>
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsProzess : GeschuetzterProzess
{
    private readonly AnonymousPipeServerStream _eingabe = new(PipeDirection.Out, HandleInheritability.Inheritable, 64 * 1024);
    private readonly AnonymousPipeServerStream _ausgabe = new(PipeDirection.In, HandleInheritability.Inheritable, 64 * 1024);
    private readonly SafeFileHandle _job;
    private readonly SafeProcessHandle _prozess;
    private readonly nuint _speichergrenze;
    private readonly Timer _waechter;

    public WindowsProzess(string programm, IReadOnlyList<string> argumente, Prozessgrenzen grenzen, bool nachladen)
    {
        try
        {
            _job = Job(grenzen);
            using var token = Zugriffstoken(nachladen ? Tokenart.Nachladend : Tokenart.Verschlossen);
            using var anlauf = nachladen ? null : Zugriffstoken(Tokenart.Anlauf);
            _prozess = Starten(programm, argumente, grenzen, token, anlauf);
        }
        catch
        {
            _job?.Dispose();
            _eingabe.Dispose();
            _ausgabe.Dispose();
            throw;
        }
        _eingabe.DisposeLocalCopyOfClientHandle();
        _ausgabe.DisposeLocalCopyOfClientHandle();
        _speichergrenze = (nuint)grenzen.Megabyte * 1024 * 1024 / 8 * 7;
        _waechter = new(_ => SpeicherPruefen(), null, Pruefabstand, Pruefabstand);
    }

    private static TimeSpan Pruefabstand => TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Beendet den Prozess kurz vor der harten Speichergrenze des Jobs. Erreicht er sie, kann Windows seinen Stapel nicht mehr vergrößern, öffnet beim
    /// angemeldeten Benutzer ein Fenster („Eine neue Schutzseite für den Stapel …“, SetErrorMode verhindert es nicht), und der Prozess hängt bis zur Frist.
    /// </summary>
    private unsafe void SpeicherPruefen()
    {
        try
        {
            Jobgrenzen stand;
            if (QueryInformationJobObject(_job, 9 /* JobObjectExtendedLimitInformation */, (nint)(&stand), (uint)sizeof(Jobgrenzen), 0) && stand.SpitzeJob >= _speichergrenze)
            {
                Beenden();
            }
        }
        catch (ObjectDisposedException)
        {
            // Das Lesen ist gerade fertig geworden.
        }
    }

    public override Stream Eingabe => _eingabe;

    public override Stream Ausgabe => _ausgabe;

    public override void Beenden() => TerminateJobObject(_job, 1);

    public override int? Endwert(TimeSpan hoechstens) =>
        WaitForSingleObject(_prozess, (uint)hoechstens.TotalMilliseconds) == 0 && GetExitCodeProcess(_prozess, out var wert) ? wert : null;

    public override void Dispose()
    {
        _waechter.Dispose();
        Beenden();
        _prozess.Dispose();
        _job.Dispose();
        _eingabe.Dispose();
        _ausgabe.Dispose();
    }

    private static T Pruefen<T>(T ergebnis, string schritt)
    {
        var fehler = Marshal.GetLastPInvokeError();
        return ergebnis is false or SafeHandle { IsInvalid: true } ? throw new Win32Exception(fehler, $"Leseprozess: {schritt} fehlgeschlagen ({fehler}).") : ergebnis;
    }

    // --- Zugriffstoken ---

    private enum Tokenart
    {
        /// <summary>Nur „Benutzer“ und die eigene Sitzung, keine Vorrechte: Der Prozess öffnet weder Dateien noch Geräte, auch keine Sockets.</summary>
        Verschlossen,

        /// <summary>
        /// Nur für den ersten Thread bis zum Beginn von Main: mit „Jeder“, damit Windows Bibliotheken und Zufallsgenerator laden kann. Der
        /// Prozess legt es ab, bevor er etwas liest (Schutz.Einrichten), und prüft danach, dass kein Socket mehr aufgeht.
        /// </summary>
        Anlauf,

        /// <summary>
        /// Für die Texterkennung, die ihre Sprachdaten selbst öffnet: lesen, was allen Benutzern offensteht, schreiben nichts. Sie bekommt nie
        /// die fremde Datei, nur gerechnete Bildpunkte.
        /// </summary>
        Nachladend,
    }

    private static unsafe SafeAccessTokenHandle Zugriffstoken(Tokenart art)
    {
        using var ich = WindowsIdentity.GetCurrent(TokenAccessLevels.Query | TokenAccessLevels.Duplicate | TokenAccessLevels.AssignPrimary | TokenAccessLevels.AdjustDefault);
        var benutzer = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        var eingeschraenkt = new SecurityIdentifier(WellKnownSidType.RestrictedCodeSid, null);
        var jeder = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
        var gruppen = ich.Groups!.Cast<SecurityIdentifier>().ToList();
        // Die Anmeldesitzung blendet WindowsIdentity aus; sie wird gebraucht, damit der Prozess seine eigenen Objekte öffnen darf.
        var sitzung = Anmeldesitzung(ich.AccessToken);

        // Alles außer „Benutzer“, „Jeder“, „Authentifizierte Benutzer“ und der Sitzung zählt nur noch für Verbote, auch das Konto selbst.
        SecurityIdentifier[] behalten = [benutzer, jeder, new(WellKnownSidType.AuthenticatedUserSid, null), sitzung];
        var abgeschaltet = gruppen.Append(ich.User!).Where(s => !behalten.Contains(s) && !s.Value.StartsWith("S-1-16-", StringComparison.Ordinal)).Distinct().ToList();

        using var halter = new Sidhalter();
        var aus = halter.Liste(abgeschaltet);
        var nur = halter.Liste(art switch
        {
            Tokenart.Verschlossen => [benutzer, sitzung],
            Tokenart.Anlauf => [benutzer, sitzung, eingeschraenkt, jeder],
            _ => [benutzer, sitzung, eingeschraenkt],
        });
        // Alle Vorrechte weg, im verschlossenen Prozess auch das übliche „Durchlaufen von Ordnern“ (23): Mit ihm ließe sich das Netzgerät
        // trotz fehlender Rechte öffnen.
        var vorrechte = Enumerable.Range(2, 35).Where(n => n != 23 || art == Tokenart.Verschlossen).Select(n => new Vorrecht { Nummer = (uint)n }).ToArray();
        Pruefen(CreateRestrictedToken(ich.AccessToken, 0, (uint)aus.Length, aus, (uint)vorrechte.Length, vorrechte, (uint)nur.Length, nur, out var token), "Zugriffstoken");

        var niedrig = new SidUndMerkmale { Sid = halter.Zeiger(new SecurityIdentifier("S-1-16-4096")), Merkmale = 0x20 /* SE_GROUP_INTEGRITY */ };
        Pruefen(SetTokenInformation(token, 25 /* TokenIntegrityLevel */, (nint)(&niedrig), (uint)sizeof(SidUndMerkmale)), "Integrität");

        // Neue Objekte des Prozesses gehören seiner Sitzung; das abgeschaltete Konto käme sonst nicht einmal an die eigenen Threads.
        var liste = new RawAcl(2, 2);
        liste.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x10000000, sitzung, false, null));
        liste.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x10000000, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), false, null));
        var bytes = new byte[liste.BinaryLength];
        liste.GetBinaryForm(bytes, 0);
        fixed (byte* zeiger = bytes)
        {
            var vorgabe = (nint)zeiger;
            Pruefen(SetTokenInformation(token, 6 /* TokenDefaultDacl */, (nint)(&vorgabe), (uint)sizeof(nint)), "Vorgaberechte");
        }
        if (art != Tokenart.Anlauf)
        {
            return token;
        }
        using (token)
        {
            Pruefen(DuplicateTokenEx(token, 0x2000000 /* MAXIMUM_ALLOWED */, 0, 2 /* SecurityImpersonation */, 2 /* TokenImpersonation */, out var kopie), "Anlauftoken");
            return kopie;
        }
    }

    private static unsafe SecurityIdentifier Anmeldesitzung(SafeAccessTokenHandle token)
    {
        const int anmeldesitzung = 28; // TokenLogonSid
        _ = GetTokenInformation(token, anmeldesitzung, 0, 0, out var laenge);
        var puffer = stackalloc byte[(int)laenge];
        Pruefen(GetTokenInformation(token, anmeldesitzung, (nint)puffer, laenge, out _), "Anmeldesitzung");
        // TOKEN_GROUPS: Anzahl, dann ausgerichtet der erste Eintrag.
        return new(((SidUndMerkmale*)(puffer + sizeof(nint)))->Sid);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SidUndMerkmale
    {
        public nint Sid;
        public uint Merkmale;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Vorrecht
    {
        public uint Nummer;
        public int NummerOben;
        public uint Merkmale;
    }

    private sealed class Sidhalter : IDisposable
    {
        private readonly List<GCHandle> _halte = [];

        public nint Zeiger(SecurityIdentifier sid)
        {
            var bytes = new byte[sid.BinaryLength];
            sid.GetBinaryForm(bytes, 0);
            _halte.Add(GCHandle.Alloc(bytes, GCHandleType.Pinned));
            return _halte[^1].AddrOfPinnedObject();
        }

        public SidUndMerkmale[] Liste(IEnumerable<SecurityIdentifier> sids) => [.. sids.Select(s => new SidUndMerkmale { Sid = Zeiger(s) })];

        public void Dispose() => _halte.ForEach(h => h.Free());
    }

    // --- Job ---

    private static unsafe SafeFileHandle Job(Prozessgrenzen grenzen)
    {
        var job = Pruefen(CreateJobObject(0, 0), "Job");
        var bytes = (nuint)grenzen.Megabyte * 1024 * 1024;
        var angaben = new Jobgrenzen
        {
            // Rechenzeit je Job, Zahl der Prozesse, Speicher je Job, kein Fehlerfenster, Ende mit dem Host
            Merkmale = 0x4 | 0x8 | 0x200 | 0x400 | 0x2000,
            RechenzeitJob = grenzen.Dauer.Ticks * 2,
            Prozesse = 1,
            SpeicherJob = bytes,
        };
        Pruefen(SetInformationJobObject(job, 9 /* JobObjectExtendedLimitInformation */, (nint)(&angaben), (uint)sizeof(Jobgrenzen)), "Jobgrenzen");
        var oberflaeche = 0xFFu; // keine Zwischenablage, keine fremden Fenster, kein Abmelden …
        Pruefen(SetInformationJobObject(job, 4 /* JobObjectBasicUIRestrictions */, (nint)(&oberflaeche), sizeof(uint)), "Jobgrenzen");
        return job;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Jobgrenzen
    {
        public long RechenzeitProzess;
        public long RechenzeitJob;
        public uint Merkmale;
        public nuint ArbeitsspeicherMin;
        public nuint ArbeitsspeicherMax;
        public uint Prozesse;
        public nuint Kerne;
        public uint Vorrang;
        public uint Planung;
        public ulong Lesen, Schreiben, Sonstige, LesenBytes, SchreibenBytes, SonstigeBytes;
        public nuint SpeicherProzess;
        public nuint SpeicherJob;
        public nuint SpitzeProzess;
        public nuint SpitzeJob;
    }

    // --- Start ---

    private unsafe SafeProcessHandle Starten(string programm, IReadOnlyList<string> argumente, Prozessgrenzen grenzen, SafeAccessTokenHandle token, SafeAccessTokenHandle? anlauf)
    {
        var (ein, aus) = (_eingabe.ClientSafePipeHandle.DangerousGetHandle(), _ausgabe.ClientSafePipeHandle.DangerousGetHandle());
        nuint groesse = 0;
        _ = InitializeProcThreadAttributeList(0, 2, 0, ref groesse);
        var merkmale = Marshal.AllocHGlobal((nint)groesse);
        try
        {
            Pruefen(InitializeProcThreadAttributeList(merkmale, 2, 0, ref groesse), "Startangaben");
            // Nur diese zwei Verbindungen erbt der Prozess, und er steckt vom ersten Augenblick an im Job.
            var verbindungen = stackalloc nint[2] { ein, aus };
            var job = _job.DangerousGetHandle();
            Pruefen(UpdateProcThreadAttribute(merkmale, 0, 0x20002 /* HANDLE_LIST */, (nint)verbindungen, (nuint)(2 * sizeof(nint)), 0, 0), "Startangaben");
            Pruefen(UpdateProcThreadAttribute(merkmale, 0, 0x2000D /* JOB_LIST */, (nint)(&job), (nuint)sizeof(nint), 0, 0), "Startangaben");
            var start = new Startangaben
            {
                Groesse = (uint)sizeof(Startangaben),
                Merkmale = 0x100, // Ein- und Ausgabe vorgegeben; Fehlerausgabe gibt es nicht
                Eingabe = ein,
                Ausgabe = aus,
                Liste = merkmale,
            };
            var befehl = new StringBuilder().Append('"').Append(programm).Append('"');
            foreach (var a in argumente)
            {
                befehl.Append(' ').Append(a); // feste Wörter und Zahlen, siehe Leseprozess
            }
            var umgebung = string.Concat(Umgebung(grenzen).OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Key}={e.Value}\0"))) + "\0";
            fixed (char* befehlszeile = befehl.Append('\0').ToString().ToCharArray())
            fixed (char* block = umgebung)
            {
                // Angehalten, ohne Konsole, eigene Umgebung (Unicode), erweiterte Startangaben
                Pruefen(CreateProcessAsUser(token, programm, (nint)befehlszeile, 0, 0, true, 0x4 | 0x8 | 0x400 | 0x80000, (nint)block, Path.GetDirectoryName(programm)!, in start, out var info), "Start");
                var prozess = new SafeProcessHandle(info.Prozess, ownsHandle: true);
                try
                {
                    if (anlauf is not null)
                    {
                        Pruefen(SetThreadToken(in info.Thread, anlauf), "Anlauftoken");
                    }
                    Pruefen(ResumeThread(info.Thread) != uint.MaxValue, "Anlauf");
                    return prozess;
                }
                catch
                {
                    TerminateJobObject(_job, 1);
                    prozess.Dispose();
                    throw;
                }
                finally
                {
                    CloseHandle(info.Thread);
                }
            }
        }
        finally
        {
            DeleteProcThreadAttributeList(merkmale);
            Marshal.FreeHGlobal(merkmale);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Startangaben
    {
        public uint Groesse;
        public nint Reserviert, Arbeitsflaeche, Titel;
        public uint X, Y, Breite, Hoehe, Spalten, Zeilen, Farbe;
        public uint Merkmale;
        public ushort Anzeige, Reserviert2Laenge;
        public nint Reserviert2;
        public nint Eingabe, Ausgabe, Fehler;
        public nint Liste;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Prozessangaben
    {
        public nint Prozess, Thread;
        public uint ProzessId, ThreadId;
    }

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateRestrictedToken(SafeAccessTokenHandle vorhanden, uint merkmale, uint anzahlAus, [In] SidUndMerkmale[] aus, uint anzahlVorrechte, [In] Vorrecht[] vorrechte,
        uint anzahlNur, [In] SidUndMerkmale[] nur, out SafeAccessTokenHandle neu);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetTokenInformation(SafeAccessTokenHandle token, int art, nint wert, uint laenge);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(SafeAccessTokenHandle token, int art, nint wert, uint laenge, out uint benoetigt);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateTokenEx(SafeAccessTokenHandle token, uint zugriff, nint rechte, int stufe, int art, out SafeAccessTokenHandle neu);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadToken(in nint thread, SafeAccessTokenHandle token);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial uint ResumeThread(nint thread);

    [LibraryImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcessAsUser(SafeAccessTokenHandle token, string programm, nint befehl, nint prozessrechte, nint threadrechte, [MarshalAs(UnmanagedType.Bool)] bool erben,
        uint merkmale, nint umgebung, string ordner, in Startangaben start, out Prozessangaben angaben);

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static partial SafeFileHandle CreateJobObject(nint rechte, nint name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(SafeFileHandle job, int art, nint wert, uint laenge);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryInformationJobObject(SafeFileHandle job, int art, nint wert, uint laenge, nint rueckgabe);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateJobObject(SafeFileHandle job, uint endwert);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InitializeProcThreadAttributeList(nint liste, int anzahl, uint merkmale, ref nuint groesse);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateProcThreadAttribute(nint liste, uint merkmale, nuint art, nint wert, nuint groesse, nint vorher, nint rueckgabe);

    [LibraryImport("kernel32.dll")]
    private static partial void DeleteProcThreadAttributeList(nint liste);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(SafeProcessHandle handle, uint millisekunden);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(SafeProcessHandle prozess, out int endwert);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
