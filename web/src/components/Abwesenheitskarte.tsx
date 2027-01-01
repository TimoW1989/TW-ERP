import { useEffect, useEffectEvent, useState } from 'react'
import { ApiError, fehlertext } from '../lib/api'
import { beendeVertretung, getVertretungen, legeVertretungAn, type Vertretungsblatt } from '../lib/aufgaben'
import { formatRange, isoDate } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { Auswahlliste } from './Auswahlliste'
import { Card } from './Card'
import { Field, fieldAria } from './Field'
import { MessageStrip } from './MessageStrip'
import { StatusBadge } from './StatusBadge'

/** Abwesenheit mit Vertreter (Teil von SBWP): In dieser Zeit stehen die Aufgaben der Person auch beim Vertreter. Rechte bekommt er dadurch keine. */
export function Abwesenheitskarte({ onSchliessen, onGeaendert }: { onSchliessen: () => void; onGeaendert: () => void }) {
  const heute = isoDate(new Date())
  const [blatt, setBlatt] = useState<Vertretungsblatt | null>(null)
  const [person, setPerson] = useState('')
  const [vertreter, setVertreter] = useState('')
  const [von, setVon] = useState(heute)
  const [bis, setBis] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getVertretungen(ctrl.signal).then((b) => { if (!ctrl.signal.aborted) setBlatt(b) }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung(fehlertext(e)) })
    return () => ctrl.abort()
  }, [])
  const onTaste = useEffectEvent((e: KeyboardEvent) => { if (e.key === 'Escape' && !e.defaultPrevented) { e.preventDefault(); onSchliessen() } })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  const tue = async (was: () => Promise<unknown>) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    setFehler({})
    try {
      await was()
      setBlatt(await getVertretungen())
      onGeaendert()
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      else setMeldung(fehlertext(e))
    } finally { setLaeuft(false) }
  }
  const trageEin = () => {
    const eigene: Record<string, string> = { ...(vertreter ? {} : { vertreter: 'Bitte einen Kollegen wählen.' }), ...(von ? {} : { von: 'Bitte den ersten Tag angeben.' }), ...(bis ? {} : { bis: 'Bitte den letzten Tag angeben.' }) }
    if (Object.keys(eigene).length > 0) { mitFehlerfokus(() => setFehler(eigene)); return }
    void tue(async () => { await legeVertretungAn({ von, bis, vertreter, ...(person ? { person } : {}) }); setBis(''); setVertreter(''); setPerson('') })
  }
  const abwesend = person || blatt?.ich
  const leute = (ohne: string | undefined) => (blatt?.personen ?? []).filter((p) => p.id !== ohne).map((p) => ({ wert: p.id, text: p.name, suche: p.rollen.join(' ') }))
  return (
    <Card title="Abwesenheit und Vertretung" id="card-abwesenheit" actions={<button type="button" className="tw-btn tw-btn-transparent" onClick={onSchliessen}>Schließen <span className="tw-btn-key" aria-hidden="true">Esc</span></button>}>
      <div className="tw-aufgabe-detail">
        {meldung ? <MessageStrip tone="negative" title="Nicht ausgeführt.">{meldung}</MessageStrip> : null}
        <p className="tw-caption">Solange jemand fehlt, stehen seine Aufgaben auch beim Vertreter. Mehr Rechte bekommt der Vertreter dadurch nicht.</p>
        {blatt && blatt.vertretungen.length > 0 ? (
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-label="Eingetragene Abwesenheiten">
              <thead><tr><th scope="col">Abwesend</th><th scope="col">Zeitraum</th><th scope="col">Vertreter</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
              <tbody>
                {blatt.vertretungen.map((v) => (
                  <tr key={v.id}>
                    <td>{v.person}</td>
                    <td>{formatRange(v.von, v.bis)}{v.laeuft ? <> <StatusBadge tone="information">läuft</StatusBadge></> : null}</td>
                    <td>{v.vertreter}</td>
                    <td className="tw-end">{v.aenderbar ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`Abwesenheit von ${v.person} entfernen`} onClick={() => void tue(() => beendeVertretung(v))}>Entfernen</button> : null}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
        <form className="tw-form tw-of-form" aria-label="Abwesenheit eintragen" noValidate onSubmit={(e) => { e.preventDefault(); trageEin() }}>
          <div className="tw-form-grid">
            {blatt?.fuerAndere ? (
              <Field id="ab-person" label="Abwesend" error={fehler.person}>
                <Auswahlliste id="ab-person" filter leer="Ich" value={person} onChange={(e) => setPerson(e.target.value)} keineTreffer="Niemand gefunden." eintraege={leute(blatt.ich)} {...fieldAria('ab-person', fehler.person)} />
              </Field>
            ) : null}
            <Field id="ab-von" label="Von" required error={fehler.von}>
              <input id="ab-von" className="tw-input" type="date" value={von} aria-required="true" onChange={(e) => setVon(e.target.value)} {...fieldAria('ab-von', fehler.von)} />
            </Field>
            <Field id="ab-bis" label="Bis" required error={fehler.bis}>
              <input id="ab-bis" className="tw-input" type="date" min={von > heute ? von : heute} value={bis} aria-required="true" onChange={(e) => setBis(e.target.value)} {...fieldAria('ab-bis', fehler.bis)} />
            </Field>
            <Field id="ab-vertreter" label="Vertreter" required error={fehler.vertreter}>
              <Auswahlliste id="ab-vertreter" filter value={vertreter} onChange={(e) => setVertreter(e.target.value)} aria-required="true" keineTreffer="Niemand gefunden." eintraege={leute(abwesend)} {...fieldAria('ab-vertreter', fehler.vertreter)} />
            </Field>
          </div>
          <div className="tw-form-row"><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft || !blatt}>Eintragen</button></div>
        </form>
      </div>
    </Card>
  )
}
