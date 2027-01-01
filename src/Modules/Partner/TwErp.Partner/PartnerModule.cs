using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Partner.Contracts;
using TwErp.Partner.Domain;
using TwErp.Partner.Persistenz;

namespace TwErp.Partner;

/// <summary>
/// Geschäftspartner (Stammdaten): ein Satz je Firma mit den Rollen Kunde, Lieferant, Fremdbearbeiter und Spediteur, dazu Adressen,
/// Ansprechpartner, Bedingungen, Sperren und Kundenvorgaben, die in anderen Modulen wirken.
/// </summary>
public sealed class PartnerModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "partner";

    public ModuleManifest Manifest { get; } = new(Kennung, "Partner", "0.1.0", [], PartnerBerechtigungen.Alle, PartnerBerechtigungen.Rollen)
    {
        Schicht = Schicht.Stammdaten,
        Nutzt = ["dms", "material"],
        Veroeffentlicht = [typeof(KundeGesperrt), typeof(KundeEntsperrt), typeof(VorgabeGeaendert)],
        Automatiken = [Partnerautomatiken.Vorbelegen, Partnerautomatiken.Dubletten, Partnerautomatiken.Chargenpflicht],
        Nummernkreise = [new(Partnerregeln.Nummernkreis, "Geschäftspartner", Partnerregeln.Nummernformat, Partnerregeln.NummerVon, Partnerregeln.NummerBis)],
        Transaktionscodes =
        [
            new("BP01", "Partner anlegen", PartnerBerechtigungen.StammAnlegen),
            new("BP02", "Partner ändern", PartnerBerechtigungen.StammSehen),
            new("BP03", "Partner anzeigen", PartnerBerechtigungen.StammSehen),
            new("BP08", "Partner einlesen", PartnerBerechtigungen.ImportAusfuehren),
            new("BP09", "Partner zuordnen", PartnerBerechtigungen.ZuordnungAusfuehren),
            new("OBB8", "Zahlungs- und Lieferbedingungen", PartnerBerechtigungen.KonditionenSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<PartnerDbContext>();
        services.AddScoped<IDemodaten, PartnerDemodaten>();
        services.AddScoped<Dublettensuche>();
        services.AddScoped<PartnerAuskunft>();
        services.AddScoped<IKundenAuskunft>(d => d.GetRequiredService<PartnerAuskunft>());
        services.AddScoped<ILieferantenAuskunft>(d => d.GetRequiredService<PartnerAuskunft>());
        services.AddScoped<IPartnerverzeichnis>(d => d.GetRequiredService<PartnerAuskunft>());
        services.AddScoped<IKundenRezyklatpruefung, KundenRezyklatpruefung>();
        services.AddScoped<INummernkreisBestand, PartnerNummernbestand>();
        services.AddScoped<IObjektbezugAufloeser, Objektaufloeser>();
        services.AddScoped<INummernsuche, Partnernummernsuche>();
        services.AddScoped<IDokumentobjekt, PartnerDokumente>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/partner").WithTags("Partner");

        // Feste Auswahllisten, ohne Datenbank nutzbar.
        api.MapGet("/stamm", () => Results.Ok(PartnerEndpunkte.Stamm())).Berechtigung(PartnerBerechtigungen.StammSehen);
        api.MapGet("/import/stamm", () => Results.Ok(ImportEndpunkte.Stamm())).Berechtigung(PartnerBerechtigungen.ImportAusfuehren);
        api.MapGet("/import/vorlage", ImportEndpunkte.Vorlage).Berechtigung(PartnerBerechtigungen.ImportAusfuehren);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapPartner();
        gespeichert.MapTeile();
        gespeichert.MapVorgaben();
        gespeichert.MapBedingungen();
        gespeichert.MapEinstellung();
        gespeichert.MapZuordnung();
        gespeichert.MapImport();
    }
}

/// <summary>Automatiken des Moduls, je Mandant abschaltbar (SM36).</summary>
internal static class Partnerautomatiken
{
    public static AutomatikDefinition Vorbelegen { get; } = new("partner.stamm.vorbelegen", "Neue Partner vorbelegen",
        "Trägt bei neuen Rollen die als Vorgabe gekennzeichnete Zahlungs- und Lieferbedingung ein und beim Anlegen den angemeldeten Benutzer als Betreuer.", Automatikstufe.Vorbelegen);

    public static AutomatikDefinition Dubletten { get; } = new("partner.dublette.hinweisen", "Auf vorhandene Partner hinweisen",
        "Vergleicht während der Eingabe Name, Ort, USt-IdNr., E-Mail-Domäne und Telefon mit dem Stamm und zeigt ähnliche Partner. Anlegen bleibt möglich.", Automatikstufe.Vorschlagen);

    public static AutomatikDefinition Chargenpflicht { get; } = new("partner.chargenpflicht.vorschlagen", "Chargenpflicht vorschlagen",
        "Verlangt eine Kundenvorgabe ein Zeugnis 3.1 oder 3.2 für einen Artikel ohne Chargenpflicht, steht der Vorschlag an der Vorgabe. Am Artikel ändert die Automatik nichts.", Automatikstufe.Vorschlagen);
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Partner, Abschnitt 7).</summary>
public static class PartnerBerechtigungen
{
    public const string StammSehen = "partner.stamm.sehen";
    public const string StammAnlegen = "partner.stamm.anlegen";
    public const string StammAendern = "partner.stamm.aendern";
    public const string StammLoeschen = "partner.stamm.loeschen";
    public const string AnsprechpartnerSehen = PartnerFeldrechte.AnsprechpartnerSehen;
    public const string KonditionenSehen = PartnerFeldrechte.KonditionenSehen;
    public const string BedingungAendern = "partner.bedingung.aendern";
    public const string VorgabeAendern = "partner.vorgabe.aendern";
    public const string SperreSetzen = "partner.sperre.setzen";

    /// <summary>Kunden- und Lieferantennamen aus Belegen Partnern zuordnen und das zurücknehmen (BP09).</summary>
    public const string ZuordnungAusfuehren = "partner.zuordnung.ausfuehren";

    /// <summary>Partner aus einer Datei anlegen (BP08); ab Werk nur der Administrator, in PFCG zuweisbar.</summary>
    public const string ImportAusfuehren = "partner.import.ausfuehren";

    private const string Stamm = "Geschäftspartner";

    /// <summary>JSON-Felder, die nur mit <see cref="AnsprechpartnerSehen"/> ausgegeben werden: Personen und Kontaktwege.</summary>
    public static IReadOnlyList<string> Kontaktfelder { get; } = ["ansprechpartner", "telefon", "mobil", "eMail"];

    /// <summary>JSON-Felder, die nur mit <see cref="KonditionenSehen"/> ausgegeben werden: Bedingungen, Buchung, Steuern, Sperrgründe.</summary>
    public static IReadOnlyList<string> Konditionsfelder { get; } =
    [
        "zahlungsbedingung", "lieferbedingung", "debitorennummer", "kreditorennummer", "ustIdNr", "steuernummer", "steuerfall", "steuerfallWirksam",
        "unsereKundennummer", "mindestbestellwertEuro", "mindestauftragswertEuro", "mindestauftragswertStandardEuro", "rechnungsEMail", "eRechnungKennung", "sperrgrund", "sperrtext", "fehlt",
    ];

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(StammSehen, "Partner anzeigen: Name, Rollen, Adressen, Sperren, Vorgaben", Stamm, AmTerminal: true),
        new(StammAnlegen, "Partner anlegen", Stamm, Voraussetzt: [StammSehen]),
        new(StammAendern, "Partner, Adressen und Ansprechpartner ändern", Stamm, Voraussetzt: [StammSehen]),
        new(StammLoeschen, "Partner löschen, Ansprechpartner anonymisieren", Stamm, Voraussetzt: [StammSehen]),
        new(AnsprechpartnerSehen, "Ansprechpartner und Kontaktdaten sehen", Stamm, IstFeld: true, Voraussetzt: [StammSehen], Felder: Kontaktfelder),
        new(KonditionenSehen, "Bedingungen, Mindestauftragswert, Buchungsnummern, Steuerangaben und Sperrgründe sehen", Stamm, IstFeld: true, Voraussetzt: [StammSehen], Felder: Konditionsfelder),
        new(BedingungAendern, "Zahlungs- und Lieferbedingungen und den Standard für den Mindestauftragswert pflegen (OBB8)", "Bedingungen", Voraussetzt: [StammSehen, KonditionenSehen]),
        new(VorgabeAendern, "Kundenvorgaben pflegen", "Vorgaben und Sperren", Voraussetzt: [StammSehen]),
        new(SperreSetzen, "Sperren setzen und aufheben", "Vorgaben und Sperren", Voraussetzt: [StammSehen, KonditionenSehen]),
        new(ZuordnungAusfuehren, "Kunden- und Lieferantennamen aus Belegen Partnern zuordnen (BP09)", "Überführung", Voraussetzt: [StammSehen]),
        new(ImportAusfuehren, "Partner aus einer Datei einlesen (BP08)", "Überführung", Voraussetzt: [StammSehen, StammAnlegen, AnsprechpartnerSehen, KonditionenSehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [StammSehen, AnsprechpartnerSehen, KonditionenSehen],
        [Systemrollen.Arbeitsvorbereitung] = [StammSehen, AnsprechpartnerSehen],
        [Systemrollen.Vertrieb] = [StammSehen, StammAnlegen, StammAendern, AnsprechpartnerSehen, KonditionenSehen, VorgabeAendern],
        [Systemrollen.Vertriebsleitung] = [StammSehen, StammAnlegen, StammAendern, AnsprechpartnerSehen, KonditionenSehen, VorgabeAendern],
        [Systemrollen.Meister] = [StammSehen],
        [Systemrollen.Werker] = [StammSehen],
        [Systemrollen.Pruefmittelbeauftragter] = [StammSehen],
        [Systemrollen.Werkzeugverwalter] = [StammSehen],
        [Systemrollen.Qualitaet] = [StammSehen, AnsprechpartnerSehen],
        [Systemrollen.NurLesen] = [StammSehen],
    };
}
