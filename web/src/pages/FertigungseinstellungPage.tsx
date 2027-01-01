import { useEffect, useState } from 'react'
import { Card } from '../components/Card'
import { Uebergangshinweis } from '../components/fertigung/Uebergangshinweis'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { aendereEinstellung, getEinstellung, getGruende, GRUNDART, type Einstellung, type Grund, type Grundart, type Gruppenzeile } from '../lib/fertigung'
import { hrefFor } from '../lib/router'
import { useUngesichert } from '../lib/ungesichert'

const ARTEN = (Object.keys(GRUNDART) as Grundart[]).map((wert) => ({ wert, text: GRUNDART[wert] }))
const meldetext = (e: unknown) => (e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e))

/** Fertigung einstellen (OCO1): wie je Arbeitsplatzgruppe gemeldet wird; die Gründe pflegt der Fehlerkatalog. */
export function FertigungseinstellungPage() {
  const darf = useDarf()
  const pflegen = darf('fertigung.einstellung.aendern')
  const [alt, setAlt] = useState<Einstellung | null>(null)
  const [gruppen, setGruppen] = useState<Gruppenzeile[]>([])
  const [ohneCharge, setOhneCharge] = useState('')
  const [gruende, setGruende] = useState<Grund[]>([])
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getEinstellung(ctrl.signal), getGruende(ctrl.signal)]).then(([e, g]) => { setAlt(e); setGruppen(e.gruppen); setOhneCharge(e.ohneChargeBis ?? ''); setGruende(g) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einstellungen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const geaendert = alt !== null && (JSON.stringify(gruppen) !== JSON.stringify(alt.gruppen) || ohneCharge !== (alt.ohneChargeBis ?? ''))
  useUngesichert(geaendert)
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
  const setze = (gruppe: string, teil: Partial<Gruppenzeile>) => setGruppen((l) => l.map((g) => (g.gruppe === gruppe ? { ...g, ...teil } : g)))
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Fertigung einstellen</h1>
          <p className="tw-objhead-sub">Wie an den Arbeitsplätzen gemeldet wird</p>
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
          <dl className="tw-va-angaben">{ARTEN.map(({ wert, text }) => <div key={wert}><dt className="tw-label">{text}</dt><dd>{gruende.filter((g) => g.art === wert && !g.gesperrt).map((g) => g.bezeichnung).join(', ') || '–'}</dd></div>)}</dl>
          <p className="tw-caption tw-card-note">{darf('qualitaet.befund.sehen') ? <>Gepflegt werden sie im <a className="tw-link" href={hrefFor({ page: 'qualitaet-einstellen' })}>Fehlerkatalog (OQM1)</a>.</> : 'Gepflegt werden sie im Fehlerkatalog (OQM1).'}</p>
        </Card>
      </div>
    </div>
  )
}
