import { useCallback, useImperativeHandle, useLayoutEffect, useRef, useState, type KeyboardEvent, type Ref } from 'react'
import { normalisiere } from '../lib/suche'
import { gruppiere, Tastenhinweis, TIPPPAUSE_MS } from './Auswahlliste'
import { Klappe } from './Klappe'

export interface Menueeintrag { wert: string; text: string; /** Kürzel links; Tippen springt dorthin. */ kuerzel?: string; zusatz?: string; gruppe?: string }

/** Von außen öffnen, z. B. mit der Einfg-Taste. */
export interface Menuesteuerung { oeffne: () => void }

/**
 * Knopf mit aufklappendem Menü für Befehle („Element hinzufügen“, „Baustein einfügen“); eine Auswahl führt aus und merkt sich
 * nichts – für Werte die Auswahlliste nehmen. Tasten: ↓ ↑ Pos1 Ende, Buchstaben springen zum Kürzel oder Text, Enter führt aus, Esc schließt.
 */
export function Menueknopf({ id, text, label, taste, eintraege, onWahl, steuerung, disabled, className, ohneTab = false }: {
  id?: string
  text: string
  /** Vorgelesener Name, wenn der Text allein nicht sagt, wozu die Befehle gehören (je Tabellenzeile). */
  label?: string
  /** Tastenkappe im Knopf, z. B. „Einfg“ (die Taste behandelt der Aufrufer und ruft oeffne). */
  taste?: string
  eintraege: readonly Menueeintrag[]
  onWahl: (wert: string) => void
  steuerung?: Ref<Menuesteuerung>
  disabled?: boolean
  className?: string
  /** Kein Halt auf dem Weg mit Tab: Der Befehl ist mit der Tastatur anders erreichbar (z. B. F2 in einer Tabelle). */
  ohneTab?: boolean
}) {
  const knopf = useRef<HTMLButtonElement>(null)
  const menue = useRef<HTMLDivElement>(null)
  const tippen = useRef({ text: '', zeit: 0 })
  const [offen, setOffen] = useState(false)

  const punkte = () => [...(menue.current?.querySelectorAll<HTMLButtonElement>('[role="menuitem"]') ?? [])]
  const schliesse = useCallback(() => setOffen(false), [])
  const zurueck = () => { setOffen(false); knopf.current?.focus() }
  useImperativeHandle(steuerung, () => ({ oeffne: () => { if (!disabled && eintraege.length > 0) setOffen(true) } }), [disabled, eintraege.length])
  useLayoutEffect(() => {
    if (offen) menue.current?.querySelector<HTMLButtonElement>('[role="menuitem"]')?.focus({ preventScroll: true })
  }, [offen])

  const onMenueTaste = (e: KeyboardEvent) => {
    if (e.ctrlKey || e.metaKey || e.altKey) return
    const liste = punkte()
    const i = liste.indexOf(document.activeElement as HTMLButtonElement)
    const gehe = (n: number) => { e.preventDefault(); e.stopPropagation(); liste[(n + liste.length) % liste.length]?.focus() }
    if (e.key === 'ArrowDown') gehe(i + 1)
    else if (e.key === 'ArrowUp') gehe(i - 1)
    else if (e.key === 'Home') gehe(0)
    else if (e.key === 'End') gehe(liste.length - 1)
    else if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); zurueck() }
    else if (e.key === 'Tab') setOffen(false)
    else if (e.key.length === 1 && e.key !== ' ') {
      const s = (e.timeStamp - tippen.current.zeit < TIPPPAUSE_MS ? tippen.current.text : '') + e.key
      tippen.current = { text: s, zeit: e.timeStamp }
      const beginnt = (t?: string) => normalisiere(t).startsWith(normalisiere(s))
      const n = eintraege.findIndex((x) => beginnt(x.kuerzel))
      const m = n >= 0 ? n : eintraege.findIndex((x) => beginnt(x.text))
      if (m >= 0) gehe(m)
    }
  }

  return (
    <>
      <button ref={knopf} id={id} type="button" className={['tw-btn tw-btn-menue', className ?? ''].filter(Boolean).join(' ')} disabled={disabled || eintraege.length === 0}
        tabIndex={ohneTab ? -1 : undefined} aria-haspopup="menu" aria-expanded={offen} aria-label={label}
        onClick={() => setOffen((o) => !o)}
        onKeyDown={(e) => { if (!offen && (e.key === 'ArrowDown' || e.key === 'F4')) { e.preventDefault(); e.stopPropagation(); setOffen(true) } }}>
        <span>{text}{taste ? <> <span className="tw-btn-key" aria-hidden="true">{taste}</span></> : null}</span>
      </button>
      {offen ? (
        <Klappe anker={knopf} onSchliessen={schliesse} className="tw-klappe-sp3">
          <div ref={menue} role="menu" aria-label={label ?? text} className="tw-klappe-liste" onKeyDown={onMenueTaste}>
            {gruppiere(eintraege).map((g) => (
              <div key={`${g.gruppe ?? ''}-${g.start}`} role="group" aria-label={g.gruppe ?? text} className="tw-klappe-gruppe">
                {g.gruppe ? <div role="presentation" className="tw-klappe-titel">{g.gruppe}</div> : null}
                {g.eintraege.map((x) => (
                  <button key={x.wert} type="button" role="menuitem" tabIndex={-1} className="tw-klappe-zeile" data-wert={x.wert} onClick={() => { zurueck(); onWahl(x.wert) }}>
                    <span className="tw-mono tw-muted">{x.kuerzel ?? ''}</span>
                    <span>{x.text}</span>
                    <span className="tw-muted">{x.zusatz ?? ''}</span>
                  </button>
                ))}
              </div>
            ))}
          </div>
          <Tastenhinweis />
        </Klappe>
      ) : null}
    </>
  )
}
