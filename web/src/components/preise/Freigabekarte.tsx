import { formatDate } from '../../lib/datum'
import { feldwert, formatNumber } from '../../lib/format'
import { geldText, jeText, PREISBASIS } from '../../lib/preise'
import type { Freigabeansicht, Preisvergleich, Vereinbarung } from '../../lib/preispflege'
import { zeitpunkt } from '../../lib/protokoll'
import { Card } from '../Card'
import { MessageStrip } from '../MessageStrip'

/** „5,2 % darunter“: nach oben gerundet, damit 5,04 % nicht wie die Grenze von 5 % aussieht. */
function abweichung(s: Preisvergleich): string {
  if (s.abweichungProzent === null) return s.unklar ? 'nicht vergleichbar' : 'kein Standardpreis'
  if (s.abweichungProzent === 0) return 'gleich'
  return s.abweichungProzent > 0 ? `${formatNumber(Math.ceil(s.abweichungProzent * 10 - 1e-9) / 10, 1)} % darunter` : `${formatNumber(-s.abweichungProzent, 1)} % darüber`
}

/** Wie der vereinbarte Preis zum Standardpreis steht und wer entschieden hat. Ohne Auffälligkeit erscheint nichts. */
export function Freigabekarte({ ansicht, v }: { ansicht: Freigabeansicht; v: Vereinbarung }) {
  const { stufen, hinweis, warumNicht, grenze } = ansicht
  if (v.freigabe === undefined || v.freigabe === 'Bestand' || v.freigabe === 'Frei' || v.freigabe === 'OhneStandardpreis') return null
  const wartet = v.freigabe === 'Wartet' && v.stand !== 'Zurueckgezogen'
  const mitBisher = stufen.some((s) => s.bisher !== null || s.bisherAus !== null)
  const am = v.freigabeAm ? ` am ${zeitpunkt(v.freigabeAm)}` : ''
  return (
    <>
      {wartet && hinweis ? <MessageStrip tone="warning" title="Wartet auf Freigabe.">{hinweis}</MessageStrip> : null}
      {warumNicht ? <MessageStrip tone="information" title="Du entscheidest hier nicht.">{warumNicht}</MessageStrip> : null}
      {v.freigabe === 'Zurueckgegeben' ? <MessageStrip tone="warning" title={`Zurückgegeben von ${v.freigabeVon}${am}.`}>{v.rueckgabegrund}</MessageStrip> : null}
      <Card title={wartet ? 'Zur Entscheidung' : 'Freigabe'} id="card-vb-freigabe">
      {stufen.length > 0 ? (
        <div className="tw-tabelle-region">
          <table className="tw-table" aria-label={`Vergleich mit dem Standardpreis, Preise je ${jeText(v.preismenge, v.einheit)}`}>
            <thead>
              <tr>
                <th scope="col" className="tw-end">ab Menge</th>
                <th scope="col" className="tw-end">Standardpreis</th>
                <th scope="col" className="tw-end">vereinbart</th>
                <th scope="col" className="tw-end">Abweichung</th>
                {mitBisher ? <th scope="col" className="tw-end">bisher</th> : null}
              </tr>
            </thead>
            <tbody>
              {stufen.map((s) => (
                <tr key={s.abMenge}>
                  <td className="tw-end">{feldwert(s.abMenge)} {PREISBASIS[v.einheit]}</td>
                  <td className="tw-end">{s.standard === null ? '–' : geldText(s.standard, v.waehrung)}{s.standardAus ? <span className="tw-caption tw-va-offenwert">{s.standardAus}{s.standardAm ? `, am ${formatDate(s.standardAm)}` : ''}</span> : null}</td>
                  <td className="tw-end">{geldText(s.preis, v.waehrung)}</td>
                  <td className="tw-end">{s.ueberGrenze || s.unklar ? <strong>{abweichung(s)}</strong> : abweichung(s)}</td>
                  {mitBisher ? <td className="tw-end">{s.bisher === null ? '–' : geldText(s.bisher, s.bisherWaehrung ?? v.waehrung)}{s.bisherAus ? <span className="tw-caption tw-va-offenwert">{s.bisherAus}</span> : null}</td> : null}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
        <p className="tw-card-note">{v.freigabe === 'Erteilt' ? `Freigegeben von ${v.freigabeVon}${am}. ` : v.freigabe === 'ImBeleg' ? `Mit ${v.beleg} freigegeben von ${v.freigabeVon}. ` : ''}Preise je {jeText(v.preismenge, v.einheit)}.{wartet ? ` Ohne zweite Person sind bis ${feldwert(grenze)} % unter dem Standardpreis erlaubt.` : ''}</p>
      </Card>
    </>
  )
}
