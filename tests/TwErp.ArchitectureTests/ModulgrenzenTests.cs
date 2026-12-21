using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TwErp.Fertigungsplanung;
using TwErp.Kalkulation;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.ArchitectureTests;

/// <summary>
/// Regeln des modularen Monolithen. Sie sichern, dass Module einzeln lizenzierbar
/// und austauschbar bleiben.
/// </summary>
public class ModulgrenzenTests
{
    private static readonly Assembly Kernel = typeof(IModule).Assembly;

    /// <summary>Persistenz des Kerns (Basis-DbContext, Mandantenstamm). Gehört zum Kern.</summary>
    private static readonly Assembly KernelData = typeof(ModulDbContext).Assembly;

    private static readonly string[] Kernassemblies = [Kernel.GetName().Name!, KernelData.GetName().Name!];

    /// <summary>Alle Fachmodule. Neue Module hier eintragen.</summary>
    private static readonly string[] Fachmodulnamen =
    [
        typeof(KalkulationModule).Assembly.GetName().Name!,
        typeof(FertigungsplanungModule).Assembly.GetName().Name!,
    ];

    public static TheoryData<string> Fachmodule => [.. Fachmodulnamen];

    [Theory]
    [MemberData(nameof(Fachmodule))]
    public void Fachmodul_referenziert_nur_den_Kern(string modul)
    {
        var assembly = Assembly.Load(modul);
        var verboten = assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("TwErp.", StringComparison.Ordinal))
            .Where(n => !Kernassemblies.Contains(n) && !n.StartsWith(modul + ".Contracts", StringComparison.Ordinal))
            .ToList();

        Assert.True(verboten.Count == 0, $"{modul} referenziert {string.Join(", ", verboten)}. Module sprechen nur über den Kern oder öffentliche Contracts miteinander.");
    }

    [Fact]
    public void Kern_kennt_kein_Fachmodul()
    {
        var fachlich = Kernel.GetReferencedAssemblies()
            .Where(a => a.Name!.StartsWith("TwErp.", StringComparison.Ordinal))
            .Select(a => a.Name)
            .ToList();

        Assert.Empty(fachlich);
    }

    [Fact]
    public void Kernpersistenz_kennt_nur_den_Kern()
    {
        var referenzen = KernelData.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("TwErp.", StringComparison.Ordinal))
            .ToList();

        Assert.Equal([Kernel.GetName().Name!], referenzen);
    }

    [Fact]
    public void Kern_selbst_bleibt_persistenzfrei()
    {
        var persistenz = Kernel.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) || n.StartsWith("Npgsql", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(persistenz);
    }

    [Theory]
    [MemberData(nameof(Fachmodule))]
    public void Domain_der_Fachmodule_ist_persistenzfrei(string modul)
    {
        var domaene = Assembly.Load(modul).GetTypes()
            .Where(t => t.Namespace?.EndsWith(".Domain", StringComparison.Ordinal) == true)
            .ToList();
        Assert.NotEmpty(domaene);

        static bool IstPersistenz(Type t) => t.Assembly.GetName().Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || t.Assembly.GetName().Name!.StartsWith("Npgsql", StringComparison.Ordinal)
            || t.Assembly == KernelData;

        var verstoesse = domaene.SelectMany(t =>
                t.GetProperties().Select(p => p.PropertyType)
                    .Concat(t.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType))
                    .Concat(t.GetInterfaces())
                    .Concat(t.GetCustomAttributes(inherit: true).Select(a => a.GetType()))
                    .Where(IstPersistenz)
                    .Select(x => $"{t.Name} -> {x.Name}"))
            .ToList();

        Assert.True(verstoesse.Count == 0, $"Domain-Typen hängen an Persistenz: {string.Join(", ", verstoesse)}");
    }

    /// <summary>Alle DbContexts von Kern und Fachmodulen mit der Kennung, die ihr Schema sein muss.</summary>
    public static TheoryData<string, string> DbContexte()
    {
        var daten = new TheoryData<string, string> { { typeof(KernDbContext).AssemblyQualifiedName!, KernDbContext.LogischerName } };
        foreach (var modul in Fachmodulnamen)
        {
            var assembly = Assembly.Load(modul);
            var kennung = assembly.GetTypes()
                .Where(t => typeof(IModule).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
                .Select(t => ((IModule)Activator.CreateInstance(t)!).Manifest.Id)
                .Single();
            foreach (var kontext in assembly.GetTypes().Where(t => typeof(ModulDbContext).IsAssignableFrom(t) && !t.IsAbstract))
            {
                daten.Add(kontext.AssemblyQualifiedName!, kennung);
            }
        }
        return daten;
    }

    private static ModulDbContext Erzeuge(string typname)
    {
        var typ = Type.GetType(typname, throwOnError: true)!;
        var optionen = (DbContextOptionsBuilder)Activator.CreateInstance(typeof(DbContextOptionsBuilder<>).MakeGenericType(typ))!;
        optionen.UseNpgsql(DesignZeit.Verbindung);
        return (ModulDbContext)Activator.CreateInstance(typ, optionen.Options, new DatenbankOptionen(DesignZeit.Verbindung), new MandantKontext())!;
    }

    [Theory]
    [MemberData(nameof(DbContexte))]
    public void Jeder_DbContext_nutzt_das_Schema_seines_Moduls_samt_eigener_Migrationshistorie(string kontext, string kennung)
    {
        using var db = Erzeuge(kontext);

        Assert.Equal(kennung, db.Model.GetDefaultSchema());
        Assert.All(db.Model.GetEntityTypes().Where(e => e.GetTableName() is not null), e => Assert.Equal(kennung, e.GetSchema()));
        var historie = db.GetService<IHistoryRepository>();
        Assert.Matches($"\"?{kennung}\"?\\.\"?{ModulDbContext.Historientabelle}\"?", historie.GetCreateIfNotExistsScript());
    }

    [Theory]
    [MemberData(nameof(DbContexte))]
    public void Migrationen_passen_zum_Modell(string kontext, string kennung)
    {
        using var db = Erzeuge(kontext);

        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges(), $"Modell von {kennung} hat Änderungen ohne Migration: dotnet ef migrations add <Name> (siehe docs/ENTWICKLUNG.md).");
    }

    [Fact]
    public void Jedes_Modul_hat_eine_eindeutige_kleingeschriebene_Kennung()
    {
        var module = Fachmodulnamen.SelectMany(n => Assembly.Load(n).GetTypes())
            .Where(t => typeof(IModule).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Select(t => (IModule)Activator.CreateInstance(t)!)
            .ToList();

        Assert.NotEmpty(module);
        Assert.All(module, m => Assert.Matches("^[a-z][a-z0-9-]*$", m.Manifest.Id));
        Assert.Equal(module.Count, module.Select(m => m.Manifest.Id).Distinct().Count());
    }
}
