import { useEffect, useEffectEvent, useRef, useState, type DragEvent as ReactDragEvent, type ReactNode } from 'react'
import { ausZwischenablage, type Dokumentstamm } from '../../lib/dokumente'

const mitDateien = (e: DragEvent | ReactDragEvent) => e.dataTransfer?.types.includes('Files') ?? false

/**
 * Fläche, die Dateien annimmt: Ziehen, Auswählen, Einfügen (Strg+V irgendwo auf der Seite). Höchstens eine je Seite. Neben der Fläche
 * losgelassene Dateien öffnet der Browser sonst anstelle der Seite, Eingaben gingen verloren; das unterbindet sie.
 */
export function Dateiannahme({ id, stamm, laeuft = null, onDateien, hinweis, ueberall = false, children, className }: {
  id: string
  stamm: Dokumentstamm | null
  /** Text, solange etwas übertragen wird; währenddessen nimmt die Fläche nichts an. */
  laeuft?: string | null
  onDateien: (dateien: File[]) => void
  hinweis?: string
  /** Die ganze Seite nimmt Dateien an, nicht nur die Fläche. */
  ueberall?: boolean
  /** Liste der Dokumente; ein Element mit eigenem Ablegen ruft dort stopPropagation. */
  children?: ReactNode
  className?: string
}) {
  const eingabe = useRef<HTMLInputElement>(null)
  const tiefe = useRef(0)
  const [zieht, setZieht] = useState(false)
  const nimm = (dateien: File[]) => { if (dateien.length > 0 && !laeuft) onDateien(dateien) }

  const onEinfuegen = useEffectEvent((e: ClipboardEvent) => {
    if (e.defaultPrevented || document.querySelector('dialog[open]')) return
    const dateien = ausZwischenablage(e.clipboardData)
    if (dateien.length === 0) return
    e.preventDefault()
    nimm(dateien)
  })
  const onDaneben = useEffectEvent((e: DragEvent) => {
    if (!mitDateien(e) || e.defaultPrevented) return
    e.preventDefault()
    const nimmt = ueberall && !laeuft && !document.querySelector('dialog[open]')
    if (e.dataTransfer) e.dataTransfer.dropEffect = nimmt ? 'copy' : 'none'
    if (nimmt) setZieht(e.type === 'dragover')
    if (nimmt && e.type === 'drop') nimm([...(e.dataTransfer?.files ?? [])])
  })
  const onFort = useEffectEvent((e: DragEvent) => { if (ueberall && e.relatedTarget === null) setZieht(false) })
  useEffect(() => {
    const einfuegen = (e: ClipboardEvent) => onEinfuegen(e)
    const daneben = (e: DragEvent) => onDaneben(e)
    const fort = (e: DragEvent) => onFort(e)
    window.addEventListener('paste', einfuegen)
    window.addEventListener('dragover', daneben)
    window.addEventListener('drop', daneben)
    window.addEventListener('dragleave', fort)
    return () => {
      window.removeEventListener('dragleave', fort)
      window.removeEventListener('paste', einfuegen)
      window.removeEventListener('dragover', daneben)
      window.removeEventListener('drop', daneben)
    }
  }, [])

  const endungen = stamm?.endungen.join(',')
  return (
    <div className={['tw-annahme', zieht ? 'tw-annahme-zieht' : '', className ?? ''].filter(Boolean).join(' ')} data-testid={id}
      onDragEnter={(e) => { if (mitDateien(e)) { tiefe.current++; setZieht(true) } }}
      onDragLeave={(e) => { if (mitDateien(e) && --tiefe.current <= 0) { tiefe.current = 0; setZieht(false) } }}
      onDragOver={(e) => { if (mitDateien(e)) { e.preventDefault(); e.dataTransfer.dropEffect = laeuft ? 'none' : 'copy' } }}
      onDropCapture={() => { tiefe.current = 0; setZieht(false) }}
      onDrop={(e) => { if (mitDateien(e)) { e.preventDefault(); nimm([...e.dataTransfer.files]) } }}>
      {children}
      <div className="tw-annahme-fuss">
        <input ref={eingabe} type="file" multiple hidden accept={endungen} aria-label="Dateien wählen" data-testid={`${id}-dateien`}
          onChange={(e) => { const dateien = [...(e.target.files ?? [])]; e.target.value = ''; nimm(dateien) }} />
        <button type="button" className="tw-btn" disabled={laeuft !== null} onClick={() => eingabe.current?.click()}>Dateien wählen</button>
        <p className="tw-caption" role="status">{laeuft ?? hinweis ?? 'oder hierher ziehen oder mit Strg+V einfügen'}</p>
      </div>
    </div>
  )
}
