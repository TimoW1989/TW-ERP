using TwErp.Kernel.Betrieb;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TwErp.Kernel.Data.Ereignisse;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Mengen;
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
        services.AddScoped<MandantKontext>();
        services.AddScoped<IMandantKontext>(sp => sp.GetRequiredService<MandantKontext>());
        services.AddScoped<Systemlauf>();
        services.AddModulDbContext<KernDbContext>();
        services.AddScoped<IMandantVerzeichnis, MandantVerzeichnis>();
        services.AddScoped<DemoMandant>();
        // Eigene Zähleinheiten (CUNI): Auskunft für Module, Demodaten vor denen der Module.
        services.AddScoped<IZaehleinheiten, ZaehleinheitVerzeichnis>();
        services.AddScoped<IDemodaten, KernDemodaten>();
        services.AddScoped<Protokollschalter>();
        // Nummernkreise (Zielmodell „Nummernkreise“): Kreise aus den Manifesten, Stand in kern.nummernkreis.
        services.AddScoped<INummernkreise, Nummernkreisdienst>();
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

        var migration = konfiguration.GetValue("Datenbank:MigrationBeimStart", umgebung.IsDevelopment());
        // Prod hat nie Demodaten (Mandant 900, Demobenutzer mit bekannten Passwörtern) – auch nicht bei falscher Konfiguration.
        var prod = UmgebungOptionen.Lesen(konfiguration).Kennung == UmgebungOptionen.Prod;
        return new DatenbankOptionen(
            konfiguration.GetConnectionString(DatenbankOptionen.Verbindungsname),
            praefix,
            migration,
            !prod && konfiguration.GetValue("Datenbank:DemoBeimStart", migration));
    }

    [GeneratedRegex("^[a-z0-9_]{0,30}$")]
    private static partial Regex Praefixformat();
}

internal sealed class ModulDatenbank<TContext>(TContext kontext) : IModulDatenbank
    where TContext : ModulDbContext
{
    public string Schema => kontext.Schema;

    public Task MigrierenAsync(CancellationToken ct = default) => kontext.Database.MigrateAsync(ct);

    public async Task<IReadOnlyList<string>> AusstehendeMigrationenAsync(CancellationToken ct = default) =>
        [.. await kontext.Database.GetPendingMigrationsAsync(ct)];
}
