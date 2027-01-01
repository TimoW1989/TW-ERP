import { useEffect, useEffectEvent, useRef } from 'react'
import { sucheMaterial, useArtikelZu } from '../../lib/auswahlsuche'
import { useDarf } from '../../lib/berechtigungen'
import { einsatztext, kgGenau, neuerSchluessel, neuesMaterial, type Einsatz, type Fertigungsauftrag, type Material, type Materialform } from '../../lib/fertigung'
import { formatNumber } from '../../lib/format'
import type { Artikel } from '../../lib/material'
import { zeitpunkt } from '../../lib/protokoll'
import { hrefFor } from '../../lib/router'
import { Auswahlliste } from '../Auswahlliste'
import { StatusBadge } from '../StatusBadge'

const ARTIKELSPALTEN = [{ kopf: 'Artikel', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Maße', gedaempft: true }]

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

/** Was im Stamm zum gewählten Artikel steht. Schon genannte Maße bleiben; die Einheit füllt nur eine neue Zeile, sonst hieße „1 je Teil“ plötzlich etwas anderes. */
const ausStamm = (m: Materialform, x: Artikel): Partial<Materialform> => ({
  bezeichnung: x.bezeichnung, werkstoff: x.werkstoff ?? '', ...(m.masse.trim() ? {} : { masse: x.masskurz }), ...(m.id === null ? { einheit: x.basiseinheit } : {}),
})

/** Nur mit Artikel lässt sich am Gerät eine Charge zuordnen; ein gewählter füllt den Rest der Zeile. */
function Materialartikel({ m, zeile, gespeichert, falsch, onSetze }: { m: Materialform; zeile: number; gespeichert: string; falsch: boolean; onSetze: (teil: Partial<Materialform>) => void }) {
  const gefunden = useArtikelZu(m.artikel, m.artikel !== gespeichert)
  const fuelle = useEffectEvent((x: Artikel) => onSetze(ausStamm(m, x)))
  useEffect(() => { if (gefunden) fuelle(gefunden) }, [gefunden])
  return <Auswahlliste zelle freitext className="tw-auswahl-mono" lade={sucheMaterial} spalten={ARTIKELSPALTEN} value={m.artikel} maxLength={40} placeholder="Suchen" keineTreffer="Kein Artikel gefunden." aria-label={`Artikel, Zeile ${zeile}`} aria-invalid={falsch || undefined} onChange={(e) => onSetze({ artikel: e.target.value })} />
}

/** Material des Fertigungsauftrags mit dem Bedarf für die ganze Menge. */
export function Materialtabelle({ a, material, fehler, nurLesen, onAendern }: { a: Fertigungsauftrag; material: readonly Materialform[]; fehler: Readonly<Record<string, string>>; nurLesen: boolean; onAendern: (f: (alt: Materialform[]) => Materialform[]) => void }) {
  const stand = new Map(a.material.map((m) => [m.id, m]))
  const suchbar = useDarf()('material.artikel.sehen')
  const tabelle = useRef<HTMLTableElement>(null)
  /** Schlüssel der eben angefügten Zeile. Nicht nur „ja“: Sonst verbraucht ihn ein Effekt, der noch zur Anzeige davor gehört. */
  const angefuegt = useRef<string | null>(null)
  const letzte = material.at(-1)?.key
  useEffect(() => {
    if (letzte === undefined || angefuegt.current !== letzte) return
    angefuegt.current = null
    tabelle.current?.querySelector<HTMLElement>('tbody tr:last-child input')?.focus()
  }, [letzte])
  const setze = (key: string, teil: Partial<Materialform>) => onAendern((alt) => alt.map((m) => (m.key === key ? { ...m, ...teil } : m)))
  return (
    <>
      <div className="tw-tabelle-region">
        <table ref={tabelle} className="tw-table tw-table-form tw-fa-material" aria-label="Material">
          <thead><tr><th scope="col">Artikel</th><th scope="col">Material</th><th scope="col">Werkstoff</th><th scope="col">Maße</th><th scope="col" className="tw-end">Je Teil</th><th scope="col">Einheit</th><th scope="col" className="tw-end">Bedarf</th><th scope="col">Vom Kunden</th>{nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>}</tr></thead>
          <tbody>
            {material.map((m, i) => {
              const s = m.id ? stand.get(m.id) : undefined
              const meldung = Object.entries(fehler).filter(([k]) => k.startsWith(`material[${i}].`)).map(([, t]) => t).join(' ')
              const text = (feld: 'bezeichnung' | 'werkstoff' | 'masse' | 'mengeJeTeil' | 'teileJeZuschnitt' | 'einheit', label: string, max: number, zahl = false) => (nurLesen ? m[feld] || '–'
                : <input className={`tw-input-cell${zahl ? ' tw-input-end' : ''}`} aria-label={`${label}, Zeile ${i + 1}`} aria-invalid={`material[${i}].${feld}` in fehler || undefined} inputMode={zahl ? 'decimal' : undefined} autoComplete="off" maxLength={max} value={m[feld] ?? ''} onChange={(e) => setze(m.key, { [feld]: e.target.value })} />)
              return (
                <tr key={m.key}>
                  <td className="tw-nowrap">{nurLesen || !suchbar ? <span className="tw-mono">{m.artikel || '–'}</span> : <Materialartikel m={m} zeile={i + 1} gespeichert={s?.artikel ?? ''} falsch={`material[${i}].artikel` in fehler} onSetze={(teil) => setze(m.key, teil)} />}</td>
                  <td className="tw-cell-wrap">{text('bezeichnung', 'Material', 200)}{meldung ? <span className="tw-cell-msg" role="alert">{meldung}</span> : null}</td>
                  <td>{text('werkstoff', 'Werkstoff', 100)}</td><td>{text('masse', 'Maße', 100)}</td><td className="tw-end">{m.teileJeZuschnitt === null ? text('mengeJeTeil', 'Menge je Teil', 12, true) : <>{text('teileJeZuschnitt', 'Teile je Zuschnitt', 6, true)}<span className="tw-caption tw-vo-unten">Teile je Zuschnitt</span></>}</td><td>{text('einheit', 'Einheit', 10)}</td>
                  <td className="tw-end tw-nowrap">{s ? `${formatNumber(s.bedarf, Number.isInteger(s.bedarf) ? 0 : 2)} ${s.einheit}` : '–'}{s?.bedarfKg ? <span className="tw-caption tw-vo-unten">{`${formatNumber(s.bedarfKg, 1)} kg`}</span> : null}</td>
                  <td><input type="checkbox" aria-label={`Vom Kunden beigestellt, Zeile ${i + 1}`} disabled={nurLesen} checked={m.beigestellt} onChange={(e) => setze(m.key, { beigestellt: e.target.checked })} /></td>
                  {nurLesen ? null : <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Material Zeile ${i + 1} löschen`} title="Löschen" onClick={() => onAendern((alt) => alt.filter((x) => x.key !== m.key))}>×</button></td>}
                </tr>
              )
            })}
            {material.length === 0 ? <tr><td colSpan={nurLesen ? 8 : 9} className="tw-muted">Es ist kein Material genannt.</td></tr> : null}
          </tbody>
        </table>
      </div>
      <Einsaetze material={a.material} />
      {nurLesen ? null : <p className="tw-card-note"><button type="button" className="tw-btn" onClick={() => { const key = neuerSchluessel(); angefuegt.current = key; onAendern((alt) => [...alt, neuesMaterial(key)]) }}>Material anfügen</button></p>}
    </>
  )
}
