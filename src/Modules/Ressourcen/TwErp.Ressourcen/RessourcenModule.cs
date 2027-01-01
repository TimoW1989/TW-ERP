using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;
using TwErp.Ressourcen.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Ressourcen;

/// <summary>
/// Ressourcen (Stammdaten): Arbeitsplätze und Gruppen, Schichtmodelle, Betriebskalender und das daraus folgende
/// Kapazitätsangebot, Betriebsmittel (Werkzeug, Vorrichtung, Form; eigen oder Kundeneigentum) und die
/// Kostenart Energie (Energiebedarf je Arbeitsplatz, Energiepreise mit Gültigkeit). Der Anwender legt seinen Maschinenpark selbst an. Bis Release v2026.12.1 hieß das Modul
/// <c>fertigungsplanung</c> (<see cref="FruehereKennung"/>); Fertigungsaufträge und Plantafel kommen in eigene Module.
/// </summary>
public sealed class RessourcenModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "ressourcen";

    /// <summary>Frühere Kennung (Schema und Rechtepräfix bis v2026.12.1); bestehende Installationen ziehen beim Migrieren um.</summary>
    public const string FruehereKennung = "fertigungsplanung";

    /// <summary>Stammdaten-Schicht; implementiert den Kern-Betriebskalender.</summary>
    public ModuleManifest Manifest { get; } = new(Kennung, "Ressourcen", "0.2.0", [], RessourcenBerechtigungen.Alle, RessourcenBerechtigungen.Rollen)
    {
        Schicht = Kernel.Modules.Schicht.Stammdaten,
        FruehereKennungen = [FruehereKennung],
        Nutzt = ["material", "vorgang"],
        Vorgangstypen = [Pruefaufgaben.Vorgangstyp],
        Automatiken = [Pruefaufgaben.Definition],
        Nummernkreise = [new(Betriebsmittelregeln.Nummernkreis, "Betriebsmittel", Betriebsmittelregeln.Nummernformat)],
        Transaktionscodes =
        [
            new("CR01", "Arbeitsplätze", RessourcenBerechtigungen.ArbeitsplatzSehen),
            new("CR02", "Arbeitsplatz ändern", RessourcenBerechtigungen.ArbeitsplatzSehen),
            new("OP4A", "Gruppen und Schichtmodelle", RessourcenBerechtigungen.StammdatenSehen),
            new("SCAL", "Betriebskalender", RessourcenBerechtigungen.KalenderSehen),
            new("CM01", "Kapazitätsübersicht", RessourcenBerechtigungen.ArbeitsplatzSehen),
            new("CF01", "Betriebsmittel anlegen", RessourcenBerechtigungen.BetriebsmittelAnlegen),
            new("CF02", "Betriebsmittel ändern", RessourcenBerechtigungen.BetriebsmittelSehen),
            new("CF03", "Betriebsmittel anzeigen", RessourcenBerechtigungen.BetriebsmittelSehen),
            new("OP4E", "Energiepreise", RessourcenBerechtigungen.StammdatenSehen),
            new("OP4P", "Presszeiten", RessourcenBerechtigungen.ArbeitsplatzSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<RessourcenDbContext>();
        services.AddScoped<IDemodaten, RessourcenDemodaten>();
        services.AddScoped<IDemozusatz, ZuschnittDemozusatz>();
        // Öffentlicher Vertrag für andere Module (z. B. Kalkulation): Arbeitsplätze mit Satz.
        services.AddScoped<IArbeitsplatzAuskunft, ArbeitsplatzAuskunft>();
        services.AddScoped<ISchichtzeiten, Schichtzeiten>();
        // Kern-Schnittstelle für Arbeitstage (Fristen, Termine) anderer Module.
        services.AddScoped<IBetriebskalender, Betriebskalender>();
        services.AddScoped<IBetriebsmittelAuskunft, BetriebsmittelAuskunft>();
        services.AddScoped<IBetriebsmitteluebergabe, Betriebsmitteluebergabe>();
        services.AddScoped<IEnergieAuskunft, EnergieAuskunft>();
        services.AddScoped<INummernkreisBestand, BetriebsmittelNummernbestand>();
        services.AddScoped<IObjektbezugAufloeser, Objektaufloeser>();
        services.AddScoped<INummernsuche, Ressourcennummernsuche>();
        services.AddScoped<IAufgabenquelle, Pruefaufgaben>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IWerkstoffverwendung, Presszeitverwendung>();
        services.AddScoped<IDemozusatz, PressenDemozusatz>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/ressourcen").WithTags("Ressourcen");

        // Ohne Datenbank nutzbar: Bundesländer und Feiertagsvorschlag eines Jahres (optional mit Landesfeiertagen).
        api.MapGet("/feiertage/bundeslaender", () => Results.Ok(Bundeslaender.Alle)).Berechtigung(RessourcenBerechtigungen.KalenderSehen);
        api.MapGet("/feiertage/vorschlag", (int? jahr, string? bundesland, bool? heiligabendSilvester) =>
            FeiertagsParameter.Lesen(jahr, bundesland) is { Fehler: { } fehler }
                ? fehler
                : Results.Ok(Feiertage.Vorschlag(jahr!.Value, FeiertagsParameter.Land(bundesland), heiligabendSilvester ?? false)))
            .Berechtigung(RessourcenBerechtigungen.KalenderSehen);
        // Fester Technologie-Katalog für Arbeitsplatz- und Gruppenpflege.
        api.MapGet("/technologien", () => Results.Ok(Technologie.Alle)).Berechtigung(RessourcenBerechtigungen.ArbeitsplatzSehen);
        api.MapGet("/betriebsmittel/stamm", () => Results.Ok(BetriebsmittelEndpunkte.Stamm())).Berechtigung(RessourcenBerechtigungen.BetriebsmittelSehen);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapStammdaten();
        gespeichert.MapArbeitsplaetze();
        gespeichert.MapKapazitaet();
        gespeichert.MapBetriebsmittel();
        gespeichert.MapEnergie();
        gespeichert.MapPresszeiten();
    }
}

/// <summary>Berechtigungen des Moduls Ressourcen und ihre Verteilung auf die mitgelieferten Rollen (Konzept Benutzerverwaltung 2.3).</summary>
public static class RessourcenBerechtigungen
{
    public const string ArbeitsplatzSehen = "ressourcen.arbeitsplatz.sehen";
    public const string ArbeitsplatzAnlegen = "ressourcen.arbeitsplatz.anlegen";
    public const string ArbeitsplatzAendern = "ressourcen.arbeitsplatz.aendern";
    public const string ArbeitsplatzLoeschen = "ressourcen.arbeitsplatz.loeschen";
    public const string SaetzeSehen = RessourcenFeldrechte.SaetzeSehen;
    public const string StammdatenSehen = "ressourcen.stammdaten.sehen";
    public const string StammdatenAendern = "ressourcen.stammdaten.aendern";
    public const string KalenderSehen = "ressourcen.kalender.sehen";
    public const string KalenderAendern = "ressourcen.kalender.aendern";
    public const string BetriebsmittelSehen = "ressourcen.betriebsmittel.sehen";
    public const string BetriebsmittelAnlegen = "ressourcen.betriebsmittel.anlegen";
    public const string BetriebsmittelAendern = "ressourcen.betriebsmittel.aendern";
    public const string BetriebsmittelLoeschen = "ressourcen.betriebsmittel.loeschen";

    public const string PresszeitAendern = "ressourcen.presszeit.aendern";

    private const string Arbeitsplaetze = "Arbeitsplätze";
    private const string Betriebsmittel = "Betriebsmittel";

    /// <summary>
    /// JSON-Felder, die nur mit <see cref="SaetzeSehen"/> ausgegeben werden (Feldfilter): Sätze und Kostenstelle, Energiepreise
    /// und Energiekosten (samt Rechenweg, er nennt die Preise), Anschaffungswert der Betriebsmittel.
    /// </summary>
    public static IReadOnlyList<string> SatzFelder { get; } =
    [
        "kostenstelle", "maschinenstundensatzEuro", "lohnstundensatzEuro", "stundensatzEuro",
        "energiepreisEuro", "energiekosten", "betriebEuroJeStunde", "bereitschaftEuroJeStunde", "anschaffungswertEuro",
    ];

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(ArbeitsplatzSehen, "Arbeitsplätze und Kapazität anzeigen", Arbeitsplaetze, AmTerminal: true),
        new(ArbeitsplatzAnlegen, "Arbeitsplätze anlegen", Arbeitsplaetze, Voraussetzt: [ArbeitsplatzSehen]),
        new(ArbeitsplatzAendern, "Arbeitsplätze ändern", Arbeitsplaetze, Voraussetzt: [ArbeitsplatzSehen]),
        new(ArbeitsplatzLoeschen, "Arbeitsplätze löschen", Arbeitsplaetze, Voraussetzt: [ArbeitsplatzSehen]),
        new(SaetzeSehen, "Stundensätze, Kostenstelle, Energiepreise und -kosten, Anschaffungswerte sehen", Arbeitsplaetze, IstFeld: true, Felder: SatzFelder),
        new(StammdatenSehen, "Gruppen, Schichtmodelle und Energiepreise anzeigen", "Gruppen und Schichtmodelle"),
        new(StammdatenAendern, "Gruppen, Schichtmodelle und Energiepreise pflegen (Preise nur mit Sätze sehen)", "Gruppen und Schichtmodelle", Voraussetzt: [StammdatenSehen]),
        new(KalenderSehen, "Betriebskalender und Feiertagsvorschlag anzeigen", "Betriebskalender", AmTerminal: true),
        new(KalenderAendern, "Betriebskalender pflegen", "Betriebskalender", Voraussetzt: [KalenderSehen]),
        new(BetriebsmittelSehen, "Betriebsmittel anzeigen", Betriebsmittel, AmTerminal: true),
        new(BetriebsmittelAnlegen, "Betriebsmittel anlegen", Betriebsmittel, Voraussetzt: [BetriebsmittelSehen]),
        new(BetriebsmittelAendern, "Betriebsmittel ändern", Betriebsmittel, Voraussetzt: [BetriebsmittelSehen]),
        new(BetriebsmittelLoeschen, "Betriebsmittel löschen", Betriebsmittel, Voraussetzt: [BetriebsmittelSehen]),
        new(PresszeitAendern, "Presszeiten pflegen", "Presszeiten", Voraussetzt: [ArbeitsplatzSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [ArbeitsplatzSehen, SaetzeSehen, StammdatenSehen, KalenderSehen, BetriebsmittelSehen],
        [Systemrollen.Arbeitsvorbereitung] =
        [
            ArbeitsplatzSehen, ArbeitsplatzAnlegen, ArbeitsplatzAendern, ArbeitsplatzLoeschen, SaetzeSehen, StammdatenSehen, StammdatenAendern, KalenderSehen, KalenderAendern,
            BetriebsmittelSehen, BetriebsmittelAnlegen, BetriebsmittelAendern, BetriebsmittelLoeschen, PresszeitAendern,
        ],
        [Systemrollen.Meister] = [ArbeitsplatzSehen, StammdatenSehen, KalenderSehen, BetriebsmittelSehen],
        [Systemrollen.Werker] = [ArbeitsplatzSehen, KalenderSehen, BetriebsmittelSehen],
        [Systemrollen.Pruefmittelbeauftragter] = [ArbeitsplatzSehen],
        [Systemrollen.Werkzeugverwalter] = [ArbeitsplatzSehen, BetriebsmittelSehen],
        [Systemrollen.Qualitaet] = [ArbeitsplatzSehen],
        [Systemrollen.NurLesen] = [ArbeitsplatzSehen, StammdatenSehen, KalenderSehen, BetriebsmittelSehen],
    };
}
