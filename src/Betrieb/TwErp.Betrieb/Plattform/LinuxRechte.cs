using System.Runtime.Versioning;

namespace TwErp.Betrieb.Plattform;

/// <summary>
/// Dateirechte unter Linux: Alles gehört root, ein Dienst bekommt genau die Ordner, die er braucht, über seine Gruppe (lesen) oder als
/// Besitzer (schreiben). Dateien in geschützten Ordnern sind über den Ordner geschützt.
/// </summary>
/// <param name="verwalter">Nur für Tests ohne root: Konto, das wie root gilt.</param>
/// <param name="gruppe">Dessen Gruppe.</param>
[SupportedOSPlatform("linux")]
public sealed class LinuxRechte(uint verwalter = 0, uint gruppe = 0) : IRechte
{
    private const UnixFileMode NurBesitzer = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode Gruppenlesen = UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
    private const UnixFileMode Alle = NurBesitzer | Gruppenlesen | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    /// <summary>Anlegen und Überschreiben eigener Dateien, kein Auflisten; das Sticky-Bit schützt fremde Dateien.</summary>
    private const UnixFileMode NurAnlegen = NurBesitzer | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.StickyBit;

    /// <summary>Nur für Tests: Temp-Ordner liegen unter Ordnern, in denen jeder anlegen darf.</summary>
    internal bool NurInnerhalbDerWurzel { get; init; }

    public Task SchuetzenAsync(string ordner, CancellationToken ct = default)
    {
        // Schon Freigegebenes bleibt freigegeben, sonst käme ein laufender Dienst zwischendurch nicht an seine Dateien.
        var vorher = KeineVerknuepfung(ordner);
        if (Linux.IstDienstkonto(vorher.Benutzer))
        {
            Setzen(ordner, vorher.Benutzer, vorher.Gruppe, NurBesitzer);
        }
        else if (Linux.IstDienstkonto(vorher.Gruppe))
        {
            Setzen(ordner, verwalter, vorher.Gruppe, NurBesitzer | Gruppenlesen);
        }
        else
        {
            var durchgang = vorher.Rechte & (UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            Setzen(ordner, verwalter, gruppe, vorher.Rechte == (NurBesitzer | durchgang) ? vorher.Rechte : NurBesitzer);
        }
        return Task.CompletedTask;
    }

    public Task ErlaubenAsync(string ordner, string konto, bool schreiben, CancellationToken ct = default)
    {
        var dienst = Konto(konto);
        if (schreiben)
        {
            Setzen(ordner, dienst.Benutzer, dienst.Gruppe, NurBesitzer);
        }
        else
        {
            Setzen(ordner, verwalter, dienst.Gruppe, NurBesitzer | Gruppenlesen);
            foreach (var datei in Directory.GetFiles(ordner))
            {
                // Der Ordner allein genügt nicht: Eine beschreibbare Datei ließe sich an Ort und Stelle ändern. Eine eben noch gelistete kann der
                // laufende Betriebsdienst schon ersetzt haben.
                if (Linux.Lesen(datei) is { IstDatei: true } a && (a.Benutzer != verwalter || FremdAenderbar(a)))
                {
                    Setzen(datei, verwalter, gruppe, a.Rechte & ~(UnixFileMode.GroupWrite | UnixFileMode.OtherWrite));
                }
            }
        }
        Durchgang(ordner);
        return Task.CompletedTask;
    }

    /// <summary>Den Datenordner übergibt das Anlegen des Clusters an dessen Benutzer (<see cref="Postgres"/>).</summary>
    public Task PgOrdnerFreigebenAsync(string ordner, CancellationToken ct = default) => Task.CompletedTask;

    public Task PgOrdnerAbsichernAsync(string ordner, CancellationToken ct = default)
    {
        KeineVerknuepfung(ordner);
        File.SetUnixFileMode(ordner, NurBesitzer);
        return Task.CompletedTask;
    }

    public Task<bool> WurzelAbsichernAsync(string wurzel, CancellationToken ct = default)
    {
        var vorher = KeineVerknuepfung(wurzel);
        Setzen(wurzel, verwalter, gruppe, Alle);
        return Task.FromResult(vorher.Benutzer != verwalter || FremdAenderbar(vorher));
    }

    public Task ProgrammordnerAbsichernAsync(string ordner, bool mitInhalt = true, CancellationToken ct = default)
    {
        KeineVerknuepfung(ordner);
        IEnumerable<string> pfade = mitInhalt ? Directory.EnumerateFileSystemEntries(ordner, "*", SearchOption.AllDirectories).Prepend(ordner) : [ordner];
        foreach (var pfad in pfade.ToList())
        {
            var a = KeineVerknuepfung(pfad);
            // Lesen für alle, starten nur, was schon startbar war, ändern nur root.
            var startbar = a.IstOrdner || a.Rechte.HasFlag(UnixFileMode.UserExecute);
            Setzen(pfad, verwalter, gruppe, startbar ? Alle : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
        return Task.CompletedTask;
    }

    public Task AuftragsordnerAsync(string ordner, string konto, CancellationToken ct = default)
    {
        Setzen(ordner, verwalter, Konto(konto).Gruppe, NurAnlegen);
        Durchgang(ordner);
        return Task.CompletedTask;
    }

    public string? UnsichereStelle(string pfad, string? wurzel, bool mitInhalt)
    {
        var voll = Path.GetFullPath(pfad);
        if (Linux.Lesen(voll) is not { } selbst)
        {
            return $"{voll} fehlt";
        }
        if (Beanstandung(voll, selbst) is { } stelle)
        {
            return stelle;
        }
        if (mitInhalt && selbst.IstOrdner)
        {
            foreach (var eintrag in Directory.EnumerateFileSystemEntries(voll, "*", SearchOption.AllDirectories))
            {
                if (Linux.Lesen(eintrag) is not { } a || a.IstVerknuepfung)
                {
                    return $"{eintrag} ist eine Verknüpfung";
                }
                if (Beanstandung(eintrag, a) is { } innen)
                {
                    return innen;
                }
            }
        }
        var grenze = wurzel is null ? null : Path.GetFullPath(wurzel);
        for (var ordner = Path.GetDirectoryName(voll); ordner is not null; ordner = Path.GetDirectoryName(ordner))
        {
            if (NurInnerhalbDerWurzel && grenze is not null && ordner != grenze && !ordner.StartsWith(grenze + "/", StringComparison.Ordinal))
            {
                return null;
            }
            if (Linux.Lesen(ordner) is { } a && Beanstandung(ordner, a) is { } oben)
            {
                return oben;
            }
        }
        return null;
    }

    private string? Beanstandung(string pfad, Linux.Angaben a) =>
        a.Benutzer != verwalter ? $"{pfad} gehört nicht dem Systemverwalter root"
        : !a.IstVerknuepfung && FremdAenderbar(a) ? $"{pfad} dürfen auch andere Benutzer ändern"
        : null;

    private bool FremdAenderbar(Linux.Angaben a) =>
        a.Rechte.HasFlag(UnixFileMode.OtherWrite) || (a.Rechte.HasFlag(UnixFileMode.GroupWrite) && a.Gruppe != gruppe);

    /// <summary>Damit der Dienst bis zu seinem Ordner kommt, darf jeder die Ordner darüber durchqueren, aber nicht auflisten.</summary>
    private static void Durchgang(string ordner)
    {
        for (var oben = Path.GetDirectoryName(Path.GetFullPath(ordner)); oben is not null; oben = Path.GetDirectoryName(oben))
        {
            var rechte = File.GetUnixFileMode(oben);
            if (!rechte.HasFlag(UnixFileMode.OtherExecute))
            {
                File.SetUnixFileMode(oben, rechte | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            }
        }
    }

    /// <summary>Beim Setzen des Besitzers verliert eine Datei ihre Rechte nicht, deshalb erst der Besitzer.</summary>
    private static void Setzen(string pfad, uint besitzer, uint besitzergruppe, UnixFileMode rechte)
    {
        var vorher = KeineVerknuepfung(pfad);
        if (vorher.Benutzer != besitzer || vorher.Gruppe != besitzergruppe)
        {
            Linux.BesitzerSetzen(pfad, besitzer, besitzergruppe);
        }
        if (vorher.Rechte != rechte)
        {
            File.SetUnixFileMode(pfad, rechte);
        }
    }

    private static Linux.Angaben KeineVerknuepfung(string pfad) =>
        Linux.Lesen(pfad) switch
        {
            null => throw new BetriebsException($"{pfad} fehlt."),
            { IstVerknuepfung: true } => throw new BetriebsException($"{pfad} ist eine Verknüpfung. Sie gehört nicht zu TW-ERP – bitte prüfen und entfernen."),
            { } a => a,
        };

    private static (uint Benutzer, uint Gruppe) Konto(string name) =>
        Linux.Konto(name) ?? throw new BetriebsException($"Systembenutzer {name} fehlt.");
}

/// <summary>
/// Liest Auftragsdateien unter Linux mit derselben Vorsicht wie <see cref="WindowsAuftragsablage"/>: ohne Verknüpfungen zu folgen, geprüft am
/// offenen Deskriptor – gewöhnliche Datei mit genau einem Verweis –, und erst, wenn der Host sie fertig geschrieben hat.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxAuftragsablage : IAuftragsablage
{
    /// <summary>Zwischen Anlegen und Schreiben ist die Datei leer; bleibt sie es, ist sie kein Auftrag.</summary>
    private static readonly TimeSpan Leer = TimeSpan.FromSeconds(5);

    public byte[]? Lesen(string datei, int maxBytes)
    {
        using var handle = Linux.OhneFolgenOeffnen(datei);
        if (handle.IsInvalid)
        {
            return System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == Linux.FehlerNichtGefunden ? null : throw new BetriebsException("keine gewöhnliche Datei (Verknüpfung oder Mehrfachverweis)");
        }
        var a = Linux.Lesen(handle);
        if (!a.IstDatei || a.Verweise != 1)
        {
            throw new BetriebsException("keine gewöhnliche Datei (Verknüpfung oder Mehrfachverweis)");
        }
        if ((a.Groesse == 0 && DateTimeOffset.UtcNow - a.Geaendert < Leer) || !Linux.Sperren(handle))
        {
            return null;
        }
        var puffer = new byte[maxBytes + 1];
        return puffer[..RandomAccess.Read(handle, puffer, 0)];
    }
}
