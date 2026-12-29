import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import { groesseText } from '../../lib/dokumente'
import { zuletztTastatur } from '../../lib/fokus'
import { hinweisangaben, istStep, seiteUrl, type Fundstelle, type Zeichnungsdatei } from '../../lib/zeichnungen'

const STUFEN = [1, 1.5, 2.2, 3.2, 4.5] as const
const NAH = 2

/** Vergrößerung eines Blatts; `ganz`: Knopf zurück zur Ausgangsansicht. */
export function useBlattzoom(anfang: number) {
  const [stufe, setStufe] = useState(anfang)
  return {
    zoom: STUFEN[stufe] ?? 1,
    knoepfe: (nah: string) => (
      <span className="tw-form-row">
        <button type="button" className="tw-btn tw-btn-transparent" aria-label="Kleiner" disabled={stufe === 0} onClick={() => setStufe(stufe - 1)}>−</button>
        <button type="button" className="tw-btn tw-btn-transparent" aria-label="Größer" disabled={stufe === STUFEN.length - 1} onClick={() => setStufe(stufe + 1)}>+</button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setStufe(stufe === 0 ? NAH : 0)}>{stufe === 0 ? nah : 'Ganzes Blatt'}</button>
      </span>
    ),
  }
}

/**
 * Bild vom Server. Ein aus der Seite genommenes `<img>` lädt im Browser weiter; ist die Datei inzwischen weggelassen oder umgezogen, endet das mit
 * 404. Deshalb bricht das Entfernen den Abruf ab. `adresse` null: nichts abrufen.
 */
function Serverbild({ adresse, alt, onDa, onFehlt }: { adresse: string | null; alt: string; onDa: () => void; onFehlt: () => void }) {
  const bild = useRef<HTMLImageElement>(null)
  useLayoutEffect(() => {
    const b = bild.current
    if (!b || adresse === null) return
    b.src = adresse
    return () => b.removeAttribute('src')
  }, [adresse])
  return <img ref={bild} alt={alt} onLoad={onDa} onError={onFehlt} />
}

/**
 * Bild einer Seite, verschiebbar, mit Rahmen an der Fundstelle. Das Bild rechnet der Server, der Browser bekommt die fremde Datei nicht.
 * `ruht`: Die Datei zieht gerade um; ein schon geladenes Bild bleibt stehen, ein fehlendes wird erst danach geholt.
 */
export function Blattbild({ url, name, seite, zoom, stelle, feld = null, ruht = false, onFehlt }: { url: string; name: string; seite: number; zoom: number; stelle: Fundstelle | null; feld?: string | null; ruht?: boolean; onFehlt: () => void }) {
  const [da, setDa] = useState<string | null>(null)
  const flaeche = useRef<HTMLDivElement>(null)
  // Ohne Fundstelle zeigt der Ausschnitt die Ecke, in der das Schriftfeld fast immer steht.
  const [x, y] = stelle ? [stelle.x + stelle.breite / 2, stelle.y + stelle.hoehe / 2] : [0.85, 0.9]
  const geladen = da === url
  const gezeigt = stelle !== null
  useEffect(() => {
    const f = flaeche.current
    if (!f || !geladen) return
    f.scrollLeft = x * f.scrollWidth - f.clientWidth / 2
    f.scrollTop = y * f.scrollHeight - f.clientHeight / 2
    // Meldung und Ablage schieben das Blatt unter den Rand: Wer mit der Tastatur ins Feld geht, soll die Fundstelle sehen, ohne zu blättern.
    // Nach der Maus nie: Die Seite rückte unter dem Zeiger weg, und der Klick ginge daneben.
    if (gezeigt && zuletztTastatur()) f.scrollIntoView?.({ block: 'nearest' })
  }, [x, y, zoom, geladen, gezeigt])
  return (
    // Mit den Pfeiltasten verschiebbar, deshalb erreichbar.
    <div ref={flaeche} className="tw-blatt-flaeche" tabIndex={0} role="group" aria-label={`Zeichnung ${name}`}>
      <div className="tw-blatt-seite" style={{ '--zoom': `${zoom * 100}%` } as CSSProperties}>
        <Serverbild key={url} adresse={ruht && !geladen ? null : url} alt={`Zeichnung ${name}, Seite ${seite}`} onDa={() => setDa(url)} onFehlt={onFehlt} />
        {stelle && geladen ? <span className="tw-blatt-rahmen" data-testid="fundstelle" title={feld ?? undefined} style={{ '--x': `${stelle.x * 100}%`, '--y': `${stelle.y * 100}%`, '--b': `${stelle.breite * 100}%`, '--h': `${stelle.hoehe * 100}%` } as CSSProperties} /> : null}
      </div>
    </div>
  )
}

/**
 * Seite einer Zeichnung mit Rahmen an der Fundstelle. Mit jeder neuen Fundstelle rückt der Ausschnitt nach; „Ganzes Blatt“ und die Vergrößerung bleiben
 * gemerkt, solange die Fläche steht.
 */
export function Zeichnungsblatt({ datei, stelle, feld, ruht }: { datei: Zeichnungsdatei; stelle: Fundstelle | null; /** Name des Felds, zu dem der Rahmen gehört. */ feld: string | null; /** Die Datei wird gerade an ihr Teil gelegt. */ ruht: boolean }) {
  const { zoom, knoepfe } = useBlattzoom(NAH)
  const [fehlt, setFehlt] = useState<string | null>(null)
  const name = datei.datei.name
  const seite = stelle?.seite ?? 1
  const url = datei.verweis && !istStep(name) && datei.ergebnis?.stand !== 'Beschaedigt' && datei.ergebnis?.stand !== 'Geschuetzt' ? seiteUrl(datei.verweis, seite) : null
  const hinweise = hinweisangaben(datei)

  return (
    <figure className="tw-blatt">
      <figcaption className="tw-blatt-kopf">
        <span className="tw-blatt-name">{name} <span className="tw-muted">{groesseText(datei.datei.size)}{datei.ergebnis && datei.ergebnis.seiten > 1 ? `, Seite ${seite} von ${datei.ergebnis.seiten}` : ''}</span></span>
        {url ? knoepfe('Schriftfeld') : null}
      </figcaption>
      {datei.meldung ? <p className="tw-an-zusatz tw-an-warnung">{datei.meldung}</p> : null}
      {url && fehlt !== url ? <Blattbild url={url} name={name} seite={seite} zoom={zoom} stelle={stelle} feld={feld} ruht={ruht} onFehlt={() => setFehlt(url)} />
        : <p className="tw-blatt-leer tw-muted">{istStep(name) ? 'Zum 3D-Modell gibt es hier kein Bild.' : 'Zu dieser Datei gibt es kein Bild. Sie wird trotzdem abgelegt.'}</p>}
      {hinweise.length ? <p className="tw-caption">{hinweise.join(' · ')}</p> : null}
    </figure>
  )
}
