using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Fertigung.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Qualitaet.Contracts;
using TwErp.Qualitaet.Domain;
using TwErp.Qualitaet.Persistenz;
using TwErp.Vorgang.Contracts;

namespace TwErp.Qualitaet;

/// <summary>Qualität: Befunde mit Entscheid und Sperre, Reklamationen mit Maßnahmen und 8D-Bericht, der gemeinsame Fehlerkatalog. Die Menge in Klärung führt die Fertigung; sie kennt dieses Modul nicht.</summary>
public sealed class QualitaetModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "qualitaet";

    public ModuleManifest Manifest { get; } = new(Kennung, "Qualität", "0.1.0", [], QualitaetBerechtigungen.Alle, QualitaetBerechtigungen.Rollen)
    {
        Schicht = Schicht.Abwicklung,
        Nutzt = ["fertigung", "auftrag", "material", "partner", "dms", "druck", "vorgang"],
        Veroeffentlicht = [typeof(BefundGemeldet), typeof(SperreGesetzt), typeof(SperreAufgehoben), typeof(ReklamationAbgeschlossen)],
        Abonniert = [typeof(AusschussGemeldet), typeof(ArbeitsgangGemeldet)],
        Vorgangstypen = [Entscheidaufgabe.Vorgangstyp, Freigabeaufgabe.Vorgangstyp, Reklamationsaufgabe.Vorgangstyp, Massnahmenaufgabe.Vorgangstyp, Wirksamkeitsaufgabe.Vorgangstyp, Qualitaetsfragen.Kunde],
        Automatiken = [.. Qualitaetsaufgaben.Definitionen],
        Nummernkreise = [new(Qualitaetsregeln.Befundkreis, "Befunde", Qualitaetsregeln.Befundformat), new(Qualitaetsregeln.Reklamationskreis, "Reklamationen", Qualitaetsregeln.Reklamationsformat)],
        Transaktionscodes =
        [
            new("QM01", "Befund oder Reklamation erfassen", QualitaetBerechtigungen.Melden),
            new("QM02", "Befund oder Reklamation bearbeiten", QualitaetBerechtigungen.Sehen),
            new("QM03", "Befund oder Reklamation anzeigen", QualitaetBerechtigungen.Sehen),
            new("QM05", "Befunde, Reklamationen, Maßnahmen", QualitaetBerechtigungen.Sehen),
            new("OQM1", "Qualität einstellen", QualitaetBerechtigungen.Sehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<QualitaetDbContext>();
        services.AddScoped<Katalogdienst>();
        services.AddScoped<IGrundkatalog>(d => d.GetRequiredService<Katalogdienst>());
        services.AddScoped<Befunddienst>();
        services.AddScoped<IBefundMelden>(d => d.GetRequiredService<Befunddienst>());
        services.AddScoped<Reklamationsdienst>();
        services.AddScoped<IEreignisbehandler<AusschussGemeldet>, Ausschussbehandler>();
        services.AddScoped<IEreignisbehandler<ArbeitsgangGemeldet>, Stoerungsbehandler>();
        services.AddScoped<IAufgabenquelle, Entscheidaufgabe>();
        services.AddScoped<IAufgabenquelle, Freigabeaufgabe>();
        services.AddScoped<IAufgabenquelle, Reklamationsaufgabe>();
        services.AddScoped<IAufgabenquelle, Massnahmenaufgabe>();
        services.AddScoped<IAufgabenquelle, Wirksamkeitsaufgabe>();
        services.AddScoped<IRueckfragenobjekt, QualitaetRueckfragen>();
        services.AddScoped<IObjektbezugAufloeser, Qualitaetsaufloeser>();
        services.AddScoped<IDokumentobjekt, BefundDokumente>();
        services.AddScoped<IDokumentobjekt, ReklamationDokumente>();
        services.AddScoped<INummernkreisBestand, Qualitaetsnummernbestand>();
        services.AddScoped<INummernsuche, Qualitaetsnummernsuche>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IChargenverwendung, Chargenverwendung>();
        services.AddScoped<IDemodaten, QualitaetDemodaten>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/qualitaet").WithTags("Qualität").MapGroup("").ErfordertDatenbankUndMandant();
        api.MapBefunde();
        api.MapReklamationen();
        api.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen.</summary>
public static class QualitaetBerechtigungen
{
    public const string Sehen = "qualitaet.befund.sehen";
    public const string Melden = "qualitaet.befund.melden";
    public const string Entscheiden = "qualitaet.befund.entscheiden";
    public const string SonderfreigabeErteilen = "qualitaet.sonderfreigabe.erteilen";
    public const string ReklamationBearbeiten = "qualitaet.reklamation.bearbeiten";
    public const string BerichtAusgeben = "qualitaet.bericht.ausgeben";
    public const string EinstellungAendern = "qualitaet.einstellung.aendern";

    private const string Gruppe = "Qualität";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Befunde, Reklamationen und Maßnahmen sehen", Gruppe),
        new(QualitaetFeldrechte.PartnerSehen, "Kunde und Lieferant an Reklamationen sehen", Gruppe, IstFeld: true, Voraussetzt: [Sehen], Felder: ["partner", "partnername", "auftrag", "fremdreferenz"]),
        new(QualitaetFeldrechte.KostenSehen, "Kosten einer Reklamation sehen und eintragen", Gruppe, IstFeld: true, Voraussetzt: [Sehen], Felder: ["kostenEuro"]),
        new(Melden, "Befund melden (QM01)", Gruppe, AmTerminal: true),
        new(Entscheiden, "Über Teile in Klärung entscheiden, Auftrag und Charge sperren und freigeben", Gruppe, Voraussetzt: [Sehen]),
        new(SonderfreigabeErteilen, "Sonderfreigabe erteilen oder ablehnen", Gruppe, Voraussetzt: [Sehen]),
        new(ReklamationBearbeiten, "Reklamationen erfassen, Maßnahmen vergeben und abschließen", Gruppe, Voraussetzt: [Sehen, QualitaetFeldrechte.PartnerSehen, Melden]),
        new(BerichtAusgeben, "8D-Bericht ausgeben", Gruppe, Voraussetzt: [Sehen, QualitaetFeldrechte.PartnerSehen]),
        new(EinstellungAendern, "Fehlerkatalog, Fristen und Sonderfreigabe einstellen (OQM1)", Gruppe, Voraussetzt: [Sehen]),
    ];

    private static readonly string[] Vertrieb = [Sehen, QualitaetFeldrechte.PartnerSehen, Melden, ReklamationBearbeiten, BerichtAusgeben];

    /// <summary>Der Werker meldet, sieht die Liste aber nicht. Meist genügt ihm CO11: Ausschuss und Störknopf legen den Befund von selbst an.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Werker] = [Melden],
        [Systemrollen.Meister] = [Sehen, Melden, Entscheiden],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, QualitaetFeldrechte.PartnerSehen, Melden, BerichtAusgeben],
        [Systemrollen.Vertrieb] = Vertrieb,
        [Systemrollen.Vertriebsleitung] = Vertrieb,
        [Systemrollen.Qualitaet] = [.. Alle.Select(b => b.Schluessel)],
        [Systemrollen.NurLesen] = [Sehen],
    };
}
