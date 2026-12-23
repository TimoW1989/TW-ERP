// Heutige Materialpreise zu den Positionen einer Kalkulation (Modul Preise, VK16): fragen, einsetzen, vergleichen.
import { useEffect, useMemo, useState } from 'react'
import type { Materialposition, Materialpreis } from './api'
import { getMaterialpreise, type Zuschnittform } from './kalkulationsteil'
import { brauchtPreis, folgePreis, matZuAuftrag, type MatZeile } from './materialFormular'

const PAUSE_MS = 200

/**
 * Fragt nach jeder Änderung, die den Preis berühren kann (Material, Form, Maße, Dichte, Einheit). Zeilen, die dem Stamm folgen, bekommen den Preis eingesetzt; für alle anderen steht er zum Vergleich in
 * der Antwort. Eine überholte Antwort zählt nicht.
 */
export function useMaterialpreise(zeilen: readonly MatZeile[], formen: readonly Zuschnittform[] | undefined, aktiv: boolean, aendern: (f: (zeilen: MatZeile[]) => MatZeile[]) => void): Readonly<Record<number, Materialpreis | null>> {
  const [antworten, setAntworten] = useState<Readonly<Record<string, Materialpreis | null>>>({})
  const fragen = useMemo(() => (aktiv && formen ? zeilen.filter(brauchtPreis).map((z) => ({ key: z.key, frage: preisfrage(z, formen) })) : []), [aktiv, formen, zeilen])
  const offen = [...new Set(fragen.map((f) => f.frage))].join('\n')
  useEffect(() => {
    if (!offen) return
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      const alle = offen.split('\n')
      for (const eigene of [false, true]) {
        const teil = alle.filter((f) => f.startsWith('+') === eigene)
        if (teil.length === 0) continue
        getMaterialpreise(teil.map((f) => JSON.parse(f.slice(1)) as Materialposition), eigene, ctrl.signal).then((preise) => {
          if (ctrl.signal.aborted) return
          const neu = Object.fromEntries(teil.map((f, i) => [f, preise[i] ?? null]))
          setAntworten((a) => ({ ...a, ...neu }))
          if (formen) aendern((x) => x.map((z) => { const f = z.folgt === null || !brauchtPreis(z) ? undefined : preisfrage(z, formen); return f !== undefined && f in neu ? folgePreis(z, neu[f] ?? null) : z }))
        }, () => undefined)
      }
    }, PAUSE_MS)
    return () => { ctrl.abort(); window.clearTimeout(timer) }
  }, [offen, formen, aendern])
  return useMemo(() => Object.fromEntries(fragen.flatMap((f) => (f.frage in antworten ? [[f.key, antworten[f.frage] ?? null]] : []))), [fragen, antworten])
}

/** Nur was den Preis bestimmt, damit Tippen in Bezeichnung oder Verschnitt nicht neu fragt. „+“: in der Einheit, in der der Preis gepflegt ist. */
export function preisfrage(z: MatZeile, formen: readonly Zuschnittform[]): string {
  const p = matZuAuftrag({ ...z, bezeichnung: 'x', preis: '', herkunft: 'Manuell', stand: '', nachweis: '', stichtag: '', verschnitt: '0', menge: '1', folgt: 'preis' }, 1, formen, {})
  return `${z.folgt === 'einheit' ? '+' : '-'}${JSON.stringify(p)}`
}
