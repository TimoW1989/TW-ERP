using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;

namespace TwErp.Kernel.Tests;

/// <summary>Formatregeln der Nummernkreise (Zielmodell „Nummernkreise“): Formatieren, Zurücklesen, Prüfung beim Start.</summary>
public class NummernformatTests
{
    [Theory]
    [InlineData("{N}", 2026, 1, "1")]
    [InlineData("{N}", 2026, 1234, "1234")]
    [InlineData("{JJ}-{N:6}", 2026, 7, "26-000007")]
    [InlineData("{JJ}-{N:6}", 2027, 1234567, "27-1234567")]
    [InlineData("AN{JJJJ}/{N:4}", 2026, 42, "AN2026/0042")]
    [InlineData("K-{N:3}", 2026, 5, "K-005")]
    public void Formatieren_und_zuruecklesen(string format, int jahr, long laufnummer, string text)
    {
        Assert.Equal(text, Nummernformat.Formatieren(format, jahr, laufnummer));
        Assert.Equal(laufnummer, Nummernformat.Laufnummer(format, jahr, text));
    }

    [Theory]
    [InlineData("{JJ}-{N:6}", 2026, "25-000001")]
    [InlineData("{JJ}-{N:6}", 2026, "26-00001")]
    [InlineData("{JJ}-{N:6}", 2026, "26-abc")]
    [InlineData("{JJ}-{N:6}", 2026, "X26-000001")]
    [InlineData("{N}", 2026, "0")]
    [InlineData("{N}", 2026, "012")]
    [InlineData("{N}", 2026, "")]
    public void Fremde_Formate_haben_keine_Laufnummer(string format, int jahr, string text) =>
        Assert.Null(Nummernformat.Laufnummer(format, jahr, text));

    [Fact]
    public void Jahr_und_fester_Anfang()
    {
        Assert.True(Nummernformat.JeJahr("{JJ}-{N:6}"));
        Assert.False(Nummernformat.JeJahr("{N}"));
        Assert.Equal("26-", Nummernformat.Anfang("{JJ}-{N:6}", 2026));
        Assert.Equal("AN2026/", Nummernformat.Anfang("AN{JJJJ}/{N:4}", 2026));
        Assert.Equal("", Nummernformat.Anfang("{N}", 2026));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABC")]
    [InlineData("{N}{N}")]
    [InlineData("{JJ}{JJJJ}{N}")]
    [InlineData("{N:0}")]
    [InlineData("{N:13}")]
    [InlineData("{X}-{N}")]
    [InlineData("{N}}")]
    public void Ungueltige_Formate_werden_erkannt(string format) => Assert.NotNull(Nummernformat.Fehler(format));

    [Theory]
    [InlineData("{N}")]
    [InlineData("{JJ}-{N:6}")]
    [InlineData("AN{JJJJ}/{N:12}")]
    public void Gueltige_Formate(string format) => Assert.Null(Nummernformat.Fehler(format));

    private static readonly Gen<(string Format, int Jahr, long Lauf)> Fall =
        from format in Gen.Elements("{N}", "{JJ}-{N:6}", "AN{JJJJ}/{N:4}", "X{N:1}Y")
        from jahr in Gen.Choose(2000, 2099)
        from lauf in Gen.Choose(1, int.MaxValue)
        select (format, jahr, (long)lauf);

    [Property]
    public Property Zuruecklesen_ergibt_die_Laufnummer() =>
        Prop.ForAll(Fall.ToArbitrary(), f => Nummernformat.Laufnummer(f.Format, f.Jahr, Nummernformat.Formatieren(f.Format, f.Jahr, f.Lauf)) == f.Lauf);

    [Property]
    public Property Formatierte_Nummern_sind_streng_geordnet_nach_Laufnummer() =>
        Prop.ForAll(Fall.ToArbitrary(), f =>
            Nummernformat.Formatieren(f.Format, f.Jahr, f.Lauf) != Nummernformat.Formatieren(f.Format, f.Jahr, f.Lauf + 1));

    private sealed class Modul(ModuleManifest manifest) : IModule
    {
        public ModuleManifest Manifest { get; } = manifest;

        public void RegisterServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration)
        {
        }

        public void MapEndpoints(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder endpoints)
        {
        }
    }

    [Fact]
    public void Katalog_prueft_Kreise_beim_Start()
    {
        static ModuleManifest M(string id, NummernkreisDefinition kreis, NummernkreisDefinition? zweiter = null) =>
            new(id, id, "1", []) { Nummernkreise = zweiter is null ? [kreis] : [kreis, zweiter] };

        var katalog = new ModuleCatalog([new Modul(M("auftrag", new("auftrag.auftrag", "Aufträge", "A{JJ}-{N:5}")))]);
        Assert.Equal("A{JJ}-{N:5}", katalog.Nummernkreise["auftrag.auftrag"].Format);

        Assert.Contains("Form auftrag.<objekt>", Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new Modul(M("auftrag", new("angebot.angebot", "x")))])).Message, StringComparison.Ordinal);
        Assert.Contains("genau ein", Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new Modul(M("auftrag", new("auftrag.auftrag", "x", "A")))])).Message, StringComparison.Ordinal);
        Assert.Contains("mehrfach", Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new Modul(M("auftrag", new("auftrag.auftrag", "x"), new("auftrag.auftrag", "y")))])).Message, StringComparison.Ordinal);
        // Bereiche: Von und Bis zusammen; Kreise desselben Objekts dürfen dieselbe Nummer nie bilden.
        Assert.Equal(2, new ModuleCatalog([new Modul(M("auftrag", new("auftrag.auftrag.inland", "x", "{N}", 1, 9), new("auftrag.auftrag.export", "y", "{N}", 10, 19)))]).Nummernkreise.Count);
        Assert.Contains("überschneiden", Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new Modul(M("auftrag", new("auftrag.auftrag.inland", "x", "{N}", 1, 10), new("auftrag.auftrag.export", "y", "{N}", 10, 19)))])).Message, StringComparison.Ordinal);
        Assert.Contains("ungültig", Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new Modul(M("auftrag", new("auftrag.auftrag", "x", "{N}", 5)))])).Message, StringComparison.Ordinal);
    }
}
