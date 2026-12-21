import { useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip } from '../components/MessageStrip'
import { ApiError, type Ich, type SystemInfo } from '../lib/api'
import { anmelden, einrichten } from '../lib/benutzer'
import { umgebungsbezeichnung, umgebungswahl, type Umgebungsbezeichnung } from '../lib/umgebung'

const MANDANT_HINWEIS = 'Leer lassen für Ihren Standardmandanten.'
const MANDANT_HINWEIS_DEV = `${MANDANT_HINWEIS} Demomandant: 900.`
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

/**
 * Anmeldeseite: Anmeldename, Passwort, Mandant optional (sonst Standardmandant). Solange es keinen Systemverwalter gibt,
 * bietet sie die Ersteinrichtung mit dem Code aus dem Serverlog bzw. einrichtung.txt an. Verwechslungsschutz Prod/Dev:
 * Umgebungs-Badge im Kartenkopf, in Dev Kartenkante in der Warnfarbe, Umgebung im Fehlertext.
 */
export function AnmeldungPage({ system, onAngemeldet }: { system: SystemInfo | null; onAngemeldet: (ich: Ich) => void }) {
  const [einrichtung, setEinrichtung] = useState(false)
  const umgebung = umgebungsbezeichnung(system)
  const dev = umgebung?.kennung === 'dev'
  return (
    <div className="tw-login">
      <section className={`tw-card tw-login-card${dev ? ' tw-login-card-dev' : ''}`} aria-labelledby="login-titel">
        <header className="tw-card-head">
          <h1 id="login-titel" className="tw-card-title">{einrichtung ? 'TW-ERP einrichten' : 'Anmelden'}</h1>
          {umgebung ? (
            <span className={`tw-login-badge tw-login-badge-${umgebung.kennung}`}>
              <span className="tw-visually-hidden">Umgebung: </span>{umgebung.text}
            </span>
          ) : null}
        </header>
        <div className="tw-card-body">
          <Umgebungswahl system={system} />
          {einrichtung
            ? <Einrichtung mitMandant={system?.ersterMandantNoetig ?? false} onFertig={onAngemeldet} onZurueck={() => setEinrichtung(false)} />
            : <Anmeldung system={system} umgebung={umgebung} onAngemeldet={onAngemeldet} onEinrichten={() => setEinrichtung(true)} />}
        </div>
        <footer className="tw-login-foot">
          {/* Demobenutzer nur in Dev; in Prod und ohne Umgebung der Weg für vergessene Zugänge. */}
          {einrichtung ? null : dev
            ? <span className="tw-caption">Demobenutzer je Rolle, z. B. <span className="tw-mono">demo.kalkulator</span></span>
            : <span className="tw-caption">Zugang vergessen? Systemverwalter fragen.</span>}
          {system ? <span className="tw-caption tw-login-version">Version {system.version}</span> : null}
        </footer>
      </section>
    </div>
  )
}

/**
 * Produktiv | Entwicklung (docs/konzepte/installation-betrieb.md 2): nur mit eingetragener Partnerumgebung. Die andere
 * Umgebung ist ein gewöhnlicher Link auf ihre Anmeldeseite (Tastatur, Screenreader); Eingaben, Sitzung und Cookies
 * bleiben in der jeweiligen Umgebung. Die aktuelle ist „gewählt“ (hell mit Haken), nicht im Blau des Hauptknopfs.
 */
function Umgebungswahl({ system }: { system: SystemInfo | null }) {
  const optionen = umgebungswahl(system)
  if (!optionen) return null
  return (
    <nav className="tw-umgebungswahl" aria-labelledby="umgebungswahl-titel">
      <span id="umgebungswahl-titel" className="tw-label">Umgebung</span>
      <ul className="tw-umgebungswahl-liste">
        {optionen.map((o) => (
          <li key={o.kennung}>
            {o.adresse
              ? <a className="tw-umgebungswahl-option" href={o.adresse} aria-describedby="umgebungswahl-hinweis">{o.text}</a>
              : <span className={`tw-umgebungswahl-option tw-umgebungswahl-option-${o.kennung}`} aria-current="page">{o.text}</span>}
          </li>
        ))}
      </ul>
      <p id="umgebungswahl-hinweis" className="tw-caption">Jede Umgebung hat eigene Benutzer, Passwörter und Daten.</p>
    </nav>
  )
}

/** Fehlertext der Anmeldung: Server-Meldung (gleich für falschen Namen und falsches Passwort) plus Umgebung. */
function anmeldefehler(err: unknown, umgebung: Umgebungsbezeichnung | null): string {
  if (!(err instanceof ApiError) || err.status !== 401) return text(err)
  const wo = umgebung ? ` Anmeldedaten gelten nur in der Umgebung ${umgebung.text}.` : ''
  return `${err.message} Passwort neu eingeben.${wo}`
}

function Anmeldung({ system, umgebung, onAngemeldet, onEinrichten }: {
  system: SystemInfo | null
  umgebung: Umgebungsbezeichnung | null
  onAngemeldet: (ich: Ich) => void
  onEinrichten: () => void
}) {
  const [name, setName] = useState('')
  const [passwort, setPasswort] = useState('')
  const [mandant, setMandant] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [zeigen, setZeigen] = useState(false)
  const [feststell, setFeststell] = useState(false)
  // Doppeltes Absenden (Enter + Klick) vor dem nächsten Rendern abfangen.
  const sendet = useRef(false)
  const nameRef = useRef<HTMLInputElement>(null)
  const passwortRef = useRef<HTMLInputElement>(null)
  const mandantHinweis = umgebung?.kennung === 'dev' ? MANDANT_HINWEIS_DEV : MANDANT_HINWEIS

  const senden = async (e: FormEvent) => {
    e.preventDefault()
    if (sendet.current) return
    if (!name.trim() || !passwort) {
      setFehler('Anmeldename und Passwort eingeben.')
      const leer = name.trim() ? passwortRef : nameRef
      leer.current?.focus()
      return
    }
    sendet.current = true
    setLaeuft(true)
    setZeigen(false)
    try {
      onAngemeldet(await anmelden(name.trim(), passwort, mandant.trim()))
    } catch (err) {
      setFehler(anmeldefehler(err, umgebung))
      setPasswort('')
      passwortRef.current?.focus()
    } finally {
      sendet.current = false
      setLaeuft(false)
    }
  }

  const pruefeFeststell = (e: KeyboardEvent<HTMLInputElement>) => setFeststell(e.getModifierState('CapsLock'))

  return (
    <form className="tw-form" onSubmit={(e) => void senden(e)} aria-describedby={fehler ? 'login-fehler' : undefined} aria-busy={laeuft || undefined}>
      {fehler ? <div id="login-fehler"><MessageStrip tone="negative">{fehler}</MessageStrip></div> : null}
      {system?.anmeldung === 'gesperrt' ? (
        <MessageStrip tone="warning" title="Keine Datenbank">Ohne Datenbank ist keine Anmeldung möglich. Bitte den Betreuer der Installation fragen.</MessageStrip>
      ) : null}
      <Field id="login-name" label="Anmeldename" required>
        <input ref={nameRef} id="login-name" className="tw-input" value={name} autoComplete="username" autoCapitalize="none" spellCheck={false} autoFocus aria-required="true" onChange={(e) => setName(e.target.value)} />
      </Field>
      <Field
        id="login-passwort"
        label="Passwort"
        required
        extra={
          // Live-Bereich steht immer im DOM, damit der Hinweis angesagt wird; leer ausgeblendet.
          <p id="login-passwort-feststell" className="tw-feststell" role="status">
            {feststell ? <><span className="tw-feststell-symbol" aria-hidden="true">⇪</span>Feststelltaste ist an.</> : null}
          </p>
        }
      >
        <input
          ref={passwortRef}
          id="login-passwort"
          className="tw-input"
          type={zeigen ? 'text' : 'password'}
          value={passwort}
          autoComplete="current-password"
          autoCapitalize="none"
          spellCheck={false}
          aria-required="true"
          aria-describedby={feststell ? 'login-passwort-feststell' : undefined}
          onChange={(e) => setPasswort(e.target.value)}
          onKeyDown={pruefeFeststell}
          onKeyUp={pruefeFeststell}
          onBlur={() => setFeststell(false)}
        />
        <button type="button" className="tw-control-toggle" aria-pressed={zeigen} aria-controls="login-passwort" onClick={() => setZeigen(!zeigen)}>
          {zeigen ? 'Verbergen' : 'Anzeigen'}
        </button>
      </Field>
      <Field id="login-mandant" label="Mandant" hint={mandantHinweis} short>
        <input id="login-mandant" className="tw-input tw-mono" value={mandant} inputMode="numeric" maxLength={10} autoComplete="off" onChange={(e) => setMandant(e.target.value)} {...fieldAria('login-mandant', null, mandantHinweis)} />
      </Field>
      <div className="tw-login-actions">
        <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>
          {laeuft ? 'Anmelden …' : <>Anmelden <span className="tw-btn-key" aria-hidden="true">Enter</span></>}
        </button>
        {system?.einrichtungNoetig ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onEinrichten}>Ersteinrichtung</button> : null}
      </div>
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
