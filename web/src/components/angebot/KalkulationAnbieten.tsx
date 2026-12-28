import { useEffect, useState } from 'react'
import { angebotskennung, getKalkulationsziele, holeKalkulation, type Kalkulationsziel } from '../../lib/angebot'
import { legeAusKalkulationAn } from '../../lib/angebotAnlegen'
import { ApiError, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import type { Route } from '../../lib/router'
import { meldeNachWechsel } from '../../lib/seitenmeldung'
import { Dialog } from '../Dialog'
import { MessageStrip } from '../MessageStrip'
import { Partnerwahl } from '../partner/Partnerwahl'

const text = (e: unknown) => (e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e))

/**
 * „Angebot erstellen“ an der freigegebenen Kalkulation. Steht der Kunde im Stamm und hat er keinen Entwurf, genügt ein Klick; sonst fragt ein Dialog nach Kunde und Ziel.
 */
export function KalkulationAnbieten({ nummer, gesperrt, onOpen, onFehler }: { nummer: number; gesperrt: boolean; onOpen: (r: Route) => void; onFehler: (text: string) => void }) {
  const darf = useDarf()
  const [ziel, setZiel] = useState<Kalkulationsziel | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const entwuerfe = darf('angebot.angebot.aendern')
  if (!darf('angebot.angebot.anlegen')) return null
  const beginne = async () => {
    if (laeuft) return
    setLaeuft(true)
    try {
      const z = await getKalkulationsziele(nummer)
      if (z.grund) onFehler(z.grund)
      else if (z.partner !== null && (z.entwuerfe.length === 0 || !entwuerfe)) {
        const neu = await legeAusKalkulationAn(nummer, { partner: null, name: null })
        if (neu) { onOpen(neu); return }
      } else setZiel(z)
    } catch (e) { onFehler(text(e)) }
    setLaeuft(false)
  }
  return (
    <>
      <button type="button" className="tw-btn" disabled={gesperrt || laeuft} onClick={() => void beginne()}>Angebot erstellen</button>
      {ziel ? <Zieldialog nummer={nummer} vorgabe={ziel} mitEntwuerfen={entwuerfe} onAbbruch={() => setZiel(null)} onOpen={onOpen} /> : null}
    </>
  )
}

function Zieldialog({ nummer, vorgabe, mitEntwuerfen, onAbbruch, onOpen }: { nummer: number; vorgabe: Kalkulationsziel; mitEntwuerfen: boolean; onAbbruch: () => void; onOpen: (r: Route) => void }) {
  const [partner, setPartner] = useState(vorgabe.partner ?? '')
  const [name, setName] = useState('')
  const [ziele, setZiele] = useState<{ partner: string; entwuerfe: Kalkulationsziel['entwuerfe'] }>({ partner, entwuerfe: vorgabe.entwuerfe })
  const [gewaehlt, setGewaehlt] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    if (!partner || ziele.partner === partner) return
    const ctrl = new AbortController()
    getKalkulationsziele(nummer, partner, ctrl.signal).then((z) => setZiele({ partner, entwuerfe: z.entwuerfe }), (e: unknown) => { if (!ctrl.signal.aborted) setFehler(text(e)) })
    return () => ctrl.abort()
  }, [nummer, partner, ziele.partner])
  const entwuerfe = mitEntwuerfen && partner && ziele.partner === partner ? ziele.entwuerfe : []
  const entwurf = entwuerfe.find((e) => e.id === gewaehlt)
  const bereit = !laeuft && Boolean(partner || name || vorgabe.kunde)
  const uebernimm = async () => {
    if (!bereit) return
    setLaeuft(true)
    setFehler(null)
    try {
      if (entwurf) {
        const a = await holeKalkulation(entwurf, nummer)
        meldeNachWechsel(`Kalkulation ${nummer} übernommen.`, `Sie steht als letzte Position in Angebot ${angebotskennung(a)}.`)
        onOpen({ page: 'angebot', nummer: a.nummer, version: a.versionsnummer })
        return
      }
      const neu = await legeAusKalkulationAn(nummer, { partner: partner || null, name: name || null })
      if (neu) { onOpen(neu); return }
    } catch (e) { setFehler(text(e)) }
    setLaeuft(false)
  }
  return (
    <Dialog id="ka-anbieten" formular titel={`Kalkulation ${nummer} anbieten`} onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void uebernimm() }}>
        {fehler ? <MessageStrip tone="negative" title="Nicht übernommen.">{fehler}</MessageStrip> : null}
        <Partnerwahl id="ka-anbieten-kunde" label="Kunde" rolle="Kunde" required={!vorgabe.kunde} value={partner} hint={vorgabe.kunde && !partner ? `Leer: „${vorgabe.kunde}“ aus der Kalkulation, ohne Stammsatz` : 'Wählen oder nur den Namen eintippen'} disabled={laeuft} onChange={(nr) => { setPartner(nr); setGewaehlt('') }} onText={setName} />
        {entwuerfe.length > 0 ? (
          <fieldset className="tw-va-wahl">
            <legend className="tw-label">Wohin?</legend>
            <label className="tw-check"><input type="radio" name="ka-ziel" checked={!entwurf} onChange={() => setGewaehlt('')} />Neues Angebot</label>
            {entwuerfe.map((e) => (
              <label key={e.id} className="tw-check"><input type="radio" name="ka-ziel" checked={e.id === gewaehlt} onChange={() => setGewaehlt(e.id)} />
                {`Entwurf ${angebotskennung(e)}, ${e.positionen === 1 ? '1 Position' : `${e.positionen} Positionen`}${e.kundenreferenz ? `, ${e.kundenreferenz}` : ''}`}</label>
            ))}
          </fieldset>
        ) : null}
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" data-startfokus aria-disabled={!bereit || undefined}>{entwurf ? 'In Angebot übernehmen' : 'Angebot erstellen'}</button>
        </div>
      </form>
    </Dialog>
  )
}
