// Formularzustand der Detailkalkulation eines Arbeitsgangs: Kopf, Aufspannungen mit Elementen, Werte als Text
// wie eingegeben (leer = Standard des Elementtyps). Umwandlung in den Detailauftrag für Rechnen und Speichern.
import type { Aufspannung, Detailauftrag, Detailkopf, Elementeingabe, Elementtypinfo, Schnittwert } from './api'
import { formatNumber, parseNumber } from './format'

export interface ElementZeile { key: number; typ: string; bezeichnung: string; werkzeug: string; werte: Record<string, string> }
export interface AufspannungZeile { key: number; bezeichnung: string; wechsel: string; ruest: string; elemente: ElementZeile[] }
export interface KopfFormular {
  werkstoffgruppe: string
  schneidstoff: string
  ausgangsdurchmesser: string
  verteilzeit: string
  grundruesten: string
  jeWerkzeug: string
  jeSchnitt: string
}
/** schnittwertstand: Stand vom letzten Übernehmen (geht vor der aktuellen Tabelle); null = aktuelle Tabelle („neu rechnen“). */
export interface DetailFormular { kopf: KopfFormular; aufspannungen: AufspannungZeile[]; schnittwertstand: Schnittwert[] | null }
export type Detailfehler = Record<string, string>

let naechsterKey = 1
const key = () => naechsterKey++

/** Zahl für ein Eingabefeld ohne unnötige Nullen („1,5“, „20“). */
const feld = (n: number | null | undefined) => (n === null || n === undefined ? '' : formatNumber(n, 4).replace(/,?0+$/, ''))

export function neueAufspannung(nummer: number): AufspannungZeile {
  return { key: key(), bezeichnung: nummer === 1 ? 'Aufspannung 1' : `Aufspannung ${nummer} (umspannen)`, wechsel: '', ruest: '0', elemente: [] }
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

export function detailFormularAus(detail: Detailauftrag | null, vorgabe: Detailkopf): DetailFormular {
  const k = detail?.kopf ?? vorgabe
  return {
    kopf: {
      werkstoffgruppe: k.werkstoffgruppe,
      schneidstoff: k.schneidstoff,
      ausgangsdurchmesser: feld(k.ausgangsdurchmesserMm),
      verteilzeit: feld(k.verteilzeitProzent),
      grundruesten: feld(k.grundruestzeitMin),
      jeWerkzeug: feld(k.ruestzeitJeWerkzeugMin),
      jeSchnitt: feld(k.nebenzeitJeSchnittS),
    },
    aufspannungen: detail && detail.aufspannungen.length > 0
      ? detail.aufspannungen.map((a) => ({ key: key(), bezeichnung: a.bezeichnung ?? '', wechsel: feld(a.werkstueckwechselS), ruest: feld(a.ruestzeitMin), elemente: a.elemente.map(elementAusEingabe) }))
      : [neueAufspannung(1)],
    schnittwertstand: detail?.schnittwertstand ?? null,
  }
}

/**
 * Formular → Detailauftrag. Leere Kopfzeiten bleiben null (= Vorgabe des Arbeitsplatzes bzw. Standard). Nur Texte, die keine Zahl sind, sind hier Fehler (Schlüssel „kopf-…“, „a-<key>-…“, „e-<key>-<name>“);
 * fachliche Prüfungen (Grenzen, Pflichtwerte) macht der Server und meldet sie am Element.
 */
export function detailFormularZu(f: DetailFormular, typen: readonly Elementtypinfo[]): { detail: Detailauftrag | null; fehler: Detailfehler } {
  const fehler: Detailfehler = {}
  const zahl = (schluessel: string, text: string, name: string): number | null => {
    if (!text.trim()) return null
    const n = parseNumber(text)
    if (Number.isNaN(n)) {
      fehler[schluessel] = `${name}: keine Zahl.`
      return null
    }
    return n
  }
  const pflicht = (schluessel: string, text: string, name: string, standard: number) => zahl(schluessel, text, name) ?? standard
  const k = f.kopf
  const kopf: Detailkopf = {
    werkstoffgruppe: k.werkstoffgruppe,
    schneidstoff: k.schneidstoff,
    ausgangsdurchmesserMm: zahl('kopf-ausgangsdurchmesser', k.ausgangsdurchmesser, 'Ausgangs-Ø'),
    verteilzeitProzent: zahl('kopf-verteilzeit', k.verteilzeit, 'Verteilzeit'),
    grundruestzeitMin: zahl('kopf-grundruesten', k.grundruesten, 'Grundrüsten'),
    ruestzeitJeWerkzeugMin: zahl('kopf-jeWerkzeug', k.jeWerkzeug, 'Rüsten je Werkzeug'),
    nebenzeitJeSchnittS: zahl('kopf-jeSchnitt', k.jeSchnitt, 'Nebenzeit je Schnitt'),
  }
  const aufspannungen: Aufspannung[] = f.aufspannungen.map((a) => ({
    bezeichnung: a.bezeichnung.trim() || null,
    werkstueckwechselS: zahl(`a-${a.key}-wechsel`, a.wechsel, 'Werkstückwechsel'),
    ruestzeitMin: pflicht(`a-${a.key}-ruest`, a.ruest, 'Rüstanteil', 0),
    elemente: a.elemente.map((e) => {
      const info = typen.find((t) => t.typ === e.typ)
      const werte: Record<string, number | null> = {}
      for (const [name, text] of Object.entries(e.werte)) {
        const p = info?.parameter.find((x) => x.name === name)
        werte[name] = zahl(`e-${e.key}-${name}`, text, p?.bezeichnung ?? name)
      }
      return { typ: e.typ, bezeichnung: e.bezeichnung.trim() || null, werkzeug: e.werkzeug.trim() || null, werte }
    }),
  }))
  return { detail: Object.keys(fehler).length > 0 ? null : { kopf, aufspannungen, schnittwertstand: f.schnittwertstand }, fehler }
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

/** Elemente für einen Baustein: wie eingegeben, ohne Schlüssel. */
export function elementeFuerBaustein(elemente: readonly ElementZeile[], typen: readonly Elementtypinfo[]): Elementeingabe[] | null {
  const { detail } = detailFormularZu({ kopf: { werkstoffgruppe: 'P2', schneidstoff: 'HM', ausgangsdurchmesser: '', verteilzeit: '0', grundruesten: '0', jeWerkzeug: '0', jeSchnitt: '0' }, aufspannungen: [{ key: 0, bezeichnung: '', wechsel: '0', ruest: '0', elemente: [...elemente] }], schnittwertstand: null }, typen)
  return detail?.aufspannungen[0]?.elemente ?? null
}
