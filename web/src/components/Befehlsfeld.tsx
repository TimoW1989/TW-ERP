import { useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import type { Ich } from '../lib/api'
import { enterText } from '../lib/befehl'
import { erlaubteFunktionen, vorschlaege } from '../lib/funktionen'
import type { Route } from '../lib/router'
import { Klappe, zeigeZeile } from './Klappe'

/**
 * Feld in der Kopfleiste: Kürzel, Nummer, gescanntes Etikett oder der Name einer Funktion. Die Vorschläge sind nie vorgewählt: Enter ohne Pfeiltaste
 * geht immer an `onEnter`, ein Scan (Zeichen und Enter in einem Zug) bleibt deshalb nie an einem Vorschlag hängen. Was Enter gerade tut, steht darunter.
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
  const liste = useRef<HTMLDivElement>(null)
  const [offen, setOffen] = useState(false)
  const [aktiv, setAktiv] = useState(-1)
  const erlaubt = useMemo(() => erlaubteFunktionen(ich), [ich])
  const treffer = useMemo(() => (offen ? vorschlaege(wert, erlaubt) : []), [offen, wert, erlaubt])
  const zeigt = treffer.length > 0
  const enter = zeigt ? enterText(wert) : ''
  const zu = () => { setOffen(false); setAktiv(-1) }
  // Kleines Fenster oder starker Zoom: Die Liste scrollt, der gewählte Vorschlag bleibt im Bild.
  useLayoutEffect(() => { zeigeZeile(liste.current, aktiv < 0 ? null : document.getElementById(`befehl-${aktiv}`)) }, [aktiv])

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (zeigt && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
      e.preventDefault()
      // Eine Stelle vor dem ersten Vorschlag ist das Feld selbst: von dort gilt wieder, was getippt ist.
      const stellen = treffer.length + 1
      setAktiv((a) => ((a + 1 + (e.key === 'ArrowDown' ? 1 : -1) + stellen) % stellen) - 1)
      return
    }
    if (!offen && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
      // Nach Esc oder einem Klick zurück ins Feld: Die Vorschläge zum Text, der noch dasteht.
      const wieder = vorschlaege(wert, erlaubt).length
      if (wieder === 0) return
      e.preventDefault()
      setOffen(true)
      setAktiv(e.key === 'ArrowDown' ? 0 : wieder - 1)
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
          <div ref={liste} id="befehl-liste" role="listbox" aria-label="Funktionen" className="tw-klappe-liste">
            {treffer.map((f, i) => (
              <div key={f.tcode} id={`befehl-${i}`} role="option" aria-selected={i === aktiv} data-aktiv={i === aktiv ? true : undefined} className="tw-klappe-zeile"
                // Der Fokus bleibt im Feld, sonst schlösse die Liste vor dem Klick.
                onPointerDown={(e) => e.preventDefault()} onMouseDown={(e) => e.preventDefault()} onClick={() => { zu(); onOpen(f.route) }}>
                <span className="tw-mono">{f.tcode}</span>
                <span>{f.titel}</span>
              </div>
            ))}
          </div>
          <div className="tw-klappe-fuss" aria-hidden="true">
            <div className="tw-vorschlag-enter"><kbd>Enter</kbd> {treffer[aktiv] ? `öffnet ${treffer[aktiv].tcode}` : enter}</div>
            <div><kbd>↓</kbd> wählen, <kbd>Esc</kbd> schließen</div>
          </div>
        </Klappe>
      ) : null}
      <span className="tw-visually-hidden" role="status">{zeigt ? `${treffer.length} ${treffer.length === 1 ? 'Funktion' : 'Funktionen'}, mit Pfeil nach unten wählen. Enter ${enter}.` : ''}</span>
    </>
  )
}
