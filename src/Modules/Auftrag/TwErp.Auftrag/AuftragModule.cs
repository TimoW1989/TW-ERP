using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Auftrag.Persistenz;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Vorgang.Contracts;

namespace TwErp.Auftrag;

/// <summary>
/// Kundenaufträge: aus dem angenommenen Angebot, aus einer Bestellung ohne Angebot oder am Telefon, mit Preis zum Bestelleingang, zugesagtem Termin und Auftragsbestätigung.
/// Preise kommen aus Angebot und Preisauskunft; Kosten kennt das Modul nicht.
/// </summary>
public sealed class AuftragModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "auftrag";

    public ModuleManifest Manifest { get; } = new(Kennung, "Auftrag", "0.1.0", [], AuftragBerechtigungen.Alle, AuftragBerechtigungen.Rollen)
    {
        Schicht = Schicht.Abwicklung,
        Nutzt = ["angebot", "dms", "druck", "material", "partner", "preise", "vorgang"],
        Veroeffentlicht = [typeof(AuftragAngelegt), typeof(AuftragFreigegeben), typeof(AuftragGeaendert), typeof(AuftragStorniert), typeof(AuftragAbgeschlossen)],
        Abonniert = [typeof(ArtikelFreigegeben), typeof(ArtikelindexFreigegeben), typeof(ArtikelindexNachgereicht), typeof(KundeGesperrt), typeof(KundeEntsperrt), typeof(VorgabeGeaendert), typeof(RueckfrageEntschieden)],
        Vorgangstypen = [Klaerungsaufgabe.Vorgangstyp, Bestaetigungsaufgabe.Vorgangstyp, Preisfreigabeaufgabe.Vorgangstyp, Lieferaufgabe.Vorgangstyp, Terminaufgabe.Vorgangstyp, Rahmenaufgabe.Vorgangstyp, Auftragsfragen.Termin, Auftragsfragen.Kundenwunsch],
        Automatiken = [Klaerungsaufgabe.Definition, Bestaetigungsaufgabe.Definition, Preisfreigabeaufgabe.Definition, Lieferaufgabe.Definition, Terminaufgabe.Definition, Rahmenaufgabe.Definition],
        Nummernkreise = [new(Auftragsregeln.Nummernkreis, "Aufträge", Auftragsregeln.Nummernformat, Auftragsregeln.NummerVon, Auftragsregeln.NummerBis)],
        Transaktionscodes =
        [
            new("VA01", "Auftrag anlegen", AuftragBerechtigungen.Anlegen),
            new("VA02", "Auftrag ändern", AuftragBerechtigungen.Sehen),
            new("VA03", "Auftrag anzeigen", AuftragBerechtigungen.Sehen),
            new("VA05", "Offene Aufträge", AuftragBerechtigungen.Sehen),
            new("VA06", "Versandtermine und Rückstand", AuftragBerechtigungen.Sehen),
            new("VA41", "Rahmen anlegen", AuftragBerechtigungen.Anlegen),
            new("VA42", "Rahmen ändern", AuftragBerechtigungen.Sehen),
            new("VA43", "Rahmen anzeigen", AuftragBerechtigungen.Sehen),
            new("OVA1", "Aufträge einstellen", AuftragBerechtigungen.Sehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<AuftragDbContext>();
        services.AddScoped<Auftragsdienst>();
        services.AddScoped<Auftragspreise>();
        services.AddScoped<Auftragsangaben>();
        services.AddScoped<Auftragspruefung>();
        services.AddScoped<Termindienst>();
        services.AddScoped<Klaerungsdienst>();
        services.AddScoped<Aenderungspruefung>();
        services.AddScoped<Pruefliste>();
        services.AddScoped<IAufgabenquelle, Klaerungsaufgabe>();
        services.AddScoped<IAufgabenquelle, Bestaetigungsaufgabe>();
        services.AddScoped<IAufgabenquelle, Preisfreigabeaufgabe>();
        services.AddScoped<IAufgabenquelle, Lieferaufgabe>();
        services.AddScoped<IAufgabenquelle, Terminaufgabe>();
        services.AddScoped<IAufgabenquelle, Rahmenaufgabe>();
        services.AddScoped<Rahmendienst>();
        services.AddScoped<Terminuebersicht>();
        services.AddScoped<Terminwaechter>();
        services.AddScoped<Kundenblatt>();
        services.AddScoped<Wiederholung>();
        services.AddScoped<IFreigabeuebernahme, Freigabeuebernahme>();
        services.AddScoped<IEreignisbehandler<ArtikelFreigegeben>, ArtikelFreigegebenBehandler>();
        services.AddScoped<IEreignisbehandler<ArtikelindexFreigegeben>, IndexFreigegebenBehandler>();
        services.AddScoped<IEreignisbehandler<ArtikelindexNachgereicht>, IndexNachgereichtBehandler>();
        services.AddScoped<IEreignisbehandler<KundeGesperrt>, KundeGesperrtBehandler>();
        services.AddScoped<IEreignisbehandler<KundeEntsperrt>, KundeEntsperrtBehandler>();
        services.AddScoped<IEreignisbehandler<VorgabeGeaendert>, VorgabeGeaendertBehandler>();
        services.AddScoped<IEreignisbehandler<RueckfrageEntschieden>, RueckfrageEntschiedenBehandler>();
        services.AddScoped<Terminvorschlaege>();
        services.AddScoped<IRueckfragenobjekt, AuftragRueckfragen>();
        services.AddScoped<IAngebotsbindung, Angebotsbindung>();
        services.AddScoped<IAuftragAuskunft, AuftragAuskunft>();
        services.AddScoped<IObjektbezugAufloeser, Auftragsaufloeser>();
        services.AddScoped<INummernkreisBestand, Auftragsnummernbestand>();
        services.AddScoped<INummernsuche, Auftragsnummernsuche>();
        services.AddScoped<IDokumentobjekt, AuftragDokumente>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddScoped<IDemodaten, AuftragDemodaten>();
        services.AddScoped<IArtikelverwendung, Artikelverwendung>();
        services.AddScoped<IIndexverwendung, Artikelverwendung>();
        services.AddScoped<IEinheitenverwendung, Einheitenverwendung>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var gespeichert = endpoints.MapGroup("/api/auftrag").WithTags("Auftrag").MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapAuftraege();
        gespeichert.MapGet("/auftraege/{nummer}/bindungen", AuftragAuskunft.Bindungen).Berechtigung(AuftragBerechtigungen.Sehen);
        gespeichert.MapAbgleich();
        gespeichert.MapAenderung();
        gespeichert.MapLieferung();
        gespeichert.MapRahmen();
        gespeichert.MapUebersicht();
        gespeichert.MapEinstellung();
    }
}

/// <summary>Berechtigungen des Moduls und ihre Verteilung auf die mitgelieferten Rollen (Konzept Auftrag, Abschnitt 10).</summary>
public static class AuftragBerechtigungen
{
    /// <summary>Ohne Preise; die Arbeitsvorbereitung und Nur-Lesen haben nur dieses Recht.</summary>
    public const string Sehen = "auftrag.auftrag.sehen";
    public const string PreisSehen = "auftrag.preis.sehen";
    public const string Anlegen = "auftrag.auftrag.anlegen";
    public const string Aendern = "auftrag.auftrag.aendern";
    public const string PreisAendern = "auftrag.preis.aendern";
    public const string TerminZusagen = "auftrag.termin.zusagen";

    /// <summary>Klärungspunkte der Arbeitsvorbereitung: Rückfrage, Fremdleistung, Erstmuster, Artikel zuordnen.</summary>
    public const string KlaerungBearbeiten = "auftrag.klaerung.bearbeiten";
    public const string Bestaetigen = "auftrag.auftrag.bestaetigen";

    /// <summary>Zweite Person bei Überschreitung der Grenzen; ab Werk Administrator und Vertriebsleitung, wie beim Angebot.</summary>
    public const string Freigeben = "auftrag.auftrag.freigeben";
    /// <summary>Position oder Auftrag stornieren; der Vertrieb stellt nur den Antrag.</summary>
    public const string Stornieren = "auftrag.auftrag.stornieren";

    /// <summary>Lieferung von Hand melden, bis es das Modul Versand gibt.</summary>
    public const string LieferungMelden = "auftrag.lieferung.melden";
    public const string EinstellungAendern = "auftrag.einstellung.aendern";

    private const string Gruppe = "Aufträge";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(Sehen, "Aufträge mit Positionen, Terminen und Status sehen, ohne Preise", Gruppe),
        new(PreisSehen, "Preise, Summen und Zahlungsbedingung im Auftrag sehen, auch die PDF", Gruppe, Voraussetzt: [Sehen], IstFeld: true, Felder: Preisfelder.Alle),
        new(Anlegen, "Auftrag anlegen, aus einem Angebot oder ohne", Gruppe, Voraussetzt: [Sehen, PreisSehen]),
        new(Aendern, "Auftrag ändern; nach der Bestätigung über einen Änderungsantrag, dazu Halt", Gruppe, Voraussetzt: [Sehen, PreisSehen]),
        new(PreisAendern, "Preis von Hand eintragen", Gruppe, Voraussetzt: [Sehen, PreisSehen, Aendern]),
        new(TerminZusagen, "Termine zusagen und ändern, bei Änderungen den Stand der Fertigung nennen", Gruppe, Voraussetzt: [Sehen]),
        new(KlaerungBearbeiten, "Offene Punkte je Position klären: Rückfrage stellen, Fremdleistung, Erstmuster, Artikel zuordnen", Gruppe, Voraussetzt: [Sehen]),
        new(Bestaetigen, "Auftragsbestätigung ausgeben (PDF erzeugen), auch nach einer Änderung, und als versendet melden", Gruppe, Voraussetzt: [Sehen, PreisSehen]),
        new(Freigeben, "Preise über den Grenzen freigeben oder zurückgeben", Gruppe, Voraussetzt: [Sehen, PreisSehen]),
        new(Stornieren, "Storno einer Position oder des Auftrags bestätigen", Gruppe, Voraussetzt: [Sehen, PreisSehen, Bestaetigen]),
        new(LieferungMelden, "Lieferung von Hand melden und zurücknehmen", Gruppe, Voraussetzt: [Sehen]),
        new(EinstellungAendern, "Lieferzeiten, Zusage durch den Vertrieb, Freigabegrenzen und Endbetrag einstellen", Gruppe, Voraussetzt: [Sehen]),
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [Sehen, PreisSehen, KlaerungBearbeiten],
        [Systemrollen.Arbeitsvorbereitung] = [Sehen, TerminZusagen, KlaerungBearbeiten, LieferungMelden],
        [Systemrollen.Vertrieb] = [Sehen, PreisSehen, Anlegen, Aendern, PreisAendern, Bestaetigen],
        [Systemrollen.Vertriebsleitung] = [Sehen, PreisSehen, Anlegen, Aendern, PreisAendern, Bestaetigen, Freigeben, Stornieren],
        [Systemrollen.Qualitaet] = [Sehen],
        [Systemrollen.NurLesen] = [Sehen],
    };
}

/// <summary>Namen in den Antworten, die ohne <see cref="AuftragBerechtigungen.PreisSehen"/> fehlen.</summary>
public static class Preisfelder
{
    public static IReadOnlyList<string> Alle { get; } =
    [
        "preis", "preiseinheit", "wert", "fundpreis", "abweichungProzent", "preisquelle", "vonHand", "preisgrund", "herkunft", "keinPreis", "preishinweise", "zuschlaege", "warenwert", "netto", "steuer", "endbetrag",
        "zahlungsbedingung", "zahlungsvorgabe", "freigabegruende", "beleg",
        "betragsdifferenz", "prozentDifferenz", "abweichungsgrund", "rueckgabegrund", "freigabeProzent", "freigabeFreiEuro", "umsatz",
    ];
}
