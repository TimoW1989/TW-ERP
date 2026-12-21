using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TwErp.Fertigungsplanung;
using TwErp.Fertigungsplanung.Contracts;
using TwErp.Kalkulation;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Benutzer;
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

    /// <summary>Öffentliche Verträge der Module (<c>TwErp.&lt;Modul&gt;.Contracts</c>). Neue hier eintragen.</summary>
    private static readonly string[] Vertragsnamen =
    [
        typeof(IArbeitsplatzAuskunft).Assembly.GetName().Name!,
    ];

    public static TheoryData<string> Fachmodule => [.. Fachmodulnamen];

    public static TheoryData<string> Vertraege => [.. Vertragsnamen];

    private static List<string> TwErpReferenzen(string assembly) =>
        [.. Assembly.Load(assembly).GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("TwErp.", StringComparison.Ordinal))];

    private static bool IstVertrag(string name) => name.EndsWith(".Contracts", StringComparison.Ordinal);

    [Theory]
    [MemberData(nameof(Fachmodule))]
    public void Fachmodul_referenziert_nur_den_Kern_und_Contracts(string modul)
    {
        var verboten = TwErpReferenzen(modul).Where(n => !Kernassemblies.Contains(n) && !IstVertrag(n)).ToList();

        Assert.True(verboten.Count == 0, $"{modul} referenziert {string.Join(", ", verboten)}. Module sprechen nur über den Kern oder öffentliche Contracts (TwErp.<Modul>.Contracts) miteinander.");
    }

    [Fact]
    public void Kalkulation_kennt_die_Fertigungsplanung_nur_ueber_ihren_Vertrag()
    {
        var referenzen = TwErpReferenzen(typeof(KalkulationModule).Assembly.GetName().Name!);

        Assert.DoesNotContain(typeof(FertigungsplanungModule).Assembly.GetName().Name!, referenzen);
        Assert.Contains(typeof(IArbeitsplatzAuskunft).Assembly.GetName().Name!, referenzen);
    }

    [Theory]
    [MemberData(nameof(Vertraege))]
    public void Contracts_referenzieren_hoechstens_den_Kern_und_bleiben_persistenzfrei(string vertrag)
    {
        var assembly = Assembly.Load(vertrag);
        var verboten = assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => (n.StartsWith("TwErp.", StringComparison.Ordinal) && n != Kernel.GetName().Name)
                || n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                || n.StartsWith("Npgsql", StringComparison.Ordinal))
            .ToList();

        Assert.True(verboten.Count == 0, $"{vertrag} referenziert {string.Join(", ", verboten)}. Ein Vertrag enthält nur Schnittstellen und Datensätze.");
        Assert.All(assembly.GetExportedTypes(), t => Assert.True(t.IsInterface || t.IsEnum || t.GetMethod("<Clone>$") is not null, $"{t.Name} ist weder Schnittstelle, Enum noch record."));
    }

    [Fact]
    public void Jeder_Vertrag_hat_eine_Implementierung_in_seinem_Modul()
    {
        var modul = typeof(FertigungsplanungModule).Assembly;
        foreach (var schnittstelle in typeof(IArbeitsplatzAuskunft).Assembly.GetExportedTypes().Where(t => t.IsInterface))
        {
            Assert.Contains(modul.GetTypes(), t => schnittstelle.IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false });
        }
    }

    [Fact]
    public void Elementtypen_der_Detailkalkulation_sind_Plugins_im_Katalog_und_persistenzfrei()
    {
        var implementierungen = typeof(KalkulationModule).Assembly.GetTypes()
            .Where(t => typeof(IBearbeitungselement).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .ToList();
        var imKatalog = Elementkatalog.Standardtypen().Select(t => t.GetType()).Distinct().ToList();

        Assert.NotEmpty(implementierungen);
        Assert.Equal(implementierungen.OrderBy(t => t.Name), imKatalog.OrderBy(t => t.Name));
        Assert.All(implementierungen, t => Assert.StartsWith("TwErp.Kalkulation.Domain", t.Namespace, StringComparison.Ordinal));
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
            .Where(t => t.Namespace?.EndsWith(".Domain", StringComparison.Ordinal) == true || t.Namespace?.Contains(".Domain.", StringComparison.Ordinal) == true)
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
        var daten = new TheoryData<string, string>
        {
            { typeof(KernDbContext).AssemblyQualifiedName!, KernDbContext.LogischerName },
            { typeof(BenutzerDbContext).AssemblyQualifiedName!, BenutzerDbContext.LogischerName },
        };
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
