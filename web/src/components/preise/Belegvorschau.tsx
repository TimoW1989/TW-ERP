import { feldwert } from '../../lib/format'
import { geldText, offeneAngaben, type Mengenvorteil, type Preisergebnis, type Zuschnittangabe, type Zuschnittware } from '../../lib/preise'
import { MessageStrip } from '../MessageStrip'

/** Material, Endmaß und Oberfläche, wie sie auf dem Beleg stehen; darunter, was noch niemand festgelegt hat. */
export function Warentext({ w }: { w: Zuschnittware }) {
  const offen = offeneAngaben(w)
  return (
    <p>
      <strong>{w.text}</strong><br />
      {feldwert(w.stueck)} Stk, je {feldwert(w.flaecheJeStueckM2)} m² und {feldwert(w.kgJeStueck)} kg{offen.length > 0 ? <span className="tw-caption tw-vk-offen">Nicht festgelegt: {offen.join(', ')}</span> : null}
    </p>
  )
}

/** Woraus der Zuschnitt entsteht und wie viele Zuschnitte bezahlt werden. */
export function Zuschnitttext({ z, waehrung }: { z: Zuschnittangabe; waehrung: string }) {
  const teile = z.zuschnitte * z.teileJeZuschnitt - z.freiePlaetze
  return (
    <p>
      Aus {z.platte ? <>Platte <span className="tw-mono">{z.platte}</span>, </> : 'einer Platte mit '}{feldwert(z.ausgangsdickeMm)} mm{z.abtragMm > 0 ? `, gehobelt auf ${feldwert(z.staerkeMm)} mm` : ''} · {feldwert(z.kgJeZuschnitt)} kg je Zuschnitt{z.abtragMm > 0 ? ' vor dem Hobeln' : ''}
      {z.teileJeZuschnitt > 1 ? <><br />{feldwert(z.zuschnitte)} Zuschnitte für {feldwert(teile)} Teile{z.freiePlaetze > 0 ? `, ${feldwert(z.freiePlaetze)} ${z.freiePlaetze === 1 ? 'Platz bleibt' : 'Plätze bleiben'} frei` : ''}{z.wertJeTeil === null ? '' : ` · je Teil etwa ${geldText(Math.round(z.wertJeTeil * 100) / 100, waehrung)}`}</> : null}
    </p>
  )
}

/** Zuschläge und Mindermenge, als wäre die Position ein Auftrag für sich. Ohne sie bleibt die Fläche leer. */
export function Belegvorschau({ beleg, waehrung }: { beleg: NonNullable<Preisergebnis['beleg']>; waehrung: string }) {
  if (beleg.zeilen.length === 0 && beleg.hinweise.length === 0) return null
  return (
    <section className="tw-vk-beleg" aria-labelledby="vk-beleg-titel">
      <h3 id="vk-beleg-titel" className="tw-label">Als einzelner Auftrag</h3>
      {beleg.zeilen.length > 0 ? (
        <table className="tw-table" aria-labelledby="vk-beleg-titel">
          <thead className="tw-visually-hidden"><tr><th scope="col">Zeile</th><th scope="col">Betrag</th></tr></thead>
          <tbody>
            <tr><td>Warenwert</td><td className="tw-end tw-nowrap">{geldText(beleg.warenwert, waehrung)}</td></tr>
            {beleg.zeilen.map((x) => <tr key={x.art}><td className="tw-cell-wrap">{x.bezeichnung}<span className="tw-caption">{x.rechnung}</span></td><td className="tw-end tw-nowrap">{geldText(x.betrag, waehrung)}</td></tr>)}
            <tr><td><strong>Summe netto</strong></td><td className="tw-end tw-nowrap"><strong>{geldText(beleg.summe, waehrung)}</strong></td></tr>
          </tbody>
        </table>
      ) : null}
      {beleg.hinweise.map((h) => <MessageStrip key={h.text} tone={h.warnung ? 'warning' : 'information'} title={h.warnung ? 'Bitte beachten.' : 'Hinweis.'}>{h.text}</MessageStrip>)}
    </section>
  )
}

/** Interner Hinweis, dass eine größere Menge weniger kostet; die Menge ändert nur der Klick. */
export function Mengenhinweis({ v, einheit, onUebernehmen }: { v: Mengenvorteil; einheit: string; onUebernehmen: () => void }) {
  const menge = `${feldwert(v.menge)} ${einheit}`
  return (
    <MessageStrip tone="information" title={`${menge} kosten insgesamt weniger.`}>
      {geldText(v.gesamtpreis, v.waehrung)}, also {geldText(v.ersparnis, v.waehrung)} gespart, vor Zuschlägen. Nur intern.{' '}
      <button type="button" className="tw-btn" onClick={onUebernehmen}>{menge} übernehmen</button>
    </MessageStrip>
  )
}
