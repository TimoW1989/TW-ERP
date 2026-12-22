import { useState } from 'react'
import { fehlertext } from '../../lib/api'
import { sucheCharge } from '../../lib/auswahlsuche'
import { adresszeile, pruefeRezyklatFuerKunde, type Adresse, type Rezyklatpruefung } from '../../lib/partner'
import { Auswahlliste } from '../Auswahlliste'
import { Field } from '../Field'
import { MessageStrip } from '../MessageStrip'
import { Partnerwahl } from './Partnerwahl'

const CHARGENSPALTEN = [{ kopf: 'Charge', mono: true }, { kopf: 'Artikel' }, { kopf: 'Rest', ende: true }]

/**
 * „Darf diese Charge an diesen Kunden?“ mit der wirksamen Rezyklatvorgabe. Eine Seite steht fest: am Partner der Kunde (gefragt wird die
 * Charge), an der Charge die Charge (gefragt wird der Kunde).
 */
export function Kundenpruefung({ kunde: fest, charge: festeCharge, adressen = [] }: { kunde?: string; charge?: string; adressen?: readonly Adresse[] }) {
  const [kunde, setKunde] = useState('')
  const [charge, setCharge] = useState('')
  const [lieferadresse, setLieferadresse] = useState('')
  const [befund, setBefund] = useState<Rezyklatpruefung | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const pruefe = async (k: string, c: string, a: string) => {
    setBefund(null)
    setFehler(null)
    if (!k.trim() || !c.trim()) return
    try { setBefund(await pruefeRezyklatFuerKunde(k.trim(), c.trim(), a)) } catch (e) { setFehler(fehlertext(e)) }
  }
  const lieferadressen = adressen.filter((a) => (a.art === 'Liefer' || a.art === 'Haupt') && !a.nichtMehrVerwenden)
  return (
    <div className="tw-form">
      <div className="tw-form-grid">
        {fest === undefined
          ? <Partnerwahl id="kp-kunde" label="Für Kunden prüfen" rolle="Kunde" anlegen={false} value={kunde} onChange={(k) => { setKunde(k); void pruefe(k, festeCharge ?? '', '') }} />
          : (
            <Field id="kp-charge" label="Charge für diesen Kunden prüfen">
              <Auswahlliste id="kp-charge" freitext lade={sucheCharge} spalten={CHARGENSPALTEN} value={charge} maxLength={20} keineTreffer="Keine Charge gefunden." onChange={(e) => { setCharge(e.target.value); setBefund(null) }} onUebernommen={(c) => void pruefe(fest, c, lieferadresse)} />
            </Field>
          )}
        {fest !== undefined && lieferadressen.length > 1 ? (
          <Field id="kp-adresse" label="Lieferadresse">
            <Auswahlliste id="kp-adresse" leer="nicht festgelegt" value={lieferadresse} onChange={(e) => { setLieferadresse(e.target.value); void pruefe(fest, charge, e.target.value) }}
              eintraege={lieferadressen.map((a) => ({ wert: String(a.nummer), text: `${a.nummer} · ${a.bezeichnung ?? adresszeile(a)}` }))} />
          </Field>
        ) : null}
      </div>
      {fehler ? <MessageStrip tone="negative" title="Nicht geprüft.">{fehler}</MessageStrip> : null}
      {befund ? (
        <MessageStrip tone={!befund.zulaessig ? 'negative' : befund.hinweis ? 'warning' : 'positive'} title={befund.zulaessig ? 'Darf an diesen Kunden.' : 'Darf nicht an diesen Kunden.'} onClose={() => setBefund(null)}>
          {befund.begruendung}{befund.vorgabe ? ` Vorgabe „${befund.vorgabe.wertText}“ ${befund.vorgabe.herkunft}.` : ''}{befund.hinweis ? ` ${befund.hinweis}` : ''}
        </MessageStrip>
      ) : null}
    </div>
  )
}
