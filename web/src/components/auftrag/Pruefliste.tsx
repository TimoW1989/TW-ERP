import { useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import type { Pruefzeile } from '../../lib/auftrag'
import { entscheidePruefung, PRUEFANLASS } from '../../lib/auftragAenderung'
import { useDarf } from '../../lib/berechtigungen'
import { formatDate } from '../../lib/datum'
import { frageText } from '../../lib/rueckfrage'
import { hrefFor } from '../../lib/router'

/** Bestätigte Positionen, bei denen sich seither eine Sperre oder Vorgabe geändert hat. Jemand entscheidet je Zeile: weiter wie bestätigt oder anhalten. */
export function Pruefzeilen({ zeilen, mitAuftrag, onEntschieden }: { zeilen: readonly Pruefzeile[]; mitAuftrag?: boolean; onEntschieden: () => void }) {
  const darf = useDarf()
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const entscheide = async (z: Pruefzeile, was: 'Weiter' | 'Halt') => {
    let vermerk: string | null = null
    if (was === 'Halt' || z.anlass === 'Artikelsperre') {
      vermerk = await frageText(was === 'Halt' ? { titel: `Auftrag ${z.auftrag}, Position ${z.position} anhalten`, text: 'Bis zum Aufheben lässt sich nichts liefern.', aktion: 'Anhalten', feld: 'Grund', maxLength: 200 }
        : { titel: `Auftrag ${z.auftrag}, Position ${z.position} trotzdem weiterlaufen lassen`, text: z.text, aktion: 'Weiterlaufen lassen', ton: 'normal', feld: 'Warum ist das in Ordnung?', maxLength: 200 })
      if (vermerk === null) return
    }
    if (laeuft) return
    setLaeuft(true)
    setFehler(null)
    try { await entscheidePruefung(z, was, vermerk); onEntschieden() } catch (e) { setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e)) }
    setLaeuft(false)
  }
  return (
    <>
      {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
      <ul className="tw-list-plain tw-vo-pruefung">
        {zeilen.map((z) => {
          const name = `Auftrag ${z.auftrag}, Position ${z.position}`
          const entscheidet = darf('auftrag.auftrag.aendern') || (z.anlass === 'Artikelsperre' && darf('auftrag.klaerung.bearbeiten'))
          return (
            <li key={`${z.auftrag}${z.position}${z.anlass}${z.merkmal}`}>
              <span><strong>{PRUEFANLASS[z.anlass]}</strong>{': '}{mitAuftrag ? <><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: z.auftrag })}>{`Auftrag ${z.auftrag}`}</a>{` ${z.kunde}, `}</> : null}{`Position ${z.position} ${z.bezeichnung}. ${z.text}`}{z.termin ? <span className="tw-caption" data-tag>{` Versand ${formatDate(z.termin)}`}</span> : null}</span>
              {entscheidet ? (
                <span className="tw-vo-entscheiden">
                  <button type="button" className="tw-link" disabled={laeuft} aria-label={`Weiter wie bestätigt, ${name}`} onClick={() => void entscheide(z, 'Weiter')}>Weiter wie bestätigt</button>
                  <button type="button" className="tw-link" disabled={laeuft} aria-label={`Anhalten, ${name}`} onClick={() => void entscheide(z, 'Halt')}>Anhalten …</button>
                </span>
              ) : null}
            </li>
          )
        })}
      </ul>
    </>
  )
}
