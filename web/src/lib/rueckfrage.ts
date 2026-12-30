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
export interface Textfrage extends Rueckfrage { feld: string; hinweis?: string; maxLength?: number
  /** Zifferntastatur am Tablet. */
  zahl?: boolean
  /** Was an der Eingabe falsch ist; null = sie gilt. */
  pruefe?: (text: string) => string | null }
/** Vorbelegte Auswahl unter dem Textfeld: So sieht der Anwender einen Vorschlag des Programms, bevor er gilt, und kann ihn ändern. */
export interface Auswahlfrage { feld: string; wert: string; leer?: string; eintraege: readonly { wert: string; text: string }[]; hinweis?: string }

export interface OffeneFrage { frage: Rueckfrage & Partial<Textfrage> & { auswahl?: Auswahlfrage }; antworte: (text: string | null, wahl?: string) => void }

let offen: OffeneFrage | null = null
const hoerer = new Set<() => void>()
const setze = (f: OffeneFrage | null) => { offen = f; hoerer.forEach((h) => h()) }

function stelle(frage: OffeneFrage['frage']): Promise<{ text: string; wahl: string } | null> {
  offen?.antworte(null)
  return new Promise((fertig) => {
    setze({ frage, antworte: (text, wahl = '') => { setze(null); fertig(text === null ? null : { text, wahl }) } })
  })
}

/** Ja/Nein-Rückfrage; Abbrechen, Esc und Seitenwechsel sind „nein“. */
export const bestaetige = async (frage: Rueckfrage): Promise<boolean> => (await stelle(frage)) !== null

/** Pflichttext abfragen (z. B. Sperrgrund), getrimmt; null = abgebrochen. */
export const frageText = async (frage: Textfrage): Promise<string | null> => (await stelle(frage))?.text ?? null

/** Pflichttext und eine vorbelegte Auswahl in einem Schritt; null = abgebrochen. */
export const frageTextMitAuswahl = (frage: Textfrage & { auswahl: Auswahlfrage }): Promise<{ text: string; wahl: string } | null> => stelle(frage)

/** Offene Rückfrage verwerfen (Seitenwechsel, Sitzungsende). */
export const verwirfRueckfrage = () => offen?.antworte(null)

export const useOffeneFrage = (): OffeneFrage | null =>
  useSyncExternalStore((h) => { hoerer.add(h); return () => { hoerer.delete(h) } }, () => offen)
