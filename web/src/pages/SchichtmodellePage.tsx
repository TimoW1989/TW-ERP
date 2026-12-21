import { useEffect, useState } from 'react'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import {
  createGruppe,
  createSchichtmodell,
  deleteGruppe,
  deleteSchichtmodell,
  getGruppen,
  getSchichtmodelle,
  type Arbeitsplatzgruppe,
  type Schichtmodell,
} from '../lib/api'
import { describeSchichtmodell, formatHours, WOCHENTAGE } from '../lib/datum'
import type { Route } from '../lib/router'
import { baueSchichten, type Schichtvorlage } from '../lib/schicht'

interface Meldung { tone: Tone; title: string; text: string }
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))
const LEER: Schichtvorlage[] = [{ beginn: '06:00', ende: '14:00', pause: '30' }, { beginn: '', ende: '', pause: '' }, { beginn: '', ende: '', pause: '' }]

/** Arbeitsplatzgruppen und Schichtmodelle (OP4A): anlegen und löschen, Voraussetzung für neue Arbeitsplätze. */
export function SchichtmodellePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const [gruppen, setGruppen] = useState<Arbeitsplatzgruppe[] | null>(null)
  const [modelle, setModelle] = useState<Schichtmodell[] | null>(null)
  const [stand, setStand] = useState(0)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [arbeitet, setArbeitet] = useState(false)
  const [gNummer, setGNummer] = useState('')
  const [gBezeichnung, setGBezeichnung] = useState('')
  const [mName, setMName] = useState('')
  const [tage, setTage] = useState<number[]>([1, 2, 3, 4, 5])
  const [zeilen, setZeilen] = useState<Schichtvorlage[]>(LEER)
  const [feldfehler, setFeldfehler] = useState<Record<string, string>>({})

  useEffect(() => {
    const ctrl = new AbortController()
    Promise.all([getGruppen(ctrl.signal), getSchichtmodelle(ctrl.signal)]).then(([g, m]) => { setGruppen(g); setModelle(m) }, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Nicht geladen.', text: text(e) })
    })
    return () => ctrl.abort()
  }, [stand])

  const ausfuehren = async (aktion: () => Promise<Meldung>, praefix = '') => {
    setArbeitet(true)
    try {
      setMeldung(await aktion())
      setFeldfehler({})
      setStand((s) => s + 1)
    } catch (e) {
      const felder = e instanceof Error && 'fields' in e ? (e.fields as Record<string, string>) : {}
      setFeldfehler(Object.fromEntries(Object.entries(felder).map(([k, v]) => [praefix + k, v])))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: text(e) })
    } finally {
      setArbeitet(false)
    }
  }

  const gruppeAnlegen = () => ausfuehren(async () => {
    const g = await createGruppe({ nummer: gNummer.trim(), bezeichnung: gBezeichnung.trim() })
    setGNummer('')
    setGBezeichnung('')
    return { tone: 'positive', title: `Gruppe ${g.nummer} angelegt.`, text: 'Sie steht bei den Arbeitsplätzen zur Auswahl.' }
  }, 'g-')

  const modellAnlegen = () => {
    const { schichten, fehler } = baueSchichten(tage, zeilen)
    if (fehler) {
      setFeldfehler({ 'm-schichten': fehler })
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehler })
      return
    }
    void ausfuehren(async () => {
      const m = await createSchichtmodell({ name: mName.trim(), schichten })
      setMName('')
      return { tone: 'positive', title: `Schichtmodell „${m.name}“ angelegt.`, text: `${formatHours(m.stundenJeWoche)} h je Woche und Platz bei 100 % Nutzungsgrad.` }
    }, 'm-')
  }

  const setzeZeile = (i: number, feld: keyof Schichtvorlage, wert: string) =>
    setZeilen((zs) => zs.map((z, j) => (j === i ? { ...z, [feld]: wert } : z)))

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Gruppen und Schichtmodelle</h1>
          <p className="tw-objhead-sub"><span className="tw-mono">OP4A</span> · Grundlagen für Arbeitsplätze: wozu sie gehören und wann sie arbeiten</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'arbeitsplaetze' })}>Zu den Arbeitsplätzen</button>
          </div>
        </div>
      </header>
      <div className="tw-objbody tw-objbody-even">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          <Card title="Schichtmodelle" id="card-modelle">
            <table className="tw-table" aria-labelledby="card-modelle">
              <thead>
                <tr>
                  <th scope="col">Name</th>
                  <th scope="col">Schichten</th>
                  <th scope="col" className="tw-end">h/Woche</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {modelle?.map((m) => (
                  <tr key={m.id}>
                    <td>{m.name}</td>
                    <td className="tw-cell-wrap">{describeSchichtmodell(m).split(' · ').slice(0, 2).join(' · ')} · {[...new Set(m.schichten.map((s) => `${s.beginn}–${s.ende}`))].join(', ')}</td>
                    <td className="tw-end">{formatHours(m.stundenJeWoche)}</td>
                    <td className="tw-end">
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Schichtmodell ${m.name} löschen`} onClick={() => void ausfuehren(async () => { await deleteSchichtmodell(m.id, m.version); return { tone: 'information', title: 'Gelöscht.', text: `Schichtmodell „${m.name}“.` } })}>Löschen</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
          <Card title="Schichtmodell anlegen" id="card-modell-neu">
            <form className="tw-form-grid tw-form-grid-1" onSubmit={(e) => { e.preventDefault(); modellAnlegen() }}>
              <Field id="m-name" label="Name" required error={feldfehler['m-name']}>
                <input id="m-name" className="tw-input" value={mName} maxLength={100} placeholder="z. B. 3-Schicht Mo–Fr" aria-required="true" onChange={(e) => setMName(e.target.value)} {...fieldAria('m-name', feldfehler['m-name'])} />
              </Field>
              <fieldset className="tw-fieldset">
                <legend className="tw-label">Wochentage</legend>
                <div className="tw-checks">
                  {WOCHENTAGE.map((t, i) => (
                    <label key={t} className="tw-check">
                      <input type="checkbox" checked={tage.includes(i + 1)} onChange={(e) => setTage((ts) => (e.target.checked ? [...ts, i + 1] : ts.filter((x) => x !== i + 1)))} />
                      {t}
                    </label>
                  ))}
                </div>
              </fieldset>
              <table className="tw-table tw-table-form">
                <caption className="tw-label tw-caption-start">Schichten an jedem gewählten Tag (über Mitternacht: z. B. 22:00–06:00)</caption>
                <thead>
                  <tr>
                    <th scope="col">Schicht</th>
                    <th scope="col">Beginn</th>
                    <th scope="col">Ende</th>
                    <th scope="col" className="tw-end">Pause min</th>
                  </tr>
                </thead>
                <tbody>
                  {zeilen.map((z, i) => (
                    <tr key={i}>
                      <td>{i + 1}</td>
                      <td><input className="tw-input tw-input-cell" aria-label={`Schicht ${i + 1} Beginn`} placeholder="hh:mm" value={z.beginn} onChange={(e) => setzeZeile(i, 'beginn', e.target.value)} /></td>
                      <td><input className="tw-input tw-input-cell" aria-label={`Schicht ${i + 1} Ende`} placeholder="hh:mm" value={z.ende} onChange={(e) => setzeZeile(i, 'ende', e.target.value)} /></td>
                      <td><input className="tw-input tw-input-cell tw-input-end" aria-label={`Schicht ${i + 1} Pause in Minuten`} inputMode="numeric" value={z.pause} onChange={(e) => setzeZeile(i, 'pause', e.target.value)} /></td>
                    </tr>
                  ))}
                </tbody>
              </table>
              {feldfehler['m-schichten'] ? <p className="tw-msg tw-msg-error" role="alert">{feldfehler['m-schichten']}</p> : null}
              <div><button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Schichtmodell anlegen</button></div>
            </form>
          </Card>
        </div>
        <div className="tw-col-side">
          <Card title="Arbeitsplatzgruppen" id="card-gruppen">
            <table className="tw-table" aria-labelledby="card-gruppen">
              <thead>
                <tr>
                  <th scope="col" className="tw-col-key">Gruppe</th>
                  <th scope="col">Bezeichnung</th>
                  <th scope="col" className="tw-end">Arbeitsplätze</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {gruppen?.map((g) => (
                  <tr key={g.id}>
                    <td className="tw-mono">{g.nummer}</td>
                    <td>{g.bezeichnung}</td>
                    <td className="tw-end">{g.anzahlArbeitsplaetze}</td>
                    <td className="tw-end">
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Gruppe ${g.nummer} löschen`} onClick={() => void ausfuehren(async () => { await deleteGruppe(g.id, g.version); return { tone: 'information', title: 'Gelöscht.', text: `Gruppe ${g.nummer}.` } })}>Löschen</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            <form className="tw-form-row tw-card-note" onSubmit={(e) => { e.preventDefault(); void gruppeAnlegen() }}>
              <Field id="g-nummer" label="Gruppe" required error={feldfehler['g-nummer']}>
                <input id="g-nummer" className="tw-input tw-mono tw-input-short" value={gNummer} maxLength={20} aria-required="true" onChange={(e) => setGNummer(e.target.value)} {...fieldAria('g-nummer', feldfehler['g-nummer'])} />
              </Field>
              <Field id="g-bezeichnung" label="Bezeichnung" required error={feldfehler['g-bezeichnung']}>
                <input id="g-bezeichnung" className="tw-input" value={gBezeichnung} maxLength={200} aria-required="true" onChange={(e) => setGBezeichnung(e.target.value)} {...fieldAria('g-bezeichnung', feldfehler['g-bezeichnung'])} />
              </Field>
              <button type="submit" className="tw-btn" disabled={arbeitet}>Gruppe anlegen</button>
            </form>
          </Card>
        </div>
      </div>
    </div>
  )
}
