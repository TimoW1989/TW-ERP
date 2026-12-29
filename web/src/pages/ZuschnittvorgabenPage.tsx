import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import {
  getZuschnittvorgaben, getZuschnittvorgabenAenderungen, updateZuschnittvorgaben, vorgabenAus, vorgabenformular, VORGABENFELDER, VORGABENNAMEN, type Vorgabenfeld, type Vorgabenformular, type Vorgabenstand,
} from '../lib/zuschnittvorgaben'

const LEER: Vorgabenformular = { ...(Object.fromEntries(VORGABENFELDER.map((k) => [k, ''])) as Record<Vorgabenfeld, string>), fest: false, drehen: true }

/** Zuschnittvorgaben (OMB2): womit der Verschnittplan (KA31) rechnet, solange dort nichts anderes steht. Gelten für den Mandanten. */
export function ZuschnittvorgabenPage() {
  const [stand, setStand] = useState<Vorgabenstand | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Vorgabenformular>(() => LEER)
  useUngesichert(geaendert)
  const [fehler, setFehler] = useState<Partial<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const zeige = useCallback((x: Vorgabenstand) => { setStand(x); laden(vorgabenformular(x.vorgaben)); setFehler({}) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getZuschnittvorgaben(ctrl.signal).then(zeige, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Vorgaben nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [zeige])

  const sichern = async () => {
    if (!stand || !geaendert || laeuft) return
    const { eingabe, fehler: eigene } = vorgabenAus(form)
    setFehler(eigene)
    if (Object.keys(eigene).length > 0) return
    setLaeuft(true)
    try {
      zeige(await updateZuschnittvorgaben(eingabe, stand.version))
      setMeldung({ tone: 'positive', title: 'Zuschnittvorgaben gesichert.', text: 'Der Verschnittplan rechnet ab jetzt damit.' })
    } catch (e) {
      if (e instanceof ApiError) setFehler({ ...e.fields })
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Nicht gesichert: Konflikt.' : 'Nicht gesichert.', text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? 'Bitte die markierten Felder prüfen.' : fehlertext(e) })
    } finally { setLaeuft(false) }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !document.querySelector('dialog[open]')) { e.preventDefault(); void sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const feld = (name: Vorgabenfeld, label: string, hint?: string, required = true) => (
    <Field id={`zv-${name}`} label={label} unit="mm" number required={required} error={fehler[name]} hint={hint}>
      <input id={`zv-${name}`} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={12} aria-required={required || undefined} value={form[name]} onChange={(e) => { const wert = e.target.value; setForm((alt) => ({ ...alt, [name]: wert })) }} {...fieldAria(`zv-${name}`, fehler[name], hint)} />
    </Field>
  )
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Zuschnittvorgaben</h1>
          <p className="tw-objhead-sub">Womit der <a className="tw-link" href="#/verschnittplan">Verschnittplan</a> rechnet, solange dort nichts anderes steht</p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <form className="tw-form" aria-label="Zuschnittvorgaben" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
          <Card title="Schnittfuge" id="card-zv-fuge">
            <div className="tw-vs-inhalt"><div className="tw-form-grid">
              {feld('fugeMm', 'Fuge')}
              {feld('fugeGrenzdickeMm', 'bis Plattendicke', 'einschließlich')}
              {feld('fugeDickMm', 'Fuge darüber')}
              {form.fest ? feld('festeFugeMm', 'Feste Fuge') : null}
            </div>
            <label className="tw-check"><input type="checkbox" checked={form.fest} onChange={(e) => { const angehakt = e.target.checked; setForm((alt) => ({ ...alt, fest: angehakt })) }} />Immer feste Fuge, unabhängig von der Dicke</label></div>
          </Card>
          <Card title="Platte und Rest" id="card-zv-platte">
            <div className="tw-vs-inhalt"><div className="tw-form-grid">
              {feld('restKurzMm', 'Mindestrest, kurze Seite')}
              {feld('restLangMm', 'Mindestrest, lange Seite', 'Kleinere Reste zählen als Abfall')}
              {feld('besaeumrandMm', 'Besäumrand Lagerplatten', 'Je Seite; 0 = die Platten haben saubere Kanten')}
              {feld('pressrandMm', 'Besäumrand Pressplatten', 'Je Seite; gilt, solange an der Pressform nichts steht')}
              {feld('klemmrandMm', 'Klemmrand der Säge', 'Platz für den Spanner bei jedem Schnitt; gilt ohne Säge oder wenn an ihr nichts steht (CR02)')}
            </div>
            <label className="tw-check"><input type="checkbox" checked={form.drehen} onChange={(e) => { const angehakt = e.target.checked; setForm((alt) => ({ ...alt, drehen: angehakt })) }} />Zuschnitte dürfen gedreht werden</label></div>
          </Card>
          <Card title="Zugaben" id="card-zv-zugaben">
            <div className="tw-vs-inhalt"><div className="tw-form-grid">
              {feld('hobelzugabeMm', 'Hobeln, Mindestzugabe gesamt', 'Für beide Seiten zusammen')}
              {feld('aufmassMm', 'Aufmaß je Seite', 'Länge und Breite von Fertigteilen; leer = im Plan eingeben', false)}
              {feld('teileabstandMm', 'Abstand zwischen Teilen', 'Mehrere Fertigteile je Zuschnitt; leer = im Plan eingeben', false)}
            </div></div>
          </Card>
        </form>
        <Aenderungen laden={getZuschnittvorgabenAenderungen} stand={String(stand?.version ?? 0)} namen={VORGABENNAMEN} />
      </div>
    </div>
  )
}
