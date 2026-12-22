import { useCallback, useEffect, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import {
  createMengeneinheit,
  deleteMengeneinheit,
  getMengeneinheitAenderungen,
  dimensionText,
  getMengeneinheiten,
  mengeText,
  updateMengeneinheit,
  type Einheitenliste,
  type FesteEinheit,
  type Mengeneinheit,
} from '../lib/material'
import type { Route } from '../lib/router'
import { useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'

interface Meldung { tone: Tone; title: string; text: string }
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Beziehung zur kleinsten Einheit der Dimension in Worten: „1 kg = 1.000 g“; die kleinste selbst „Grundeinheit“. */
export function bezugText(e: FesteEinheit): string {
  return e.faktor === 1 ? 'kleinste Einheit' : `1 ${e.anzeige} = ${mengeText(e.faktor, 0)} ${e.kleinste}`
}

/** Mengeneinheiten (CUNI): feste Einheiten des Systems nur lesend, eigene Zähleinheiten des Mandanten pflegbar. */
export function EinheitenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const aendern = useDarf()('system.mengeneinheit.aendern')
  const [liste, setListe] = useState<Einheitenliste | null>(null)
  const [stand, setStand] = useState(0)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [feldfehler, setFeldfehler] = useState<Record<string, string>>({})
  const [arbeitet, setArbeitet] = useState(false)
  const [kennung, setKennung] = useState('')
  const [bezeichnung, setBezeichnung] = useState('')
  const [auswahl, setAuswahl] = useState<{ id: string; bezeichnung: string; gesperrt: boolean; version: number } | null>(null)

  useEffect(() => {
    const ctrl = new AbortController()
    getMengeneinheiten(ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Einheiten nicht geladen.', text: text(e) })
    })
    return () => ctrl.abort()
  }, [stand])

  const ausfuehren = async (aktion: () => Promise<Meldung>, praefix: string) => {
    setArbeitet(true)
    try {
      setMeldung(await aktion())
      setFeldfehler({})
      setStand((s) => s + 1)
    } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFeldfehler(Object.fromEntries(Object.entries(felder).map(([k, v]) => [praefix + k, v]))))
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Konflikt.' : 'Nicht gesichert.', text: text(e) })
    } finally {
      setArbeitet(false)
    }
  }

  const anlegen = () => ausfuehren(async () => {
    const neu = await createMengeneinheit({ kennung: kennung.trim(), bezeichnung: bezeichnung.trim(), gesperrt: false, version: 0 })
    setKennung('')
    setBezeichnung('')
    return { tone: 'positive', title: `Zähleinheit ${neu.kennung} angelegt.`, text: 'Sie steht im Artikel als Lager-, Einkaufs- oder Verkaufseinheit zur Wahl; die Umrechnung trägt der Artikel.' }
  }, 'n-')

  const waehlen = (e: Mengeneinheit) => {
    setFeldfehler({})
    setAuswahl({ id: e.id, bezeichnung: e.bezeichnung, gesperrt: e.gesperrt, version: e.version })
  }
  const gewaehlt = liste?.eigene.find((e) => e.id === auswahl?.id) ?? null
  useUngesichert(kennung.trim() !== '' || bezeichnung.trim() !== ''
    || (auswahl !== null && gewaehlt !== null && auswahl.version === gewaehlt.version && (auswahl.bezeichnung !== gewaehlt.bezeichnung || auswahl.gesperrt !== gewaehlt.gesperrt)))

  const sichern = () => {
    if (!auswahl || !gewaehlt) return
    void ausfuehren(async () => {
      const neu = await updateMengeneinheit(auswahl.id, { kennung: gewaehlt.kennung, bezeichnung: auswahl.bezeichnung.trim(), gesperrt: auswahl.gesperrt, version: auswahl.version })
      setAuswahl({ id: neu.id, bezeichnung: neu.bezeichnung, gesperrt: neu.gesperrt, version: neu.version })
      return { tone: 'positive', title: `Zähleinheit ${neu.kennung} gesichert.`, text: neu.gesperrt ? 'Gesperrt: für neue Artikel nicht mehr wählbar.' : 'Wählbar in allen Artikeln.' }
    }, 'e-')
  }

  const loeschen = async (e: Mengeneinheit) => {
    if (!(await bestaetige({ titel: `Zähleinheit ${e.kennung} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    void ausfuehren(async () => {
      await deleteMengeneinheit(e.id, e.version)
      if (auswahl?.id === e.id) setAuswahl(null)
      return { tone: 'positive', title: `Zähleinheit ${e.kennung} gelöscht.`, text: '' }
    }, 'e-')
  }

  const ladeAenderungen = useCallback((signal: AbortSignal) => getMengeneinheitAenderungen(auswahl?.id ?? '', signal), [auswahl?.id])
  const dimensionen = [...new Set(liste?.feste.map((e) => e.dimension) ?? [])]

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Mengeneinheiten</h1>
          <p className="tw-objhead-sub">Feste Einheiten rechnet das System; eigene Zähleinheiten (Platte, Sack, Gitterbox) legt der Mandant an</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'artikelliste' })}>Zu den Artikeln</button>
          </div>
        </div>
      </header>
      <div className="tw-objbody tw-objbody-even">
        <div className="tw-col-main">
          {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
          <Card title="Eigene Zähleinheiten" id="card-eigene">
            <table className="tw-table" aria-labelledby="card-eigene">
              <thead>
                <tr>
                  <th scope="col" className="tw-col-key">Kennung</th>
                  <th scope="col">Bezeichnung</th>
                  <th scope="col">Verwendet in</th>
                  <th scope="col">Status</th>
                  {aendern ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
                </tr>
              </thead>
              <tbody>
                {liste?.eigene.map((e) => (
                  <tr key={e.id} className={auswahl?.id === e.id ? 'tw-row-selected' : undefined}>
                    <td className="tw-mono">{e.kennung}</td>
                    <td>{e.bezeichnung}</td>
                    <td className="tw-cell-wrap">{e.verwendung.length ? e.verwendung.join(', ') : '–'}</td>
                    <td>{e.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Aktiv</StatusBadge>}</td>
                    {aendern ? (
                      <td className="tw-end">
                        <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`Zähleinheit ${e.kennung} bearbeiten`} onClick={() => waehlen(e)}>Bearbeiten</button>
                        <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={arbeitet} aria-label={`Zähleinheit ${e.kennung} löschen`} onClick={() => void loeschen(e)}>Löschen</button>
                      </td>
                    ) : null}
                  </tr>
                ))}
                {liste && liste.eigene.length === 0 ? (
                  <tr><td colSpan={aendern ? 5 : 4} className="tw-muted">Noch keine eigenen Zähleinheiten.</td></tr>
                ) : null}
              </tbody>
            </table>
            <p className="tw-caption tw-card-note">Wie viel eine Zähleinheit wiegt oder misst, steht am Artikel (MM02): 1 Sack Granulat = 25 kg, 1 Platte = 70,9125 kg.</p>
          </Card>

          {auswahl && gewaehlt ? (
            <Card title={`Zähleinheit ${gewaehlt.kennung} ändern`} id="card-einheit-aendern">
              <form className="tw-form-grid tw-form-grid-1" onSubmit={(e) => { e.preventDefault(); sichern() }}>
                <Field id="e-bezeichnung" label="Bezeichnung" required error={feldfehler['e-bezeichnung']} hint="Die Kennung ist fest.">
                  <input id="e-bezeichnung" className="tw-input" value={auswahl.bezeichnung} maxLength={50} aria-required="true" onChange={(e) => setAuswahl({ ...auswahl, bezeichnung: e.target.value })} {...fieldAria('e-bezeichnung', feldfehler['e-bezeichnung'], 'hint')} />
                </Field>
                <label className="tw-check">
                  <input type="checkbox" checked={auswahl.gesperrt} onChange={(e) => setAuswahl({ ...auswahl, gesperrt: e.target.checked })} />
                  Gesperrt (für neue Artikel nicht wählbar)
                </label>
                <div className="tw-form-row">
                  <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Sichern</button>
                  <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setAuswahl(null)}>Abbrechen</button>
                </div>
              </form>
            </Card>
          ) : null}
          {auswahl && gewaehlt ? <Aenderungen laden={ladeAenderungen} stand={`${gewaehlt.id}-${gewaehlt.version}`} /> : null}

          {aendern ? (
            <Card title="Zähleinheit anlegen" id="card-einheit-neu">
              <form className="tw-form-grid" onSubmit={(e) => { e.preventDefault(); void anlegen() }}>
                <Field id="n-kennung" label="Kennung" required error={feldfehler['n-kennung']} hint="A–Z und 0–9, bis 8 Zeichen, z. B. RING">
                  <input id="n-kennung" className="tw-input tw-mono" value={kennung} maxLength={8} autoComplete="off" aria-required="true" onChange={(e) => setKennung(e.target.value.toUpperCase())} {...fieldAria('n-kennung', feldfehler['n-kennung'], 'hint')} />
                </Field>
                <Field id="n-bezeichnung" label="Bezeichnung" required wide error={feldfehler['n-bezeichnung']}>
                  <input id="n-bezeichnung" className="tw-input" value={bezeichnung} maxLength={50} autoComplete="off" aria-required="true" placeholder="z. B. Ring (Coil)" onChange={(e) => setBezeichnung(e.target.value)} {...fieldAria('n-bezeichnung', feldfehler['n-bezeichnung'])} />
                </Field>
                <div className="tw-form-row">
                  <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Anlegen</button>
                </div>
              </form>
            </Card>
          ) : null}
        </div>

        <div className="tw-col-side">
          <Card title="Feste Einheiten" id="card-feste">
            <table className="tw-table" aria-labelledby="card-feste">
              <thead>
                <tr>
                  <th scope="col" className="tw-col-key">Kennung</th>
                  <th scope="col">Einheit</th>
                  <th scope="col">Bezug</th>
                  <th scope="col" className="tw-end">Stellen</th>
                </tr>
              </thead>
              {dimensionen.map((d) => (
                <tbody key={d}>
                  <tr className="tw-row-group"><th scope="rowgroup" colSpan={4}>{dimensionText(d)}</th></tr>
                  {liste?.feste.filter((e) => e.dimension === d).map((e) => (
                    <tr key={e.kennung}>
                      <td className="tw-mono">{e.kennung}</td>
                      <td>{e.anzeige}</td>
                      <td>{bezugText(e)}</td>
                      <td className="tw-end">{e.nachkommastellen}</td>
                    </tr>
                  ))}
                </tbody>
              ))}
            </table>
            <p className="tw-caption tw-card-note">Innerhalb einer Dimension rechnet das System exakt mit ganzzahligen Faktoren. Zwischen Dimensionen (m ↔ kg) braucht es die Umrechnung am Artikel.</p>
          </Card>
        </div>
      </div>
    </div>
  )
}
