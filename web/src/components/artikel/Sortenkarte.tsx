import { flushSync } from 'react-dom'
import { istRein, neueSorte, type SorteFormular, type WerkstoffFeldfehler } from '../../lib/material'
import { Card } from '../Card'

/**
 * Sortenstamm eines Werkstoffs (MW01/MW02): Name, Einordnung und übliche Farben. Verwendete Sorten bleiben stehen (Name fest,
 * sperren statt löschen); was ein Artikel ist, ändert die Pflege hier nie.
 */
export function Sortenkarte({ sorten, setSorten, fehler, nurLesen }: { sorten: readonly SorteFormular[]; setSorten: (s: SorteFormular[]) => void; fehler: WerkstoffFeldfehler; nurLesen: boolean }) {
  const setze = (key: string, neu: Partial<SorteFormular>) => setSorten(sorten.map((s) => (s.key === key ? { ...s, ...neu } : s)))
  const hinzu = () => {
    const s = neueSorte()
    // Fokus sofort, damit kein getipptes Zeichen verloren geht.
    flushSync(() => { setSorten([...sorten, s]) })
    document.getElementById(`mw-sorte-${s.key}`)?.focus()
  }
  const meldungen = Object.entries(fehler).filter(([k, v]) => k.startsWith('sorten') && v)
  return (
    <Card title="Sorten" id="card-mw-sorten">
      <div className="tw-tabelle-region">
        <table className="tw-table tw-table-form" aria-labelledby="card-mw-sorten">
          <thead>
            <tr>
              <th scope="col">Sorte</th>
              <th scope="col">Einordnung</th>
              <th scope="col">Übliche Farben</th>
              <th scope="col">Gesperrt</th>
              <th scope="col" className="tw-end">Artikel</th>
              {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>}
            </tr>
          </thead>
          <tbody>
            {sorten.map((s, i) => {
              const name = s.bezeichnung || `Zeile ${i + 1}`
              return (
                <tr key={s.key}>
                  <td><input id={`mw-sorte-${s.key}`} className="tw-input tw-input-cell" aria-label={`Sorte ${i + 1} Name`} value={s.bezeichnung} maxLength={40} autoComplete="off" readOnly={s.anzahlArtikel > 0} title={s.anzahlArtikel > 0 ? 'Fest, Artikel tragen diese Sorte' : undefined}
                    aria-invalid={fehler[`sorten[${i}].bezeichnung`] ? true : undefined} onChange={(e) => setze(s.key, { bezeichnung: e.target.value, ...(s.nachName ? { neuware: istRein(e.target.value) } : {}) })} /></td>
                  <td>
                    <label className="tw-check">
                      <input type="checkbox" checked={s.neuware} aria-label={`${name} ist Neuware`} aria-invalid={fehler[`sorten[${i}].neuware`] ? true : undefined} onChange={(e) => setze(s.key, { neuware: e.target.checked, nachName: false })} />
                      {s.neuware ? 'Neuware' : 'Regenerat'}
                    </label>
                  </td>
                  <td><input className="tw-input tw-input-cell" aria-label={`${name} Farben`} value={s.farben} autoComplete="off" placeholder="natur; schwarz" aria-invalid={fehler[`sorten[${i}].farben`] ? true : undefined} onChange={(e) => setze(s.key, { farben: e.target.value })} /></td>
                  <td><input type="checkbox" checked={s.gesperrt} aria-label={`${name} sperren`} onChange={(e) => setze(s.key, { gesperrt: e.target.checked })} /></td>
                  <td className="tw-end">{s.anzahlArtikel}</td>
                  {nurLesen ? null : (
                    <td className="tw-end">
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={s.anzahlArtikel > 0} aria-label={`Sorte ${name} entfernen`} onClick={() => setSorten(sorten.filter((x) => x.key !== s.key))}>Entfernen</button>
                    </td>
                  )}
                </tr>
              )
            })}
            {sorten.length === 0 ? <tr><td colSpan={nurLesen ? 5 : 6} className="tw-muted">Noch keine Sorten.</td></tr> : null}
          </tbody>
        </table>
      </div>
      <div className="tw-card-section tw-card-section-end">
        {meldungen.map(([k, v]) => <p key={k} className="tw-msg tw-msg-error" role="alert">{v}</p>)}
        <div className="tw-form">
          <p className="tw-caption">Angehakt ist Neuware, alles andere Regenerat; bei „REIN“ ist der Haken vorbelegt. Mehrere Farben mit Semikolon trennen.</p>
          {nurLesen ? null : <div className="tw-form-row"><button type="button" className="tw-btn" onClick={hinzu}>Sorte hinzufügen</button></div>}
        </div>
      </div>
    </Card>
  )
}
