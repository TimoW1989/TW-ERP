using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

internal sealed class FakeDienste : IDienste
{
    public Dictionary<string, bool> Laufend { get; } = [];

    public List<string> Aufrufe { get; } = [];

    public Dictionary<string, DienstDefinition> Definitionen { get; } = [];

    /// <summary>Wird vor jedem Starten bzw. Stoppen gerufen („starten TwErp-dev“); darf werfen.</summary>
    public Action<string>? Vorher { get; set; }

    public Task<bool> ExistiertAsync(string name, CancellationToken ct = default) => Task.FromResult(Laufend.ContainsKey(name));

    public Task AnlegenAsync(DienstDefinition dienst, CancellationToken ct = default)
    {
        Aufrufe.Add("anlegen " + dienst.Name);
        Definitionen[dienst.Name] = dienst;
        Laufend[dienst.Name] = false;
        return Task.CompletedTask;
    }

    public Task StartenAsync(string name, CancellationToken ct = default)
    {
        Aufrufe.Add("starten " + name);
        Vorher?.Invoke("starten " + name);
        Laufend[name] = true;
        return Task.CompletedTask;
    }

    public Task StoppenAsync(string name, CancellationToken ct = default)
    {
        Aufrufe.Add("stoppen " + name);
        Vorher?.Invoke("stoppen " + name);
        Laufend[name] = false;
        return Task.CompletedTask;
    }

    public Task<string> ZustandAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(Laufend.TryGetValue(name, out var l) ? (l ? "läuft" : "gestoppt") : "fehlt");
}

internal sealed class FakePostgres : IPostgres
{
    public List<string> Aufrufe { get; } = [];

    private readonly HashSet<string> _datenbanken = [];

    /// <summary>Wird vor dem Sichern bzw. Rücksichern gerufen; darf werfen.</summary>
    public Action<string>? Vorher { get; set; }

    public bool ClusterVorhanden(string datenordner) => File.Exists(Path.Combine(datenordner, "PG_VERSION"));

    public Task ClusterAnlegenAsync(string datenordner, int port, string superuserPasswort, string dienstname, CancellationToken ct = default)
    {
        Aufrufe.Add($"cluster {port}");
        File.WriteAllText(Path.Combine(datenordner, "PG_VERSION"), "18");
        return Task.CompletedTask;
    }

    public Task<bool> DatenbankEinrichtenAsync(int port, string superuserPasswort, Datenbankzugang zugang, CancellationToken ct = default)
    {
        Aufrufe.Add($"datenbank {zugang.Datenbank}");
        return Task.FromResult(_datenbanken.Add(zugang.Datenbank));
    }

    public Task SichernAsync(Datenbankzugang zugang, string zieldatei, CancellationToken ct = default)
    {
        Aufrufe.Add("sichern " + Path.GetFileName(zieldatei));
        // Wie pg_dump: Bricht es ab, steht schon eine halbe Datei da.
        Directory.CreateDirectory(Path.GetDirectoryName(zieldatei)!);
        File.WriteAllText(zieldatei, "dump " + zugang.Datenbank);
        Vorher?.Invoke("sichern");
        Inhalte[Fertigname(zieldatei)] = Datenbank;
        return Task.CompletedTask;
    }

    public Task SicherungPruefenAsync(string datei, CancellationToken ct = default) =>
        File.Exists(datei) ? Task.CompletedTask : throw new BetriebsException("Sicherung fehlt");

    /// <summary>Dateiname ohne die Endung, die eine Sicherung bis zu ihrer Fertigstellung trägt.</summary>
    private static string Fertigname(string datei) => Path.GetFileName(datei).Replace(".teil", "", StringComparison.Ordinal);

    /// <summary>Inhalt je Sicherung (Dateiname); sonst <see cref="Datenbank"/>.</summary>
    public Dictionary<string, Sicherungsinhalt> Inhalte { get; } = [];

    /// <summary>Was die nächste Sicherung der Datenbank enthält; das Einspielen ersetzt es.</summary>
    public Sicherungsinhalt Datenbank { get; set; } = Inhalt("prod", 1);

    /// <summary>Verfälscht, was beim Einspielen ankommt.</summary>
    public Func<Sicherungsinhalt, Sicherungsinhalt>? Verlust { get; set; }

    public static Sicherungsinhalt Inhalt(string? umgebung, long zeilen, params string[] migrationen) => new(
        new Dictionary<string, Tabelleninhalt> { ["auftrag.auftrag"] = new(zeilen, $"s{zeilen}"), ["dms.datei"] = new(2, "d") },
        new Dictionary<string, string>(), new HashSet<string>(migrationen.Length == 0 ? ["kern/001"] : migrationen), umgebung, 0);

    public Task<Sicherungsinhalt> InhaltAsync(string datei, CancellationToken ct = default) => Task.FromResult(Inhalte[Fertigname(datei)]);

    public Task RuecksichernAsync(Datenbankzugang zugang, string datei, CancellationToken ct = default)
    {
        Aufrufe.Add("ruecksichern " + Path.GetFileName(datei));
        Vorher?.Invoke("ruecksichern");
        if (Inhalte.TryGetValue(Fertigname(datei), out var inhalt))
        {
            Datenbank = Verlust?.Invoke(inhalt) ?? inhalt;
        }
        return Task.CompletedTask;
    }
}

/// <summary>Host simuliert: Version steht in version.txt des Release-Ordners.</summary>
internal sealed class FakeHost : IHostProgramm
{
    public List<string> Aufrufe { get; } = [];

    public int Angewendet { get; set; } = 2;

    public int MigrationExit { get; set; }

    /// <summary>Wird vor dem Migrieren gerufen; darf werfen.</summary>
    public Action? VorMigration { get; set; }

    public string? FalscheBetriebsversion { get; set; }

    public Task<string> BetriebsversionAsync(string ordner, CancellationToken ct = default)
    {
        Assert.True(File.Exists(Path.Combine(ordner, Layout.BetriebExe)));
        return FalscheBetriebsversion is { } v ? Task.FromResult(v) : VersionAsync(ordner, ct);
    }

    public Task<string> VersionAsync(string releaseOrdner, CancellationToken ct = default) =>
        Task.FromResult(File.ReadAllText(Path.Combine(releaseOrdner, "version.txt")).Trim());

    public Task<Migrationslauf> MigrierenAsync(string releaseOrdner, string konfig, bool markeSetzen, CancellationToken ct = default)
    {
        Aufrufe.Add($"migrieren {Path.GetFileName(releaseOrdner)}{(markeSetzen ? " --marke-setzen" : "")}");
        VorMigration?.Invoke();
        return Task.FromResult(new Migrationslauf(MigrationExit, MigrationExit == 0 ? Angewendet : 0, MigrationExit == 0 ? "" : "Spalte fehlt"));
    }
}

/// <summary>Health antwortet mit der Version, auf die <c>aktuell</c> zeigt; „kaputte“ Versionen antworten 503.</summary>
internal sealed class FakeGesundheit(Layout layout, IVerknuepfung verknuepfung, FakeDienste dienste) : IGesundheit
{
    public HashSet<string> Kaputt { get; } = [];

    /// <summary>Wird vor jeder Abfrage gerufen; darf werfen.</summary>
    public Action? Vorher { get; set; }

    public Task<Gesundheitsantwort?> AbfragenAsync(Uri adresse, CancellationToken ct = default)
    {
        Vorher?.Invoke();
        var umgebung = adresse.Port == 5100 ? "prod" : "dev";
        if (!dienste.Laufend.GetValueOrDefault("TwErp-" + umgebung) || verknuepfung.Ziel(layout.Aktuell(umgebung)) is not { } ziel)
        {
            return Task.FromResult<Gesundheitsantwort?>(null);
        }
        var version = Path.GetFileName(ziel);
        return Task.FromResult<Gesundheitsantwort?>(Kaputt.Contains(version)
            ? new Gesundheitsantwort(503, version, umgebung, "fehler", 0)
            : new Gesundheitsantwort(200, version, umgebung, "ok", 0));
    }
}

/// <summary>Server simuliert: Benutzer, Reverse Proxy, Zeitplan, Leseschutz und eine zweite Maschine.</summary>
internal sealed class FakeServer(FakeGesundheit gesundheit) : IServer
{
    public List<string> Aufrufe { get; } = [];

    public HashSet<string> Konten { get; } = [];

    public Dictionary<string, string> Namen { get; } = [];

    public bool Leseschutz { get; set; } = true;

    /// <summary>Antwort der anderen Maschine; null = nicht erreichbar.</summary>
    public Gesundheitsantwort? AndereMaschine { get; set; }

    public string Rechnername { get; set; } = "erp.example";

    public Task<bool> KontoAnlegenAsync(string konto, CancellationToken ct = default) => Task.FromResult(Konten.Add(konto));

    /// <summary>Datei mit dem öffentlichen Zertifikat je Umgebung; null = eigene Zertifizierungsstelle.</summary>
    public Dictionary<string, string?> Zertifikate { get; } = [];

    /// <summary>Was der Proxy beim letzten Start als Zertifikat gelesen hat.</summary>
    public Dictionary<string, string> Geladen { get; } = [];

    public int Proxystarts { get; private set; }

    /// <summary>Namen, über die der Proxy nicht antwortet.</summary>
    public HashSet<string> Stumm { get; } = [];

    /// <summary>Umgebungen mit täglicher Verlängerung.</summary>
    public HashSet<string> Verlaengert { get; } = [];

    public bool FuehrtHierher { get; set; } = true;

    /// <summary>Wird vor jedem Abgleich des Proxys mit dem Namen gerufen; darf werfen.</summary>
    public Action<string>? VorProxy { get; set; }

    public Task<bool> ProxyAsync(Umgebungsprofil umgebung, string name, string stammzertifikat, string? zertifikat = null, bool neustart = false, CancellationToken ct = default)
    {
        VorProxy?.Invoke(name);
        var neu = Namen.GetValueOrDefault(umgebung.Kennung) != name || Zertifikate.GetValueOrDefault(umgebung.Kennung) != zertifikat;
        Namen[umgebung.Kennung] = name;
        Zertifikate[umgebung.Kennung] = zertifikat;
        if (neu || neustart)
        {
            Proxystarts++;
            foreach (var (kennung, datei) in Zertifikate.Where(z => z.Value is not null))
            {
                Geladen[kennung] = File.ReadAllText(datei!);
            }
        }
        return Task.FromResult(neu);
    }

    public Task<bool> VerlaengerungAsync(Umgebungsprofil umgebung, Layout layout, bool an, CancellationToken ct = default) =>
        Task.FromResult(an ? Verlaengert.Add(umgebung.Kennung) : Verlaengert.Remove(umgebung.Kennung));

    public Task<bool> FuehrtHierherAsync(string name, CancellationToken ct = default) => Task.FromResult(FuehrtHierher);

    public Task<Gesundheitsantwort?> UeberProxyAsync(string name, string? stammzertifikat, CancellationToken ct = default) =>
        Stumm.Contains(name) || stammzertifikat is null != (Zertifikate[Namen.Single(n => n.Value == name).Key] is not null) ? Task.FromResult<Gesundheitsantwort?>(null) : gesundheit.AbfragenAsync(Umgebungsprofil.Fuer(Namen.Single(n => n.Value == name).Key).Health, ct);

    public Task<bool> ZeitplanAsync(Umgebungsprofil umgebung, Layout layout, CancellationToken ct = default)
    {
        Aufrufe.Add("zeitplan " + umgebung.Kennung);
        return Task.FromResult(Aufrufe.Count(a => a == "zeitplan " + umgebung.Kennung) == 1);
    }

    public Task<Leseschutz> LeseschutzAsync(Umgebungsprofil umgebung, CancellationToken ct = default) =>
        Task.FromResult(new Leseschutz(Leseschutz, Leseschutz ? "" : "Endwert 77"));

    public Task<Gesundheitsantwort?> AndereMaschineAsync(Uri adresse, string stammzertifikat, CancellationToken ct = default)
    {
        Aufrufe.Add("frage " + adresse.Host);
        return Task.FromResult(AndereMaschine);
    }
}

/// <summary>Zertifikatsdienst mit eigener Zertifizierungsstelle; stellt echte Zertifikate aus.</summary>
internal sealed class FakeZertifikate : IZertifikatsquelle, IDisposable
{
    private readonly ECDsa _schluessel = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private readonly TimeProvider _uhr;

    public X509Certificate2 Stelle { get; }

    public List<(Zertifikatwahl Wahl, string Anbieter, string Werte)> Abrufe { get; } = [];

    /// <summary>Abrufe mit neuem Konto; nur dabei fragt der Dienst sicher das DNS.</summary>
    public int NeueKonten { get; private set; }

    /// <summary>Wird vor jedem Ausstellen gerufen; darf werfen.</summary>
    public Action? Vorher { get; set; }

    /// <summary>Weicht vom verlangten Namen ab.</summary>
    public string? FalscherName { get; set; }

    public bool FremderSchluessel { get; set; }

    public TimeSpan Laufzeit { get; set; } = TimeSpan.FromDays(90);

    public FakeZertifikate(TimeProvider uhr)
    {
        _uhr = uhr;
        var antrag = new CertificateRequest("CN=Teststelle", _schluessel, HashAlgorithmName.SHA256);
        antrag.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        Stelle = antrag.CreateSelfSigned(Utc(2020), Utc(2100));
    }

    private static DateTimeOffset Utc(int jahr) => new(jahr, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public Task<Zertifikatprogramm> BereitstellenAsync(string ordner, CancellationToken ct = default) => Task.FromResult(new Zertifikatprogramm(Path.Combine(ordner, "lego"), null));

    public Task<string> HolenAsync(string programm, Zertifikatwahl wahl, Dnszugang zugang, string ablage, CancellationToken ct = default)
    {
        Abrufe.Add((wahl, zugang.Anbieter, string.Join(';', zugang.Werte.Select(w => $"{w.Key}={w.Value}"))));
        Directory.CreateDirectory(ablage);
        if (!File.Exists(Path.Combine(ablage, "konto")))
        {
            File.WriteAllText(Path.Combine(ablage, "konto"), "");
            NeueKonten++;
        }
        Vorher?.Invoke();
        return Task.FromResult(Ausstellen(FalscherName ?? wahl.Name));
    }

    public string Ausstellen(string name)
    {
        using var schluessel = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var anderer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var antrag = new CertificateRequest("CN=" + name, schluessel, HashAlgorithmName.SHA256);
        var namen = new SubjectAlternativeNameBuilder();
        namen.AddDnsName(name);
        antrag.CertificateExtensions.Add(namen.Build());
        var jetzt = _uhr.GetUtcNow();
        using var zertifikat = antrag.Create(Stelle, jetzt, jetzt + Laufzeit, RandomNumberGenerator.GetBytes(12));
        return zertifikat.ExportCertificatePem() + "\n" + (FremderSchluessel ? anderer : schluessel).ExportECPrivateKeyPem() + "\n";
    }

    public void Dispose()
    {
        Stelle.Dispose();
        _schluessel.Dispose();
    }
}

internal sealed class FakeRechte : IRechte
{
    public List<string> Aufrufe { get; } = [];

    /// <summary>Zahl der Dateien je Ordner, als seine Rechte zum ersten Mal gesetzt wurden.</summary>
    public Dictionary<string, int> InhaltBeimErstenErlauben { get; } = [];

    public Task SchuetzenAsync(string ordner, CancellationToken ct = default)
    {
        Aufrufe.Add("schuetzen " + Path.GetFileName(ordner));
        return Task.CompletedTask;
    }

    public Task ErlaubenAsync(string ordner, string konto, bool schreiben, CancellationToken ct = default)
    {
        Aufrufe.Add($"erlauben {Path.GetFileName(ordner)} {konto} {(schreiben ? "M" : "RX")}");
        InhaltBeimErstenErlauben.TryAdd(ordner, Directory.GetFiles(ordner).Length);
        return Task.CompletedTask;
    }

    public Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default)
    {
        Aufrufe.Add("pg " + Path.GetFileName(ordner));
        return Task.CompletedTask;
    }

    /// <summary>Wie eine bestehende Installation: die Wurzel ist beim ersten Absichern noch für alle beschreibbar.</summary>
    public bool WurzelOffen { get; set; }

    /// <summary>Beanstandet Pfade, die diesen Text enthalten.</summary>
    public string? Unsicher { get; set; }

    public Task PgOrdnerAbsichernAsync(string ordner, CancellationToken ct = default)
    {
        Aufrufe.Add("pg-absichern " + Path.GetFileName(ordner));
        return Task.CompletedTask;
    }

    public Task<bool> WurzelAbsichernAsync(string wurzel, CancellationToken ct = default)
    {
        Aufrufe.Add("wurzel");
        var offen = WurzelOffen;
        WurzelOffen = false;
        return Task.FromResult(offen);
    }

    public Task ProgrammordnerAbsichernAsync(string ordner, bool mitInhalt = true, CancellationToken ct = default)
    {
        Aufrufe.Add("programm " + Path.GetFileName(ordner));
        return Task.CompletedTask;
    }

    public Task AuftragsordnerAsync(string ordner, string konto, CancellationToken ct = default)
    {
        Aufrufe.Add($"auftraege {Path.GetFileName(ordner)} {konto}");
        return Task.CompletedTask;
    }

    public string? UnsichereStelle(string pfad, string? wurzel, bool mitInhalt) =>
        Unsicher is { } u && pfad.Contains(u, StringComparison.Ordinal) ? $"{pfad} ist für Benutzer beschreibbar" : null;
}

/// <summary>Systemzeit mit verstellbarem Versatz oder angehalten.</summary>
internal sealed class Testuhr : TimeProvider
{
    public TimeSpan Versatz { get; set; }

    public DateTimeOffset? Angehalten { get; set; }

    /// <summary>Ortszeit unabhängig vom Rechner, auf dem der Test läuft.</summary>
    public TimeZoneInfo? Zone { get; set; }

    public override TimeZoneInfo LocalTimeZone => Zone ?? base.LocalTimeZone;

    public override DateTimeOffset GetUtcNow() => Angehalten ?? DateTimeOffset.UtcNow + Versatz;
}

internal sealed class SofortWarten : IWarten
{
    public Task WartenAsync(TimeSpan dauer, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>Installation im Temp-Ordner mit Fakes; echte Verknüpfungen (Junction bzw. Symlink).</summary>
internal sealed class Testinstallation : IDisposable
{
    public string Ordner { get; } = Path.Combine(Path.GetTempPath(), $"twerp-betrieb-{Guid.NewGuid():N}");

    public Layout Layout { get; }

    public FakeDienste Dienste { get; } = new();

    public FakePostgres Postgres { get; } = new();

    public FakeHost Host { get; } = new();

    public FakeRechte Rechte { get; } = new();

    public FakeGesundheit Gesundheit { get; }

    public IVerknuepfung Verknuepfung { get; } = new Verknuepfung(new Prozess());

    public List<string> Ausgabe { get; } = [];

    public string Quelle => Path.Combine(Ordner, "quelle");

    public Betriebsablauf Ablauf { get; }

    public Werkzeuge Werkzeuge { get; }

    public Testuhr Uhr { get; } = new();

    /// <summary>Nur mit <c>server: true</c>.</summary>
    public FakeServer Server { get; }

    /// <summary>Nur mit <c>server: true</c>.</summary>
    public FakeZertifikate Zertifikate { get; }

    public Testinstallation(bool server = false)
    {
        Layout = new Layout(Path.Combine(Ordner, "TW-ERP"));
        Gesundheit = new FakeGesundheit(Layout, Verknuepfung, Dienste);
        Server = new FakeServer(Gesundheit);
        Zertifikate = new FakeZertifikate(Uhr);
        Directory.CreateDirectory(Quelle);
        Werkzeuge = new Werkzeuge(Dienste, Postgres, Host, Gesundheit, new OrdnerQuelle(Quelle), Rechte, Verknuepfung, new SofortWarten(), Uhr)
        {
            HealthZeit = TimeSpan.FromSeconds(3),
            MitBetriebsdienst = true,
            Server = server ? Server : null,
            Zertifikate = server ? Zertifikate : null,
            Vertraut = [Zertifikate.Stelle],
            PgBin = "/usr/lib/postgresql/18/bin",
        };
        Ablauf = new Betriebsablauf(Layout, Werkzeuge, Ausgabe.Add);
    }

    /// <summary>Entpacktes Release (wie der Ordner, in dem twerp-betrieb liegt).</summary>
    public string ReleaseOrdner(string version)
    {
        var ordner = Path.Combine(Ordner, "paket-" + version);
        Directory.CreateDirectory(Path.Combine(ordner, "wwwroot"));
        File.WriteAllText(Path.Combine(ordner, Layout.HostExe), "host");
        File.WriteAllText(Path.Combine(ordner, Layout.BetriebExe), "betrieb");
        File.WriteAllText(Path.Combine(ordner, "version.txt"), version);
        File.WriteAllText(Path.Combine(ordner, "wwwroot", "index.html"), "<!doctype html>");
        return ordner;
    }

    /// <summary>Paket und SHA256SUMS in der Quelle ablegen, wie release.yml sie veröffentlicht.</summary>
    public void Veroeffentlichen(string version, bool falschePruefsumme = false)
    {
        var inhalt = ReleaseOrdner(version);
        var paket = Path.Combine(Quelle, Layout.Paketname(version));
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            ZipFile.CreateFromDirectory(inhalt, paket);
        }
        else
        {
            using var datei = File.Create(paket);
            using var gz = new GZipStream(datei, CompressionLevel.Fastest);
            TarFile.CreateFromDirectory(inhalt, gz, includeBaseDirectory: false);
        }
        var summe = falschePruefsumme ? new string('0', 64) : Pruefsummen.Berechnen(paket);
        // Wie ein Release mit mehreren Paketen: Zeilen sammeln.
        File.AppendAllText(Path.Combine(Quelle, "SHA256SUMS"), $"{summe}  {Path.GetFileName(paket)}\n");
    }

    public string? Aktiv(string umgebung) => Verknuepfung.Ziel(Layout.Aktuell(umgebung)) is { } z ? Path.GetFileName(z) : null;

    public string? Vorher(string umgebung) => Verknuepfung.Ziel(Layout.Vorher(umgebung)) is { } z ? Path.GetFileName(z) : null;

    public async Task EingerichtetAsync(string umgebung, string version = "2026.12.1") =>
        await Ablauf.EinrichtenAsync(umgebung, ReleaseOrdner(version));

    public void Dispose()
    {
        Zertifikate.Dispose();
        // Verknüpfungen zuerst lösen, damit das rekursive Löschen nie einem Link folgt.
        foreach (var umgebung in new[] { "prod", "dev" })
        {
            Verknuepfung.Entfernen(Layout.Aktuell(umgebung));
            Verknuepfung.Entfernen(Layout.Vorher(umgebung));
        }
        Verknuepfung.Entfernen(Layout.BetriebAktuell);
        if (Directory.Exists(Ordner))
        {
            Directory.Delete(Ordner, recursive: true);
        }
    }
}
