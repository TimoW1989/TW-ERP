using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Material.Contracts;
using TwErp.Ressourcen.Contracts;
using TwErp.Kalkulation.Contracts;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Fremdleistungen;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Persistenz;
using TwErp.Kalkulation.Persistenz.Anfragen;
using TwErp.Kalkulation.Persistenz.Fremdleistungen;
using TwErp.Kernel.Data;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Preise.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Kalkulation;

public sealed class KalkulationModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "kalkulation";

    /// <summary>
    /// Vorgaben-Schicht; nutzt optional <c>ressourcen</c> (Arbeitsplätze und Sätze), <c>material</c> (Artikel mit Index, Werkstoff,
    /// Zuschnittgewicht, Vorartikel), <c>partner</c> (Kunde der Anfrage), <c>dms</c> (Dokumente) und <c>vorgang</c> (Aufgaben).
    /// </summary>
    public ModuleManifest Manifest { get; } = new(Kennung, "Kalkulation", "0.1.0", [], KalkulationBerechtigungen.Alle, KalkulationBerechtigungen.Rollen)
    {
        Schicht = Schicht.Vorgaben,
        Nutzt = ["dms", "material", "partner", "preise", "ressourcen", "vorgang"],
        Veroeffentlicht = [typeof(KalkulationFreigegeben)],
        Abonniert = [typeof(ArtikelindexNachgereicht)],
        Vorgangstypen = [Kalkulationsaufgaben.Vorgangstyp, .. Anfrageaufgabe.Typen, Kalkulationsfragen.Position, Kalkulationsfragen.Kalkulation],
        Automatiken = [Kalkulationsaufgaben.Definition, .. Anfrageaufgabe.Definitionen, FremdleistungEndpunkte.Automatik, TextEndpunkte.Automatik],
        Nummernkreise = [new(KalkulationNummernbestand.Kreis, "Kalkulationen", "{N}"), AnfrageNummernbestand.Definition],
        Transaktionscodes =
        [
            new("KA01", "Kalkulation anlegen", KalkulationBerechtigungen.Anlegen),
            new("KA02", "Kalkulation ändern", KalkulationBerechtigungen.Sehen),
            new("KA03", "Kalkulation anzeigen", KalkulationBerechtigungen.Sehen),
            new("KA11", "Schnittwerte", KalkulationBerechtigungen.SchnittwerteSehen),
            new("KA12", "Preise Fremdleistungen", KalkulationBerechtigungen.FremdleistungSehen),
            new("KA13", "Richtpreise Material", KalkulationBerechtigungen.RichtpreisSehen),
            new("KA14", "Arbeitsgangfolgen", KalkulationBerechtigungen.Sehen),
            new("KA21", "Anfrage anlegen", KalkulationBerechtigungen.AnfrageAendern),
            new("KA22", "Anfrage bearbeiten", KalkulationBerechtigungen.AnfrageSehen),
            new("KA23", "Anfrage anzeigen", KalkulationBerechtigungen.AnfrageSehen),
            new("KA31", "Verschnittplan", KalkulationBerechtigungen.VerschnittRechnen),
            new("KS01", "Kalkulationsschema anlegen", KalkulationBerechtigungen.SchemaAendern),
            new("KS02", "Kalkulationsschema ändern", KalkulationBerechtigungen.SchemaSehen),
            new("KS03", "Kalkulationsschema anzeigen", KalkulationBerechtigungen.SchemaSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        // Der Rechenkern selbst ist reine Fachlogik; gespeichert wird im Schema "kalkulation".
        services.AddModulDbContext<KalkulationDbContext>();
        // Migration M4: Schnappschuss „Regelwerk 1“ für den Altbestand beim Start (abschaltbar: Kalkulation:AltbestandBeimStart).
        services.AddHostedService<AltbestandSchnappschuesse>();
        services.AddScoped<IDemodaten, KalkulationDemodaten>();
        services.AddScoped<INummernkreisBestand, KalkulationNummernbestand>();
        // Erweiterungspunkt des Moduls Ressourcen: Arbeitsplatz in Kalkulationen verwendet → nicht löschbar.
        services.AddScoped<IArbeitsplatzverwendung, KalkulationArbeitsplatzverwendung>();
        services.AddScoped<IDokumentobjekt, KalkulationDokumente>();
        // Erweiterungspunkte des Moduls Material: Löschschutz und offene Vorgänge je Index.
        services.AddScoped<IArtikelverwendung, KalkulationArtikelverwendung>();
        services.AddScoped<IIndexverwendung, KalkulationIndexverwendung>();
        services.AddScoped<IKalkulationAuskunft, KalkulationAuskunft>();
        services.AddScoped<IArbeitsplanAuskunft, ArbeitsplanAuskunft>();
        services.AddScoped<IAnfragemappe, AnfragemappeAuskunft>();
        services.AddScoped<IAnfrageabschluss, Anfrageabschluss>();
        services.AddScoped<IAufgabenquelle, Kalkulationsaufgaben>();
        services.AddScoped<IObjektbezugAufloeser, Kalkulationsaufloeser>();
        services.AddScoped<IRueckfragenobjekt, KalkulationRueckfragen>();
        services.AddScoped<IEinsatzpreisVorlaeufer, Richtpreisvorlaeufer>();
        services.AddScoped<INummernsuche, Kalkulationsnummernsuche>();
        services.AddScoped<IFristenuebersicht, Anfragefristen>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IDemodaten, PartnerzuordnungDemodaten>();

        // Anfragemappe: eigener Nummernkreis, Dokumente, Aufgaben je Anlass, nachgereichter Index.
        services.AddScoped<INummernkreisBestand, AnfrageNummernbestand>();
        services.AddScoped<IDokumentobjekt, AnfrageDokumente>();
        services.AddScoped<IAufgabenquelle, Rueckfrageaufgabe>();
        services.AddScoped<IAufgabenquelle, Antwortaufgabe>();
        services.AddScoped<IAufgabenquelle, Fristaufgabe>();
        services.AddScoped<IAufgabenquelle, Fertigaufgabe>();
        services.AddScoped<IAufgabenquelle, Nachkalkulationsaufgabe>();
        services.AddScoped<IAufgabenquelle, Fassungsaufgabe>();
        services.AddScoped<IEreignisbehandler<ArtikelindexNachgereicht>, IndexNachgereichtBehandler>();

        // Detailkalkulation: ein Baustein je Technologie (IDetailtechnologie) mit Kopffeldern, Elementen, Regeln und Tabellen.
        // Weitere (Fräsen, Sägen …) registrieren hier oder in einem eigenen Modul; Detailtechnologien sammelt alle.
        foreach (var technologie in Detailtechnologien.Standard.Alle)
        {
            services.AddSingleton(technologie);
        }
        services.AddSingleton(sp => new Detailtechnologien(sp.GetServices<IDetailtechnologie>()));
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/kalkulation").WithTags("Kalkulation");

        // Sätze, Zuschläge, Gewinn und Kosten entfernt der Feldfilter ohne details.sehen (KalkulationBerechtigungen.Details).
        // Preise zu freien Eingaben gibt es nur mit Sicht auf die Kosten; wer sie nicht sieht, fragt die gesicherte Kalkulation (/{id}/staffel).
        // Das Schema kommt aus dem Auftrag (Kennung, Version) bzw. der Vorgabe des Mandanten; ohne Datenbank STANDARD 1.
        api.MapPost("/berechnen", async (Kalkulationsauftrag auftrag, HttpContext http, CancellationToken ct) =>
            await MitSchema(http, auftrag, Kalkulationsrechnung.Berechne, ct))
            .Berechtigung(KalkulationBerechtigungen.Sehen).Berechtigung(KalkulationBerechtigungen.Details);

        // Losgrößen kommen aus der Abfrage (?losgroessen=1&losgroessen=10), der Auftrag aus dem Body;
        // zwei Body-Parameter kann Minimal API nicht binden.
        api.MapPost("/staffel", async (Kalkulationsauftrag auftrag, [FromQuery] int[] losgroessen, HttpContext http, CancellationToken ct) =>
            await MitSchema(http, auftrag, (a, schema) => Kalkulationsrechnung.Staffel(a, losgroessen, schema), ct))
            .Berechtigung(KalkulationBerechtigungen.Sehen).Berechtigung(KalkulationBerechtigungen.Details);

        // Rechenhilfe: Oberfläche des Teils aus seinen Maßen.
        api.MapPost("/oberflaeche", (Teilmasse masse) => Results.Ok(Oberflaechenrechnung.Berechne(masse))).Berechtigung(KalkulationBerechtigungen.Sehen);

        api.MapGet("/beispiel", (int? losgroesse) =>
            Ausfuehren(() => Kalkulationsrechnung.Berechne(Beispielkalkulation.Konsole(losgroesse ?? 50))))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        // Eingaben des Beispielteils als Vorlage für die Oberfläche (ohne Datenbank).
        api.MapGet("/beispiel/auftrag", () => Results.Ok(Beispielkalkulation.Konsole()))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        api.MapGet("/beispiel/staffel", () =>
            Ausfuehren(() => Kalkulationsrechnung.Staffel(Beispielkalkulation.Konsole(), [1, 10, 50, 100, 500])))
            .Berechtigung(KalkulationBerechtigungen.Sehen);

        // Gespeicherte Kalkulationen je Mandant: GET/POST /api/kalkulation, GET/PUT/DELETE /api/kalkulation/{id}.
        api.MapGespeicherteKalkulationen();

        // Detailkalkulation: /detail/technologien, /detail/berechnen, Detail je Arbeitsgang, Schnitt- und Richtwerte, Bausteinbibliothek.
        api.MapDetailkalkulation();
        api.MapKostenbausteine();
        api.MapVerschnitt();

        // Kalkulationsschema als Daten (KS01–KS03): /schemata, /schemata/auswahl, /schemata/probe.
        api.MapSchemata();

        // Partnernummer zum Kunden einer Kalkulation: /partnerbezug.
        api.MapPartnerbezug();
    }

    private static async Task<IResult> MitSchema<T>(HttpContext http, Kalkulationsauftrag? auftrag, Func<Kalkulationsauftrag, Kalkulationsschema, T> berechnung, CancellationToken ct)
    {
        if (auftrag is null)
        {
            return Schemabestand.Problem("Der Kalkulationsauftrag fehlt.");
        }
        var (schema, problem) = await Schemabestand.FuerRechnenAsync(http, auftrag.Schema, ct);
        if (problem is not null)
        {
            return problem;
        }
        // Gewicht und fehlende Angaben der Materialpositionen kommen wie beim Sichern aus dem Stamm.
        var (ergaenzt, fehler) = await Materialstamm.ErgaenzenAsync(auftrag, null, sichern: false, http.RequestServices, ct);
        return fehler is not null ? Schemabestand.Problem(fehler) : Ausfuehren(() => berechnung(ergaenzt, schema!));
    }

    private static IResult Ausfuehren<T>(Func<T> berechnung)
    {
        try
        {
            return Results.Ok(berechnung());
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(title: "Kalkulation nicht möglich", detail: ex.Message.Split(" (Parameter")[0], statusCode: StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>Berechtigungen der Kalkulation und ihre Verteilung auf die mitgelieferten Rollen (Konzept Benutzerverwaltung 2.3).</summary>
public static class KalkulationBerechtigungen
{
    public const string Sehen = KalkulationRechte.KalkulationSehen;
    public const string Anlegen = "kalkulation.kalkulation.anlegen";
    public const string Aendern = "kalkulation.kalkulation.aendern";
    public const string Loeschen = "kalkulation.kalkulation.loeschen";
    /// <summary>Version freigeben oder verwerfen.</summary>
    public const string Freigeben = "kalkulation.kalkulation.freigeben";

    public const string Preisgrenze = KalkulationFeldrechte.Preisgrenze;
    public const string RichtpreisSehen = "kalkulation.richtpreis.sehen";
    public const string RichtpreisAendern = "kalkulation.richtpreis.aendern";
    /// <summary>Preise für Fremdleistungen (KA12).</summary>
    public const string FremdleistungSehen = "kalkulation.fremdleistung.sehen";
    public const string FremdleistungAendern = "kalkulation.fremdleistung.aendern";
    /// <summary>Arbeitsgangfolgen pflegen; lesen darf sie, wer Kalkulationen sieht.</summary>
    public const string FolgeAendern = "kalkulation.arbeitsgangfolge.aendern";
    public const string Details = KalkulationFeldrechte.Details;
    public const string ZuschlaegeAendern = "kalkulation.zuschlaege.aendern";
    public const string SchnittwerteSehen = "kalkulation.schnittwerte.sehen";
    public const string SchnittwerteAendern = "kalkulation.schnittwerte.aendern";
    public const string VorlagenSehen = "kalkulation.vorlagen.sehen";
    public const string VorlagenAendern = "kalkulation.vorlagen.aendern";
    public const string SchemaSehen = "kalkulation.schema.sehen";
    public const string SchemaAendern = "kalkulation.schema.aendern";

    /// <summary>Verschnittplan rechnen und drucken (KA31); er nennt weder Preise noch Sätze.</summary>
    public const string VerschnittRechnen = "kalkulation.verschnitt.rechnen";

    /// <summary>Anfragen mit Positionen, Stand und Preisen sehen.</summary>
    public const string AnfrageSehen = KalkulationRechte.AnfrageSehen;

    /// <summary>Anfragen und Positionen erfassen, zuweisen, Rückfragen beantworten, abschließen. Stand und Kalkulation brauchen <see cref="Aendern"/>.</summary>
    public const string AnfrageAendern = "kalkulation.anfrage.aendern";

    private const string Kalkulationen = "Kalkulationen";

    /// <summary>
    /// JSON-Felder, die nur mit <see cref="Details"/> ausgegeben werden (Feldfilter, in jeder Tiefe). Sichtbar bleiben
    /// Belegwerte: Preis je Preiseinheit, Positionswert, Angebotswert separater Einmalkosten. Ungerundete Verkaufspreise zählen zu den Kosten.
    /// </summary>
    public static IReadOnlyList<string> DetailFelder { get; } =
    [
        "stundensatzEuro", "stammsatzEuro", "zuschlaege", "schema", "materialkosten", "fertigungskosten", "herstellkosten",
        "herstellkostenJeStueck", "selbstkosten", "kostenJeStueck", "materialeinzelkostenJeStueck",
        "maschinensatzEuro", "lohnsatzEuro", "ruestlohnsatzEuro", "energieBetriebEuro", "energieBereitschaftEuro",
        "verbrauchJeStueckEuro", "preisEuro", "mindestpreisEuro", "transportEuro", "betragEuro", "zuschlagProzent",
        "zuschlagEuro", "ruestkosten", "laufkosten", "verbrauchskosten", "fremdkosten", "kostenJeLos", "kostenweg",
        "stammMaschinensatzEuro", "stammLohnsatzEuro", "stammEnergieBetriebEuro", "stammEnergieBereitschaftEuro",
        "saetze", "satzProzent",
        // Schema eines Unterteils mit seinen Satzvorgaben.
        "teilschema",
        // Freitext zum Material: der Rechenweg nennt Preise (z. B. „0,59 kg × 1,20 €/kg“).
        "materialHinweis",
        // Altwerte (KA13).
        "richtpreisEuro",
        // Ungerundet, dazu die Rundung als Umweg zum selben Wert.
        "verkaufspreisExakt", "verkaufspreisJeStueck", "rundungPreiseinheit",
    ];

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Kalkulationen anzeigen", Kalkulationen),
        new(AnfrageSehen, "Anfragen anzeigen", "Anfragen", Voraussetzt: [Sehen]),
        new(AnfrageAendern, "Anfragen anlegen, Positionen erfassen, zuweisen, antworten, abschließen", "Anfragen", Voraussetzt: [AnfrageSehen]),
        new(Anlegen, "Kalkulationen anlegen", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Aendern, "Kalkulationen ändern (auch Detailkalkulation)", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(ZuschlaegeAendern, "Zuschläge und Gewinn ändern", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Loeschen, "Kalkulationen löschen", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Freigeben, "Kalkulationen freigeben und verwerfen", Kalkulationen, Voraussetzt: [Sehen, Details]),
        new(Preisgrenze, "Preisgrenze (Selbstkosten je Preiseinheit) sehen", Kalkulationen, IstFeld: true, Felder: ["preisgrenze"]),
        new(RichtpreisSehen, "Richtpreise je Werkstoff anzeigen", "Richtpreise", Voraussetzt: [Details]),
        new(RichtpreisAendern, "Richtpreise je Werkstoff pflegen (bis zur Übernahme in VK16)", "Richtpreise", Voraussetzt: [RichtpreisSehen, Details]),
        new(FremdleistungSehen, "Preise für Fremdleistungen anzeigen und übernehmen", "Fremdleistungen", Voraussetzt: [Details]),
        new(FremdleistungAendern, "Fremdleistungen und ihre Preise pflegen", "Fremdleistungen", Voraussetzt: [FremdleistungSehen, Details]),
        new(FolgeAendern, "Arbeitsgangfolgen anlegen und ändern", "Arbeitsgangfolgen", Voraussetzt: [Sehen]),
        new(Details, "Sätze, Zuschläge, Gewinn und Kosten sehen", Kalkulationen, IstFeld: true, Felder: DetailFelder),
        new(SchnittwerteSehen, "Schnittwerte anzeigen", "Schnittwerte"),
        new(SchnittwerteAendern, "Schnittwerte ändern, Richtwerte übernehmen", "Schnittwerte", Voraussetzt: [SchnittwerteSehen]),
        new(VorlagenSehen, "Bausteinbibliothek anzeigen", "Bausteine"),
        new(VorlagenAendern, "Bausteine anlegen und löschen", "Bausteine", Voraussetzt: [VorlagenSehen]),
        new(VerschnittRechnen, "Verschnittplan für Zuschnitte und Rohmaße rechnen (KA31)", "Verschnittplan"),
        new(SchemaSehen, "Kalkulationsschemata anzeigen", "Kalkulationsschema"),
        new(SchemaAendern, "Kalkulationsschemata anlegen, ändern und aktivieren", "Kalkulationsschema", Voraussetzt: [SchemaSehen, Details]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [Sehen, AnfrageSehen, AnfrageAendern, Anlegen, Aendern, Loeschen, Freigeben, Details, Preisgrenze, RichtpreisSehen, RichtpreisAendern, FremdleistungSehen, FremdleistungAendern, FolgeAendern, ZuschlaegeAendern, SchnittwerteSehen, SchnittwerteAendern, VorlagenSehen, VorlagenAendern, VerschnittRechnen, SchemaSehen, SchemaAendern],
        // Zeiten, Arbeitsgänge und Detail pflegen mit Sicht auf Kosten und Preise; Zuschläge, Freigabe, Löschen, Richtpreise und Schema beim Kalkulator.
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, AnfrageSehen, AnfrageAendern, Anlegen, Aendern, Details, Preisgrenze, RichtpreisSehen, FremdleistungSehen, FolgeAendern, SchnittwerteSehen, SchnittwerteAendern, VorlagenSehen, VerschnittRechnen],
        [Systemrollen.Vertrieb] = [Sehen, AnfrageSehen, AnfrageAendern, VerschnittRechnen],
        [Systemrollen.Vertriebsleitung] = [Sehen, AnfrageSehen, AnfrageAendern, VerschnittRechnen],
        [Systemrollen.NurLesen] = [Sehen, AnfrageSehen, SchnittwerteSehen, VorlagenSehen, SchemaSehen],
    };
}
