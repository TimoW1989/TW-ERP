import { anzeigewert, type Kopffeld, type Kopflage } from '../../lib/anfragetext'
import { angebote, zuPruefen } from '../../lib/zeichnungen'

/** Unter einem Kopffeld: woher der Wert stammt, ob er einen Blick braucht und was sonst noch in der Nachricht steht. */
export function Textangebot({ feld, name, lage, wert, onWahl }: { feld: Kopffeld; name: string; lage: Kopflage | undefined; wert: string; onWahl: (wert: string) => void }) {
  if (!lage) return null
  const [pruefen, zurWahl] = [zuPruefen(lage, wert), angebote(lage, wert)]
  const gelesen = lage.wert !== null && lage.wert === wert
  if (!pruefen && !zurWahl.length && !gelesen) return null
  return (
    <span id={`an-${feld}-lage`} className="tw-an-lage">
      {pruefen && wert ? <span className="tw-an-warnung">bitte prüfen</span> : null}
      {gelesen ? <span className="tw-muted">{lage.pruefen ?? lage.quelle}</span> : null}
      {zurWahl.slice(0, 3).map((a) => (
        <button key={a.wert} type="button" tabIndex={-1} className="tw-an-angebot" title={a.hinweis} aria-label={`${name}: ${anzeigewert(feld, a.wert)} übernehmen. ${a.hinweis}`} onClick={() => onWahl(a.wert)}>{anzeigewert(feld, a.wert)}?</button>
      ))}
    </span>
  )
}
