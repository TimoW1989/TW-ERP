using TwErp.Kernel.Betrieb;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data;

/// <summary>Registrierung der Persistenz für Kern und Module.</summary>
public static partial class DatenbankDienste
{
    /// <summary>
    /// Kern-Persistenz: Datenbankeinstellungen, Mandantenkontext, Mandantenstamm, Demomandant.
    /// Liest die Konfiguration erst beim Auflösen, damit Tests sie überschreiben können.
    /// </summary>
    public static IServiceCollection AddKernDatenbank(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton(sp => UmgebungOptionen.Lesen(sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton(sp => LeseOptionen(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IHostEnvironment>()));
        services.AddSingleton<Uebersetzungsspeicher>();
        services.AddScoped<MandantKontext>();
        services.AddScoped<IMandantKontext>(sp => sp.GetRequiredService<MandantKontext>());
        services.AddScoped<Systemlauf>();
        services.AddModulDbContext<KernDbContext>();
        services.AddScoped<IMandantVerzeichnis, MandantVerzeichnis>();
        services.AddSingleton<Demoreihe>();
        services.AddScoped<DemoMandant>();
        // Eigene Zähleinheiten (CUNI): Auskunft für Module, Demodaten vor denen der Module.
        services.AddScoped<IZaehleinheiten, ZaehleinheitVerzeichnis>();
        services.AddScoped<IDemodaten, KernDemodaten>();
        services.AddScoped<Protokollschalter>();
        // Nummernkreise (Zielmodell „Nummernkreise“): Kreise aus den Manifesten, Stand in kern.nummernkreis.
        services.AddScoped<Nummernkreisdienst>();
        services.AddScoped<INummernkreise>(sp => sp.GetRequiredService<Nummernkreisdienst>());
        // Automatiken (Leitplanke F16): Schalter je Mandant und Vorschlagsspeicher.
        services.AddScoped<IAutomatiken, Automatikschalter>();
        services.AddScoped<IVorschlaege, Vorschlagsspeicher>();
        // Verbrauchter Bereich → 409 mit Klartext, egal welches Modul die Nummer zieht.
        services.AddExceptionHandler<NummernkreisErschoepftHandler>();
        // Keine Verbindung frei → 503 mit Klartext; Endpunkte mit zwei Verbindungen begrenzt der Vorrat.
        services.AddExceptionHandler<DatenbankAusgelastetHandler>();
        services.AddSingleton(sp => new Verbindungsvorrat(PoolgrenzeAus(sp.GetRequiredService<DatenbankOptionen>().Verbindung)));
        return services;
    }

    /// <summary>DbContext eines Moduls samt Migration; ohne Verbindungszeichenfolge ohne Verbindung (Endpunkte antworten 503).</summary>
    public static IServiceCollection AddModulDbContext<TContext>(this IServiceCollection services)
        where TContext : ModulDbContext
    {
        services.AddDbContext<TContext>((sp, o) =>
        {
            var datenbank = sp.GetRequiredService<DatenbankOptionen>();
            if (datenbank.IstKonfiguriert)
            {
                o.UseNpgsql(datenbank.Verbindung);
            }
            else
            {
                o.UseNpgsql();
            }
            // Ein eigener Speicher je Host heißt ein eigener Dienstsatz in EF; mehrere Hosts in einem Prozess gibt es nur in Tests, dort ist das gewollt.
            o.UseMemoryCache(sp.GetRequiredService<Uebersetzungsspeicher>()).ConfigureWarnings(w => w.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning));
        });
        services.AddScoped<IModulDatenbank, ModulDatenbank<TContext>>();
        services.AddScoped<IAenderungsleser, Aenderungsleser<TContext>>();
        services.AddScoped<IAusgangsbuch, Ausgangsbuch<TContext>>();
        return services;
    }

    public static DatenbankOptionen LeseOptionen(IConfiguration konfiguration, IHostEnvironment umgebung)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        ArgumentNullException.ThrowIfNull(umgebung);

        var praefix = konfiguration["Datenbank:SchemaPraefix"] ?? "";
        if (!Praefixformat().IsMatch(praefix))
        {
            throw new InvalidOperationException("Datenbank:SchemaPraefix darf nur a-z, 0-9 und _ enthalten.");
        }

        var grenze = konfiguration.GetValue("Datenbank:Poolgrenze", Poolgrenze);
        if (grenze is < 5 or > 1000)
        {
            throw new InvalidOperationException("Datenbank:Poolgrenze muss zwischen 5 und 1000 liegen.");
        }

        var migration = konfiguration.GetValue("Datenbank:MigrationBeimStart", umgebung.IsDevelopment());
        // Prod hat nie Demodaten (Mandant 900, Demobenutzer mit bekannten Passwörtern) – auch nicht bei falscher Konfiguration.
        var prod = UmgebungOptionen.Lesen(konfiguration).Kennung == UmgebungOptionen.Prod;
        return new DatenbankOptionen(
            MitPoolgrenze(konfiguration.GetConnectionString(DatenbankOptionen.Verbindungsname), grenze),
            praefix,
            migration,
            !prod && konfiguration.GetValue("Datenbank:DemoBeimStart", migration));
    }

    /// <summary>
    /// Höchstzahl gleichzeitiger Verbindungen, wenn weder <c>Datenbank:Poolgrenze</c> noch die Verbindungszeichenfolge eine nennt. PostgreSQL erlaubt ab Werk 100
    /// und hält davon einige für Verwalter frei; der Vorgabewert des Treibers ist ebenfalls 100. Unter Last lehnte der
    /// Server Verbindungen ab (53300), statt dass Anfragen kurz auf eine freie warten. Der Rest bleibt für Sicherung und Wartung.
    /// </summary>
    public const int Poolgrenze = 60;

    /// <summary>Wirksame Grenze der Verbindungszeichenfolge; Unlesbares zählt wie die Vorgabe.</summary>
    private static int PoolgrenzeAus(string? verbindung)
    {
        try
        {
            return new Npgsql.NpgsqlConnectionStringBuilder(verbindung).MaxPoolSize;
        }
        catch (ArgumentException)
        {
            return Poolgrenze;
        }
    }

    /// <summary>Setzt die Grenze, wenn die Verbindungszeichenfolge keine eigene nennt; Unlesbares bleibt unverändert.</summary>
    public static string? MitPoolgrenze(string? verbindung, int grenze = Poolgrenze)
    {
        if (string.IsNullOrWhiteSpace(verbindung))
        {
            return verbindung;
        }
        try
        {
            var teile = new Npgsql.NpgsqlConnectionStringBuilder(verbindung);
            if (teile.MaxPoolSize != new Npgsql.NpgsqlConnectionStringBuilder().MaxPoolSize)
            {
                return verbindung;
            }
            teile.MaxPoolSize = grenze;
            return teile.ConnectionString;
        }
        catch (ArgumentException)
        {
            // Die Meldung beim Verbinden ist genauer; hier nichts ausgeben, die Zeichenfolge enthält das Passwort.
            return verbindung;
        }
    }

    [GeneratedRegex("^[a-z0-9_]{0,30}$")]
    private static partial Regex Praefixformat();
}

internal sealed class ModulDatenbank<TContext>(TContext kontext, IServiceProvider dienste) : IModulDatenbank
    where TContext : ModulDbContext
{
    private static readonly TimeSpan Migrationsdauer = TimeSpan.FromHours(1);

    public string Schema => kontext.Schema;

    public async Task MigrierenAsync(CancellationToken ct = default)
    {
        await Schemaumzug.UmziehenAsync(kontext, FruehereSchemas(), ct);
        // Neue berechnete Spalten und Indizes schreiben große Tabellen um; die 30 s einer gewöhnlichen Abfrage reichen dafür nicht.
        var bisher = kontext.Database.GetCommandTimeout();
        kontext.Database.SetCommandTimeout(Migrationsdauer);
        await kontext.Database.MigrateAsync(ct);
        kontext.Database.SetCommandTimeout(bisher);
    }

    /// <summary>Steht ein Umzug aus einem früheren Schema an, zuerst nur dieser (die Historie liegt noch im alten Schema).</summary>
    public async Task<IReadOnlyList<string>> AusstehendeMigrationenAsync(CancellationToken ct = default) =>
        await Schemaumzug.AltesSchemaAsync(kontext, FruehereSchemas(), ct) is { } alt
            ? [$"Schema {alt} → {kontext.Schema} umbenennen"]
            : [.. await kontext.Database.GetPendingMigrationsAsync(ct)];

    /// <summary>Physische Namen der früheren Schemas (Manifest <c>FruehereKennungen</c>, mit Testpräfix).</summary>
    private List<string> FruehereSchemas() =>
        [.. (dienste.GetService<ModuleCatalog>()?.FruehereKennungen(kontext.LogischesSchema) ?? []).Select(k => kontext.SchemaPraefix + k)];
}

/// <summary>
/// Umzug eines umbenannten Moduls: das frühere Schema wird vor den Migrationen mit <c>ALTER SCHEMA … RENAME</c>
/// umbenannt. Tabellen, Daten, Änderungsprotokoll und Migrationshistorie (<c>__ef_migrations_history</c> liegt im
/// Schema) ziehen damit unverändert um; die Migrations-Ids bleiben gleich, EF findet sie im neuen Schema wieder.
/// </summary>
internal static class Schemaumzug
{
    /// <summary>Früheres Schema, das umzuziehen ist; null ohne Umzug. Gibt es altes und neues Schema zugleich, bricht der Start ab.</summary>
    public static async Task<string?> AltesSchemaAsync(ModulDbContext kontext, IReadOnlyList<string> frueher, CancellationToken ct)
    {
        if (frueher.Count == 0)
        {
            return null;
        }
        string[] namen = [.. frueher, kontext.Schema];
        var vorhanden = await kontext.Database
            .SqlQueryRaw<string>("select nspname as \"Value\" from pg_namespace where nspname = any({0})", [namen])
            .ToListAsync(ct);
        var alte = frueher.Where(vorhanden.Contains).ToList();
        if (alte.Count == 0)
        {
            return null;
        }
        if (alte.Count > 1 || vorhanden.Contains(kontext.Schema))
        {
            throw new InvalidOperationException(
                $"Schema {kontext.Schema} lässt sich nicht übernehmen: es gibt zugleich {string.Join(", ", alte.Append(kontext.Schema).Distinct())}. "
                + "Vor dem Start klären, welches Schema die Daten hält (Sicherung), und das andere entfernen.");
        }
        return alte[0];
    }

    public static async Task UmziehenAsync(ModulDbContext kontext, IReadOnlyList<string> frueher, CancellationToken ct)
    {
        if (await AltesSchemaAsync(kontext, frueher, ct) is not { } alt)
        {
            return;
        }
        // Namen sind geprüft (Präfix und Kennung nur a-z, 0-9, _) und stehen in Anführungszeichen.
        var sql = "alter schema \"" + alt + "\" rename to \"" + kontext.Schema + "\"";
        await kontext.Database.ExecuteSqlRawAsync(sql, ct);
    }
}
