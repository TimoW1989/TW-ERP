using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;
using TwErp.Vorgang.Contracts;

namespace TwErp.ArchitectureTests;

/// <summary>
/// Regeln des Zielmodells (Backlog 2c): Schichten (R1/R6), zyklenfrei, Manifest = tatsächliche Verweise, Vertragsarten
/// (Auskunft, Ereignis, Erweiterungspunkt), Feldrechte in Verträgen (R8), Nummernvergabe nur über Nummernkreise,
/// Transaktionscodes in Manifest und Oberfläche gleich.
/// </summary>
public partial class PlattformTests
{
    public static TheoryData<string> Module => [.. Modullandschaft.Module.Select(m => m.Id)];

    [Theory]
    [MemberData(nameof(Module))]
    public void Manifest_nennt_genau_die_referenzierten_Vertraege(string id)
    {
        var m = Modullandschaft.Modul(id);

        var referenziert = Modullandschaft.ReferenzierteModule(m);

        Assert.True(referenziert.SetEquals(m.Manifest.AlleAbhaengigkeiten),
            $"{id}: referenziert die Verträge von [{string.Join(", ", referenziert.Order())}], das Manifest nennt in DependsOn/Nutzt [{string.Join(", ", m.Manifest.AlleAbhaengigkeiten.Order())}].");
    }

    [Theory]
    [MemberData(nameof(Module))]
    public void Verweise_gehen_nur_nach_unten(string id)
    {
        var m = Modullandschaft.Modul(id);
        var verstoesse = Modullandschaft.ReferenzierteModule(m).Select(Modullandschaft.Modul)
            .Where(n => !Schichtregel.DarfReferenzieren(m.Manifest.Schicht, n.Manifest.Schicht))
            .Select(n => $"{id} ({m.Manifest.Schicht}) → {n.Id} ({n.Manifest.Schicht})")
            .ToList();

        Assert.True(verstoesse.Count == 0, $"Verweise nur nach unten; nach oben nur über Ereignisse oder Erweiterungspunkte: {string.Join(", ", verstoesse)}");
    }

    [Fact]
    public void Module_bilden_keinen_Zyklus()
    {
        var kanten = Modullandschaft.Module.ToDictionary(m => m.Id, Modullandschaft.ReferenzierteModule);
        var fertig = new HashSet<string>();
        var pfad = new List<string>();

        void Besuchen(string id)
        {
            if (fertig.Contains(id))
            {
                return;
            }
            Assert.False(pfad.Contains(id), $"Zyklus: {string.Join(" → ", pfad.SkipWhile(p => p != id).Append(id))}");
            pfad.Add(id);
            foreach (var n in kanten[id])
            {
                Besuchen(n);
            }
            pfad.RemoveAt(pfad.Count - 1);
            fertig.Add(id);
        }

        foreach (var id in kanten.Keys)
        {
            Besuchen(id);
        }
    }

    [Fact]
    public void Schichtregel_nach_unten_innerhalb_nur_Stammdaten_und_Abwicklung_Technologie_nie()
    {
        Assert.True(Schichtregel.DarfReferenzieren(Schicht.Vorgaben, Schicht.Stammdaten));
        Assert.True(Schichtregel.DarfReferenzieren(Schicht.Abwicklung, Schicht.Abwicklung));
        Assert.True(Schichtregel.DarfReferenzieren(Schicht.Stammdaten, Schicht.Stammdaten));
        Assert.True(Schichtregel.DarfReferenzieren(Schicht.Sichten, Schicht.Abwicklung));
        Assert.False(Schichtregel.DarfReferenzieren(Schicht.Stammdaten, Schicht.Vorgaben));
        Assert.False(Schichtregel.DarfReferenzieren(Schicht.Vorgaben, Schicht.Vorgaben));
        Assert.False(Schichtregel.DarfReferenzieren(Schicht.Sichten, Schicht.Technologie));
        Assert.False(Schichtregel.DarfReferenzieren(Schicht.Sichten, Schicht.Sichten));
        Assert.All(Enum.GetValues<Schicht>(), s => Assert.False(Schichtregel.DarfReferenzieren(s, Schicht.Technologie)));
    }

    [Fact]
    public void Kalkulation_nutzt_die_Ressourcen_in_der_Vorgabenschicht()
    {
        var k = Modullandschaft.Modul("kalkulation").Manifest;
        Assert.Equal(Schicht.Vorgaben, k.Schicht);
        Assert.Contains("ressourcen", k.Nutzt);
        Assert.Equal(Schicht.Stammdaten, Modullandschaft.Modul("material").Manifest.Schicht);
        Assert.Equal(Schicht.Stammdaten, Modullandschaft.Modul("ressourcen").Manifest.Schicht);
    }

    // ---- Vertragsarten ----

    private static IEnumerable<Type> AlleTypen() =>
        Modullandschaft.Module.SelectMany(m => m.Vertrag is { } v ? [m.Implementierung, v] : new[] { m.Implementierung }).SelectMany(a => a.GetTypes());

    [Fact]
    public void Ereignisse_liegen_im_Vertrag_des_Veroeffentlichers_und_stehen_im_Manifest()
    {
        var ereignisse = Modullandschaft.Vertraege.SelectMany(v => v.GetExportedTypes()).Where(t => typeof(IEreignis).IsAssignableFrom(t)).ToList();
        Assert.NotEmpty(ereignisse);
        foreach (var e in ereignisse)
        {
            var besitzer = Modullandschaft.Besitzer(e.Assembly)!;
            Assert.True(e.GetMethod("<Clone>$") is not null && e.IsSealed, $"{e.Name}: Ereignisse sind versiegelte records.");
            Assert.NotNull(e.GetCustomAttribute<EreignisAttribute>());
            Assert.Contains(e, besitzer.Manifest.Veroeffentlicht);
        }
        Assert.All(Modullandschaft.Module, m => Assert.All(m.Manifest.Veroeffentlicht, t => Assert.Equal(m.Vertrag, t.Assembly)));
        // Ereignisse gibt es nur in Verträgen, nicht in Implementierungen oder im Kern (dort nur die Grundtypen).
        Assert.DoesNotContain(Modullandschaft.Module.SelectMany(m => m.Implementierung.GetTypes()), t => typeof(IEreignis).IsAssignableFrom(t) && !t.IsInterface);
    }

    [Fact]
    public void Behandler_stehen_als_Abonnement_im_Manifest_und_hoeren_nur_auf_genutzte_Module()
    {
        foreach (var m in Modullandschaft.Module)
        {
            var behandelt = m.Implementierung.GetTypes()
                .Where(t => t is { IsAbstract: false, IsInterface: false })
                .SelectMany(t => t.GetInterfaces())
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEreignisbehandler<>))
                .Select(i => i.GetGenericArguments()[0])
                .ToHashSet();
            Assert.True(behandelt.SetEquals(m.Manifest.Abonniert), $"{m.Id}: Behandler für [{string.Join(", ", behandelt.Select(t => t.Name))}], Manifest abonniert [{string.Join(", ", m.Manifest.Abonniert.Select(t => t.Name))}].");
            Assert.All(m.Manifest.Abonniert, t => Assert.Contains(Modullandschaft.ModulVon(t)!.Id, m.Manifest.AlleAbhaengigkeiten));
        }
    }

    [Fact]
    public void Erweiterungspunkte_werden_nur_von_hoeheren_Modulen_implementiert()
    {
        var punkte = new[] { typeof(IModule).Assembly }.Concat(Modullandschaft.Vertraege)
            .SelectMany(a => a.GetExportedTypes())
            .Where(t => t.IsInterface && t.GetCustomAttribute<ErweiterungspunktAttribute>() is not null)
            .ToList();
        Assert.Contains(typeof(IBetriebskalender), punkte);
        Assert.Contains(typeof(INummernkreisBestand), punkte);
        Assert.Contains(typeof(IEinheitenverwendung), punkte);

        foreach (var punkt in punkte)
        {
            var definierer = Modullandschaft.ModulVon(punkt);
            var implementierer = Modullandschaft.Module
                .Where(m => m.Implementierung.GetTypes().Any(t => punkt.IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }))
                .ToList();
            if (definierer is not null)
            {
                Assert.All(implementierer, m => Assert.Contains(definierer.Id, m.Manifest.AlleAbhaengigkeiten));
            }
            if (!punkt.GetCustomAttribute<ErweiterungspunktAttribute>()!.Mehrfach)
            {
                Assert.True(implementierer.Count <= 1, $"{punkt.Name} erlaubt höchstens eine Implementierung: {string.Join(", ", implementierer)}");
            }
        }
        Assert.Equal(["ressourcen"], Modullandschaft.Module.Where(m => m.Implementierung.GetTypes().Any(t => typeof(IBetriebskalender).IsAssignableFrom(t) && !t.IsInterface)).Select(m => m.Id));
    }

    [Fact]
    public void Kernschnittstellen_mit_Modulimplementierung_sind_Erweiterungspunkte()
    {
        var kern = typeof(IModule).Assembly.GetExportedTypes().Where(t => t.IsInterface && !t.IsGenericType).ToList();
        var verstoesse = kern
            .Where(i => i.GetCustomAttribute<ErweiterungspunktAttribute>() is null && i != typeof(IModule))
            .Where(i => Modullandschaft.Module.Any(m => m.Implementierung.GetTypes().Any(t => i.IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })))
            .Select(i => i.Name)
            .ToList();

        Assert.True(verstoesse.Count == 0, $"Kernschnittstellen, die Module implementieren, brauchen [Erweiterungspunkt]: {string.Join(", ", verstoesse)}");
    }

    // ---- Feldrechte ----

    private static string JsonName(PropertyInfo p) => JsonNamingPolicy.CamelCase.ConvertName(p.Name);

    [Fact]
    public void Sensible_Vertragsfelder_tragen_das_Feldrecht_ihres_Moduls()
    {
        var verstoesse = new List<string>();
        foreach (var m in Modullandschaft.Module.Where(m => m.Vertrag is not null))
        {
            var feldrechte = (m.Manifest.Berechtigungen ?? []).Where(b => b.IstFeld && b.Felder is { Count: > 0 }).ToList();
            foreach (var p in m.Vertrag!.GetExportedTypes().SelectMany(t => t.GetProperties()))
            {
                var recht = p.GetCustomAttribute<FeldrechtAttribute>()?.Schluessel;
                var erwartet = feldrechte.Where(b => b.Felder!.Contains(JsonName(p), StringComparer.OrdinalIgnoreCase)).Select(b => b.Schluessel).ToList();
                if (erwartet.Count > 0 && (recht is null || !erwartet.Contains(recht)))
                {
                    verstoesse.Add($"{p.DeclaringType!.Name}.{p.Name} braucht [Feldrecht(\"{erwartet[0]}\")]");
                }
            }
        }
        Assert.True(verstoesse.Count == 0, string.Join("; ", verstoesse));
    }

    [Fact]
    public void Feldrechte_verweisen_auf_Feldberechtigungen_eigener_oder_genutzter_Module()
    {
        var katalog = new ModuleCatalog(Modullandschaft.Module.Select(m => m.Modul));
        var felder = katalog.Berechtigungen.Alle.Where(b => b.IstFeld).ToDictionary(b => b.Schluessel, b => b.Modul);
        var gefunden = 0;
        foreach (var t in AlleTypen())
        {
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (p.GetCustomAttribute<FeldrechtAttribute>() is not { } recht)
                {
                    continue;
                }
                gefunden++;
                Assert.True(felder.TryGetValue(recht.Schluessel, out var modul), $"{t.Name}.{p.Name}: {recht.Schluessel} ist keine Feldberechtigung.");
                var eigen = Modullandschaft.ModulVon(t)!;
                Assert.True(modul == eigen.Id || eigen.Manifest.AlleAbhaengigkeiten.Contains(modul!), $"{t.Name}.{p.Name}: {recht.Schluessel} gehört zu {modul}, das {eigen.Id} nicht nutzt.");
            }
        }
        Assert.True(gefunden >= 2);
    }

    // ---- Nummern ----

    [GeneratedRegex(@"Max(Async)?\([^;]*\)\s*\?\?\s*0\)\s*\+\s*1")]
    private static partial Regex MaxPlusEins();

    [Fact]
    public void Nummern_entstehen_nur_ueber_Nummernkreise_nicht_ueber_Max_plus_1()
    {
        var treffer = Directory.GetFiles(Path.Combine(Modullandschaft.Wurzel, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Select((z, i) => (f, i, z)))
            .Where(x => MaxPlusEins().IsMatch(x.z))
            .Select(x => $"{Path.GetRelativePath(Modullandschaft.Wurzel, x.f)}:{x.i + 1}")
            .ToList();

        Assert.True(treffer.Count == 0, $"Max + 1 ist nicht nebenläufigkeitssicher; INummernkreise verwenden: {string.Join(", ", treffer)}");
    }

    [Theory]
    [MemberData(nameof(Module))]
    public void Jeder_Nummernkreis_hat_einen_Bestand_im_eigenen_Modul(string id)
    {
        var m = Modullandschaft.Modul(id);
        var services = new ServiceCollection();
        m.Modul.RegisterServices(services, new ConfigurationBuilder().Build());
        var bestaende = services.Where(d => d.ServiceType == typeof(INummernkreisBestand)).Select(d => d.ImplementationType!).ToList();
        Assert.All(bestaende, b => Assert.Equal(m.Implementierung, b.Assembly));
        Assert.Equal(m.Manifest.Nummernkreise.Count > 0, bestaende.Count > 0);
    }

    // ---- Transaktionscodes ----

    [GeneratedRegex(@"^\s+([A-Z][A-Z0-9]+): \{ page: '([a-z-]+)'")]
    private static partial Regex TcodeZeile();

    [GeneratedRegex(@"case '([a-z-]+)':")]
    private static partial Regex Fall();

    [GeneratedRegex(@"return (null|'([a-z.]+)')")]
    private static partial Regex Rueckgabe();

    [Fact]
    public void Transaktionscodes_aus_Manifesten_und_Oberflaeche_stimmen_ueberein()
    {
        var router = File.ReadAllLines(Path.Combine(Modullandschaft.Wurzel, "web", "src", "lib", "router.ts"));
        var seiten = router.Select(z => TcodeZeile().Match(z)).Where(x => x.Success).ToDictionary(x => x.Groups[1].Value, x => x.Groups[2].Value);
        var recht = new Dictionary<string, string?>();
        var start = Array.FindIndex(router, z => z.StartsWith("export function berechtigungFuer", StringComparison.Ordinal));
        var offen = new List<string>();
        foreach (var zeile in router.Skip(start + 1).TakeWhile(z => z != "}"))
        {
            offen.AddRange(Fall().Matches(zeile).Select(x => x.Groups[1].Value));
            if (Rueckgabe().Match(zeile) is { Success: true } r)
            {
                var wert = r.Groups[2].Success ? r.Groups[2].Value : null;
                offen.ForEach(s => recht[s] = wert == "systemverwalter" ? null : wert);
                offen.Clear();
            }
        }

        var katalog = new ModuleCatalog(Modullandschaft.Module.Select(m => m.Modul));
        Assert.Equal(seiten.Keys.Order(StringComparer.Ordinal), katalog.Transaktionscodes.Keys.Order(StringComparer.Ordinal));
        Assert.All(katalog.Transaktionscodes.Values, t => Assert.True(recht[seiten[t.Code]] == t.Berechtigung,
            $"{t.Code}: Oberfläche verlangt {recht[seiten[t.Code]] ?? "nichts"}, Manifest {t.Berechtigung ?? "nichts"}."));
    }

    // ---- Katalogprüfungen beim Start ----

    private sealed class TestModul(ModuleManifest manifest) : IModule
    {
        public ModuleManifest Manifest { get; } = manifest;

        public void RegisterServices(IServiceCollection services, IConfiguration configuration)
        {
        }

        public void MapEndpoints(IEndpointRouteBuilder endpoints)
        {
        }
    }

    [Fact]
    public void Katalog_prueft_Ereignisse_und_Transaktionscodes()
    {
        static ModuleCatalog K(ModuleManifest m) => new([new TestModul(m)]);
        var basis = new ModuleManifest("material", "Material", "1", []);

        Assert.Contains("kein IEreignis", Assert.Throws<InvalidOperationException>(() => K(basis with { Veroeffentlicht = [typeof(string)] })).Message, StringComparison.Ordinal);
        Assert.Contains("Form auftrag.", Assert.Throws<InvalidOperationException>(() => K(new ModuleManifest("auftrag", "A", "1", []) { Veroeffentlicht = [typeof(Material.Contracts.ArtikelindexFreigegeben)] })).Message, StringComparison.Ordinal);
        Assert.Contains("eigenes Ereignis", Assert.Throws<InvalidOperationException>(() => K(basis with { Veroeffentlicht = [typeof(Material.Contracts.ArtikelindexFreigegeben)], Abonniert = [typeof(Material.Contracts.ArtikelindexFreigegeben)] })).Message, StringComparison.Ordinal);
        Assert.Equal(typeof(Material.Contracts.ArtikelindexFreigegeben), K(basis with { Veroeffentlicht = [typeof(Material.Contracts.ArtikelindexFreigegeben)] }).Ereignisarten["material.artikelindex.freigegeben"]);

        Assert.Contains("2 bis 8", Assert.Throws<InvalidOperationException>(() => K(basis with { Transaktionscodes = [new("x1", "X", null)] })).Message, StringComparison.Ordinal);
        Assert.Contains("nicht in diesem Modul", Assert.Throws<InvalidOperationException>(() => K(basis with { Transaktionscodes = [new("MX01", "X", "kalkulation.kalkulation.sehen")] })).Message, StringComparison.Ordinal);
        Assert.Contains("mehrfach", Assert.Throws<InvalidOperationException>(() => K(basis with { Transaktionscodes = [new("SU01", "X", null)] })).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Katalog_prueft_Vorgangstypen_und_Automatiken()
    {
        static ModuleCatalog K(ModuleManifest m) => new([new TestModul(m)]);
        static string Fehler(ModuleManifest m) => Assert.Throws<InvalidOperationException>(() => K(m)).Message;
        var basis = new ModuleManifest("material", "Material", "1", [], [new("material.artikel.sehen", "x", "g")]);
        var typ = new Vorgangstyp("material.freigabe.offen", "Freigeben", "Artikel", "material.artikel.sehen", Systemrollen.Arbeitsvorbereitung);
        var automatik = new AutomatikDefinition("material.freigabe.melden", "Melden", "Meldet.", Automatikstufe.Selbsttaetig, "Ausschalten.");

        var gut = K(basis with { Vorgangstypen = [typ], Automatiken = [automatik] });
        Assert.Same(typ, gut.Vorgangstypen[typ.Kennung]);
        Assert.Same(automatik, gut.Automatiken[automatik.Kennung]);

        Assert.Contains("Form material.", Fehler(basis with { Vorgangstypen = [typ with { Kennung = "auftrag.termin.offen" }] }), StringComparison.Ordinal);
        Assert.Contains("kein Recht dieses Moduls", Fehler(basis with { Vorgangstypen = [typ with { Sehen = "system.benutzer.sehen" }] }), StringComparison.Ordinal);
        Assert.Contains("mitgelieferte Rolle", Fehler(basis with { Vorgangstypen = [typ with { Rolle = "Chef" }] }), StringComparison.Ordinal);
        Assert.Contains("mehrfach", Fehler(basis with { Vorgangstypen = [typ, typ] }), StringComparison.Ordinal);
        Assert.Contains("höchstens 60", Fehler(basis with { Automatiken = [automatik with { Kennung = "material.freigabe." + new string('x', 60) }] }), StringComparison.Ordinal);
        // Leitplanke F16: selbsttätig läuft nur, was sich zurücknehmen lässt.
        Assert.Contains("Rücknahme", Fehler(basis with { Automatiken = [automatik with { Ruecknahme = " " }] }), StringComparison.Ordinal);
        Assert.Contains("mehrfach", Fehler(basis with { Automatiken = [automatik, automatik] }), StringComparison.Ordinal);
    }

    [Fact]
    public void Jede_Aufgabenquelle_gehoert_zu_Automatik_und_Vorgangstyp_des_eigenen_Manifests()
    {
        var gefunden = 0;
        foreach (var m in Modullandschaft.Module)
        {
            var services = new ServiceCollection();
            m.Modul.RegisterServices(services, new ConfigurationBuilder().Build());
            foreach (var quelle in services.Where(d => d.ServiceType == typeof(IAufgabenquelle)).Select(d => d.ImplementationType!))
            {
                // Kennungen brauchen weder Datenbank noch Dienste.
                var q = (IAufgabenquelle)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(quelle);
                Assert.Contains(m.Manifest.Automatiken, a => a.Kennung == q.Automatik && a.Stufe == Automatikstufe.Selbsttaetig);
                Assert.Contains(m.Manifest.Vorgangstypen, t => t.Kennung == q.Typ);
                gefunden++;
            }
            // Wer Aufgaben zu seinen Objekten führt, muss sie auch auflösen können; sonst stünde nur „nicht sichtbar“ da. Eine Aufgabe von Hand hat kein eigenes Objekt.
            Assert.True(m.Manifest.Vorgangstypen.All(t => t.Kennung == "vorgang.aufgabe.hand") || services.Any(d => d.ServiceType == typeof(IObjektbezugAufloeser)), $"{m.Id}: IObjektbezugAufloeser fehlt.");
        }
        Assert.True(gefunden >= 2);
    }

    [Fact]
    public void Automatik_steht_im_Namen_des_Systemkontexts_und_laesst_sich_zuruecklesen()
    {
        Assert.Equal("material.freigabe.melden", Kernel.Tenancy.Systemkontext.AutomatikAus("system (Automatik material.freigabe.melden)"));
        Assert.All(new[] { null, "system", "system (Ereignis material.artikel.freigegeben)", "demo.av" }, n => Assert.Null(Kernel.Tenancy.Systemkontext.AutomatikAus(n)));
    }
}
