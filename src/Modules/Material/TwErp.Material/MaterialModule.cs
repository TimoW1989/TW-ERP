using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Data.Kern;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Nummern;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;
using TwErp.Material.Domain.Verschnitt;
using TwErp.Material.Persistenz;
using TwErp.Vorgang.Contracts;

namespace TwErp.Material;

/// <summary>
/// Material: Werkstoffe, Halbzeugformen und Artikel als Träger von Einheit, Werkstoff, Form und Rezyklat-Merkmal
/// (Konzept Kern-Datenmodell, Paket A) sowie Chargen mit Genealogie, Rezyklatanteil und Zeugnissen (Paket B1).
/// Kennt kein anderes Fachmodul, nur die Plattform (<c>vorgang</c>: Aufgabe für offene Freigaben, <c>dms</c>: Dokumente am Zeichnungsindex,
/// <c>druck</c>: Aufkleber und Sperrkarte).
/// </summary>
public sealed class MaterialModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "material";

    public ModuleManifest Manifest { get; } = new(Kennung, "Material", "0.6.0", [], MaterialBerechtigungen.Alle, MaterialBerechtigungen.Rollen)
    {
        Schicht = Schicht.Stammdaten,
        Nutzt = ["dms", "druck", "vorgang"],
        Vorgangstypen = [Freigabeaufgaben.Vorgangstyp],
        Automatiken = [Freigabeaufgaben.Definition, Partnerherkunft.Definition],
        Veroeffentlicht = [typeof(ArtikelindexFreigegeben), typeof(ArtikelindexNachgereicht), typeof(ArtikelFreigegeben), typeof(ArtikelindexGesperrt), typeof(ChargeGesperrt), typeof(ChargeFreigegeben)],
        Nummernkreise = [.. Artikelarten.Nummernkreise, new(Chargenregeln.Nummernkreis, "Chargen", Chargenregeln.Nummernformat)],
        Transaktionscodes =
        [
            new("MW01", "Werkstoff anlegen", MaterialBerechtigungen.WerkstoffAnlegen),
            new("MW02", "Werkstoff ändern", MaterialBerechtigungen.WerkstoffSehen),
            new("MM01", "Artikel anlegen", MaterialBerechtigungen.ArtikelAnlegen),
            new("MM02", "Artikel ändern", MaterialBerechtigungen.ArtikelSehen),
            new("MM03", "Artikel anzeigen", MaterialBerechtigungen.ArtikelSehen),
            new("MM05", "Vorartikel freigeben", MaterialBerechtigungen.VorartikelAnlegen),
            new("MM07", "Mögliche Dubletten prüfen", MaterialBerechtigungen.DublettePruefen),
            new("MSC1", "Charge anlegen", MaterialBerechtigungen.ChargeAnlegen),
            new("MSC2", "Charge ändern", MaterialBerechtigungen.ChargeSehen),
            new("MSC3", "Charge anzeigen", MaterialBerechtigungen.ChargeSehen),
            new("OMB1", "Belegangaben", MaterialBerechtigungen.ArtikelSehen),
            new("OMB2", "Zuschnittvorgaben", MaterialBerechtigungen.ZuschnittvorgabeAendern),
            new("MB56", "Verwendungsnachweis", MaterialBerechtigungen.ChargeSehen),
        ],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<MaterialDbContext>();
        services.AddScoped<IDemodaten, MaterialDemodaten>();
        services.AddScoped<IDemozusatz, LagerplattenDemozusatz>();
        services.AddScoped<IWerkstoffAuskunft, WerkstoffAuskunft>();
        services.AddScoped<IArtikelAuskunft, ArtikelAuskunft>();
        services.AddScoped<IPositionsangaben, Positionsangabendienst>();
        services.AddScoped<Toleranzdienst>();
        services.AddScoped<IToleranzvorgaben>(d => d.GetRequiredService<Toleranzdienst>());
        services.AddSingleton<IHalbzeugrechner, Halbzeugrechner>();
        services.AddSingleton<IVerschnittrechner, Verschnittrechner>();
        services.AddScoped<IZuschnittvorgaben, Zuschnittvorgabendienst>();
        services.AddScoped<IEinheitenverwendung, ArtikelEinheitenverwendung>();
        services.AddScoped<IChargenAuskunft, ChargenAuskunft>();
        services.AddScoped<IChargen, Losdienst>();
        services.AddScoped<IChargensperre, Chargensperre>();
        services.AddScoped<IRezyklatPruefung, RezyklatPruefung>();
        services.AddScoped<INummernkreisBestand, ArtikelNummernbestand>();
        services.AddScoped<INummernkreisBestand, ChargenNummernbestand>();
        services.AddScoped<IObjektbezugAufloeser, Objektaufloeser>();
        services.AddScoped<INummernsuche, Artikelnummernsuche>();
        services.AddScoped<INummernsuche, Chargennummernsuche>();
        services.AddScoped<IAufgabenquelle, Freigabeaufgaben>();
        services.AddScoped<IDokumentobjekt, ArtikelindexDokumente>();
        services.AddScoped<IPartnerbezug, Partnerbezug>();
        services.AddSingleton<Dublettenlauf>();
        services.AddHostedService(d => d.GetRequiredService<Dublettenlauf>());
        services.AddSingleton<IMigrationsnacharbeit>(d => d.GetRequiredService<Dublettenlauf>());
        services.AddScoped<Artikelnummern>();
        services.AddScoped<Vorartikeldienst>();
        services.AddScoped<IVorartikel>(d => d.GetRequiredService<Vorartikeldienst>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/material").WithTags("Material");

        // Ohne Datenbank nutzbar: Auswahllisten und der Proberechner.
        api.MapGet("/werkstoffe/stamm", () => Results.Ok(new
        {
            Arten = Enum.GetNames<Werkstoffart>(),
            Zerspanungsgruppen = Zerspanungsgruppe.Alle,
        })).Berechtigung(MaterialBerechtigungen.WerkstoffSehen);
        api.MapGet("/artikel/stamm", async (IZaehleinheiten zaehleinheiten, CancellationToken ct) => Results.Ok(new
        {
            Arten = Enum.GetNames<Artikelart>(),
            Rezyklat = Enum.GetNames<Rezyklatart>(),
            Formen = Halbzeuggeometrie.Formen.Select(f => new { Form = f.Form.ToString(), f.Bezeichnung, f.Felder, f.Basiseinheit, f.Formel, BrauchtDichte = Artikelregeln.BrauchtDichte(f.Form) }),
            Einheiten = new { Mengeneinheiten.Feste, Eigene = await zaehleinheiten.AlleAsync(ct) },
        })).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        // Neun Artikelarten mit Vorlagen und Feldregeln: Oberfläche und Prüfung nutzen dieselbe Liste.
        api.MapGet("/artikelvorlagen", () => Results.Ok(new
        {
            Arten = Artikelarten.Alle.Select(a => new { Art = a.Art.ToString(), a.Ziffer, a.Bezeichnung, a.Beschreibung, a.Kreis }),
            Vorlagen = Artikelvorlagen.Alle.Select(v => new
            {
                v.Kennung,
                Art = v.Art.ToString(),
                v.Bezeichnung,
                Formen = v.Formen.Select(f => f.ToString()),
                v.Basiseinheit,
                v.Lagereinheit,
                v.Einkaufseinheit,
                v.Verkaufseinheit,
                v.NurKunststoff,
                Vorartikel = Artikelvorlagen.Vorartikelfaehig(v),
                Felder = v.Felder.ToDictionary(f => f.Key, f => f.Value.ToString()),
            }),
            Oberflaechen = Enum.GetNames<Oberflaeche>(),
            Kantenausfuehrungen = Enum.GetNames<Kantenausfuehrung>(),
            Glanzgrade = Enum.GetValues<Glanzgrad>().Select(g => new { Wert = g.ToString(), Text = Belegworte.Glanzgrad(g, englisch: false) }),
        })).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapPost("/umrechnen", Proberechner.Rechnen).Berechtigung(MaterialBerechtigungen.ArtikelSehen);
        api.MapGet("/chargen/stamm", () => Results.Ok(new
        {
            Stufen = Enum.GetValues<Chargenstufe>().Select(s => new { Wert = s.ToString(), Text = Chargentexte.Stufe(s), Herkunft = Chargentexte.Herkunft(s).ToString() }),
            Status = Enum.GetNames<Chargenstatus>(),
            Bezugsarten = Enum.GetNames<Bezugsart>(),
            Zeugnisarten = Enum.GetValues<Zeugnisart>().Select(z => new { Wert = z.ToString(), Text = Chargentexte.Zeugnis(z) }),
        })).Berechtigung(MaterialBerechtigungen.ChargeSehen);

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapWerkstoffe();
        gespeichert.MapArtikel();
        gespeichert.MapVorartikel();
        gespeichert.MapDubletten();
        gespeichert.MapBelegangaben();
        gespeichert.MapToleranzen();
        gespeichert.MapZuschnittvorgaben();
        gespeichert.MapChargen();
        gespeichert.MapZeugnisse();
        gespeichert.MapRezyklat();
    }
}

/// <summary>
/// Berechtigungen des Moduls Material (Konzept Kern-Datenmodell 7). Die Ausnahme von der Rezyklatsperre
/// (<c>material.rezyklat.freigeben</c>) kommt mit dem ersten Beleg, der sie braucht (jeder Schlüssel braucht einen Endpunkt).
/// </summary>
public static class MaterialBerechtigungen
{
    public const string WerkstoffSehen = "material.werkstoff.sehen";
    public const string WerkstoffAnlegen = "material.werkstoff.anlegen";
    public const string WerkstoffAendern = "material.werkstoff.aendern";
    public const string WerkstoffLoeschen = "material.werkstoff.loeschen";
    public const string ArtikelSehen = "material.artikel.sehen";
    public const string ArtikelAnlegen = "material.artikel.anlegen";
    public const string ArtikelAendern = "material.artikel.aendern";
    public const string ArtikelLoeschen = "material.artikel.loeschen";

    /// <summary>
    /// Nummer beim Anlegen übernehmen statt vergeben lassen (Import aus einem Vorsystem). In keiner mitgelieferten Rolle, auch
    /// nicht beim Administrator: gezielt und befristet über eine eigene Rolle.
    /// </summary>
    public const string NummerVorgeben = "material.artikelnummer.vorgeben";

    /// <summary>Vorartikel aus einer Anfrage anlegen (kein MM01-Recht nötig), selbst erfasste bis zur Freigabe berichtigen und die Arbeitsliste MM05 sehen.</summary>
    public const string VorartikelAnlegen = "material.vorartikel.anlegen";

    /// <summary>Vorartikel zum Auftrag freigeben.</summary>
    public const string ArtikelFreigeben = "material.artikel.freigeben";

    /// <summary>Vorartikel archivieren und wieder aufnehmen, Archivfrist einstellen.</summary>
    public const string ArtikelArchivieren = "material.artikel.archivieren";

    /// <summary>Zeichnungsindex freigeben, als aktuell setzen und sperren (neue Indizes „in Arbeit“: <see cref="ArtikelAendern"/>).</summary>
    public const string IndexFreigeben = "material.index.freigeben";

    /// <summary>Mögliche Dubletten im Bestand entscheiden (MM07): sperren und ersetzen oder „kein Duplikat“.</summary>
    public const string DublettePruefen = "material.dublette.pruefen";

    /// <summary>Je Vorlage und Belegart festlegen, was eine Position nennt (OMB1).</summary>
    public const string BelegangabeAendern = "material.belegangabe.aendern";

    /// <summary>Schnittfuge, Mindestrest, Zugaben und Besäumrand für Zuschnitte festlegen (OMB2).</summary>
    public const string ZuschnittvorgabeAendern = "material.zuschnittvorgabe.aendern";

    public const string ChargeSehen = "material.charge.sehen";
    public const string ChargeAnlegen = "material.charge.anlegen";
    public const string ChargeAendern = "material.charge.aendern";
    public const string ChargeLoeschen = "material.charge.loeschen";
    public const string ZeugnisSehen = "material.zeugnis.sehen";

    /// <summary>Zeugnisse anlegen, ändern, Chargen zuordnen und löschen.</summary>
    public const string ZeugnisAendern = "material.zeugnis.aendern";

    /// <summary>Rezyklatsperre prüfen (Charge oder Artikel gegen das Sperrkennzeichen eines Abnehmers).</summary>
    public const string RezyklatPruefen = "material.rezyklat.pruefen";

    private const string Werkstoffe = "Werkstoffe";
    private const string Artikel = "Artikel";
    private const string Chargen = "Chargen";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(WerkstoffSehen, "Werkstoffe anzeigen", Werkstoffe, AmTerminal: true),
        new(WerkstoffAnlegen, "Werkstoffe mit Sorten anlegen", Werkstoffe, Voraussetzt: [WerkstoffSehen]),
        new(WerkstoffAendern, "Werkstoffe und Sorten ändern und sperren", Werkstoffe, Voraussetzt: [WerkstoffSehen]),
        new(WerkstoffLoeschen, "Werkstoffe löschen", Werkstoffe, Voraussetzt: [WerkstoffSehen]),
        new(ArtikelSehen, "Artikel und Umrechnung anzeigen, Proberechner", Artikel, AmTerminal: true),
        new(ArtikelAnlegen, "Artikel anlegen", Artikel, Voraussetzt: [ArtikelSehen, WerkstoffSehen]),
        new(ArtikelAendern, "Artikel ändern und sperren", Artikel, Voraussetzt: [ArtikelSehen, WerkstoffSehen]),
        new(ArtikelLoeschen, "Artikel löschen", Artikel, Voraussetzt: [ArtikelSehen]),
        new(NummerVorgeben, "Artikelnummer beim Import vorgeben (nur gezielt vergeben)", Artikel, Voraussetzt: [ArtikelAnlegen], NurGezielt: true),
        new(VorartikelAnlegen, "Vorartikel aus Anfragen anlegen, eigene bis zur Freigabe berichtigen, Arbeitsliste MM05", Artikel, Voraussetzt: [ArtikelSehen, WerkstoffSehen]),
        new(ArtikelFreigeben, "Vorartikel zum Auftrag freigeben", Artikel, Voraussetzt: [ArtikelAendern, VorartikelAnlegen]),
        new(ArtikelArchivieren, "Vorartikel archivieren und wieder aufnehmen", Artikel, Voraussetzt: [VorartikelAnlegen]),
        new(IndexFreigeben, "Zeichnungsindex freigeben, aktuell setzen, sperren", Artikel, Voraussetzt: [ArtikelSehen]),
        new(DublettePruefen, "Mögliche Dubletten prüfen: durch einen anderen Artikel ersetzen oder „kein Duplikat“ (MM07)", Artikel, Voraussetzt: [ArtikelAendern]),
        new(BelegangabeAendern, "Belegangaben je Vorlage und Belegart festlegen (OMB1)", Artikel, Voraussetzt: [ArtikelSehen]),
        new(ZuschnittvorgabeAendern, "Zuschnittvorgaben festlegen: Schnittfuge, Mindestrest, Zugaben (OMB2)", Artikel, Voraussetzt: [ArtikelSehen]),
        new(ChargeSehen, "Chargen, Regeneratanteil und Verwendungsnachweis anzeigen", Chargen, Voraussetzt: [ArtikelSehen], AmTerminal: true),
        new(ChargeAnlegen, "Chargen anlegen", Chargen, Voraussetzt: [ChargeSehen]),
        new(ChargeAendern, "Chargen ändern, sperren und freigeben", Chargen, Voraussetzt: [ChargeSehen]),
        new(ChargeLoeschen, "Chargen löschen (nur ohne Kind-Chargen)", Chargen, Voraussetzt: [ChargeSehen]),
        new(ZeugnisSehen, "Zeugnisse anzeigen", Chargen, Voraussetzt: [ChargeSehen], AmTerminal: true),
        new(ZeugnisAendern, "Zeugnisse anlegen, zuordnen, ändern, löschen", Chargen, Voraussetzt: [ZeugnisSehen]),
        new(RezyklatPruefen, "Regeneratsperre prüfen", Chargen, Voraussetzt: [ChargeSehen], AmTerminal: true),
    ];

    private static readonly IReadOnlyList<string> Pflegen = [WerkstoffSehen, WerkstoffAnlegen, WerkstoffAendern, WerkstoffLoeschen, ArtikelSehen, ArtikelAnlegen, ArtikelAendern, ArtikelLoeschen];
    private static readonly IReadOnlyList<string> Lesen = [WerkstoffSehen, ArtikelSehen, ChargeSehen, ZeugnisSehen, RezyklatPruefen];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Rollen { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [Systemrollen.Kalkulator] = [.. Pflegen, VorartikelAnlegen, ChargeSehen, ChargeAnlegen, ZeugnisSehen, RezyklatPruefen],
        [Systemrollen.Arbeitsvorbereitung] = [.. Pflegen, VorartikelAnlegen, ArtikelFreigeben, ArtikelArchivieren, IndexFreigeben, DublettePruefen, BelegangabeAendern, ZuschnittvorgabeAendern, ChargeSehen, ChargeAnlegen, ChargeAendern, ChargeLoeschen, ZeugnisSehen, ZeugnisAendern, RezyklatPruefen],
        [Systemrollen.Vertrieb] = [.. Lesen, VorartikelAnlegen],
        [Systemrollen.Vertriebsleitung] = [.. Lesen, VorartikelAnlegen],
        [Systemrollen.Meister] = Lesen,
        [Systemrollen.Werker] = Lesen,
        [Systemrollen.Werkzeugverwalter] = Lesen,
        [Systemrollen.Qualitaet] = [.. Lesen, ChargeSehen, ZeugnisSehen],
        [Systemrollen.NurLesen] = Lesen,
    };
}

/// <summary>Anfrage des Proberechners: Umrechnung (Basis + alle Brücken) des Artikels, Menge, Ziel und optional ein Preis.</summary>
public sealed record UmrechnenEingabe(string? Basiseinheit, IReadOnlyList<EinheitEingabe>? Einheiten, decimal Wert, string? Von, string? Nach, PreisEingabe? Preis = null, string? Artikel = null);

public sealed record PreisEingabe(decimal Betrag, decimal Preismenge, string? Einheit);

public sealed record MengeAusgabe(decimal Wert, string Einheit, string Anzeige, decimal Gerundet);

public sealed record UmrechnenAusgabe(MengeAusgabe Ergebnis, IReadOnlyList<MengeAusgabe> Weg, decimal? Betrag);

/// <summary>Proberechner MM01–MM03: rechnet mit der (auch noch ungesicherten) Umrechnung, zeigt den Weg über die Basis.</summary>
internal static class Proberechner
{
    public static IResult Rechnen(UmrechnenEingabe e)
    {
        var u = new Artikelumrechnung(e.Basiseinheit ?? "", [.. (e.Einheiten ?? []).Select(b => new Bruecke(b.Einheit ?? "", b.Zaehler, b.Nenner))]);
        var menge = new Menge(e.Wert, e.Von ?? "");
        var weg = Umrechner.Weg(menge, e.Nach ?? "", u, e.Artikel);
        if (!weg.Ok)
        {
            return Antworten.Ungueltig("Umrechnung", "nach", weg.Fehler!);
        }
        decimal? betrag = null;
        if (e.Preis is { } p)
        {
            var b = new Preis(p.Betrag, p.Preismenge, p.Einheit ?? "").Je(menge, u, e.Artikel);
            if (!b.Ok)
            {
                return Antworten.Ungueltig("Umrechnung", "preis", b.Fehler!);
            }
            betrag = b.Wert;
        }
        return Results.Ok(new UmrechnenAusgabe(Ausgabe(weg.Wert[^1]), [.. weg.Wert.Select(Ausgabe)], betrag));
    }

    private static MengeAusgabe Ausgabe(Menge m) => new(m.Wert, m.Einheit, Einheiten.Anzeige(m.Einheit), Einheiten.Runden(m));
}
