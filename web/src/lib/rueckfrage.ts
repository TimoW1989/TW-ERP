// Rückfragen und kurze Eingaben im eigenen Dialog statt confirm()/prompt()/alert(). Aufruf aus einem Ereignis:
//   if (!(await bestaetige({ titel: 'Artikel 30000001 löschen?', text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
//   const grund = await frageText({ titel: 'Index B sperren', aktion: 'Sperren', feld: 'Sperrgrund' })   // null = abgebrochen
// Angezeigt wird er von <RueckfrageDialog/> in App.tsx.
import { useSyncExternalStore } from 'react'

interface Rueckfrage {
  titel: string
  text?: string
  /** Betroffene Sätze unter dem Text, je Zeile einer. */
  liste?: { titel: string; zeilen: readonly string[] }
  /** Deutlich abgesetzt über allem anderen. */
  warnung?: { titel: string; zeilen: readonly string[] }
  /** Weg, der die Frage erübrigt, z. B. zum Stammsatz; er verlässt die Seite. */
  link?: { text: string; href: string }
  /** Beschriftung des ausführenden Knopfs; sagt, was passiert („Löschen“, nicht „OK“). */
  aktion: string
  /** Löschen und Sperren rot (Vorgabe), sonst der blaue Hauptknopf. */
  ton?: 'negativ' | 'normal'
}
export interface Textfrage extends Rueckfrage { feld: string; hinweis?: string; maxLength?: number }

export interface OffeneFrage { frage: Rueckfrage & Partial<Textfrage>; antworte: (text: string | null) => void }

let offen: OffeneFrage | null = null
const hoerer = new Set<() => void>()
const setze = (f: OffeneFrage | null) => { offen = f; hoerer.forEach((h) => h()) }

function stelle(frage: OffeneFrage['frage']): Promise<string | null> {
  offen?.antworte(null)
  return new Promise((fertig) => {
    setze({ frage, antworte: (text) => { setze(null); fertig(text) } })
  })
}

/** Ja/Nein-Rückfrage; Abbrechen, Esc und Seitenwechsel sind „nein“. */
export const bestaetige = async (frage: Rueckfrage): Promise<boolean> => (await stelle(frage)) !== null

/** Pflichttext abfragen (z. B. Sperrgrund), getrimmt; null = abgebrochen. */
export const frageText = (frage: Textfrage): Promise<string | null> => stelle(frage)

/** Offene Rückfrage verwerfen (Seitenwechsel, Sitzungsende). */
export const verwirfRueckfrage = () => offen?.antworte(null)

export const useOffeneFrage = (): OffeneFrage | null =>
  useSyncExternalStore((h) => { hoerer.add(h); return () => { hoerer.delete(h) } }, () => offen)
