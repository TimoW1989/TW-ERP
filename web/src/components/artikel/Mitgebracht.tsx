import { useEffect } from 'react'
import { nimmMit, vergleicheMitgebracht, type Mitgebracht } from '../../lib/dubletten'
import { artikelformularAus, type Artikel, type ArtikelFormular } from '../../lib/material'
import { MessageStrip } from '../MessageStrip'

/** Am vorhandenen Artikel statt einer Dublette: was in der Anlage eingegeben war, was hier fehlt und was abweicht. */
export function Mitgebrachtes({ m, artikel, onFuellen, onZurueck, onSchliessen }: {
  m: Mitgebracht
  artikel: Artikel
  /** Leere Felder ergänzen; fehlt ohne Recht zum Ändern. */
  onFuellen?: (werte: Partial<ArtikelFormular>) => void
  onZurueck: () => void
  onSchliessen: () => void
}) {
  // Der Knopf in der Anlage steht weit unten, und die Seite behält ihre Lage: Der Hinweis soll zu sehen sein.
  useEffect(() => {
    const r = requestAnimationFrame(() => document.querySelector('main:not([hidden])')?.scrollTo?.({ top: 0 }))
    return () => cancelAnimationFrame(r)
  }, [])
  const { leer, anders, index } = vergleicheMitgebracht(m.form, artikelformularAus(artikel), artikel.indizes.map((i) => i.index))
  return (
    <MessageStrip tone="information" title="Vorhandener Artikel statt eines neuen." onClose={() => { nimmMit(null); onSchliessen() }}
      actions={(
        <>
          {leer.length && onFuellen ? <button type="button" className="tw-btn" onClick={() => onFuellen(Object.fromEntries(leer.map((x) => [x.feld, x.wert])))}>Leere Felder füllen</button> : null}
          <button type="button" className="tw-btn" onClick={onZurueck}>Zurück zur Anlage</button>
        </>
      )}>
      {leer.length + anders.length === 0 && !index ? 'Ihre Eingaben stehen hier schon.' : null}
      <ul className="tw-punkte">
        {leer.length ? <li>{`Fehlt hier: ${leer.map((x) => `${x.name} ${x.wert}`).join(', ')}`}</li> : null}
        {anders.length ? <li>{`Anders eingegeben: ${anders.map((x) => `${x.name} ${x.neu} (hier ${x.vorhanden || 'leer'})`).join(', ')}`}</li> : null}
        {index ? <li>{`Index ${index} fehlt; unter „Neuer Index“ ist er eingetragen.`}</li> : null}
      </ul>
    </MessageStrip>
  )
}
