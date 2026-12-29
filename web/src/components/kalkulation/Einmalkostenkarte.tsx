import type { Eigentum, EinmalkostenAusweis, Einmalkostenart, Verrechnung } from '../../lib/api'
import { formatCurrency, formatNumber } from '../../lib/format'
import { EINMALKOSTENARTEN, leereEkZeile, setzeEinmalkostenart, type EkZeile, type Feldfehler } from '../../lib/kalkulationFormular'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'

const ART_TEXT: Readonly<Record<Einmalkostenart, string>> = { Programmierung: 'Programmierung', Vorrichtung: 'Vorrichtung', Werkzeug: 'Werkzeug', Erstmuster: 'Erstmuster', Sonstiges: 'Sonstiges' }
const VERRECHNUNG_TEXT: Readonly<Record<Verrechnung, string>> = { Separat: 'separat ausweisen', Umlegen: 'umlegen', Amortisation: 'amortisieren' }

/** Einmalkosten einer Position: Eingabe, darunter die separat ausgewiesenen mit Angebotswert. Kennt weder Seite noch Server. */
export function Einmalkostenkarte({ zeilen, aendern, verrechnung, separat, feldfehler, details, nurLesen }: {
  zeilen: readonly EkZeile[]
  aendern: (f: (zeilen: EkZeile[]) => EkZeile[]) => void
  /** Vorgabe der Verrechnung je Art. */
  verrechnung: Readonly<Record<Einmalkostenart, Verrechnung>>
  separat: readonly EinmalkostenAusweis[]
  feldfehler: Feldfehler
  details: boolean
  nurLesen: boolean
}) {
  const aendereEk = (key: number, f: (z: EkZeile) => EkZeile) => aendern((alle) => alle.map((z) => (z.key === key ? f(z) : z)))
  return (
    <Card title="Einmalkosten" id="card-ek">
      <div className="tw-tabelle-region">
        <table className="tw-table tw-table-form tw-ek-tabelle" aria-labelledby="card-ek">
          <thead>
            <tr>
              <th scope="col">Art</th>
              <th scope="col">Bezeichnung</th>
              {details ? <th scope="col" className="tw-end tw-th-eingabe tw-ek-betrag">Betrag €</th> : null}
              <th scope="col">Verrechnung</th>
              <th scope="col">Menge / Los</th>
              <th scope="col">Eigentum</th>
              {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
            </tr>
          </thead>
          <tbody>
            {zeilen.map((z, i) => {
              const f = (feld: string) => (feldfehler[`ek-${z.key}-${feld}`] ? true : undefined)
              return (
                <tr key={z.key}>
                  <td>
                    <Auswahlliste zelle aria-label={`Art Einmalkosten Zeile ${i + 1}`} value={z.art} onChange={(e) => { const wert = e.target.value; aendereEk(z.key, (x) => setzeEinmalkostenart(x, wert as Einmalkostenart, verrechnung)) }} eintraege={EINMALKOSTENARTEN.map((a) => ({ wert: a, text: ART_TEXT[a] }))} />
                  </td>
                  <td>
                    <input className="tw-input-cell" aria-label={`Bezeichnung Einmalkosten Zeile ${i + 1}`} value={z.bezeichnung} maxLength={200} aria-invalid={f('bezeichnung')} onChange={(e) => { const wert = e.target.value; aendereEk(z.key, (x) => ({ ...x, bezeichnung: wert })) }} />
                  </td>
                  {details ? <td>
                    <input className="tw-input-cell tw-input-end" inputMode="decimal" aria-label={`Betrag Einmalkosten Zeile ${i + 1}`} value={z.betrag} aria-invalid={f('betrag')} onChange={(e) => { const wert = e.target.value; aendereEk(z.key, (x) => ({ ...x, betrag: wert })) }} />
                  </td> : null}
                  <td>
                    <Auswahlliste zelle aria-label={`Verrechnung Einmalkosten Zeile ${i + 1}`} value={z.verrechnung} onChange={(e) => { const wert = e.target.value; aendereEk(z.key, (x) => ({ ...x, verrechnung: wert as Verrechnung })) }} eintraege={(['Separat', 'Umlegen', 'Amortisation'] as const).map((v) => ({ wert: v, text: VERRECHNUNG_TEXT[v] }))} />
                  </td>
                  <td>
                    {z.verrechnung === 'Amortisation' ? (
                      <input className="tw-input-cell tw-input-short tw-input-end" inputMode="numeric" data-gruppiert aria-label={`Amortisationsmenge Einmalkosten Zeile ${i + 1}`} placeholder="Stk" value={z.amortisation} aria-invalid={f('amortisation')} onChange={(e) => { const wert = e.target.value; aendereEk(z.key, (x) => ({ ...x, amortisation: wert })) }} />
                    ) : z.verrechnung === 'Umlegen' ? (
                      <label className="tw-check">
                        <input type="checkbox" checked={z.jeLos} onChange={(e) => { const angehakt = e.target.checked; aendereEk(z.key, (x) => ({ ...x, jeLos: angehakt })) }} />
                        je Los
                      </label>
                    ) : <span className="tw-muted">–</span>}
                  </td>
                  <td>
                    <Auswahlliste zelle aria-label={`Eigentum Einmalkosten Zeile ${i + 1}`} value={z.eigentum} onChange={(e) => { const wert = e.target.value; aendereEk(z.key, (x) => ({ ...x, eigentum: wert as Eigentum })) }} eintraege={[{ wert: 'Eigen', text: 'eigen' }, { wert: 'Kunde', text: 'Kunde' }]} />
                  </td>
                  {nurLesen ? null : <td>
                    <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Einmalkosten Zeile ${i + 1} entfernen`} onClick={() => aendern((alle) => alle.filter((y) => y.key !== z.key))}>×</button>
                  </td>}
                </tr>
              )
            })}
            {zeilen.length === 0 ? (
              <tr><td colSpan={7} className="tw-muted">Keine Einmalkosten.</td></tr>
            ) : null}
          </tbody>
        </table>
      </div>
      {separat.length > 0 ? (
        <table className="tw-table" aria-label="Einmalkosten separat ausgewiesen">
          <caption className="tw-caption tw-caption-start tw-caption-inset">Separat ausgewiesen, nicht im Stückpreis</caption>
          <thead>
            <tr>
              <th scope="col">Einmalkosten</th>
              <th scope="col">Eigentum</th>
              <th scope="col" className="tw-end">Angebotswert</th>
            </tr>
          </thead>
          <tbody>
            {separat.map((e, i) => (
              <tr key={`${e.bezeichnung}-${i}`}>
                <td>{`${ART_TEXT[e.art]}: ${e.bezeichnung}`}{e.teil ? <span className="tw-caption">{` · zu ${e.teil}`}</span> : null}{details && e.betragEuro !== undefined ? <span className="tw-caption">{` · ${formatCurrency(e.betragEuro)} + ${formatNumber(e.zuschlagProzent ?? 0, 1)} %`}</span> : null}</td>
                <td>{e.eigentum === 'Kunde' ? 'Kunde' : 'eigen'}</td>
                <td className="tw-end">{formatCurrency(e.angebotswert)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : null}
      {nurLesen ? null : (
        <p className="tw-card-note">
          <button type="button" className="tw-btn" onClick={() => aendern((alle) => [...alle, leereEkZeile('Werkzeug', verrechnung.Werkzeug)])}>
            Einmalkosten hinzufügen
          </button>
        </p>
      )}
    </Card>
  )
}
