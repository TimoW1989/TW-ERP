using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;
using TwErp.Pruefmittel.Persistenz;
using TwErp.Ressourcen.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Pruefmittel;

/// <summary>Prüfmittel: Stamm, Kalibrierplan, Kalibriervorgänge mit Messprotokoll, Meldung und Sperre, Fälligkeit und Etikett, Ausgabe und Versand ans Labor. Belege anderer Module kennt das Modul nicht.</summary>
public sealed class PruefmittelModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "pruefmittel";

    public ModuleManifest Manifest { get; } = new(Kennung, "Prüfmittel", "0.1.0", ["ressourcen"], PruefmittelBerechtigungen.Alle, PruefmittelBerechtigungen.Rollen)
    {
        Schicht = Schicht.Stammdaten,
        Nutzt = ["dms", "druck", "vorgang"],
        Veroeffentlicht = [typeof(PruefmittelGesperrt), typeof(PruefmittelFreigegeben), typeof(KalibrierungAbgeschlossen)],
        Vorgangstypen = [Fristaufgabe.Vorgangstyp, Meldungsaufgabe.Vorgangstyp, Bewertungsaufgabe.Vorgangstyp, Ruecklaufaufgabe.Vorgangstyp],
        Automatiken = [.. Pruefmittelaufgaben.Definitionen],
        Nummernkreise = [new(Pruefmittelregeln.Nummernkreis, "Prüfmittel", Pruefmittelregeln.Nummernformat), new(Pruefmittelregeln.Vorgangskreis, "Kalibrierungen", Pruefmittelregeln.Vorgangsformat),
            new(Versandregeln.Sendungskreis, "Prüfmittelsendungen", Versandregeln.Sendungsformat)],
        Transaktionscodes =
        [
            new("PM01", "Prüfmittel anlegen", PruefmittelBerechtigungen.Anlegen),
            new("PM02", "Prüfmittel ändern", PruefmittelBerechtigungen.Sehen),
            new("PM03", "Prüfmittel anzeigen", PruefmittelBerechtigungen.Sehen),
            new("PM05", "Prüfmittel und Fälligkeit", PruefmittelBerechtigungen.Sehen),
            new("PM11", "Prüfmittel kalibrieren", PruefmittelBerechtigungen.Erfassen),
            new("PM13", "Kalibrierung anzeigen", PruefmittelBerechtigungen.Sehen),
            new("PM21", "Prüfmittel ausgeben", PruefmittelBerechtigungen.AusgabeBuchen),
            new("PM31", "Prüfmittel ans Labor", PruefmittelBerechtigungen.SendungBearbeiten),
            new("OPM1", "Prüfmittel einstellen", PruefmittelBerechtigungen.Sehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<PruefmittelDbContext>();
        services.AddScoped<Pruefmitteldienst>();
        services.AddScoped<IPruefmittelAuskunft, PruefmittelAuskunft>();
        services.AddScoped<IPruefmittelsperre, Pruefmittelsperre>();
        services.AddScoped<IAufgabenquelle, Fristaufgabe>();
        services.AddScoped<IAufgabenquelle, Meldungsaufgabe>();
        services.AddScoped<IAufgabenquelle, Bewertungsaufgabe>();
        services.AddScoped<IAufgabenquelle, Ruecklaufaufgabe>();
        services.AddScoped<IObjektbezugAufloeser, Pruefmittelaufloeser>();
        services.AddScoped<IDokumentobjekt, PruefmittelDokumente>();
        services.AddScoped<IDokumentobjekt, KalibrierungDokumente>();
        services.AddScoped<INummernkreisBestand, Pruefmittelnummernbestand>();
        services.AddScoped<INummernsuche, Pruefmittelnummernsuche>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IArbeitsplatzverwendung, Arbeitsplatzverwendung>();
        services.AddScoped<IDemodaten, PruefmittelDemodaten>();
        services.AddSingleton<Betriebsmittelumzug>();
        services.AddHostedService(d => d.GetRequiredService<Betriebsmittelumzug>());
        services.AddSingleton<IMigrationsnacharbeit>(d => d.GetRequiredService<Betriebsmittelumzug>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/pruefmittel").WithTags("Prüfmittel").MapGroup("").ErfordertDatenbankUndMandant();
        api.MapPruefmittel();
        api.MapKalibrierungen();
        api.MapProtokolle();
        api.MapAusgaben();
        api.MapSendungen();
        api.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Prüfmittel, Abschnitt 8.2).</summary>
public static class PruefmittelBerechtigungen
{
    public const string Sehen = "pruefmittel.pruefmittel.sehen";
    public const string Anlegen = "pruefmittel.pruefmittel.anlegen";
    public const string Aendern = "pruefmittel.pruefmittel.aendern";
    public const string Sperren = "pruefmittel.pruefmittel.sperren";
    public const string Freigeben = "pruefmittel.pruefmittel.freigeben";
    public const string Uebersteuern = "pruefmittel.frist.uebersteuern";
    public const string Erfassen = "pruefmittel.kalibrierung.erfassen";
    public const string Abschliessen = "pruefmittel.kalibrierung.abschliessen";
    public const string AusgabeBuchen = "pruefmittel.ausgabe.buchen";
    public const string SendungBearbeiten = "pruefmittel.sendung.bearbeiten";
    public const string EinstellungAendern = "pruefmittel.einstellung.aendern";

    private const string Gruppe = "Prüfmittel";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Prüfmittel mit Status, Frist und Kalibrierungen sehen", Gruppe, AmTerminal: true),
        new(PruefmittelFeldrechte.KostenSehen, "Anschaffungswert und Kosten der Kalibrierung sehen", Gruppe, IstFeld: true, Voraussetzt: [Sehen], Felder: ["anschaffungswertEuro", "kostenEuro", "kosten12MonateEuro"]),
        new(Anlegen, "Prüfmittel anlegen", Gruppe, Voraussetzt: [Sehen]),
        new(Aendern, "Prüfmittel und Kalibrierplan ändern, ausmustern", Gruppe, Voraussetzt: [Sehen]),
        new(Sperren, "Prüfmittel sperren: Sturz, Schaden, Verdacht oder Verlust melden", Gruppe, AmTerminal: true, Voraussetzt: [Sehen]),
        new(Freigeben, "Prüfmittel freigeben und seine Klasse ändern", Gruppe, Voraussetzt: [Sehen]),
        new(Uebersteuern, "Abgelaufene Frist für wenige Tage übersteuern", Gruppe, Voraussetzt: [Sehen]),
        new(Erfassen, "Kalibrierung eintragen", Gruppe, Voraussetzt: [Sehen]),
        new(Abschliessen, "Kalibrierung bewerten, abschließen und stornieren", Gruppe, Voraussetzt: [Sehen, Erfassen]),
        new(AusgabeBuchen, "Prüfmittel ausgeben und zurücknehmen (PM21)", Gruppe, AmTerminal: true, Voraussetzt: [Sehen]),
        new(SendungBearbeiten, "Prüfmittel ans Labor senden und zurückbuchen (PM31)", Gruppe, Voraussetzt: [Sehen]),
        new(EinstellungAendern, "Typen, Vorlauf und Übersteuern pflegen (OPM1)", Gruppe, Voraussetzt: [Sehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Werker] = [Sehen, Sperren, AusgabeBuchen],
        [Systemrollen.Meister] = [Sehen, Sperren, Uebersteuern, Erfassen, AusgabeBuchen],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, PruefmittelFeldrechte.KostenSehen, Anlegen, Aendern, Sperren, Erfassen, AusgabeBuchen, SendungBearbeiten],
        [Systemrollen.Pruefmittelbeauftragter] = [.. Alle.Select(b => b.Schluessel)],
        [Systemrollen.NurLesen] = [Sehen],
    };
}
