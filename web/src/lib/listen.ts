// Listen großer Bestände: der Server sucht, filtert, sortiert und liefert eine Seite (Vertrag: TwErp.Kernel/Listen/Listenseite.cs).
// Suche, Filter, Sortierung und Seite stehen hinter dem Hash in der Adresse (#/artikel?suche=rund&seite=2) und überleben so
// „Zurück“, Neuladen und Lesezeichen. Anleitung: docs/ENTWICKLUNG.md „So baut man eine Liste“.
import { useCallback, useEffect, useEffectEvent, useRef, useState } from 'react'
import { anfrage, fehlertext } from './api'
import type { Listenseite } from './listenseite'

export type { Listenseite } from './listenseite'

/** So lange nach dem letzten Tastendruck wird gesucht. */
export const TIPPPAUSE_MS = 200

// ---------- Zustand in der Adresse ----------

export type Filterwerte = Readonly<Record<string, string>>
export interface Listenzustand<F extends Filterwerte> { filter: F; sortierung: string; seite: number }

const teile = (hash: string): [string, URLSearchParams] => {
  const i = hash.indexOf('?')
  return i < 0 ? [hash, new URLSearchParams()] : [hash.slice(0, i), new URLSearchParams(hash.slice(i + 1))]
}

/** Zustand aus der Adresse; was fehlt, kommt aus der Vorgabe, Unbekanntes und eine kaputte Seitenzahl zählen nicht. */
export function ausAdresse<F extends Filterwerte>(hash: string, vorgabe: Listenzustand<F>): Listenzustand<F> {
  const [, p] = teile(hash)
  const seite = p.get('seite') ?? ''
  return {
    filter: Object.fromEntries(Object.entries(vorgabe.filter).map(([k, v]) => [k, p.get(k) ?? v])) as F,
    sortierung: p.get('sortierung') ?? vorgabe.sortierung,
    seite: /^[1-9]\d{0,5}$/.test(seite) ? Number(seite) : 1,
  }
}

/** Adresse zum Zustand: nur, was von der Vorgabe abweicht (auch ein geleertes Feld, das vorbelegt war). */
export function inAdresse<F extends Filterwerte>(hash: string, vorgabe: Listenzustand<F>, zustand: Listenzustand<F>): string {
  const p = new URLSearchParams()
  for (const [k, v] of Object.entries(zustand.filter)) if (v !== vorgabe.filter[k]) p.set(k, v)
  if (zustand.sortierung !== vorgabe.sortierung) p.set('sortierung', zustand.sortierung)
  if (zustand.seite > 1) p.set('seite', String(zustand.seite))
  const q = p.toString()
  return q ? `${teile(hash)[0]}?${q}` : teile(hash)[0]
}

export interface Listensteuerung<F extends Filterwerte> extends Listenzustand<F> {
  /** Suche oder Filter ändern; die Liste beginnt wieder auf Seite 1. */
  setze: (teil: Partial<F>) => void
  sortiere: (sortierung: string) => void
  blaettere: (seite: number) => void
  /** Suche und Filter auf die Vorgabe (oder leer, wenn die Vorgabe selbst einschränkt); die Sortierung bleibt. */
  zuruecksetzen: (filter?: Partial<F>) => void
}

/**
 * Zustand einer Liste, gehalten in der Adresse. Änderungen ersetzen den Verlaufseintrag (kein eigener Schritt je Tastendruck):
 * „Zurück“ führt aus einem Eintrag in die Liste, wie sie war, und aus der Liste auf die Seite davor.
 */
export function useListenzustand<F extends Filterwerte>(filter: F, sortierung = ''): Listensteuerung<F> {
  const [vorgabe] = useState<Listenzustand<F>>({ filter, sortierung, seite: 1 })
  const [pfad] = useState(() => teile(window.location.hash)[0])
  const [zustand, setZustand] = useState(() => ausAdresse(window.location.hash, vorgabe))
  const stand = useRef(zustand)

  const wechsle = useCallback((neu: Listenzustand<F>) => {
    stand.current = neu
    setZustand(neu)
    // Beim Verlassen kann schon die nächste Seite in der Adresse stehen; history.state trägt die Nummer für „Zurück“ (useRoute).
    if (teile(window.location.hash)[0] === pfad) window.history.replaceState(window.history.state, '', inAdresse(pfad, vorgabe, neu) || '#/')
  }, [pfad, vorgabe])

  // Dieselbe Liste erneut geöffnet (Transaktionscode, Link): die Seite bleibt stehen, nur die Adresse wechselt.
  useEffect(() => {
    const onHash = () => {
      if (teile(window.location.hash)[0] !== pfad) return
      stand.current = ausAdresse(window.location.hash, vorgabe)
      setZustand(stand.current)
    }
    window.addEventListener('hashchange', onHash)
    return () => window.removeEventListener('hashchange', onHash)
  }, [pfad, vorgabe])

  const setze = useCallback((teil: Partial<F>) => wechsle({ ...stand.current, filter: { ...stand.current.filter, ...teil }, seite: 1 }), [wechsle])
  const sortiere = useCallback((s: string) => wechsle({ ...stand.current, sortierung: s, seite: 1 }), [wechsle])
  const blaettere = useCallback((seite: number) => wechsle({ ...stand.current, seite }), [wechsle])
  const zuruecksetzen = useCallback((f?: Partial<F>) => setze({ ...vorgabe.filter, ...f }), [setze, vorgabe])
  return { ...zustand, setze, sortiere, blaettere, zuruecksetzen }
}

// ---------- Laden ----------

export interface Listenstand<S> {
  /** Zuletzt geladene Seite; bleibt stehen, während die nächste lädt. null = noch nichts geladen. */
  liste: S | null
  /** Die gezeigte Seite gehört zur jetzigen Eingabe. */
  aktuell: boolean
  fehler: string | null
}

export const letzteSeite = (l: Pick<Listenseite<unknown>, 'treffer' | 'groesse'>): number => Math.max(1, Math.ceil(l.treffer / l.groesse))

/** Suchtext einer Liste, die ganz geladen ist: Ein Link mit `?suche=` (Kopffeld) gibt ihn vor, auch wenn die Liste schon offen ist. */
export function useSuchvorgabe(): [string, (suche: string) => void] {
  const [suche, setSuche] = useState(() => suchteil(window.location.hash))
  useEffect(() => {
    const onHash = () => setSuche(suchteil(window.location.hash))
    window.addEventListener('hashchange', onHash)
    return () => window.removeEventListener('hashchange', onHash)
  }, [])
  return [suche, setSuche]
}

const suchteil = (url: string) => new URLSearchParams(url.split('?')[1] ?? '').get('suche') ?? ''

/**
 * Lädt die Seite zur Adresse des Endpunkts. Tippen in der Suche wartet kurz, alles andere lädt sofort; ältere Antworten verfallen.
 * Liegt die Seite hinter dem Ende (Einträge gelöscht, altes Lesezeichen), geht es auf die letzte. `stand` hochzählen lädt neu; wechselt
 * `ansicht`, verschwinden die alten Zeilen sofort (ihre Knöpfe passen nicht zur neuen Ansicht).
 */
export function useListe<S extends Listenseite<unknown>>(url: string, blaettere: (seite: number) => void, { stand = 0, ansicht = '' }: { stand?: number; ansicht?: string } = {}): Listenstand<S> {
  const [geladen, setGeladen] = useState<{ schluessel: string; ansicht: string; liste: S | null; fehler: string | null } | null>(null)
  const vorigeSuche = useRef(suchteil(url))
  const schluessel = `${stand} ${url}`

  const angekommen = useEffectEvent((liste: S) => {
    if (liste.zeilen.length === 0 && liste.treffer > 0 && liste.seite > 1) blaettere(letzteSeite(liste))
    else setGeladen({ schluessel, ansicht, liste, fehler: null })
  })
  const gescheitert = useEffectEvent((e: unknown) => setGeladen({ schluessel, ansicht, liste: null, fehler: fehlertext(e) }))

  useEffect(() => {
    const ctrl = new AbortController()
    const getippt = suchteil(url) !== vorigeSuche.current
    vorigeSuche.current = suchteil(url)
    const t = window.setTimeout(() => {
      anfrage<S>('GET', url, undefined, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) angekommen(l) }, (e: unknown) => { if (!ctrl.signal.aborted) gescheitert(e) })
    }, getippt ? TIPPPAUSE_MS : 0)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [url, stand])

  return { liste: geladen?.ansicht === ansicht ? geladen.liste : null, aktuell: geladen?.schluessel === schluessel, fehler: geladen?.fehler ?? null }
}
