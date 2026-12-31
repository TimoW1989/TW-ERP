import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Uebergangshinweis } from '../components/fertigung/Uebergangshinweis'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { aendereEinstellung, getEinstellung, getGruende, GRUNDART, pflegeGrund, type Einstellung, type Grund, type Grundart, type Gruppenzeile } from '../lib/fertigung'
import { useUngesichert } from '../lib/ungesichert'

const ARTEN = (Object.keys(GRUNDART) as Grundart[]).map((wert) => ({ wert, text: GRUNDART[wert] }))
const meldetext = (e: unknown) => (e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e))
/** „Späne in der Bohrung“ → „SPAENE_IN_DER_BOHRUNG“. */
const schluesselAus = (text: string) => text.toUpperCase().replace(/Ä/g, 'AE').replace(/Ö/g, 'OE').replace(/Ü/g, 'UE').replace(/ß|ẞ/g, 'SS').replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 36)

/** Fertigung einstellen (OCO1): wie je Arbeitsplatzgruppe gemeldet wird und welche Gründe zur Wahl stehen. */
export function FertigungseinstellungPage() {
  const pflegen = useDarf()('fertigung.einstellung.aendern')
  const [alt, setAlt] = useState<Einstellung | null>(null)
  const [gruppen, setGruppen] = useState<Gruppenzeile[]>([])
  const [ohneCharge, setOhneCharge] = useState('')
  const [gruende, setGruende] = useState<Grund[]>([])
  const [texte, setTexte] = useState<Readonly<Record<string, string>>>({})
  const [neu, setNeu] = useState<{ art: Grundart; text: string }>({ art: 'Ausschuss', text: '' })
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getEinstellung(ctrl.signal), getGruende(ctrl.signal)]).then(([e, g]) => { setAlt(e); setGruppen(e.gruppen); setOhneCharge(e.ohneChargeBis ?? ''); setGruende(g) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const geaendert = alt !== null && (JSON.stringify(gruppen) !== JSON.stringify(alt.gruppen) || ohneCharge !== (alt.ohneChargeBis ?? ''))
  useUngesichert(geaendert || Object.keys(texte).length > 0 || neu.text.trim() !== '')
  const tue = async (was: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    try { await was() } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: meldetext(e) }) }
    setLaeuft(false)
  }
  const sichern = () => tue(async () => {
    if (!alt) return
    const e = await aendereEinstellung({ version: alt.version, nurFertig: gruppen.filter((g) => g.nurFertig).map((g) => g.gruppe), mitPerson: gruppen.filter((g) => g.mitPerson).map((g) => g.gruppe), ohneChargeBis: ohneCharge || null })
    setAlt(e)
    setGruppen(e.gruppen)
    setOhneCharge(e.ohneChargeBis ?? '')
    setMeldung({ tone: 'positive', title: 'Einstellungen gesichert.' })
  })
  const pflege = (g: Grund, titel: string) => tue(async () => {
    setGruende(await pflegeGrund(g))
    setTexte((t) => Object.fromEntries(Object.entries(t).filter(([k]) => k !== g.schluessel)))
    setMeldung({ tone: 'positive', title: titel })
  })
  const legeAn = () => tue(async () => {
    const text = neu.text.trim()
    if (!text) { setMeldung({ tone: 'negative', title: 'Bitte den Grund benennen.' }); return }
    const basis = `E_${schluesselAus(text)}`
    let schluessel = basis
    for (let n = 2; gruende.some((g) => g.schluessel === schluessel); n++) schluessel = `${basis.slice(0, 36)}_${n}`
    setGruende(await pflegeGrund({ schluessel, art: neu.art, bezeichnung: text, gesperrt: false, version: 0 }))
    setNeu((x) => ({ ...x, text: '' }))
    setMeldung({ tone: 'positive', title: `„${text}“ steht jetzt zur Wahl.` })
  })
  const setze = (gruppe: string, teil: Partial<Gruppenzeile>) => setGruppen((l) => l.map((g) => (g.gruppe === gruppe ? { ...g, ...teil } : g)))
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Fertigung einstellen</h1>
          <p className="tw-objhead-sub">Wie gemeldet wird und welche Gründe zur Wahl stehen</p>
        </div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        <Card title="Melden je Arbeitsplatzgruppe" id="card-oco-gruppen" actions={pflegen ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft} onClick={() => void sichern()}>Sichern</button> : undefined}>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="card-oco-gruppen">
              <thead><tr><th scope="col">Gruppe</th><th scope="col">Arbeitsplätze</th><th scope="col">Nur „Fertig“ melden</th><th scope="col">Name erfassen</th></tr></thead>
              <tbody>
                {gruppen.map((g) => (
                  <tr key={g.gruppe}>
                    <th scope="row" className="tw-mono">{g.gruppe}</th><td className="tw-cell-wrap">{g.arbeitsplaetze.join(', ')}</td>
                    <td><input type="checkbox" aria-label={`Nur „Fertig“ melden, Gruppe ${g.gruppe}`} disabled={!pflegen} checked={g.nurFertig} onChange={(e) => setze(g.gruppe, { nurFertig: e.target.checked })} /></td>
                    <td><input type="checkbox" aria-label={`Name erfassen, Gruppe ${g.gruppe}`} disabled={!pflegen} checked={g.mitPerson} onChange={(e) => setze(g.gruppe, { mitPerson: e.target.checked })} /></td>
                  </tr>
                ))}
                {alt && gruppen.length === 0 ? <tr><td colSpan={4} className="tw-muted">Es gibt noch keine Arbeitsplätze.</td></tr> : null}
              </tbody>
            </table>
          </div>
          <p className="tw-caption tw-card-note">Ohne Haken wird Start und Ende gemeldet und die Zeit gemessen. Den Namen nur erfassen, wenn ein Nachweis ihn verlangt; er gilt für Fertigungsaufträge, die danach entstehen.</p>
        </Card>
        <Card title="Einführung: melden ohne Charge" id="card-oco-uebergang" actions={pflegen ? <button type="button" className="tw-btn tw-btn-emphasized" aria-label="Übergang sichern" disabled={!geaendert || laeuft} onClick={() => void sichern()}>Sichern</button> : undefined}>
          {alt?.ohneChargeBis ? <div className="tw-oco-hinweis"><Uebergangshinweis bis={alt.ohneChargeBis} /></div> : null}
          <div className="tw-form-row">
            <div className="tw-field"><label htmlFor="oco-ohne" className="tw-label">Erlaubt bis einschließlich</label><div className="tw-control"><input id="oco-ohne" className="tw-input" type="date" readOnly={!pflegen} value={ohneCharge} onChange={(e) => setOhneCharge(e.target.value)} /></div></div>
          </div>
          <p className="tw-caption tw-card-note">Leer lassen, sobald an jedem chargenpflichtigen Material ein Aufkleber klebt: Dann gibt es keine Stückmeldung ohne Charge. Bis zum genannten Tag weist das Gerät nur darauf hin; woraus diese Teile sind, lässt sich später nicht nachweisen.</p>
        </Card>
        <Card title="Gründe" id="card-oco-gruende">
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-form" aria-labelledby="card-oco-gruende">
              <thead><tr><th scope="col">Wofür</th><th scope="col">Grund</th><th scope="col">Stand</th>{pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
              <tbody>
                {ARTEN.flatMap(({ wert, text }) => gruende.filter((g) => g.art === wert).map((g) => {
                  const name = texte[g.schluessel] ?? g.bezeichnung
                  return (
                    <tr key={g.schluessel}>
                      <td>{text}</td>
                      <td>{pflegen ? <input className="tw-input-cell" aria-label={`Bezeichnung ${g.bezeichnung}`} autoComplete="off" maxLength={100} value={name} onChange={(e) => { const w = e.target.value; setTexte((t) => (w === g.bezeichnung ? Object.fromEntries(Object.entries(t).filter(([k]) => k !== g.schluessel)) : { ...t, [g.schluessel]: w })) }} /> : g.bezeichnung}</td>
                      <td>{g.gesperrt ? 'gesperrt' : 'zur Wahl'}</td>
                      {pflegen ? <td className="tw-end tw-nowrap">{name === g.bezeichnung ? null : <button type="button" className="tw-btn" disabled={laeuft || !name.trim()} aria-label={`${g.bezeichnung} umbenennen`} onClick={() => void pflege({ ...g, bezeichnung: name }, 'Umbenannt.')}>Umbenennen</button>}<button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`${g.bezeichnung} ${g.gesperrt ? 'entsperren' : 'sperren'}`} onClick={() => void pflege({ ...g, gesperrt: !g.gesperrt }, g.gesperrt ? 'Der Grund steht wieder zur Wahl.' : 'Der Grund ist gesperrt.')}>{g.gesperrt ? 'Entsperren' : 'Sperren'}</button></td> : null}
                    </tr>
                  )
                }))}
              </tbody>
            </table>
          </div>
          {pflegen ? (
            <form className="tw-form-row tw-card-note" aria-label="Grund hinzufügen" noValidate onSubmit={(e) => { e.preventDefault(); void legeAn() }}>
              <div className="tw-field"><label htmlFor="oco-art" className="tw-label">Wofür</label><div className="tw-control tw-control-select"><Auswahlliste id="oco-art" eintraege={ARTEN} value={neu.art} onChange={(e) => { const art = e.target.value as Grundart; setNeu((x) => ({ ...x, art })) }} /></div></div>
              <div className="tw-field"><label htmlFor="oco-text" className="tw-label">Neuer Grund</label><div className="tw-control"><input id="oco-text" className="tw-input" autoComplete="off" maxLength={100} value={neu.text} onChange={(e) => { const text = e.target.value; setNeu((x) => ({ ...x, text })) }} /></div></div>
              <button type="submit" className="tw-btn" disabled={laeuft || !neu.text.trim()}>Hinzufügen</button>
            </form>
          ) : null}
        </Card>
      </div>
    </div>
  )
}
