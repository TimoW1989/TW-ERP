using System.Text.RegularExpressions;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kernel.Modules;

/// <summary>
/// Die geladenen Module in Abhängigkeitsreihenfolge. Fehlt eine Abhängigkeit
/// oder gibt es einen Kreis, startet das System nicht. Ebenso, wenn ein Manifest ungültige
/// Berechtigungen oder Rollen meldet (siehe <see cref="Berechtigungskatalog"/>), Ereignisse, Nummernkreise oder
/// Transaktionscodes doppelt oder mit fremdem Präfix anmeldet. Optional genutzte Module (<c>Nutzt</c>) zählen für
/// Reihenfolge und Kreisprüfung mit, wenn sie installiert sind.
/// </summary>
public sealed partial class ModuleCatalog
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
            foreach (var optional in module.Manifest.Nutzt)
            {
                if (byId.TryGetValue(optional, out var genutzt))
                {
                    Visit(genutzt, path);
                }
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
        (Ereignisarten, _ereignisModul) = EreignissePruefen(ordered);
        Nummernkreise = NummernkreisePruefen(ordered);
        Transaktionscodes = TransaktionscodesPruefen(ordered, Berechtigungen);
        Umbenennungen = UmbenennungenPruefen(ordered);
        Vorgangstypen = VorgangstypenPruefen(ordered, Berechtigungen);
        Automatiken = AutomatikenPruefen(ordered);
    }

    /// <summary>Frühere Kennung → heutige Kennung aller installierten Module (<see cref="ModuleManifest.FruehereKennungen"/>).</summary>
    public IReadOnlyDictionary<string, string> Umbenennungen { get; }

    /// <summary>Frühere Kennungen des Moduls <paramref name="kennung"/>; leer, wenn es nie umbenannt wurde oder fehlt.</summary>
    public IReadOnlyList<string> FruehereKennungen(string kennung) =>
        [.. Umbenennungen.Where(u => string.Equals(u.Value, kennung, StringComparison.Ordinal)).Select(u => u.Key)];

    /// <summary>
    /// Schlüssel mit früherer Modulkennung als Präfix (z. B. eine Berechtigung in einer eigenen Rolle) auf die heutige
    /// Kennung umgeschrieben; null, wenn der Schlüssel zu keiner früheren Kennung gehört.
    /// </summary>
    public string? Umgeschrieben(string schluessel)
    {
        ArgumentNullException.ThrowIfNull(schluessel);
        var punkt = schluessel.IndexOf('.', StringComparison.Ordinal);
        return punkt > 0 && Umbenennungen.TryGetValue(schluessel[..punkt], out var neu) ? neu + schluessel[punkt..] : null;
    }

    /// <summary>Art → Ereignistyp aller veröffentlichten Ereignisse.</summary>
    public IReadOnlyDictionary<string, Type> Ereignisarten { get; }

    private readonly Dictionary<Type, string> _ereignisModul;

    /// <summary>Kennung → Nummernkreis aller Module.</summary>
    public IReadOnlyDictionary<string, NummernkreisDefinition> Nummernkreise { get; }

    /// <summary>Kennung → Vorgangstyp aller Module.</summary>
    public IReadOnlyDictionary<string, Vorgangstyp> Vorgangstypen { get; }

    /// <summary>Kennung → Automatik aller Module.</summary>
    public IReadOnlyDictionary<string, AutomatikDefinition> Automatiken { get; }

    /// <summary>Transaktionscodes von Kern und Modulen, nach Code.</summary>
    public IReadOnlyDictionary<string, Transaktionscode> Transaktionscodes { get; }

    /// <summary>Kennung des Moduls, das den Ereignistyp veröffentlicht; null, wenn kein installiertes Modul ihn anmeldet.</summary>
    public string? Veroeffentlicher(Type ereignis) => _ereignisModul.GetValueOrDefault(ereignis);

    /// <summary>Art und Version aus dem <see cref="EreignisAttribute"/>; wirft, wenn der Typ keines trägt.</summary>
    public static EreignisAttribute Ereignisart(Type ereignis)
    {
        ArgumentNullException.ThrowIfNull(ereignis);
        return ereignis.GetCustomAttributes(typeof(EreignisAttribute), false).OfType<EreignisAttribute>().FirstOrDefault()
            ?? throw new InvalidOperationException($"{ereignis.Name} trägt kein [Ereignis]-Attribut.");
    }

    private static (Dictionary<string, Type>, Dictionary<Type, string>) EreignissePruefen(IEnumerable<IModule> module)
    {
        var arten = new Dictionary<string, Type>(StringComparer.Ordinal);
        var besitzer = new Dictionary<Type, string>();
        foreach (var m in module.Select(m => m.Manifest))
        {
            foreach (var typ in m.Veroeffentlicht)
            {
                if (!typeof(IEreignis).IsAssignableFrom(typ))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': {typ.Name} ist kein IEreignis.");
                }
                var art = Ereignisart(typ);
                if (!Ereignisschreibweise().IsMatch(art.Art) || !art.Art.StartsWith(m.Id + ".", StringComparison.Ordinal) || art.Version < 1)
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': Ereignis '{art.Art}' (Version {art.Version}) braucht die Form {m.Id}.<objekt>.<geschehen> und Version ≥ 1.");
                }
                if (!arten.TryAdd(art.Art, typ))
                {
                    throw new InvalidOperationException($"Ereignis '{art.Art}' ist mehrfach angemeldet.");
                }
                besitzer[typ] = m.Id;
            }
        }
        foreach (var m in module.Select(m => m.Manifest))
        {
            foreach (var typ in m.Abonniert.Where(t => besitzer.TryGetValue(t, out var b) && b == m.Id))
            {
                throw new InvalidOperationException($"Modul '{m.Id}' abonniert sein eigenes Ereignis {typ.Name}.");
            }
        }
        return (arten, besitzer);
    }

    private static Dictionary<string, NummernkreisDefinition> NummernkreisePruefen(IEnumerable<IModule> module)
    {
        var kreise = new Dictionary<string, NummernkreisDefinition>(StringComparer.Ordinal);
        foreach (var m in module.Select(m => m.Manifest))
        {
            foreach (var k in m.Nummernkreise)
            {
                if (!Kreisschreibweise().IsMatch(k.Kennung) || !k.Kennung.StartsWith(m.Id + ".", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': Nummernkreis '{k.Kennung}' braucht die Form {m.Id}.<objekt> oder {m.Id}.<objekt>.<art>.");
                }
                if (Nummernformat.Fehler(k.Format) is { } fehler)
                {
                    throw new InvalidOperationException($"Modul '{m.Id}', Nummernkreis '{k.Kennung}': {fehler}");
                }
                if (k.Von is null != k.Bis is null || k.Von < 1 || k.Von > k.Bis || k.Bis > Nummernbereiche.GroessteNummer)
                {
                    throw new InvalidOperationException($"Modul '{m.Id}', Nummernkreis '{k.Kennung}': Bereich {k.Von}–{k.Bis} ist ungültig (Von und Bis zusammen, 1 ≤ Von ≤ Bis).");
                }
                if (kreise.Values.FirstOrDefault(a => a.GleicherNummernraum(k) && a.Kennung != k.Kennung && Nummernbereiche.Ueberschneiden(a.Von, a.Bis, k.Von, k.Bis)) is { } fremd)
                {
                    throw new InvalidOperationException($"Nummernkreise '{fremd.Kennung}' und '{k.Kennung}' überschneiden sich; gleiche Nummern wären möglich.");
                }
                if (!kreise.TryAdd(k.Kennung, k))
                {
                    throw new InvalidOperationException($"Nummernkreis '{k.Kennung}' ist mehrfach angemeldet.");
                }
            }
        }
        return kreise;
    }

    private static Dictionary<string, Transaktionscode> TransaktionscodesPruefen(IEnumerable<IModule> module, Berechtigungskatalog berechtigungen)
    {
        var codes = new Dictionary<string, Transaktionscode>(StringComparer.OrdinalIgnoreCase);
        var quellen = module.Select(m => (m.Manifest.Id, m.Manifest.Transaktionscodes)).Prepend((Kernberechtigungen.Kennung, Kernberechtigungen.Transaktionscodes));
        foreach (var (id, liste) in quellen)
        {
            foreach (var t in liste)
            {
                if (!Codeschreibweise().IsMatch(t.Code))
                {
                    throw new InvalidOperationException($"Modul '{id}': Transaktionscode '{t.Code}' besteht aus 2 bis 8 Großbuchstaben und Ziffern.");
                }
                if (t.Berechtigung is { } b && berechtigungen.Finde(b)?.Modul != id)
                {
                    throw new InvalidOperationException($"Modul '{id}': Transaktionscode {t.Code} verlangt '{b}', das nicht in diesem Modul angemeldet ist.");
                }
                if (!codes.TryAdd(t.Code, t))
                {
                    throw new InvalidOperationException($"Transaktionscode {t.Code} ist mehrfach angemeldet.");
                }
            }
        }
        return codes;
    }

    private static Dictionary<string, Vorgangstyp> VorgangstypenPruefen(IEnumerable<IModule> module, Berechtigungskatalog berechtigungen)
    {
        var typen = new Dictionary<string, Vorgangstyp>(StringComparer.Ordinal);
        foreach (var m in module.Select(m => m.Manifest))
        {
            foreach (var t in m.Vorgangstypen)
            {
                if (!Ereignisschreibweise().IsMatch(t.Kennung) || !t.Kennung.StartsWith(m.Id + ".", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': Vorgangstyp '{t.Kennung}' braucht die Form {m.Id}.<objekt>.<anlass>.");
                }
                if (berechtigungen.Finde(t.Sehen)?.Modul != m.Id)
                {
                    throw new InvalidOperationException($"Modul '{m.Id}', Vorgangstyp '{t.Kennung}': '{t.Sehen}' ist kein Recht dieses Moduls.");
                }
                if (!Systemrollen.Alle.Contains(t.Rolle) || t.FristStunden < 1 || t.EskalationStunden < 0)
                {
                    throw new InvalidOperationException($"Modul '{m.Id}', Vorgangstyp '{t.Kennung}': braucht eine mitgelieferte Rolle, eine Frist ab 1 und eine Eskalation ab 0 Stunden.");
                }
                if (t.Rueckfrage is { } r && ((r.ZurKenntnis is { } rolle && !Systemrollen.Alle.Contains(rolle))
                    || r.Optionen.DistinctBy(o => o.Kennung).Count() != r.Optionen.Count || r.Optionen.Any(o => !Optionsschreibweise().IsMatch(o.Kennung)) || (r.AmTerminal && r.Stichworte.Count == 0)))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}', Rückfrage '{t.Kennung}': braucht verschiedene Optionen in Kleinbuchstaben, eine mitgelieferte Rolle zur Kenntnis und am Terminal Stichworte.");
                }
                if (!typen.TryAdd(t.Kennung, t))
                {
                    throw new InvalidOperationException($"Vorgangstyp '{t.Kennung}' ist mehrfach angemeldet.");
                }
            }
        }
        return typen;
    }

    private static Dictionary<string, AutomatikDefinition> AutomatikenPruefen(IEnumerable<IModule> module)
    {
        var automatiken = new Dictionary<string, AutomatikDefinition>(StringComparer.Ordinal);
        foreach (var m in module.Select(m => m.Manifest))
        {
            foreach (var a in m.Automatiken)
            {
                if (!Ereignisschreibweise().IsMatch(a.Kennung) || !a.Kennung.StartsWith(m.Id + ".", StringComparison.Ordinal) || a.Kennung.Length > AutomatikDefinition.KennungMaxLaenge)
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': Automatik '{a.Kennung}' braucht die Form {m.Id}.<objekt>.<tun> mit höchstens {AutomatikDefinition.KennungMaxLaenge} Zeichen.");
                }
                if (a.Stufe == Automatikstufe.Selbsttaetig && string.IsNullOrWhiteSpace(a.Ruecknahme))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}', Automatik '{a.Kennung}': selbsttätig nur mit Rücknahme (Leitplanke F16).");
                }
                if (!automatiken.TryAdd(a.Kennung, a))
                {
                    throw new InvalidOperationException($"Automatik '{a.Kennung}' ist mehrfach angemeldet.");
                }
            }
        }
        return automatiken;
    }

    private static Dictionary<string, string> UmbenennungenPruefen(IReadOnlyList<IModule> module)
    {
        var umbenennungen = new Dictionary<string, string>(StringComparer.Ordinal);
        // Auch Kennung und Schemas des Kerns (system, kern, benutzer) sind vergeben.
        var heutige = module.Select(m => m.Manifest.Id).Concat([Kernberechtigungen.Kennung, "kern", "benutzer"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var m in module.Select(m => m.Manifest))
        {
            foreach (var alt in m.FruehereKennungen)
            {
                if (!Kennungsschreibweise().IsMatch(alt))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': frühere Kennung '{alt}' besteht nur aus a-z.");
                }
                if (heutige.Contains(alt))
                {
                    throw new InvalidOperationException($"Modul '{m.Id}': frühere Kennung '{alt}' ist heute die Kennung eines Moduls.");
                }
                if (!umbenennungen.TryAdd(alt, m.Id))
                {
                    throw new InvalidOperationException($"Frühere Kennung '{alt}' ist mehrfach angemeldet.");
                }
            }
        }
        return umbenennungen;
    }

    [GeneratedRegex("^[a-z]+$")]
    private static partial Regex Kennungsschreibweise();

    [GeneratedRegex("^[a-z]+(\\.[a-z]+){2}$")]
    private static partial Regex Ereignisschreibweise();

    [GeneratedRegex("^[a-z]{1,40}$")]
    private static partial Regex Optionsschreibweise();

    [GeneratedRegex("^[a-z]+(\\.[a-z]+){1,2}$")]
    private static partial Regex Kreisschreibweise();

    [GeneratedRegex("^[A-Z][A-Z0-9]{1,7}$")]
    private static partial Regex Codeschreibweise();
}
