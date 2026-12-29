import { useDarf } from '../../lib/berechtigungen'
import { einsatztext, kgGenau, neuerSchluessel, neuesMaterial, type Einsatz, type Fertigungsauftrag, type Material, type Materialform } from '../../lib/fertigung'
import { formatNumber } from '../../lib/format'
import { zeitpunkt } from '../../lib/protokoll'
import { hrefFor } from '../../lib/router'
import { StatusBadge } from '../StatusBadge'

/** Zugeordnete Chargen und Reste, mit der Abweichung vom Bedarf. */
function Einsaetze({ material }: { material: readonly Material[] }) {
  const charge = useDarf()('material.charge.sehen')
  const zeilen = material.flatMap((m) => m.einsaetze.map((e) => ({ m, e })))
  if (zeilen.length === 0) return null
  const nummer = (n: string | null) => (n === null ? '–' : charge ? <a className="tw-link tw-mono" href={hrefFor({ page: 'charge', nummer: n, nurAnzeigen: true })}>{n}</a> : <span className="tw-mono">{n}</span>)
  const herkunft = (e: Einsatz) => [e.schmelze ? `Schmelze ${e.schmelze}` : null, e.lieferantenCharge ? `Lieferant ${e.lieferantenCharge}` : null, e.zeugnisse.length > 0 ? `Zeugnis ${e.zeugnisse.join(', ')}` : null].filter(Boolean).join(' · ')
  return (
    <>
      <h3 className="tw-label tw-fa-einsatztitel">Chargen im Einsatz</h3>
      <div className="tw-tabelle-region">
        <table className="tw-table" aria-label="Chargen im Einsatz">
          <thead><tr><th scope="col">Charge</th><th scope="col">Material</th><th scope="col" className="tw-end">Menge</th><th scope="col">Herkunft</th><th scope="col">Gebucht</th></tr></thead>
          <tbody>{zeilen.map(({ m, e }) => (
            <tr key={e.id}>
              <td className="tw-nowrap">{nummer(e.art === 'Rest' ? e.restcharge : e.charge)}{e.art === 'Rest' ? <span className="tw-caption tw-vo-unten">{`Rest zurück${e.charge ? ` von ${e.charge}` : ''}`}</span> : null}{e.sperre ? <> <StatusBadge tone="negative">Gesperrt</StatusBadge></> : null}</td>
              <td className="tw-cell-wrap">{m.bezeichnung}{e.masse ? <span className="tw-caption tw-vo-unten">{e.masse}</span> : null}</td>
              <td className="tw-end">{einsatztext(e, m.zuschnitte)}</td>
              <td className="tw-cell-wrap">{herkunft(e) || '–'}{e.grund ? <span className="tw-caption tw-vo-unten">{e.grund}</span> : null}</td>
              <td data-tag className="tw-cell-wrap">{zeitpunkt(e.zeit)}{e.melder ? <span className="tw-caption tw-vo-unten">{e.melder}</span> : null}</td>
            </tr>
          ))}</tbody>
        </table>
      </div>
      {material.filter((m) => m.mehrKg !== null && m.mehrKg !== 0).map((m) => <p key={m.id} className="tw-card-note">{`${m.bezeichnung}: ${kgGenau(m.zugeordnetKg)} zugeordnet, ${kgGenau(Math.abs(m.mehrKg ?? 0))} ${(m.mehrKg ?? 0) > 0 ? 'mehr' : 'weniger'} als der Bedarf${m.mehrProzent === null ? '' : ` (${formatNumber(Math.abs(m.mehrProzent), 1)} %)`}.`}</p>)}
    </>
  )
}

/** Material des Fertigungsauftrags mit dem Bedarf für die ganze Menge. */
export function Materialtabelle({ a, material, fehler, nurLesen, onAendern }: { a: Fertigungsauftrag; material: readonly Materialform[]; fehler: Readonly<Record<string, string>>; nurLesen: boolean; onAendern: (f: (alt: Materialform[]) => Materialform[]) => void }) {
  const stand = new Map(a.material.map((m) => [m.id, m]))
  const setze = (key: string, teil: Partial<Materialform>) => onAendern((alt) => alt.map((m) => (m.key === key ? { ...m, ...teil } : m)))
  return (
    <>
      <div className="tw-tabelle-region">
        <table className="tw-table tw-table-form tw-fa-material" aria-label="Material">
          <thead><tr><th scope="col">Material</th><th scope="col">Werkstoff</th><th scope="col">Maße</th><th scope="col" className="tw-end">Je Teil</th><th scope="col">Einheit</th><th scope="col" className="tw-end">Bedarf</th><th scope="col">Vom Kunden</th>{nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>}</tr></thead>
          <tbody>
            {material.map((m, i) => {
              const s = m.id ? stand.get(m.id) : undefined
              const meldung = Object.entries(fehler).filter(([k]) => k.startsWith(`material[${i}].`)).map(([, t]) => t).join(' ')
              const text = (feld: 'bezeichnung' | 'werkstoff' | 'masse' | 'mengeJeTeil' | 'teileJeZuschnitt' | 'einheit', label: string, max: number, zahl = false) => (nurLesen ? m[feld] || '–'
                : <input className={`tw-input-cell${zahl ? ' tw-input-end' : ''}`} aria-label={`${label}, Zeile ${i + 1}`} aria-invalid={`material[${i}].${feld}` in fehler || undefined} inputMode={zahl ? 'decimal' : undefined} autoComplete="off" maxLength={max} value={m[feld] ?? ''} onChange={(e) => setze(m.key, { [feld]: e.target.value })} />)
              return (
                <tr key={m.key}>
                  <td className="tw-cell-wrap">{text('bezeichnung', 'Material', 200)}{m.artikel ? <span className="tw-caption tw-vo-unten">{m.artikel}</span> : null}{meldung ? <span className="tw-cell-msg" role="alert">{meldung}</span> : null}</td>
                  <td>{text('werkstoff', 'Werkstoff', 100)}</td><td>{text('masse', 'Maße', 100)}</td><td className="tw-end">{m.teileJeZuschnitt === null ? text('mengeJeTeil', 'Menge je Teil', 12, true) : <>{text('teileJeZuschnitt', 'Teile je Zuschnitt', 6, true)}<span className="tw-caption tw-vo-unten">Teile je Zuschnitt</span></>}</td><td>{text('einheit', 'Einheit', 10)}</td>
                  <td className="tw-end tw-nowrap">{s ? `${formatNumber(s.bedarf, Number.isInteger(s.bedarf) ? 0 : 2)} ${s.einheit}` : '–'}{s?.bedarfKg ? <span className="tw-caption tw-vo-unten">{`${formatNumber(s.bedarfKg, 1)} kg`}</span> : null}</td>
                  <td><input type="checkbox" aria-label={`Vom Kunden beigestellt, Zeile ${i + 1}`} disabled={nurLesen} checked={m.beigestellt} onChange={(e) => setze(m.key, { beigestellt: e.target.checked })} /></td>
                  {nurLesen ? null : <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Material Zeile ${i + 1} löschen`} title="Löschen" onClick={() => onAendern((alt) => alt.filter((x) => x.key !== m.key))}>×</button></td>}
                </tr>
              )
            })}
            {material.length === 0 ? <tr><td colSpan={nurLesen ? 7 : 8} className="tw-muted">Es ist kein Material genannt.</td></tr> : null}
          </tbody>
        </table>
      </div>
      <Einsaetze material={a.material} />
      {nurLesen ? null : <p className="tw-card-note"><button type="button" className="tw-btn" onClick={() => onAendern((alt) => [...alt, neuesMaterial(neuerSchluessel())])}>Material anfügen</button></p>}
    </>
  )
}
