import type { ReactNode } from 'react'

/** Suchfeld einer Liste; Enter öffnet den Eintrag, wenn genau einer übrig ist. */
export function Suchfeld<T>({ id, value, onChange, placeholder, treffer, onOeffne }: {
  id: string
  value: string
  onChange: (text: string) => void
  placeholder: string
  treffer: readonly T[]
  onOeffne: (eintrag: T) => void
}) {
  return (
    <div className="tw-field">
      <label htmlFor={id} className="tw-label">Suche</label>
      <div className="tw-control tw-control-search">
        <input id={id} className="tw-input" type="search" placeholder={placeholder} value={value} autoComplete="off" onChange={(e) => onChange(e.target.value)}
          onKeyDown={(e) => {
            const einziger = treffer[0]
            if (e.key !== 'Enter' || !value.trim() || treffer.length !== 1 || einziger === undefined) return
            e.preventDefault()
            onOeffne(einziger)
          }} />
      </div>
    </div>
  )
}

/** Trefferzahl direkt neben den Filtern: „16 von 16 Artikeln“; `gesamt` null = lädt noch. `mehrzahl` im Dativ. */
export function Trefferzahl({ sichtbar, gesamt, mehrzahl, einzahl, zusatz }: { sichtbar: number; gesamt: number | null; mehrzahl: string; einzahl: string; zusatz?: string }) {
  return (
    <p className="tw-filterbar-count" aria-live="polite">
      {gesamt === null ? 'wird geladen …' : `${sichtbar} von ${gesamt} ${gesamt === 1 ? einzahl : mehrzahl}${zusatz ? ` · ${zusatz}` : ''}`}
    </p>
  )
}

/** Tabellenzeile ohne Treffer: noch nichts angelegt oder Filter zu eng, dann mit „Filter zurücksetzen“. */
export function KeineTreffer({ spalten, leer, leerText, text, onZuruecksetzen }: { spalten: number; leer: boolean; leerText: ReactNode; text: string; onZuruecksetzen: () => void }) {
  return (
    <tr>
      <td colSpan={spalten} className="tw-muted">
        {leer ? leerText : <>{text} <button type="button" className="tw-link" onClick={onZuruecksetzen}>Filter zurücksetzen</button></>}
      </td>
    </tr>
  )
}
