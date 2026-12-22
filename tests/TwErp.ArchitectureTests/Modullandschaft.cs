using System.Reflection;
using TwErp.Kernel.Modules;

namespace TwErp.ArchitectureTests;

/// <summary>Ein Fachmodul mit Manifest, Implementierungs-Assembly und (falls vorhanden) Vertrag.</summary>
internal sealed record Modulteil(IModule Modul, Assembly Implementierung, Assembly? Vertrag)
{
    public ModuleManifest Manifest => Modul.Manifest;

    public string Id => Manifest.Id;

    public override string ToString() => Id;
}

/// <summary>
/// Findet Module und Verträge selbst statt über Handlisten (Leitplanke T8): jedes Projekt unter
/// <c>src/Modules/&lt;Modul&gt;/</c> ist entweder <c>TwErp.&lt;Modul&gt;</c> (mit genau einem <see cref="IModule"/>) oder
/// <c>TwErp.&lt;Modul&gt;.Contracts</c>. Die Assemblies kommen über den Host in die Testausgabe.
/// </summary>
internal static class Modullandschaft
{
    public static string Wurzel { get; } = SucheWurzel();

    /// <summary>Projektnamen unter <c>src/Modules</c> (Ordnerstruktur, nicht Assembly-Verweise).</summary>
    public static IReadOnlyList<string> Projekte { get; } =
        [.. Directory.GetFiles(Path.Combine(Wurzel, "src", "Modules"), "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => Path.GetFileNameWithoutExtension(p)!)
            .Order(StringComparer.Ordinal)];

    public static IReadOnlyList<Modulteil> Module { get; } = Laden();

    /// <summary>Katalog aller Module, damit Tests keine eigene Modulliste führen.</summary>
    public static ModuleCatalog Katalog { get; } = new(Module.Select(m => m.Modul));

    public static IReadOnlyList<Assembly> Vertraege { get; } = [.. Module.Select(m => m.Vertrag).OfType<Assembly>()];

    public static Modulteil Modul(string id) => Module.Single(m => m.Id == id);

    /// <summary>Modul, dem ein Vertrag gehört (<c>TwErp.X.Contracts</c> → Modul in <c>TwErp.X</c>).</summary>
    public static Modulteil? Besitzer(Assembly vertrag) => Module.SingleOrDefault(m => m.Vertrag == vertrag);

    /// <summary>Modul, dessen Implementierung oder Vertrag den Typ enthält; null für Kern und Fremdes.</summary>
    public static Modulteil? ModulVon(Type typ) => Module.SingleOrDefault(m => m.Implementierung == typ.Assembly || m.Vertrag == typ.Assembly);

    public static IEnumerable<string> TwErpReferenzen(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("TwErp.", StringComparison.Ordinal));

    /// <summary>Module, deren Vertrag die Implementierung tatsächlich referenziert (ohne den eigenen).</summary>
    public static IReadOnlySet<string> ReferenzierteModule(Modulteil m) =>
        TwErpReferenzen(m.Implementierung)
            .Select(n => Module.SingleOrDefault(x => x.Vertrag?.GetName().Name == n))
            .OfType<Modulteil>()
            .Where(x => x != m)
            .Select(x => x.Id)
            .ToHashSet(StringComparer.Ordinal);

    private static List<Modulteil> Laden()
    {
        var module = new List<Modulteil>();
        foreach (var name in Projekte.Where(p => !p.EndsWith(".Contracts", StringComparison.Ordinal)))
        {
            var assembly = Assembly.Load(name);
            var typen = assembly.GetTypes().Where(t => typeof(IModule).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }).ToList();
            if (typen.Count != 1)
            {
                throw new InvalidOperationException($"{name} enthält {typen.Count} IModule-Implementierungen; erwartet genau eine.");
            }
            var vertrag = Projekte.Contains(name + ".Contracts") ? Assembly.Load(name + ".Contracts") : null;
            module.Add(new Modulteil((IModule)Activator.CreateInstance(typen[0])!, assembly, vertrag));
        }
        return module;
    }

    private static string SucheWurzel()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "TwErp.slnx")))
            {
                return d.FullName;
            }
        }
        throw new InvalidOperationException("TwErp.slnx nicht gefunden.");
    }
}
