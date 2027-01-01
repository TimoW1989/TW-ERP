import { useEffect, useEffectEvent, useRef, type ReactNode } from 'react'
import { MessageStrip } from './MessageStrip'
import { formatNumber } from '../lib/format'
import { letzteSeite, type Listenseite } from '../lib/listen'

/**
 * Suchfeld einer Liste; Enter öffnet den Eintrag, wenn genau einer übrig ist. Sucht der Server, ist `aktuell` false, bis die Antwort zur
 * Eingabe da ist: ein Enter davor (Scanner, schnelles Tippen) gilt dann für das Ergebnis, nie für die alten Zeilen.
 */
export function Suchfeld<T>({ id, value, onChange, placeholder, treffer, aktuell = true, onOeffne }: {
  id: string
  value: string
  onChange: (text: string) => void
  placeholder: string
  treffer: readonly T[]
  aktuell?: boolean
  onOeffne: (eintrag: T) => void
}) {
  const enter = useRef(false)
  const oeffne = useEffectEvent(() => {
    const einziger = treffer[0]
    if (treffer.length === 1 && einziger !== undefined) onOeffne(einziger)
  })
  useEffect(() => {
    if (!aktuell || !enter.current) return
    enter.current = false
    oeffne()
  }, [aktuell])
  return (
    <div className="tw-field">
      <label htmlFor={id} className="tw-label">Suche</label>
      <div className="tw-control tw-control-search">
        <input id={id} className="tw-input" type="search" placeholder={placeholder} value={value} maxLength={200} autoComplete="off" onChange={(e) => { enter.current = false; onChange(e.target.value) }}
          onKeyDown={(e) => {
            if (e.key !== 'Enter' || !value.trim()) return
            const einziger = treffer[0]
            if (!aktuell) {
              e.preventDefault()
              enter.current = true
            } else if (treffer.length === 1 && einziger !== undefined) {
              e.preventDefault()
              onOeffne(einziger)
            }
          }} />
      </div>
    </div>
  )
}

const anzahl = (n: number) => formatNumber(n, 0)

/** Trefferzahl direkt neben den Filtern: „16 von 16 Artikeln“; `gesamt` null = lädt noch. `mehrzahl` im Dativ. */
export function Trefferzahl({ sichtbar, gesamt, mehrzahl, einzahl, zusatz }: { sichtbar: number; gesamt: number | null; mehrzahl: string; einzahl: string; zusatz?: string }) {
  return (
    <p className="tw-filterbar-count" aria-live="polite">
      {gesamt === null ? 'wird geladen …' : `${anzahl(sichtbar)} von ${anzahl(gesamt)} ${gesamt === 1 ? einzahl : mehrzahl}${zusatz ? ` · ${zusatz}` : ''}`}
    </p>
  )
}

/** Zahl am Schalter einer Liste. Vor der ersten Antwort bleibt ihr Platz leer: Eine 0 hieße, es gebe nichts zu tun. */
export function Schalterzahl({ zahl }: { zahl: number | undefined }) {
  return <span className="tw-fa-zahl">{zahl === undefined ? '\u2007' : anzahl(zahl)}</span>
}

/** Die Suche trifft auch, was der Stand gerade verbirgt: Anzahl mit einem Klick zeigen, danach zurück zur Auswahl. */
export function AndereStaende({ anzahl: n, alle, onAlle }: { anzahl: number; alle: boolean; onAlle: (an: boolean) => void }) {
  if (!alle && n === 0) return null
  return <p className="tw-filterbar-count">{alle ? 'Alle Stände. ' : ''}<button type="button" className="tw-link" onClick={() => onAlle(!alle)}>{alle ? 'Nur die Auswahl zeigen' : `${anzahl(n)} Treffer in anderen Ständen anzeigen`}</button></p>
}

/** Das Gesuchte gibt es so nicht: Was darunter steht, ist nur ähnlich geschrieben. */
export function AehnlicheTreffer({ suche }: { suche: string }) {
  return <MessageStrip tone="information" title={`„${suche.trim()}“ gibt es so nicht.`}>Gezeigt werden ähnliche Schreibweisen.</MessageStrip>
}

/** Tabellenzeile ohne Treffer: noch nichts angelegt oder Filter zu eng, dann mit „Filter zurücksetzen“. */
/** `onSucheLeeren`: „Filter zurücksetzen“ behält dann die Suche; ist nichts gefiltert (`gefiltert` false), hilft nur, sie zu leeren. */
export function KeineTreffer({ spalten, leer, leerText, text, onZuruecksetzen, gefiltert = true, onSucheLeeren, andereStaende = 0, onAndere }: { /** Treffer, die der Status verbirgt: Genau hier sucht man danach. */ andereStaende?: number; onAndere?: () => void; spalten: number; leer: boolean; leerText: ReactNode; text: string; onZuruecksetzen: () => void; gefiltert?: boolean; onSucheLeeren?: () => void }) {
  return (
    <tr>
      <td colSpan={spalten} className="tw-muted">
        {leer ? leerText : andereStaende > 0 && onAndere ? <>{andereStaende === 1 ? 'Der einzige Treffer hat' : `Alle ${anzahl(andereStaende)} Treffer haben`} einen anderen Stand. <button type="button" className="tw-btn" onClick={onAndere}>Treffer anzeigen</button></> : <>{text}{gefiltert || !onSucheLeeren ? <> <button type="button" className="tw-link" onClick={onZuruecksetzen}>Filter zurücksetzen</button></> : null}{onSucheLeeren ? <> <button type="button" className="tw-link" onClick={onSucheLeeren}>Suche leeren</button></> : null}</>}
      </td>
    </tr>
  )
}

/** Spaltenkopf, der am Server sortiert: Klick bzw. Enter aufsteigend, noch einmal absteigend. `feld` = Sortierfeld des Endpunkts. */
export function Sortierkopf({ feld, sortierung, onSortiere, children, className }: { feld: string; sortierung: string; onSortiere: (sortierung: string) => void; children: ReactNode; className?: string }) {
  const richtung = sortierung === feld ? 'ascending' : sortierung === `-${feld}` ? 'descending' : undefined
  return (
    <th scope="col" className={['tw-th-sort', className].filter(Boolean).join(' ')} aria-sort={richtung}>
      <button type="button" onClick={() => onSortiere(richtung === 'ascending' ? `-${feld}` : feld)}>{children}</button>
    </th>
  )
}

/**
 * Blättern unter der Tabelle, nur bei mehr als einer Seite; Alt+Bild ab/auf blättert von überall in der Liste. Die Knöpfe bleiben am Rand
 * fokussierbar (aria-disabled), sonst verlöre man auf der letzten Seite den Fokus.
 */
export function Seitenwahl({ liste, onSeite }: { liste: Listenseite<unknown> | null; onSeite: (seite: number) => void }) {
  const leiste = useRef<HTMLElement>(null)
  const seiten = liste ? letzteSeite(liste) : 1
  const seite = liste?.seite ?? 1
  const gehe = (ziel: number) => {
    if (ziel < 1 || ziel > seiten || ziel === seite) return
    onSeite(ziel)
    leiste.current?.closest('.tw-main')?.scrollTo?.({ top: 0 })
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (!e.altKey || (e.key !== 'PageDown' && e.key !== 'PageUp') || document.querySelector('dialog[open]')) return
    e.preventDefault()
    gehe(seite + (e.key === 'PageDown' ? 1 : -1))
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  if (!liste || seiten < 2) return null
  const knopf = (text: string, ziel: number, title?: string) => (
    <button type="button" className="tw-btn tw-btn-transparent" title={title} aria-disabled={ziel < 1 || ziel > seiten || ziel === seite || undefined} onClick={() => gehe(ziel)}>{text}</button>
  )
  const von = (seite - 1) * liste.groesse + 1
  return (
    <nav ref={leiste} className="tw-seitenwahl" aria-label="Seiten">
      {knopf('Erste', 1)}
      {knopf('Zurück', seite - 1, 'Vorige Seite (Alt+Bild auf)')}
      <span role="status">{`Seite ${anzahl(seite)} von ${anzahl(seiten)} · Zeile ${anzahl(von)} bis ${anzahl(von + liste.zeilen.length - 1)}`}</span>
      {knopf('Weiter', seite + 1, 'Nächste Seite (Alt+Bild ab)')}
      {knopf('Letzte', seiten)}
    </nav>
  )
}
