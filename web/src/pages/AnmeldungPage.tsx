import { useState, type FormEvent } from 'react'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { ApiError, type Ich, type SystemInfo } from '../lib/api'
import { anmelden, einrichten } from '../lib/benutzer'
import { umgebungswahl } from '../lib/umgebung'

const MANDANT_HINWEIS = 'Leer lassen für Ihren Standardmandanten.'
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

/**
 * Anmeldeseite: Anmeldename, Passwort, Mandant optional (sonst Standardmandant). Solange es keinen Systemverwalter gibt,
 * bietet sie die Ersteinrichtung mit dem Code aus dem Serverlog bzw. einrichtung.txt an.
 */
export function AnmeldungPage({ system, onAngemeldet }: { system: SystemInfo | null; onAngemeldet: (ich: Ich) => void }) {
  const [einrichtung, setEinrichtung] = useState(false)
  return (
    <div className="tw-login">
      <section className="tw-card tw-login-card" aria-labelledby="login-titel">
        <header className="tw-card-head">
          <h1 id="login-titel" className="tw-card-title">{einrichtung ? 'TW-ERP einrichten' : 'Anmelden'}</h1>
          {system ? <span className="tw-caption">TW-ERP {system.version}</span> : null}
        </header>
        <div className="tw-card-body">
          <Umgebungswahl system={system} />
          {einrichtung
            ? <Einrichtung mitMandant={system?.ersterMandantNoetig ?? false} onFertig={onAngemeldet} onZurueck={() => setEinrichtung(false)} />
            : <Anmeldung system={system} onAngemeldet={onAngemeldet} onEinrichten={() => setEinrichtung(true)} />}
        </div>
      </section>
    </div>
  )
}

/**
 * Produktiv | Entwicklung (docs/konzepte/installation-betrieb.md 2): nur mit eingetragener Partnerumgebung. Die andere
 * Umgebung ist ein gewöhnlicher Link auf ihre Anmeldeseite (Tastatur, Screenreader); Eingaben, Sitzung und Cookies
 * bleiben in der jeweiligen Umgebung.
 */
function Umgebungswahl({ system }: { system: SystemInfo | null }) {
  const optionen = umgebungswahl(system)
  if (!optionen) return null
  return (
    <nav className="tw-umgebungswahl" aria-label="Umgebung">
      <ul className="tw-umgebungswahl-liste">
        {optionen.map((o) => (
          <li key={o.kennung}>
            {o.adresse
              ? <a className="tw-umgebungswahl-option" href={o.adresse} aria-describedby="umgebungswahl-hinweis">{o.text}</a>
              : <span className="tw-umgebungswahl-option" aria-current="true">{o.text}</span>}
          </li>
        ))}
      </ul>
      <p id="umgebungswahl-hinweis" className="tw-caption">Wechselt zur Anmeldung der anderen Umgebung – eigene Benutzer, Passwörter und Daten.</p>
    </nav>
  )
}

function Anmeldung({ system, onAngemeldet, onEinrichten }: { system: SystemInfo | null; onAngemeldet: (ich: Ich) => void; onEinrichten: () => void }) {
  const [name, setName] = useState('')
  const [passwort, setPasswort] = useState('')
  const [mandant, setMandant] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)

  const senden = async (e: FormEvent) => {
    e.preventDefault()
    if (!name.trim() || !passwort) {
      setFehler('Anmeldename und Passwort eingeben.')
      return
    }
    setLaeuft(true)
    try {
      onAngemeldet(await anmelden(name.trim(), passwort, mandant.trim()))
    } catch (err) {
      setFehler(text(err))
      setPasswort('')
    } finally {
      setLaeuft(false)
    }
  }

  return (
    <form className="tw-form" onSubmit={(e) => void senden(e)} aria-describedby={fehler ? 'login-fehler' : undefined}>
      {fehler ? <div id="login-fehler"><MessageStrip tone="negative">{fehler}</MessageStrip></div> : null}
      {system?.anmeldung === 'gesperrt' ? (
        <MessageStrip tone="warning" title="Keine Datenbank">Ohne Datenbank ist keine Anmeldung möglich. Bitte den Betreuer der Installation fragen.</MessageStrip>
      ) : null}
      <Field id="login-name" label="Anmeldename" required>
        <input id="login-name" className="tw-input" value={name} autoComplete="username" autoCapitalize="none" spellCheck={false} autoFocus aria-required="true" onChange={(e) => setName(e.target.value)} />
      </Field>
      <Field id="login-passwort" label="Passwort" required>
        <input id="login-passwort" className="tw-input" type="password" value={passwort} autoComplete="current-password" aria-required="true" onChange={(e) => setPasswort(e.target.value)} />
      </Field>
      <Field id="login-mandant" label="Mandant" hint={MANDANT_HINWEIS}>
        <input id="login-mandant" className="tw-input tw-input-short tw-mono" value={mandant} inputMode="numeric" autoComplete="off" onChange={(e) => setMandant(e.target.value)} {...fieldAria('login-mandant', null, MANDANT_HINWEIS)} />
      </Field>
      <div className="tw-login-actions">
        <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Anmelden <span className="tw-btn-key">Enter</span></button>
        {system?.einrichtungNoetig ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onEinrichten}>Ersteinrichtung</button> : null}
      </div>
      <p className="tw-caption">Zum Ausprobieren gibt es im Demo-Mandanten 900 Benutzer je Rolle, z. B. „demo.kalkulator“ (siehe LIESMICH).</p>
    </form>
  )
}

function Einrichtung({ mitMandant, onFertig, onZurueck }: { mitMandant: boolean; onFertig: (ich: Ich) => void; onZurueck: () => void }) {
  const [werte, setWerte] = useState({ code: '', anmeldename: '', name: '', passwort: '', wiederholung: '', mandantNummer: '', mandantName: '' })
  const [felder, setFelder] = useState<Record<string, string>>({})
  const [fehler, setFehler] = useState<string | null>(null)
  const setze = (k: keyof typeof werte, v: string) => { setWerte({ ...werte, [k]: v }); setFelder({ ...felder, [k]: '' }) }

  const senden = async (e: FormEvent) => {
    e.preventDefault()
    if (werte.passwort !== werte.wiederholung) {
      setFelder({ wiederholung: 'Die Passwörter stimmen nicht überein.' })
      return
    }
    try {
      const mandant = mitMandant ? { mandantNummer: werte.mandantNummer.trim(), mandantName: werte.mandantName.trim() } : {}
      onFertig(await einrichten({ code: werte.code.trim(), anmeldename: werte.anmeldename.trim(), name: werte.name.trim(), passwort: werte.passwort, ...mandant }))
    } catch (err) {
      setFelder(err instanceof ApiError ? err.fields : {})
      setFehler(text(err))
    }
  }

  const feld = (k: keyof typeof werte, label: string, props: Record<string, string | boolean> = {}) => (
    <Field id={`ein-${k}`} label={label} required error={felder[k] || null}>
      <input id={`ein-${k}`} className="tw-input" value={werte[k]} aria-required="true" onChange={(e) => setze(k, e.target.value)} {...fieldAria(`ein-${k}`, felder[k] || null)} {...props} />
    </Field>
  )

  return (
    <form className="tw-form" onSubmit={(e) => void senden(e)}>
      <MessageStrip tone="information">
        Den achtstelligen Einrichtungscode zeigt das Serverlog beim Start; er steht auch in „einrichtung.txt“ im Programmordner.
        Sie legen damit den ersten Systemverwalter an.
      </MessageStrip>
      {fehler ? <MessageStrip tone="negative">{fehler}</MessageStrip> : null}
      {feld('code', 'Einrichtungscode', { autoComplete: 'off', spellCheck: false, autoFocus: true, className: 'tw-input tw-mono' })}
      {feld('anmeldename', 'Anmeldename', { autoComplete: 'username', autoCapitalize: 'none' })}
      {feld('name', 'Name', { autoComplete: 'name' })}
      {feld('passwort', 'Passwort', { type: 'password', autoComplete: 'new-password' })}
      {feld('wiederholung', 'Passwort wiederholen', { type: 'password', autoComplete: 'new-password' })}
      <p className="tw-caption">Mindestens 12 Zeichen; nicht der Anmeldename und nicht „TW-ERP“.</p>
      {/* Leere Datenbank ohne Demomandant: die Einrichtung legt den ersten Mandanten mit an. */}
      {mitMandant ? feld('mandantNummer', 'Erster Mandant: Nummer', { autoComplete: 'off', className: 'tw-input tw-mono' }) : null}
      {mitMandant ? feld('mandantName', 'Erster Mandant: Name', { autoComplete: 'organization' }) : null}
      <div className="tw-login-actions">
        <button type="submit" className="tw-btn tw-btn-emphasized">Einrichten</button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onZurueck}>Zur Anmeldung</button>
      </div>
    </form>
  )
}
