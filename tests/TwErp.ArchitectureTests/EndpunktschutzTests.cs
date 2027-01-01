using System.Text;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Dms;
using TwErp.Druck;
using TwErp.Ressourcen;
using TwErp.Kalkulation;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Sicherheit;
using TwErp.Material;
using TwErp.Testhilfen;
using TwErp.Vorgang;

namespace TwErp.ArchitectureTests;

/// <summary>
/// Kein Endpunkt ohne Schutz (Konzept Benutzerverwaltung 3.1): Host im Speicher ohne Datenbank, alle Routen aus der
/// <see cref="EndpointDataSource"/>.
/// </summary>
public sealed class EndpunktschutzTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    /// <summary>Die einzigen anonymen Endpunkte (Abschnitt 6 plus /health).</summary>
    private static readonly string[] Anonym =
    [
        "GET /api/system",
        "GET /health",
        "POST /api/system/anmeldung",
        "POST /api/system/einrichtung",
    ];

    private List<RouteEndpoint> Endpunkte()
    {
        using var _ = factory.CreateClient(); // startet den Host
        return [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];
    }

    private static string Name(RouteEndpoint e) =>
        $"{(e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods is [var methode, ..] ? methode : "*")} /{e.RoutePattern.RawText?.TrimStart('/')}".TrimEnd('/');

    [Fact]
    public void Jeder_Endpunkt_traegt_genau_eine_Schutzart()
    {
        var endpunkte = Endpunkte();
        Assert.True(endpunkte.Count > 50, $"Nur {endpunkte.Count} Endpunkte gefunden.");

        var fehler = endpunkte.Select(e => (Name: Name(e), Arten: new[]
            {
                e.Metadata.GetOrderedMetadata<BerechtigungMetadata>().Count > 0,
                e.Metadata.GetMetadata<AnonymMetadata>() is not null,
                e.Metadata.GetMetadata<NurAngemeldetMetadata>() is not null,
            }.Count(x => x)))
            .Where(x => x.Arten != 1)
            .Select(x => $"{x.Name}: {x.Arten} Schutzarten")
            .ToList();

        Assert.True(fehler.Count == 0, string.Join(Environment.NewLine, fehler));
    }

    [Fact]
    public void Anonym_sind_nur_die_festgelegten_Endpunkte()
    {
        var anonym = Endpunkte().Where(e => e.Metadata.GetMetadata<AnonymMetadata>() is not null).Select(Name).Order(StringComparer.Ordinal);

        Assert.Equal(Anonym.Order(StringComparer.Ordinal), anonym);
    }

    /// <summary>Schlüssel der Schutzart und die, die der Endpunkt je nach Inhalt selbst prüft.</summary>
    private static IEnumerable<string> Verwendet(RouteEndpoint e) =>
        e.Metadata.GetOrderedMetadata<BerechtigungMetadata>().Select(b => b.Schluessel)
            .Concat(e.Metadata.GetOrderedMetadata<InhaltsberechtigungMetadata>().Select(b => b.Schluessel));

    [Fact]
    public void Schluessel_stehen_im_Katalog_und_gehoeren_zum_Modul_der_Route()
    {
        var katalog = factory.Services.GetRequiredService<ModuleCatalog>().Berechtigungen;
        var fehler = new List<string>();
        foreach (var e in Endpunkte())
        {
            var pfad = e.RoutePattern.RawText?.TrimStart('/') ?? "";
            var teile = pfad.Split('/');
            var modul = teile is ["api", var m, ..] ? m : null;
            foreach (var schluessel in Verwendet(e))
            {
                if (!katalog.Enthaelt(schluessel))
                {
                    fehler.Add($"{Name(e)}: {schluessel} steht nicht im Katalog");
                }
                else if (katalog.Finde(schluessel)!.Modul != modul)
                {
                    fehler.Add($"{Name(e)}: {schluessel} gehört nicht zum Modul der Route ({modul})");
                }
            }
        }
        Assert.True(fehler.Count == 0, string.Join(Environment.NewLine, fehler));
    }

    [Fact]
    public void Jeder_Nicht_Feld_Schluessel_wird_von_einem_Endpunkt_verwendet()
    {
        var verwendet = Endpunkte().SelectMany(Verwendet).ToHashSet();
        var katalog = factory.Services.GetRequiredService<ModuleCatalog>().Berechtigungen;

        var unbenutzt = katalog.Alle.Where(b => !b.IstFeld && !verwendet.Contains(b.Schluessel)).Select(b => b.Schluessel).ToList();

        Assert.True(unbenutzt.Count == 0, $"Ohne Endpunkt: {string.Join(", ", unbenutzt)}");
    }

    [Fact]
    public void Keine_Produktiv_Assembly_kennt_die_Testkoepfe()
    {
        var produktiv = new[]
        {
            typeof(IModule).Assembly, typeof(ModulDbContext).Assembly, typeof(KalkulationModule).Assembly,
            typeof(RessourcenModule).Assembly, typeof(DmsModule).Assembly, typeof(DruckModule).Assembly, typeof(Program).Assembly,
        };
        var muster = Encoding.Unicode.GetBytes("X-Test-");

        var treffer = produktiv.Where(a => File.ReadAllBytes(a.Location).AsSpan().IndexOf(muster) >= 0).Select(a => a.GetName().Name).ToList();

        Assert.Empty(treffer);
    }

    [Fact]
    public void Kern_bleibt_persistenzfrei_und_kennt_Identity_nicht()
    {
        var referenzen = typeof(IModule).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.DoesNotContain(referenzen, r => r.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || r.StartsWith("Npgsql", StringComparison.Ordinal) || r.Contains("Identity", StringComparison.Ordinal));
    }
}

/// <summary>Prüfung der Manifeste beim Start (Konzept 2.2).</summary>
public class BerechtigungskatalogTests
{
    private static ModuleManifest Manifest(string id, IReadOnlyList<Berechtigung> berechtigungen, IReadOnlyDictionary<string, IReadOnlyList<string>>? rollen = null) =>
        new(id, id, "1.0.0", [], berechtigungen, rollen);

    [Theory]
    [InlineData("modul.objekt")]
    [InlineData("Modul.objekt.sehen")]
    [InlineData("modul.objekt.sehen.mehr")]
    [InlineData("modul.öbjekt.sehen")]
    public void Falsche_Schreibweise_verhindert_den_Start(string schluessel)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", [new(schluessel, "x", "g")])]));
        Assert.Contains("Schreibweise", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Praefix_muss_die_Modulkennung_sein()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", [new("anderes.objekt.sehen", "x", "g")])]));
        Assert.Contains("nicht zum Modul", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Doppelte_Schluessel_und_unbekannte_Voraussetzungen_verhindern_den_Start()
    {
        Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", [new("modul.a.sehen", "x", "g"), new("modul.a.sehen", "y", "g")])]));
        var ex = Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", [new("modul.a.aendern", "x", "g", Voraussetzt: ["modul.a.sehen"])])]));
        Assert.Contains("unbekannte", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rolle_muss_ihre_Voraussetzungen_erfuellen_und_darf_nur_eigene_Schluessel_nennen()
    {
        Berechtigung[] b = [new("modul.a.sehen", "x", "g"), new("modul.a.aendern", "y", "g", Voraussetzt: ["modul.a.sehen"])];
        var ex = Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", b,
            new Dictionary<string, IReadOnlyList<string>> { [Systemrollen.Kalkulator] = ["modul.a.aendern"] })]));
        Assert.Contains("Voraussetzungen", ex.Message, StringComparison.Ordinal);

        Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", b,
            new Dictionary<string, IReadOnlyList<string>> { [Systemrollen.Kalkulator] = ["system.benutzer.sehen"] })]));
        Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", b,
            new Dictionary<string, IReadOnlyList<string>> { ["Chef"] = ["modul.a.sehen"] })]));
    }

    [Fact]
    public void Feldberechtigung_hat_die_Aktion_sehen()
    {
        Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", [new("modul.saetze.aendern", "x", "g", IstFeld: true)])]));
    }

    [Fact]
    public void Administrator_hat_alle_Schluessel_und_Voraussetzungen_werden_ergaenzt()
    {
        var katalog = new Berechtigungskatalog([Manifest("modul", [new("modul.a.sehen", "x", "g"), new("modul.a.aendern", "y", "g", Voraussetzt: ["modul.a.sehen"])])]);

        Assert.Equal(katalog.Alle.Select(b => b.Schluessel).ToHashSet(), katalog.Rolle(Systemrollen.Administrator));
        Assert.Contains("system.benutzer.sehen", katalog.Rolle(Systemrollen.Administrator));
        Assert.Equal(["modul.a.aendern", "modul.a.sehen", "weg.x.sehen"], katalog.MitVoraussetzungen(["modul.a.aendern", "weg.x.sehen"]).Order());
    }

    /// <summary>Tabelle 2.3 des Konzepts, von Hand abgeschrieben: die Manifeste müssen genau sie ergeben.</summary>
    public static TheoryData<string, string[]> Rollentabelle => new()
    {
        { Systemrollen.Kalkulator, ["fertigung.auftrag.sehen", "fertigung.vorgabezeit.sehen", "fertigung.kunde.sehen",
            "dms.dokument.sehen", "dms.dokument.ablegen", "dms.dokument.entfernen",
            "kalkulation.anfrage.sehen", "kalkulation.anfrage.aendern", "kalkulation.verschnitt.rechnen",
            "kalkulation.kalkulation.sehen", "kalkulation.kalkulation.anlegen", "kalkulation.kalkulation.aendern", "kalkulation.kalkulation.loeschen",
            "kalkulation.kalkulation.freigeben", "kalkulation.preisgrenze.sehen", "kalkulation.richtpreis.sehen", "kalkulation.richtpreis.aendern",
            "kalkulation.fremdleistung.sehen", "kalkulation.fremdleistung.aendern", "kalkulation.arbeitsgangfolge.aendern",
            "kalkulation.details.sehen", "kalkulation.zuschlaege.aendern", "kalkulation.schnittwerte.sehen", "kalkulation.schnittwerte.aendern", "kalkulation.vorlagen.sehen",
            "kalkulation.vorlagen.aendern", "kalkulation.schema.sehen", "kalkulation.schema.aendern", "ressourcen.arbeitsplatz.sehen", "ressourcen.saetze.sehen",
            "ressourcen.stammdaten.sehen", "ressourcen.kalender.sehen", "ressourcen.betriebsmittel.sehen",
            "material.werkstoff.sehen", "material.werkstoff.anlegen", "material.werkstoff.aendern", "material.werkstoff.loeschen",
            "material.artikel.sehen", "material.artikel.anlegen", "material.artikel.aendern", "material.artikel.loeschen", "material.vorartikel.anlegen",
            "material.charge.sehen", "material.charge.anlegen", "material.zeugnis.sehen", "material.rezyklat.pruefen",
            "partner.stamm.sehen", "partner.ansprechpartner.sehen", "partner.konditionen.sehen",
            "preise.liste.sehen", "preise.einsatz.sehen", "preise.einsatz.aendern", "angebot.angebot.sehen", "auftrag.auftrag.sehen", "auftrag.preis.sehen", "auftrag.klaerung.bearbeiten",
            "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen", "system.mengeneinheit.sehen", "system.mengeneinheit.aendern"] },
        { Systemrollen.Arbeitsvorbereitung, ["qualitaet.befund.sehen", "qualitaet.partner.sehen", "qualitaet.befund.melden", "qualitaet.bericht.ausgeben", "werkzeuge.stamm.sehen", "werkzeuge.preis.sehen", "werkzeuge.stamm.aendern", "werkzeuge.liste.aendern", "werkzeuge.liste.freigeben", "werkzeuge.bestand.buchen", "werkzeuge.ruesten.buchen", "pruefmittel.pruefmittel.sehen", "pruefmittel.kosten.sehen", "pruefmittel.pruefmittel.anlegen", "pruefmittel.pruefmittel.aendern", "pruefmittel.pruefmittel.sperren", "pruefmittel.ausgabe.buchen", "pruefmittel.sendung.bearbeiten", "pruefmittel.kalibrierung.erfassen",
            "fertigung.auftrag.sehen", "fertigung.vorgabezeit.sehen", "fertigung.kunde.sehen", "fertigung.melder.sehen", "fertigung.auftrag.anlegen", "fertigung.auftrag.aendern", "fertigung.auftrag.freigeben",
            "fertigung.rueckmeldung.melden", "fertigung.rueckmeldung.korrigieren", "fertigung.halt.setzen", "fertigung.einstellung.aendern",
            "dms.dokument.sehen", "dms.dokument.ablegen", "dms.dokument.entfernen",
            "kalkulation.anfrage.sehen", "kalkulation.anfrage.aendern", "kalkulation.verschnitt.rechnen",
            "kalkulation.kalkulation.sehen", "kalkulation.kalkulation.anlegen", "kalkulation.kalkulation.aendern", "kalkulation.details.sehen",
            "kalkulation.preisgrenze.sehen", "kalkulation.richtpreis.sehen", "kalkulation.fremdleistung.sehen", "kalkulation.arbeitsgangfolge.aendern",
            "kalkulation.schnittwerte.sehen", "kalkulation.schnittwerte.aendern", "kalkulation.vorlagen.sehen",
            "ressourcen.arbeitsplatz.sehen", "ressourcen.arbeitsplatz.anlegen", "ressourcen.arbeitsplatz.aendern",
            "ressourcen.arbeitsplatz.loeschen", "ressourcen.saetze.sehen", "ressourcen.stammdaten.sehen",
            "ressourcen.stammdaten.aendern", "ressourcen.kalender.sehen", "ressourcen.kalender.aendern",
            "ressourcen.betriebsmittel.sehen", "ressourcen.betriebsmittel.anlegen", "ressourcen.betriebsmittel.aendern", "ressourcen.betriebsmittel.loeschen", "ressourcen.presszeit.aendern",
            "material.werkstoff.sehen", "material.werkstoff.anlegen", "material.werkstoff.aendern", "material.werkstoff.loeschen",
            "material.artikel.sehen", "material.artikel.anlegen", "material.artikel.aendern", "material.artikel.loeschen", "material.index.freigeben",
            "material.vorartikel.anlegen", "material.artikel.freigeben", "material.artikel.archivieren", "material.dublette.pruefen",
            "material.charge.sehen", "material.charge.anlegen", "material.charge.aendern", "material.charge.loeschen",
            "material.zeugnis.sehen", "material.zeugnis.aendern", "material.rezyklat.pruefen", "material.belegangabe.aendern", "material.zuschnittvorgabe.aendern",
            "partner.stamm.sehen", "partner.ansprechpartner.sehen",
            "preise.liste.sehen", "preise.einsatz.sehen", "angebot.angebot.sehen", "auftrag.auftrag.sehen", "auftrag.termin.zusagen", "auftrag.klaerung.bearbeiten", "auftrag.lieferung.melden",
            "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen", "system.mengeneinheit.sehen", "system.mengeneinheit.aendern"] },
        { Systemrollen.Vertrieb, ["qualitaet.befund.sehen", "qualitaet.partner.sehen", "qualitaet.befund.melden", "qualitaet.reklamation.bearbeiten", "qualitaet.bericht.ausgeben", "fertigung.auftrag.sehen", "fertigung.kunde.sehen", "partner.stamm.sehen", "partner.stamm.anlegen", "partner.stamm.aendern", "partner.ansprechpartner.sehen", "partner.konditionen.sehen", "partner.vorgabe.aendern", "preise.liste.sehen", "preise.liste.aendern", "preise.vereinbarung.aendern", "angebot.angebot.sehen", "angebot.angebot.anlegen", "angebot.angebot.aendern", "angebot.preis.aendern", "angebot.angebot.ausgeben", "angebot.angebot.abschliessen", "auftrag.auftrag.sehen", "auftrag.preis.sehen", "auftrag.auftrag.anlegen", "auftrag.auftrag.aendern", "auftrag.preis.aendern", "auftrag.auftrag.bestaetigen", "dms.dokument.sehen", "dms.dokument.ablegen", "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen", "kalkulation.anfrage.sehen", "kalkulation.anfrage.aendern", "kalkulation.verschnitt.rechnen", "kalkulation.kalkulation.sehen", "material.vorartikel.anlegen", "material.werkstoff.sehen", "material.artikel.sehen", "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen", "system.mengeneinheit.sehen"] },
        { Systemrollen.Vertriebsleitung, ["qualitaet.befund.sehen", "qualitaet.partner.sehen", "qualitaet.befund.melden", "qualitaet.reklamation.bearbeiten", "qualitaet.bericht.ausgeben", "fertigung.auftrag.sehen", "fertigung.kunde.sehen", "angebot.angebot.freigeben", "auftrag.auftrag.freigeben", "auftrag.auftrag.stornieren", "preise.liste.freigeben", "partner.stamm.sehen", "partner.stamm.anlegen", "partner.stamm.aendern", "partner.ansprechpartner.sehen", "partner.konditionen.sehen", "partner.vorgabe.aendern", "preise.liste.sehen", "preise.liste.aendern", "preise.vereinbarung.aendern", "angebot.angebot.sehen", "angebot.angebot.anlegen", "angebot.angebot.aendern", "angebot.preis.aendern", "angebot.angebot.ausgeben", "angebot.angebot.abschliessen", "auftrag.auftrag.sehen", "auftrag.preis.sehen", "auftrag.auftrag.anlegen", "auftrag.auftrag.aendern", "auftrag.preis.aendern", "auftrag.auftrag.bestaetigen", "dms.dokument.sehen", "dms.dokument.ablegen", "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen", "kalkulation.anfrage.sehen", "kalkulation.anfrage.aendern", "kalkulation.verschnitt.rechnen", "kalkulation.kalkulation.sehen", "material.vorartikel.anlegen", "material.werkstoff.sehen", "material.artikel.sehen", "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen", "system.mengeneinheit.sehen"] },
        { Systemrollen.Meister, ["qualitaet.befund.sehen", "qualitaet.befund.melden", "qualitaet.befund.entscheiden", "werkzeuge.stamm.sehen", "werkzeuge.preis.sehen", "werkzeuge.bestand.buchen", "werkzeuge.ruesten.buchen", "werkzeuge.bestand.korrigieren", "pruefmittel.pruefmittel.sehen", "pruefmittel.pruefmittel.sperren", "pruefmittel.ausgabe.buchen", "pruefmittel.frist.uebersteuern", "pruefmittel.kalibrierung.erfassen",
            "fertigung.auftrag.sehen", "fertigung.vorgabezeit.sehen", "fertigung.kunde.sehen", "fertigung.melder.sehen", "fertigung.auftrag.freigeben", "fertigung.rueckmeldung.melden",
            "fertigung.rueckmeldung.korrigieren", "fertigung.halt.setzen", "partner.stamm.sehen", "dms.dokument.sehen", "dms.dokument.ablegen", "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen",
            "ressourcen.arbeitsplatz.sehen", "ressourcen.stammdaten.sehen", "ressourcen.kalender.sehen", "ressourcen.betriebsmittel.sehen",
            "material.werkstoff.sehen", "material.artikel.sehen", "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen"] },
        { Systemrollen.Werker, ["qualitaet.befund.melden", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen", "werkzeuge.stamm.sehen", "werkzeuge.bestand.buchen", "werkzeuge.ruesten.buchen", "pruefmittel.pruefmittel.sehen", "pruefmittel.pruefmittel.sperren", "pruefmittel.ausgabe.buchen", "fertigung.auftrag.sehen", "fertigung.vorgabezeit.sehen", "fertigung.rueckmeldung.melden", "partner.stamm.sehen", "dms.dokument.sehen", "ressourcen.arbeitsplatz.sehen", "ressourcen.kalender.sehen", "ressourcen.betriebsmittel.sehen", "material.werkstoff.sehen", "material.artikel.sehen",
            "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen"] },
        { Systemrollen.NurLesen, ["qualitaet.befund.sehen", "werkzeuge.stamm.sehen", "pruefmittel.pruefmittel.sehen", "fertigung.auftrag.sehen",
            "partner.stamm.sehen", "auftrag.auftrag.sehen",
            "dms.dokument.sehen",
            "kalkulation.anfrage.sehen", "kalkulation.kalkulation.sehen", "kalkulation.schnittwerte.sehen", "kalkulation.vorlagen.sehen", "kalkulation.schema.sehen",
            "ressourcen.arbeitsplatz.sehen", "ressourcen.stammdaten.sehen", "ressourcen.kalender.sehen", "ressourcen.betriebsmittel.sehen",
            "material.werkstoff.sehen", "material.artikel.sehen", "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen", "system.mengeneinheit.sehen"] },
        { Systemrollen.Pruefmittelbeauftragter, ["pruefmittel.pruefmittel.sehen", "pruefmittel.kosten.sehen", "pruefmittel.pruefmittel.anlegen", "pruefmittel.pruefmittel.aendern", "pruefmittel.pruefmittel.sperren", "pruefmittel.ausgabe.buchen", "pruefmittel.sendung.bearbeiten", "pruefmittel.pruefmittel.freigeben",
            "pruefmittel.frist.uebersteuern", "pruefmittel.kalibrierung.erfassen", "pruefmittel.kalibrierung.abschliessen", "pruefmittel.einstellung.aendern",
            "dms.dokument.sehen", "dms.dokument.ablegen", "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "partner.stamm.sehen", "ressourcen.arbeitsplatz.sehen"] },
        { Systemrollen.Qualitaet, ["qualitaet.befund.sehen", "qualitaet.partner.sehen", "qualitaet.kosten.sehen", "qualitaet.befund.melden", "qualitaet.befund.entscheiden", "qualitaet.sonderfreigabe.erteilen", "qualitaet.reklamation.bearbeiten", "qualitaet.bericht.ausgeben", "qualitaet.einstellung.aendern",
            "fertigung.auftrag.sehen", "fertigung.kunde.sehen", "auftrag.auftrag.sehen", "partner.stamm.sehen", "partner.ansprechpartner.sehen", "ressourcen.arbeitsplatz.sehen",
            "material.werkstoff.sehen", "material.artikel.sehen", "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen",
            "dms.dokument.sehen", "dms.dokument.ablegen", "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "vorgang.rueckfrage.sehen", "vorgang.rueckfrage.stellen"] },
        { Systemrollen.Werkzeugverwalter, ["werkzeuge.stamm.sehen", "werkzeuge.preis.sehen", "werkzeuge.stamm.aendern", "werkzeuge.liste.aendern", "werkzeuge.liste.freigeben", "werkzeuge.bestand.buchen", "werkzeuge.ruesten.buchen", "werkzeuge.bestand.korrigieren", "werkzeuge.bestellung.vorschlagen",
            "dms.dokument.sehen", "dms.dokument.ablegen", "vorgang.aufgabe.sehen", "vorgang.aufgabe.bearbeiten", "partner.stamm.sehen", "ressourcen.arbeitsplatz.sehen", "ressourcen.betriebsmittel.sehen",
            "material.werkstoff.sehen", "material.artikel.sehen", "material.charge.sehen", "material.zeugnis.sehen", "material.rezyklat.pruefen"] },
    };

    [Theory]
    [MemberData(nameof(Rollentabelle))]
    public void Mitgelieferte_Rollen_entsprechen_der_Tabelle_im_Konzept(string rolle, string[] schluessel)
    {
        var katalog = Modullandschaft.Katalog.Berechtigungen;

        Assert.Equal(schluessel.Order(StringComparer.Ordinal), katalog.Rolle(rolle).Order(StringComparer.Ordinal));
    }

    /// <summary>Kommt beim Vertrieb ein Recht dazu, darf es auch die Leitung; Kosten und Preisgrenze sieht sie so wenig wie er, und niemand gibt mit ihr die Regeln frei.</summary>
    [Fact]
    public void Vertriebsleitung_darf_alles_was_der_Vertrieb_darf_und_keine_Kosten_sehen()
    {
        var katalog = Modullandschaft.Katalog.Berechtigungen;
        var leitung = katalog.Rolle(Systemrollen.Vertriebsleitung);

        Assert.Empty(katalog.Rolle(Systemrollen.Vertrieb).Except(leitung));
        Assert.DoesNotContain(leitung, s => s is "kalkulation.details.sehen" or "kalkulation.preisgrenze.sehen" or "preise.einsatz.sehen" or "preise.regel.aendern" or "ressourcen.saetze.sehen" || s.EndsWith(".einstellung.aendern", StringComparison.Ordinal));
    }

    /// <summary>Artikelanlage 2.5: die Nummer vorgeben darf nur, wem es gezielt über eine eigene Rolle zugewiesen wird.</summary>
    [Fact]
    public void Nummer_vorgeben_steht_in_keiner_mitgelieferten_Rolle_auch_nicht_beim_Administrator()
    {
        var katalog = Modullandschaft.Katalog.Berechtigungen;

        Assert.Equal(["material.artikelnummer.vorgeben"], katalog.Alle.Where(b => b.NurGezielt).Select(b => b.Schluessel));
        Assert.All(Systemrollen.Alle, r => Assert.DoesNotContain("material.artikelnummer.vorgeben", katalog.Rolle(r)));
        Assert.Contains("gezielt", Assert.Throws<InvalidOperationException>(() => new Berechtigungskatalog([Manifest("modul", [new("modul.a.sehen", "x", "g", NurGezielt: true)],
            new Dictionary<string, IReadOnlyList<string>> { [Systemrollen.Kalkulator] = ["modul.a.sehen"] })])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Werker_Berechtigungen_sind_am_Terminal_nutzbar()
    {
        var katalog = Modullandschaft.Katalog.Berechtigungen;

        Assert.All(katalog.Rolle(Systemrollen.Werker), s => Assert.True(katalog.Finde(s)!.AmTerminal, s));
        Assert.DoesNotContain(katalog.Alle, b => b.AmTerminal && b.Modul == Kernberechtigungen.Kennung);
    }
}
