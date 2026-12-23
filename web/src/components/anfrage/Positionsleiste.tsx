import { bekanntText, istOffen, POSITIONSSTATUS, POSITIONSTON, type Anfragemappe, type Position } from '../../lib/anfragen'
import { StatusBadge } from '../StatusBadge'

/**
 * Zeile über der Kalkulation einer Position: wo man in der Anfrage steht, was zur Position zu wissen ist, und die Befehle dazu.
 */
export function Positionsleiste({ mappe, position: p, fremd, onBlaettern, onUebernehmen, onRueckfrage, onNichtMachbar, onGesehen, onOeffnen, zeichnung, onZeichnung, sperre }: {
  mappe: Anfragemappe
  position: Position
  fremd: boolean
  onBlaettern: (richtung: 1 | -1) => void
  onUebernehmen: () => void
  onRueckfrage: () => void
  onNichtMachbar: () => void
  onGesehen: () => void
  onOeffnen: () => void
  /** Zeichnung daneben: gezeigt oder nicht; null ohne Recht auf Dokumente. */
  zeichnung: boolean | null
  onZeichnung: () => void
  sperre: boolean
}) {
  const i = mappe.positionen.findIndex((x) => x.id === p.id)
  const offen = mappe.positionen.filter(istOffen).length
  const fertig = p.status === 'NichtMachbar'
  return (
    <div className="tw-an-leiste" role="group" aria-label={`Position ${p.position} der Anfrage ${mappe.nummer}`}>
      <span className="tw-an-leiste-weg">
        <button type="button" className="tw-btn tw-btn-transparent" title="Vorige Position (Alt+↑)" aria-label="Vorige Position" disabled={i <= 0} onClick={() => onBlaettern(-1)}>↑</button>
        <button type="button" className="tw-btn tw-btn-transparent" title="Nächste Position (Alt+↓)" aria-label="Nächste Position" disabled={i >= mappe.positionen.length - 1} onClick={() => onBlaettern(1)}>↓</button>
        <strong>{`Position ${p.position} von ${mappe.positionen.length}`}</strong>
        <span className="tw-muted">{`${mappe.kunde}${offen > 0 ? `, noch ${offen} offen` : ', keine mehr offen'}`}</span>
      </span>
      <StatusBadge tone={POSITIONSTON[p.status]}>{POSITIONSSTATUS[p.status]}</StatusBadge>
      {p.bearbeiter ? <span className="tw-caption">{`Bearbeiter: ${p.bearbeiter}`}</span> : null}
      <span className="tw-an-leiste-knoepfe">
        {zeichnung === null ? null : <button type="button" className="tw-btn" aria-pressed={zeichnung} onClick={onZeichnung}>Zeichnung <span className="tw-btn-key" aria-hidden="true">F9</span></button>}
        {fremd ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={sperre} onClick={onUebernehmen}>Übernehmen</button> : null}
        {fertig && !fremd ? <button type="button" className="tw-btn" disabled={sperre} onClick={onOeffnen}>Wieder öffnen</button> : null}
        {p.rueckfrage?.antwortNeu ? <button type="button" className="tw-btn" disabled={sperre} onClick={onGesehen}>Antwort gelesen</button> : null}
        {!fertig && !p.rueckfrage?.offen ? <button type="button" className="tw-btn" disabled={sperre} onClick={onRueckfrage}>Rückfrage</button> : null}
        {!fertig && !fremd && p.status !== 'Freigegeben' ? <button type="button" className="tw-btn" disabled={sperre} onClick={onNichtMachbar}>Nicht machbar</button> : null}
      </span>
      {p.rueckfrage?.offen ? <span className="tw-an-leiste-text tw-an-warnung">{`Rückfrage offen: ${p.rueckfrage.text}`}</span> : null}
      {p.rueckfrage?.antwort && !p.rueckfrage.offen ? <span className={`tw-an-leiste-text${p.rueckfrage.antwortNeu ? ' tw-an-antwort' : ''}`}>{`Antwort${p.rueckfrage.antwortVon ? ` von ${p.rueckfrage.antwortVon}` : ''}: ${p.rueckfrage.antwort}`}</span> : null}
      {p.ablehnung ? <span className="tw-an-leiste-text tw-an-ablehnung">{`Nicht machbar: ${p.ablehnung}`}</span> : null}
      {p.bemerkung ? <span className="tw-an-leiste-text">{`Bemerkung: ${p.bemerkung}`}</span> : null}
      {p.kalkulation === null && p.bekannt && p.bekannt.index?.toLowerCase() !== p.index.toLowerCase() ? <span className="tw-an-leiste-text">{bekanntText(p.bekannt, p.index)}</span> : null}
    </div>
  )
}
