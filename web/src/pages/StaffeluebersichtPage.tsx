import { useEffect, useEffectEvent, useState } from 'react'
import { fortschrittText } from '../components/anfrage/Fortschrittsbalken'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { fehlertext } from '../lib/api'
import { getStaffeluebersicht, POSITIONSSTATUS, POSITIONSTON, staffelCsvUrl, type Staffeluebersicht } from '../lib/anfragen'
import { formatDate } from '../lib/datum'
import { formatCurrency, formatNumber } from '../lib/format'
import type { Route } from '../lib/router'

/** Alle Positionen mit allen Staffelpreisen auf einer Seite; offene und nicht machbare sind ausgewiesen, Einmalkosten stehen getrennt. Export als CSV. */
export function StaffeluebersichtPage({ nummer, onOpen }: { nummer: number; onOpen: (r: Route) => void }) {
  const [u, setU] = useState<Staffeluebersicht | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getStaffeluebersicht(nummer, ctrl.signal).then(setU, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [nummer])
  const zurueck = () => onOpen({ page: 'anfrage', nummer })
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key !== 'F3') return
    e.preventDefault()
    zurueck()
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  const einmalig = u?.zeilen.reduce((s, z) => s + z.einmalkosten.reduce((t, e) => t + e.angebotswert, 0), 0) ?? 0
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{`Staffelübersicht Anfrage ${nummer}`}</h1>
          <p className="tw-objhead-sub">{u ? [u.kunde, u.kundenreferenz, u.angebotsfrist ? `Angebot bis ${formatDate(u.angebotsfrist)}` : null, fortschrittText(u.fortschritt)].filter(Boolean).join(' · ') : 'wird geladen …'}</p>
        </div>
        <div className="tw-objhead-actions">
          {u ? <a className="tw-btn tw-btn-emphasized" href={staffelCsvUrl(nummer)} download>Als CSV speichern</a> : null}
          <button type="button" className="tw-btn tw-btn-transparent" onClick={zurueck}>Zur Anfrage <span className="tw-btn-key" aria-hidden="true">F3</span></button>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Staffelübersicht nicht geladen.">{fehler}</MessageStrip> : null}
        {u && !u.fortschritt.allesEntschieden ? <MessageStrip tone="warning" title="Noch nicht vollständig.">Offene, nicht freigegebene und zurückgefragte Positionen sind gekennzeichnet; die Preise gelten erst mit der Freigabe.</MessageStrip> : null}
        {u ? (
          <section className="tw-card" aria-labelledby="an-staffel-titel">
            <h2 id="an-staffel-titel" className="tw-visually-hidden">Preise je Menge</h2>
            <div className="tw-tabelle-region" tabIndex={0} role="region" aria-labelledby="an-staffel-titel">
              <table className="tw-table tw-an-positionen" aria-labelledby="an-staffel-titel">
                <thead>
                  <tr>
                    <th scope="col" className="tw-end">Pos.</th>
                    <th scope="col">Zeichnung, Index</th>
                    <th scope="col">Bezeichnung</th>
                    <th scope="col">Status</th>
                    <th scope="col" className="tw-end">je Stk</th>
                    {u.mengen.map((m) => <th key={m} scope="col" className="tw-end">{`${formatNumber(m, 0)} Stk`}</th>)}
                    <th scope="col" className="tw-end">Einmalkosten</th>
                    <th scope="col">Termin</th>
                  </tr>
                </thead>
                <tbody>
                  {u.zeilen.map((z) => (
                    <tr key={z.position}>
                      <td className="tw-end">{z.position}</td>
                      <td><span className="tw-mono">{z.zeichnungsnummer}</span>{` ${z.index}`}</td>
                      <td className="tw-cell-wrap">{z.bezeichnung}{z.werkstoff ? <span className="tw-an-zusatz">{z.werkstoff}</span> : null}</td>
                      <td className="tw-cell-wrap"><StatusBadge tone={POSITIONSTON[z.status]}>{POSITIONSSTATUS[z.status]}</StatusBadge>{z.hinweis ? <span className="tw-an-zusatz">{z.hinweis}</span> : null}</td>
                      <td className="tw-end">{formatNumber(z.preiseinheit, 0)}</td>
                      {u.mengen.map((m) => {
                        const p = z.preise.find((x) => x.menge === m)
                        return <td key={m} className={`tw-end${z.vorlaeufig ? ' tw-muted' : ''}`}>{p ? formatCurrency(p.preisJePreiseinheit) : '–'}</td>
                      })}
                      <td className="tw-end">
                        {z.einmalkosten.length ? z.einmalkosten.map((e) => <span key={e.bezeichnung} className="tw-an-einmal">{formatCurrency(e.angebotswert)}<span className="tw-an-zusatz">{e.bezeichnung}{e.eigentum === 'Kunde' ? ', Kundeneigentum' : ''}</span></span>) : '–'}
                      </td>
                      <td>{[z.wunschtermin ? formatDate(z.wunschtermin) : null, z.lieferzeitAt !== null ? `${z.lieferzeitAt} AT` : null].filter(Boolean).join(', ') || '–'}</td>
                    </tr>
                  ))}
                  {u.zeilen.length === 0 ? <tr><td colSpan={7 + u.mengen.length} className="tw-muted">Die Anfrage hat noch keine Positionen.</td></tr> : null}
                </tbody>
              </table>
            </div>
            <p className="tw-caption tw-caption-inset">{`Verkaufspreise ohne Einmalkosten${einmalig > 0 ? `; Einmalkosten zusammen ${formatCurrency(einmalig)}` : ''}. AT = unsere Lieferzeit in Arbeitstagen.`}</p>
          </section>
        ) : null}
      </div>
    </div>
  )
}
