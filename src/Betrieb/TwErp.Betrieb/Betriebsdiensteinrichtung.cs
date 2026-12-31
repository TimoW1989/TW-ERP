using System.Text.Json;
using System.Text.RegularExpressions;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb;

/// <summary>
/// Einstellungen des Betriebsdienstes (<c>betrieb/konfig/betriebsdienst.json</c>, nur Administratoren). Die Bezugsquelle steht
/// nur hier; der Host kann sie weder sehen noch beeinflussen.
/// </summary>
/// <param name="Repository">Quelle der Releases, <c>Eigentümer/Name</c>; geladen wird immer über HTTPS.</param>
/// <param name="AuftragGueltigMinuten">Ältere Aufträge verfallen.</param>
/// <param name="VersionspruefungErlaubt">False: der Dienst fragt nie nach neuen Versionen, egal was der Host beauftragt.</param>
/// <param name="PgBin">Ordner der PostgreSQL-Programme; null = Standard.</param>
public sealed partial record Dienstkonfiguration(
    string Repository = Dienstkonfiguration.StandardRepository, int AuftragGueltigMinuten = 10, bool VersionspruefungErlaubt = true, string? PgBin = null)
{
    public const string StandardRepository = "TimoW1989/TW-ERP";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Dienstkonfiguration Laden(string datei)
    {
        Dienstkonfiguration? konfig;
        try
        {
            konfig = JsonSerializer.Deserialize<Dienstkonfiguration>(File.ReadAllText(datei), Json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new BetriebsException($"{datei} fehlt oder ist unlesbar ({e.GetType().Name}). Als Administrator „twerp-betrieb einrichten“ ausführen.");
        }
        if (konfig is null || !Repositorymuster().IsMatch(konfig.Repository) || konfig.AuftragGueltigMinuten is < 1 or > 60)
        {
            throw new BetriebsException($"{datei}: Repository muss „Eigentümer/Name“ sein, AuftragGueltigMinuten zwischen 1 und 60.");
        }
        return konfig;
    }

    public byte[] Schreiben() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_][A-Za-z0-9._-]{0,99}\z")]
    private static partial Regex Repositorymuster();
}

/// <summary>Einrichtung und Selbstaktualisierung des Betriebsdienstes sowie die Rechte der Installation.</summary>
public sealed partial class Betriebsablauf
{
    /// <summary>
    /// Setzt die Rechte der ganzen Installation (auch bestehender): ändern dürfen nur Administratoren und SYSTEM. War sie vorher
    /// offener, können Programme darin schon verändert worden sein; unbenutzte Releases werden deshalb entfernt (sie werden bei
    /// Bedarf neu geladen und geprüft) und die Verknüpfungen neu angelegt.
    /// </summary>
    /// <returns>True, wenn die Rechte vorher weiter waren.</returns>
    private async Task<bool> AbsichernAsync(string eigenesRelease, CancellationToken ct)
    {
        var vorherOffen = await w.Rechte.WurzelAbsichernAsync(layout.Wurzel, ct);
        if (vorherOffen)
        {
            await UntergeschobenesPruefenAsync(ct);
        }
        // Verfälschte Verknüpfungen fallen hier auf, bevor etwas aus ihnen startet.
        var links = Layout.Kennungen.SelectMany(k => new[] { layout.Aktuell(k), layout.Vorher(k) })
            .Select(l => (Link: l, Ziel: Releaseziel(l))).Where(x => x.Ziel is not null).ToList();
        foreach (var kennung in Layout.Kennungen.Where(k => Directory.Exists(layout.Umgebung(k))))
        {
            foreach (var ordner in new[] { layout.KonfigOrdner(kennung), layout.AdminOrdner(kennung), layout.Daten(kennung), layout.Sicherungen(kennung) }.Where(Directory.Exists))
            {
                await w.Rechte.SchuetzenAsync(ordner, ct);
            }
            if (vorherOffen && w.Postgres.ClusterVorhanden(layout.PgDaten(kennung)))
            {
                await w.Rechte.PgOrdnerAbsichernAsync(layout.PgDaten(kennung), ct);
            }
        }
        if (!vorherOffen)
        {
            return false;
        }

        // Auch Einstellungen und Programmkopien des Betriebsdienstes können dann untergeschoben sein: neu anlegen. Der Ordner mit
        // der Laufsperre bleibt, sie ist gerade offen.
        var intern = Path.GetDirectoryName(layout.Laufsperre)!;
        foreach (var eintrag in Directory.GetDirectories(layout.Betrieb).Where(d => d != intern))
        {
            Directory.Delete(eintrag, recursive: !File.GetAttributes(eintrag).HasFlag(FileAttributes.ReparsePoint));
        }
        File.Delete(layout.BetriebGedaechtnis);

        var eigenes = Path.TrimEndingDirectorySeparator(Path.GetFullPath(eigenesRelease));
        var benutzt = BenutzteReleases();
        foreach (var ordner in Directory.GetDirectories(layout.Releases))
        {
            if (benutzt.Contains(ordner) || string.Equals(ordner, eigenes, StringComparison.OrdinalIgnoreCase))
            {
                await w.Rechte.ProgrammordnerAbsichernAsync(ordner, ct: ct);
                continue;
            }
            // Ein rekursives Löschen folgt Verknüpfungen nicht.
            Directory.Delete(ordner, recursive: true);
            Melde("  unbenutztes Release entfernt: " + Path.GetFileName(ordner));
        }
        foreach (var (link, ziel) in links)
        {
            w.Verknuepfung.Setzen(link, ziel!);
        }
        return true;
    }

    /// <summary>
    /// Ordner, in die der Betriebsdienst später mit hohen Rechten schreibt, dürfen keine Verknüpfungen nach außen sein und keinem
    /// niedriger berechtigten Konto gehören. Nur <c>aktuell</c> und <c>vorher</c> sind Verknüpfungen.
    /// </summary>
    private async Task UntergeschobenesPruefenAsync(CancellationToken ct)
    {
        var umgebungen = Layout.Kennungen.Select(layout.Umgebung).Where(Directory.Exists).ToList();
        foreach (var ordner in umgebungen.SelectMany(Directory.GetDirectories).Concat(Directory.GetDirectories(layout.Wurzel)))
        {
            if (Path.GetFileName(ordner) is not ("aktuell" or "vorher") && File.GetAttributes(ordner).HasFlag(FileAttributes.ReparsePoint))
            {
                throw new BetriebsException($"{ordner} ist eine Verknüpfung statt eines Ordners. Sie gehört nicht zu TW-ERP – bitte prüfen und entfernen, dann erneut einrichten.");
            }
        }
        if (Directory.Exists(layout.Downloads))
        {
            Directory.Delete(layout.Downloads, recursive: true);
        }
        foreach (var ordner in umgebungen.Append(layout.Releases))
        {
            await w.Rechte.ProgrammordnerAbsichernAsync(ordner, mitInhalt: false, ct);
        }
        foreach (var logs in Layout.Kennungen.Select(layout.Logs).Where(Directory.Exists))
        {
            await w.Rechte.ProgrammordnerAbsichernAsync(logs, ct: ct);
        }
    }

    /// <summary>
    /// Legt den Betriebsdienst an (Ordner, Rechte, Programmkopie, Windows-Dienst) und gibt jeder eingerichteten Umgebung ihren
    /// Auftrags- und Zustandsordner. Was schon da ist, bleibt; eine ältere Programmkopie wird ersetzt.
    /// </summary>
    /// <returns>Was neu angelegt wurde.</returns>
    private async Task<List<string>> BetriebsdienstEinrichtenAsync(string eigenesRelease, string version, CancellationToken ct)
    {
        var neu = new List<string>();
        if (!w.MitBetriebsdienst)
        {
            Melde("  Update über die Oberfläche: Betriebsdienst wird auf dieser Plattform noch nicht unterstützt.");
            return neu;
        }
        foreach (var ordner in new[] { layout.Betrieb, layout.BetriebProgramme, Path.GetDirectoryName(layout.BetriebKonfig)!, Path.GetDirectoryName(layout.BetriebGedaechtnis)! })
        {
            Directory.CreateDirectory(ordner);
            await w.Rechte.SchuetzenAsync(ordner, ct);
        }
        if (!File.Exists(layout.BetriebKonfig))
        {
            Ersetzen(layout.BetriebKonfig, new Dienstkonfiguration(PgBin: w.PgBin).Schreiben());
            neu.Add("Einstellungen " + layout.BetriebKonfig);
        }
        foreach (var kennung in Layout.Kennungen)
        {
            var p = Umgebungsprofil.Fuer(kennung);
            if (!await w.Dienste.ExistiertAsync(p.HostDienst, ct))
            {
                continue; // Das Dienstkonto gibt es erst mit dem Dienst.
            }
            if (await AuftragsordnerAnlegenAsync(p, ct))
            {
                neu.Add($"Auftragsordner für {kennung.ToUpperInvariant()}");
            }
        }

        var programm = await BetriebsprogrammAsync(eigenesRelease, version, nurNeuer: true, ct);
        if (programm)
        {
            neu.Add($"Betriebsdienst {version}");
        }
        var vorhanden = await w.Dienste.ExistiertAsync(Layout.Betriebsdienst, ct);
        var dienst = await DienstAbgleichenAsync(new DienstDefinition(
            Layout.Betriebsdienst,
            "TW-ERP Betriebsdienst (Updates)",
            Path.Combine(layout.BetriebAktuell, Layout.BetriebExe),
            $"dienst --wurzel \"{layout.Wurzel}\"",
            Konto: null, // SYSTEM bzw. root: muss Dienste steuern und die Sicherungen der Umgebungen schreiben.
            Abhaengig: null,
            Sofortstart: true,
            NeustartNachMs: 5_000,
            Art: Dienstart.Betriebsdienst,
            Schreibt: [layout.Wurzel]), ct);
        if (dienst is not null)
        {
            neu.Add(dienst);
        }
        if (vorhanden && (programm || dienst is not null))
        {
            await w.Dienste.StoppenAsync(Layout.Betriebsdienst, ct);
        }
        return neu;
    }

    /// <summary>Auftrags- und Zustandsordner einer Umgebung; ihr Dienstkonto muss es schon geben.</summary>
    /// <returns>True, wenn sie neu sind.</returns>
    private async Task<bool> AuftragsordnerAnlegenAsync(Umgebungsprofil p, CancellationToken ct)
    {
        var auftraege = Betriebsordner.Auftraege(layout.Betrieb, p.Kennung);
        var zustand = Betriebsordner.Zustand(layout.Betrieb, p.Kennung);
        var neu = !Directory.Exists(auftraege);
        foreach (var ordner in new[] { Path.GetDirectoryName(auftraege)!, Path.GetDirectoryName(zustand)!, auftraege, zustand })
        {
            Directory.CreateDirectory(ordner);
        }
        await w.Rechte.SchuetzenAsync(Path.GetDirectoryName(auftraege)!, ct);
        await w.Rechte.SchuetzenAsync(Path.GetDirectoryName(zustand)!, ct);
        await w.Rechte.AuftragsordnerAsync(auftraege, p.Dienstkonto, ct);
        await w.Rechte.SchuetzenAsync(zustand, ct);
        await w.Rechte.ErlaubenAsync(zustand, p.Dienstkonto, schreiben: false, ct);
        return neu;
    }

    /// <summary>
    /// Kopiert das Programm des Betriebsdienstes in seinen eigenen Ordner, prüft den Start und stellt <c>betrieb/aktuell</c> um.
    /// Der laufende Dienst behält seine geladene Kopie; wirksam wird die neue mit seinem nächsten Start.
    /// </summary>
    /// <returns>True, wenn umgestellt wurde.</returns>
    private async Task<bool> BetriebsprogrammAsync(string release, string version, bool nurNeuer, CancellationToken ct)
    {
        var bisher = w.Verknuepfung.Ziel(layout.BetriebAktuell);
        var bisherige = bisher is null ? null : Path.GetFileName(bisher);
        if (bisherige == version || (nurNeuer && bisherige is not null && !Versionsnummer.IstNeuer(version, bisherige)))
        {
            return false;
        }
        var ziel = Path.Combine(layout.BetriebProgramme, version);
        if (Directory.Exists(ziel))
        {
            Directory.Delete(ziel, recursive: true);
        }
        // Die Oberfläche braucht der Dienst nicht.
        OrdnerKopieren(release, ziel, ohne: "wwwroot");
        await w.Rechte.ProgrammordnerAbsichernAsync(ziel, ct: ct);
        SicherOderWarnung(ziel);
        var gemeldet = await w.Host.BetriebsversionAsync(ziel, ct);
        if (gemeldet != version)
        {
            throw new BetriebsException($"Betriebsdienst {version} meldet Version {gemeldet} – nicht übernommen.");
        }
        w.Verknuepfung.Setzen(layout.BetriebAktuell, ziel);
        // Die bisherige Kopie bleibt für den Notfall, ältere gehen.
        foreach (var alt in Directory.GetDirectories(layout.BetriebProgramme).Where(d => d != ziel && d != bisher))
        {
            Directory.Delete(alt, recursive: true);
        }
        return true;
    }

    /// <summary>
    /// Der Betriebsdienst zieht erst nach, wenn die Version in Prod läuft (ohne Prod: in Dev). So läuft mit SYSTEM-Rechten
    /// nie eine Version, die nur zur Probe eingespielt ist.
    /// </summary>
    /// <returns>True, wenn der Dienst neu starten soll.</returns>
    public async Task<bool> BetriebsdienstNachziehenAsync(CancellationToken ct = default)
    {
        await using var sperre = await SperrenAsync(ct);
        var release = Releaseziel(layout.Aktuell("prod")) ?? Releaseziel(layout.Aktuell("dev"));
        return release is not null && File.Exists(Path.Combine(release, Layout.BetriebExe))
            && await BetriebsprogrammAsync(release, Path.GetFileName(release), nurNeuer: true, ct);
    }

    /// <summary>Aktive und vorige Version je eingerichteter Umgebung.</summary>
    public IReadOnlyList<Umgebungsstand> Umgebungen() =>
        [.. Layout.Kennungen.Where(k => File.Exists(layout.Konfig(k)))
            .Select(k => new Umgebungsstand(k, Path.GetFileName(Releaseziel(layout.Aktuell(k))), Path.GetFileName(Releaseziel(layout.Vorher(k)))))];
}
