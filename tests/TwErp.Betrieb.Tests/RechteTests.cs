using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using TwErp.Betrieb.Plattform;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb.Tests;

/// <summary>Nur unter Windows (Dateirechte, Verknüpfungen); braucht keine Administratorrechte.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Dateirechte und Verknüpfungen dieser Art gibt es nur unter Windows.";
        }
    }
}

/// <summary>
/// Echte Dateirechte in einem Temp-Ordner. Das eigene Konto spielt je nach Test den Administrator (vertraut) oder den Host.
/// Dienstkonten, SYSTEM und die Verwaltergruppe selbst sind so nicht prüfbar.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RechteTests : IDisposable
{
    private static readonly SecurityIdentifier Jeder = new(WellKnownSidType.AuthenticatedUserSid, null);
    private static readonly SecurityIdentifier Ich = WindowsIdentity.GetCurrent().User!;

    private readonly string _wurzel = Directory.CreateTempSubdirectory("twerp-rechte-").FullName;

    public void Dispose()
    {
        Oeffnen(_wurzel);
        Directory.Delete(_wurzel, recursive: true);
    }

    private static void Oeffnen(string ordner)
    {
        var offen = new DirectorySecurity();
        offen.SetAccessRuleProtection(true, false);
        offen.AddAccessRule(Regel(Ich, FileSystemRights.FullControl));
        new DirectoryInfo(ordner).SetAccessControl(offen);
        foreach (var unter in Directory.EnumerateDirectories(ordner).Where(d => !File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint)))
        {
            Oeffnen(unter);
        }
    }

    private static FileSystemAccessRule Regel(SecurityIdentifier sid, FileSystemRights rechte) =>
        new(sid, rechte, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow);

    private static void Hinzufuegen(string ordner, SecurityIdentifier sid, FileSystemRights rechte)
    {
        var info = new DirectoryInfo(ordner);
        var sicherheit = info.GetAccessControl(AccessControlSections.Access);
        sicherheit.AddAccessRule(Regel(sid, rechte));
        info.SetAccessControl(sicherheit);
    }

    private string Unter(params string[] teile)
    {
        var pfad = Path.Combine([_wurzel, .. teile]);
        Directory.CreateDirectory(pfad);
        return pfad;
    }

    [WindowsFact]
    public async Task Offene_Installation_wird_erkannt_und_abgesichert()
    {
        var rechte = new WindowsRechte(Ich) { NurInnerhalbDerWurzel = true };
        // Wie unter C:\ geerbt: jeder angemeldete Benutzer darf ändern.
        Hinzufuegen(_wurzel, Jeder, FileSystemRights.Modify);
        var release = Unter("releases", "2026.12.1");
        await File.WriteAllTextAsync(Path.Combine(release, "TwErp.Host.exe"), "x");
        Assert.Contains("beschreibbar", rechte.UnsichereStelle(release, _wurzel, mitInhalt: true), StringComparison.Ordinal);

        Assert.True(await rechte.WurzelAbsichernAsync(_wurzel));

        Assert.Null(rechte.UnsichereStelle(release, _wurzel, mitInhalt: true));
        Assert.False(await rechte.WurzelAbsichernAsync(_wurzel)); // unverändert
    }

    [WindowsFact]
    public async Task Eigene_Rechte_und_Besitzer_im_Programmordner_werden_zurueckgesetzt()
    {
        var rechte = new WindowsRechte(Ich) { NurInnerhalbDerWurzel = true };
        await rechte.WurzelAbsichernAsync(_wurzel);
        var release = Unter("releases", "2026.12.1");
        var unter = Unter("releases", "2026.12.1", "de");
        await File.WriteAllTextAsync(Path.Combine(unter, "x.dll"), "x");
        Hinzufuegen(unter, Jeder, FileSystemRights.WriteData);
        Assert.Contains("de ist für", rechte.UnsichereStelle(release, _wurzel, mitInhalt: true), StringComparison.Ordinal);
        Assert.Null(rechte.UnsichereStelle(release, _wurzel, mitInhalt: false));

        await rechte.ProgrammordnerAbsichernAsync(release);

        Assert.Null(rechte.UnsichereStelle(release, _wurzel, mitInhalt: true));
        // Ohne Vertrauen in das eigene Konto fällt der Besitzer auf.
        Assert.Contains("gehört keinem Administrator", new WindowsRechte { NurInnerhalbDerWurzel = true }.UnsichereStelle(release, _wurzel, mitInhalt: false), StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task Verknuepfungen_in_Programmordnern_werden_abgelehnt()
    {
        var rechte = new WindowsRechte(Ich) { NurInnerhalbDerWurzel = true };
        var fremd = Unter("fremd");
        var release = Unter("releases", "2026.12.1");
        new Verknuepfung(new Prozess()).Setzen(Path.Combine(release, "de"), fremd);
        await rechte.WurzelAbsichernAsync(_wurzel);

        Assert.Contains("Verknüpfung", rechte.UnsichereStelle(release, _wurzel, mitInhalt: true), StringComparison.Ordinal);
        await Assert.ThrowsAsync<BetriebsException>(() => rechte.ProgrammordnerAbsichernAsync(release));
        await Assert.ThrowsAsync<BetriebsException>(() => rechte.SchuetzenAsync(Path.Combine(release, "de")));
        new Verknuepfung(new Prozess()).Entfernen(Path.Combine(release, "de"));
    }

    [WindowsFact]
    public async Task Geschuetzter_Ordner_behaelt_nur_Dienstkonten()
    {
        var rechte = new WindowsRechte(Ich) { NurInnerhalbDerWurzel = true };
        var konfig = Unter("konfig");
        var dienstkonto = new SecurityIdentifier("S-1-5-80-1-2-3-4-5");
        Hinzufuegen(konfig, Jeder, FileSystemRights.Read);
        Hinzufuegen(konfig, dienstkonto, FileSystemRights.ReadAndExecute);

        await rechte.SchuetzenAsync(konfig);

        var konten = new DirectoryInfo(konfig).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(r => r.IdentityReference).ToList();
        Assert.Contains(dienstkonto, konten);
        Assert.DoesNotContain(Jeder, konten);
        Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), konten);
    }

    /// <summary>Das eigene Konto als Host: anlegen ja, sonst nichts – auch nicht als Besitzer der eigenen Datei.</summary>
    [WindowsFact]
    public void Im_Auftragsordner_darf_der_Host_nur_neue_Dateien_anlegen()
    {
        var ordner = Unter("auftraege");
        var fremd = Unter("fremd");
        var rechte = new DirectorySecurity();
        rechte.SetAccessRuleProtection(true, false);
        foreach (var regel in WindowsRechte.Auftragsrechte(Ich))
        {
            rechte.AddAccessRule(regel);
        }
        new DirectoryInfo(ordner).SetAccessControl(rechte);
        var datei = Path.Combine(ordner, Guid.NewGuid().ToString("N") + ".json");

        using (var strom = new FileStream(datei, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            strom.Write("{}"u8);
        }

        Assert.Throws<UnauthorizedAccessException>(() => File.ReadAllText(datei));
        Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFiles(ordner));
        Assert.Throws<UnauthorizedAccessException>(() => File.Delete(datei));
        Assert.Throws<UnauthorizedAccessException>(() => Directory.CreateDirectory(Path.Combine(ordner, "unter")));
        var mehr = new FileSecurity();
        mehr.AddAccessRule(new FileSystemAccessRule(Ich, FileSystemRights.FullControl, AccessControlType.Allow));
        Assert.Throws<UnauthorizedAccessException>(() => new FileInfo(datei).SetAccessControl(mehr));
        // Ohne Unterordner gibt es auch keine Ordnerverknüpfung.
        Assert.ThrowsAny<Exception>(() => new Verknuepfung(new Prozess()).Setzen(Path.Combine(ordner, "link"), fremd));
        Assert.True(File.Exists(datei));
    }

    [WindowsFact]
    public void Auftragsablage_liest_hoechstens_die_Grenze_und_nur_gewoehnliche_Dateien()
    {
        var ablage = new WindowsAuftragsablage();
        var datei = Path.Combine(_wurzel, "a.json");
        File.WriteAllBytes(datei, new byte[Auftragsformat.MaxBytes * 4]);
        Assert.Equal(Auftragsformat.MaxBytes + 1, ablage.Lesen(datei, Auftragsformat.MaxBytes)!.Length);
        File.WriteAllText(datei, "abc");
        Assert.Equal("abc"u8.ToArray(), ablage.Lesen(datei, Auftragsformat.MaxBytes));
        using (File.OpenWrite(datei))
        {
            Assert.Null(ablage.Lesen(datei, Auftragsformat.MaxBytes));
        }
        Assert.Null(ablage.Lesen(Path.Combine(_wurzel, "fehlt.json"), 10));
        Assert.Throws<BetriebsException>(() => ablage.Lesen(Unter("ordner"), 10));
    }

    /// <summary>Der Standardort der PostgreSQL-Programme muss der Prüfung standhalten, sonst liefe nie ein Update.</summary>
    [WindowsFact]
    public void Programme_unter_Program_Files_gelten_als_sicher()
    {
        var programm = Path.Combine(Postgres.StandardBin, "pg_restore.exe");
        if (File.Exists(programm))
        {
            Assert.Null(new WindowsRechte().UnsichereStelle(programm, null, mitInhalt: false));
        }
        Assert.Null(new WindowsRechte().UnsichereStelle(Path.Combine(Environment.SystemDirectory, "sc.exe"), null, mitInhalt: false));
    }
}
