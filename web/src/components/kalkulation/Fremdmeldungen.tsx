import { useEffect, useState } from 'react'
import type { Fremdabgleich } from '../../lib/api'
import { entscheideOberflaeche, erkenneOberflaeche, type Oberflaechenvorschlag } from '../../lib/fremdleistungen'
import { formularstand } from '../../lib/ungesichert'
import { fremdFormular, uebernimmFremdpreise, type AgZeile } from '../../lib/kalkulationFormular'
import { MessageStrip } from '../MessageStrip'

const GRUND: Readonly<Record<Fremdabgleich['abweichung'], string>> = { Geaendert: 'hat sich in KA12 geändert', Entfallen: 'steht nicht mehr in KA12', Abgelaufen: 'ist abgelaufen', LieferantGesperrt: 'ist von einem Lieferanten, bei dem nicht mehr bestellt werden darf' }

/** Übernommene Fremdleistungspreise, die nicht mehr die heutigen sind; geändert wird nur auf Knopfdruck (Leitplanke B7). */
export function Fremdabweichungen({ zeilen, abgleich, aendern, nurLesen }: { zeilen: readonly AgZeile[]; abgleich: readonly Fremdabgleich[]; aendern: (f: (zeilen: AgZeile[]) => AgZeile[]) => void; nurLesen: boolean }) {
  // Was inzwischen übernommen, von Hand geändert oder entfernt ist, weicht nicht mehr ab.
  const abweichend = (a: Fremdabgleich, z: AgZeile): boolean => {
    if (!z.fremd?.quelle) return false
    if (!a.heute) return z.nummer === a.arbeitsgang
    const heute = fremdFormular(a.heute)
    return heute.quelle?.id === z.fremd.quelle.id && (formularstand(heute.quelle) !== formularstand(z.fremd.quelle) || heute.basis !== z.fremd.basis || heute.mindest !== z.fremd.mindest || heute.transport !== z.fremd.transport)
  }
  const offen = abgleich.filter((a) => zeilen.some((z) => abweichend(a, z)))
  if (offen.length === 0) return null
  const mitPreis = offen.some((a) => a.heute)
  return (
    <MessageStrip tone="warning" title="Preis für Fremdleistung prüfen." actions={!nurLesen && mitPreis ? <button type="button" className="tw-btn" onClick={() => aendern((alle) => uebernimmFremdpreise(alle, offen))}>Heutige Preise übernehmen</button> : undefined}>
      {offen.map((a) => `Arbeitsgang ${a.arbeitsgang}: Der Preis für ${a.artbezeichnung} ${GRUND[a.abweichung]}.`).join(' ')} Gerechnet wird mit dem Stand von damals.
    </MessageStrip>
  )
}

const NEIN = 'tw-erp.oberflaeche-nein'
const liesNein = (): string[] => { try { const l: unknown = JSON.parse(window.localStorage.getItem(NEIN) ?? '[]'); return Array.isArray(l) ? l.filter((x) => typeof x === 'string') : [] } catch { return [] } }

/** Verlangt die Zeichnung eine gepflegte Fremdleistung, die noch fehlt: Arbeitsgang mit einem Klick anbieten. „Nicht nötig“ gilt für dieses Teil dauerhaft. */
export function Oberflaechenhinweis({ artikel, index, oberflaeche, zeilen, onHinzufuegen }: { artikel: string; index: string; oberflaeche: string; zeilen: readonly AgZeile[]; onHinzufuegen: (art: string) => void }) {
  const [vorschlag, setVorschlag] = useState<Oberflaechenvorschlag | null>(null)
  const [nein, setNein] = useState(liesNein)
  const kennung = `${artikel}/${index}`
  useEffect(() => {
    const ctrl = new AbortController()
    erkenneOberflaeche(oberflaeche, ctrl.signal).then((v) => { if (!ctrl.signal.aborted) setVorschlag(v) }, () => undefined)
    return () => ctrl.abort()
  }, [oberflaeche])
  if (!vorschlag || vorschlag.oberflaeche !== oberflaeche || nein.includes(kennung) || zeilen.some((z) => z.fremd?.art === vorschlag.art || (z.fremd && z.bezeichnung.toLowerCase().includes(vorschlag.bezeichnung.toLowerCase())))) return null
  // Die Entscheidung zählt nur mit (SM36); scheitert das, bleibt die Kalkulation davon unberührt.
  const entscheide = (angenommen: boolean) => void entscheideOberflaeche({ artikel, index, oberflaeche, art: vorschlag.art, angenommen }).catch(() => undefined)
  return (
    <MessageStrip tone="information" title={`Laut Zeichnung „${oberflaeche}“.`} actions={(
      <>
        <button id="ka-oberflaeche-hinzu" type="button" className="tw-btn" onClick={() => { entscheide(true); onHinzufuegen(vorschlag.art) }}>{`${vorschlag.bezeichnung} hinzufügen`} <span className="tw-btn-key" aria-hidden="true">F8</span></button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={() => { entscheide(false); const neu = [...nein, kennung].slice(-200); setNein(neu); window.localStorage.setItem(NEIN, JSON.stringify(neu)) }}>Nicht nötig</button>
      </>
    )}>
      {`Der Arbeitsgang ${vorschlag.bezeichnung} fehlt noch. Hinzugefügt wird er mit dem günstigsten gültigen Preis aus KA12.`}
    </MessageStrip>
  )
}
