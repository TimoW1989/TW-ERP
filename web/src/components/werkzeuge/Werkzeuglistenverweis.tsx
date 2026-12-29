import { useDarf } from '../../lib/berechtigungen'
import { hrefFor } from '../../lib/router'

/** Werkzeugliste am Arbeitsgang als Verweis auf WZ23. Der Arbeitsgang kennt auch freie Texte; die bleiben Text (oder fehlen mit `ohneText`). */
export function Werkzeuglistenverweis({ nummer, vorsatz, ohneText = false }: { nummer: string; vorsatz: string; ohneText?: boolean }) {
  const darf = useDarf()
  const liste = nummer.trim().toUpperCase()
  if (!/^WL-\d{5,}$/.test(liste) || !darf('werkzeuge.stamm.sehen')) return ohneText ? null : <>{vorsatz}{nummer}</>
  return <a className="tw-link" href={hrefFor({ page: 'werkzeugliste', nummer: liste, nurAnzeigen: true })}>{vorsatz}{liste}</a>
}
