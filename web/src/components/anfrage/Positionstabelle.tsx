import type { KeyboardEvent } from 'react'
import { bekanntText, istFremd, nachkalkulationstext, POSITIONSSTATUS, POSITIONSTON, zeitenText, type Position } from '../../lib/anfragen'
import { formatDate } from '../../lib/datum'
import { formatCurrency, formatNumber } from '../../lib/format'
import { hrefFor } from '../../lib/router'
import { Menueknopf, type Menueeintrag } from '../Menueknopf'
import { StatusBadge } from '../StatusBadge'

export type Positionsbefehl = 'Kalkulieren' | 'Angaben' | 'Uebernehmen' | 'Rueckfrage' | 'Antwort' | 'Index' | 'Gesehen' | 'NichtMachbar' | 'Oeffnen' | 'KalkulationVerwenden' | 'NeueVersion' | 'Entfernen' | 'Nachkalkulieren' | 'NachkalkulationZurueck'

/** Befehle, die zum Stand der Position und zu den Rechten passen; das Häufigste zuerst. */
export function befehle(p: Position, { ich, kalkulieren, pflegen }: { ich: string | undefined; kalkulieren: boolean; pflegen: boolean }): Menueeintrag[] {
  const fremd = istFremd(p, ich)
  const fertig = p.status === 'NichtMachbar'
  const l: (Menueeintrag & { wert: Positionsbefehl } | false)[] = [
    kalkulieren && !fertig && { wert: 'Kalkulieren', text: p.kalkulation === null ? 'Kalkulieren' : 'Kalkulation öffnen' },
    kalkulieren && !fertig && !fremd && p.kalkulation === null && p.bekannt !== null && p.bekannt.index?.toLowerCase() === p.index.toLowerCase() && { wert: 'KalkulationVerwenden', text: `Kalkulation ${p.bekannt.nummer} verwenden` },
    kalkulieren && !fertig && !fremd && p.kalkulation === null && p.bekannt !== null && { wert: 'NeueVersion', text: `Neue Version von ${p.bekannt.nummer}` },
    pflegen && p.nachkalkulation?.anfragbar === true && { wert: 'Nachkalkulieren', text: 'Nachkalkulieren lassen' },
    pflegen && p.nachkalkulation?.ruecknehmbar === true && { wert: 'NachkalkulationZurueck', text: 'Nachkalkulation zurücknehmen' },
    pflegen && p.indexOffen && { wert: 'Index', text: 'Index nachreichen' },
    pflegen && p.rueckfrage?.offen === true && !p.indexOffen && { wert: 'Antwort', text: 'Rückfrage beantworten' },
    kalkulieren && p.rueckfrage?.antwortNeu === true && { wert: 'Gesehen', text: 'Antwort zur Kenntnis genommen' },
    pflegen && { wert: 'Angaben', text: 'Angaben und Mengen' },
    kalkulieren && fremd && { wert: 'Uebernehmen', text: 'Selbst bearbeiten' },
    kalkulieren && !fertig && p.rueckfrage?.offen !== true && { wert: 'Rueckfrage', text: 'Rückfrage an den Vertrieb' },
    kalkulieren && !fertig && !fremd && p.status !== 'Freigegeben' && { wert: 'NichtMachbar', text: 'Nicht machbar' },
    kalkulieren && !fremd && (fertig || p.status === 'Kalkuliert') && { wert: 'Oeffnen', text: 'Wieder öffnen' },
    pflegen && p.kalkulation === null && { wert: 'Entfernen', text: 'Aus der Anfrage entfernen' },
  ]
  return l.filter((e) => e !== false)
}

/**
 * Positionen der Anfrage. Die Zeile öffnet die Kalkulation der Position, ohne das Recht dazu ihre Angaben.
 * Auswählen mit der Tastatur: ↑/↓ von Kästchen zu Kästchen, Leertaste wählt, Umschalt+↑/↓ wählt weiter, Strg+A alle; zuweisen mit Strg+B (Seite).
 */
export function Positionstabelle({ anfrage, positionen, verfahren, ich, kalkulieren, pflegen, gesperrt, gewaehlt, onWahl, onOeffne, onBefehl }: {
  anfrage: number
  positionen: readonly Position[]
  verfahren: ReadonlyMap<string, string>
  ich: string | undefined
  kalkulieren: boolean
  pflegen: boolean
  /** Abgeschlossene oder nur angezeigte Anfrage: keine Befehle, keine Auswahl. */
  gesperrt: boolean
  gewaehlt: ReadonlySet<string>
  onWahl: (ids: ReadonlySet<string>) => void
  onOeffne: (p: Position) => void
  onBefehl: (b: Positionsbefehl, p: Position) => void
}) {
  const alle = positionen.length > 0 && positionen.every((p) => gewaehlt.has(p.id))
  const onTaste = (e: KeyboardEvent<HTMLTableSectionElement>) => {
    if (gesperrt || e.altKey || e.metaKey || !(e.target instanceof HTMLInputElement)) return
    if (e.ctrlKey && e.key.toLowerCase() === 'a') { e.preventDefault(); onWahl(new Set(positionen.map((p) => p.id))); return }
    if (e.ctrlKey || (e.key !== 'ArrowDown' && e.key !== 'ArrowUp')) return
    e.preventDefault()
    const i = positionen.findIndex((p) => String(p.position) === (e.target as HTMLElement).closest<HTMLElement>('tr')?.dataset.position)
    const [von, nach] = [positionen[i], positionen[i + (e.key === 'ArrowDown' ? 1 : -1)]]
    if (!von || !nach) return
    e.currentTarget.querySelector<HTMLInputElement>(`tr[data-position="${nach.position}"] input[type="checkbox"]`)?.focus()
    // Wie in Listen üblich: Umschalt+Pfeil nimmt mit, wer zurückgeht, gibt die letzte wieder frei.
    if (e.shiftKey) onWahl(new Set(gewaehlt.has(nach.id) && gewaehlt.has(von.id) ? [...gewaehlt].filter((id) => id !== von.id) : [...gewaehlt, von.id, nach.id]))
  }
  return (
    <div className="tw-tabelle-region">
      <table className="tw-table tw-an-positionen" aria-labelledby="card-an-positionen">
        <thead>
          <tr>
            {gesperrt ? null : <th scope="col"><input type="checkbox" aria-label="Alle auswählen" checked={alle} onChange={(e) => onWahl(new Set(e.target.checked ? positionen.map((p) => p.id) : []))} /></th>}
            <th scope="col" className="tw-end">Pos.</th>
            <th scope="col">Zeichnung</th>
            <th scope="col">Index</th>
            <th scope="col">Bezeichnung</th>
            <th scope="col">Werkstoff</th>
            <th scope="col">Verfahren</th>
            <th scope="col">Artikel</th>
            <th scope="col">Bearbeiter</th>
            <th scope="col">Status</th>
            <th scope="col" className="tw-end">Preis bei Menge</th>
            {gesperrt ? null : <th scope="col"><span className="tw-visually-hidden">Befehle</span></th>}
          </tr>
        </thead>
        <tbody onKeyDown={onTaste}>
          {positionen.map((p) => {
            const [nach, bisher] = [nachkalkulationstext(p), p.nachkalkulation?.bisher ?? null]
            return (
            <tr key={p.id} className="tw-row-link" data-position={p.position} onClick={() => onOeffne(p)}>
              {gesperrt ? null : (
                <td onClick={(e) => e.stopPropagation()}>
                  <input type="checkbox" aria-label={`Position ${p.position} auswählen`} checked={gewaehlt.has(p.id)} onChange={(e) => {
                    const neu = new Set(gewaehlt)
                    if (e.target.checked) neu.add(p.id)
                    else neu.delete(p.id)
                    onWahl(neu)
                  }} />
                </td>
              )}
              <td className="tw-end">
                {kalkulieren && !gesperrt
                  ? <a className="tw-link" href={hrefFor({ page: 'anfrage-position', nummer: anfrage, position: p.position })} onClick={(e) => e.stopPropagation()}>{p.position}</a>
                  : <button type="button" className="tw-link" aria-label={`Position ${p.position} öffnen`} onClick={(e) => { e.stopPropagation(); onOeffne(p) }}>{p.position}</button>}
              </td>
              <td className="tw-mono">{p.zeichnungsnummer}</td>
              <td>{p.indexOffen ? <StatusBadge tone="warning">Index offen</StatusBadge> : <span className="tw-mono">{p.index}</span>}</td>
              <td className="tw-cell-wrap">
                {p.bezeichnung}
                {nach ? <span className={`tw-an-zusatz${nach.ton === 'warnung' ? ' tw-an-warnung' : nach.ton === 'gut' ? ' tw-an-antwort' : ''}`}>{nach.text}</span> : null}
                {p.rueckfrage?.offen ? <span className="tw-an-zusatz tw-an-warnung">{`Rückfrage: ${p.rueckfrage.text}`}</span> : null}
                {p.rueckfrage?.antwort && !p.rueckfrage.offen ? <span className={`tw-an-zusatz${p.rueckfrage.antwortNeu ? ' tw-an-antwort' : ''}`}>{`Antwort${p.rueckfrage.antwortVon ? ` von ${p.rueckfrage.antwortVon}` : ''}: ${p.rueckfrage.antwort}`}</span> : null}
                {p.ablehnung ? <span className="tw-an-zusatz tw-an-ablehnung">{`Nicht machbar: ${p.ablehnung}`}</span> : null}
                {p.bekannt ? <span className="tw-an-zusatz">{bekanntText(p.bekannt, p.index)}</span> : null}
                {p.eigen ? <span className="tw-an-zusatz">{`Eigene Vorgabe: ${p.vorgabe.staffelmengen.join(' / ')} Stk${p.vorgabe.preiseinheit > 1 ? `, je ${p.vorgabe.preiseinheit} Stk` : ''}`}</span> : null}
                {p.wunschtermin || p.lieferzeitAt !== null ? <span className="tw-an-zusatz">{[p.wunschtermin ? `Wunschtermin ${formatDate(p.wunschtermin)}` : null, p.lieferzeitAt !== null ? `Lieferzeit ${p.lieferzeitAt} Arbeitstage` : null].filter(Boolean).join(', ')}</span> : null}
                {p.hinweise.map((h) => <span key={h} className="tw-an-zusatz tw-an-warnung">{h}</span>)}
              </td>
              <td className="tw-cell-wrap">{p.werkstoff ?? '–'}{p.beigestellt ? <span className="tw-an-zusatz">vom Kunden beigestellt</span> : null}</td>
              <td>{verfahren.get(p.verfahren) ?? p.verfahren}</td>
              <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'artikel', nummer: p.artikel, nurAnzeigen: true })} onClick={(e) => e.stopPropagation()}>{p.artikel}</a></td>
              <td>{p.bearbeiter ?? '–'}</td>
              <td><StatusBadge tone={POSITIONSTON[p.status]}>{POSITIONSSTATUS[p.status]}</StatusBadge>{zeitenText(p.zeiten) ? <span className="tw-an-zusatz">{zeitenText(p.zeiten)}</span> : null}</td>
              <td className="tw-end">
                {p.preis ? (
                  <>
                    <span className={p.preis.vorlaeufig ? 'tw-muted' : undefined} title={p.preis.vorlaeufig ? 'Noch nicht freigegeben' : undefined}>{formatCurrency(p.preis.preisJePreiseinheit)}</span>
                    <span className="tw-an-zusatz">{`${p.preis.preiseinheit > 1 ? `je ${formatNumber(p.preis.preiseinheit, 0)} Stk ` : ''}bei ${formatNumber(p.preis.menge, 0)} Stk`}</span>
                  </>
                ) : bisher ? null : '–'}
                {bisher ? <span className="tw-an-zusatz">{`gültig bis zur neuen Fassung: ${formatCurrency(bisher.preisJePreiseinheit)}${bisher.preiseinheit > 1 ? ` je ${formatNumber(bisher.preiseinheit, 0)} Stk` : ''} bei ${formatNumber(bisher.menge, 0)} Stk`}</span> : null}
              </td>
              {gesperrt ? null : (
                <td className="tw-end" onClick={(e) => e.stopPropagation()}>
                  <Menueknopf text="Befehle" label={`Befehle zu Position ${p.position}`} className="tw-btn-transparent" eintraege={befehle(p, { ich, kalkulieren, pflegen })} onWahl={(w) => onBefehl(w as Positionsbefehl, p)} />
                </td>
              )}
            </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
