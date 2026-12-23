import { useState } from 'react'
import { fehlertext } from '../../lib/api'
import { formatDate, formatTag } from '../../lib/datum'
import { nimmZurueck, uebernimm, type Uebernahmestand } from '../../lib/einsatzpreise'
import { geldText, jeText } from '../../lib/preise'
import { bestaetige } from '../../lib/rueckfrage'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'

/** Einmalige Übernahme der bisherigen Richtpreise: Vorschau, Bestätigen, Zurücknehmen. Bis dahin rechnet die Kalkulation mit ihnen weiter. */
export function Uebernahmekarte({ stand, aendern, onStand, onVeraltet }: { stand: Uebernahmestand; aendern: boolean; onStand: (s: Uebernahmestand) => void; onVeraltet: () => void }) {
  const [laeuft, setLaeuft] = useState(false)
  const [fehler, setFehler] = useState<string | null>(null)
  const { lauf } = stand
  const fuehre = async (was: () => Promise<Uebernahmestand>) => {
    setLaeuft(true)
    setFehler(null)
    try { onStand(await was()) } catch (e) { setFehler(fehlertext(e)); onVeraltet() } finally { setLaeuft(false) }
  }
  const zurueck = async () => {
    if (lauf && await bestaetige({ titel: 'Übernahme zurücknehmen?', text: `Die ${lauf.anzahl} übernommenen Preise werden entfernt, und es gelten wieder die bisherigen Richtpreise. Kalkulationen ändern sich dadurch nicht.`, aktion: 'Zurücknehmen' })) await fuehre(() => nimmZurueck(lauf))
  }
  const meldung = fehler ? <MessageStrip tone="negative" title="Nicht ausgeführt.">{fehler}</MessageStrip> : null
  if (stand.offen) {
    const fremd = stand.zeilen.filter((z) => !z.bekannt).length
    return (
      <Card title="Bisherige Richtpreise übernehmen" id="card-uebernahme" actions={aendern ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void fuehre(() => uebernimm(stand.zeilen))}>{`${stand.zeilen.length} Preise übernehmen`}</button> : null}>
        {meldung}
        <div className="tw-card-note">
          <p>Noch rechnet die Kalkulation mit diesen Preisen. Nach dem Übernehmen gelten sie unverändert hier weiter und lassen sich nur noch hier pflegen. Die bisherigen Werte bleiben unter „Richtpreise Material“ lesbar.</p>
          {fremd > 0 ? <p className="tw-caption">{`${fremd === 1 ? 'Ein Werkstoff steht' : `${fremd} Werkstoffe stehen`} nicht mehr im Stamm; der Preis geht trotzdem mit.`}</p> : null}
        </div>
        <div className="tw-tabelle-region">
          <table className="tw-table" aria-labelledby="card-uebernahme">
            <thead><tr><th scope="col" className="tw-col-key">Werkstoff</th><th scope="col">Bezeichnung</th><th scope="col" className="tw-end">Preis</th><th scope="col">Gültig ab</th></tr></thead>
            <tbody>
              {stand.zeilen.map((z) => <tr key={z.werkstoff}><td className="tw-mono">{z.werkstoff}</td><td>{z.bezeichnung ?? 'nicht mehr im Stamm'}</td><td className="tw-end">{`${geldText(z.preis, 'EUR')} je ${jeText(1, z.einheit)}`}</td><td>{formatDate(z.stand)}</td></tr>)}
            </tbody>
          </table>
        </div>
      </Card>
    )
  }
  if (!lauf || (lauf.gesperrt && !fehler)) return null
  return (
    <>
      {meldung}
      <MessageStrip tone="information" title={`${lauf.anzahl} Richtpreise übernommen.`} actions={aendern && !lauf.gesperrt ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void zurueck()}>Übernahme zurücknehmen</button> : undefined}>
        {`${formatTag(lauf.erstelltAm)} von ${lauf.erstelltVon}. Zurücknehmen geht, solange hier noch nichts geändert ist.`}
      </MessageStrip>
    </>
  )
}
