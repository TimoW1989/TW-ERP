// Formularzustand der Detailkalkulation eines Arbeitsgangs: Kopf, Aufspannungen mit Elementen, Werte als Text
// wie eingegeben (leer = Standard des Elementtyps). Umwandlung in den Detailauftrag für Rechnen und Speichern. Welche
// Kopffelder und Elemente es gibt, steht in der Beschreibung der Technologie; hier ist nichts technologiespezifisch.
import type { Aufspannung, Detailauftrag, Detailkopf, Detailzeiten, Elementeingabe, Elementtypinfo, Gliederung, Richtwertzeile, Schnittwert, Technologiebeschreibung } from './api'
import { formatNumber, parseNumber, zahlmeldung } from './format'
import type { Detailvorgabe } from './materialFormular'

export interface ElementZeile { key: number; typ: string; bezeichnung: string; werkzeug: string; werte: Record<string, string> }
export interface AufspannungZeile { key: number; bezeichnung: string; wechsel: string; ruest: string; elemente: ElementZeile[] }
/** Kopf: Zahlen der Technologie und Zeitvorgaben als Text, Auswahlen als Wert; leer = nichts eingegeben. */
export interface KopfFormular { werte: Record<string, string>; auswahl: Record<string, string>; zeiten: Record<string, string> }
/** schnittwertstand, richtwertstand: Stand vom letzten Übernehmen (geht vor der aktuellen Tabelle); null = aktuelle Tabelle („neu rechnen“). */
export interface DetailFormular { kopf: KopfFormular; aufspannungen: AufspannungZeile[]; schnittwertstand: Schnittwert[] | null; richtwertstand: Richtwertzeile[] | null }
export type Detailfehler = Record<string, string>

let naechsterKey = 1
const key = () => naechsterKey++

/** Zahl für ein Eingabefeld ohne unnötige Nullen („1,5“, „20“). */
const feld = (n: number | null | undefined) => (n === null || n === undefined ? '' : formatNumber(n, 4).replace(/,?0+$/, ''))

export function neueAufspannung(nummer: number, g: Pick<Gliederung, 'bezeichnung' | 'weitere'>): AufspannungZeile {
  return { key: key(), bezeichnung: nummer === 1 ? `${g.bezeichnung} 1` : `${g.bezeichnung} ${nummer} (${g.weitere})`, wechsel: '', ruest: '0', elemente: [] }
}

export function neuesElement(typ: string): ElementZeile {
  return { key: key(), typ, bezeichnung: '', werkzeug: '', werte: {} }
}

export const kopiereElement = (e: ElementZeile): ElementZeile => ({ ...e, key: key(), werte: { ...e.werte } })

export function elementAusEingabe(e: Elementeingabe): ElementZeile {
  const werte: Record<string, string> = {}
  for (const [k, v] of Object.entries(e.werte ?? {})) if (v !== null && v !== undefined) werte[k] = feld(v)
  return { key: key(), typ: e.typ, bezeichnung: e.bezeichnung ?? '', werkzeug: e.werkzeug ?? '', werte }
}

const ZEITEN = ['verteilzeitProzent', 'grundruestzeitMin', 'ruestzeitJeWerkzeugMin', 'nebenzeitJeSchnittS'] as const satisfies readonly (keyof Detailzeiten)[]
const LEERE_GLIEDERUNG = { bezeichnung: 'Abschnitt', weitere: 'weiterer' }

/** Gespeichertes Detail oder (null) ein neues: eine leere Aufspannung, im Kopf ist nichts vorbelegt. */
export function detailFormularAus(detail: Detailauftrag | null, technologie: Pick<Technologiebeschreibung, 'gliederung'>): DetailFormular {
  const k = detail?.kopf
  return {
    kopf: {
      werte: Object.fromEntries(Object.entries(k?.werte ?? {}).map(([n, w]) => [n, feld(w)])),
      auswahl: Object.fromEntries(Object.entries(k?.auswahl ?? {}).map(([n, w]) => [n, w ?? ''])),
      zeiten: Object.fromEntries(ZEITEN.map((n) => [n, feld(k?.[n])])),
    },
    aufspannungen: detail && detail.aufspannungen.length > 0
      ? detail.aufspannungen.map((a) => ({ key: key(), bezeichnung: a.bezeichnung ?? '', wechsel: feld(a.werkstueckwechselS), ruest: feld(a.ruestzeitMin), elemente: a.elemente.map(elementAusEingabe) }))
      : [neueAufspannung(1, technologie.gliederung ?? LEERE_GLIEDERUNG)],
    schnittwertstand: detail?.schnittwertstand ?? null,
    richtwertstand: detail?.richtwertstand ?? null,
  }
}

/** Bekannte Angaben (Werkstoffgruppe, Rohteil, Teile je Zuschnitt) in leere Kopffelder eintragen, soweit die Technologie sie hat. */
export function mitVorgabe(f: DetailFormular, vorgabe: Detailvorgabe | null, technologie: Pick<Technologiebeschreibung, 'kopffelder'>): DetailFormular {
  if (!vorgabe) return f
  const passend = (werte: Readonly<Record<string, string>>, schon: Readonly<Record<string, string>>) => Object.fromEntries(Object.entries(werte).filter(([n]) => !schon[n]?.trim() && technologie.kopffelder.some((k) => k.name === n)))
  return { ...f, kopf: { ...f.kopf, werte: { ...f.kopf.werte, ...passend(vorgabe.werte, f.kopf.werte) }, auswahl: { ...f.kopf.auswahl, ...passend(vorgabe.auswahl, f.kopf.auswahl) } } }
}

/** Zahl aus einem Eingabefeld: leer = null, kein Zahltext = Fehler am Schlüssel. */
function zahlleser(fehler: Detailfehler) {
  return (schluessel: string, text: string, name: string): number | null => {
    if (!text.trim()) return null
    const n = parseNumber(text)
    if (Number.isNaN(n)) {
      fehler[schluessel] = `${name}: ${zahlmeldung(text, 'keine Zahl.')}`
      return null
    }
    return n
  }
}

function elementZu(e: ElementZeile, typen: readonly Elementtypinfo[], zahl: ReturnType<typeof zahlleser>): Elementeingabe {
  const info = typen.find((t) => t.typ === e.typ)
  const werte: Record<string, number | null> = {}
  for (const [name, text] of Object.entries(e.werte)) werte[name] = zahl(`e-${e.key}-${name}`, text, info?.parameter.find((x) => x.name === name)?.bezeichnung ?? name)
  return { typ: e.typ, bezeichnung: e.bezeichnung.trim() || null, werkzeug: e.werkzeug.trim() || null, werte }
}

/**
 * Formular → Detailauftrag. Leere Kopfzeiten bleiben null (= Vorgabe des Arbeitsplatzes bzw. Standard). Nur Texte, die keine Zahl
 * sind, sind hier Fehler (Schlüssel „kopf-<name>“, „a-<key>-…“, „e-<key>-<name>“); fachliche Prüfungen (Grenzen, Pflichtwerte)
 * macht der Server und meldet sie am Feld bzw. Element.
 */
export function detailFormularZu(f: DetailFormular, technologie: Pick<Technologiebeschreibung, 'kennung' | 'regelwerk' | 'kopffelder' | 'zeitvorgaben' | 'elementtypen'>): { detail: Detailauftrag | null; fehler: Detailfehler } {
  const fehler: Detailfehler = {}
  const zahl = zahlleser(fehler)
  const name = (n: string) => technologie.kopffelder.find((p) => p.name === n)?.bezeichnung ?? technologie.zeitvorgaben.find((z) => z.name === n)?.bezeichnung ?? n
  const kopf: Detailkopf = {
    werte: Object.fromEntries(Object.entries(f.kopf.werte).map(([n, text]) => [n, zahl(`kopf-${n}`, text, name(n))])),
    auswahl: Object.fromEntries(Object.entries(f.kopf.auswahl).map(([n, wert]) => [n, wert || null])),
    ...(Object.fromEntries(ZEITEN.map((n) => [n, zahl(`kopf-${n}`, f.kopf.zeiten[n] ?? '', name(n))])) as Record<keyof Detailzeiten, number | null>),
  }
  const aufspannungen: Aufspannung[] = f.aufspannungen.map((a) => ({
    bezeichnung: a.bezeichnung.trim() || null,
    werkstueckwechselS: zahl(`a-${a.key}-wechsel`, a.wechsel, 'Werkstückwechsel'),
    ruestzeitMin: zahl(`a-${a.key}-ruest`, a.ruest, 'Rüstanteil') ?? 0,
    elemente: a.elemente.map((e) => elementZu(e, technologie.elementtypen, zahl)),
  }))
  const detail: Detailauftrag = { technologie: technologie.kennung, regelwerk: technologie.regelwerk, kopf, aufspannungen, schnittwertstand: f.schnittwertstand, richtwertstand: f.richtwertstand }
  return { detail: Object.keys(fehler).length > 0 ? null : detail, fehler }
}

/** Element innerhalb seiner Aufspannung verschieben (−1 hoch, +1 runter); am Rand bleibt alles, wie es ist. */
export function verschiebe<T>(liste: readonly T[], index: number, richtung: -1 | 1): T[] {
  const ziel = index + richtung
  if (index < 0 || ziel < 0 || ziel >= liste.length) return [...liste]
  const neu = [...liste]
  const [x] = neu.splice(index, 1)
  neu.splice(ziel, 0, x as T)
  return neu
}

/** Elemente nach dem gewählten (oder am Ende) einfügen. */
export function fuegeEin(liste: readonly ElementZeile[], nachKey: number | null, neue: readonly ElementZeile[]): ElementZeile[] {
  const i = nachKey === null ? -1 : liste.findIndex((e) => e.key === nachKey)
  const pos = i < 0 ? liste.length : i + 1
  return [...liste.slice(0, pos), ...neue, ...liste.slice(pos)]
}

/** Elemente für einen Baustein: wie eingegeben, ohne Schlüssel; null, wenn ein Wert keine Zahl ist. */
export function elementeFuerBaustein(elemente: readonly ElementZeile[], typen: readonly Elementtypinfo[]): Elementeingabe[] | null {
  const fehler: Detailfehler = {}
  const liste = elemente.map((e) => elementZu(e, typen, zahlleser(fehler)))
  return Object.keys(fehler).length > 0 ? null : liste
}

/** Lage am Arbeitsgang: welche Technologien wählbar sind und womit der Dialog beginnt (null = erst wählen). */
export interface Technologielage {
  start: string | null
  /** Kennungen zur Wahl; leer = fest (nur eine). */
  wahl: string[]
  /** Technologie des gespeicherten Details, wenn sie nicht zum Arbeitsplatz passt. */
  passtNicht: boolean
}

/**
 * Die Technologie kommt vom Arbeitsplatz: eine steht fest, bei mehreren ist die Haupttechnologie vorgeschlagen. Ohne Arbeitsplatz
 * (oder ohne Technologie daran) wird erst gewählt. Ein gespeichertes Detail behält seine Technologie, auch wenn sie nicht mehr passt.
 */
export function technologielage(detail: Pick<Detailauftrag, 'technologie'> | null, amPlatz: readonly string[], alle: readonly string[]): Technologielage {
  const passtNicht = detail !== null && amPlatz.length > 0 && !amPlatz.includes(detail.technologie)
  const wahl = amPlatz.length === 0 ? [...alle] : passtNicht ? [detail.technologie, ...amPlatz] : [...amPlatz]
  return { start: detail?.technologie ?? amPlatz[0] ?? null, wahl: wahl.length > 1 ? wahl : [], passtNicht }
}
