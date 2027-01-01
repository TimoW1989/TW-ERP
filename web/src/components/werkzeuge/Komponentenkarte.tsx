import { useState } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { hrefFor } from '../../lib/router'
import { ZUSTAND, ZUSTANDSTON, stueck, type Bezug, type Buchungsart, type Komponente } from '../../lib/werkzeuge'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Buchungsdialog } from './Buchungsdialog'

const KNOEPFE: readonly { art: Buchungsart; text: string; fertig: string }[] = [
  { art: 'Entnahme', text: 'Entnehmen', fertig: 'entnommen' }, { art: 'Rueckgabe', text: 'Zurückgeben', fertig: 'zurückgegeben' }, { art: 'Bruch', text: 'Gebrochen', fertig: 'als gebrochen gemeldet' }, { art: 'Verschleiss', text: 'Verschlissen', fertig: 'als verschlissen gemeldet' },
]

/** Ein gescanntes Fach: wo es liegt und die vier Buchungen der Ausgabe. */
export function Komponentenkarte({ k, bezug, zurueckText, onGebucht, onStand, onZurueck }: { k: Komponente; bezug: Bezug | null; zurueckText: string; onGebucht: (k: Komponente, text: string) => void; onStand: () => void; onZurueck: () => void }) {
  const darf = useDarf()
  const [art, setArt] = useState<Buchungsart | null>(null)
  const leer = !k.bestand.some((b) => b.menge > 0 && b.zustand !== 'BeimSchleifer')
  return (
    <section className="tw-card tw-rm-karte" aria-labelledby="rz-titel">
      <div className="tw-rm-kopf"><div><h2 id="rz-titel" className="tw-rm-titel">{[k.bezeichnung, k.kurztext].filter(Boolean).join(' ')}</h2><p className="tw-mono">{k.nummer}</p></div></div>
      {k.gesperrt ? <MessageStrip tone="warning">Dieses Werkzeug wird nicht mehr verwendet.</MessageStrip> : null}
      {k.bestand.length === 0 ? <p>Im Schrank ist keines mehr.</p> : (
        <ul className="tw-list-plain tw-wz-bestand" aria-label="Bestand">{k.bestand.map((b) => <li key={`${b.lagerortId}${b.zustand}`}><span className="tw-wz-ort">{b.lagerort}</span><StatusBadge tone={ZUSTANDSTON[b.zustand]}>{ZUSTAND[b.zustand]}</StatusBadge><strong className="tw-wz-menge">{stueck(b.menge)}</strong></li>)}</ul>
      )}
      {darf('werkzeuge.bestand.buchen') ? <div className="tw-rm-knoepfe" role="group" aria-label="Was tun?">{KNOEPFE.map((x, i) => <button key={x.art} type="button" className={`tw-btn tw-rm-knopf${i === 0 ? ' tw-btn-emphasized tw-rm-haupt' : ''}`} disabled={leer && x.art === 'Entnahme'} onClick={() => setArt(x.art)}>{x.text}</button>)}</div> : null}
      <div className="tw-rm-knoepfe"><a className="tw-btn tw-rm-knopf" href={hrefFor({ page: 'werkzeugkomponente', nummer: k.nummer, nurAnzeigen: true })}>Alle Angaben</a><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>{zurueckText}</button></div>
      {art ? <Buchungsdialog key={art} k={k} art={art} letzterPlatz={null} bezug={bezug} onAbbruch={() => setArt(null)} onStand={onStand} onGebucht={(neu, menge) => { const fertig = KNOEPFE.find((x) => x.art === art)?.fertig ?? 'gebucht'; setArt(null); onGebucht(neu, `${stueck(menge)} ${fertig}.`) }} /> : null}
    </section>
  )
}
