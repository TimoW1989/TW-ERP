// Anfragemappe (KA21–KA23): Kopf mit Vorgaben, Teileliste, Positionen mit Stand und Bearbeiter, Staffelübersicht. Gelesen, geprüft und zugeordnet
// wird am Server; hier stehen Vertrag, Texte und reine Hilfen der Seiten.
import type { BadgeTone } from '../components/StatusBadge'
import { anfrage as sende, type Aenderung, type GespeicherteKalkulation, type Schemabezug, type Versionsstatus } from './api'
import { formatDate, isoDate, parseIsoDate } from './datum'
import { formatNumber, parseNumber } from './format'
import { listenUrl, type Listenseite } from './listenseite'
import { istIndexOffen, istOhneZeichnung, type AehnlicherArtikel } from './vorartikel'
import type { Protokollnamen } from './protokoll'

const N = '/api/kalkulation/anfragen'

export type Anfragestatus = 'Offen' | 'Angeboten' | 'Verloren' | 'Abgelehnt'
export type Positionsstatus = 'Offen' | 'InArbeit' | 'Kalkuliert' | 'Freigegeben' | 'Rueckfrage' | 'NichtMachbar'
export const ANFRAGESTATUS: Readonly<Record<Anfragestatus, string>> = { Offen: 'Offen', Angeboten: 'Angeboten', Verloren: 'Verloren', Abgelehnt: 'Abgelehnt' }
export const ANFRAGETON: Readonly<Record<Anfragestatus, BadgeTone>> = { Offen: 'information', Angeboten: 'positive', Verloren: 'neutral', Abgelehnt: 'neutral' }
export const POSITIONSSTATUS: Readonly<Record<Positionsstatus, string>> = { Offen: 'offen', InArbeit: 'in Arbeit', Kalkuliert: 'kalkuliert', Freigegeben: 'freigegeben', Rueckfrage: 'Rückfrage', NichtMachbar: 'nicht machbar' }
export const POSITIONSTON: Readonly<Record<Positionsstatus, BadgeTone>> = { Offen: 'neutral', InArbeit: 'information', Kalkuliert: 'information', Freigegeben: 'positive', Rueckfrage: 'warning', NichtMachbar: 'negative' }

export interface Anfragezeile {
  id: string
  nummer: number
  kunde: string
  kundenreferenz: string | null
  eingang: string
  angebotsfrist: string | null
  vertrieb: string | null
  kalkulator: string | null
  status: Anfragestatus
  positionen: number
  fertig: number
  rueckfragen: number
  nichtMachbar: number
  meine: number
  geaendertAm: string
}
export interface Anfrageliste extends Listenseite<Anfragezeile> { offen: number; meine: number }

export interface Mengen { staffelmengen: number[]; hauptmenge: number; preiseinheit: number; kalkulationsschema: Schemabezug | null }
/** Übersteuerung an einer Position; null = es gilt die Anfrage. */
export interface Eigenangabe { staffelmengen: number[] | null; hauptmenge: number | null; preiseinheit: number | null; kalkulationsschema: Schemabezug | null }
export interface Fortschritt { gesamt: number; offen: number; inArbeit: number; kalkuliert: number; freigegeben: number; rueckfragen: number; nichtMachbar: number; fertig: number; allesEntschieden: boolean }
export interface BekannteKalkulation { artikel: string; id: string; nummer: number; versionsnummer: number; status: Versionsstatus; index: string | null; stand: string; alterTage: number; losgroesse: number; preiseinheit: number; preisJePreiseinheit: number }
export interface Rueckfrage { offen: boolean; grund: string | null; text: string; am: string | null; von: string | null; antwort: string | null; antwortAm: string | null; antwortVon: string | null; antwortNeu: boolean }
export interface Positionspreis { menge: number; preiseinheit: number; preisJePreiseinheit: number; positionswert: number; vorlaeufig: boolean }
/** Kalkulationsrelevante Angabe, alt gegen neu in Klartext. */
export interface Angabenaenderung { was: 'Mengen' | 'Index' | 'Werkstoff' | 'Oberflaeche' | 'Beistellung'; alt: string; neu: string }
export const ANGABEN: Readonly<Record<Angabenaenderung['was'], string>> = { Mengen: 'Mengen', Index: 'Index', Werkstoff: 'Werkstoff', Oberflaeche: 'Oberfläche', Beistellung: 'Material' }
export const aenderungstext = (l: readonly Angabenaenderung[]): string => l.map((a) => `${ANGABEN[a.was]} ${a.alt} → ${a.neu}`).join('; ')
/** Der Vertrieb hat an einer kalkulierten Position Angaben geändert; `stand` null = niemand hat die Nachkalkulation verlangt. */
export interface Nachkalkulation {
  stand: 'Angefragt' | 'Begonnen' | 'Freigegeben' | null
  aenderungen: Angabenaenderung[]
  anfragbar: boolean
  ruecknehmbar: boolean
  vorschlag: { bearbeiterId: string | null; bearbeiter: string | null; bis: string } | null
  von: string | null
  am: string | null
  bis: string | null
  /** Neue Fassung, sobald sie frei ist. */
  version: number | null
  /** Freigegebener Preis, der bis zur neuen Fassung gilt. */
  bisher: Positionspreis | null
}
export interface Position {
  id: string
  position: number
  version: number
  artikel: string
  artikelstatus: string | null
  zeichnungsnummer: string
  index: string
  indexOffen: boolean
  bezeichnung: string
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  verfahren: string
  kundenSachnummer: string | null
  bemerkung: string | null
  vorgabe: Mengen
  eigen: Eigenangabe | null
  wunschtermin: string | null
  lieferzeitAt: number | null
  status: Positionsstatus
  rueckfrage: Rueckfrage | null
  ablehnung: string | null
  bearbeiterId: string | null
  bearbeiter: string | null
  kalkulation: number | null
  kalkulationsversion: number | null
  preis: Positionspreis | null
  bekannt: BekannteKalkulation | null
  hinweise: string[]
  /** Eigene Arbeitsgänge der Kalkulation; `geschaetzt`: Zeit eingetippt statt aus der Detailkalkulation. */
  zeiten?: { eigene: number; geschaetzt: number } | null
  /** Material kommt vom Kunden. */
  beigestellt?: boolean
  nachkalkulation?: Nachkalkulation | null
}
export interface Anfragemappe {
  id: string
  nummer: number
  version: number
  status: Anfragestatus
  kunde: string
  partner: string | null
  /** Fehlt ohne das Recht an Ansprechpartnern. */
  ansprechpartner?: string | null
  kundenhinweis: string | null
  kundenreferenz: string | null
  eingang: string
  angebotsfrist: string | null
  wunschtermin: string | null
  vertriebId: string | null
  vertrieb: string | null
  kalkulatorId: string | null
  kalkulator: string | null
  bemerkung: string | null
  vorgabe: Mengen
  abschlussgrund: string | null
  abschlusstext: string | null
  abgeschlossenAm: string | null
  erstelltAm: string
  fortschritt: Fortschritt
  wertHauptmenge: number
  positionen: Position[]
}
export interface Grund { kennung: string; text: string; textPflicht: boolean }
export interface Zustaendiger { id: string; name: string; vertrieb: boolean; kalkulation: boolean }
export interface Anfragevorgaben { vorgabe: Mengen; aus: number | null; preiseinheiten: number[]; rueckfragegruende: Grund[]; ablehnungsgruende: Grund[]; abschlussgruende: Grund[]; verfahren: string[] }

export type Anfragespalte = 'Ignorieren' | 'Zeichnungsnummer' | 'Index' | 'Bezeichnung' | 'Werkstoff' | 'Oberflaeche' | 'Gewicht' | 'Menge' | 'Wunschtermin' | 'Verfahren' | 'KundenSachnummer' | 'Bemerkung'
export const SPALTEN: Readonly<Record<Anfragespalte, string>> = {
  Ignorieren: 'nicht übernehmen', Zeichnungsnummer: 'Zeichnung', Index: 'Index', Bezeichnung: 'Bezeichnung', Werkstoff: 'Werkstoff', Oberflaeche: 'Oberfläche', Gewicht: 'Gewicht',
  Menge: 'Menge / Staffel', Wunschtermin: 'Wunschtermin', Verfahren: 'Verfahren', KundenSachnummer: 'Kunden-Sachnummer', Bemerkung: 'Bemerkung',
}
/** Eine Zeile der Teileliste: alles Text, der Server liest sie. */
export type Zeilenfeld = 'zeichnungsnummer' | 'index' | 'bezeichnung' | 'werkstoff' | 'verfahren' | 'menge' | 'staffel' | 'gewicht' | 'oberflaeche' | 'wunschtermin' | 'kundenSachnummer' | 'bemerkung'
export type Positionszeile = Partial<Record<Zeilenfeld, string | null>>
export interface Tabelle { trennung: string; mitKopf: boolean; spalten: { titel: string | null; feld: Anfragespalte; beispiele: string[] }[]; zeilen: Positionszeile[]; quellzeilen: number[]; hinweise: string[] }
export type Zeilenbefund = 'Neu' | 'IndexNachgereicht' | 'SchonInAnfrage' | 'Doppelt' | 'Fehler'
export interface Zeilenpruefung {
  befund: Zeilenbefund
  erste: number | null
  fehler: Partial<Record<Zeilenfeld, string>>
  hinweise: string[]
  index: string
  indexOffen: boolean
  bezeichnung: string
  verfahren: string
  verfahrenVorgeschlagen: boolean
  artikel: string | null
  bekannt: BekannteKalkulation | null
  /** Vorhandene Artikel, die dasselbe Teil sein können. */
  aehnliche?: AehnlicherArtikel[]
  /** Vorhandener Artikel, neuer Index: der bisher letzte. */
  bisherigerIndex?: string | null
}
/** Was mit dem Artikel der Zeile geschieht; leer, wenn die Zeile nichts anlegt oder noch Fehler hat. */
export const artikelfolge = (p: Zeilenpruefung): { text: string; artikel: string | null } =>
  p.artikel === null ? { text: p.befund === 'Neu' ? (istOhneZeichnung(p.index) ? 'wird neu angelegt, ohne Zeichnung' : 'wird neu angelegt') : '', artikel: null }
  : p.bisherigerIndex && !istIndexOffen(p.bisherigerIndex) ? { text: `neuer Index ${p.index} (bisher ${p.bisherigerIndex}) an`, artikel: p.artikel }
  : p.bisherigerIndex ? { text: `Index ${p.index} (bisher offen) an`, artikel: p.artikel }
  : { text: 'vorhanden', artikel: p.artikel }
/** Zeile auf den vorhandenen Artikel umstellen: seine Schreibweise der Zeichnung, dazu der Index, der in der Nummer stand. */
export const mitVorhandenem = (z: Positionszeile, a: AehnlicherArtikel): Positionszeile =>
  a.zeichnungsnummer === null ? z : { ...z, zeichnungsnummer: a.zeichnungsnummer, ...(a.index && !z.index?.trim() ? { index: a.index } : {}) }
/** Der eine Artikel, auf den die Zeile ohne Nachfrage umgestellt werden darf; bei mehreren entscheidet der Benutzer je Zeile. */
export const eindeutigVorhanden = (p: Zeilenpruefung | undefined): AehnlicherArtikel | null => {
  const wahl = (p?.aehnliche ?? []).filter((a) => a.zeichnungsnummer !== null)
  return wahl.length === 1 ? (wahl[0] ?? null) : null
}
/** Zähler unter der Tabelle: „3 Teile: 1 neu, 1 vorhanden, 1 mit neuem Index“. Dieselbe neue Zeichnung mit zweitem Index ist kein zweiter Artikel. */
export function standText(pruefung: readonly Zeilenpruefung[], zeilen: readonly { werte: Positionszeile }[]): string {
  const neue = new Set<string>()
  const zahl = { neu: 0, ohne: 0, vorhanden: 0, index: 0, da: 0, fehler: 0 }
  pruefung.forEach((p, i) => {
    const zeichnung = (zeilen[i]?.werte.zeichnungsnummer ?? '').toLowerCase().replace(/[^\p{L}\p{N}]/gu, '')
    if (p.befund === 'Fehler') zahl.fehler++
    else if (p.befund === 'SchonInAnfrage' || p.befund === 'Doppelt') zahl.da++
    else if (p.artikel !== null) zahl[p.bisherigerIndex ? 'index' : 'vorhanden']++
    else if (istOhneZeichnung(p.index)) zahl.ohne++
    else zahl[neue.has(zeichnung) ? 'index' : 'neu']++
    if (p.artikel === null && p.befund === 'Neu' && zeichnung) neue.add(zeichnung)
  })
  const teile = [[zahl.neu, 'neu'], [zahl.ohne, 'neu ohne Zeichnung'], [zahl.vorhanden, 'vorhanden'], [zahl.index, 'mit neuem Index'], [zahl.da, 'schon da'], [zahl.fehler, 'unvollständig']] as const
  return `${pruefung.length} ${pruefung.length === 1 ? 'Teil' : 'Teile'}: ${teile.filter(([n]) => n > 0).map(([n, t]) => `${n} ${t}`).join(', ')}.`
}
export interface Listenpruefung { neu: number; nachgereicht: number; uebersprungen: number; fehler: number; zeilen: Zeilenpruefung[] }
export interface Uebernahme { anfrage: Anfragemappe; angelegt: number; nachgereicht: number; uebersprungen: number; hinweise: { position: number; text: string }[]; abgelegt: number; nichtAbgelegt: { eingang: string; text: string }[] }
/** Datei im Eingang, die zum Teil einer Zeile (ab 0) gehört. */
export interface Zeilendatei { eingang: string; zeile: number; dateiname: string }

export interface Anfragekopf {
  kunde: string
  partner: string | null
  ansprechpartner?: string | null
  kundenreferenz: string | null
  eingang: string | null
  angebotsfrist: string | null
  wunschtermin: string | null
  vertriebId: string | null
  kalkulatorId: string | null
  bemerkung: string | null
  staffelmengen: number[]
  hauptmenge: number | null
  preiseinheit: number
  kalkulationsschema: Schemabezug | null
}

export interface Staffelzeile {
  position: number
  zeichnungsnummer: string
  index: string
  bezeichnung: string
  werkstoff: string | null
  kundenSachnummer: string | null
  status: Positionsstatus
  hinweis: string | null
  vorlaeufig: boolean
  preiseinheit: number
  preise: { menge: number; preisJePreiseinheit: number; positionswert: number }[]
  einmalkosten: { art: string; bezeichnung: string; eigentum: string; angebotswert: number }[]
  wunschtermin: string | null
  lieferzeitAt: number | null
}
export interface Staffeluebersicht { nummer: number; kunde: string; kundenreferenz: string | null; angebotsfrist: string | null; status: Anfragestatus; mengen: number[]; fortschritt: Fortschritt; zeilen: Staffelzeile[] }

// ---------- Aufrufe ----------

export interface Anfragefilter { suche?: string; status?: string; nurMeine?: boolean; faellig?: string; bei?: string; sortierung?: string; seite?: number; groesse?: number; nummern?: readonly string[] }
export const anfragenUrl = (f: Anfragefilter): string => listenUrl(N, { ...f, nurMeine: f.nurMeine || undefined, seite: (f.seite ?? 1) > 1 ? f.seite : undefined })
export const getAnfragen = (f: Anfragefilter, signal?: AbortSignal) => sende<Anfrageliste>('GET', anfragenUrl(f), undefined, signal)
export const getAnfrage = (nummer: number, signal?: AbortSignal) => sende<Anfragemappe>('GET', `${N}/${nummer}`, undefined, signal)
export const getAnfragevorgaben = (kunde: string, signal?: AbortSignal) => sende<Anfragevorgaben>('GET', `${N}/vorgaben${kunde ? `?kunde=${encodeURIComponent(kunde)}` : ''}`, undefined, signal)
/** Anfrage desselben Kunden mit derselben Kundenreferenz; Schreibweise und Leerzeichen zählen nicht. */
export interface Referenztreffer { nummer: number; kundenreferenz: string; eingang: string; status: Anfragestatus }
export const getGleicheReferenz = (e: { kunde: string; partner: string | null; referenz: string; ausser: string | null }, signal?: AbortSignal) =>
  sende<Referenztreffer[]>('GET', listenUrl(`${N}/gleiche-referenz`, { kunde: e.kunde || undefined, partner: e.partner ?? undefined, referenz: e.referenz, ausser: e.ausser ?? undefined }), undefined, signal)
export const getZustaendige = (signal?: AbortSignal) => sende<Zustaendiger[]>('GET', `${N}/zustaendige`, undefined, signal)
export const liesTabelle = (text: string, zuordnung?: readonly Anfragespalte[], mitKopf?: boolean, signal?: AbortSignal) => sende<Tabelle>('POST', `${N}/einlesen`, { text, zuordnung: zuordnung ?? null, mitKopf: mitKopf ?? null }, signal)
export const pruefeZeilen = (anfrage: string | null, kunde: string, partner: string | null, zeilen: readonly Positionszeile[], signal?: AbortSignal) => sende<Listenpruefung>('POST', `${N}/pruefen`, { anfrage, kunde, partner, zeilen }, signal)
export const createAnfrage = (kopf: Anfragekopf, zeilen: readonly Positionszeile[], dateien: readonly Zeilendatei[] = []) => sende<Uebernahme>('POST', N, { kopf, zeilen, dateien })
export const updateAnfrage = (a: Pick<Anfragemappe, 'id' | 'version'>, kopf: Anfragekopf) => sende<Anfragemappe>('PUT', `${N}/${a.id}`, { version: a.version, kopf })
export const deleteAnfrage = (a: Pick<Anfragemappe, 'id' | 'version'>) => sende<void>('DELETE', `${N}/${a.id}?version=${a.version}`)
export const uebernimmZeilen = (id: string, zeilen: readonly Positionszeile[], dateien: readonly Zeilendatei[] = []) => sende<Uebernahme>('POST', `${N}/${id}/positionen`, { zeilen, dateien })
export interface Positionsangaben {
  bezeichnung: string
  werkstoff: string | null
  oberflaeche: string | null
  gewichtKg: number | null
  kundenSachnummer: string | null
  bemerkung: string | null
  eigen: Eigenangabe | null
  wunschtermin: string | null
  lieferzeitAt: number | null
  beigestellt?: boolean
  /** Nur mitgeben, wenn er sich ändert. */
  index?: string
  /** Berichtigt, nur solange nicht kalkuliert ist; ändert auch den Vorartikel. */
  zeichnungsnummer?: string
}
export const updatePosition = (id: string, p: Position, e: Positionsangaben) => sende<Anfragemappe>('PUT', `${N}/${id}/positionen/${p.id}`, { version: p.version, ...e })
/** Zu einem Teil ohne Zeichnung: Nummer und Index ersetzen die Ersatzkennung; ohne Index entsteht die Rückfrage danach. */
export const reicheZeichnungNach = (id: string, p: Position, zeichnungsnummer: string, index: string) => sende<Anfragemappe>('POST', `${N}/${id}/positionen/${p.id}/zeichnung`, { zeichnungsnummer, index: index || null })
/** „Z-2041 B“, „Z-2041, Index offen“ oder „ohne Zeichnung“. */
export const zeichnungText = (p: Pick<Position, 'zeichnungsnummer' | 'index' | 'indexOffen'>): string =>
  istOhneZeichnung(p.index) ? 'ohne Zeichnung' : p.indexOffen ? `${p.zeichnungsnummer}, Index offen` : `${p.zeichnungsnummer} ${p.index}`
export const reicheIndexNach = (id: string, p: Position, index: string) => sende<Anfragemappe>('POST', `${N}/${id}/positionen/${p.id}/index`, { index })
export type Positionsaktion = 'Uebernehmen' | 'Zuweisen' | 'Rueckfrage' | 'Antwort' | 'Gesehen' | 'NichtMachbar' | 'Kalkuliert' | 'Oeffnen' | 'KalkulationVerwenden' | 'Entfernen'
export const positionsaktion = (id: string, aktion: Positionsaktion, positionen: readonly Position[], mehr: { person?: string | null; grund?: string; text?: string; kalkulation?: number } = {}) =>
  sende<Anfragemappe>('POST', `${N}/${id}/positionen/aktion`, { aktion, positionen: positionen.map((p) => ({ id: p.id, version: p.version })), ...mehr })

/** Was beim Entfernen mit dem Vorartikel geschieht. */
export interface Entfernungsfolge { position: number; artikel: string; entfaellt: boolean; text: string }
export const zeigeEntfernen = (id: string, positionen: readonly Position[]) =>
  sende<Entfernungsfolge[]>('POST', `${N}/${id}/positionen/entfernen/vorschau`, { aktion: 'Entfernen', positionen: positionen.map((p) => ({ id: p.id, version: p.version })) })

// ---------- Nachkalkulation ----------

/** Was an der Position zur Nachkalkulation zu sagen ist; null = nichts. */
export function nachkalkulationstext(p: Position): { text: string; ton: 'warnung' | 'ruhig' | 'gut' } | null {
  const n = p.nachkalkulation
  if (!n) return null
  const was = aenderungstext(n.aenderungen)
  switch (n.stand) {
    case 'Angefragt': return { text: `Nachkalkulation angefragt${n.bis ? ` bis ${formatDate(n.bis)}` : ''}: ${was}`, ton: 'ruhig' }
    case 'Begonnen': return { text: `Wird nachkalkuliert${n.bis ? ` bis ${formatDate(n.bis)}` : ''}: ${was}`, ton: 'ruhig' }
    default:
      if (was) return { text: `Seit der Kalkulation geändert, noch nicht nachkalkuliert: ${was}`, ton: 'warnung' }
      return n.version === null ? null : { text: `Neue Fassung ${p.kalkulation ?? ''}/${n.version} ist frei.`, ton: 'gut' }
  }
}
/** Positionen, bei denen gerade eine kalkulationsrelevante Angabe dazukam oder sich noch einmal änderte: Nur dann fragt die Seite nach dem Sichern. */
export const neuNachzukalkulieren = (vorher: Anfragemappe, nachher: Anfragemappe): Position[] => nachher.positionen.filter((p) => {
  if (p.nachkalkulation?.anfragbar !== true) return false
  const alt = vorher.positionen.find((x) => x.id === p.id)?.nachkalkulation
  return aenderungstext(alt?.aenderungen ?? []) !== aenderungstext(p.nachkalkulation.aenderungen)
})
const versionen = (positionen: readonly Position[]) => positionen.map((p) => ({ id: p.id, version: p.version }))
export const fordereNachkalkulation = (id: string, positionen: readonly Position[], e: { bearbeiter: string | null; bis: string | null }) => sende<Anfragemappe>('POST', `${N}/${id}/nachkalkulation`, { positionen: versionen(positionen), ...e })
export const nimmNachkalkulationZurueck = (id: string, positionen: readonly Position[]) => sende<Anfragemappe>('POST', `${N}/${id}/nachkalkulation/ruecknahme`, { positionen: versionen(positionen) })
export interface Nachkalkulationsvergleich {
  version: number
  stand: Nachkalkulation['stand']
  aenderungen: Angabenaenderung[]
  von: string | null
  am: string | null
  bis: string | null
  /** Die neuen Angaben stehen noch nicht in der Kalkulation; `preise` zeigt, was herauskäme. */
  offen: boolean
  grundlage: { id: string; nummer: number; versionsnummer: number; zeilenversion: number; status: Versionsstatus }
  altVersion: number
  altPreiseinheit: number
  neuPreiseinheit: number
  preise: { menge: number; alt: number | null; neu: number | null }[]
  nurMengen: boolean
  pruefen: string[]
  hindernis: string | null
}
/** Alt gegen neu für den Kalkulator; ohne Unterschied antwortet der Server leer. */
export const getNachkalkulation = (id: string, position: string, signal?: AbortSignal) => sende<Nachkalkulationsvergleich | undefined>('GET', `${N}/${id}/positionen/${position}/nachkalkulation`, undefined, signal)
export const uebernimmNachkalkulation = (id: string, position: string, v: Nachkalkulationsvergleich) =>
  sende<GespeicherteKalkulation>('POST', `${N}/${id}/positionen/${position}/nachkalkulation/uebernehmen`, { version: v.version, kalkulation: v.grundlage.id, kalkulationsversion: v.grundlage.zeilenversion })
export interface Sammelaenderung { staffelmengen?: number[]; hauptmenge?: number | null; kalkulationsschema?: Schemabezug | null; richtpreise?: boolean }
export interface Sammelpreis { menge: number; preiseinheit: number; preisJePreiseinheit: number }
export interface Sammelzeile {
  id: string
  position: number
  version: number
  kalkulation: number | null
  /** Zeilenversion der Kalkulation, zu der die Vorschau gehört. */
  kalkulationsversion: number | null
  zeichnungsnummer: string
  bezeichnung: string
  vorher: Sammelpreis | null
  nachher: Sammelpreis | null
  aenderungen: string[]
  hindernis: string | null
}
export interface Sammelvorschau { zeilen: Sammelzeile[]; aenderbar: number }
export const zeigeSammelaenderung = (id: string, positionen: readonly Position[], e: Sammelaenderung) =>
  sende<Sammelvorschau>('POST', `${N}/${id}/positionen/sammelaenderung/vorschau`, { positionen: positionen.map((p) => ({ id: p.id, version: p.version })), ...e })
/** Führt genau das Gezeigte aus: mit den Zeilenversionen der Vorschau, ganz oder gar nicht. */
export const fuehreSammelaenderungAus = (id: string, zeilen: readonly Sammelzeile[], e: Sammelaenderung) =>
  sende<Anfragemappe>('POST', `${N}/${id}/positionen/sammelaenderung`, { positionen: zeilen.map((z) => ({ id: z.id, version: z.version, kalkulationsversion: z.kalkulationsversion })), ...e })
export const schliesseAb = (a: Pick<Anfragemappe, 'id' | 'version'>, status: Anfragestatus, grund: string | null = null, text: string | null = null) =>
  sende<Anfragemappe>('POST', `${N}/${a.id}/abschluss`, { version: a.version, status, grund, text })
export const getStaffeluebersicht = (nummer: number, signal?: AbortSignal) => sende<Staffeluebersicht>('GET', `${N}/${nummer}/staffel`, undefined, signal)
export const staffelCsvUrl = (nummer: number) => `${N}/${nummer}/staffel.csv`
/** Verlauf der Anfrage samt ihren Positionen; „1000001/3“ steht als „Position 3“ davor. */
export const getAnfrageAenderungen = async (id: string, signal?: AbortSignal): Promise<Aenderung[]> =>
  (await sende<Aenderung[]>('GET', `${N}/${id}/aenderungen`, undefined, signal)).map((a) => (a.objektart === 'Anfrageposition' ? { ...a, teil: `Position ${a.objektschluessel.split('/')[1] ?? ''}` } : a))
/** Gründe im Protokoll im Klartext statt als Kennung. */
export const anfrageprotokoll = (v: Pick<Anfragevorgaben, 'rueckfragegruende' | 'ablehnungsgruende' | 'abschlussgruende'> | null): Protokollnamen => {
  const texte = (gruende: readonly Grund[] | undefined) => Object.fromEntries((gruende ?? []).map((g) => [g.kennung, g.text]))
  return { werte: { Rueckfragegrund: texte(v?.rueckfragegruende), Ablehnungsgrund: texte(v?.ablehnungsgruende), Abschlussgrund: texte(v?.abschlussgruende) } }
}
export const getPositionsaenderungen = (id: string, position: string, signal?: AbortSignal) => sende<Aenderung[]>('GET', `${N}/${id}/positionen/${position}/aenderungen`, undefined, signal)
/** Letzte Kalkulation je Artikel („schon kalkuliert“); Artikel ohne Kalkulation fehlen. */
export const getBekannte = (artikel: readonly string[], signal?: AbortSignal) => sende<BekannteKalkulation[]>('GET', listenUrl('/api/kalkulation/bekannt', { artikel }), undefined, signal)

export const anfragebezug = (nummer: number) => ({ modul: 'kalkulation', objektart: 'Anfrage', schluessel: String(nummer) })

// ---------- Kopf ----------

export interface Kopfformular {
  kunde: string
  partner: string | null
  ansprechpartner: string
  kundenreferenz: string
  eingang: string
  angebotsfrist: string
  wunschtermin: string
  vertriebId: string
  kalkulatorId: string
  bemerkung: string
  staffel: string
  hauptmenge: string
  preiseinheit: number
  /** „STANDARD/1“ oder leer = Vorgabe des Mandanten. */
  schema: string
}
export const schemaWert = (s: Schemabezug | null): string => (s ? `${s.kennung}/${s.version}` : '')
export const schemaAus = (wert: string): Schemabezug | null => {
  const i = wert.lastIndexOf('/')
  return i > 0 ? { kennung: wert.slice(0, i), version: Number(wert.slice(i + 1)) } : null
}

export const leererKopf = (heute = new Date()): Kopfformular => ({
  kunde: '', partner: null, ansprechpartner: '', kundenreferenz: '', eingang: isoDate(heute), angebotsfrist: '', wunschtermin: '', vertriebId: '', kalkulatorId: '', bemerkung: '', staffel: '', hauptmenge: '', preiseinheit: 1, schema: '',
})
export const kopfAus = (a: Anfragemappe): Kopfformular => ({
  kunde: a.kunde, partner: a.partner, ansprechpartner: a.ansprechpartner ?? '', kundenreferenz: a.kundenreferenz ?? '', eingang: a.eingang, angebotsfrist: a.angebotsfrist ?? '', wunschtermin: a.wunschtermin ?? '', vertriebId: a.vertriebId ?? '', kalkulatorId: a.kalkulatorId ?? '',
  bemerkung: a.bemerkung ?? '', staffel: a.vorgabe.staffelmengen.join(' '), hauptmenge: String(a.vorgabe.hauptmenge), preiseinheit: a.vorgabe.preiseinheit, schema: schemaWert(a.vorgabe.kalkulationsschema),
})

/** Ganze Menge ab 0 nach der gemeinsamen Zahlenregel; null = keine. */
export const ganz = (text: string): number | null => { const n = parseNumber(text); return Number.isInteger(n) && n >= 0 ? n : null }

/** „10 50 200“, auch mit Schrägstrich, Komma oder Semikolon; null = unlesbar. */
export function mengenAus(text: string): number[] | null {
  const teile = text.split(/[\s;,/]+/).filter(Boolean).map(ganz)
  return teile.some((n) => n === null || n <= 0) ? null : [...new Set(teile as number[])].sort((a, b) => a - b)
}

/** Kopf für den Server oder Meldungen je Feld. Die Hauptmenge darf leer sein: dann ist es die kleinste Staffelmenge. */
export function kopfEingabe(f: Kopfformular): { kopf: Anfragekopf | null; fehler: Record<string, string> } {
  const fehler: Record<string, string> = {}
  if (!f.kunde.trim()) fehler.kunde = 'Der Kunde fehlt.'
  const staffel = mengenAus(f.staffel)
  if (staffel === null) fehler.staffelmengen = 'Nur ganze Zahlen, z. B. 10 50 200.'
  const haupt = f.hauptmenge.trim() ? ganz(f.hauptmenge) : null
  if (f.hauptmenge.trim() && !haupt) fehler.hauptmenge = 'Eine ganze Zahl größer 0.'
  for (const [feld, was] of [['eingang', 'Eingang'], ['angebotsfrist', 'Angebotsfrist'], ['wunschtermin', 'Wunschtermin']] as const) if (f[feld] && !parseIsoDate(f[feld])) fehler[feld] = `${was}: kein gültiges Datum.`
  if (Object.keys(fehler).length > 0) return { kopf: null, fehler }
  const leer = (t: string) => t.trim() || null
  return {
    fehler,
    kopf: {
      kunde: f.kunde.trim(), partner: f.partner, ansprechpartner: leer(f.ansprechpartner), kundenreferenz: leer(f.kundenreferenz), eingang: leer(f.eingang), angebotsfrist: leer(f.angebotsfrist), wunschtermin: leer(f.wunschtermin), vertriebId: leer(f.vertriebId),
      kalkulatorId: leer(f.kalkulatorId), bemerkung: leer(f.bemerkung), staffelmengen: staffel ?? [], hauptmenge: haupt, preiseinheit: f.preiseinheit, kalkulationsschema: schemaAus(f.schema),
    },
  }
}

// ---------- Positionen ----------

/** Position gehört zum Arbeitsvorrat: noch kein fertiger Preis und nicht abgelehnt. Eine Rückfrage hält das Kalkulieren nicht auf. */
export const istOffen = (p: Position): boolean => p.status === 'Offen' || p.status === 'InArbeit' || (p.status === 'Rueckfrage' && p.preis === null)
export const istFremd = (p: Position, ich: string | undefined): boolean => p.bearbeiterId !== null && p.bearbeiterId !== ich

/**
 * Nächste offene Position ab `nach` (Positionsnummer), danach wieder von vorn; fremde zählen nicht mit. Positionen ohne offene Rückfrage gehen vor,
 * damit niemand an einer hängen bleibt, auf deren Antwort er wartet.
 */
export function naechsteOffene(positionen: readonly Position[], ich: string | undefined, nach = 0): Position | null {
  const vorrat = positionen.filter((p) => istOffen(p) && p.position !== nach && !istFremd(p, ich))
  const reihe = (l: readonly Position[]) => l.find((p) => p.position > nach) ?? l[0]
  return reihe(vorrat.filter((p) => p.status !== 'Rueckfrage')) ?? reihe(vorrat) ?? null
}

/** „3 von 4 Zeiten geschätzt“; null ohne eigene Arbeitsgänge oder wenn alle gerechnet sind. */
export function zeitenText(z: { eigene: number; geschaetzt: number } | null | undefined): string | null {
  if (!z || z.eigene === 0 || z.geschaetzt === 0) return null
  if (z.eigene === 1) return 'Zeit geschätzt'
  return z.geschaetzt === z.eigene ? 'Zeiten geschätzt' : `${z.geschaetzt} von ${z.eigene} Zeiten geschätzt`
}

/** „vor 40 Tagen“, für den Hinweis „schon kalkuliert“. */
export function bekanntText(b: BekannteKalkulation, index?: string): string {
  const je = b.preiseinheit === 1 ? 'Stk' : `${formatNumber(b.preiseinheit, 0)} Stk`
  const alter = b.alterTage <= 0 ? 'von heute' : b.alterTage === 1 ? '1 Tag alt' : `${formatNumber(b.alterTage, 0)} Tage alt`
  const anders = index !== undefined && b.index !== null && b.index.toLowerCase() !== index.toLowerCase()
  return `${anders ? `Index ${b.index} ist schon kalkuliert` : 'Schon kalkuliert'}: ${b.nummer}/${b.versionsnummer}${anders ? '' : ` Index ${b.index ?? '–'}`}, ${b.status === 'Freigegeben' ? 'freigegeben' : 'nicht freigegeben'}, ${alter}, ${formatNumber(b.preisJePreiseinheit)} € je ${je} bei ${formatNumber(b.losgroesse, 0)} Stk`
}

/** Tage bis zur Frist in Worten; `dringend`: heute, überschritten oder in den nächsten zwei Tagen. */
export function fristText(frist: string | null, heute = new Date()): { text: string; dringend: boolean } | null {
  const d = frist ? parseIsoDate(frist) : null
  if (!frist || !d) return null
  const tage = Math.round((d.getTime() - new Date(heute.getFullYear(), heute.getMonth(), heute.getDate()).getTime()) / 86_400_000)
  const wann = tage < 0 ? 'überschritten' : tage === 0 ? 'heute' : tage === 1 ? 'morgen' : tage <= 14 ? `in ${tage} Tagen` : null
  return { text: wann ? `${formatDate(frist)} (${wann})` : formatDate(frist), dringend: tage <= 2 }
}

// ---------- Dateien ----------

/** Vergleichsform wie am Server: Großschrift, ohne Leerzeichen, Punkte und Striche; hier zusätzlich ohne „/“ und „_“, die Dateinamen nicht haben bzw. einfügen. */
export const dateischluessel = (text: string): string => text.toUpperCase().replace(/[\s./\\_\-\u00AD\u2010-\u2014\u2212]/g, '')

/**
 * Position zu einer Datei: Die Zeichnungsnummer steht im Namen, die längste passende gewinnt („4711-10.pdf“ gehört nicht zu 4711-1). Passen zwei gleich gut
 * (zwei Indizes), entscheidet der Index hinter der Nummer; sonst bleibt die Wahl beim Benutzer.
 */
export function positionZuDatei(name: string, positionen: readonly Position[]): Position | null {
  const datei = dateischluessel(name.replace(/\.[^.]+$/, ''))
  const treffer = positionen.flatMap((p) => {
    const nr = dateischluessel(p.zeichnungsnummer)
    const i = nr.length >= 3 ? datei.indexOf(nr) : -1
    if (i < 0) return []
    // Direkt weiter mit Ziffern oder davor Ziffern: eine andere, längere Nummer.
    const rest = datei.slice(i + nr.length)
    if ((/\d$/.test(nr) && /^\d/.test(rest) && !p.index.startsWith(rest)) || (i > 0 && /^\d/.test(nr) && /\d$/.test(datei.slice(0, i)))) return []
    return [{ p, laenge: nr.length, index: rest.startsWith(p.index.toUpperCase()) && !p.indexOffen }]
  })
  const laengste = treffer.filter((t) => t.laenge === Math.max(...treffer.map((x) => x.laenge)))
  if (laengste.length === 1) return laengste[0]?.p ?? null
  const mitIndex = laengste.filter((t) => t.index)
  return mitIndex.length === 1 ? (mitIndex[0]?.p ?? null) : null
}

/** Zeichnungsnummer und Index aus einem Dateinamen vorschlagen („4711-1013_A.pdf“, „4711-1013 Rev B.pdf“); bestätigt wird in der Vorschau. */
export function zeileAusDatei(name: string): Positionszeile {
  const stamm = name.replace(/\.[^.]+$/, '').trim()
  const m = /^(.*\d.*?)(?:[_\s]+(?:rev|idx|index)?[._\s-]*([A-Za-z]|\d{1,2}))$/i.exec(stamm)
  return { zeichnungsnummer: (m?.[1] ?? stamm).trim(), index: m?.[2] ?? '' }
}

const TABELLENDATEI = /\.(csv|tsv|txt)$/i
export const istTabellendatei = (name: string): boolean => TABELLENDATEI.test(name)

/** Text einer CSV-Datei: UTF-8, sonst die Kodierung, in der Tabellenprogramme unter Windows schreiben; mit Kennung auch UTF-16. */
export function dekodiere(bytes: ArrayBuffer): string {
  const b = new Uint8Array(bytes)
  if (b[0] === 0xff && b[1] === 0xfe) return new TextDecoder('utf-16le').decode(bytes)
  if (b[0] === 0xfe && b[1] === 0xff) return new TextDecoder('utf-16be').decode(bytes)
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(bytes)
  } catch {
    return new TextDecoder('windows-1252').decode(bytes)
  }
}
