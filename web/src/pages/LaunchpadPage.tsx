import { useEffect, useState } from 'react'
import { Aufgabenvorrat } from '../components/Aufgabenvorrat'
import { Leitungsuebersicht } from '../components/Leitungsuebersicht'
import { getAnfragen } from '../lib/anfragen'
import { getKalkulationen, type Ich } from '../lib/api'
import { getAuftraege, sagtNurZu } from '../lib/auftrag'
import { getTermine } from '../lib/auftragTermine'
import { getFertigungsauftraege, getOhneAuftrag } from '../lib/fertigung'
import { formatNumber } from '../lib/format'
import { darf } from '../lib/benutzer'
import { getPruefmittelliste } from '../lib/pruefmittel'
import { getVorschlaege } from '../lib/werkzeuge'
import { berechtigungFuer, hrefFor, type Route } from '../lib/router'
import { ladeZuletzt, type ZuletztEintrag } from '../lib/zuletzt'

interface Kachel { title: string; sub: string; tcode: string; route: Route; /** Ohne dieses Recht zeigt die Seite nur an: Dann steht das auf der Kachel. */ anzeige?: { ohne: string; title?: string; sub?: string }; /** Zahl in der Fußzeile, z. B. „3 in Arbeit“; null = nichts zu zeigen. */ zaehler?: (signal: AbortSignal, ich: Ich) => Promise<string | null> }
interface Gruppe { id: string; title: string; kacheln: Kachel[] }

const GRUPPEN: Gruppe[] = [
  {
    id: 'grp-kalk',
    title: 'Kalkulation und Preise',
    kacheln: [
      { title: 'Anfrage anlegen', sub: 'Teileliste einfügen, Zeichnungen ablegen', tcode: 'KA21', route: { page: 'anfrage-anlegen' } },
      { title: 'Anfragen', sub: 'Positionen kalkulieren, Rückfragen, Staffelübersicht', tcode: 'KA22', route: { page: 'anfragen' }, zaehler: async (s) => { const n = (await getAnfragen({ groesse: 1 }, s)).offen; return n > 0 ? `${formatNumber(n, 0)} offen` : null } },
      { title: 'Kalkulation anlegen', sub: 'Zuschlagskalkulation mit Staffelpreisen', tcode: 'KA01', route: { page: 'kalkulation' } },
      { title: 'Kalkulationen anzeigen', sub: 'Gespeicherte Kalkulationen öffnen, ändern, kopieren', anzeige: { ohne: 'kalkulation.kalkulation.aendern', sub: 'Gespeicherte Kalkulationen öffnen' }, tcode: 'KA03', route: { page: 'kalkulationen' }, zaehler: async (s) => { const n = (await getKalkulationen({ groesse: 1 }, s)).inArbeit; return n > 0 ? `${formatNumber(n, 0)} in Arbeit` : null } },
      { title: 'Schnittwerte pflegen', sub: 'vc, f, ap je Werkstoffgruppe für die Detailkalkulation', anzeige: { ohne: 'kalkulation.schnittwerte.aendern', title: 'Schnittwerte anzeigen' }, tcode: 'KA11', route: { page: 'schnittwerte' } },
      // Materialpreise (VK16) über den T-Code und den Link an der Materialkarte der Kalkulation: Eine Kachel mehr, und die Seite scrollt.
      { title: 'Preise Fremdleistungen', sub: 'Verzinken, Eloxieren, Härten je Lieferant mit Staffel', tcode: 'KA12', route: { page: 'fremdleistungen' } },
      { title: 'Arbeitsgangfolgen', sub: 'Wiederkehrende Abläufe zum Einsetzen beim Kalkulieren', tcode: 'KA14', route: { page: 'arbeitsgangfolgen' } },
      { title: 'Kalkulationsschemata', sub: 'Zeilen, Zuschläge und Rechenreihenfolge', tcode: 'KS02', route: { page: 'schemata' } },
      { title: 'Preisauskunft', sub: 'Verkaufspreis je Kunde, mit Herkunft', tcode: 'VK33', route: { page: 'preisauskunft' } },
      // Anlegen (VK11) aus der Liste.
      { title: 'Preislisten', sub: 'Standardpreise und Preisblätter der Kunden', tcode: 'VK12', route: { page: 'preislisten' } },
      { title: 'Vereinbarte Preise', sub: 'Preise je Kunde und Artikel aus Angebot oder Bestellung', tcode: 'VK19', route: { page: 'vereinbarungen' } },
      { title: 'Preise ändern', sub: 'Viele Listen um Prozent oder Betrag, mit Vorschau', tcode: 'VK15', route: { page: 'preise-aendern' } },
      { title: 'Angebote', sub: 'Aus Anfragen anlegen, Staffel und Nachlass, PDF', tcode: 'VA22', route: { page: 'angebote' } },
      { title: 'Angebote nachfassen', sub: 'Offene Angebote, die eine Antwort brauchen', tcode: 'VA25', route: { page: 'angebote-nachfassen' } },
      { title: 'Aufträge', sub: 'Bestellungen annehmen, Termine zusagen, bestätigen', tcode: 'VA05', route: { page: 'auftraege' }, zaehler: async (s, ich) => { if (!sagtNurZu((r) => darf(ich, r))) return null; const n = (await getAuftraege({ wartetAuf: 'Arbeitsvorbereitung', groesse: 1 }, s)).treffer; return n > 0 ? `${formatNumber(n, 0)} ohne Termin` : null } },
      { title: 'Versandtermine', sub: 'Offene Lieferungen, Rückstand je Kunde', tcode: 'VA06', route: { page: 'termine' }, zaehler: async (s) => { const n = (await getTermine({ zeitraum: 'Ueberfaellig', groesse: 1 }, s)).treffer; return n > 0 ? `${formatNumber(n, 0)} überfällig` : null } },
    ],
  },
  {
    id: 'grp-fert',
    title: 'Fertigung',
    kacheln: [
      // Anlegen (CO01) aus der Liste, Einstellungen (OCO1) über den T-Code.
      { title: 'Fertigungsaufträge', sub: 'Prüfen, freigeben, Karten drucken', anzeige: { ohne: 'fertigung.auftrag.freigeben', sub: 'Stand und Mengen je Auftrag' }, tcode: 'CO05', route: { page: 'fertigungsauftraege' }, zaehler: async (s, ich) => { if (!darf(ich, 'fertigung.auftrag.freigeben')) return null; const n = (await getFertigungsauftraege({ wartetAuf: 'Freigabe', groesse: 1 }, s)).treffer; const ohne = darf(ich, 'fertigung.auftrag.anlegen') ? (await getOhneAuftrag({ groesse: 1 }, s)).offen : 0; return [n > 0 ? `${formatNumber(n, 0)} freizugeben` : '', ohne > 0 ? `${formatNumber(ohne, 0)} fehlen` : ''].filter(Boolean).join(', ') || null } },
      { title: 'Rückmelden', sub: 'Karte scannen, starten, fertig melden', tcode: 'CO11', route: { page: 'rueckmelden' } },
    ],
  },
  {
    id: 'grp-bp',
    title: 'Geschäftspartner',
    kacheln: [
      // Anlegen (BP01) aus der Liste; Zahlungs- und Lieferbedingungen (OBB8) über den T-Code und die Links am Partner.
      { title: 'Partner', sub: 'Kunden und Lieferanten finden, Vorgaben und Sperren', tcode: 'BP03', route: { page: 'partnerliste', nurAnzeigen: true } },
    ],
  },
  {
    id: 'grp-res',
    title: 'Ressourcen',
    kacheln: [
      { title: 'Arbeitsplätze', sub: 'Maschinen, Stundensätze und Kapazität', tcode: 'CR01', route: { page: 'arbeitsplaetze' } },
      { title: 'Betriebskalender', sub: 'Feiertage und Betriebsurlaub', tcode: 'SCAL', route: { page: 'betriebskalender' } },
      { title: 'Gruppen und Schichtmodelle', sub: 'Grundlage der Kapazität', tcode: 'OP4A', route: { page: 'schichtmodelle' } },
      { title: 'Kapazitätsübersicht', sub: 'Stunden je Gruppe und Kalenderwoche', tcode: 'CM01', route: { page: 'kapazitaet' } },
      // Energiepreise (OP4E) und Presszeiten (OP4P) über den T-Code und die Links in CR02; Anlegen (CF01) aus der Liste.
      { title: 'Betriebsmittel', sub: 'Werkzeuge, Formen, Vorrichtungen und Fristen', tcode: 'CF03', route: { page: 'betriebsmittelliste', nurAnzeigen: true } },
      // Anlegen (PM01) und Einstellungen (OPM1) aus der Liste, Kalibrierungen (PM13) am Prüfmittel.
      { title: 'Prüfmittel', sub: 'Sperren, kalibrieren, Etiketten drucken', anzeige: { ohne: 'pruefmittel.pruefmittel.sperren', sub: 'Was benutzt werden darf und was fällig ist' }, tcode: 'PM05', route: { page: 'pruefmittelliste' }, zaehler: async (s, ich) => { if (!darf(ich, 'pruefmittel.kalibrierung.erfassen')) return null; const n = (await getPruefmittelliste({ zustand: 'Ueberfaellig', groesse: 1 }, s)).treffer; return n > 0 ? `${formatNumber(n, 0)} überfällig` : null } },
      // Komplettwerkzeuge (WZ12), Werkzeuglisten (WZ22), Anlegen und Einstellungen (OWZ1) aus der Bestandsliste.
      { title: 'Werkzeuge', sub: 'Fräser, Bohrer, Platten: wo sie liegen, buchen', anzeige: { ohne: 'werkzeuge.bestand.buchen', sub: 'Was da ist und wo es liegt' }, tcode: 'WZ05', route: { page: 'werkzeugbestand' } },
      { title: 'Werkzeuge bestellen', sub: 'Was nachbestellt werden muss, je Lieferant', tcode: 'WZ51', route: { page: 'werkzeuge-bestellen' }, zaehler: async (s) => { const n = (await getVorschlaege({ groesse: 1 }, s)).treffer; return n > 0 ? `${formatNumber(n, 0)} offen` : null } },
    ],
  },
  {
    id: 'grp-mat',
    title: 'Material',
    kacheln: [
      { title: 'Artikel anlegen', sub: 'Art und Vorlage wählen, Nummer vergibt das System', tcode: 'MM01', route: { page: 'artikel-anlegen' } },
      { title: 'Artikel', sub: 'Suchen, ändern, Umrechnung prüfen', anzeige: { ohne: 'material.artikel.aendern', sub: 'Suchen, ansehen, Umrechnung prüfen' }, tcode: 'MM03', route: { page: 'artikelliste' } },
      { title: 'Vorartikel', sub: 'Teile aus Anfragen erfassen und freigeben', tcode: 'MM05', route: { page: 'vorartikel' } },
      { title: 'Mögliche Dubletten', sub: 'Gleiche Artikel ersetzen oder unterscheiden', tcode: 'MM07', route: { page: 'dubletten' } },
      // Belegangaben (OMB1) über den T-Code und den Link in OVT1.
      // Verwendungsnachweis (MB56) über die Chargenliste und den T-Code.
      { title: 'Chargen', sub: 'Regeneratanteil, Zeugnisse, Verwendungsnachweis', tcode: 'MSC3', route: { page: 'chargen', nurAnzeigen: true } },
      { title: 'Werkstoffe', sub: 'Dichte und Zerspanungsgruppe', tcode: 'MW02', route: { page: 'werkstoffe' } },
      { title: 'Mengeneinheiten', sub: 'Feste Einheiten und eigene Zähleinheiten', tcode: 'CUNI', route: { page: 'einheiten' } },
    ],
  },
]

const SYSTEM: Kachel[] = [
  { title: 'Benutzer', sub: 'Anmeldung, Mandanten und Rollen', tcode: 'SU01', route: { page: 'benutzer' } },
  { title: 'Rollen', sub: 'Berechtigungen bündeln', tcode: 'PFCG', route: { page: 'rollen' } },
  { title: 'Mandanten', sub: 'Mandanten anlegen, umbenennen, sperren', tcode: 'SCC4', route: { page: 'mandanten' } },
  { title: 'Nummernkreise', sub: 'Bereiche und freie Nummern', tcode: 'SNRO', route: { page: 'nummernkreise' } },
  { title: 'Firmendaten', sub: 'Pflichtangaben und Bankverbindungen der Belege', tcode: 'OX02', route: { page: 'firmendaten' } },
  { title: 'Belegvorlagen', sub: 'Briefkopf, Logo und Textbausteine', tcode: 'OVT1', route: { page: 'belegvorlagen' } },
  { title: 'Automatiken', sub: 'Was das System selbst tut; Fristen und Eskalation', tcode: 'SM36', route: { page: 'automatiken' } },
  { title: 'Eigenes Profil', sub: 'Passwort ändern', tcode: 'SU3', route: { page: 'passwort' } },
  { title: 'Module', sub: 'Installierte Module und Versionen', tcode: 'SM01', route: { page: 'module' } },
  { title: 'Update', sub: 'Neue Version prüfen und einspielen', tcode: 'SPAM', route: { page: 'update' } },
]

/** Kacheln, die der Benutzer öffnen darf; Gruppen ohne erlaubte Kachel entfallen. */
export function erlaubteGruppen(ich: Ich | null): Gruppe[] {
  // Mit „Mandanten“ und „Update“ wären es beim Systemverwalter zehn Kacheln unter „System“, also eine Reihe mehr, und die Startseite scrollte.
  // Sein Profil steht im Benutzermenü, die Module sind auf der Seite „Update“ verlinkt.
  const mitUpdate = darf(ich, 'system.update.ausfuehren')
  const erlaubt = (k: Kachel) => {
    const noetig = berechtigungFuer(k.route)
    if (mitUpdate && (k.route.page === 'passwort' || k.route.page === 'module')) return false
    if (k.route.page === 'passwort') return ich?.art !== 'gast'
    // Die Seite steht jedem offen (Version für Rückfragen), die Kachel nur der Systemverwaltung.
    if (k.route.page === 'module') return darf(ich, 'system.benutzer.sehen')
    // Ansehen darf die Folgen, wer kalkulieren sieht; die Kachel ist für die, die sie pflegen.
    if (k.route.page === 'arbeitsgangfolgen') return darf(ich, 'kalkulation.arbeitsgangfolge.aendern')
    // Ansehen darf die offenen Angebote, wer Angebote sieht; die Kachel ist für die, die nachfassen.
    if (k.route.page === 'angebote-nachfassen') return darf(ich, 'angebot.angebot.aendern')
    // Die Kachel ist für die Werkstatt; wer Fertigungsaufträge plant, kommt aus der Liste (CO05) dorthin.
    if (k.route.page === 'rueckmelden') return darf(ich, 'fertigung.rueckmeldung.melden') && !darf(ich, 'fertigung.auftrag.aendern')
    // Bei Arbeitsvorbereitung und Verwaltung ist die Reihe voll, mit einer weiteren scrollte die Startseite. Sie pflegen Betriebsmittel und kommen aus deren Liste (CF03) dorthin.
    if (k.route.page === 'pruefmittelliste') return darf(ich, 'pruefmittel.pruefmittel.sehen') && !darf(ich, 'ressourcen.betriebsmittel.aendern')
    if (k.route.page === 'werkzeugbestand') return darf(ich, 'werkzeuge.stamm.sehen') && !darf(ich, 'ressourcen.betriebsmittel.aendern')
    if (k.route.page === 'werkzeuge-bestellen') return darf(ich, 'werkzeuge.bestellung.vorschlagen') && !darf(ich, 'ressourcen.betriebsmittel.aendern')
    return noetig === null || darf(ich, noetig)
  }
  return [...GRUPPEN, { id: 'grp-sys', title: 'System', kacheln: SYSTEM }]
    .map((g) => ({ ...g, kacheln: g.kacheln.filter(erlaubt).map((k) => (k.anzeige && !darf(ich, k.anzeige.ohne) ? { ...k, ...k.anzeige } : k)) }))
    .filter((g) => g.kacheln.length > 0)
}

/** Zeile „Zuletzt bearbeitet“ (lib/zuletzt); ohne Einträge fehlt sie ganz. */
function Zuletzt({ ich }: { ich: Ich }) {
  const [eintraege, setEintraege] = useState<ZuletztEintrag[]>([])
  useEffect(() => {
    const ctrl = new AbortController()
    ladeZuletzt(window.localStorage, ich, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setEintraege(l) }, () => undefined)
    return () => ctrl.abort()
  }, [ich])
  if (eintraege.length === 0) return null
  return (
    <nav className="tw-zuletzt" aria-labelledby="zuletzt-titel">
      <h2 id="zuletzt-titel" className="tw-label">Zuletzt bearbeitet</h2>
      <ul>
        {eintraege.map((e) => (
          <li key={`${e.verweis.art}-${e.verweis.nummer}`}>
            <a className="tw-btn" href={hrefFor(e.route)} title={`${e.verweis.nummer} ${e.text}`}>
              <span className="tw-mono tw-muted">{e.tcode}</span>
              <span className="tw-zuletzt-text">{`${e.verweis.nummer} ${e.text}`}</span>
            </a>
          </li>
        ))}
      </ul>
    </nav>
  )
}

/** Zähler einer Kachel; lädt mit der Startseite und bleibt bei einem Fehler leer. */
function Kachelzaehler({ lade, ich }: { lade: NonNullable<Kachel['zaehler']>; ich: Ich }) {
  const [text, setText] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    lade(ctrl.signal, ich).then((t) => { if (!ctrl.signal.aborted) setText(t) }, () => undefined)
    return () => ctrl.abort()
  }, [lade, ich])
  return text ? <span className="tw-tile-zaehler">{text}</span> : null
}

export function LaunchpadPage({ ich, onOpen }: { ich: Ich | null; onOpen: (r: Route) => void }) {
  return (
    <div className="tw-launchpad">
      <h1 className="tw-visually-hidden">Startseite</h1>
      {ich ? <Leitungsuebersicht ich={ich} /> : null}
      {ich ? <Aufgabenvorrat ich={ich} /> : null}
      {ich ? <Zuletzt ich={ich} /> : null}
      <div className="tw-tilegroup-row">
        {erlaubteGruppen(ich).map((g) => (
          <section key={g.id} className="tw-tilegroup" aria-labelledby={g.id}>
            <h2 id={g.id} className="tw-group-title">{g.title}</h2>
            <div className="tw-tiles">
              {g.kacheln.map((k) => (
                <button key={k.tcode} type="button" className="tw-tile" onClick={() => onOpen(k.route)}>
                  <span className="tw-tile-title">{k.title}</span>
                  <span className="tw-tile-sub">{k.sub}</span>
                  <span className="tw-tile-foot">
                    {k.zaehler && ich ? <Kachelzaehler lade={k.zaehler} ich={ich} /> : null}
                    <span className="tw-tile-tcode">{k.tcode}</span>
                  </span>
                </button>
              ))}
            </div>
          </section>
        ))}
      </div>
    </div>
  )
}
