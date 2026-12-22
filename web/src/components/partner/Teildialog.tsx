import { useState, type ReactNode } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { mitFehlerfokus } from '../../lib/fokus'
import type { Feldfehler, Partner } from '../../lib/partner'
import { Dialog } from '../Dialog'
import { MessageStrip } from '../MessageStrip'

/** Eingabedialog für einen Teil des Partners (Adresse, Ansprechpartner, Vorgabe, Sperre): sichert sofort und für sich, Fehler am Feld. */
export function Teildialog({ id, titel, text, aktion = 'Sichern', negativ = false, onSichern, onFertig, onAbbruch, children }: {
  id: string
  titel: string
  text?: string
  aktion?: string
  negativ?: boolean
  onSichern: () => Promise<Partner>
  onFertig: (p: Partner) => void
  onAbbruch: () => void
  children: (fehler: Feldfehler) => ReactNode
}) {
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sichern = async () => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      onFertig(await onSichern())
    } catch (e) {
      setLaeuft(false)
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung(fehlertext(e))
    }
  }
  return (
    <Dialog id={id} formular titel={titel} text={text} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht gesichert.">{meldung}</MessageStrip> : null}
        {children(fehler)}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className={`tw-btn ${negativ ? 'tw-btn-negative' : 'tw-btn-emphasized'}`} disabled={laeuft}>{aktion}</button>
        </div>
      </form>
    </Dialog>
  )
}
