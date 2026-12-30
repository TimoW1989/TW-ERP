import { useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react'
import type { Ich } from '../../lib/api'
import { aufSpalten, merkeOffeneGruppen, offeneGruppen, verzeichnis, type Funktion, type GruppenId, type Verzeichnisgruppe } from '../../lib/funktionen'
import { hrefFor } from '../../lib/router'
import { Anlegen } from './Anlegen'
import type { Zaehlerstand } from './zaehlerstand'

/** Schmalste Spalte und Abstand in px: „Fertigungsaufträge“ mit Zahl und „+“ passt hinein. */
const SPALTE = 228
const ABSTAND = 20

/** Alles, was der Benutzer öffnen darf, nach dem Betriebsablauf; jede Zeile ist ein direkter Weg. */
export function Funktionsverzeichnis({ ich, funktionen, zaehler }: { ich: Ich; funktionen: readonly Funktion[]; zaehler: Zaehlerstand }) {
  const flaeche = useRef<HTMLDivElement>(null)
  const [breite, setBreite] = useState(0)
  const [offen, setOffen] = useState<readonly GruppenId[]>(() => offeneGruppen(window.localStorage, ich))
  useLayoutEffect(() => {
    const el = flaeche.current
    if (!el) return
    const miss = () => {
      const stil = getComputedStyle(el)
      setBreite(el.clientWidth - (parseFloat(stil.paddingLeft) || 0) - (parseFloat(stil.paddingRight) || 0))
    }
    miss()
    if (typeof ResizeObserver === 'undefined') return
    const beobachter = new ResizeObserver(miss)
    beobachter.observe(el)
    return () => beobachter.disconnect()
  }, [])
  const spalten = Math.max(1, Math.floor((breite + ABSTAND) / (SPALTE + ABSTAND)))
  const satz = useMemo(() => aufSpalten(verzeichnis(funktionen), spalten), [funktionen, spalten])
  const klappe = (id: GruppenId, auf: boolean) => {
    if (offen.includes(id) === auf) return
    const neu = auf ? [...offen, id] : offen.filter((x) => x !== id)
    setOffen(neu)
    merkeOffeneGruppen(window.localStorage, ich, neu)
  }
  return (
    <section aria-labelledby="alle-titel">
      <div className="tw-start-kopf"><h2 id="alle-titel" className="tw-group-title">Alle Funktionen</h2><p className="tw-start-hinweis tw-verz-hinweis">Name oder Kürzel oben ins Feld tippen findet jede davon</p></div>
      <div ref={flaeche} className="tw-verz" onKeyDown={wandere}>
        {satz.map((gruppen) => (
          <div key={gruppen[0]?.id} className="tw-verz-spalte">
            {gruppen.map((g) => <Gruppe key={g.id} gruppe={g} zaehler={zaehler} offen={offen.includes(g.id)} onKlappe={(auf) => klappe(g.id, auf)} />)}
          </div>
        ))}
      </div>
    </section>
  )
}

function Gruppe({ gruppe: g, zaehler, offen, onKlappe }: { gruppe: Verzeichnisgruppe; zaehler: Zaehlerstand; offen: boolean; onKlappe: (auf: boolean) => void }) {
  return (
    <section className="tw-verz-gruppe" aria-labelledby={`grp-${g.id}`}>
      <h3 id={`grp-${g.id}`}>{g.titel}</h3>
      {g.funktionen.length > 0 ? <ul>{g.funktionen.map((f) => <Zeile key={f.tcode} funktion={f} zaehler={zaehler} />)}</ul> : null}
      {g.einrichten.length > 0 ? (
        <details className="tw-fn-einr" open={offen} onToggle={(e) => { const auf = e.currentTarget.open; onKlappe(auf) }}>
          <summary>Einrichten<span className="tw-visually-hidden"> {g.titel},</span><span className="tw-fn-anzahl">{g.einrichten.length}</span></summary>
          <ul>{g.einrichten.map((f) => <Zeile key={f.tcode} funktion={f} zaehler={zaehler} />)}</ul>
        </details>
      ) : null}
    </section>
  )
}

function Zeile({ funktion: f, zaehler }: { funktion: Funktion; zaehler: Zaehlerstand }) {
  const z = zaehler.von(f.tcode)
  const dringend = z?.dringend ? ' tw-dringend' : ''
  return (
    <li className="tw-fn">
      <a className="tw-fn-link" href={hrefFor(f.route)} title={f.text}>
        <span className="tw-fn-code">{f.tcode}</span>
        <span className="tw-fn-titel">{f.titel}</span>
        {/* Breite Spalte: der Text; schmale: nur die Zahl, ihr Text für Vorleser und als Hinweis. */}
        {z ? <span className={`tw-fn-zahl${dringend}`}>{z.text}</span> : null}
        {z ? <span className={`tw-fn-pille${dringend}`} title={z.text}><span aria-hidden="true">{z.zahl > 99 ? '99+' : z.zahl}</span><span className="tw-visually-hidden">{z.text}</span></span> : null}
      </a>
      <Anlegen funktion={f} />
    </li>
  )
}

/** Pfeile von Zeile zu Zeile, Pos1 und Ende an die Ränder; Tab geht wie immer auch zum „+“. */
function wandere(e: KeyboardEvent<HTMLDivElement>) {
  if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(e.key) || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return
  const ziele = [...e.currentTarget.querySelectorAll<HTMLElement>('.tw-fn-link, summary')].filter((x) => x.tagName === 'SUMMARY' || !x.closest('details:not([open])'))
  const hier = ziele.findIndex((x) => x === document.activeElement || (x.classList.contains('tw-fn-link') && x.parentElement?.contains(document.activeElement)))
  if (hier < 0) return
  e.preventDefault()
  ziele[e.key === 'Home' ? 0 : e.key === 'End' ? ziele.length - 1 : Math.max(0, Math.min(ziele.length - 1, hier + (e.key === 'ArrowDown' ? 1 : -1)))]?.focus()
}
