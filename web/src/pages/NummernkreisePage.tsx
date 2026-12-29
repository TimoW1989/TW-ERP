import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import {
  freiText,
  fuellgradText,
  getKreisAenderungen,
  getNummernkreise,
  kreisformularAus,
  kreisformularZuEingabe,
  updateNummernkreis,
  type KreisFehler,
  type Nummernkreis,
} from '../lib/nummernkreise'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

/** Nummernkreise (SNRO): Bereich, Stand und Warnung je Kreis; Bereich und Warnschwelle pflegt der Administrator. */
export function NummernkreisePage() {
  const aendern = useDarf()('system.nummernkreis.aendern')
  const [liste, setListe] = useState<Nummernkreis[] | null>(null)
  const [stand, setStand] = useState(0)
  const [auswahl, setAuswahl] = useState<string | null>(null)
  const { form, setForm, laden, geaendert } = useFormular(() => ({ von: '', bis: '', warnschwelle: '' }))
  useUngesichert(geaendert && auswahl !== null)
  const [fehler, setFehler] = useState<KreisFehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [arbeitet, setArbeitet] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getNummernkreise(ctrl.signal).then(setListe, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Nummernkreise nicht geladen.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [stand])

  const kreis = liste?.find((k) => k.kreis === auswahl) ?? null
  const waehle = (k: Nummernkreis) => {
    setAuswahl(k.kreis)
    setFehler({})
    laden(kreisformularAus(k))
  }

  const sichern = async () => {
    if (!kreis || arbeitet) return
    const { eingabe, fehler: feldfehler } = kreisformularZuEingabe(form, kreis.version)
    if (Object.keys(feldfehler).length > 0) {
      mitFehlerfokus(() => setFehler(feldfehler))
      return
    }
    setArbeitet(true)
    try {
      const neu = await updateNummernkreis(kreis.kreis, eingabe)
      setFehler({})
      laden(kreisformularAus(neu))
      setStand((s) => s + 1)
      setMeldung({ tone: 'positive', title: `Nummernkreis ${neu.bezeichnung} gesichert.`, text: neu.bis === null ? '' : `${freiText(neu)} Nummern frei, Warnung ab ${neu.warnschwelleProzent} %.` })
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally {
      setArbeitet(false)
    }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const ladeAenderungen = useCallback((signal: AbortSignal) => getKreisAenderungen(auswahl ?? '', signal), [auswahl])
  const warnungen = liste?.filter((k) => k.warnung).length ?? 0

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Nummernkreise</h1>
          <p className="tw-objhead-sub">Aus welchem Bereich das System Nummern vergibt und wie viele noch frei sind</p>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? (
          <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
            actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setAuswahl(null); setStand((s) => s + 1) }}>Neu laden</button> : undefined}>
            {meldung.text}
          </MessageStrip>
        ) : null}
        {warnungen > 0 ? (
          <MessageStrip tone="warning" title={warnungen === 1 ? 'Ein Nummernkreis ist fast voll.' : `${warnungen} Nummernkreise sind fast voll.`}>Er steht oben in der Liste. Bis erhöhen, bevor die letzte Nummer vergeben ist.</MessageStrip>
        ) : null}

        {aendern && kreis ? (
          <Card title={`${kreis.bezeichnung}: Bereich ändern`} id="card-kreis">
            <form className="tw-form-row" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
              <Field id="nr-von" label="Von" number error={fehler.von} hint={kreis.benutzt ? 'Fest: der Kreis ist in Benutzung.' : 'Erste Nummer'}>
                <input id="nr-von" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={form.von} readOnly={kreis.benutzt} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, von: wert })) }} {...fieldAria('nr-von', fehler.von, 'hint')} />
              </Field>
              <Field id="nr-bis" label="Bis" number error={fehler.bis} hint={kreis.letzteNummer ? `Mindestens ${kreis.letzteNummer}` : 'Letzte Nummer'}>
                <input id="nr-bis" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={form.bis} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, bis: wert })) }} {...fieldAria('nr-bis', fehler.bis, 'hint')} />
              </Field>
              <Field id="nr-warnschwelle" label="Warnung ab" unit="%" number error={fehler.warnschwelleProzent} hint="50 bis 99 % vergeben">
                <input id="nr-warnschwelle" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={form.warnschwelle} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, warnschwelle: wert })) }} {...fieldAria('nr-warnschwelle', fehler.warnschwelleProzent, 'hint')} />
              </Field>
              <div className="tw-form-row tw-form-row-feld">
                <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
                <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { setAuswahl(null); setFehler({}) }}>Abbrechen</button>
              </div>
            </form>
          </Card>
        ) : null}

        <section className="tw-card" aria-labelledby="nr-liste-titel">
          <h2 id="nr-liste-titel" className="tw-visually-hidden">Nummernkreisliste</h2>
          <div className="tw-card-body">
            <div className="tw-tabelle-region">
              <table className="tw-table" aria-labelledby="nr-liste-titel">
                <thead>
                  <tr>
                    <th scope="col">Nummernkreis</th>
                    <th scope="col">Modul</th>
                    <th scope="col" className="tw-end">Von</th>
                    <th scope="col" className="tw-end">Bis</th>
                    <th scope="col" className="tw-end">Letzte Nummer</th>
                    <th scope="col" className="tw-end">Frei</th>
                    <th scope="col">Vergeben</th>
                    <th scope="col">Bereich</th>
                    <th scope="col">Status</th>
                    {aendern ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
                  </tr>
                </thead>
                <tbody>
                  {liste?.map((k) => (
                    <tr key={k.kreis} className={k.kreis === auswahl ? 'tw-row-selected' : undefined}>
                      <td>{k.bezeichnung}{k.jahr ? <span className="tw-muted">{` ${k.jahr}`}</span> : null}</td>
                      <td>{k.modul}</td>
                      <td className="tw-end tw-mono">{k.von ?? '–'}</td>
                      <td className="tw-end tw-mono">{k.bis ?? '–'}</td>
                      <td className="tw-end tw-mono">{k.letzteNummer ?? '–'}</td>
                      <td className="tw-end">{freiText(k)}</td>
                      <td>
                        {k.fuellgradProzent === null ? '–' : (
                          <span className="tw-fuellgrad">
                            <svg viewBox="0 0 100 6" preserveAspectRatio="none" aria-hidden="true" className={k.warnung ? 'tw-fuellgrad-warnung' : undefined}>
                              <rect width="100" height="6" className="tw-fuellgrad-bahn" /><rect width={k.fuellgradProzent} height="6" className="tw-fuellgrad-wert" />
                            </svg>
                            {fuellgradText(k)}
                          </span>
                        )}
                      </td>
                      <td>{k.uebersteuert ? 'Mandant' : k.bis === null ? 'ohne' : 'Vorgabe'}</td>
                      <td>
                        {k.erschoepft ? <StatusBadge tone="negative">voll</StatusBadge>
                          : k.warnung ? <StatusBadge tone="warning">fast voll</StatusBadge>
                            : k.benutzt ? <StatusBadge tone="positive">in Benutzung</StatusBadge> : <StatusBadge tone="neutral">unbenutzt</StatusBadge>}
                      </td>
                      {aendern ? (
                        <td className="tw-end">
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${k.bezeichnung} ändern`} onClick={() => waehle(k)}>Ändern</button>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <p className="tw-caption tw-card-note">Bei Artikeln ist die erste Ziffer die Artikelart. Der letzte Wert ist nicht änderbar, damit keine Nummer doppelt entsteht; ist ein Bereich voll, vergibt das System keine Nummer aus einem anderen.</p>
          </div>
        </section>
        {kreis ? <Aenderungen laden={ladeAenderungen} stand={`${kreis.kreis}-${kreis.version}`} /> : null}
      </div>
    </div>
  )
}
