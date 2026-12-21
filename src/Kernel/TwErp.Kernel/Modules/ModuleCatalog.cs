using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Modules;

/// <summary>
/// Die geladenen Module in Abhängigkeitsreihenfolge. Fehlt eine Abhängigkeit
/// oder gibt es einen Kreis, startet das System nicht. Ebenso, wenn ein Manifest ungültige
/// Berechtigungen oder Rollen meldet (siehe <see cref="Berechtigungskatalog"/>).
/// </summary>
public sealed class ModuleCatalog
{
    public IReadOnlyList<IModule> Modules { get; }

    /// <summary>Berechtigungen von Kern und allen Modulen.</summary>
    public Berechtigungskatalog Berechtigungen { get; }

    public ModuleCatalog(IEnumerable<IModule> modules)
    {
        var all = modules.ToList();

        var duplicate = all.GroupBy(m => m.Manifest.Id, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Modul '{duplicate.Key}' ist mehrfach registriert.");
        }

        var byId = all.ToDictionary(m => m.Manifest.Id, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<IModule>();
        var state = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // false = in Arbeit, true = fertig

        void Visit(IModule module, Stack<string> path)
        {
            var id = module.Manifest.Id;
            if (state.TryGetValue(id, out var done))
            {
                if (!done)
                {
                    throw new InvalidOperationException(
                        $"Kreis in den Modulabhängigkeiten: {string.Join(" -> ", path.Reverse())} -> {id}");
                }
                return;
            }

            state[id] = false;
            path.Push(id);
            foreach (var dependency in module.Manifest.DependsOn)
            {
                if (!byId.TryGetValue(dependency, out var required))
                {
                    throw new InvalidOperationException(
                        $"Modul '{id}' braucht Modul '{dependency}', das nicht installiert ist.");
                }
                Visit(required, path);
            }
            path.Pop();
            state[id] = true;
            ordered.Add(module);
        }

        foreach (var module in all)
        {
            Visit(module, new Stack<string>());
        }

        Modules = ordered;
        Berechtigungen = new Berechtigungskatalog(ordered.Select(m => m.Manifest));
    }
}
