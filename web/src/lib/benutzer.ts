// Anmeldung, eigene Sitzung und Benutzerverwaltung (SU01, SU3, PFCG) unter /api/system.
import { anfrage, type Ich, type MandantInfo } from './api'

const S = '/api/system'

export const anmelden = (anmeldename: string, passwort: string, mandant?: string) =>
  anfrage<Ich>('POST', `${S}/anmeldung`, { anmeldename, passwort, mandant: mandant || null })
export const einrichten = (e: { code: string; anmeldename: string; name: string; passwort: string; mandantNummer?: string; mandantName?: string }) =>
  anfrage<Ich>('POST', `${S}/einrichtung`, e)
export const abmelden = () => anfrage<void>('POST', `${S}/abmeldung`)
export const passwortAendern = (alt: string, neu: string) => anfrage<Ich>('POST', `${S}/ich/passwort`, { alt, neu })
export const mandantWechseln = (nummer: string) => anfrage<Ich>('POST', `${S}/ich/mandant`, { nummer })

// ---------- Berechtigungen ----------

/** Kein Katalogschlüssel: Kennzeichen am Benutzer (installationsweit, z. B. Mandantenverwaltung SCC4). */
export const SYSTEMVERWALTER = 'systemverwalter'

export const UPDATE_AUSFUEHREN = 'system.update.ausfuehren'

/** Darf der angemeldete Benutzer das? Ohne Anmeldung nie. */
export function darf(ich: (Pick<Ich, 'berechtigungen'> & { benutzer?: { systemverwalter: boolean } }) | null, schluessel: string): boolean {
  if (schluessel === SYSTEMVERWALTER) return ich?.benutzer?.systemverwalter ?? false
  // Updates betreffen alle Mandanten: das Recht aus einer Rolle wirkt nur beim Systemverwalter.
  if (schluessel === UPDATE_AUSFUEHREN && !ich?.benutzer?.systemverwalter) return false
  return ich?.berechtigungen.includes(schluessel) ?? false
}

// ---------- Mandanten (SCC4, nur Systemverwalter) und Anmeldeprotokoll ----------

export interface Demozusatz { kennung: string; bezeichnung: string; beschreibung: string }
export interface Demozusatzergebnis { angelegt: number; vorhanden: number; hinweise: string[] }
/** Zusätzliche Testdaten des angemeldeten Mandanten; leer außerhalb des Demomandanten und in Prod. */
export const getDemozusaetze = (signal?: AbortSignal) => anfrage<Demozusatz[]>('GET', `${S}/demo/zusatz`, undefined, signal)
export const demozusatzAnlegen = (kennung: string) => anfrage<Demozusatzergebnis>('POST', `${S}/demo/zusatz/${encodeURIComponent(kennung)}`)

export const getMandantenverwaltung = (signal?: AbortSignal) => anfrage<MandantInfo[]>('GET', `${S}/mandantenverwaltung`, undefined, signal)
export const mandantAnlegen = (m: { nummer: string; name: string }) => anfrage<MandantInfo>('POST', `${S}/mandantenverwaltung`, m)
export const mandantAendern = (nummer: string, m: { name: string; gesperrt: boolean }) =>
  anfrage<MandantInfo>('PUT', `${S}/mandantenverwaltung/${encodeURIComponent(nummer)}`, m)

export interface Anmeldeereignis { id: string; zeit: string; art: string; anmeldename: string; mandant: string | null; ip: string | null; erfolg: boolean }
export const getAnmeldeprotokoll = (benutzer: string, signal?: AbortSignal) =>
  anfrage<Anmeldeereignis[]>('GET', `${S}/anmeldeprotokoll?benutzer=${encodeURIComponent(benutzer)}`, undefined, signal)

export interface BerechtigungInfo {
  schluessel: string
  bezeichnung: string
  gruppe: string
  modul: string
  modulName: string
  feld: boolean
  terminal: boolean
  voraussetzt: string[]
}

export interface Berechtigungsbaum { modul: string; modulName: string; gruppen: { gruppe: string; eintraege: BerechtigungInfo[] }[] }

/** Katalog als Baum Modul → Gruppe → Schlüssel, in der Reihenfolge des Katalogs (System zuerst). */
export function berechtigungsbaum(katalog: readonly BerechtigungInfo[]): Berechtigungsbaum[] {
  const baum: Berechtigungsbaum[] = []
  for (const b of katalog) {
    let m = baum.find((x) => x.modul === b.modul)
    if (!m) baum.push((m = { modul: b.modul, modulName: b.modulName, gruppen: [] }))
    let g = m.gruppen.find((x) => x.gruppe === b.gruppe)
    if (!g) m.gruppen.push((g = { gruppe: b.gruppe, eintraege: [] }))
    g.eintraege.push(b)
  }
  return baum
}

/**
 * Auswahl ändern wie der Server sie speichert: Einschalten nimmt die Voraussetzungen mit,
 * Ausschalten nimmt alles mit, was den Schlüssel voraussetzt.
 */
export function schalte(auswahl: ReadonlySet<string>, schluessel: string, an: boolean, katalog: readonly BerechtigungInfo[]): Set<string> {
  const neu = new Set(auswahl)
  const nach = new Map(katalog.map((b) => [b.schluessel, b]))
  if (an) {
    const offen = [schluessel]
    while (offen.length) {
      const s = offen.pop() as string
      if (neu.has(s)) continue
      neu.add(s)
      offen.push(...(nach.get(s)?.voraussetzt ?? []))
    }
  } else {
    const offen = [schluessel]
    while (offen.length) {
      const s = offen.pop() as string
      if (!neu.delete(s)) continue
      offen.push(...katalog.filter((b) => b.voraussetzt.includes(s)).map((b) => b.schluessel))
    }
  }
  return neu
}

export const getBerechtigungen = (signal?: AbortSignal) => anfrage<BerechtigungInfo[]>('GET', `${S}/berechtigungen`, undefined, signal)

// ---------- SU01 Benutzer ----------

export interface RolleKurz { id: string; name: string }
export interface MandantZuordnung { nummer: string; rollen: RolleKurz[] }
export interface Benutzer {
  id: string
  anmeldename: string
  name: string
  email: string | null
  /** Durchwahl; steht mit der E-Mail auf Belegen. */
  telefon: string | null
  aktiv: boolean
  gesperrt: boolean
  gesperrtBis: string | null
  systemverwalter: boolean
  demo: boolean
  passwortWechselNoetig: boolean
  letzteAnmeldung: string | null
  standardMandant: string | null
  mandanten: MandantZuordnung[]
  version: number
}
export interface BenutzerEingabe {
  anmeldename?: string
  name: string
  email: string | null
  telefon: string | null
  startpasswort?: string
  aktiv: boolean
  systemverwalter: boolean
  standardMandant: string | null
  mandanten: { nummer: string; rollen: string[] }[]
  version: number
}

export const getBenutzerliste = (signal?: AbortSignal) => anfrage<Benutzer[]>('GET', `${S}/benutzer`, undefined, signal)
export const getBenutzer = (id: string, signal?: AbortSignal) => anfrage<Benutzer>('GET', `${S}/benutzer/${id}`, undefined, signal)
export const createBenutzer = (e: BenutzerEingabe) => anfrage<Benutzer>('POST', `${S}/benutzer`, e)
export const updateBenutzer = (id: string, e: BenutzerEingabe) => anfrage<Benutzer>('PUT', `${S}/benutzer/${id}`, e)
export const deleteBenutzer = (id: string, version: number) => anfrage<void>('DELETE', `${S}/benutzer/${id}?version=${version}`)
export const setzePasswort = (id: string, passwort: string) => anfrage<Benutzer>('POST', `${S}/benutzer/${id}/passwort`, { passwort })
export const entsperren = (id: string) => anfrage<Benutzer>('POST', `${S}/benutzer/${id}/entsperren`)
export const getVerwalteteMandanten = (signal?: AbortSignal) => anfrage<MandantInfo[]>('GET', `${S}/mandanten`, undefined, signal)

// ---------- PFCG Rollen ----------

export interface RolleZuordnung { benutzerId: string; anmeldename: string; name: string; mandant: string }
export interface Rolle {
  id: string
  name: string
  beschreibung: string
  mitgeliefert: boolean
  berechtigungen: string[]
  /** Gespeicherte Schlüssel, die kein installiertes Modul mehr kennt. */
  unbekannt: string[]
  verwendungen: number
  zuordnungen: RolleZuordnung[] | null
  version: number
}
export interface RolleEingabe { name: string; beschreibung: string; berechtigungen: string[]; version: number }

export const getRollen = (signal?: AbortSignal) => anfrage<Rolle[]>('GET', `${S}/rollen`, undefined, signal)
export const getRolle = (id: string, signal?: AbortSignal) => anfrage<Rolle>('GET', `${S}/rollen/${id}`, undefined, signal)
export const createRolle = (e: RolleEingabe) => anfrage<Rolle>('POST', `${S}/rollen`, e)
export const updateRolle = (id: string, e: RolleEingabe) => anfrage<Rolle>('PUT', `${S}/rollen/${id}`, e)
export const deleteRolle = (id: string, version: number) => anfrage<void>('DELETE', `${S}/rollen/${id}?version=${version}`)

// ---------- Mehrere Tabs ----------

const KANAL = 'tw-erp-sitzung'
/** Ein Kanal je Tab: BroadcastChannel stellt nicht an das sendende Objekt zu, also nicht an den eigenen Tab. */
let kanal: BroadcastChannel | null = null
const eigenerKanal = () => (kanal ??= typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel(KANAL))

/** Andere Tabs bitten, neu zu laden (Abmelden, Mandantenwechsel, Anmelden). */
export function sitzungGeaendert(): void {
  eigenerKanal()?.postMessage('neu')
}

export function beiSitzungsaenderung(hoerer: () => void): () => void {
  const k = eigenerKanal()
  if (!k) return () => undefined
  const h = () => hoerer()
  k.addEventListener('message', h)
  return () => k.removeEventListener('message', h)
}
