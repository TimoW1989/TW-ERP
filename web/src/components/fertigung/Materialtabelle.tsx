import { neuerSchluessel, neuesMaterial, type Fertigungsauftrag, type Materialform } from '../../lib/fertigung'
import { formatNumber } from '../../lib/format'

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
      {nurLesen ? null : <p className="tw-card-note"><button type="button" className="tw-btn" onClick={() => onAendern((alt) => [...alt, neuesMaterial(neuerSchluessel())])}>Material anfügen</button></p>}
    </>
  )
}
