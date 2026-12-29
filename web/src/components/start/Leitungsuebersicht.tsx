import type { Ich } from '../../lib/api'
import { useGeladen } from '../../lib/geladen'
import { ladeUebersicht, type Fristlink } from '../../lib/leitung'
import { Heutespalte } from './Heutespalte'

const Zahl = ({ link }: { link: Fristlink }) => (
  <a className={link.dringend ? 'tw-dringend' : undefined} href={link.href} aria-label={link.name} title={link.name}>{link.text}</a>
)

/** Startseite für die Leitung: je Bereich, was überfällig ist, was diese Woche ansteht und bei wem es liegt; jede Zahl öffnet ihre Liste. */
export function Leitungsuebersicht({ ich }: { ich: Ich }) {
  return (
    <Heutespalte id="leitung-titel" titel="Fristen im Betrieb" als="section" klasse="tw-heute-fristen" geladen={useGeladen(ladeUebersicht, ich)}
      leer={(z) => (z.length === 0 ? 'Nichts überfällig, diese Woche läuft nichts ab.' : null)}>
      {(zeilen) => zeilen.map((z) => (
        <li key={z.bezeichnung} className="tw-frist">
          <h3>{z.bezeichnung}</h3>
          <p>{z.zahlen.map((l) => <Zahl key={l.name} link={l} />)}</p>
          {z.bei.length > 0 ? (
            <p className="tw-frist-bei"><span>bei</span>{z.bei.map((l) => <Zahl key={l.name} link={l} />)}{z.weitere > 0 ? <span>{`und ${z.weitere} weiteren`}</span> : null}</p>
          ) : null}
        </li>
      ))}
    </Heutespalte>
  )
}
