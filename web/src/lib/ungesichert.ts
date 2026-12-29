// Ungesicherte Änderungen an einer Stelle: jede Pflegeseite meldet mit useUngesichert(…), ob ihr Formular vom geladenen
// Stand abweicht. useRoute fragt vor jedem Verlassen nach (F3, „Zur Liste“, Transaktionscode, Zurück im Browser, Links),
// der Browser beim Schließen und Neuladen des Tabs. Ohne Änderung gibt es keine Rückfrage.
import { useCallback, useLayoutEffect, useMemo, useState } from 'react'

const offen = new Set<object>()

/** Hat gerade eine Seite ungesicherte Änderungen? */
export const hatUngesichertes = () => offen.size > 0

/** Der Benutzer verlässt die Seite bewusst (Rückfrage bestätigt): alle Meldungen gelten als erledigt. */
export const verwirfUngesichertes = () => offen.clear()

/** Vergleichsform eines Formulars: reihenfolgetreu, ohne die laufenden Zeilenschlüssel (`key`) der Oberfläche. */
export const formularstand = (form: unknown): string => JSON.stringify(form, (name, wert: unknown) => (name === 'key' ? undefined : wert instanceof Set ? [...wert].sort() : wert))

/**
 * Meldet ungesicherte Änderungen, solange `geaendert` gilt. Liefert `freigeben()`: nach dem Löschen des Satzes aufrufen,
 * bevor die Seite verlassen wird (es gibt nichts mehr zu sichern). `satz`: Bleibt die Seite stehen und zeigt nur einen anderen Satz (nach dem
 * Anlegen), meldet sie danach wieder, was noch offen ist.
 */
export function useUngesichert(geaendert: boolean, satz: string | number | null = null): () => void {
  const [seite] = useState(() => ({}))
  useLayoutEffect(() => {
    if (!geaendert) return
    offen.add(seite)
    return () => { offen.delete(seite) }
  }, [geaendert, seite, satz])
  return useCallback(() => { offen.delete(seite) }, [seite])
}

/**
 * Formular mit geladenem Stand: `laden` setzt beide (nach Laden und Sichern), `setForm` nur die Eingaben, `vorbelegen`
 * ergänzt beide (Vorschlagswerte sind keine Änderung des Benutzers). `gesichert` übernimmt die Antwort auf das Sichern: Was seit dem Senden
 * eingegeben wurde, bleibt stehen und ist weiter ungesichert.
 */
export function useFormular<T extends object>(anfang: () => T) {
  const [form, setForm] = useState<T>(anfang)
  const [stand, setStand] = useState<T>(form)
  const laden = useCallback((neu: T) => { setForm(() => neu); setStand(() => neu) }, [])
  const vorbelegen = useCallback((f: (alt: T) => T) => { setForm(f); setStand(f) }, [])
  const gesichert = useCallback((gesendet: T, neu: T) => {
    setForm((f) => (f === gesendet ? neu : { ...neu, ...Object.fromEntries((Object.keys(neu) as (keyof T)[]).filter((k) => f[k] !== gesendet[k]).map((k) => [k, f[k]])) }))
    setStand(() => neu)
  }, [])
  const geaendert = useMemo(() => form !== stand && formularstand(form) !== formularstand(stand), [form, stand])
  return { form, stand, setForm, laden, vorbelegen, gesichert, geaendert }
}
