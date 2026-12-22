import { useEffect, useRef } from 'react'
import { inhaltUrl, type Dokumentversion } from '../../lib/dokumente'

/**
 * Datei in der Anwendung ansehen. PDF zeigt der Betrachter des Browsers im eigenen Rahmen; die Antwort des Servers verbietet ihm jedes
 * Nachladen und Skripte im Namen der Anwendung. Bilder stehen als Bild da, nie als Dokument.
 */
export function Dokumentansicht({ id, version, onSchliessen }: { id: string; version: Dokumentversion; onSchliessen: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  useEffect(() => {
    const d = dialog.current
    const vorher = document.activeElement
    if (d && !d.open) d.showModal()
    d?.querySelector<HTMLElement>('[data-startfokus]')?.focus()
    return () => {
      d?.close()
      if (vorher instanceof HTMLElement && vorher.isConnected) vorher.focus({ preventScroll: true })
    }
  }, [])
  const url = inhaltUrl(id, version.nummer, true)
  const pdf = /\.pdf$/i.test(version.dateiname)
  const anzeigbar = !pdf || navigator.pdfViewerEnabled !== false
  return (
    <dialog ref={dialog} className="tw-dialog tw-detail" aria-labelledby="dok-ansicht-titel" onCancel={(e) => { e.preventDefault(); onSchliessen() }}
      onKeyDown={(e) => {
        e.stopPropagation()
        if (e.key === 'F3' || ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's')) e.preventDefault()
      }}>
      <header className="tw-detail-head">
        <h2 id="dok-ansicht-titel" className="tw-detail-title">{`${version.dateiname} · Version ${version.nummer}`}</h2>
        <div className="tw-form-row">
          <a className="tw-btn" href={inhaltUrl(id, version.nummer)} download={version.dateiname}>Herunterladen</a>
          {anzeigbar ? <a className="tw-btn" href={url} target="_blank" rel="noopener noreferrer">Eigenes Fenster</a> : null}
          <button type="button" className="tw-btn tw-btn-emphasized" data-startfokus onClick={onSchliessen}>Schließen <span className="tw-btn-key" aria-hidden="true">Esc</span></button>
        </div>
      </header>
      {!anzeigbar ? <p className="tw-dok-leer">Dieser Browser zeigt keine PDF an. Bitte herunterladen.</p>
        : pdf ? <iframe className="tw-dok-rahmen" title={version.dateiname} src={`${url}#view=Fit`} referrerPolicy="no-referrer" />
        : <div className="tw-dok-bild"><img src={url} alt={version.dateiname} /></div>}
    </dialog>
  )
}
