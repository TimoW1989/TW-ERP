import { memo } from 'react'
import { bekanntText, istFremd, nachkalkulationstext, POSITIONSSTATUS, POSITIONSTON, zeitenText, type Position } from '../../lib/anfragen'
import { formatDate } from '../../lib/datum'
import { formatCurrency, formatNumber } from '../../lib/format'
import { zeichentext, type Fragezeichen } from '../../lib/objektfragen'
import { hrefFor } from '../../lib/router'
import { fremdeAenderung, mengenText, teilwert, type Teilaenderung, type Teilfeld } from '../../lib/teile'
import { istOhneZeichnung } from '../../lib/vorartikel'
import { Menueknopf, type Menueeintrag } from '../Menueknopf'
import { StatusBadge } from '../StatusBadge'

export type Positionsbefehl = 'Kalkulieren' | 'Angaben' | 'Uebernehmen' | 'Rueckfrage' | 'Fragen' | 'Antwort' | 'Index' | 'Zeichnung' | 'Gesehen' | 'NichtMachbar' | 'Oeffnen' | 'KalkulationVerwenden' | 'NeueVersion' | 'Entfernen' | 'Nachkalkulieren' | 'NachkalkulationZurueck'

/** Befehle, die zum Stand der Position und zu den Rechten passen; das Häufigste zuerst. */
export function befehle(p: Position, { ich, kalkulieren, pflegen, fragen = false }: { ich: string | undefined; kalkulieren: boolean; pflegen: boolean; fragen?: boolean }): Menueeintrag[] {
  const fremd = istFremd(p, ich)
  const fertig = p.status === 'NichtMachbar'
  const l: (Menueeintrag & { wert: Positionsbefehl } | false)[] = [
    kalkulieren && !fertig && { wert: 'Kalkulieren', text: p.kalkulation === null ? 'Kalkulieren' : 'Kalkulation öffnen' },
    kalkulieren && !fertig && !fremd && p.kalkulation === null && p.bekannt !== null && p.bekannt.index?.toLowerCase() === p.index.toLowerCase() && { wert: 'KalkulationVerwenden', text: `Kalkulation ${p.bekannt.nummer} verwenden` },
    kalkulieren && !fertig && !fremd && p.kalkulation === null && p.bekannt !== null && { wert: 'NeueVersion', text: `Neue Version von ${p.bekannt.nummer}` },
    pflegen && p.nachkalkulation?.anfragbar === true && { wert: 'Nachkalkulieren', text: 'Nachkalkulieren lassen' },
    pflegen && p.nachkalkulation?.ruecknehmbar === true && { wert: 'NachkalkulationZurueck', text: 'Nachkalkulation zurücknehmen' },
    pflegen && istOhneZeichnung(p.index) && { wert: 'Zeichnung', text: 'Zeichnung nachreichen' },
    pflegen && p.indexOffen && { wert: 'Index', text: 'Index nachreichen' },
    pflegen && p.rueckfrage?.offen === true && !p.indexOffen && { wert: 'Antwort', text: 'Rückfrage beantworten' },
    kalkulieren && p.rueckfrage?.antwortNeu === true && { wert: 'Gesehen', text: 'Antwort zur Kenntnis genommen' },
    pflegen && { wert: 'Angaben', text: 'Weitere Angaben (F2)' },
    kalkulieren && fremd && { wert: 'Uebernehmen', text: 'Selbst bearbeiten' },
    kalkulieren && !fertig && p.rueckfrage?.offen !== true && { wert: 'Rueckfrage', text: 'Rückfrage an den Vertrieb' },
    fragen && { wert: 'Fragen', text: 'Technische Klärung …' },
    kalkulieren && !fertig && !fremd && p.status !== 'Freigegeben' && { wert: 'NichtMachbar', text: 'Nicht machbar' },
    kalkulieren && !fremd && (fertig || p.status === 'Kalkuliert') && { wert: 'Oeffnen', text: 'Wieder öffnen' },
    pflegen && p.kalkulation === null && { wert: 'Entfernen', text: 'Aus der Anfrage entfernen' },
  ]
  return l.filter((e) => e !== false)
}

const TEXT: Readonly<Record<Teilfeld, string>> = { zeichnungsnummer: 'Zeichnung', index: 'Index', bezeichnung: 'Bezeichnung', werkstoff: 'Werkstoff', menge: 'Mengen' }
const MAX: Readonly<Record<Teilfeld, number>> = { zeichnungsnummer: 40, index: 10, bezeichnung: 120, werkstoff: 100, menge: 100 }

/**
 * Gesicherte Position. Ihre Zellen lassen sich ändern, gesichert wird mit der Seite; die Positionsnummer öffnet die Kalkulation, ohne das Recht dazu
 * die weiteren Angaben. Mit 500 Zeilen darf ein Tastendruck nur diese Zeile neu zeichnen.
 */
export const TeilGesichert = memo(function TeilGesichert({ anfrage, position: p, verfahren, ich, kalkulieren, pflegen, gesperrt, aenderbar, ruht, gewaehlt, aenderung, fehler, kopfmengen, fragen, zeichen, onWahl, onAendere, onOeffne, onBefehl }: {
  anfrage: number
  position: Position
  verfahren: string
  ich: string | undefined
  kalkulieren: boolean
  pflegen: boolean
  /** Abgeschlossene oder nur angezeigte Anfrage: keine Befehle, keine Auswahl. */
  gesperrt: boolean
  /** Die Zellen nehmen Eingaben an. */
  aenderbar: boolean
  /** Es wird gerade gesichert. */
  ruht: boolean
  gewaehlt: boolean
  aenderung: Teilaenderung | undefined
  fehler: Partial<Record<Teilfeld, string>> | undefined
  /** Mengen für alle Teile, solange hier keine eigenen stehen. */
  kopfmengen: string
  /** Recht auf Rückfragen. */
  fragen: boolean
  /** Offene Rückfrage oder neue Antwort zur Position. */
  zeichen: Fragezeichen | undefined
  onWahl: (id: string, an: boolean) => void
  onAendere: (p: Position, feld: Teilfeld, wert: string) => void
  onOeffne: (p: Position) => void
  onBefehl: (b: Positionsbefehl, p: Position) => void
}) {
  const [nach, bisher] = [nachkalkulationstext(p), p.nachkalkulation?.bisher ?? null]
  const eigene = teilwert(p, 'menge')
  const ohne = istOhneZeichnung(p.index)
  const zelle = (feld: Teilfeld, platzhalter?: string) => {
    if (!aenderbar) return null
    const id = `an-p${p.id}-${feld}`
    const [wert, meldung, fremd] = [aenderung?.[feld]?.neu ?? teilwert(p, feld), fehler?.[feld], fremdeAenderung(p, feld, aenderung)]
    return (
      <>
        <input id={id} data-spalte={feld} className={`tw-input-cell${feld === 'zeichnungsnummer' || feld === 'index' ? ' tw-mono' : ''}${aenderung?.[feld] ? ' tw-an-geaendert' : ''}`} aria-label={`${TEXT[feld]}, Position ${p.position}`} maxLength={MAX[feld]} autoComplete="off"
          value={wert} title={wert || undefined} placeholder={platzhalter} readOnly={ruht} aria-invalid={meldung ? true : undefined} aria-describedby={[meldung ? `${id}-msg` : null, fremd !== null ? `${id}-fremd` : null].filter(Boolean).join(' ') || undefined}
          onChange={(e) => onAendere(p, feld, e.target.value)} />
        {meldung ? <span id={`${id}-msg`} className="tw-cell-msg">{meldung}</span> : null}
        {fremd !== null ? <span id={`${id}-fremd`} className="tw-an-zusatz tw-an-warnung">{`Inzwischen geändert: ${fremd || 'leer'}. Sichern überschreibt es.`}</span> : null}
      </>
    )
  }
  return (
    <tr data-position={p.position}>
      {gesperrt ? null : <td><input type="checkbox" aria-label={`Position ${p.position} auswählen`} checked={gewaehlt} onChange={(e) => onWahl(p.id, e.target.checked)} /></td>}
      <td className="tw-end">
        {kalkulieren && !gesperrt
          ? <a className="tw-link tw-an-nummer" href={hrefFor({ page: 'anfrage-position', nummer: anfrage, position: p.position })} aria-label={`Position ${p.position} kalkulieren`} title="Kalkulation öffnen">{p.position}</a>
          : <button type="button" className="tw-link tw-an-nummer" aria-label={`Position ${p.position} öffnen`} title="Weitere Angaben" onClick={() => onOeffne(p)}>{p.position}</button>}
      </td>
      <td className="tw-cell-wrap">
        {(p.kalkulation === null || ohne ? zelle('zeichnungsnummer', ohne ? 'ohne Zeichnung' : undefined) : null) ?? (ohne ? 'ohne Zeichnung' : <span className="tw-mono">{p.zeichnungsnummer}</span>)}
        {ohne ? <span className="tw-an-zusatz tw-mono">{p.zeichnungsnummer}</span> : null}
      </td>
      <td>{zelle('index', ohne ? undefined : 'offen') ?? (p.indexOffen || ohne ? null : <span className="tw-mono">{p.index}</span>)}{p.indexOffen ? <span className="tw-an-zusatz tw-an-warnung">Index offen</span> : null}</td>
      <td className="tw-cell-wrap">
        {zelle('bezeichnung') ?? p.bezeichnung}
        <span className="tw-an-zusatz">{[verfahren, p.beigestellt ? 'Material vom Kunden beigestellt' : null, p.oberflaeche ? `Oberfläche ${p.oberflaeche}` : null].filter(Boolean).join(' · ')}</span>
        {nach ? <span className={`tw-an-zusatz${nach.ton === 'warnung' ? ' tw-an-warnung' : nach.ton === 'gut' ? ' tw-an-antwort' : ''}`}>{nach.text}</span> : null}
        {p.rueckfrage?.offen ? <span className="tw-an-zusatz tw-an-warnung">{`Rückfrage: ${p.rueckfrage.text}`}</span> : null}
        {p.rueckfrage?.antwort && !p.rueckfrage.offen ? <span className={`tw-an-zusatz${p.rueckfrage.antwortNeu ? ' tw-an-antwort' : ''}`}>{`Antwort${p.rueckfrage.antwortVon ? ` von ${p.rueckfrage.antwortVon}` : ''}: ${p.rueckfrage.antwort}`}</span> : null}
        {p.ablehnung ? <span className="tw-an-zusatz tw-an-ablehnung">{`Nicht machbar: ${p.ablehnung}`}</span> : null}
        {p.bekannt ? <span className="tw-an-zusatz">{bekanntText(p.bekannt, p.index)}</span> : null}
        {p.wunschtermin || p.lieferzeitAt !== null ? <span className="tw-an-zusatz">{[p.wunschtermin ? `Wunschtermin ${formatDate(p.wunschtermin)}` : null, p.lieferzeitAt !== null ? `Lieferzeit ${p.lieferzeitAt} Arbeitstage` : null].filter(Boolean).join(', ')}</span> : null}
        {p.hinweise.map((h) => <span key={h} className="tw-an-zusatz tw-an-warnung">{h}</span>)}
      </td>
      <td className="tw-cell-wrap">{zelle('werkstoff') ?? p.werkstoff ?? '–'}</td>
      <td className="tw-cell-wrap">
        {zelle('menge', kopfmengen) ?? (eigene || <span className="tw-muted">{mengenText(p.vorgabe.staffelmengen)}</span>)}
        {(aenderung?.menge?.neu ?? eigene).trim() ? <span className="tw-an-zusatz">(eigene)</span> : null}
        {p.eigen?.preiseinheit != null || p.eigen?.kalkulationsschema != null ? <span className="tw-an-zusatz">{[p.eigen.preiseinheit != null ? `je ${formatNumber(p.eigen.preiseinheit, 0)} Stk` : null, p.eigen.kalkulationsschema ? 'eigenes Schema' : null].filter(Boolean).join(', ')}</span> : null}
      </td>
      <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'artikel', nummer: p.artikel, nurAnzeigen: true })}>{p.artikel}</a></td>
      <td className="tw-cell-wrap">
        <StatusBadge tone={POSITIONSTON[p.status]}>{POSITIONSSTATUS[p.status]}</StatusBadge>
        <span className="tw-an-zusatz">{p.bearbeiter ?? 'ohne Bearbeiter'}</span>
        {zeichen ? <button type="button" className={`tw-link tw-an-zusatz${zeichen.neu > 0 ? ' tw-an-antwort' : ''}`} aria-label={`${zeichentext(zeichen)}, Position ${p.position}`} onClick={() => onBefehl('Fragen', p)}>{zeichentext(zeichen)}</button> : null}
        {zeitenText(p.zeiten) ? <span className="tw-an-zusatz">{zeitenText(p.zeiten)}</span> : null}
        {p.preis ? <span className={`tw-an-zusatz${p.preis.vorlaeufig ? '' : ' tw-an-preis'}`} title={p.preis.vorlaeufig ? 'Noch nicht freigegeben' : undefined}>{`${formatCurrency(p.preis.preisJePreiseinheit)}${p.preis.preiseinheit > 1 ? ` je ${formatNumber(p.preis.preiseinheit, 0)} Stk` : ''} bei ${formatNumber(p.preis.menge, 0)} Stk`}</span> : null}
        {bisher ? <span className="tw-an-zusatz">{`gültig bis zur neuen Fassung: ${formatCurrency(bisher.preisJePreiseinheit)}${bisher.preiseinheit > 1 ? ` je ${formatNumber(bisher.preiseinheit, 0)} Stk` : ''} bei ${formatNumber(bisher.menge, 0)} Stk`}</span> : null}
      </td>
      {gesperrt ? null : (
        <td className="tw-end">
          <Menueknopf text="Befehle" label={`Befehle zu Position ${p.position}`} className="tw-btn-transparent" eintraege={befehle(p, { ich, kalkulieren, pflegen, fragen })} onWahl={(w) => onBefehl(w as Positionsbefehl, p)} />
        </td>
      )}
    </tr>
  )
})
