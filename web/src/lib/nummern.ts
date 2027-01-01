// Befehlsfeld: erst Transaktionscode, sonst Nummer eines Belegs oder Stammsatzes. Welche Nummern es gibt und wer sie sehen darf,
// beantworten die Module am Server; Unbekanntes und Verbotenes kommen beide als leere Liste zurück.
import { anfrage } from './api'
import { listenUrl } from './listenseite'
import { berechtigungFuer, hrefFor, type Route } from './router'

export interface Nummerntreffer { art: string; bezeichnung: string; transaktion: string }

const MAX_LAENGE = 60
export const sucheNummer = (nummer: string, signal?: AbortSignal): Promise<Nummerntreffer[]> =>
  nummer.length > MAX_LAENGE || nummer.startsWith('/') ? Promise.resolve([]) : anfrage<Nummerntreffer[]>('GET', listenUrl('/api/system/nummern', { nummer }), undefined, signal)

const SUCHEN: readonly { text: string; route: Route }[] = [{ text: 'Aufträge', route: { page: 'auftraege' } }, { text: 'Fertigungsaufträge', route: { page: 'fertigungsauftraege' } }, { text: 'Angebote', route: { page: 'angebote' } }, { text: 'Partner', route: { page: 'partnerliste' } }, { text: 'Artikel', route: { page: 'artikelliste' } }, { text: 'Prüfmittel', route: { page: 'pruefmittelliste' } }, { text: 'Werkzeuge', route: { page: 'werkzeugbestand' } }, { text: 'Befunde', route: { page: 'qualitaetsliste' } }, { text: 'Reklamationen', route: { page: 'qualitaetsliste', bereich: 'reklamationen' } }]
/**
 * „VA05 Halteplatte“: die Liste mit der Suche. Eine Auftrags-, Fertigungsauftrags- oder Angebotsnummer (sieben Stellen, Angebot auch mit Version) öffnet den Beleg selbst; null, wenn
 * die Eingabe etwas anderes ist.
 */
export function listensuche(eingabe: string): { route: Route; href: string } | null {
  const t = /^(?:\/n\s*)?(VA02|VA03|VA05|VA06|VA42|VA43|VA22|VA23|CO02|CO03|CO05|PM02|PM03|PM05|QM02|QM03|QM05|WZ02|WZ03|WZ05|WZ12|WZ13|WZ22|WZ23)\s+(\S.*)$/i.exec(eingabe.trim())
  // VA06 zeigt zu einer Auftragsnummer die offenen Lieferungen, die anderen öffnen den Beleg.
  if (!t?.[1] || !t[2]) return null
  const code = t[1].toUpperCase()
  // „PM02 PM-00001“ ist die Nummer, „PM02 Messschieber“ das Suchwort. Alte Nummern ohne dieses Muster findet die Suche ebenso.
  if (code.startsWith('PM')) { if (/^[A-Z]{2}-\d+$/i.test(t[2].trim())) return null }
  else if (code.startsWith('QM')) { if (/^Q[BR]-\d{4}-\d+$/i.test(t[2].trim())) return null }
  else if (code.startsWith('WZ')) { if (/^(WK|T|WL)-\d+(\/\d+)?$/i.test(t[2].trim())) return null }
  else if (code !== 'VA06' && /^\d{7}(\/\d+)?$/.test(t[2].trim())) return null
  if (code === 'VA06') return { route: { page: 'termine' }, href: listenUrl(hrefFor({ page: 'termine' }), { suche: t[2], zeitraum: 'Alle' }) }
  const route: Route = { page: code.startsWith('WZ0') ? 'werkzeugbestand' : code.startsWith('WZ1') ? 'komplettwerkzeuge' : code.startsWith('WZ') ? 'werkzeuglisten' : code.startsWith('PM') ? 'pruefmittelliste' : code.startsWith('QM') ? 'qualitaetsliste' : code.startsWith('CO') ? 'fertigungsauftraege' : /^VA[04]/.test(code) ? 'auftraege' : 'angebote', ...(code.endsWith('3') ? { nurAnzeigen: true } : {}), ...(code.startsWith('VA4') ? { rahmen: true } : {}) }
  return { route, href: listenUrl(hrefFor(route), { suche: t[2] }) }
}

/** Wer einen Namen ins Kopffeld tippt, sucht Aufträge, Angebote, Partner, Artikel, Prüfmittel oder Werkzeuge: die Listen dazu, soweit der Benutzer sie öffnen darf. Ein falsches Kürzel („/nXY99“) ist kein Suchwort. */
export const suchwege = (eingabe: string, darf: (recht: string) => boolean): { text: string; href: string }[] =>
  !eingabe || eingabe.startsWith('/') ? [] : SUCHEN.flatMap(({ text, route }) => { const recht = berechtigungFuer(route); return recht === null || darf(recht) ? [{ text, href: listenUrl(hrefFor(route), { suche: eingabe }) }] : [] })

const PFLEGE: readonly { wort: RegExp; ziele: readonly { text: string; route: Route; suche?: string }[] }[] = [
  { wort: /^(pr(ü|ue)f|mess)mittel$|^kalibrier(ung|en)$/, ziele: [{ text: 'Prüfmittel (PM05)', route: { page: 'pruefmittelliste' } }, { text: 'Kalibrieren (PM11)', route: { page: 'messprotokoll' } }] },
  { wort: /^(kalibrier)?labor$|^begleitschein$|^r(ü|ue)ckl(auf|äufer|aeufer)$/, ziele: [{ text: 'Prüfmittel ans Labor (PM31)', route: { page: 'sendungen' } }] },
  { wort: /^reklamation(en)?$|^beanstandung(en)?$|^8d(-?(bericht|report))?$/, ziele: [{ text: 'Reklamationen (QM05)', route: { page: 'qualitaetsliste', bereich: 'reklamationen' } }, { text: 'Reklamation erfassen (QM01)', route: { page: 'befund-anlegen' } }] },
  { wort: /^(befund|fehler|abweichung)(e|en)?$|^sperrlager$|^qualit(ä|ae)t$/, ziele: [{ text: 'Befunde (QM05)', route: { page: 'qualitaetsliste' } }, { text: 'Befund melden (QM01)', route: { page: 'befund-anlegen' } }] },
  { wort: /^(ausschu(ß|ss)|st(ö|oe)r)gr(und|ünde|uende)$|^fehler(katalog|arten?)$/, ziele: [{ text: 'Fehlerkatalog (OQM1)', route: { page: 'qualitaet-einstellen' } }] },
  { wort: /^ausgabe$|^ausleihe(n)?$|^ausgeben$|^r(ü|ue)ckgabe$/, ziele: [{ text: 'Prüfmittel ausgeben (PM21)', route: { page: 'pruefmittelausgabe' } }, { text: 'Werkzeugausgabe (WZ31)', route: { page: 'werkzeugausgabe' } }] },
  { wort: /^r(ü|ue)st(en|liste)$|^magazin$|^werkzeug(ausgabe|magazin|halter)$/, ziele: [{ text: 'Rüsten (WZ25)', route: { page: 'ruesten' } }, { text: 'Werkzeugausgabe (WZ31)', route: { page: 'werkzeugausgabe' } }, { text: 'Werkzeugmagazin (WZ27)', route: { page: 'werkzeugmagazin' } }] },
  { wort: /^werkzeug(e|bestand|liste|listen)?$|^fr(ä|ae)ser$|^bohrer$|^wendeplatten?$/, ziele: [{ text: 'Werkzeugbestand (WZ05)', route: { page: 'werkzeugbestand' } }, { text: 'Werkzeuglisten (WZ22)', route: { page: 'werkzeuglisten' } }] },
  { wort: /^(press)?form(en)?$|^pressformate?$/, ziele: [{ text: 'Pressformen (CF02)', route: { page: 'betriebsmittelliste' }, suche: 'Pressform' }] },
  { wort: /^(platten)?s(ä|ae)gen?$|^schnittl(ä|ae)nge$/, ziele: [{ text: 'Sägen (CR01)', route: { page: 'arbeitsplaetze' }, suche: 'säge' }] },
  { wort: /^klemmr(and|änder)$|^klemmma(ß|ss)$|^spanner$/, ziele: [{ text: 'an der Säge (CR01)', route: { page: 'arbeitsplaetze' }, suche: 'säge' }, { text: 'Vorgabe (OMB2)', route: { page: 'zuschnittvorgaben' } }] },
  { wort: /^(platten)?pressen?$/, ziele: [{ text: 'Pressen (CR01)', route: { page: 'arbeitsplaetze' }, suche: 'presse' }, { text: 'Presszeiten (OP4P)', route: { page: 'presszeiten' } }] },
  { wort: /^(bes(ä|ae)um|press)rand$|^bes(ä|ae)umen$/, ziele: [{ text: 'an der Pressform (CF02)', route: { page: 'betriebsmittelliste' }, suche: 'Pressform' }, { text: 'Vorgabe (OMB2)', route: { page: 'zuschnittvorgaben' } }] },
  { wort: /^(schnitt)?fuge$/, ziele: [{ text: 'Zuschnittvorgaben (OMB2)', route: { page: 'zuschnittvorgaben' } }] },
]
/** Wer einen Begriff aus dem Betrieb ins Kopffeld tippt („Klemmrand“), will ihn pflegen: die Seiten dazu, soweit der Benutzer sie öffnen darf. */
export const pflegewege = (eingabe: string, darf: (recht: string) => boolean): { text: string; href: string }[] =>
  (PFLEGE.find((p) => p.wort.test(eingabe.trim().toLowerCase()))?.ziele ?? []).flatMap(({ text, route, suche }) => {
    const recht = berechtigungFuer(route)
    return recht === null || darf(recht) ? [{ text, href: listenUrl(hrefFor(route), { suche }) }] : []
  })

export const nichtGefunden = (eingabe: string): string =>
  eingabe ? `„${eingabe}“ gibt es nicht, weder als Transaktion noch als Nummer.` : 'Bitte ein Kürzel wie KA21 oder eine Nummer eingeben.'
