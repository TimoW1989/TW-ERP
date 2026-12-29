import { SPALTEN, type Anfragespalte, type Tabelle, type Zeilenpruefung } from '../../lib/anfragen'
import { Auswahlliste } from '../Auswahlliste'
import { MessageStrip } from '../MessageStrip'

/** Ein Einfügevorgang: der Text, um die Spalten noch einmal anders zu lesen, und was daraus erkannt ist. */
export interface Einfuegung { id: number; text: string; tabelle: Tabelle }

/** Die Spaltenzuordnung klappt nur von selbst auf, wenn die Erkennung unsicher war. */
const unsicher = (t: Tabelle) => !t.spalten.some((s) => s.feld === 'Zeichnungsnummer') || (!t.mitKopf && t.spalten.filter((s) => s.feld === 'Ignorieren').length > 1)

/** Was das letzte Einfügen gebracht hat, samt Spaltenzuordnung und Rückweg. */
export function Einfuegebilanz({ einfuegung: { id, tabelle }, pruefung, zeilen, laeuft, onZuordnung, onFehlerhafte, onZurueck }: {
  einfuegung: Einfuegung
  /** Prüfung der Zeilen aus diesem Vorgang; undefined, solange sie läuft. */
  pruefung: readonly (Zeilenpruefung | undefined)[]
  /** So viele Zeilen aus diesem Vorgang stehen noch da. */
  zeilen: number
  laeuft: boolean
  onZuordnung: (felder: Anfragespalte[], mitKopf: boolean) => void
  onFehlerhafte: () => void
  onZurueck: () => void
}) {
  const n = (f: (p: Zeilenpruefung) => boolean) => pruefung.filter((p) => p !== undefined && f(p)).length
  const fehler = n((p) => p.befund === 'Fehler')
  const uebersprungen = n((p) => p.befund === 'SchonInAnfrage' || p.befund === 'Doppelt')
  const angelegt = n((p) => (p.befund === 'Neu' || p.befund === 'IndexNachgereicht') && p.artikel === null)
  const vorhanden = n((p) => (p.befund === 'Neu' || p.befund === 'IndexNachgereicht') && p.artikel !== null)
  const erkannt = tabelle.spalten.filter((s) => s.feld !== 'Ignorieren').length
  const bilanz = pruefung.some((p) => p === undefined) ? 'wird geprüft …' : [`${angelegt} neu`, `${vorhanden} vorhanden`, uebersprungen > 0 ? `${uebersprungen} schon da` : null, `${fehler} mit Fehler`].filter(Boolean).join(', ')
  return (
    <section className="tw-an-bilanz" aria-label="Letztes Einfügen">
      <div className="tw-an-bilanzzeile">
        <span role="status">{`${zeilen} ${zeilen === 1 ? 'Zeile' : 'Zeilen'} eingefügt: ${bilanz}`}</span>
        {fehler > 0 ? <button type="button" className="tw-btn" disabled={laeuft} onClick={onFehlerhafte}>Fehlerhafte herausnehmen</button> : null}
        <button type="button" className="tw-btn" disabled={laeuft} onClick={onZurueck}>Einfügen zurücknehmen</button>
      </div>
      {tabelle.hinweise.map((h) => <MessageStrip key={h} tone="warning">{h}</MessageStrip>)}
      <details key={`${id}-${unsicher(tabelle)}`} open={unsicher(tabelle)}>
        <summary>{`Spalten: ${erkannt} von ${tabelle.spalten.length} erkannt, ändern`}</summary>
        <div className="tw-an-spalten">
          {tabelle.spalten.map((s, i) => (
            <div key={i} className="tw-field">
              <label className="tw-label" htmlFor={`an-spalte-${i}`}>{s.titel ?? `Spalte ${i + 1}`}</label>
              <div className="tw-control">
                <Auswahlliste id={`an-spalte-${i}`} value={s.feld} eintraege={Object.entries(SPALTEN).map(([wert, text]) => ({ wert, text }))} disabled={laeuft}
                  onChange={(e) => { const wert = e.target.value; onZuordnung(tabelle.spalten.map((x, j) => (j === i ? wert as Anfragespalte : x.feld === wert && x.feld !== 'Menge' ? 'Ignorieren' : x.feld)), tabelle.mitKopf) }} />
              </div>
              <p className="tw-msg tw-an-beispiel">{s.beispiele.length ? s.beispiele.join(' · ') : 'leer'}</p>
            </div>
          ))}
          <label className="tw-check"><input type="checkbox" checked={tabelle.mitKopf} disabled={laeuft} onChange={(e) => onZuordnung(tabelle.spalten.map((s) => s.feld), e.target.checked)} />Erste Zeile sind Überschriften</label>
        </div>
      </details>
    </section>
  )
}
