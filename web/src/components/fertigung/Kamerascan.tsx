import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { Dialog } from '../Dialog'

interface Leser { detect: (bild: HTMLVideoElement) => Promise<{ rawValue: string }[]> }
type Leserklasse = new (o: { formats: string[] }) => Leser
const leserklasse = (): Leserklasse | undefined => (globalThis as { BarcodeDetector?: Leserklasse }).BarcodeDetector

/** Nur wo der Browser Codes selbst erkennt und die Kamera erlaubt (verschlüsselte Seite). */
export const kameraMoeglich = (): boolean => leserklasse() !== undefined && typeof navigator.mediaDevices?.getUserMedia === 'function'

const ABSTAND_MS = 200

/** Code mit der Kamera des Handys lesen. */
export function Kamerascan({ onCode, onAbbruch }: { onCode: (code: string) => void; onAbbruch: () => void }) {
  const bild = useRef<HTMLVideoElement>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const gelesen = useEffectEvent(onCode)
  useEffect(() => {
    let aus = false
    let uhr = 0
    let strom: MediaStream | null = null
    const Klasse = leserklasse()
    const starte = async () => {
      if (!Klasse) return
      const leser = new Klasse({ formats: ['qr_code'] })
      const s = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } })
      if (aus || !bild.current) { s.getTracks().forEach((t) => t.stop()); return }
      strom = s
      bild.current.srcObject = s
      await bild.current.play()
      const lies = async () => {
        if (aus || !bild.current) return
        const code = (await leser.detect(bild.current).catch(() => []))[0]?.rawValue
        // Der Dialog kann inzwischen zu sein.
        if (code && !(aus as boolean)) { gelesen(code); return }
        uhr = window.setTimeout(() => void lies(), ABSTAND_MS)
      }
      void lies()
    }
    starte().catch(() => { if (!aus) setFehler('Die Kamera ist nicht erreichbar. Bitte im Browser erlauben oder die Nummer eintippen.') })
    return () => { aus = true; window.clearTimeout(uhr); strom?.getTracks().forEach((t) => t.stop()) }
  }, [])
  return (
    <Dialog id="rm-kamera" titel="Karte in das Bild halten" onAbbruch={onAbbruch} formular>
      {fehler ? <p className="tw-msg-error" role="alert">{fehler}</p> : <video ref={bild} className="tw-rm-kamera" muted playsInline aria-label="Bild der Kamera" />}
      <div className="tw-frage-aktionen"><button type="button" className="tw-btn tw-rm-knopf" data-startfokus onClick={onAbbruch}>Schließen</button></div>
    </Dialog>
  )
}
