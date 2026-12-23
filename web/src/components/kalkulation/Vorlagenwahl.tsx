import type { Aehnlichteil, Arbeitsgangfolge } from '../../lib/arbeitsgangfolgen'
import { formatNumber } from '../../lib/format'
import { alterText } from '../../lib/kalkulationsteil'
import { hrefFor } from '../../lib/router'
import { Auswahlliste } from '../Auswahlliste'

/** Kopf der Karte Arbeitsgänge: Folge wählen und übernehmen (F7), eigene anlegen, Ähnlichteile auf- und zuklappen. */
export function Folgenwahl({ folgen, wahl, onWahl, onUebernehmen, onAnlegen, aehnliche, offen, onAehnliche }: {
  folgen: readonly Arbeitsgangfolge[]
  /** Id der gewählten Folge oder leer. */
  wahl: string
  onWahl: (id: string) => void
  onUebernehmen: () => void
  /** Fehlt ohne Recht oder ohne Arbeitsgänge. */
  onAnlegen?: () => void
  aehnliche: readonly Aehnlichteil[]
  offen: boolean
  onAehnliche: () => void
}) {
  return (
    <div className="tw-ag-vorlagen">
      {folgen.length > 0 ? (
        <>
          <div className="tw-control tw-control-select">
            <Auswahlliste id="ka-folge" aria-label="Arbeitsgangfolge" value={wahl} leer="Arbeitsgangfolge wählen" onChange={(e) => onWahl(e.target.value)} eintraege={folgen.map((f) => ({ wert: f.id, text: f.bezeichnung }))} />
          </div>
          {/* F7 kann dasselbe: kein Halt auf dem Tabweg vom Kopf in die erste Zeile. */}
          <button type="button" tabIndex={-1} className="tw-btn" disabled={!wahl} onClick={onUebernehmen}>Übernehmen <span className="tw-btn-key" aria-hidden="true">F7</span></button>
        </>
      ) : null}
      {onAnlegen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onAnlegen}>Als Folge anlegen …</button> : null}
      {aehnliche.length > 0 ? <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={offen} aria-controls="ka-aehnliche" onClick={onAehnliche}>{`Ähnlichteile (${aehnliche.length})`}</button> : null}
    </div>
  )
}

/** Ähnliche Teile, das ähnlichste zuerst, mit den Gründen für die Reihenfolge. */
export function Aehnlichliste({ teile, sperre, onKopieren }: { teile: readonly Aehnlichteil[]; sperre: boolean; onKopieren: (t: Aehnlichteil) => void }) {
  return (
    <ul id="ka-aehnliche" className="tw-aehnlich" aria-label="Ähnlichteile">
      {teile.map((t) => (
        <li key={t.id}>
          <div>
            <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: t.nummer })} target="_blank" rel="noreferrer">{`${t.nummer}/${t.versionsnummer}`}</a>
            {' '}<strong>{t.bezeichnung}</strong>{t.zeichnungsnummer ? <span className="tw-mono">{` ${t.zeichnungsnummer}${t.index ? ` ${t.index}` : ''}`}</span> : null}
            <span className="tw-an-zusatz">
              {[t.position !== null ? `diese Anfrage, Pos. ${t.position}` : null, `${t.arbeitsgaenge} ${t.arbeitsgaenge === 1 ? 'Arbeitsgang' : 'Arbeitsgänge'}`,
                t.preisJePreiseinheit === null ? null : `${formatNumber(t.preisJePreiseinheit)} €${t.preiseinheit > 1 ? ` je ${formatNumber(t.preiseinheit, 0)} Stk` : ''} bei ${formatNumber(t.losgroesse, 0)} Stk`, alterText(t.alterTage)].filter(Boolean).join(' · ')}
            </span>
            <span className="tw-an-zusatz">{`${t.punkte} von 100: ${t.gruende.join(', ')}`}</span>
          </div>
          <button type="button" className="tw-btn" disabled={sperre} aria-label={`Arbeitsgänge von ${t.nummer} ${t.bezeichnung} kopieren`} onClick={() => onKopieren(t)}>Kopieren</button>
        </li>
      ))}
    </ul>
  )
}
