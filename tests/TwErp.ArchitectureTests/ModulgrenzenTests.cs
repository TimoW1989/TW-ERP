using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Ressourcen;
using TwErp.Ressourcen.Contracts;
using TwErp.Kalkulation;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Data.Benutzer;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Material;
using TwErp.Material.Contracts;
using TwErp.Testhilfen;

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

    /// <summary>Alle Fachmodule – gefunden unter <c>src/Modules</c>, keine Handliste (<see cref="Modullandschaft"/>).</summary>
    private static IEnumerable<string> Fachmodulnamen => Modullandschaft.Module.Select(m => m.Implementierung.GetName().Name!);

    public static TheoryData<string> Fachmodule => [.. Fachmodulnamen];

    public static TheoryData<string> Vertraege => [.. Modullandschaft.Vertraege.Select(v => v.GetName().Name!)];

    private static List<string> TwErpReferenzen(string assembly) => [.. Modullandschaft.TwErpReferenzen(Assembly.Load(assembly))];

    private static bool IstVertrag(string name) => name.EndsWith(".Contracts", StringComparison.Ordinal);

    [Fact]
    public void Module_und_Vertraege_werden_gefunden_und_der_Host_installiert_alle()
    {
        Assert.Contains(Modullandschaft.Module, m => m.Id == "kalkulation");
        Assert.All(Modullandschaft.Projekte.Where(IstVertrag), v =>
            Assert.Contains(Modullandschaft.Module, m => m.Vertrag?.GetName().Name == v));
        Assert.All(Modullandschaft.Projekte, p => Assert.Matches(@"^TwErp\.[A-Z][A-Za-z]+(\.Contracts)?$", p));

        // Der Host (Program.cs) installiert jedes gefundene Modul; vergisst jemand eines, fällt es hier auf.
        using var factory = new OhneDatenbankFactory();
        var katalog = factory.Services.GetRequiredService<ModuleCatalog>();
        Assert.Equal(Modullandschaft.Module.Select(m => m.Id).Order(), katalog.Modules.Select(m => m.Manifest.Id).Order());
    }

    [Theory]
    [MemberData(nameof(Fachmodule))]
    public void Fachmodul_referenziert_nur_den_Kern_und_Contracts(string modul)
    {
        var verboten = TwErpReferenzen(modul).Where(n => !Kernassemblies.Contains(n) && !IstVertrag(n)).ToList();

        Assert.True(verboten.Count == 0, $"{modul} referenziert {string.Join(", ", verboten)}. Module sprechen nur über den Kern oder öffentliche Contracts (TwErp.<Modul>.Contracts) miteinander.");
    }

    [Fact]
    public void Kalkulation_kennt_die_Ressourcen_nur_ueber_ihren_Vertrag()
    {
        var referenzen = TwErpReferenzen(typeof(KalkulationModule).Assembly.GetName().Name!);

        Assert.DoesNotContain(typeof(RessourcenModule).Assembly.GetName().Name!, referenzen);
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

        // Erlaubt: Schnittstellen, Enums, records und statische Klassen nur mit Konstanten (z. B. Feldrecht-Schlüssel).
        static bool NurKonstanten(Type t) => t is { IsAbstract: true, IsSealed: true }
            && t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly).All(m => m is FieldInfo { IsLiteral: true });

        Assert.True(verboten.Count == 0, $"{vertrag} referenziert {string.Join(", ", verboten)}. Ein Vertrag enthält nur Schnittstellen und Datensätze.");
        Assert.All(assembly.GetExportedTypes(), t => Assert.True(t.IsInterface || t.IsEnum || t.GetMethod("<Clone>$") is not null || NurKonstanten(t),
            $"{t.Name} ist weder Schnittstelle, Enum, record noch Konstantenklasse."));
    }

    [Theory]
    [MemberData(nameof(Vertraege))]
    public void Vertragsschnittstellen_sind_im_eigenen_Modul_implementiert_oder_Erweiterungspunkte(string vertrag)
    {
        var assembly = Assembly.Load(vertrag);
        var besitzer = Modullandschaft.Besitzer(assembly)!;
        var typen = besitzer.Implementierung.GetTypes();
        foreach (var schnittstelle in assembly.GetExportedTypes().Where(t => t.IsInterface))
        {
            if (schnittstelle.GetCustomAttribute<ErweiterungspunktAttribute>() is not null)
            {
                // Vertragsart E: der Besitzer definiert, höhere Module implementieren – der Besitzer selbst nicht.
                Assert.DoesNotContain(typen, t => schnittstelle.IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false });
                continue;
            }
            Assert.Contains(typen, t => schnittstelle.IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false });
        }
    }

    [Fact]
    public void Material_kennt_kein_anderes_Fachmodul_nur_die_Plattform()
    {
        var andere = TwErpReferenzen(typeof(MaterialModule).Assembly.GetName().Name!)
            .Where(n => !Kernassemblies.Contains(n) && n != typeof(IArtikelAuskunft).Assembly.GetName().Name)
            .Where(n => Modullandschaft.Module.Single(m => m.Vertrag?.GetName().Name == n).Manifest.Schicht != Schicht.Plattform)
            .ToList();

        Assert.True(andere.Count == 0, $"Material referenziert {string.Join(", ", andere)}; es kennt nur den Kern, die Plattform und den eigenen Vertrag.");
    }

    [Fact]
    public void Mengen_im_Kern_sind_persistenzfrei_und_ohne_double()
    {
        var typen = Kernel.GetTypes().Where(t => t.Namespace == typeof(Menge).Namespace).ToList();
        Assert.NotEmpty(typen);
        const BindingFlags alle = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        static bool Gleitkomma(Type t) => (Nullable.GetUnderlyingType(t) ?? t) is var x && (x == typeof(double) || x == typeof(float));

        var verstoesse = typen.SelectMany(t =>
                t.GetFields(alle).Select(f => (t.Name, f.Name, f.FieldType))
                    .Concat(t.GetProperties(alle).Select(p => (t.Name, p.Name, p.PropertyType)))
                    .Concat(t.GetMethods(alle).SelectMany(m => m.GetParameters().Select(p => (t.Name, m.Name, p.ParameterType)).Append((t.Name, m.Name, m.ReturnType)))))
            .Where(x => Gleitkomma(x.Item3) || x.Item3.Assembly.GetName().Name!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
            .Select(x => $"{x.Item1}.{x.Item2}: {x.Item3.Name}")
            .ToList();

        Assert.True(verstoesse.Count == 0, $"Mengen rechnen nur mit decimal und ohne Persistenz: {string.Join(", ", verstoesse)}");
    }

    [Fact]
    public void Einheitenkatalog_hat_eindeutige_Kennungen_und_ganze_Faktoren()
    {
        Assert.Equal(Einheiten.Alle.Count, Einheiten.Alle.Select(e => e.Kennung.ToUpperInvariant()).Distinct().Count());
        Assert.All(Einheiten.Alle, e =>
        {
            Assert.Matches("^[A-Z0-9]{1,8}$", e.Kennung);
            Assert.True(e.Faktor >= 1, $"{e.Kennung}: Faktor {e.Faktor}");
            Assert.InRange(e.Nachkommastellen, 0, 6);
        });
        // Je Dimension genau eine kleinste Einheit mit Faktor 1; alle Faktoren sind Vielfache davon (ganze Zahl, keine Periode).
        Assert.All(Einheiten.Alle.GroupBy(e => e.Dimension), g => Assert.Single(g, e => e.Faktor == 1));
        Assert.Equal(Enum.GetValues<Dimension>().Order(), Einheiten.Alle.Select(e => e.Dimension).Distinct().Order());
    }

    [Fact]
    public void Elementtypen_der_Detailkalkulation_sind_Plugins_im_Katalog_und_persistenzfrei()
    {
        var implementierungen = typeof(KalkulationModule).Assembly.GetTypes()
            .Where(t => typeof(IBearbeitungselement).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .ToList();
        var imKatalog = Detailtechnologien.Standard.Alle.SelectMany(t => t.Elemente.Typen).Select(t => t.GetType()).Distinct().ToList();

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

        // Dazu nur das Dateiformat der Update-Aufträge an den Betriebsdienst; das selbst hängt von nichts ab.
        Assert.Equal([Kernel.GetName().Name!, "TwErp.Betrieb.Vertrag"], referenzen);
        Assert.DoesNotContain(typeof(Betrieb.Vertrag.Updateauftrag).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("TwErp.", StringComparison.Ordinal));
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

    /// <summary>
    /// <c>tests/protokollfelder.json</c> nennt jedes Feld des Änderungsprotokolls; <c>protokoll.test.ts</c> prüft daran, dass die Oberfläche für jedes einen Klartext hat.
    /// Neues Feld: diesen Test einmal mit <c>TW_PROTOKOLLFELDER=schreiben</c> laufen lassen, dann <c>npm test</c>.
    /// </summary>
    [Fact]
    public void Liste_der_Protokollfelder_ist_aktuell()
    {
        var felder = new SortedDictionary<string, SortedDictionary<string, IReadOnlyList<string>>>(StringComparer.Ordinal);
        foreach (var typname in DbContexte().Select(z => (string)z[0]))
        {
            using var db = Erzeuge(typname);
            foreach (var (objektart, feld, werte) in Aenderungsprotokoll.Felder(db))
            {
                (felder.TryGetValue(objektart, out var liste) ? liste : felder[objektart] = new(StringComparer.Ordinal))[feld] = werte;
            }
        }
        var text = System.Text.Json.JsonSerializer.Serialize(felder, Lesbar).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        var datei = Path.Combine(Modullandschaft.Wurzel, "tests", "protokollfelder.json");
        if (Environment.GetEnvironmentVariable("TW_PROTOKOLLFELDER") == "schreiben")
        {
            File.WriteAllText(datei, text);
        }
        Assert.True(File.Exists(datei) && File.ReadAllText(datei).Replace("\r\n", "\n", StringComparison.Ordinal) == text, "tests/protokollfelder.json passt nicht zum Modell: diesen Test einmal mit TW_PROTOKOLLFELDER=schreiben laufen lassen, danach npm test (Klartext je Feld in web/src/lib/protokoll.ts).");
    }

    private static readonly System.Text.Json.JsonSerializerOptions Lesbar = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public void Jedes_Modul_hat_eine_eindeutige_kleingeschriebene_Kennung()
    {
        var module = Modullandschaft.Module.Select(m => m.Modul).ToList();

        Assert.NotEmpty(module);
        Assert.All(module, m => Assert.Matches("^[a-z][a-z0-9-]*$", m.Manifest.Id));
        Assert.Equal(module.Count, module.Select(m => m.Manifest.Id).Distinct().Count());
    }
}
