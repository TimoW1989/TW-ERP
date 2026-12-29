import type { Position } from '../../lib/anfragen'
import { istOhneZeichnung } from '../../lib/vorartikel'
import { groesseText } from '../../lib/dokumente'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'

/** Datei mit ihrem Ziel: Positions-Id, „anfrage“ (Anschreiben, Mail), „neu“ (daraus wird eine Zeile) oder leer (noch nicht entschieden). */
export interface Dateiziel { datei: File; ziel: string; /** Aus dem Dateinamen erkannt. */ erkannt: boolean; /** Gelesen, aber keine Zeichnung: Anschreiben oder Bedingungen. */ keineZeichnung?: boolean }

/** Gezogene Dateien vor dem Ablegen: Zuordnung aus dem Namen, änderbar; abgelegt wird erst mit dem Knopf. */
export function Dateizuordnung({ dateien, positionen, laeuft, vorAnlegen, setDateien, onAblegen, onVerwerfen }: {
  dateien: readonly Dateiziel[]
  positionen: readonly Position[]
  laeuft: string | null
  /** Die Anfrage gibt es noch nicht: Was allgemein dazugehört, wird mit dem Anlegen abgelegt. */
  vorAnlegen: boolean
  setDateien: (d: Dateiziel[]) => void
  onAblegen: () => void
  onVerwerfen: () => void
}) {
  const offen = dateien.filter((d) => !d.ziel).length
  const eintraege = [
    ...positionen.map((p) => ({ wert: p.id, text: `Pos. ${p.position}: ${istOhneZeichnung(p.index) ? 'ohne Zeichnung' : p.zeichnungsnummer} ${p.bezeichnung}`, gruppe: 'Zeichnung zur Position' })),
    { wert: 'neu', text: 'Neue Position', gruppe: 'Sonst' }, { wert: 'anfrage', text: 'Allgemein zur Anfrage', gruppe: 'Sonst' },
  ]
  return (
    <Card title={`${dateien.length} ${dateien.length === 1 ? 'Datei' : 'Dateien'} zuordnen`} id="card-an-dateien" actions={(
      <span className="tw-form-row">
        <span className="tw-caption" role="status">{laeuft ?? (offen > 0 ? `${offen} ohne Ziel` : dateien.every((d) => d.ziel === 'anfrage') ? 'werden mit Strg+S abgelegt' : 'alle zugeordnet')}</span>
        <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft !== null || offen > 0 || (vorAnlegen && !dateien.some((d) => d.ziel === 'neu'))} onClick={onAblegen}>Ablegen</button>
        <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft !== null} onClick={onVerwerfen}>Verwerfen</button>
      </span>
    )}>
      <div className="tw-tabelle-region">
        <table className="tw-table tw-table-form" aria-labelledby="card-an-dateien">
          <thead><tr><th scope="col">Datei</th><th scope="col">Gehört zu</th><th scope="col"><span className="tw-visually-hidden">Weglassen</span></th></tr></thead>
          <tbody>
            {dateien.map((d, i) => (
              <tr key={d.datei.name}>
                <td className="tw-cell-wrap">{d.datei.name} <span className="tw-muted">{groesseText(d.datei.size)}</span></td>
                <td>
                  <Auswahlliste zelle filter aria-label={`Ziel für ${d.datei.name}`} value={d.ziel} placeholder="Position wählen …" eintraege={eintraege} aria-invalid={!d.ziel}
                    onChange={(e) => { const wert = e.target.value; setDateien(dateien.map((x, j) => (j === i ? { ...x, ziel: wert, erkannt: false } : x))) }} />
                  {d.keineZeichnung ? <span className="tw-caption">Das ist keine Zeichnung. Als Unterlage zur Anfrage ablegen? Mit „Neue Position“ wird doch ein Teil daraus.</span> : null}
                  {d.erkannt ? <span className="tw-caption">aus dem Dateinamen erkannt</span> : null}
                </td>
                <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" aria-label={`${d.datei.name} weglassen`} onClick={() => setDateien(dateien.filter((x) => x !== d))}>×</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  )
}
