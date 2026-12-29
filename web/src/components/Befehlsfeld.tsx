import { useMemo, useRef, useState, type KeyboardEvent } from 'react'
import type { Ich } from '../lib/api'
import { erlaubteFunktionen, vorschlaege } from '../lib/funktionen'
import type { Route } from '../lib/router'
import { Klappe } from './Klappe'

/**
 * Feld in der Kopfleiste: Kürzel, Nummer, gescanntes Etikett oder der Name einer Funktion. Die Vorschläge sind nie vorgewählt: Enter ohne Pfeiltaste
 * geht immer an `onEnter`, ein Scan (Zeichen und Enter in einem Zug) bleibt deshalb nie an einem Vorschlag hängen.
 */
export function Befehlsfeld({ ich, wert, fehler, onWert, onEnter, onOpen }: {
  ich: Ich
  wert: string
  /** Kennung der Meldung unter dem Kopf, solange eine da ist. */
  fehler: string | undefined
  onWert: (wert: string) => void
  onEnter: (e: KeyboardEvent<HTMLInputElement>) => void
  onOpen: (route: Route) => void
}) {
  const feld = useRef<HTMLInputElement>(null)
  const [offen, setOffen] = useState(false)
  const [aktiv, setAktiv] = useState(-1)
  const erlaubt = useMemo(() => erlaubteFunktionen(ich), [ich])
  const treffer = useMemo(() => (offen ? vorschlaege(wert, erlaubt) : []), [offen, wert, erlaubt])
  const zeigt = treffer.length > 0
  const zu = () => { setOffen(false); setAktiv(-1) }

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (zeigt && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
      e.preventDefault()
      // Eine Stelle vor dem ersten Vorschlag ist das Feld selbst: von dort gilt wieder, was getippt ist.
      const stellen = treffer.length + 1
      setAktiv((a) => ((a + 1 + (e.key === 'ArrowDown' ? 1 : -1) + stellen) % stellen) - 1)
      return
    }
    if (zeigt && e.key === 'Escape') {
      e.preventDefault()
      e.stopPropagation()
      zu()
      return
    }
    if (e.key !== 'Enter') return
    const gewaehlt = treffer[aktiv]
    zu()
    if (!gewaehlt) { onEnter(e); return }
    e.preventDefault()
    onOpen(gewaehlt.route)
  }

  return (
    <>
      <input
        ref={feld}
        className="tw-shell-input tw-shell-tcode"
        role="combobox"
        aria-label="Transaktionscode"
        aria-autocomplete="list"
        aria-expanded={zeigt}
        aria-controls={zeigt ? 'befehl-liste' : undefined}
        aria-activedescendant={zeigt && aktiv >= 0 ? `befehl-${aktiv}` : undefined}
        title="Kürzel wie KA21 oder MM02, eine Nummer, der Name einer Funktion wie Schnittwerte, ein Suchwort für Aufträge und Angebote, „VA05 Halteplatte“ für die Liste, /n für die Startseite; dann Enter"
        placeholder="/n …"
        value={wert}
        spellCheck={false}
        autoComplete="off"
        aria-invalid={fehler ? true : undefined}
        aria-describedby={fehler}
        onChange={(e) => { const neu = e.target.value; setOffen(true); setAktiv(-1); onWert(neu) }}
        onKeyDown={onKeyDown}
        onBlur={zu}
      />
      {zeigt ? (
        <Klappe anker={feld} onSchliessen={zu} className="tw-vorschlag">
          <div id="befehl-liste" role="listbox" aria-label="Funktionen" className="tw-klappe-liste">
            {treffer.map((f, i) => (
              <div key={f.tcode} id={`befehl-${i}`} role="option" aria-selected={i === aktiv} data-aktiv={i === aktiv ? true : undefined} className="tw-klappe-zeile"
                // Der Fokus bleibt im Feld, sonst schlösse die Liste vor dem Klick.
                onPointerDown={(e) => e.preventDefault()} onMouseDown={(e) => e.preventDefault()} onClick={() => { zu(); onOpen(f.route) }}>
                <span className="tw-mono">{f.tcode}</span>
                <span>{f.titel}</span>
              </div>
            ))}
          </div>
          <div className="tw-klappe-fuss" aria-hidden="true"><kbd>↓</kbd> wählen, <kbd>Enter</kbd> öffnen, <kbd>Esc</kbd> schließen</div>
        </Klappe>
      ) : null}
      <span className="tw-visually-hidden" role="status">{zeigt ? `${treffer.length} ${treffer.length === 1 ? 'Funktion' : 'Funktionen'}, mit Pfeil nach unten wählen` : ''}</span>
    </>
  )
}
