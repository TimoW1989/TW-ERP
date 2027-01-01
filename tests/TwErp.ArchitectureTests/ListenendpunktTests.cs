using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Listen;
using TwErp.Testhilfen;

namespace TwErp.ArchitectureTests;

/// <summary>
/// Kein Endpunkt liefert unbegrenzt viele Zeilen: jeder GET antwortet seitenweise (<c>.Seitenweise&lt;T&gt;()</c>) oder steht hier mit dem
/// Grund, warum seine Antwort klein bleibt. Ein neuer Endpunkt fällt auf, bis er eingeordnet ist.
/// </summary>
public sealed class ListenendpunktTests(OhneDatenbankFactory factory) : IClassFixture<OhneDatenbankFactory>
{
    private const string EinObjekt = "ein Objekt oder ein Wert";
    private const string Fest = "fester Katalog aus dem Programm bzw. feste Rechnung";
    private const string Protokoll = "Änderungsprotokoll: höchstens 200 Einträge (AenderungFilter.Anzahl)";
    private const string KleinerStamm = "kleiner Stamm: wächst mit dem Betrieb, nicht mit den Aufträgen; die Oberfläche zeigt und filtert ihn ganz";

    private static readonly Dictionary<string, string> OhneSeiten = new()
    {
        ["/health"] = EinObjekt,
        ["/api/system"] = EinObjekt,
        ["/api/system/ich"] = EinObjekt,
        ["/api/system/berechtigungen"] = Fest,
        ["/api/system/benutzer"] = KleinerStamm,
        ["/api/system/benutzer/{id:guid}"] = EinObjekt,
        ["/api/system/mandanten"] = KleinerStamm,
        ["/api/system/mandantenverwaltung"] = KleinerStamm,
        ["/api/system/rollen"] = KleinerStamm,
        ["/api/system/rollen/{id:guid}"] = EinObjekt,
        ["/api/system/protokoll"] = "höchstens 200 Einträge je Modul",
        ["/api/system/anmeldeprotokoll"] = "höchstens 200 Einträge",
        ["/api/system/update"] = "Stand der Installation; Protokoll begrenzt",
        ["/api/system/update/hinweis"] = EinObjekt,
        ["/api/system/demo/zusatz"] = Fest,
        ["/api/system/mengeneinheiten"] = "kleiner Stamm; die Verwendung nennt je Einheit höchstens 20 Artikel",
        ["/api/system/mengeneinheiten/{id:guid}/aenderungen"] = Protokoll,
        ["/api/system/nummernkreise"] = "ein Eintrag je Nummernkreis der Manifeste",
        ["/api/system/nummernkreise/{kreis}/aenderungen"] = Protokoll,
        ["/api/system/nummern"] = "genaue Nummer: höchstens ein Objekt je Art",
        ["/api/system/automatiken"] = "ein Eintrag je Automatik der Manifeste",
        ["/api/system/automatiken/{kennung}/aenderungen"] = Protokoll,

        ["/api/vorgang/aufgaben/zaehler"] = EinObjekt,
        ["/api/vorgang/aufgaben/{id:guid}"] = "ein Objekt mit höchstens 200 Einträgen Verlauf",
        ["/api/vorgang/aufgaben/{id:guid}/aenderungen"] = Protokoll,
        ["/api/vorgang/aufgaben/{id:guid}/empfaenger"] = "Rollen und Benutzer des Mandanten: " + KleinerStamm,
        ["/api/vorgang/aufgaben/empfaenger"] = "Rollen und Benutzer des Mandanten: " + KleinerStamm,
        ["/api/vorgang/rueckfragen"] = "ein Objekt mit höchstens 100 Rückfragen",
        ["/api/vorgang/rueckfragen/offen"] = "Zeichen zu den höchstens 200 Zeilen einer Listenseite, die der Aufrufer nennt",
        ["/api/vorgang/rueckfragen/empfaenger"] = "Rollen und Benutzer des Mandanten: " + KleinerStamm,
        ["/api/vorgang/rueckfragen/{id:guid}"] = EinObjekt,
        ["/api/vorgang/rueckfragen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/vorgang/vertretungen"] = "laufende und geplante Abwesenheiten der Benutzer des Mandanten: " + KleinerStamm,
        ["/api/vorgang/leitung"] = "eine Zeile je Fristenart und Zuständigem: " + KleinerStamm,
        ["/api/vorgang/einstellungen"] = "ein Eintrag je Vorgangstyp der Manifeste und je Rolle",
        ["/api/vorgang/einstellungen/aenderungen"] = Protokoll,

        ["/api/dms/stamm"] = Fest,
        ["/api/dms/dokumente"] = "Dokumente an einem Objekt, höchstens Dokumente:MaxJeObjekt",
        ["/api/dms/dokumente/{id:guid}/versionen/{nummer:int}/inhalt"] = "eine Datei, blockweise gesendet",
        ["/api/dms/dokumente/{id:guid}/versionen/{nummer:int}/seite/{seite:int}"] = "ein Bild, höchstens 8 Millionen Punkte",
        ["/api/dms/dokumente/{id:guid}/versionen/{nummer:int}/anhang/{anhang:int}"] = "ein Anhang, höchstens so groß wie die abgelegte Mail",
        ["/api/dms/dokumente/{id:guid}/aenderungen"] = Protokoll,

        ["/api/druck/stamm"] = Fest,
        ["/api/druck/briefkopf"] = EinObjekt,
        ["/api/druck/briefkopf/aenderungen"] = Protokoll,
        ["/api/druck/briefkopf/logo"] = "ein Bild, höchstens 2 Millionen Punkte",
        ["/api/druck/textbausteine"] = KleinerStamm,
        ["/api/druck/textbausteine/{id:guid}/aenderungen"] = Protokoll,
        ["/api/druck/muster"] = "ein PDF mit festem Inhalt",
        ["/api/druck/firma"] = EinObjekt,
        ["/api/druck/firma/aenderungen"] = Protokoll,
        ["/api/druck/pruefliste"] = Fest,
        ["/api/druck/bankverbindungen"] = KleinerStamm,
        ["/api/druck/bankverbindungen/aenderungen"] = Protokoll,

        ["/api/angebot/stamm"] = Fest,
        ["/api/angebot/kalkulationen/{nummer:int}/ziele"] = "höchstens 10 Entwürfe eines Kunden",
        ["/api/angebot/angebote/nummer/{nummer}"] = "ein Objekt mit höchstens 600 Positionen",
        ["/api/angebot/angebote/{id:guid}"] = "ein Objekt mit höchstens 600 Positionen",
        ["/api/angebot/angebote/{id:guid}/vorschau"] = "ein PDF",
        ["/api/angebot/angebote/{id:guid}/aenderungen"] = Protokoll,
        ["/api/angebot/angebote/{id:guid}/annahme"] = "Warnungen zu einem Angebot",
        ["/api/angebot/angebote/{id:guid}/vereinbarung"] = "eine Zeile je bestellter Position eines Angebots",
        ["/api/angebot/absagegruende"] = Fest,
        ["/api/angebot/einstellung"] = EinObjekt,

        ["/api/auftrag/stamm"] = Fest,
        ["/api/auftrag/terminlast"] = "eine Zeile je Kalenderwoche, zwölf Wochen",
        ["/api/auftrag/angebote"] = "angenommene Angebote ohne Auftrag, höchstens 200",
        ["/api/auftrag/angebote/{nummer}"] = EinObjekt,
        ["/api/auftrag/bestellnummer"] = "höchstens fünf Treffer, die neuesten zuerst",
        ["/api/auftrag/auftraege/{nummer}"] = "ein Objekt mit höchstens 600 Positionen",
        ["/api/auftrag/auftraege/{nummer}/artikelvorschlaege"] = "höchstens acht Artikel, der passendste zuerst",
        ["/api/auftrag/auftraege/{nummer}/vorschau"] = "ein PDF",
        ["/api/auftrag/auftraege/{nummer}/aenderungen"] = Protokoll,
        ["/api/auftrag/auftraege/{nummer}/aenderung/vorschau"] = "ein PDF",
        ["/api/auftrag/auftraege/{nummer}/vorlage"] = "ein Objekt mit höchstens 600 Positionen",
        ["/api/auftrag/termine/rueckstand"] = "Summen und höchstens zehn Kunden, der mit dem ältesten Termin zuerst",
        ["/api/auftrag/kunden/{partner}"] = "Summen, höchstens fünf Lieferungen und drei unbestätigte Aufträge",
        ["/api/auftrag/kunden/{partner}/zuletzt"] = "höchstens acht Teile, das jüngste zuerst",
        ["/api/auftrag/rahmen"] = "höchstens 200 laufende Rahmen, der mit dem nächsten Ende zuerst",
        ["/api/auftrag/pruefliste"] = "offene Positionen mit einem Anlass zum Prüfen, höchstens 200",
        ["/api/auftrag/einstellung"] = EinObjekt,

        ["/api/kalkulation/{id:guid}"] = EinObjekt,
        ["/api/kalkulation/{id:guid}/freigabevorschau"] = "eine Zeile je offenem Teil einer Baugruppe; Freigeben braucht alle auf einmal",
        ["/api/kalkulation/{id:guid}/aenderungen"] = Protokoll,
        ["/api/kalkulation/{id:guid}/staffel"] = "eine Zeile je angefragter Losgröße",
        ["/api/kalkulation/{id:guid}/arbeitsgaenge/{nummer}/detail"] = EinObjekt,
        ["/api/kalkulation/arbeitsplaetze"] = KleinerStamm,
        ["/api/kalkulation/partnerbezug"] = "eine Zeile je genannter Kalkulation, höchstens 200",
        ["/api/kalkulation/teile"] = "Suchhilfe, höchstens 50 beste Treffer",
        ["/api/kalkulation/unterteile"] = "Suchhilfe, höchstens 50 Treffer",
        ["/api/kalkulation/unterteile/{nummer:int}/{version:int}"] = EinObjekt,
        ["/api/kalkulation/kostenbausteine"] = Fest,
        ["/api/kalkulation/kostenbausteine/vorlagen"] = KleinerStamm,
        ["/api/kalkulation/materialauswahl"] = KleinerStamm,
        ["/api/kalkulation/wiederholteil"] = EinObjekt,
        ["/api/kalkulation/richtpreise"] = "eine Zeile je Werkstoff: " + KleinerStamm,
        ["/api/kalkulation/richtpreise/{werkstoff}/aenderungen"] = Protokoll,
        ["/api/kalkulation/fremdleistungen"] = "Arten mit ihren Preisen je Lieferant: " + KleinerStamm,
        ["/api/kalkulation/fremdleistungen/{kennung}/aenderungen"] = Protokoll,
        ["/api/kalkulation/fremdleistungen/preise/{id:guid}/aenderungen"] = Protokoll,
        ["/api/kalkulation/fremdleistungen/oberflaeche"] = EinObjekt,
        ["/api/kalkulation/arbeitsgangfolgen"] = KleinerStamm,
        ["/api/kalkulation/arbeitsgangfolgen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/kalkulation/{id:guid}/kopie"] = EinObjekt,
        ["/api/kalkulation/vorgaben"] = EinObjekt,
        ["/api/kalkulation/bekannt"] = "höchstens eine Zeile je genanntem Artikel, höchstens 200",
        ["/api/kalkulation/anfragen/{nummer:int}"] = "ein Objekt mit höchstens 500 Positionen",
        ["/api/kalkulation/anfragen/{nummer:int}/staffel"] = "eine Zeile je Position einer Anfrage, höchstens 500",
        ["/api/kalkulation/anfragen/{nummer:int}/staffel.csv"] = "eine Zeile je Position einer Anfrage, höchstens 500",
        ["/api/kalkulation/anfragen/vorgaben"] = EinObjekt,
        ["/api/kalkulation/anfragen/gleiche-referenz"] = "höchstens drei Treffer, die neuesten zuerst",
        ["/api/kalkulation/anfragen/zustaendige"] = "Benutzer des Mandanten: " + KleinerStamm,
        ["/api/kalkulation/anfragen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/kalkulation/anfragen/{id:guid}/positionen/{position:guid}/aenderungen"] = Protokoll,
        ["/api/kalkulation/anfragen/{id:guid}/positionen/{position:guid}/nachkalkulation"] = "ein Vergleich: eine Zeile je Menge der Staffel",
        ["/api/kalkulation/beispiel"] = Fest,
        ["/api/kalkulation/beispiel/auftrag"] = Fest,
        ["/api/kalkulation/beispiel/staffel"] = Fest,
        ["/api/kalkulation/detail/technologien"] = Fest,
        ["/api/kalkulation/detail/stamm"] = Fest,
        ["/api/kalkulation/detail/elementtypen"] = Fest,
        ["/api/kalkulation/detail/vorlagen"] = KleinerStamm,
        ["/api/kalkulation/schnittwerte"] = KleinerStamm,
        ["/api/kalkulation/verschnitt/stamm"] = KleinerStamm,
        ["/api/kalkulation/verschnitt/platten"] = "die Plattenartikel eines Werkstoffs: " + KleinerStamm,
        ["/api/kalkulation/richtwerte"] = KleinerStamm,
        ["/api/kalkulation/schemata"] = KleinerStamm,
        ["/api/kalkulation/schemata/auswahl"] = KleinerStamm,
        ["/api/kalkulation/schemata/{id:guid}"] = EinObjekt,
        ["/api/kalkulation/schemata/{id:guid}/aenderungen"] = Protokoll,

        ["/api/material/dubletten/verwendung"] = "ein Artikel mit höchstens zehn Belegen und Zuschnitten",
        ["/api/material/vorartikel/aehnlich"] = "höchstens fünf Treffer zu einem Teil",
        ["/api/material/werkstoffe"] = KleinerStamm,
        ["/api/material/werkstoffe/stamm"] = Fest,
        ["/api/material/werkstoffe/vorschlaege"] = "wenige beste Treffer aus dem Werkstoffstamm",
        ["/api/material/werkstoffe/{id:guid}"] = EinObjekt,
        ["/api/material/werkstoffe/{id:guid}/aenderungen"] = Protokoll,
        ["/api/material/vorartikel/bekannt"] = EinObjekt,
        ["/api/material/artikel/stamm"] = Fest,
        ["/api/material/artikelvorlagen"] = Fest,
        ["/api/material/belegangaben"] = "die festen Artikelvorlagen",
        ["/api/material/belegangaben/{vorlage}"] = EinObjekt,
        ["/api/material/belegangaben/{vorlage}/aenderungen"] = Protokoll,
        ["/api/material/toleranzen"] = EinObjekt,
        ["/api/material/zuschnittvorgaben"] = EinObjekt,
        ["/api/material/zuschnittvorgaben/aenderungen"] = Protokoll,
        ["/api/material/artikel/naechste-nummer"] = EinObjekt,
        ["/api/material/artikel/{id:guid}"] = EinObjekt,
        ["/api/material/artikel/{id:guid}/freigabe"] = EinObjekt,
        ["/api/material/artikel/{id:guid}/indizes/verwendung"] = "offene Vorgänge eines Artikels",
        ["/api/material/artikel/{id:guid}/aenderungen"] = Protokoll,
        ["/api/material/chargen/stamm"] = Fest,
        ["/api/material/chargen/vorschlag"] = EinObjekt,
        ["/api/material/chargen/{id:guid}"] = "ein Objekt mit seinen Eltern- und Kind-Chargen",
        ["/api/material/chargen/{id:guid}/verwendung"] = "Baum einer Charge, abgeschnitten nach 50 Ebenen; für die Rückverfolgung muss er vollständig sein",
        ["/api/material/chargen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/material/chargen/{id:guid}/aufkleber"] = "ein PDF",
        ["/api/material/chargen/{id:guid}/sperrkarte"] = "ein PDF",
        ["/api/material/zeugnisse/{id:guid}"] = EinObjekt,
        ["/api/material/zeugnisse/{id:guid}/aenderungen"] = Protokoll,
        ["/api/material/rezyklat/pruefung"] = EinObjekt,

        ["/api/partner/stamm"] = Fest,
        ["/api/partner/betreuer"] = "Benutzer des Mandanten: " + KleinerStamm,
        ["/api/partner/bedingungen"] = KleinerStamm,
        ["/api/partner/bedingungen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/partner/einstellung"] = EinObjekt,
        ["/api/partner/einstellung/aenderungen"] = Protokoll,
        ["/api/partner/{id:guid}"] = "ein Objekt mit seinen Adressen, Ansprechpartnern, Sperren und Vorgaben",
        ["/api/partner/nummer/{nummer}"] = "ein Objekt mit seinen Adressen, Ansprechpartnern, Sperren und Vorgaben",
        ["/api/partner/{id:guid}/aenderungen"] = Protokoll,
        ["/api/partner/{id:guid}/vorgaben/wirksam"] = "höchstens eine Zeile je Vorgabeart",
        ["/api/partner/rezyklat/pruefung"] = EinObjekt,
        ["/api/partner/hinweise"] = "höchstens drei Meldungen zu einem Partner",
        ["/api/partner/import/stamm"] = Fest,
        ["/api/partner/import/vorlage"] = "leere CSV-Vorlage",
        ["/api/partner/import/laeufe"] = "die letzten 20 Importe",
        ["/api/partner/zuordnung"] = "eine Zeile je noch nicht zugeordneter Schreibweise; die Liste schrumpft bis null und wird als Ganzes bearbeitet",
        ["/api/partner/zuordnung/laeufe"] = "die letzten 50 Läufe",
        ["/api/preise/listen/{id:guid}"] = "ein Objekt mit höchstens 1.000 Zeilen",
        ["/api/preise/listen/{id:guid}/pdf"] = "ein PDF",
        ["/api/preise/listen/nummer/{nummer}"] = "ein Objekt mit höchstens 1.000 Zeilen",
        ["/api/preise/listen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/preise/kunden/{nummer}"] = "ein Kunde: seine wenigen Blätter und höchstens fünf Vereinbarungen",
        ["/api/preise/vereinbarungen/{id:guid}/aenderungen"] = Protokoll,
        ["/api/preise/vereinbarungen/{id:guid}/freigabe"] = "eine Vereinbarung und ihre höchstens zehn Staffelstufen",
        ["/api/preise/sammelaenderung/auswahl"] = "höchstens 500 Listen zum Ankreuzen, ohne Zeilen",
        ["/api/preise/sammelaenderung/laeufe"] = "die letzten 20 Läufe",
        ["/api/preise/einsatz/{id:guid}/aenderungen"] = Protokoll,
        ["/api/preise/einsatz/uebernahme"] = "einmalige Vorschau, eine Zeile je Werkstoff: " + KleinerStamm,
        ["/api/preise/einstellung"] = EinObjekt,
        ["/api/preise/einstellung/aenderungen"] = Protokoll,
        ["/api/preise/regeln"] = "wenige Zuschläge je Art, Preisgruppe und Kunde: " + KleinerStamm,
        ["/api/preise/regeln/{id:guid}/aenderungen"] = Protokoll,

        ["/api/auftrag/auftraege/{nummer}/bindungen"] = "wenige Zeilen je Auftrag: was zu seinen Positionen schon läuft",
        ["/api/fertigung/auftraege/{nummer}"] = "ein Auftrag mit höchstens 60 Arbeitsgängen und 60 Materialzeilen",
        ["/api/fertigung/auftraege/{nummer}/meldungen"] = "die Rückmeldungen eines Auftrags, wenige je Arbeitsgang",
        ["/api/fertigung/auftraege/{nummer}/aenderungen"] = Protokoll,
        ["/api/fertigung/auftraege/karten.pdf"] = "ein PDF",
        ["/api/fertigung/auftraege/{nummer}/sperrkarte.pdf"] = "ein PDF",
        ["/api/fertigung/materialbuchungen/{id:guid}/aufkleber.pdf"] = "ein PDF",
        ["/api/fertigung/chargen/{nummer}/verfolgung"] = "die Aufträge aus einer Charge; ein Rückruf braucht alle auf einmal",
        ["/api/fertigung/kundenauftraege/{nummer}"] = "ein Kundenauftrag mit seinen Positionen",
        ["/api/fertigung/scan/{code}"] = "ein Auftrag mit seinen Arbeitsgängen",
        ["/api/fertigung/vorrat"] = "höchstens 100 Arbeitsgänge eines Arbeitsplatzes",
        ["/api/fertigung/einstellung"] = "eine Zeile je Arbeitsplatzgruppe: " + KleinerStamm,
        ["/api/fertigung/gruende"] = "wenige Gründe: " + KleinerStamm,

        ["/api/pruefmittel/pruefmittel/{nummer}"] = "ein Prüfmittel mit seinen Kalibrierungen und Meldungen, wenige je Jahr",
        ["/api/pruefmittel/pruefmittel/{nummer}/aenderungen"] = Protokoll,
        ["/api/pruefmittel/pruefmittel/etiketten.pdf"] = "ein PDF, höchstens 100 Etiketten",
        ["/api/pruefmittel/kalibrierungen/{vorgang}"] = EinObjekt,
        ["/api/pruefmittel/kalibrierungen/{vorgang}/aenderungen"] = Protokoll,
        ["/api/pruefmittel/protokolle"] = "angefangene Messprotokolle, höchstens eines je Prüfmittel und nur, solange jemand misst",
        ["/api/pruefmittel/ausgaben/ziele"] = "Benutzer, höchstens 200 Namen aus dem letzten Jahr und die Arbeitsplätze: " + KleinerStamm,
        ["/api/pruefmittel/sendungen/{nummer}"] = "eine Sendung mit höchstens 100 Prüfmitteln",
        ["/api/pruefmittel/sendungen/{nummer}/aenderungen"] = Protokoll,
        ["/api/pruefmittel/sendungen/{nummer}/begleitschein.pdf"] = "ein PDF, höchstens 100 Prüfmittel",
        ["/api/pruefmittel/sendungen/vorschlag"] = "eine Zeile je Labor mit höchstens 100 Nummern",
        ["/api/pruefmittel/einstellung"] = EinObjekt,
        ["/api/pruefmittel/typen"] = "wenige Typen: " + KleinerStamm,
        ["/api/qualitaet/befunde/{nummer}"] = "ein Befund mit seinen Entscheiden und dem Fehlerkatalog, eine Handvoll Zeilen",
        ["/api/qualitaet/befunde/{nummer}/aenderungen"] = Protokoll,
        ["/api/qualitaet/befunde/{nummer}/sperrkarte.pdf"] = "ein PDF, eine Karte",
        ["/api/qualitaet/fertigungsauftraege/{nummer}"] = "Vorschlag zu einem Fertigungsauftrag mit seinen Arbeitsgängen",
        ["/api/qualitaet/fehlerwahl"] = "wählbare Gründe: " + KleinerStamm,
        ["/api/qualitaet/fehlerarten"] = "wenige Gründe: " + KleinerStamm,
        ["/api/qualitaet/personen"] = "Benutzer, die Maßnahmen übernehmen können: " + KleinerStamm,
        ["/api/qualitaet/einstellung"] = EinObjekt,
        ["/api/qualitaet/reklamationen/{nummer}"] = "eine Reklamation mit höchstens 50 Maßnahmen",
        ["/api/qualitaet/reklamationen/{nummer}/aenderungen"] = Protokoll,
        ["/api/qualitaet/reklamationen/{nummer}/bericht.pdf"] = "ein PDF, acht Schritte",

        ["/api/werkzeuge/komponenten/{nummer}"] = "eine Komponente mit ihrem Bestand je Lagerort und höchstens 50 Komplettwerkzeugen",
        ["/api/werkzeuge/komponenten/{nummer}/aenderungen"] = Protokoll,
        ["/api/werkzeuge/komponenten/etiketten.pdf"] = "ein PDF, höchstens 100 Etiketten",
        ["/api/werkzeuge/komplettwerkzeuge/{nummer}"] = "ein Werkzeug mit höchstens 30 Teilen",
        ["/api/werkzeuge/komplettwerkzeuge/{nummer}/aenderungen"] = Protokoll,
        ["/api/werkzeuge/listen/{nummer}"] = "eine Version mit höchstens 200 Zeilen",
        ["/api/werkzeuge/listen/{nummer}/aenderungen"] = Protokoll,
        ["/api/werkzeuge/exemplare/{kennzeichen}"] = "ein Halter mit seinen Teilen und den letzten Bewegungen",
        ["/api/werkzeuge/exemplare/etiketten.pdf"] = "ein PDF, höchstens 100 Etiketten",
        ["/api/werkzeuge/magazine"] = "ein Magazin je Maschine: " + KleinerStamm,
        ["/api/werkzeuge/magazine/{arbeitsplatz}"] = "ein Magazin mit höchstens 999 Plätzen",
        ["/api/werkzeuge/ruestliste"] = "die Werkzeuge einer Liste, höchstens 200 Zeilen",
        ["/api/werkzeuge/ruestliste/vorrat"] = "die nächsten 20 Arbeitsgänge einer Maschine",
        ["/api/werkzeuge/einstellung"] = EinObjekt,
        ["/api/werkzeuge/klassen"] = "wenige Klassen: " + KleinerStamm,
        ["/api/werkzeuge/lagerorte"] = "Schränke und Fächer, höchstens 5.000: " + KleinerStamm,

        ["/api/ressourcen/arbeitsplaetze"] = KleinerStamm,
        ["/api/ressourcen/arbeitsplaetze/{id:guid}"] = EinObjekt,
        ["/api/ressourcen/arbeitsplaetze/{id:guid}/aenderungen"] = Protokoll,
        ["/api/ressourcen/arbeitsplaetze/{id:guid}/kapazitaet"] = "ein Eintrag je Tag, Zeitraum begrenzt",
        ["/api/ressourcen/arbeitsplaetze/{id:guid}/energie"] = EinObjekt,
        ["/api/ressourcen/betriebsmittel"] = KleinerStamm,
        ["/api/ressourcen/betriebsmittel/stamm"] = Fest,
        ["/api/ressourcen/betriebsmittel/vorschlag"] = EinObjekt,
        ["/api/ressourcen/betriebsmittel/{id:guid}"] = EinObjekt,
        ["/api/ressourcen/betriebsmittel/{id:guid}/aenderungen"] = Protokoll,
        ["/api/ressourcen/energiepreise"] = "wenige Preisstände je Energieart",
        ["/api/ressourcen/energiepreise/{id:guid}/aenderungen"] = Protokoll,
        ["/api/ressourcen/presszeiten"] = "wenige Dickenbereiche je Werkstoff und Presse",
        ["/api/ressourcen/presszeiten/auskunft"] = "eine Zeile je Presse",
        ["/api/ressourcen/presszeiten/{id:guid}/aenderungen"] = Protokoll,
        ["/api/ressourcen/kapazitaet/uebersicht"] = "eine Zeile je Arbeitsplatzgruppe, Wochenzahl begrenzt",
        ["/api/ressourcen/gruppen"] = KleinerStamm,
        ["/api/ressourcen/schichtmodelle"] = KleinerStamm,
        ["/api/ressourcen/schichtmodelle/{id:guid}"] = EinObjekt,
        ["/api/ressourcen/kalender"] = "Kalendertage eines Jahres",
        ["/api/ressourcen/feiertage/bundeslaender"] = Fest,
        ["/api/ressourcen/feiertage/vorschlag"] = Fest,
        ["/api/ressourcen/technologien"] = Fest,
    };

    private List<(string Pfad, SeitenweiseMetadata? Seiten)> Lesend()
    {
        using var _ = factory.CreateClient(); // startet den Host
        return [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .Select(e => ("/" + e.RoutePattern.RawText!.Trim('/'), e.Metadata.GetMetadata<SeitenweiseMetadata>()))];
    }

    [Fact]
    public void Jeder_lesende_Endpunkt_antwortet_seitenweise_oder_ist_begruendet_klein()
    {
        var endpunkte = Lesend();
        Assert.True(endpunkte.Count > 60, $"nur {endpunkte.Count} Endpunkte gefunden");

        var offen = endpunkte.Where(e => e.Seiten is null && !OhneSeiten.ContainsKey(e.Pfad)).Select(e => e.Pfad).ToList();
        Assert.True(offen.Count == 0, $"Weder .Seitenweise<T>() noch begründete Ausnahme: {string.Join(", ", offen)}");

        // Die Liste bleibt aktuell: keine Ausnahme für entfernte oder inzwischen seitenweise Endpunkte.
        Assert.Empty(OhneSeiten.Keys.Except(endpunkte.Where(e => e.Seiten is null).Select(e => e.Pfad)));
        Assert.Superset(
            new HashSet<string> { "/api/kalkulation", "/api/material/artikel", "/api/material/chargen", "/api/material/vorartikel", "/api/material/zeugnisse" },
            endpunkte.Where(e => e.Seiten is not null).Select(e => e.Pfad).ToHashSet());
    }

    /// <summary>Nur so greift die Sperre „nicht nach verborgenen Feldern sortieren“: Sortierfeld = Feld der Antwort.</summary>
    [Fact]
    public void Sortierfelder_sind_Felder_der_ausgegebenen_Zeile()
    {
        foreach (var (pfad, seiten) in Lesend().Where(e => e.Seiten is not null))
        {
            var felder = seiten!.Zeile.GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToHashSet();
            Assert.NotEmpty(seiten.Sortierfelder);
            Assert.True(seiten.Sortierfelder.All(felder.Contains), $"{pfad}: {string.Join(", ", seiten.Sortierfelder.Except(felder))} steht nicht in {seiten.Zeile.Name}");
        }
    }
}
