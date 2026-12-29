import type { Ich } from '../../lib/api'
import { aufgabenziel, fristText, getAufgaben } from '../../lib/aufgaben'
import { formatNumber } from '../../lib/format'
import { useGeladen } from '../../lib/geladen'
import { hrefFor } from '../../lib/router'
import { HEUTE_ZEILEN, Heutespalte } from './Heutespalte'

const lade = (signal: AbortSignal) => getAufgaben({ groesse: HEUTE_ZEILEN }, signal)

/** Startseite: die dringendsten eigenen Aufgaben mit direktem Weg zum Objekt. */
export function Aufgabenvorrat({ ich }: { ich: Ich }) {
  return (
    <Heutespalte id="vorrat-titel" titel="Meine Aufgaben" klasse="tw-vorrat" geladen={useGeladen(lade, ich)}
      leer={(l) => (l.treffer === 0 ? 'Nichts offen.' : null)}
      kopf={(l) => <a className="tw-link" href={hrefFor({ page: 'aufgaben' })}>{l.treffer > l.zeilen.length ? `Alle ${formatNumber(l.treffer, 0)} anzeigen` : 'Zur Liste'}</a>}>
      {(l) => l.zeilen.map((a) => {
        const text = `${a.typBezeichnung}: ${a.objekt ?? a.schluessel}`
        return (
          <li key={a.id}>
            <a className="tw-zeile" href={hrefFor(aufgabenziel(a) ?? { page: 'aufgaben' })} title={a.text ? `${text}\n${a.text}` : text}>
              <span className={a.ueberfaellig ? 'tw-zeile-vorn tw-dringend' : 'tw-zeile-vorn'}>{a.ueberfaellig ? 'überfällig' : fristText(a.frist)}</span>
              <span className="tw-zeile-text">{text}</span>
            </a>
          </li>
        )
      })}
    </Heutespalte>
  )
}
