import { useState } from 'react'
import { aenderungstext, fordereNachkalkulation, type Anfragemappe, type Position, type Zustaendiger } from '../../lib/anfragen'
import { ApiError, fehlertext } from '../../lib/api'
import { mitFehlerfokus } from '../../lib/fokus'
import { Auswahlliste } from '../Auswahlliste'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

/**
 * „Nachkalkulieren lassen?“ nach dem Sichern geänderter Angaben: Bearbeiter und Frist sind vorgeschlagen, Enter genügt. „Später“ ändert nichts, der Befehl steht
 * weiter an der Position.
 */
export function Nachkalkulationsdialog({ mappe, positionen, personen, onFertig, onAbbruch }: {
  mappe: Anfragemappe
  /** Nur Positionen, deren Nachkalkulation der Server anbietet. */
  positionen: readonly Position[]
  personen: readonly Zustaendiger[]
  onFertig: (a: Anfragemappe) => void
  onAbbruch: () => void
}) {
  const vorschlaege = positionen.map((p) => p.nachkalkulation?.vorschlag ?? null)
  const namen = [...new Set(vorschlaege.map((v) => v?.bearbeiter ?? null))]
  const [bearbeiter, setBearbeiter] = useState('')
  const [bis, setBis] = useState(vorschlaege[0]?.bis ?? '')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sende = async () => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      onFertig(await fordereNachkalkulation(mappe.id, positionen, { bearbeiter: bearbeiter || null, bis: bis || null }))
    } catch (e) {
      mitFehlerfokus(() => setFehler(e instanceof ApiError ? e.fields : {}))
      setMeldung(fehlertext(e))
      setLaeuft(false)
    }
  }
  const bisher = namen.length > 1 ? 'Wie bisher je Position' : namen[0] ? `${namen[0]} (bisher)` : 'Noch niemand'
  return (
    <Dialog id="an-nachkalkulation" formular titel="Nachkalkulieren lassen?" text="Der freigegebene Preis gilt weiter, bis die neue Fassung frei ist. Dann bekommen Sie eine Aufgabe." onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
        {meldung ? <MessageStrip tone="negative" title="Nicht angefragt.">{meldung}</MessageStrip> : null}
        <ul className="tw-nk-liste" aria-label="Geänderte Angaben">
          {positionen.map((p) => <li key={p.id}><strong>{`Position ${p.position}: `}</strong>{aenderungstext(p.nachkalkulation?.aenderungen ?? [])}</li>)}
        </ul>
        <div className="tw-form-grid">
          <Field id="nk-bearbeiter" label="Bearbeiter" error={fehler.bearbeiter}>
            <Auswahlliste id="nk-bearbeiter" leer={bisher} value={bearbeiter} onChange={(e) => setBearbeiter(e.target.value)} eintraege={personen.filter((p) => p.kalkulation).map((p) => ({ wert: p.id, text: p.name }))} />
          </Field>
          <Field id="nk-bis" label="Bis" error={fehler.bis}>
            <input id="nk-bis" className="tw-input" type="date" value={bis} onChange={(e) => setBis(e.target.value)} {...fieldAria('nk-bis', fehler.bis)} />
          </Field>
        </div>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Später</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" data-startfokus disabled={laeuft}>Nachkalkulieren lassen</button>
        </div>
      </form>
    </Dialog>
  )
}
