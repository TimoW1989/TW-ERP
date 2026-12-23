import { useState } from 'react'
import { useOffeneFrage, type OffeneFrage } from '../lib/rueckfrage'
import { Dialog } from './Dialog'
import { Field, fieldAria } from './Field'
import { MessageStrip } from './MessageStrip'

/** Zeigt die Rückfrage aus lib/rueckfrage (bestaetige, frageText); steht einmal in App.tsx. */
export function RueckfrageDialog() {
  const offen = useOffeneFrage()
  return offen ? <Inhalt key={offen.frage.titel} {...offen} /> : null
}

function Inhalt({ frage, antworte }: OffeneFrage) {
  const [text, setText] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const ausfuehren = () => {
    if (frage.feld && !text.trim()) {
      setFehler(`${frage.feld} fehlt.`)
      document.getElementById('rueckfrage-feld')?.focus()
      return
    }
    antworte(text.trim())
  }
  const knopf = `tw-btn ${frage.ton === 'normal' ? 'tw-btn-emphasized' : 'tw-btn-negative'}`
  return (
    <Dialog id="rueckfrage" titel={frage.titel} text={frage.text} onAbbruch={() => antworte(null)}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); ausfuehren() }}>
        {frage.warnung ? <MessageStrip tone="warning" title={frage.warnung.titel}>{frage.warnung.zeilen.join(' ')}</MessageStrip> : null}
        {frage.link ? <p><a className="tw-link" href={frage.link.href} onClick={() => antworte(null)}>{frage.link.text}</a></p> : null}
        {frage.liste ? (
          <div className="tw-frage-liste" role="group" aria-label={frage.liste.titel} tabIndex={0}>
            <p className="tw-label">{frage.liste.titel}</p>
            <ul>{frage.liste.zeilen.map((z) => <li key={z}>{z}</li>)}</ul>
          </div>
        ) : null}
        {frage.feld ? (
          <Field id="rueckfrage-feld" label={frage.feld} required error={fehler} hint={frage.hinweis}>
            <input id="rueckfrage-feld" className="tw-input" value={text} maxLength={frage.maxLength ?? 200} autoComplete="off" data-startfokus aria-required="true"
              onChange={(e) => { setText(e.target.value); setFehler(null) }} {...fieldAria('rueckfrage-feld', fehler, frage.hinweis)} />
          </Field>
        ) : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" data-startfokus={frage.feld ? undefined : true} onClick={() => antworte(null)}>Abbrechen</button>
          <button type="submit" className={knopf}>{frage.aktion}</button>
        </div>
      </form>
    </Dialog>
  )
}
