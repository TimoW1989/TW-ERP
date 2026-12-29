import { useCallback, useEffect, useRef, useState } from 'react'
import { fehlertext } from './api'
import { legeInEingang, lies, verwirf, type Ausleseergebnis, type Zeichnungsdatei } from './zeichnungen'

/** So viele Dateien sind zugleich unterwegs; mehr nimmt der Server auch nicht auf einmal. */
const GLEICHZEITIG = 2
/** Etwas länger als die Grenze des Servers: Seine Meldung ist genauer. */
const LESEZEIT_MS = 120_000

/** `crypto.randomUUID` gibt es nur über HTTPS oder localhost; im Firmennetz läuft die Anwendung auch über HTTP. */
export const kennung = (): string => {
  const b = crypto.getRandomValues(new Uint8Array(16))
  const hex = [...b].map((x, i) => (i === 6 ? (x & 0x0f) | 0x40 : i === 8 ? (x & 0x3f) | 0x80 : x).toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

const ohne = (meldung: string): Ausleseergebnis => ({ stand: 'Fehlgeschlagen', meldung, seiten: 0, felder: [], gewichtKg: null, hinweise: [] })

/**
 * Dateien nacheinander in den Eingang legen und auslesen. Jede läuft für sich: Fehler und Zeitgrenze einer Datei halten die anderen nicht auf, und
 * eine nicht gelesene bleibt mit ihrer Meldung nutzbar. `onGelesen` kommt je Datei einmal, sobald sie im Eingang liegt und gelesen (oder gescheitert)
 * ist; mit `false` als Antwort nimmt der Hook sie wieder heraus (keine Zeichnung). Beim Verlassen der Seite räumt der Hook den Eingang; was dabei liegen bleibt, löscht der Server nach einigen Tagen.
 */
export function useZeichnungslauf(onGelesen: (d: Zeichnungsdatei, alle: readonly Zeichnungsdatei[]) => void | false) {
  const [dateien, zeige] = useState<readonly Zeichnungsdatei[]>([])
  /** Derselbe Stand ohne Warten auf das Zeichnen: Zwei Dateien können im selben Augenblick fertig werden. */
  const alle = useRef<readonly Zeichnungsdatei[]>([])
  const setDateien = useCallback((f: (vorher: readonly Zeichnungsdatei[]) => readonly Zeichnungsdatei[]) => { alle.current = f(alle.current); zeige(alle.current) }, [])
  const lauf = useRef({ wartend: [] as { d: Zeichnungsdatei; kunde: string | null }[], aktiv: 0, offen: new Map<string, AbortController>() })
  const melde = useRef(onGelesen)
  useEffect(() => { melde.current = onGelesen })

  useEffect(() => {
    const { offen, wartend } = lauf.current
    return () => {
      wartend.length = 0
      for (const [id, ctrl] of offen) { ctrl.abort(); void verwirf(id).catch(() => undefined) }
      offen.clear()
    }
  }, [])

  const verarbeite = useCallback(async (d: Zeichnungsdatei, kunde: string | null) => {
    const { offen } = lauf.current
    const ctrl = offen.get(d.id)
    if (!ctrl) return
    const setze = (teil: Partial<Zeichnungsdatei>) => { if (!ctrl.signal.aborted) setDateien((l) => l.map((x) => (x.id === d.id ? { ...x, ...teil } : x))) }
    setze({ stand: 'laedt' })
    let verweis: Zeichnungsdatei['verweis']
    try {
      verweis = await legeInEingang(d.id, d.datei)
    } catch (e) {
      offen.delete(d.id)
      setze({ stand: 'fehler', meldung: fehlertext(e) })
      return
    }
    // Während der Übertragung weggelassen: Der Platz ist erst jetzt belegt.
    if (ctrl.signal.aborted) { void verwirf(d.id).catch(() => undefined); return }
    setze({ stand: 'liest', verweis })
    const frist = AbortSignal.timeout(LESEZEIT_MS)
    const ergebnis = await lies(verweis, kunde, AbortSignal.any([ctrl.signal, frist])).catch((e: unknown) =>
      ohne(frist.aborted ? 'Das Auslesen hat zu lange gedauert. Bitte die Angaben von Hand erfassen.' : fehlertext(e)))
    if (ctrl.signal.aborted) return
    const fertig: Zeichnungsdatei = { ...d, stand: 'fertig', verweis, ergebnis, meldung: ergebnis.meldung }
    setze(fertig)
    if (melde.current(fertig, alle.current) === false) {
      offen.delete(d.id)
      void verwirf(d.id).catch(() => undefined)
      setDateien((l) => l.filter((x) => x.id !== d.id))
    }
  }, [setDateien])

  const starte = useCallback(() => {
    const l = lauf.current
    const arbeite = async () => {
      for (let n = l.wartend.shift(); n; n = l.wartend.shift()) await verarbeite(n.d, n.kunde)
      l.aktiv--
    }
    for (; l.aktiv < GLEICHZEITIG && l.wartend.length > 0;) {
      l.aktiv++
      void arbeite()
    }
  }, [verarbeite])

  const nimm = useCallback((neu: readonly File[], kunde: string | null) => {
    const liste = neu.map((datei): Zeichnungsdatei => ({ id: kennung(), datei, stand: 'wartet', verweis: null, ergebnis: null, meldung: null }))
    for (const d of liste) { lauf.current.offen.set(d.id, new AbortController()); lauf.current.wartend.push({ d, kunde }) }
    setDateien((l) => [...l, ...liste])
    starte()
  }, [starte, setDateien])

  /** Aus der Liste nehmen; `behalten`: Die Datei ist übernommen, der Eingang schon leer. */
  const entferne = useCallback((ids: readonly string[], behalten = false) => {
    const l = lauf.current
    l.wartend = l.wartend.filter((w) => !ids.includes(w.d.id))
    for (const id of ids) {
      l.offen.get(id)?.abort()
      if (l.offen.delete(id) && !behalten) void verwirf(id).catch(() => undefined)
    }
    setDateien((l) => l.filter((d) => !ids.includes(d.id)))
  }, [setDateien])

  /** Noch einmal mit dem inzwischen bekannten Kunden: Seine gelernten Lagen zählen dann mit. Die Texterkennung läuft nicht erneut. */
  const liesNeu = useCallback(async (d: Zeichnungsdatei, kunde: string): Promise<void> => {
    if (!d.verweis || !d.ergebnis?.felder.length) return
    const ergebnis = await lies(d.verweis, kunde, lauf.current.offen.get(d.id)?.signal).catch(() => null)
    if (!ergebnis?.felder.length || !lauf.current.offen.has(d.id)) return
    const neu = { ...d, ergebnis }
    setDateien((l) => l.map((x) => (x.id === d.id ? neu : x)))
    melde.current(neu, alle.current)
  }, [setDateien])

  return { dateien, nimm, entferne, liesNeu }
}
