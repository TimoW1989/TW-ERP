import { useEffect, useState } from 'react'
import { CalcSchema } from '../components/CalcSchema'
import { Card } from '../components/Card'
import { Figure } from '../components/Figure'
import { getKalkulation, getStaffel, type Kalkulation, type Staffelpreis } from '../lib/api'
import { formatCurrency, formatNumber, parseNumber } from '../lib/format'

const START_LOSGROESSE = 50
const DEBOUNCE_MS = 200

export function KalkulationPage() {
  const [eingabe, setEingabe] = useState(String(START_LOSGROESSE))
  const [kalk, setKalk] = useState<Kalkulation | null>(null)
  const [staffel, setStaffel] = useState<Staffelpreis[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(true)

  useEffect(() => {
    const ctrl = new AbortController()
    getStaffel(ctrl.signal).then(setStaffel, () => undefined)
    return () => ctrl.abort()
  }, [])

  useEffect(() => {
    const zahl = parseNumber(eingabe)
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      if (Number.isNaN(zahl) || !Number.isInteger(zahl)) {
        setFehler('Losgröße muss eine ganze Zahl sein.')
        setLaedt(false)
        return
      }
      setLaedt(true)
      getKalkulation(zahl, ctrl.signal).then(
        (k) => {
          setKalk(k)
          setFehler(null)
          setLaedt(false)
        },
        (e: unknown) => {
          if (ctrl.signal.aborted) return
          setFehler(e instanceof Error ? e.message : String(e))
          setLaedt(false)
        },
      )
    }, DEBOUNCE_MS)
    return () => {
      window.clearTimeout(timer)
      ctrl.abort()
    }
  }, [eingabe])

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{kalk?.bezeichnung ?? 'Kalkulation'}</h1>
            <span className="tw-badge tw-badge-information">
              <span className="tw-badge-dot" aria-hidden="true" />
              In Kalkulation
            </span>
          </div>
          <p className="tw-objhead-sub">
            Kalkulation anlegen <span className="tw-mono">KA01</span> · Beispielteil
          </p>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Losgröße" value={kalk ? formatNumber(kalk.losgroesse, 0) : '–'} unit={kalk ? 'Stk' : undefined} />
          <Figure label="Herstellkosten je Stück" value={kalk ? formatNumber(kalk.herstellkosten) : '–'} unit={kalk ? '€' : undefined} />
          <Figure label="Verkaufspreis je Stück" value={kalk ? formatNumber(kalk.verkaufspreisJeStueck) : '–'} unit={kalk ? '€' : undefined} emphasized />
          <Figure label="Verkaufspreis je Los" value={kalk ? formatNumber(kalk.verkaufspreisJeLos) : '–'} unit={kalk ? '€' : undefined} />
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          <Card title="Eingaben" id="card-eingaben">
            {/* Feld wie design/components/Field: Einheit im Feld rechts, Meldung darunter. */}
            <div className={`tw-field tw-field-number${fehler ? ' tw-field-error' : ''}`}>
              <label htmlFor="losgroesse" className="tw-label">
                Losgröße
              </label>
              <div className="tw-control">
                <input
                  id="losgroesse"
                  className="tw-input tw-input-end"
                  inputMode="numeric"
                  autoComplete="off"
                  value={eingabe}
                  aria-invalid={fehler ? true : undefined}
                  aria-describedby={fehler ? 'losgroesse-fehler' : undefined}
                  onChange={(e) => setEingabe(e.target.value)}
                />
                <span className="tw-unit">Stk</span>
              </div>
              {fehler ? (
                <p id="losgroesse-fehler" role="alert" className="tw-msg">
                  {fehler}
                </p>
              ) : null}
            </div>
          </Card>
          <Card title="Kalkulationsschema" id="card-schema">
            {kalk ? <CalcSchema rows={kalk.schema} /> : <p className="tw-muted">Kalkulation wird geladen …</p>}
          </Card>
        </div>
        <div className="tw-col-side">
          <Card title="Arbeitsgänge" id="card-ag">
            <table className="tw-table" aria-labelledby="card-ag">
              <thead>
                <tr>
                  <th scope="col" className="tw-col-key">AG</th>
                  <th scope="col">Arbeitsgang</th>
                  <th scope="col" className="tw-end">Stückzeit min</th>
                  <th scope="col" className="tw-end">Kosten je Stk</th>
                </tr>
              </thead>
              <tbody>
                {kalk?.arbeitsgaenge.map((ag) => (
                  <tr key={ag.nummer}>
                    <td>{ag.nummer}</td>
                    <td>{ag.bezeichnung}</td>
                    <td className="tw-end">{formatNumber(ag.zeitJeStueckMin)}</td>
                    <td className="tw-end">{formatCurrency(ag.kostenJeStueck)}</td>
                  </tr>
                ))}
              </tbody>
              {kalk ? (
                <tfoot>
                  <tr>
                    <td colSpan={3}>Fertigungskosten</td>
                    <td className="tw-end">{formatCurrency(kalk.fertigungskosten)}</td>
                  </tr>
                </tfoot>
              ) : null}
            </table>
          </Card>
          <Card title="Staffelpreise" id="card-staffel">
            <table className="tw-table" aria-labelledby="card-staffel">
              <thead>
                <tr>
                  <th scope="col" className="tw-end">Losgröße Stk</th>
                  <th scope="col" className="tw-end">Herstellkosten</th>
                  <th scope="col" className="tw-end">Preis je Stk</th>
                  <th scope="col" className="tw-end">Preis je Los</th>
                </tr>
              </thead>
              <tbody>
                {staffel?.map((s) => {
                  const aktiv = kalk?.losgroesse === s.losgroesse
                  return (
                    <tr key={s.losgroesse} className={aktiv ? 'tw-row-selected' : undefined} aria-current={aktiv ? 'true' : undefined}>
                      <td className="tw-end">{formatNumber(s.losgroesse, 0)}</td>
                      <td className="tw-end">{formatCurrency(s.herstellkosten)}</td>
                      <td className="tw-end">{formatCurrency(s.verkaufspreisJeStueck)}</td>
                      <td className="tw-end">{formatCurrency(s.verkaufspreisJeLos)}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </Card>
        </div>
      </div>
    </div>
  )
}
