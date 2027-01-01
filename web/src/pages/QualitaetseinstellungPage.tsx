import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { GRUNDART, type Grundart } from '../lib/fertigung'
import { mitFehlerfokus } from '../lib/fokus'
import { aendereQualitaetseinstellung, EINSTELLEN, fehlerschluessel, getFehlerarten, getQualitaetseinstellung, pflegeFehlerart, type Fehlerart, type Qualitaetseinstellung } from '../lib/qualitaet'
import { useUngesichert } from '../lib/ungesichert'

const ARTEN = (Object.keys(GRUNDART) as Grundart[]).map((wert) => ({ wert, text: GRUNDART[wert] }))
const meldetext = (e: unknown) => (e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e))

/** Qualität einstellen (OQM1): Regeln und der Fehlerkatalog. Aus ihm kommen die Gründe zum Antippen in der Rückmeldung und hier. */
export function QualitaetseinstellungPage() {
  const pflegen = useDarf()(EINSTELLEN)
  const [alt, setAlt] = useState<Qualitaetseinstellung | null>(null)
  const [form, setForm] = useState({ alleinFreigeben: false, fristTage: '', wirksamkeitTage: '' })
  const [arten, setArten] = useState<readonly Fehlerart[]>([])
  const [texte, setTexte] = useState<Readonly<Record<string, string>>>({})
  const [neu, setNeu] = useState<{ art: Grundart; text: string }>({ art: 'Ausschuss', text: '' })
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const uebernimm = (e: Qualitaetseinstellung) => { setAlt(e); setForm({ alleinFreigeben: e.alleinFreigeben, fristTage: String(e.fristTage), wirksamkeitTage: String(e.wirksamkeitTage) }); setFehler({}) }
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getQualitaetseinstellung(ctrl.signal), getFehlerarten(ctrl.signal)]).then(([e, f]) => { uebernimm(e); setArten(f) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const geaendert = alt !== null && (form.alleinFreigeben !== alt.alleinFreigeben || form.fristTage !== String(alt.fristTage) || form.wirksamkeitTage !== String(alt.wirksamkeitTage))
  useUngesichert(geaendert || Object.keys(texte).length > 0 || neu.text.trim() !== '')
  const tue = async (was: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try { await was() } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: meldetext(e) })
    }
    setLaeuft(false)
  }
  const tage = (text: string) => (/^\d{1,4}$/.test(text.trim()) ? Number(text) : null)
  const sichern = () => tue(async () => {
    if (!alt) return
    uebernimm(await aendereQualitaetseinstellung({ version: alt.version, alleinFreigeben: form.alleinFreigeben, fristTage: tage(form.fristTage), wirksamkeitTage: tage(form.wirksamkeitTage) }))
    setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.' })
  })
  const pflege = (f: Fehlerart, titel: string) => tue(async () => {
    setArten(await pflegeFehlerart(f))
    setTexte((t) => Object.fromEntries(Object.entries(t).filter(([k]) => k !== f.schluessel)))
    setMeldung({ tone: 'positive', title: titel })
  })
  const legeAn = () => tue(async () => {
    const text = neu.text.trim()
    if (!text) return
    setArten(await pflegeFehlerart({ schluessel: fehlerschluessel(text, arten), version: 0, art: neu.art, bezeichnung: text, gesperrt: false, mitBefund: neu.art !== 'Stoerung' }))
    setNeu((x) => ({ ...x, text: '' }))
    setMeldung({ tone: 'positive', title: `„${text}“ steht jetzt zur Wahl.` })
  })
  const tagefeld = (name: 'fristTage' | 'wirksamkeitTage', label: string, hint: string) => (
    <Field id={`oqm-${name}`} label={label} number short unit="Tage" error={fehler[name]} hint={hint}>
      <input id={`oqm-${name}`} className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={4} readOnly={!pflegen} value={form[name]} onChange={(e) => { const w = e.target.value; setForm((f) => ({ ...f, [name]: w })); setFehler({}) }} {...fieldAria(`oqm-${name}`, fehler[name], 'hint')} />
    </Field>
  )
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Qualität einstellen</h1>
          <p className="tw-objhead-sub">Fristen, Freigabe und der Fehlerkatalog für Rückmeldung und Befund</p>
        </div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        <Card title="Regeln" id="card-oqm-regeln" actions={pflegen ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft} onClick={() => void sichern()}>Sichern</button> : undefined}>
          <div className="tw-form">
            <div className="tw-form-grid">
              {tagefeld('fristTage', 'Antwort auf eine Reklamation in', 'Vorschlag beim Erfassen, dort änderbar')}
              {tagefeld('wirksamkeitTage', 'Wirkung einer Maßnahme prüfen nach', 'Ab der Frist gerechnet, als Vorschlag')}
            </div>
            <label className="tw-check"><input type="checkbox" disabled={!pflegen} checked={form.alleinFreigeben} onChange={(e) => { const w = e.target.checked; setForm((f) => ({ ...f, alleinFreigeben: w })) }} />Sonderfreigabe darf eine Person allein erteilen</label>
            <p className="tw-caption tw-card-note">Ohne Haken gibt eine zweite Person frei. Im kleinen Betrieb kann es eine sein; am Befund steht dann „ohne zweite Person“.</p>
          </div>
        </Card>
        <Card title="Fehlerkatalog" id="card-oqm-katalog">
          <p className="tw-caption tw-card-note">Diese Gründe stehen am Gerät zum Antippen. Gesperrte bleiben in alten Meldungen stehen, zur Wahl sind sie nicht mehr.</p>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-form" aria-labelledby="card-oqm-katalog">
              <thead><tr><th scope="col">Wofür</th><th scope="col">Grund</th><th scope="col">Legt Befund an</th><th scope="col">Stand</th>{pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
              <tbody>
                {ARTEN.flatMap(({ wert, text }) => arten.filter((g) => g.art === wert).map((g) => {
                  const name = texte[g.schluessel] ?? g.bezeichnung
                  return (
                    <tr key={g.schluessel}>
                      <td>{text}</td>
                      <td>{pflegen ? <input className="tw-input-cell" aria-label={`Bezeichnung ${g.bezeichnung}`} autoComplete="off" maxLength={100} value={name} onChange={(e) => { const w = e.target.value; setTexte((t) => (w === g.bezeichnung ? Object.fromEntries(Object.entries(t).filter(([k]) => k !== g.schluessel)) : { ...t, [g.schluessel]: w })) }} /> : g.bezeichnung}</td>
                      <td><input type="checkbox" aria-label={`${g.bezeichnung} legt einen Befund an`} disabled={!pflegen || laeuft} checked={g.mitBefund} onChange={() => void pflege({ ...g, mitBefund: !g.mitBefund }, g.mitBefund ? `„${g.bezeichnung}“ legt keinen Befund mehr an.` : `„${g.bezeichnung}“ legt jetzt einen Befund an.`)} /></td>
                      <td>{g.gesperrt ? 'gesperrt' : 'zur Wahl'}</td>
                      {pflegen ? <td className="tw-end tw-nowrap">{name === g.bezeichnung ? null : <button type="button" className="tw-btn" disabled={laeuft || !name.trim()} aria-label={`${g.bezeichnung} umbenennen`} onClick={() => void pflege({ ...g, bezeichnung: name.trim() }, 'Umbenannt.')}>Umbenennen</button>}<button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`${g.bezeichnung} ${g.gesperrt ? 'entsperren' : 'sperren'}`} onClick={() => void pflege({ ...g, gesperrt: !g.gesperrt }, g.gesperrt ? 'Der Grund steht wieder zur Wahl.' : 'Der Grund ist gesperrt.')}>{g.gesperrt ? 'Entsperren' : 'Sperren'}</button></td> : null}
                    </tr>
                  )
                }))}
              </tbody>
            </table>
          </div>
          {pflegen ? (
            <form className="tw-form-row tw-card-note" aria-label="Grund hinzufügen" noValidate onSubmit={(e) => { e.preventDefault(); void legeAn() }}>
              <div className="tw-field"><label htmlFor="oqm-art" className="tw-label">Wofür</label><div className="tw-control tw-control-select"><Auswahlliste id="oqm-art" eintraege={ARTEN} value={neu.art} onChange={(e) => { const art = e.target.value as Grundart; setNeu((x) => ({ ...x, art })) }} /></div></div>
              <div className="tw-field"><label htmlFor="oqm-text" className="tw-label">Neuer Grund</label><div className="tw-control"><input id="oqm-text" className="tw-input" autoComplete="off" maxLength={100} value={neu.text} onChange={(e) => { const text = e.target.value; setNeu((x) => ({ ...x, text })) }} /></div></div>
              <button type="submit" className="tw-btn" disabled={laeuft || !neu.text.trim()}>Hinzufügen</button>
            </form>
          ) : null}
        </Card>
      </div>
    </div>
  )
}
