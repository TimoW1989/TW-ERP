using System.Text.Json;
using TwErp.Betrieb.Vertrag;

namespace TwErp.Betrieb;

/// <summary>Was der Betriebsdienst über einen Neustart hinweg wissen muss.</summary>
/// <param name="SicherungSeit">Seit wann der Dienst je Umgebung nächtliche Sicherungen erwartet; ältere Versionen kennen das Feld nicht.</param>
public sealed record Dienstgedaechtnis(
    Dictionary<string, DateTimeOffset> Erledigt, Dictionary<string, Laufstand> Laeufe, Versionspruefung Pruefung, Dictionary<string, DateTimeOffset>? SicherungSeit = null)
{
    public static Dienstgedaechtnis Leer() => new(new(StringComparer.Ordinal), new(StringComparer.Ordinal), Versionspruefung.Leer);
}

/// <summary>
/// Betriebsdienst (Update über die Oberfläche): nimmt Aufträge aus den Auftragsordnern der Umgebungen an, prüft sie und führt sie
/// mit <see cref="Betriebsablauf"/> aus. Er läuft mit hohen Rechten und vertraut dem Host nicht: Der Auftrag nennt nur Version und
/// Umgebung; Bezugsquelle, Pfade und Freigaberegel kommen von hier. Ein Durchlauf (<see cref="TaktAsync"/>) arbeitet alles
/// nacheinander ab, es läuft also nie mehr als ein Update.
/// </summary>
public sealed class Betriebsdienst
{
    /// <summary>Mehr Dateien je Durchlauf und Umgebung sieht der Dienst nicht an.</summary>
    private const int HoechstensDateien = 50;

    private const string Verfallen = "verfallen";

    private static readonly TimeSpan Zukunft = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Pruefabstand = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Wiederholung = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DevAbstand = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Lebenszeichen = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly Layout _layout;
    private readonly Werkzeuge _w;
    private readonly Dienstkonfiguration _konfig;
    private readonly IVeroeffentlichungen _quelle;
    private readonly IAuftragsablage _ablage;
    private readonly string _version;
    private readonly Action<string> _melde;
    private readonly Betriebsablauf _ablauf;
    private Dienstgedaechtnis _gedaechtnis;
    private readonly Dictionary<string, Task> _haengt = [];
    private readonly Lock _schreiben = new();

    private string? _laufend;
    private string? _stoerung;
    private bool _gestartet;
    private DateTimeOffset _naechsterStartwaechter;
    private DateTimeOffset _naechstesLebenszeichen;
    private DateTimeOffset _letzteAbfrage;
    private DateTimeOffset _naechsterDevAbgleich;

    /// <param name="version">Version des laufenden Dienstprogramms (Anzeige, Selbstaktualisierung).</param>
    /// <param name="melde">Zeile für das Protokoll des Dienstes.</param>
    public Betriebsdienst(Layout layout, Werkzeuge werkzeuge, Dienstkonfiguration konfig, IVeroeffentlichungen quelle, IAuftragsablage ablage, string version, Action<string> melde)
    {
        _layout = layout;
        _w = werkzeuge with { RechteStreng = true };
        _konfig = konfig;
        _quelle = quelle;
        _ablage = ablage;
        _version = version;
        _melde = melde;
        _gedaechtnis = GedaechtnisLaden();
        _ablauf = new Betriebsablauf(layout, _w, melde) { Fortschritt = Fortschritt };
    }

    /// <summary>Höchstdauer für das Lesen einer Auftragsdatei: wer sie offen hält, soll den Dienst nicht anhalten können.</summary>
    public TimeSpan Lesezeit { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Ein Durchlauf: aufräumen, Aufträge ausführen, Zustand schreiben.</summary>
    /// <returns>True, wenn der Dienst sich beenden und mit der neuen Programmkopie neu starten soll.</returns>
    public async Task<bool> TaktAsync(CancellationToken ct = default)
    {
        var jetzt = _w.Zeit.GetUtcNow();
        if (jetzt >= _naechsterStartwaechter || !_gestartet)
        {
            _naechsterStartwaechter = jetzt + Wiederholung;
            _stoerung = await StartwaechterAsync(ct);
            var ersterDurchlauf = !_gestartet;
            _gestartet = true;
            if (ersterDurchlauf && _stoerung is null && await NachziehenAsync(ct))
            {
                ZustandSchreiben();
                return true;
            }
        }
        if (jetzt >= _naechsterDevAbgleich)
        {
            _naechsterDevAbgleich = jetzt + DevAbstand;
            await DevAbgleichenAsync(ct);
        }
        SicherungErwarten(jetzt);
        var gearbeitet = false;
        foreach (var kennung in Layout.Kennungen.Where(Eingerichtet))
        {
            gearbeitet |= await UmgebungAsync(kennung, ct);
        }
        if (gearbeitet || jetzt >= _naechstesLebenszeichen)
        {
            ZustandSchreiben();
            _naechstesLebenszeichen = _w.Zeit.GetUtcNow() + Lebenszeichen;
        }
        return gearbeitet && _stoerung is null && await NachziehenAsync(ct);
    }

    private bool Eingerichtet(string kennung) =>
        File.Exists(_layout.Konfig(kennung)) && Directory.Exists(Betriebsordner.Auftraege(_layout.Betrieb, kennung));

    /// <summary>
    /// Merkt, seit wann es eine Umgebung gibt: Vor der ersten Nacht fehlt keine Sicherung, danach schon. Eine entfernte und neu eingerichtete
    /// Umgebung beginnt von vorn.
    /// </summary>
    private void SicherungErwarten(DateTimeOffset jetzt)
    {
        if (_w.Server is null)
        {
            return;
        }
        var seit = _gedaechtnis.SicherungSeit ?? [];
        var neu = Layout.Kennungen.Where(Eingerichtet).ToDictionary(k => k, k => seit.TryGetValue(k, out var bisher) ? bisher : jetzt, StringComparer.Ordinal);
        if (neu.Count == seit.Count && neu.Keys.All(seit.ContainsKey))
        {
            return;
        }
        lock (_schreiben)
        {
            _gedaechtnis = _gedaechtnis with { SicherungSeit = neu };
        }
        try
        {
            GedaechtnisSchreiben();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nur die Anzeige: Aufträge gehen trotzdem. Nach einem Neustart zählt die Frist von vorn.
            _melde($"Gedächtnis nicht geschrieben ({e.GetType().Name}).");
        }
    }

    // ---------- Startwächter ----------

    /// <summary>
    /// Räumt Läufe auf, die ein Stromausfall oder das Beenden des Dienstes unterbrochen hat, und schließt sie im Gedächtnis ab.
    /// Klappt es nicht (z. B. Datenbank fährt noch hoch), nimmt der Dienst keine Updates an und versucht es erneut.
    /// </summary>
    /// <returns>Störung in Klartext oder null.</returns>
    private async Task<string?> StartwaechterAsync(CancellationToken ct)
    {
        foreach (var kennung in Layout.Kennungen.Where(k => File.Exists(_layout.Konfig(k))))
        {
            var offen = _gedaechtnis.Laeufe.TryGetValue(kennung, out var lauf) && lauf.Ende is null;
            try
            {
                _laufend = offen ? kennung : null;
                var aufgeraeumt = await _ablauf.StartwaechterAsync(kennung, ct);
                if (!offen)
                {
                    continue;
                }
                var aktiv = _ablauf.Umgebungen().First(u => u.Kennung == kennung).Aktiv;
                Beenden(kennung, aktiv == lauf!.Auf
                    ? (Laufergebnis.Erfolgreich, null)
                    : aufgeraeumt
                        ? (Laufergebnis.Rueckfall, lauf.Grund ?? "Das Update wurde unterbrochen (z. B. Stromausfall). Der vorige Stand ist wiederhergestellt.")
                        : (Laufergebnis.Unveraendert, "Das Update wurde unterbrochen, bevor etwas geändert war."));
            }
            catch (BetriebsException e) when (e.ExitCode == Betriebsablauf.ExitGesperrt)
            {
                return "Es läuft gerade ein Vorgang von Hand (twerp-betrieb).";
            }
#pragma warning disable CA1031 // Der Dienst bleibt am Leben und versucht es erneut; die Ursache steht im Protokoll und in der Störung.
            catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
            {
                _melde($"Aufräumen in {kennung.ToUpperInvariant()} gescheitert: {Einzeilig(e.Message)}");
                return $"Ein unterbrochenes Update in {kennung.ToUpperInvariant()} ließ sich noch nicht aufräumen: {Einzeilig(e.Message)}";
            }
            finally
            {
                _laufend = null;
            }
        }
        return null;
    }

    private async Task<bool> NachziehenAsync(CancellationToken ct)
    {
        try
        {
            if (!await _ablauf.BetriebsdienstNachziehenAsync(ct))
            {
                return false;
            }
            _melde("Betriebsdienst startet mit neuer Version neu.");
            return true;
        }
#pragma warning disable CA1031 // Die laufende Version arbeitet weiter; der nächste Versuch kommt nach dem nächsten Update oder Neustart.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _melde("Betriebsdienst nicht aktualisiert: " + Einzeilig(e.Message));
            return false;
        }
    }

    /// <summary>Läuft DEV auf einer anderen Maschine, kennt die Oberfläche von PROD so die dort erprobten Versionen.</summary>
    private async Task DevAbgleichenAsync(CancellationToken ct)
    {
        try
        {
            await _ablauf.DevAbgleichenAsync(ct);
        }
        catch (BetriebsException e) when (e.ExitCode == Betriebsablauf.ExitGesperrt)
        {
            // Ein Vorgang von Hand läuft: beim nächsten Mal.
        }
#pragma warning disable CA1031 // Nur die Freigabe neuer Versionen hängt daran; der Dienst arbeitet weiter.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _melde("DEV auf der anderen Maschine nicht abgefragt: " + Einzeilig(e.Message));
        }
    }

    // ---------- Aufträge ----------

    /// <returns>True, wenn ein Auftrag bearbeitet wurde.</returns>
    private async Task<bool> UmgebungAsync(string kennung, CancellationToken ct)
    {
        if (_haengt.TryGetValue(kennung, out var haengt))
        {
            if (!haengt.IsCompleted)
            {
                return false;
            }
            _haengt.Remove(kennung);
        }
        var ordner = Betriebsordner.Auftraege(_layout.Betrieb, kennung);
        var gearbeitet = false;
        foreach (var datei in Directory.EnumerateFiles(ordner).Take(HoechstensDateien).ToList())
        {
            byte[]? inhalt;
            try
            {
                var lesen = Task.Run(() => _ablage.Lesen(datei, Auftragsformat.MaxBytes), ct);
                try
                {
                    inhalt = await lesen.WaitAsync(Lesezeit, ct);
                }
                catch (TimeoutException)
                {
                    _melde($"Auftragsordner {kennung.ToUpperInvariant()}: Datei lässt sich nicht lesen, sie wird festgehalten.");
                    _haengt[kennung] = lesen.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
                    return gearbeitet;
                }
            }
            catch (BetriebsException e)
            {
                Entfernen(datei);
                _melde($"Auftrag {kennung.ToUpperInvariant()} verworfen: {e.Message}");
                continue;
            }
            if (inhalt is null)
            {
                continue; // Der Host schreibt noch: im nächsten Durchlauf.
            }
            var (auftrag, grund) = Auftragsformat.Lesen(inhalt, Path.GetFileName(datei));
            grund ??= auftrag!.Umgebung != kennung ? "Umgebung passt nicht zum Auftragsordner" : Verfall(auftrag);
            // Vor der Ausführung merken und löschen: bricht der Dienst mittendrin ab, läuft derselbe Auftrag nicht noch einmal.
            if (grund is null)
            {
                _gedaechtnis.Erledigt[auftrag!.Kennung] = auftrag.Zeitpunkt;
                GedaechtnisSchreiben();
            }
            if (!Entfernen(datei))
            {
                continue;
            }
            gearbeitet = true;
            if (grund is not null)
            {
                _melde($"Auftrag {kennung.ToUpperInvariant()} verworfen: {grund}");
                if (grund is Verfallen && auftrag!.Art == Auftragsart.Aktualisieren)
                {
                    LaufSetzen(kennung, new Laufstand(auftrag.Kennung, kennung, null, auftrag.Version, auftrag.Benutzer, auftrag.Zeitpunkt, Updateschritt.Holen));
                    Beenden(kennung, (Laufergebnis.Abgelehnt, "Der Auftrag ist verfallen, bevor der Betriebsdienst ihn ausführen konnte."));
                }
                continue;
            }
            if (auftrag!.Art == Auftragsart.Pruefen)
            {
                await VersionenPruefenAsync(ct);
            }
            else
            {
                await AktualisierenAsync(auftrag, ct);
            }
        }
        return gearbeitet;
    }

    private string? Verfall(Updateauftrag auftrag)
    {
        var alter = _w.Zeit.GetUtcNow() - auftrag.Zeitpunkt;
        return _gedaechtnis.Erledigt.ContainsKey(auftrag.Kennung) ? "Kennung schon ausgeführt"
            : alter > TimeSpan.FromMinutes(_konfig.AuftragGueltigMinuten) ? Verfallen
            : alter < -Zukunft ? "Zeitpunkt liegt in der Zukunft"
            : null;
    }

    private bool Entfernen(string datei)
    {
        try
        {
            File.Delete(datei);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _melde($"Auftragsdatei nicht löschbar ({e.GetType().Name}), nicht ausgeführt.");
            return false;
        }
    }

    private async Task AktualisierenAsync(Updateauftrag auftrag, CancellationToken ct)
    {
        var kennung = auftrag.Umgebung;
        string? von = null;
        string? ablehnung;
        try
        {
            von = _ablauf.Umgebungen().First(u => u.Kennung == kennung).Aktiv;
            ablehnung = Ablehnung(auftrag, von);
        }
        catch (BetriebsException e)
        {
            ablehnung = e.Message;
        }
        LaufSetzen(kennung, new Laufstand(auftrag.Kennung, kennung, von, auftrag.Version, auftrag.Benutzer, _w.Zeit.GetUtcNow(), Updateschritt.Holen));
        if (ablehnung is not null)
        {
            _melde($"Update {kennung.ToUpperInvariant()} auf {auftrag.Version} (Auftrag von {auftrag.Benutzer}) abgelehnt: {ablehnung}");
            Beenden(kennung, (Laufergebnis.Abgelehnt, ablehnung));
            return;
        }
        GedaechtnisSchreiben();
        _melde($"Update {kennung.ToUpperInvariant()}: {von} → {auftrag.Version}, Auftrag von {auftrag.Benutzer}");
        _laufend = kennung;
        try
        {
            await _ablauf.AktualisierenAsync(kennung, auftrag.Version, ohneDev: false, erneut: false, ct);
            Beenden(kennung, (Laufergebnis.Erfolgreich, null));
        }
#pragma warning disable CA1031 // Jeder Fehler wird zum Ergebnis des Laufs; abgebrochen wird nur mit dem Dienst.
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _melde("Update gescheitert: " + Einzeilig(e.Message));
            if (File.Exists(_layout.UpdateLaeuft(kennung)))
            {
                // Auch der Rückfall ist gescheitert: der Lauf bleibt offen, der Startwächter wiederholt ihn gleich.
                _naechsterStartwaechter = DateTimeOffset.MinValue;
                _stoerung = "Der Rückfall auf den vorigen Stand läuft noch: " + Einzeilig(e.Message);
                LaufSetzen(kennung, _gedaechtnis.Laeufe[kennung] with { Schritt = Updateschritt.Rueckfall, Grund = Einzeilig(e.Message) });
                GedaechtnisSchreiben();
                ZustandSchreiben();
                return;
            }
            Beenden(kennung, ((e as BetriebsException)?.ExitCode == Betriebsablauf.ExitRueckfall ? Laufergebnis.Rueckfall : Laufergebnis.Unveraendert, Einzeilig(e.Message)));
        }
        finally
        {
            _laufend = null;
        }
    }

    /// <summary>Fachliche Prüfung vor dem Lauf. Sie gilt unabhängig davon, was der Host dem Benutzer angezeigt hat.</summary>
    private string? Ablehnung(Updateauftrag auftrag, string? aktiv) =>
        _stoerung is not null ? _stoerung
        : aktiv is null ? "Umgebung ist nicht eingerichtet."
        : !Versionsnummer.IstNeuer(auftrag.Version, aktiv) ? $"Version {auftrag.Version} ist nicht neuer als die aktive {aktiv}."
        : Freigaben.Laden(_layout.Freigaben).Ablehnung(auftrag.Umgebung, auftrag.Version, ohneDev: false, erneut: false)
            ?? UnsichereOrdner(auftrag.Umgebung);

    private string? UnsichereOrdner(string kennung)
    {
        var stelle = new[] { _layout.Releases, _layout.KonfigOrdner(kennung), _layout.Betrieb }
            .Select(o => _w.Rechte.UnsichereStelle(o, _layout.Wurzel, mitInhalt: false)).FirstOrDefault(s => s is not null)
            ?? (_konfig.PgBin is { } bin ? _w.Rechte.UnsichereStelle(Path.Combine(bin, OperatingSystem.IsWindows() ? "pg_restore.exe" : "pg_restore"), null, mitInhalt: false) : null);
        return stelle is null ? null : $"Unsichere Dateirechte: {stelle}. Als Administrator „twerp-betrieb einrichten“ ausführen.";
    }

    private async Task VersionenPruefenAsync(CancellationToken ct)
    {
        var jetzt = _w.Zeit.GetUtcNow();
        var bisher = _gedaechtnis.Pruefung;
        Versionspruefung neu;
        if (!_konfig.VersionspruefungErlaubt)
        {
            neu = bisher with { Versuch = jetzt, Fehler = "Die Versionsprüfung ist in den Einstellungen des Betriebsdienstes abgeschaltet." };
        }
        else if (jetzt - _letzteAbfrage < Pruefabstand)
        {
            // Eben erst gefragt: der Stand gilt noch, die Bezugsquelle bleibt in Ruhe.
            neu = bisher with { Versuch = jetzt };
        }
        else
        {
            _letzteAbfrage = jetzt;
            try
            {
                neu = new Versionspruefung(jetzt, jetzt, null, await _quelle.LadenAsync(ct));
            }
            catch (BetriebsException e)
            {
                neu = bisher with { Versuch = jetzt, Fehler = e.Message };
            }
        }
        _gedaechtnis = _gedaechtnis with { Pruefung = neu };
        GedaechtnisSchreiben();
    }

    // ---------- Zustand ----------

    private void Fortschritt(string schritt)
    {
        if (_laufend is { } kennung && _gedaechtnis.Laeufe.TryGetValue(kennung, out var lauf))
        {
            LaufSetzen(kennung, lauf with { Schritt = schritt });
            ZustandSchreiben();
        }
    }

    /// <summary>Unter der Sperre, weil das Lebenszeichen den Lauf aus einem anderen Faden liest.</summary>
    private void LaufSetzen(string kennung, Laufstand lauf)
    {
        lock (_schreiben)
        {
            _gedaechtnis.Laeufe[kennung] = lauf;
        }
    }

    private void Beenden(string kennung, (string Ergebnis, string? Grund) ausgang)
    {
        LaufSetzen(kennung, _gedaechtnis.Laeufe[kennung] with { Ende = _w.Zeit.GetUtcNow(), Ergebnis = ausgang.Ergebnis, Grund = ausgang.Grund });
        GedaechtnisSchreiben();
        ZustandSchreiben();
    }

    /// <summary>Lebenszeichen während eines langen Schritts; der Takt selbst wartet dann auf das Update.</summary>
    public void LebenszeichenSchreiben() => ZustandSchreiben();

    private void ZustandSchreiben()
    {
        lock (_schreiben)
        {
            IReadOnlyList<Umgebungsstand> umgebungen;
            List<string> inDev;
            var stoerung = _stoerung;
            try
            {
                umgebungen = _ablauf.Umgebungen();
                var freigaben = Freigaben.Laden(_layout.Freigaben);
                inDev = [.. freigaben.Versionen.Keys.Where(v => Versionsnummer.IstGueltig(v) && freigaben.Ablehnung("prod", v, ohneDev: false, erneut: false) is null)];
            }
            catch (Exception e) when (e is BetriebsException or IOException or JsonException or UnauthorizedAccessException)
            {
                (umgebungen, inDev, stoerung) = ([], [], stoerung ?? Einzeilig(e.Message));
            }
            foreach (var kennung in Layout.Kennungen.Where(Eingerichtet))
            {
                var zustand = new Betriebszustand(Zustandsformat.Nummer, _w.Zeit.GetUtcNow(), _version, umgebungen, inDev,
                    _gedaechtnis.Pruefung, stoerung, _gedaechtnis.Laeufe.GetValueOrDefault(kennung),
                    _ablauf.NaechtlicheSicherung(kennung, _gedaechtnis.SicherungSeit?.TryGetValue(kennung, out var seit) == true ? seit : null), _ablauf.Zertifikatlaufzeit(kennung));
                try
                {
                    Betriebsablauf.Ersetzen(Betriebsordner.Zustandsdatei(_layout.Betrieb, kennung), Zustandsformat.Schreiben(zustand));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Nur die Anzeige: ein Update darf daran nicht scheitern.
                    _melde($"Zustand {kennung} nicht geschrieben ({e.GetType().Name}).");
                }
            }
        }
    }

    private Dienstgedaechtnis GedaechtnisLaden()
    {
        try
        {
            if (File.Exists(_layout.BetriebGedaechtnis) && JsonSerializer.Deserialize<Dienstgedaechtnis>(File.ReadAllText(_layout.BetriebGedaechtnis)) is
                { Erledigt: not null, Laeufe: not null, Pruefung.Versionen: not null } g)
            {
                return g;
            }
        }
        catch (JsonException)
        {
            _melde("Gedächtnis des Betriebsdienstes unlesbar, beginnt leer.");
        }
        return Dienstgedaechtnis.Leer();
    }

    private void GedaechtnisSchreiben()
    {
        // Kennungen nur so lange behalten, wie ein Auftrag mit ihr überhaupt gültig sein könnte.
        var grenze = _w.Zeit.GetUtcNow() - TimeSpan.FromDays(1);
        foreach (var alt in _gedaechtnis.Erledigt.Where(e => e.Value < grenze).Select(e => e.Key).ToList())
        {
            _gedaechtnis.Erledigt.Remove(alt);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_layout.BetriebGedaechtnis)!);
        Betriebsablauf.Ersetzen(_layout.BetriebGedaechtnis, JsonSerializer.SerializeToUtf8Bytes(_gedaechtnis, Json));
    }

    private static string Einzeilig(string text)
    {
        var zeile = string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return zeile.Length > 500 ? zeile[..500] + " …" : zeile;
    }
}
