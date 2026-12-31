using System.Runtime.Versioning;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb.Tests;

/// <summary>Nur unter Linux (Besitzer, Rechte, Dateiarten); braucht kein root.</summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Dateirechte dieser Art gibt es nur unter Linux.";
        }
    }
}

/// <summary>Echte Dateirechte in einem Temp-Ordner; das eigene Konto spielt root. Das Zusammenspiel mit echten Benutzern prüft server.yml.</summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxRechteTests : IDisposable
{
    private const UnixFileMode NurBesitzer = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly string _ordner = Path.Combine(Path.GetTempPath(), $"twerp-rechte-{Guid.NewGuid():N}");
    private readonly LinuxAuftragsablage _ablage = new();

    public LinuxRechteTests() => Directory.CreateDirectory(_ordner);

    public void Dispose() => Directory.Delete(_ordner, recursive: true);

    private LinuxRechte Rechte()
    {
        var ich = Linux.Lesen(_ordner)!.Value;
        return new LinuxRechte(ich.Benutzer, ich.Gruppe) { NurInnerhalbDerWurzel = true };
    }

    private string Datei(string name, string inhalt = "x", UnixFileMode rechte = UnixFileMode.UserRead | UnixFileMode.UserWrite)
    {
        var pfad = Path.Combine(_ordner, name);
        Directory.CreateDirectory(Path.GetDirectoryName(pfad)!);
        File.WriteAllText(pfad, inhalt);
        File.SetUnixFileMode(pfad, rechte);
        return pfad;
    }

    [LinuxFact]
    public async Task Programmordner_ist_danach_fuer_alle_lesbar_und_nur_fuer_root_aenderbar()
    {
        var programm = Datei("bin/start", rechte: (UnixFileMode)0b111_111_111);
        var daten = Datei("bin/daten", rechte: (UnixFileMode)0b110_110_110);
        Assert.Contains("ändern", Rechte().UnsichereStelle(Path.Combine(_ordner, "bin"), _ordner, mitInhalt: true), StringComparison.Ordinal);

        await Rechte().ProgrammordnerAbsichernAsync(Path.Combine(_ordner, "bin"));

        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(programm));
        Assert.Equal((UnixFileMode)0b110_100_100, File.GetUnixFileMode(daten));
        Assert.Null(Rechte().UnsichereStelle(Path.Combine(_ordner, "bin"), _ordner, mitInhalt: true));
    }

    [LinuxFact]
    public async Task Verknuepfungen_in_Programmordnern_werden_abgelehnt()
    {
        Datei("bin/echt");
        File.CreateSymbolicLink(Path.Combine(_ordner, "bin", "falsch"), "/etc/passwd");

        await Assert.ThrowsAsync<BetriebsException>(() => Rechte().ProgrammordnerAbsichernAsync(Path.Combine(_ordner, "bin")));
        Assert.Contains("Verknüpfung", Rechte().UnsichereStelle(Path.Combine(_ordner, "bin"), _ordner, mitInhalt: true), StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Schuetzen_nimmt_allen_anderen_den_Zugriff()
    {
        File.SetUnixFileMode(_ordner, (UnixFileMode)0b111_111_111);

        await Rechte().SchuetzenAsync(_ordner);

        Assert.Equal(NurBesitzer, File.GetUnixFileMode(_ordner));
    }

    [LinuxFact]
    public async Task Lesen_erlauben_nimmt_das_Recht_zu_aendern_auch_von_den_Dateien()
    {
        var konfig = Datei("konfig/twerp.json", rechte: (UnixFileMode)0b110_110_110);

        await Rechte().ErlaubenAsync(Path.Combine(_ordner, "konfig"), Environment.UserName, schreiben: false);

        Assert.Equal((UnixFileMode)0b110_100_100, File.GetUnixFileMode(konfig));
        Assert.Equal((UnixFileMode)0b111_101_000, File.GetUnixFileMode(Path.Combine(_ordner, "konfig")));
    }

    [LinuxFact]
    public async Task Offene_Wurzel_wird_gemeldet_und_geschlossen()
    {
        File.SetUnixFileMode(_ordner, (UnixFileMode)0b111_111_111);

        Assert.True(await Rechte().WurzelAbsichernAsync(_ordner));
        Assert.False(await Rechte().WurzelAbsichernAsync(_ordner));
    }

    [LinuxFact]
    public void Fremder_Besitzer_faellt_auf() =>
        Assert.Contains("gehört nicht", new LinuxRechte(4_242_424, 4_242_424).UnsichereStelle(_ordner, _ordner, mitInhalt: false), StringComparison.Ordinal);

    [LinuxFact]
    public void Auftrag_wird_nur_als_gewoehnliche_Datei_gelesen()
    {
        var gut = Datei("auftrag", "inhalt");
        Assert.Equal("inhalt"u8.ToArray(), _ablage.Lesen(gut, 100));
        Assert.Equal(4, _ablage.Lesen(gut, 3)!.Length);
        Assert.Null(_ablage.Lesen(gut + ".fehlt", 100));

        var link = Path.Combine(_ordner, "link");
        File.CreateSymbolicLink(link, gut);
        Assert.Throws<BetriebsException>(() => _ablage.Lesen(link, 100));
        Assert.Throws<BetriebsException>(() => _ablage.Lesen(_ordner, 100));

        System.Diagnostics.Process.Start("ln", [gut, Path.Combine(_ordner, "zweiter")]).WaitForExit();
        Assert.Throws<BetriebsException>(() => _ablage.Lesen(gut, 100));
    }

    [LinuxFact]
    public void Eine_Pipe_haelt_den_Dienst_nicht_an()
    {
        var pipe = Path.Combine(_ordner, "pipe");
        System.Diagnostics.Process.Start("mkfifo", [pipe]).WaitForExit();

        Assert.Throws<BetriebsException>(() => _ablage.Lesen(pipe, 100));
    }

    [LinuxFact]
    public void Halb_geschriebener_Auftrag_wartet()
    {
        var datei = Path.Combine(_ordner, "auftrag");
        using (var strom = new FileStream(datei, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            Assert.Null(_ablage.Lesen(datei, 100));
            strom.Write("halb"u8);
            strom.Flush();
            Assert.Null(_ablage.Lesen(datei, 100));
        }
        Assert.Equal("halb"u8.ToArray(), _ablage.Lesen(datei, 100));
    }
}
