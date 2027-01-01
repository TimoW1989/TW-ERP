import { useEffect, useState, type ReactNode } from 'react'
import { fehlertext } from '../../lib/api'
import { formatNumber } from '../../lib/format'
import { SCHON_ENTNOMMEN, messwert, montagequellen, quellwert, resttext } from '../../lib/ruesten'
import { ZUSTAND, getLagerorte, type Bestandszeile, type Lagerort } from '../../lib/werkzeuge'
import { Auswahlliste } from '../Auswahlliste'

// Große Felder für Rüsten und Werkzeugausgabe (WZ25, WZ27, WZ31), im Maß der Rückmeldeseite: mit Handschuhen zu treffen.

/** Beschriftetes Feld; `kind` braucht `id`. */
export function Grossfeld({ id, label, hinweis, fehler, breit, children }: { id: string; label: string; hinweis?: string; fehler?: string; breit?: boolean; children: ReactNode }) {
  return (
    <div className={`tw-rm-feld${breit ? ' tw-rz-breit' : ''}`}>
      <label htmlFor={id}>{label}</label>
      {children}
      {fehler ? <span id={`${id}-msg`} className="tw-msg-error" role="alert">{fehler}</span> : hinweis ? <span id={`${id}-msg`} className="tw-rz-hinweis">{hinweis}</span> : null}
    </div>
  )
}
/** `mass`: gemessener Wert, mit Komma und ohne Tausenderpunkt (`liesMass`). */
export function Zahlfeld({ id, label, wert, onWert, hinweis, fehler, startfokus, mass }: { id: string; label: string; wert: string; onWert: (w: string) => void; hinweis?: string; fehler?: string; startfokus?: boolean; mass?: boolean }) {
  return (
    <Grossfeld id={id} label={label} hinweis={hinweis} fehler={fehler}>
      <input id={id} className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" autoComplete="off" maxLength={10} data-startfokus={startfokus || undefined} data-ungruppiert={mass || undefined} aria-invalid={fehler ? true : undefined} aria-describedby={fehler ?? hinweis ? `${id}-msg` : undefined} value={wert} onFocus={(e) => e.target.select()} onChange={(e) => onWert(e.target.value)} />
    </Grossfeld>
  )
}
export function Wahlfeld({ id, label, wert, onWert, eintraege, fehler, hinweis, leer = 'Bitte wählen', filter = false }: { id: string; label: string; wert: string; onWert: (w: string) => void; eintraege: readonly { wert: string; text: string }[]; fehler?: string; hinweis?: string; leer?: string; filter?: boolean }) {
  return (
    <Grossfeld id={id} label={label} fehler={fehler} hinweis={hinweis} breit>
      <div className="tw-control tw-control-select tw-rz-wahl"><Auswahlliste id={id} filter={filter} leer={wert ? undefined : leer} keineTreffer="Nichts gefunden." value={wert} onChange={(e) => onWert(e.target.value)} eintraege={eintraege} aria-invalid={fehler ? true : undefined} aria-describedby={fehler ?? hinweis ? `${id}-msg` : undefined} /></div>
    </Grossfeld>
  )
}

/** Lagerorte einmal holen; null = noch unterwegs. */
export function useOrte(): { orte: readonly Lagerort[] | null; fehler: string | null } {
  const [orte, setOrte] = useState<readonly Lagerort[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getLagerorte(ctrl.signal).then(setOrte, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(`Lagerorte nicht geladen. ${fehlertext(e)}`) })
    return () => ctrl.abort()
  }, [])
  return { orte, fehler }
}
export const orteintraege = (orte: readonly Lagerort[] | null): { wert: string; text: string }[] => (orte ?? []).filter((o) => !o.gesperrt).map((o) => ({ wert: o.id, text: o.pfad }))

export interface Teilzeile { komponente: string; bezeichnung: string; kurztext: string | null; menge: number; orte: readonly Bestandszeile[] }
/** Woher die Teile kommen: je Teil ein Platz mit genug Bestand, oder es lag schon da und wird nicht gebucht. */
export function Teilewahl({ teile, wahl, onWahl, fehler }: { teile: readonly Teilzeile[]; wahl: Readonly<Record<string, string>>; onWahl: (komponente: string, wert: string) => void; fehler: (komponente: string, i: number) => string | undefined }) {
  return (
    <ul className="tw-list-plain tw-rz-teile" aria-label="Teile">
      {teile.map((t, i) => (
        <li key={t.komponente}>
          <Wahlfeld id={`rz-teil-${t.komponente}`} label={`${t.menge > 1 ? `${formatNumber(t.menge, 0)} × ` : ''}${[t.bezeichnung, t.kurztext].filter(Boolean).join(' ')}`} leer="Bitte wählen, woher" wert={wahl[t.komponente] ?? ''} onWert={(w) => onWahl(t.komponente, w)} fehler={fehler(t.komponente, i)} hinweis={t.komponente}
            eintraege={[...montagequellen(t.orte).map((b) => ({ wert: quellwert(b), text: `${b.lagerort} · ${ZUSTAND[b.zustand]}, ${formatNumber(b.menge, 0)} da` })), { wert: SCHON_ENTNOMMEN, text: 'war schon entnommen' }]} />
        </li>
      ))}
    </ul>
  )
}

/** Länge und Radius so groß, dass man sie an der Steuerung abliest. */
export function Messwerte({ h }: { h: { laengeMm: number | null; radiusMm: number | null } & Parameters<typeof resttext>[0] }) {
  return (
    <dl className="tw-rz-masse">
      <div><dt>Länge</dt><dd>{messwert(h.laengeMm)}{h.laengeMm === null ? null : <small> mm</small>}</dd></div>
      <div><dt>Radius</dt><dd>{messwert(h.radiusMm)}{h.radiusMm === null ? null : <small> mm</small>}</dd></div>
      <div><dt>Reststand</dt><dd>{resttext(h)}</dd></div>
    </dl>
  )
}
