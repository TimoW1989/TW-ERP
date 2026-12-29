// Karte „Teile“ der Anfrage: noch nicht gesicherte Zeilen, geänderte Zellen gesicherter Zeilen und ihre Texte. Reine Regeln ohne Oberfläche.
import { ganz, mengenAus, type Kopfformular, type Position, type Positionsangaben, type Positionszeile, type Zeilenfeld, type Zeilenpruefung } from './anfragen'
import { istOhneZeichnung } from './vorartikel'
import type { Zeilenzusatz } from './zeichnungen'

// ---------- Noch nicht gesicherte Zeilen ----------

/** Zeile mit stabilem Schlüssel. Mit Dateien trägt sie, was auf der Zeichnung steht. */
export interface Teilzeile extends Zeilenzusatz {
  key: number
  /** Eingefügt in diesem Vorgang; null = getippt oder aus einer Datei. */
  schub: number | null
  /** Weitere Angaben, die schon einmal ausgefüllt waren: Ihr Feld bleibt stehen, auch wenn es gerade leer ist. */
  angefasst?: readonly Zeilenfeld[]
  werte: Positionszeile
}

let naechster = 1
/** Neue Zeilen, je mit eigenem Schlüssel. */
export const teilzeilen = (zeilen: readonly Positionszeile[], schub: number | null = null): Teilzeile[] => zeilen.map((werte) => ({ key: naechster++, schub, werte }))
export const istLeer = (z: Teilzeile): boolean => !z.dateien?.length && !z.text && Object.values(z.werte).every((w) => !w?.trim())
/** Zeilen, die beim Sichern zählen; leere zählen nie. */
export const gefuellt = (zeilen: readonly Teilzeile[]): Teilzeile[] => zeilen.filter((z) => !istLeer(z))

/** Am Ende steht immer genau eine leere Zeile. Die vordere von mehreren bleibt: In ihr steht der Fokus, wenn jemand seine Eingabe wieder löscht. */
export function mitLeerer(zeilen: readonly Teilzeile[]): readonly Teilzeile[] {
  let ende = zeilen.length
  for (let z = zeilen[ende - 1]; z && istLeer(z); z = zeilen[ende - 1]) ende--
  return ende === zeilen.length ? [...zeilen, ...teilzeilen([{}])] : ende === zeilen.length - 1 ? zeilen : zeilen.slice(0, ende + 1)
}

/** Ändert die Zeilen vor der leeren letzten; sie selbst behält ihren Schlüssel. */
export function aendereZeilen(zeilen: readonly Teilzeile[], f: (volle: readonly Teilzeile[]) => readonly Teilzeile[]): readonly Teilzeile[] {
  const letzte = zeilen.at(-1)
  return letzte && istLeer(letzte) ? mitLeerer([...f(zeilen.slice(0, -1)), letzte]) : mitLeerer(f(zeilen))
}

const FOLGE: readonly Zeilenfeld[] = ['zeichnungsnummer', 'index', 'bezeichnung', 'verfahren', 'gewicht', 'oberflaeche', 'wunschtermin', 'kundenSachnummer', 'bemerkung', 'werkstoff', 'menge', 'staffel']

/** Erstes Feld mit Fehler in der Reihenfolge der Tabelle. */
export function ersterFehler(p: Zeilenpruefung | undefined): { feld: Zeilenfeld; text: string } | null {
  const feld = FOLGE.find((f) => p?.fehler[f])
  return feld ? { feld: feld === 'staffel' ? 'menge' : feld, text: p?.fehler[feld] ?? '' } : null
}

/** Warum sich die Zeile nicht sichern lässt, mit dem Ausweg. */
export const lueckentext = (nr: number, text: string, leer: boolean): string => `Zeile ${nr}: ${text} ${leer ? 'Ausfüllen' : 'Berichtigen'} oder die Zeile mit Strg+Entf herausnehmen.`

/** Zeichnung und Bezeichnung nur aus Ziffern: vermutlich in die falschen Spalten getippt. */
export const nurZahlen = (w: Positionszeile): boolean => /^[\d\s.,]+$/.test(w.zeichnungsnummer ?? '') && /^[\d\s.,]+$/.test(w.bezeichnung ?? '')

// ---------- Mengen ----------

export const mengenText = (mengen: readonly number[]): string => mengen.join(' / ')

/** Mengen, die für alle Teile gelten, so wie der Server sie bildet: Staffel samt der Menge für die Liste; ohne Angabe 1. */
export function kopfmengen(f: Pick<Kopfformular, 'staffel' | 'hauptmenge'>): string {
  const haupt = ganz(f.hauptmenge.trim() || 'x')
  const alle = [...new Set([...(mengenAus(f.staffel) ?? []), ...(haupt ? [haupt] : [])])].sort((a, b) => a - b)
  return mengenText(alle.length > 0 ? alle : [1])
}

const eigeneMengen = (p: Position): string => (p.eigen?.staffelmengen?.length || p.eigen?.hauptmenge != null ? mengenText(p.vorgabe.staffelmengen) : '')

// ---------- Geänderte Zellen gesicherter Zeilen ----------

export type Teilfeld = 'zeichnungsnummer' | 'index' | 'bezeichnung' | 'werkstoff' | 'menge'
/** Je Feld der gesicherte Wert beim ersten Tastendruck und die Eingabe. */
export type Teilaenderung = Partial<Record<Teilfeld, { alt: string; neu: string }>>
export type Teilaenderungen = Readonly<Record<string, Teilaenderung>>

/** Gesicherter Wert, wie ihn die Zelle zeigt. */
export const teilwert = (p: Position, feld: Teilfeld): string =>
  feld === 'zeichnungsnummer' && istOhneZeichnung(p.index) ? '' : feld === 'index' ? (p.indexOffen || istOhneZeichnung(p.index) ? '' : p.index) : feld === 'menge' ? eigeneMengen(p) : (p[feld] ?? '')

/** Eingabe merken; steht wieder der gesicherte Wert da, ist nichts geändert. */
export function merkeTeil(alle: Teilaenderungen, p: Position, feld: Teilfeld, neu: string): Teilaenderungen {
  const { [p.id]: bisher = {}, ...uebrige } = alle
  const { [feld]: war, ...rest } = bisher
  const teil: Teilaenderung = neu === teilwert(p, feld) ? rest : { ...rest, [feld]: { alt: war?.alt ?? teilwert(p, feld), neu } }
  return Object.keys(teil).length > 0 ? { ...uebrige, [p.id]: teil } : uebrige
}

/** Positionen mit geänderten Zellen, in der Reihenfolge der Anfrage. */
export const geaenderteTeile = (alle: Teilaenderungen, positionen: readonly Position[]): Position[] => positionen.filter((p) => alle[p.id])

/** Inzwischen hat jemand anders dieselbe Zelle geändert: sein Wert, sonst null. Die eigene Eingabe bleibt stehen. */
export const fremdeAenderung = (p: Position, feld: Teilfeld, a: Teilaenderung | undefined): string | null => {
  const [e, jetzt] = [a?.[feld], teilwert(p, feld)]
  return e && e.alt !== jetzt && e.neu !== jetzt ? jetzt : null
}

/**
 * Kopf nach „Neu laden“: Was hier geändert ist, bleibt stehen; `ueberholt` nennt die Felder, die zugleich jemand anders geändert hat.
 */
export function mischeKopf(form: Kopfformular, stand: Kopfformular, neu: Kopfformular): { form: Kopfformular; ueberholt: (keyof Kopfformular)[] } {
  const eigene = (Object.keys(neu) as (keyof Kopfformular)[]).filter((k) => form[k] !== stand[k])
  return { form: { ...neu, ...Object.fromEntries(eigene.map((k) => [k, form[k]])) }, ueberholt: eigene.filter((k) => neu[k] !== stand[k] && neu[k] !== form[k]) }
}

/** Was vor dem Senden auffällt, je Feld. */
export function teilfehler(p: Position, a: Teilaenderung): Partial<Record<Teilfeld, string>> {
  // Ein Index allein sagt nicht, zu welcher Zeichnung er gehört.
  if (istOhneZeichnung(p.index) && a.index?.neu.trim() && !a.zeichnungsnummer?.neu.trim()) return { zeichnungsnummer: 'Die Zeichnungsnummer fehlt.' }
  return {
    ...(a.zeichnungsnummer && !a.zeichnungsnummer.neu.trim() ? { zeichnungsnummer: 'Die Zeichnungsnummer fehlt.' } : {}),
    ...(a.bezeichnung && !a.bezeichnung.neu.trim() ? { bezeichnung: 'Die Bezeichnung fehlt.' } : {}),
    ...(a.index && !a.index.neu.trim() && !p.indexOffen && !istOhneZeichnung(p.index) ? { index: 'Der Index fehlt.' } : {}),
    ...(a.menge && mengenAus(a.menge.neu) === null ? { menge: 'Nur ganze Zahlen, z. B. 10 / 50 / 200.' } : {}),
  }
}

/** Angaben der Position für den Server: der gesicherte Stand mit den geänderten Zellen. „Index offen“ ersetzt nur das Nachreichen. */
export function positionsangaben(p: Position, a: Teilaenderung): Positionsangaben {
  const mengen = a.menge ? mengenAus(a.menge.neu) ?? [] : null
  const haupt = p.eigen?.hauptmenge ?? null
  const eigen = mengen === null ? p.eigen : {
    preiseinheit: p.eigen?.preiseinheit ?? null, kalkulationsschema: p.eigen?.kalkulationsschema ?? null,
    staffelmengen: mengen.length > 0 ? mengen : null, hauptmenge: haupt !== null && mengen.includes(haupt) ? haupt : null,
  }
  return {
    bezeichnung: (a.bezeichnung?.neu ?? p.bezeichnung).trim(), werkstoff: (a.werkstoff?.neu ?? p.werkstoff ?? '').trim() || null, oberflaeche: p.oberflaeche, gewichtKg: p.gewichtKg, kundenSachnummer: p.kundenSachnummer, bemerkung: p.bemerkung,
    eigen: eigen && Object.values(eigen).some((x) => x !== null) ? eigen : null, wunschtermin: p.wunschtermin, lieferzeitAt: p.lieferzeitAt, beigestellt: p.beigestellt,
    ...(a.zeichnungsnummer ? { zeichnungsnummer: a.zeichnungsnummer.neu.trim() } : {}),
    ...(a.index && !p.indexOffen ? { index: a.index.neu.trim() } : {}),
  }
}
