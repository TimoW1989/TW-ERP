using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace TwErp.Betrieb.Plattform;

/// <summary>
/// Dateirechte unter Windows mit SIDs statt Namen (sprachunabhängig). Gesetzt wird immer die vollständige Liste ohne Vererbung
/// von oben, damit ein erneuter Aufruf auch nachträglich erweiterte Rechte zurücknimmt.
/// </summary>
/// <param name="zusaetzlichVertraut">Nur für Tests ohne Administratorrechte: Konto, das wie ein Administrator gilt.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsRechte(SecurityIdentifier? zusaetzlichVertraut = null) : IRechte
{
    private const InheritanceFlags Vererbt = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    /// <summary>Rechte, mit denen sich Inhalt, Rechte oder Besitzer ändern lassen (einschließlich GENERIC_WRITE und GENERIC_ALL).</summary>
    private const FileSystemRights Schreibrechte =
        FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.WriteExtendedAttributes | FileSystemRights.WriteAttributes | Austauschrechte
        | (FileSystemRights)0x50000000;

    /// <summary>Rechte, mit denen sich ein Unterordner umbenennen oder ersetzen lässt.</summary>
    private const FileSystemRights Austauschrechte =
        FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    private static readonly SecurityIdentifier Administratoren = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Netzwerkdienst = new(WellKnownSidType.NetworkServiceSid, null);
    private static readonly SecurityIdentifier Benutzer = new(WellKnownSidType.BuiltinUsersSid, null);

    /// <summary>OWNER RIGHTS: begrenzt, was der Ersteller einer Datei von sich aus darf (sonst immer Rechte ändern).</summary>
    private static readonly SecurityIdentifier Besitzerrechte = new("S-1-3-4");

    private static readonly SecurityIdentifier TrustedInstaller = new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

    /// <summary>Besitzer der abgesicherten Ordner; im Test das eigene Konto, weil nur Administratoren „Administratoren“ eintragen dürfen.</summary>
    private readonly SecurityIdentifier _besitzer = zusaetzlichVertraut ?? Administratoren;

    /// <summary>Nur für Tests: Temp-Ordner liegen unter Ordnern, an denen das Konto selbst alles darf.</summary>
    internal bool NurInnerhalbDerWurzel { get; init; }

    private static FileSystemAccessRule Voll(SecurityIdentifier sid) => new(sid, FileSystemRights.FullControl, Vererbt, PropagationFlags.None, AccessControlType.Allow);

    private static FileSystemAccessRule Lesen(IdentityReference konto) => new(konto, FileSystemRights.ReadAndExecute, Vererbt, PropagationFlags.None, AccessControlType.Allow);

    private IEnumerable<FileSystemAccessRule> Verwalter() =>
        zusaetzlichVertraut is null ? [Voll(Administratoren), Voll(System)] : [Voll(Administratoren), Voll(System), Voll(zusaetzlichVertraut)];

    /// <summary>Ersetzt die Rechte des Ordners; Unterordner mit Vererbung ziehen nach.</summary>
    private bool Setzen(string ordner, IEnumerable<FileSystemAccessRule> weitere)
    {
        KeineVerknuepfung(ordner);
        var info = new DirectoryInfo(ordner);
        var vorher = Beschreibung(info);
        var rechte = new DirectorySecurity();
        rechte.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        rechte.SetOwner(_besitzer);
        foreach (var regel in Verwalter().Concat(weitere))
        {
            rechte.AddAccessRule(regel);
        }
        info.SetAccessControl(rechte);
        return Beschreibung(info) != vorher;
    }

    private static string Beschreibung(DirectoryInfo ordner) =>
        ordner.GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access | AccessControlSections.Owner);

    private static void KeineVerknuepfung(string pfad)
    {
        if (File.GetAttributes(pfad).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new BetriebsException($"{pfad} ist eine Verknüpfung statt eines Ordners oder einer Datei – bitte prüfen, nichts geändert.");
        }
    }

    public Task SchuetzenAsync(string ordner, CancellationToken ct = default)
    {
        KeineVerknuepfung(ordner);
        // Schon freigegebene Dienstkonten behalten: bräche die Einrichtung danach ab, käme der Dienst sonst nicht mehr an seine Konfiguration.
        var dienstkonten = new DirectoryInfo(ordner).GetAccessControl(AccessControlSections.Access)
            .GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow && r.IdentityReference.Value.StartsWith("S-1-5-80-", StringComparison.Ordinal))
            .ToList();
        Setzen(ordner, dienstkonten);
        return Task.CompletedTask;
    }

    public Task ErlaubenAsync(string ordner, string konto, bool schreiben, CancellationToken ct = default)
    {
        KeineVerknuepfung(ordner);
        var info = new DirectoryInfo(ordner);
        var rechte = info.GetAccessControl(AccessControlSections.Access);
        rechte.SetAccessRule(new FileSystemAccessRule(new NTAccount(konto), schreiben ? FileSystemRights.Modify : FileSystemRights.ReadAndExecute,
            Vererbt, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(rechte);
        return Task.CompletedTask;
    }

    public Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default)
    {
        using var ich = WindowsIdentity.GetCurrent();
        Setzen(ordner, [Voll(Netzwerkdienst), Voll(ich.User!)]);
        return Task.CompletedTask;
    }

    public Task PgOrdnerAbsichernAsync(string ordner, CancellationToken ct = default)
    {
        Setzen(ordner, [Voll(Netzwerkdienst)]);
        return Task.CompletedTask;
    }

    public Task<bool> WurzelAbsichernAsync(string wurzel, CancellationToken ct = default) => Task.FromResult(Setzen(wurzel, [Lesen(Benutzer)]));

    public Task ProgrammordnerAbsichernAsync(string ordner, bool mitInhalt = true, CancellationToken ct = default)
    {
        // Von oben nach unten: erst wenn ein Ordner gesichert ist, wird sein Inhalt gelesen.
        var offen = new Stack<string>([ordner]);
        while (offen.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var aktuell = offen.Pop();
            KeineVerknuepfung(aktuell);
            var leer = new DirectorySecurity();
            leer.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            leer.SetOwner(_besitzer);
            new DirectoryInfo(aktuell).SetAccessControl(leer);
            if (!mitInhalt)
            {
                break;
            }
            foreach (var datei in Directory.EnumerateFiles(aktuell))
            {
                KeineVerknuepfung(datei);
                var dateirechte = new FileSecurity();
                dateirechte.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
                dateirechte.SetOwner(_besitzer);
                new FileInfo(datei).SetAccessControl(dateirechte);
            }
            foreach (var unter in Directory.EnumerateDirectories(aktuell))
            {
                offen.Push(unter);
            }
        }
        return Task.CompletedTask;
    }

    public Task AuftragsordnerAsync(string ordner, string konto, CancellationToken ct = default)
    {
        Setzen(ordner, Auftragsrechte(new NTAccount(konto)));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Am Ordner nur „Datei anlegen“ (keine Unterordner, damit keine Ordnerverknüpfungen; kein Auflisten, kein Löschen), an der
    /// neuen Datei nur Schreiben. OWNER RIGHTS nimmt dem Ersteller das sonst feste Recht, die Rechte seiner Datei zu ändern.
    /// </summary>
    internal static IReadOnlyList<FileSystemAccessRule> Auftragsrechte(IdentityReference konto) =>
    [
        new(konto, FileSystemRights.CreateFiles | FileSystemRights.Traverse | FileSystemRights.ReadAttributes | FileSystemRights.Synchronize,
            InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow),
        new(konto, FileSystemRights.Write | FileSystemRights.ReadAttributes | FileSystemRights.ReadPermissions | FileSystemRights.Synchronize,
            InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly, AccessControlType.Allow),
        new(Besitzerrechte, FileSystemRights.ReadAttributes,
            InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly, AccessControlType.Allow),
    ];

    public string? UnsichereStelle(string pfad, string? wurzel, bool mitInhalt)
    {
        try
        {
            pfad = Path.GetFullPath(pfad);
            var grenze = wurzel is null ? Path.GetDirectoryName(pfad)! : Path.GetFullPath(wurzel);
            var innen = true;
            for (var ort = pfad; ort is not null; ort = Path.GetDirectoryName(ort))
            {
                if (Pruefen(ort, innen ? Schreibrechte : Austauschrechte, besitzer: innen) is { } fund)
                {
                    return fund;
                }
                innen = innen && !string.Equals(ort, grenze, StringComparison.OrdinalIgnoreCase);
                if (!innen && NurInnerhalbDerWurzel)
                {
                    break;
                }
            }
            if (mitInhalt)
            {
                var alles = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
                foreach (var eintrag in Directory.EnumerateFileSystemEntries(pfad, "*", alles))
                {
                    if (Pruefen(eintrag, Schreibrechte, besitzer: true) is { } fund)
                    {
                        return fund;
                    }
                }
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return $"Rechte von {pfad} nicht lesbar ({e.GetType().Name})";
        }
    }

    private string? Pruefen(string pfad, FileSystemRights verboten, bool besitzer)
    {
        var merkmale = File.GetAttributes(pfad);
        if (merkmale.HasFlag(FileAttributes.ReparsePoint))
        {
            return $"{pfad} ist eine Verknüpfung";
        }
        FileSystemSecurity rechte = merkmale.HasFlag(FileAttributes.Directory)
            ? new DirectoryInfo(pfad).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner)
            : new FileInfo(pfad).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
        if (besitzer && !Vertraut(rechte.GetOwner(typeof(SecurityIdentifier))))
        {
            return $"{pfad} gehört keinem Administrator";
        }
        foreach (FileSystemAccessRule regel in rechte.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            if (regel.AccessControlType == AccessControlType.Allow && !regel.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
                && (regel.FileSystemRights & verboten) != 0 && !Vertraut(regel.IdentityReference))
            {
                return $"{pfad} ist für {Name(regel.IdentityReference)} beschreibbar";
            }
        }
        return null;
    }

    private bool Vertraut(IdentityReference? konto) =>
        konto is SecurityIdentifier sid && (sid == Administratoren || sid == System || sid == TrustedInstaller || sid == zusaetzlichVertraut);

    private static string Name(IdentityReference sid)
    {
        try
        {
            return sid.Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return sid.Value;
        }
    }
}
