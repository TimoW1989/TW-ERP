import { useState, type FormEvent } from 'react'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { ApiError, type Ich } from '../lib/api'
import { passwortAendern } from '../lib/benutzer'
import { useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'

/** Eigenes Profil (SU3): Passwort ändern; erzwungen, solange das Startpasswort gilt. */
export function PasswortPage({ ich, onGeaendert }: { ich: Ich; onGeaendert: (ich: Ich) => void }) {
  const [werte, setWerte] = useState({ alt: '', neu: '', wiederholung: '' })
  const [felder, setFelder] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  useUngesichert(Object.values(werte).some((x) => x !== ''))
  const erzwungen = ich.benutzer.passwortWechselNoetig

  const senden = async (e: FormEvent) => {
    e.preventDefault()
    if (werte.neu !== werte.wiederholung) {
      mitFehlerfokus(() => setFelder({ wiederholung: 'Die Passwörter stimmen nicht überein.' }))
      return
    }
    try {
      const neu = await passwortAendern(werte.alt, werte.neu)
      setWerte({ alt: '', neu: '', wiederholung: '' })
      setFelder({})
      setMeldung({ ok: true, text: 'Passwort geändert.' })
      onGeaendert(neu)
    } catch (err) {
      mitFehlerfokus(() => setFelder(err instanceof ApiError ? err.fields : {}))
      setMeldung({ ok: false, text: err instanceof Error ? err.message : String(err) })
    }
  }

  const feld = (k: keyof typeof werte, label: string, auto: string) => (
    <Field id={`pw-${k}`} label={label} required error={felder[k] || null}>
      <input id={`pw-${k}`} className="tw-input" type="password" value={werte[k]} autoComplete={auto} aria-required="true"
        onChange={(e) => { setWerte({ ...werte, [k]: e.target.value }); setFelder({ ...felder, [k]: '' }) }} {...fieldAria(`pw-${k}`, felder[k] || null)} />
    </Field>
  )

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Eigenes Profil</h1>
          <p className="tw-objhead-sub"><span className="tw-mono">SU3</span> · {ich.benutzer.name} ({ich.benutzer.anmeldename})</p>
        </div>
      </header>
      <div className="tw-objbody tw-objbody-narrow">
        <Card title="Passwort ändern" id="card-passwort">
          <form className="tw-form" onSubmit={(e) => void senden(e)}>
            {erzwungen ? <MessageStrip tone="warning" title="Neues Passwort nötig">Sie haben ein Startpasswort. Bitte jetzt ein eigenes vergeben; vorher sind keine Anwendungen freigegeben.</MessageStrip> : null}
            {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'}>{meldung.text}</MessageStrip> : null}
            {feld('alt', 'Bisheriges Passwort', 'current-password')}
            {feld('neu', 'Neues Passwort', 'new-password')}
            {feld('wiederholung', 'Neues Passwort wiederholen', 'new-password')}
            <p className="tw-caption">Mindestens 12 Zeichen, gern ein Satz; nicht der Anmeldename und nicht „TW-ERP“.</p>
            <div>
              <button type="submit" className="tw-btn tw-btn-emphasized">Passwort ändern</button>
            </div>
          </form>
        </Card>
      </div>
    </div>
  )
}
