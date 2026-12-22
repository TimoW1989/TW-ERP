import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import {
  ENERGIEARTEN,
  createEnergiepreis,
  deleteEnergiepreis,
  getEnergiepreisAenderungen,
  getEnergiepreise,
  preisText,
  updateEnergiepreis,
  type Energiepreis,
} from '../lib/betriebsmittel'
import { formatDate } from '../lib/datum'
import { parseNumber } from '../lib/format'
import { zahlText } from '../lib/material'
import { hrefFor } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string }
interface Formular { energieart: string; gueltigAb: string; energiepreisEuro: string; preismenge: string; preiseinheit: string }
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))
const leer = (art = 'Strom'): Formular => ({ energieart: art, gueltigAb: '', energiepreisEuro: '', preismenge: '1', preiseinheit: 'KWH' })

/**
 * Energiepreise (OP4E): Preis je Energieart mit „gültig ab“; die Kalkulation nimmt den Preis, der am Stichtag gilt.
 * Ansehen mit ressourcen.stammdaten.sehen, Preise nur mit ressourcen.saetze.sehen, pflegen zusätzlich mit stammdaten.aendern.
 */
export function EnergiepreisePage() {
  const darf = useDarf()
  const preise = darf('ressourcen.saetze.sehen')
  const pflegen = darf('ressourcen.stammdaten.aendern') && preise
  const [liste, setListe] = useState<Energiepreis[] | null>(null)
  const [stand, setStand] = useState(0)
  const { form, setForm, laden, geaendert } = useFormular<Formular>(leer)
  useUngesichert(geaendert && pflegen)
  const [bearbeitet, setBearbeitet] = useState<Energiepreis | null>(null)
  const [feldfehler, setFeldfehler] = useState<Partial<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [sichert, setSichert] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getEnergiepreise(undefined, ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Energiepreise nicht geladen.', text: text(e) })
    })
    return () => ctrl.abort()
  }, [stand])

  const setze = (feld: keyof Formular) => (e: { target: { value: string } }) => {
    setForm((f) => ({ ...f, [feld]: e.target.value }))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }

  const bearbeiten = (p: Energiepreis) => {
    setBearbeitet(p)
    laden({ energieart: p.energieart, gueltigAb: p.gueltigAb, energiepreisEuro: p.energiepreisEuro === undefined ? '' : zahlText(p.energiepreisEuro, 6), preismenge: zahlText(p.preismenge, 3), preiseinheit: p.preiseinheit })
    setFeldfehler({})
  }

  const sichern = async () => {
    if (sichert || !pflegen) return
    const betrag = parseNumber(form.energiepreisEuro)
    const menge = parseNumber(form.preismenge)
    const fehler: Record<string, string> = {}
    if (!form.gueltigAb) fehler.gueltigAb = 'Das Datum „gültig ab“ fehlt.'
    if (!Number.isFinite(betrag)) fehler.energiepreisEuro = 'Der Preis ist keine Zahl, z. B. 0,24.'
    if (!Number.isFinite(menge)) fehler.preismenge = 'Die Preismenge ist keine Zahl, z. B. 1.'
    if (Object.keys(fehler).length > 0) {
      setFeldfehler(fehler)
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const eingabe = { energieart: form.energieart, gueltigAb: form.gueltigAb, energiepreisEuro: betrag, preismenge: menge, preiseinheit: form.preiseinheit, version: bearbeitet?.version ?? 0 }
      const x = bearbeitet ? await updateEnergiepreis(bearbeitet.id, eingabe) : await createEnergiepreis(eingabe)
      setMeldung({ tone: 'positive', title: `${x.energieart} ab ${formatDate(x.gueltigAb)} gesichert.`, text: `${preisText(x)}${x.aktuell ? ' · gilt heute' : ''}.` })
      setBearbeitet(null)
      laden(leer(x.energieart))
      setFeldfehler({})
      setStand((s) => s + 1)
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) setFeldfehler(e.fields)
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Nicht gesichert: Konflikt.' : 'Nicht gesichert.', text: text(e) })
      if (e instanceof ApiError && e.status === 409) setStand((s) => s + 1)
    } finally {
      setSichert(false)
    }
  }

  const loeschen = async (p: Energiepreis) => {
    if (!window.confirm(`${p.energieart} ab ${formatDate(p.gueltigAb)} löschen?`)) return
    try {
      await deleteEnergiepreis(p.id, p.version)
      if (bearbeitet?.id === p.id) { setBearbeitet(null); laden(leer(p.energieart)) }
      setStand((s) => s + 1)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: text(e) })
    }
  }

  const f = (feld: keyof Formular) => ({ id: `op4e-${feld}`, error: feldfehler[feld] })
  const bId = bearbeitet?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getEnergiepreisAenderungen(bId ?? '', signal), [bId])

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Energiepreise</h1>
          <p className="tw-objhead-sub">
            Energiepreise <span className="tw-mono">OP4E</span> · Strom, Gas und Druckluft mit Gültigkeit; Energiebedarf je Arbeitsplatz in <a className="tw-link" href={hrefFor({ page: 'arbeitsplatz-einstieg' })}>CR02</a>
          </p>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          {!preise ? <MessageStrip tone="information" title="Preise ausgeblendet.">Energiepreise sind Kostendaten; für sie fehlt die Berechtigung „Sätze sehen“.</MessageStrip> : null}

          {ENERGIEARTEN.map((art) => {
            const zeilen = (liste ?? []).filter((p) => p.energieart === art)
            return (
              <Card key={art} title={art} id={`card-op4e-${art}`}>
                <table className="tw-table" aria-labelledby={`card-op4e-${art}`}>
                  <thead>
                    <tr>
                      <th scope="col">Gültig ab</th>
                      <th scope="col" className="tw-end">Preis</th>
                      <th scope="col">Stand</th>
                      {pflegen ? <th scope="col"><span className="tw-visually-hidden">Aktionen</span></th> : null}
                    </tr>
                  </thead>
                  <tbody>
                    {zeilen.map((p) => (
                      <tr key={p.id}>
                        <td>{formatDate(p.gueltigAb)}</td>
                        <td className="tw-end">{preisText(p)}</td>
                        <td>{p.aktuell ? <StatusBadge tone="positive">Gilt heute</StatusBadge> : p.gueltigAb > new Date().toISOString().slice(0, 10) ? <StatusBadge tone="information">Künftig</StatusBadge> : <span className="tw-muted">Abgelöst</span>}</td>
                        {pflegen ? (
                          <td className="tw-end">
                            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => bearbeiten(p)} aria-label={`${art} ab ${formatDate(p.gueltigAb)} ändern`}>Ändern</button>
                            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void loeschen(p)} aria-label={`${art} ab ${formatDate(p.gueltigAb)} löschen`}>Löschen</button>
                          </td>
                        ) : null}
                      </tr>
                    ))}
                    {liste && zeilen.length === 0 ? <tr><td colSpan={pflegen ? 4 : 3} className="tw-muted">Noch kein Preis: die Energie zählt 0 €/h.</td></tr> : null}
                  </tbody>
                </table>
              </Card>
            )
          })}
          {bearbeitet ? <Aenderungen laden={ladeAenderungen} stand={`${bearbeitet.id}-${bearbeitet.version}`} /> : null}
        </div>
        <div className="tw-col-side">
          {pflegen ? (
            <Card title={bearbeitet ? `${bearbeitet.energieart} ab ${formatDate(bearbeitet.gueltigAb)} ändern` : 'Neuer Preis'} id="card-op4e-form">
              <form className="tw-form" aria-label="Energiepreis" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
                <div className="tw-form-grid">
                  <Field {...f('energieart')} label="Energieart" required hint={bearbeitet ? 'Beim Ändern fest' : undefined}>
                    <select id="op4e-energieart" className="tw-input tw-select" value={form.energieart} disabled={bearbeitet !== null} onChange={setze('energieart')} {...fieldAria('op4e-energieart', feldfehler.energieart, bearbeitet ? 'hint' : undefined)}>
                      {ENERGIEARTEN.map((a) => <option key={a} value={a}>{a}</option>)}
                    </select>
                  </Field>
                  <Field {...f('gueltigAb')} label="Gültig ab" required>
                    <input id="op4e-gueltigAb" className="tw-input" type="date" value={form.gueltigAb} aria-required="true" onChange={setze('gueltigAb')} {...fieldAria('op4e-gueltigAb', feldfehler.gueltigAb)} />
                  </Field>
                  <Field {...f('energiepreisEuro')} label="Preis" unit="€" number required>
                    <input id="op4e-energiepreisEuro" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.energiepreisEuro} aria-required="true" placeholder="0,24" onChange={setze('energiepreisEuro')} {...fieldAria('op4e-energiepreisEuro', feldfehler.energiepreisEuro)} />
                  </Field>
                  <Field {...f('preismenge')} label="je Menge" number required>
                    <input id="op4e-preismenge" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.preismenge} aria-required="true" onChange={setze('preismenge')} {...fieldAria('op4e-preismenge', feldfehler.preismenge)} />
                  </Field>
                  <Field {...f('preiseinheit')} label="Einheit" required>
                    <select id="op4e-preiseinheit" className="tw-input tw-select" value={form.preiseinheit} onChange={setze('preiseinheit')} {...fieldAria('op4e-preiseinheit', feldfehler.preiseinheit)}>
                      <option value="KWH">kWh</option>
                      <option value="WH">Wh</option>
                    </select>
                  </Field>
                </div>
                <div className="tw-form-row">
                  <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>Sichern</button>
                  {bearbeitet ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { setBearbeitet(null); laden(leer(form.energieart)); setFeldfehler({}) }}>Abbrechen</button> : null}
                </div>
              </form>
              <p className="tw-caption tw-card-note">Druckluft als Preis je kWh Verdichterleistung (samt Verlusten). Ein neuer Preis ab einem Datum löst den alten ab; frühere Kalkulationen behalten ihren Stand.</p>
            </Card>
          ) : null}
        </div>
      </div>
    </div>
  )
}
