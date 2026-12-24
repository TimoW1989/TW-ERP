import { useState } from 'react'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { useDarf } from '../lib/berechtigungen'
import type { Route } from '../lib/router'

/** Einstieg „Arbeitsplatz ändern“ (CR02; ohne Änderungsrecht „anzeigen“) wie in klassischen ERP-Oberflächen: Nummer eingeben, Enter öffnet den Arbeitsplatz. */
export function ArbeitsplatzEinstiegPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const aendern = useDarf()('ressourcen.arbeitsplatz.aendern')
  const [nummer, setNummer] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)

  const weiter = () => {
    const n = nummer.trim()
    if (!n) {
      setFehler('Die Arbeitsplatznummer fehlt.')
      return
    }
    onOpen({ page: 'arbeitsplatz', nummer: n })
  }

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{aendern ? 'Arbeitsplatz ändern: Einstieg' : 'Arbeitsplatz anzeigen: Einstieg'}</h1>
          <p className="tw-objhead-sub">
            <span className="tw-mono">CR02</span> · Tipp: „/nCR02 3101“ öffnet den Arbeitsplatz direkt
          </p>
        </div>
      </header>
      <div className="tw-objbody tw-objbody-narrow">
        <Card title="Arbeitsplatz" id="card-einstieg">
          <form className="tw-form-row" onSubmit={(e) => { e.preventDefault(); weiter() }}>
            <Field id="einstieg-nummer" label="Nummer" required error={fehler}>
              <input id="einstieg-nummer" className="tw-input tw-mono" value={nummer} autoComplete="off" autoFocus aria-required="true" onChange={(e) => { setNummer(e.target.value); setFehler(null) }} {...fieldAria('einstieg-nummer', fehler)} />
            </Field>
            <button type="submit" className="tw-btn tw-btn-emphasized">Weiter <span className="tw-btn-key" aria-hidden="true">Enter</span></button>
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'arbeitsplaetze' })}>Liste anzeigen</button>
          </form>
        </Card>
      </div>
    </div>
  )
}
