import { useState } from 'react'
import type { Kalkulation, Schnappschuss, Staffelpreis } from '../../lib/api'
import { formatTag } from '../../lib/datum'
import { formatCurrency, formatNumber } from '../../lib/format'
import { bezugText } from '../../lib/kalkulationFormular'
import { CalcSchema } from '../CalcSchema'
import { Card } from '../Card'
import { Field, fieldAria } from '../Field'
import { Figure } from '../Figure'
import { MessageStrip } from '../MessageStrip'

/** „Stück“ bzw. „100 Stk“ hinter „je“. */
export const peText = (pe: number) => (pe === 1 ? 'Stück' : `${formatNumber(pe, 0)} Stk`)

/** Kennzahlen im Seitenkopf; bleiben beim Scrollen stehen. */
export function Ergebniskennzahlen({ ergebnis, preiseinheit, details, laedt }: { ergebnis: Kalkulation | null; preiseinheit: number; details: boolean; laedt: boolean }) {
  const e = ergebnis
  const euro = e ? '€' : undefined
  return (
    <div className="tw-objhead-figures" aria-busy={laedt}>
      <Figure label="Losgröße" value={e ? formatNumber(e.losgroesse, 0) : '–'} unit={e ? 'Stk' : undefined} />
      {details ? <Figure label="Herstellkosten je Stück" value={e?.herstellkostenJeStueck !== undefined ? formatNumber(e.herstellkostenJeStueck) : '–'} unit={euro} /> : null}
      <Figure label={`Verkaufspreis je ${peText(preiseinheit)}`} value={e ? formatNumber(e.preisJePreiseinheit) : '–'} unit={euro} emphasized />
      <Figure label="Positionswert" value={e ? formatNumber(e.positionswert) : '–'} unit={euro} />
      {e && e.einmalkostenSeparat.length > 0 ? <Figure label="Einmalkosten separat" value={formatNumber(e.einmalkostenSeparatSumme)} unit="€" /> : null}
    </div>
  )
}

/** Schnellkalkulation: Preise aller Staffelmengen live im feststehenden Kopf, daneben die Herstellkosten der Hauptmenge. */
export function Staffelband({ staffel, ergebnis: e, preiseinheit, details, laedt }: { staffel: readonly Staffelpreis[]; ergebnis: Kalkulation | null; preiseinheit: number; details: boolean; laedt: boolean }) {
  return (
    <div className="tw-objhead-figures tw-staffelband" aria-busy={laedt} role="group" aria-label={`Staffelpreise je ${peText(preiseinheit)}`}>
      {details ? <Figure label="Herstellkosten je Stück" value={e?.herstellkostenJeStueck !== undefined ? formatNumber(e.herstellkostenJeStueck) : '–'} unit={e ? '€' : undefined} /> : null}
      {staffel.length === 0 ? <Figure label={`Preis je ${peText(preiseinheit)}`} value="–" emphasized />
        : staffel.map((s) => <Figure key={s.losgroesse} label={`${formatNumber(s.losgroesse, 0)} Stk${preiseinheit > 1 ? `, je ${formatNumber(preiseinheit, 0)}` : ''}`} value={formatNumber(s.preisJePreiseinheit)} unit="€" emphasized={s.losgroesse === e?.losgroesse} />)}
      {e && e.einmalkostenSeparat.length > 0 ? <Figure label="Einmalkosten separat" value={formatNumber(e.einmalkostenSeparatSumme)} unit="€" /> : null}
    </div>
  )
}

/**
 * Kalkulationsschema mit Rechenweg je Zeile, Belegwert, gesichertem Stand und Hinweisen (Recht auf Kosten nötig). `platzhalter`
 * steht, solange nichts gerechnet ist.
 */
export function Schemaergebnis({ ergebnis: e, fehler, stand, vergleichen, platzhalter }: {
  ergebnis: Kalkulation | null
  /** Meldung des Rechenkerns, wenn nicht rechenbar. */
  fehler: string | null
  /** Eingefrorener Stand (Regelwerk 2): Schemaversion und Preis beim Sichern. */
  stand: Schnappschuss | null
  /** Abweichung zum gesicherten Stand nennen (beim Bearbeiten). */
  vergleichen: boolean
  platzhalter: string
}) {
  /** Ungerundet anzeigen (Rechenweg prüfen). */
  const [genau, setGenau] = useState(false)
  const differenz = e && stand && vergleichen && (e.preisJePreiseinheit !== stand.preisJePreiseinheit || e.preiseinheit !== stand.preiseinheit)
    ? e.preisJePreiseinheit - stand.preisJePreiseinheit
    : null
  return (
    <Card title="Kalkulationsschema" id="card-schema" actions={e?.schema ? <span className="tw-caption">{`Schema ${e.schemaKennung}${e.schemaBezeichnung ? ` · ${e.schemaBezeichnung}` : ''}`}</span> : null}>
      {fehler ? <MessageStrip tone="negative" title="Nicht rechenbar.">{fehler}</MessageStrip> : null}
      {e?.materialwarnungen?.length ? <MessageStrip tone="warning" title="Material passt nicht zur Detailkalkulation.">{e.materialwarnungen.join(' ')}</MessageStrip> : null}
      {e?.schema ? (
        <>
          <div className="tw-form-row tw-caption-inset">
            <span className="tw-caption">{`Je ${formatNumber(e.losgroesse, 0)} Stk und je ${peText(e.preiseinheit)}; gerundet erst im Ergebnis.`}</span>
            <label className="tw-check tw-caption">
              <input type="checkbox" checked={genau} onChange={(x) => setGenau(x.target.checked)} />
              genau (ungerundet)
            </label>
          </div>
          <CalcSchema rows={e.schema} preiseinheit={e.preiseinheit} genau={genau} />
          <p className="tw-card-note tw-caption">
            {`Belegwert ${formatCurrency(e.preisJePreiseinheit)} je ${peText(e.preiseinheit)} · Positionswert ${formatCurrency(e.positionswert)}`}
            {e.rundungPreiseinheit ? ` · Rundung durch Preiseinheit ${formatCurrency(e.rundungPreiseinheit)}` : ''}
          </p>
          {stand ? (
            <p className="tw-card-note tw-caption" aria-label="Gesicherter Stand">
              {`Gesichert ${formatTag(stand.zeitpunkt)}${stand.benutzer ? ` von ${stand.benutzer}` : ''} mit Schema ${stand.schemaBezug ? bezugText(stand.schemaBezug) : '–'}: ${formatCurrency(stand.preisJePreiseinheit)} je ${peText(stand.preiseinheit)}; der Preis bleibt so, bis neu gesichert wird.`}
              {differenz !== null ? ` Jetzt gerechnet ${formatCurrency(e.preisJePreiseinheit)} je ${peText(e.preiseinheit)} (${differenz >= 0 ? '+' : '−'}${formatCurrency(Math.abs(differenz))}).` : ''}
            </p>
          ) : null}
        </>
      ) : <p className="tw-muted">{platzhalter}</p>}
      {e && e.hinweise.length > 0 ? (
        <ul className="tw-caption tw-caption-inset" aria-label="Hinweise zur Rechnung">
          {e.hinweise.map((t) => <li key={t}>{t}</li>)}
        </ul>
      ) : null}
    </Card>
  )
}

/** Preise je Staffelmenge; die Mengen stehen im Kopf. Wer nur liest, kann hier andere Mengen ansehen. */
export function Staffelergebnis({ staffel, losgroesse, preiseinheit, details, ansicht }: {
  /** Stufen in Anzeigereihenfolge; leer, solange nichts gerechnet ist. */
  staffel: readonly Staffelpreis[]
  /** Menge der Kalkulation: diese Stufe ist hervorgehoben. */
  losgroesse: number | null
  preiseinheit: number
  details: boolean
  /** Nur Anzeige: Mengen zum Ansehen (ungesichert); null beim Bearbeiten. */
  ansicht: { text: string; onText: (text: string) => void; fehler: string | null } | null
}) {
  // Preisgrenze nur für den, der sie sehen darf, aber keine Kosten sieht (sonst steht die Herstellkostenspalte da).
  const grenze = !details && staffel.some((s) => s.preisgrenze != null)
  return (
    <Card title="Staffelpreise" id="card-staffel">
      <table className="tw-table" aria-labelledby="card-staffel">
        <thead>
          <tr>
            <th scope="col" className="tw-end">Menge Stk</th>
            {details ? <th scope="col" className="tw-end">HK je Stk</th> : null}
            {grenze ? <th scope="col" className="tw-end" title="Selbstkosten je Preiseinheit">Preisgrenze</th> : null}
            <th scope="col" className="tw-end">{`Preis je ${preiseinheit === 1 ? 'Stk' : `${formatNumber(preiseinheit, 0)} Stk`}`}</th>
            <th scope="col" className="tw-end">Positionswert</th>
          </tr>
        </thead>
        <tbody>
          {staffel.map((s) => {
            const aktiv = losgroesse === s.losgroesse
            return (
              <tr key={s.losgroesse} className={aktiv ? 'tw-row-selected' : undefined} aria-current={aktiv ? 'true' : undefined}>
                <td className="tw-end">{formatNumber(s.losgroesse, 0)}</td>
                {grenze ? <td className="tw-end">{s.preisgrenze == null ? '–' : formatCurrency(s.preisgrenze)}</td> : null}
                {details ? <td className="tw-end">{s.herstellkosten === undefined ? '–' : formatCurrency(s.herstellkosten / s.losgroesse)}</td> : null}
                <td className="tw-end">{formatCurrency(s.preisJePreiseinheit)}</td>
                <td className="tw-end">{formatCurrency(s.positionswert)}</td>
              </tr>
            )
          })}
        </tbody>
      </table>
      {ansicht ? (
        <div className="tw-card-note">
          <Field id="ka-mengen" label="Andere Mengen ansehen" unit="Stk" error={ansicht.fehler} hint="mit Leerzeichen getrennt; wird nicht gesichert">
            <input id="ka-mengen" className="tw-input" autoComplete="off" value={ansicht.text} onChange={(e) => ansicht.onText(e.target.value)} {...fieldAria('ka-mengen', ansicht.fehler, 'hint')} />
          </Field>
        </div>
      ) : null}
    </Card>
  )
}
