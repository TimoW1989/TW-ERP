using System.Globalization;
using System.Text;

namespace TwErp.Betrieb.Plattform;

/// <summary>systemd-Dienste: Units schreiben, einschalten, steuern.</summary>
/// <param name="ordner">Ablage der Units, abweichend nur im Test.</param>
public sealed class SystemdDienste(IProzess prozess, string ordner = SystemdDienste.Unitordner) : IDienste
{
    public const string Unitordner = "/etc/systemd/system";

    public async Task<bool> ExistiertAsync(string name, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync("systemctl", ["cat", name], ct: ct)).ExitCode == 0;

    public async Task AnlegenAsync(DienstDefinition dienst, CancellationToken ct = default)
    {
        await SchreibenAsync(dienst.Name + ".service", SystemdUnits.Dienst(dienst), ct);
        (await prozess.AusfuehrenAsync("systemctl", ["enable", "--quiet", dienst.Name], ct: ct)).Pruefen("systemctl enable " + dienst.Name);
    }

    public Task<bool> AbgleichenAsync(DienstDefinition dienst, CancellationToken ct = default) =>
        SchreibenAsync(dienst.Name + ".service", SystemdUnits.Dienst(dienst), ct);

    public async Task StartenAsync(string name, CancellationToken ct = default)
    {
        var ergebnis = await prozess.AusfuehrenAsync("systemctl", ["start", name], ct: ct);
        if (ergebnis.ExitCode != 0)
        {
            throw new BetriebsException(await StartfehlerAsync(name, ct));
        }
    }

    public async Task StoppenAsync(string name, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync("systemctl", ["stop", name], ct: ct)).Pruefen("systemctl stop " + name);

    public async Task<string> ZustandAsync(string name, CancellationToken ct = default) =>
        !await ExistiertAsync(name, ct) ? "fehlt" : (await prozess.AusfuehrenAsync("systemctl", ["is-active", name], ct: ct)).Ausgabe.Trim() switch
        {
            "active" => "läuft",
            "inactive" => "gestoppt",
            "failed" => "gescheitert",
            var s => s,
        };

    /// <summary>Schreibt eine Unit nur bei Abweichung und lässt systemd sie einlesen.</summary>
    internal async Task<bool> SchreibenAsync(string datei, string inhalt, CancellationToken ct)
    {
        var pfad = Path.Combine(ordner, datei);
        if (File.Exists(pfad) && await File.ReadAllTextAsync(pfad, ct) == inhalt)
        {
            return false;
        }
        Betriebsablauf.Ersetzen(pfad, Encoding.UTF8.GetBytes(inhalt));
        (await prozess.AusfuehrenAsync("systemctl", ["daemon-reload"], ct: ct)).Pruefen("systemctl daemon-reload");
        return true;
    }

    /// <summary>Entfernt eine Unit; true, wenn es sie gab.</summary>
    internal async Task<bool> EntfernenAsync(string datei, CancellationToken ct)
    {
        var pfad = Path.Combine(ordner, datei);
        if (!File.Exists(pfad))
        {
            return false;
        }
        (await prozess.AusfuehrenAsync("systemctl", ["disable", "--quiet", "--now", datei], ct: ct)).Pruefen("systemctl disable " + datei);
        File.Delete(pfad);
        (await prozess.AusfuehrenAsync("systemctl", ["daemon-reload"], ct: ct)).Pruefen("systemctl daemon-reload");
        return true;
    }

    private async Task<string> StartfehlerAsync(string name, CancellationToken ct)
    {
        var endwert = (await prozess.AusfuehrenAsync("systemctl", ["show", "--property=ExecMainStatus", "--value", name], ct: ct)).Ausgabe.Trim();
        // 226 = EXIT_NAMESPACE: systemd konnte den Dienst nicht abschotten und startet ihn deshalb nicht.
        return endwert == "226"
            ? $"{name} startet nicht: Dieser Container erlaubt dem System nicht, Dienste abzuschotten. In den Einstellungen des Containers die Verschachtelung (nesting) einschalten, ihn neu starten und den Befehl wiederholen."
            : $"{name} startet nicht. Grund nachlesen: journalctl -u {name} -n 50";
    }
}

/// <summary>Texte der Units; ohne Zugriff auf das System, damit sie sich überall prüfen lassen.</summary>
public static class SystemdUnits
{
    private const string Kopf = "# Angelegt von twerp-betrieb; „einrichten“ stellt diesen Inhalt wieder her. Eigene Ergänzungen: systemctl edit ";

    /// <summary>Gilt für alle: keine Geräte, kein Kern, keine Benutzerordner, keine neuen Rechte.</summary>
    private const string Grundschutz = """
        ProtectSystem=strict
        ProtectHome=yes
        PrivateTmp=yes
        ProtectClock=yes
        ProtectControlGroups=yes
        ProtectKernelLogs=yes
        ProtectKernelModules=yes
        ProtectKernelTunables=yes
        LockPersonality=yes
        RestrictRealtime=yes
        RestrictSUIDSGID=yes
        SystemCallArchitectures=native

        """;

    /// <summary>
    /// Für Dienste mit eigenem Benutzer: dazu keinerlei Rechte von root und Netz nur zum eigenen Rechner. MemoryDenyWriteExecute fehlt mit
    /// Absicht, .NET übersetzt zur Laufzeit; ebenso ProtectProc, denn .NET erkennt systemd an <c>/proc/1</c> und meldete sonst nie „bereit“.
    /// <c>@sandbox</c> braucht der Leseprozess, um sich selbst weiter einzusperren.
    /// </summary>
    private const string Dienstschutz = Grundschutz + """
        NoNewPrivileges=yes
        CapabilityBoundingSet=
        AmbientCapabilities=
        PrivateDevices=yes
        ProtectHostname=yes
        RestrictNamespaces=yes
        RestrictAddressFamilies=AF_INET AF_INET6 AF_UNIX
        IPAddressDeny=any
        IPAddressAllow=localhost
        SystemCallFilter=@system-service @sandbox
        SystemCallErrorNumber=EPERM
        KeyringMode=private
        LimitCORE=0
        UMask=0077

        """;

    /// <summary>
    /// Deutsche Sortierung wie bei einer deutschen Windows-Installation (dafür genügt der Name, das System muss die Sprache nicht installiert
    /// haben). Ohne Dateiüberwachung: Die Konfiguration gilt ab dem Start, und in Containern sind Überwachungen knapp.
    /// </summary>
    private const string Hostumgebung = """
        Environment=ASPNETCORE_ENVIRONMENT=Production
        Environment=LANG=de_DE.UTF-8
        Environment=DOTNET_hostBuilder__reloadConfigOnChange=false
        Environment=DOTNET_EnableDiagnostics=0

        """;

    public static string Dienst(DienstDefinition d)
    {
        ArgumentNullException.ThrowIfNull(d);
        foreach (var pfad in (d.Schreibt ?? []).Append(d.Programm))
        {
            Pfadpruefung(pfad);
        }
        return Kopf + d.Name + "\n" + d.Art switch
        {
            Dienstart.Datenbank => Datenbank(d),
            Dienstart.Betriebsdienst => Betriebsdienst(d),
            _ => Host(d),
        };
    }

    private static string Host(DienstDefinition d) => $"""
        [Unit]
        Description={d.Anzeigename}
        Requires={d.Abhaengig}.service
        After=network.target {d.Abhaengig}.service
        StartLimitIntervalSec=0

        [Service]
        Type=notify
        User={d.Konto}
        Group={d.Konto}
        WorkingDirectory={Path.GetDirectoryName(d.Programm)!.Replace('\\', '/')}
        ExecStart={d.Programm} {d.Argumente}
        {Hostumgebung}Restart=on-failure
        RestartSec=10
        TimeoutStartSec=300
        TimeoutStopSec=60
        KillMode=mixed
        SuccessExitStatus=143
        {Dienstschutz}{Schreibbar(d)}
        [Install]
        WantedBy=multi-user.target

        """;

    private static string Datenbank(DienstDefinition d) => $"""
        [Unit]
        Description={d.Anzeigename}
        After=network.target
        StartLimitIntervalSec=0

        [Service]
        Type=notify
        User={d.Konto}
        Group={d.Konto}
        ExecStart={d.Programm} {d.Argumente}
        ExecReload=/bin/kill -HUP $MAINPID
        Restart=on-failure
        RestartSec=5
        TimeoutStartSec=infinity
        TimeoutStopSec=300
        KillMode=mixed
        KillSignal=SIGINT
        {Dienstschutz}{Schreibbar(d)}
        [Install]
        WantedBy=multi-user.target

        """;

    /// <summary>
    /// Läuft als root: Er steuert Dienste, liest und schreibt alle Umgebungen und wechselt für Migrationen zum Dienstbenutzer. Endet er mit
    /// einer neuen Programmkopie, startet systemd ihn mit ihr.
    /// </summary>
    private static string Betriebsdienst(DienstDefinition d) => $"""
        [Unit]
        Description={d.Anzeigename}
        Wants=network-online.target
        After=network-online.target
        StartLimitIntervalSec=0

        [Service]
        Type=exec
        ExecStart={d.Programm} {d.Argumente}
        Environment=DOTNET_EnableDiagnostics=0
        Restart=always
        RestartSec={(d.NeustartNachMs / 1000).ToString(CultureInfo.InvariantCulture)}
        TimeoutStopSec=60
        KillMode=mixed
        {Grundschutz}{Schreibbar(d)}
        [Install]
        WantedBy=multi-user.target

        """;

    /// <summary>Selbsttest des Leseprogramms: derselbe Benutzer und derselbe Schutz wie beim Host, sonst besagte er nichts.</summary>
    /// <param name="geheim">Datei, die der Dienst lesen darf, das eingesperrte Leseprogramm aber nicht.</param>
    /// <param name="schreibbar">Ordner, in den der Dienst schreiben darf, das eingesperrte Leseprogramm aber nicht.</param>
    public static string Selbsttest(string name, Umgebungsprofil p, string aktuell, string geheim, string schreibbar)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Kopf + name + "\n" + $"""
            [Unit]
            Description=TW-ERP ({p.Kennung}): Selbsttest des Leseprogramms

            [Service]
            Type=oneshot
            User={p.Dienstkonto}
            Group={p.Dienstkonto}
            WorkingDirectory=/
            ExecStartPre=+/bin/rm -f {Selbsttestausgabe(name)}
            ExecStart={aktuell}/twerp-auslesen selbsttest
            ExecStart={aktuell}/twerp-auslesen schutzprobe {geheim} {schreibbar}
            Environment=DOTNET_EnableDiagnostics=0
            StandardOutput=append:{Selbsttestausgabe(name)}
            StandardError=inherit
            TimeoutStartSec=120
            {Dienstschutz}ReadWritePaths={schreibbar}

            """;
    }

    /// <summary>Ausgabe des Selbsttests. Beide Teile hängen an, die Unit löscht sie vorher selbst (<c>truncate:</c> leerte sie auch vor dem zweiten Teil).</summary>
    public static string Selbsttestausgabe(string name) => $"/run/{name}.txt";

    /// <summary>Beide Teile müssen es bestätigen: Der Schutz ist an, und die Gegenprobe kam an nichts heran.</summary>
    public static bool SchutzWirksam(IReadOnlyCollection<string> ausgabe) =>
        ausgabe.Any(z => z.EndsWith("Schutz: wirksam", StringComparison.Ordinal)) && ausgabe.Any(z => z.Trim() == "nichts");

    /// <summary>Nächtliche Sicherung; trifft sie auf ein laufendes Update, versucht sie es später noch einmal.</summary>
    public static string Sicherung(string name, Umgebungsprofil p, string programm, string wurzel)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Kopf + name + "\n" + $"""
            [Unit]
            Description=TW-ERP ({p.Kennung}): nächtliche Sicherung
            Wants={p.PgDienst}.service
            After={p.PgDienst}.service
            StartLimitIntervalSec=6h
            StartLimitBurst=6

            [Service]
            Type=oneshot
            ExecStart={programm} sichern --umgebung {p.Kennung} --naechtlich --wurzel {wurzel}
            Restart=on-failure
            RestartSec=15min
            Nice=10
            IOSchedulingClass=idle
            {Grundschutz}ReadWritePaths={wurzel}

            """;
    }

    /// <summary>Zwei Uhrzeiten, damit Prod und Dev auf einer Maschine nicht zugleich sichern. Verpasste Läufe holt systemd nach.</summary>
    public static string Sicherungszeit(string name, Umgebungsprofil p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Kopf + name + "\n" + $"""
            [Unit]
            Description=TW-ERP ({p.Kennung}): nächtliche Sicherung

            [Timer]
            OnCalendar=*-*-* {(p.Kennung == "prod" ? "01:10" : "01:40")}:00
            Persistent=true

            [Install]
            WantedBy=timers.target

            """;
    }

    /// <summary>Verlängert das öffentliche Zertifikat, wenn es an der Zeit ist. Kein zweiter Versuch am selben Tag: Der Zertifikatsdienst zählt mit.
    /// <c>/etc/caddy</c>: Nach einem Update können die Einstellungen des Reverse Proxy anders lauten; der Abgleich gehört zum Umstellen.</summary>
    public static string Verlaengerung(string name, Umgebungsprofil p, string programm, string wurzel)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Kopf + name + "\n" + $"""
            [Unit]
            Description=TW-ERP ({p.Kennung}): Zertifikat verlängern
            Wants=network-online.target
            After=network-online.target

            [Service]
            Type=oneshot
            ExecStart={programm} zertifikat --umgebung {p.Kennung} --wurzel {wurzel}
            Environment=DOTNET_EnableDiagnostics=0
            TimeoutStartSec=30min
            {Grundschutz}ReadWritePaths={wurzel}
            ReadWritePaths=-/etc/caddy

            """;
    }

    /// <summary>Täglich, nach den Sicherungen und je Umgebung zu anderer Zeit; zufällig versetzt, wie es die Zertifikatsdienste wünschen.</summary>
    public static string Verlaengerungszeit(string name, Umgebungsprofil p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return Kopf + name + "\n" + $"""
            [Unit]
            Description=TW-ERP ({p.Kennung}): Zertifikat verlängern

            [Timer]
            OnCalendar=*-*-* {(p.Kennung == "prod" ? "03:10" : "04:10")}:00
            RandomizedDelaySec=40min
            Persistent=true

            [Install]
            WantedBy=timers.target

            """;
    }

    private static string Schreibbar(DienstDefinition d) =>
        d.Schreibt is { Count: > 0 } ordner ? $"ReadWritePaths={string.Join(' ', ordner)}\n" : "";

    /// <summary>In Units trennen Leerzeichen, und % leitet einen Platzhalter ein.</summary>
    private static void Pfadpruefung(string pfad)
    {
        if (pfad.Any(z => char.IsWhiteSpace(z) || z is '%' or '"' or '\\' or '$'))
        {
            throw new BetriebsException($"Der Pfad {pfad} enthält Zeichen, die in einer Dienstbeschreibung nicht gehen (Leerzeichen, %, \", \\, $).", 2);
        }
    }
}
