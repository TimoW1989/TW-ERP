import { useEffect, useState } from 'react'
import { MessageStrip } from '../components/MessageStrip'
import { Staffeltabelle } from '../components/preise/Staffeltabelle'
import { fehlertext } from '../lib/api'
import { formatDate } from '../lib/datum'
import { preiswert } from '../lib/format'
import { OBERFLAECHE } from '../lib/material'
import { dickeText, getPreisliste, type Preisliste, type Preiszeile } from '../lib/preise'
import type { Route } from '../lib/router'

const text = (z: Preiszeile) => (z.artikel ? [`${z.artikel}${z.index ? ` Index ${z.index}` : ''}`, z.artikelBezeichnung] : [z.werkstoff, z.sorte, z.form, z.farbe, z.oberflaeche ? (OBERFLAECHE[z.oberflaeche as keyof typeof OBERFLAECHE] ?? z.oberflaeche) : null]).filter(Boolean).join(' ')

/** Preisliste auf Papier oder als PDF aus dem Druckdialog. Ohne Internes: keine Bemerkungen, kein Bearbeiter, keine anderen Listen. */
export function PreislisteDruckPage({ nummer, version, absender, onOpen }: { nummer: string; version: number; absender: string; onOpen: (r: Route) => void }) {
  const [l, setL] = useState<Preisliste | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getPreisliste(nummer, version, ctrl.signal).then(setL, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [nummer, version])
  // Auf Papier immer hell: Das dunkle Thema druckte helle Schrift auf Weiß, auch über Strg+P.
  useEffect(() => {
    const wurzel = document.documentElement
    let vorher: string | undefined
    const hell = () => { vorher = wurzel.dataset.theme; wurzel.dataset.theme = 'light' }
    const zurueck = () => { if (vorher) wurzel.dataset.theme = vorher }
    window.addEventListener('beforeprint', hell)
    window.addEventListener('afterprint', zurueck)
    return () => { window.removeEventListener('beforeprint', hell); window.removeEventListener('afterprint', zurueck) }
  }, [])
  const mindest = l?.zeilen.some((z) => z.mindestpreis !== null) ?? false
  const ungueltig = l && (l.stand === 'Entwurf' ? 'Entwurf, noch nicht gültig' : l.stand === 'Zurueckgezogen' ? 'Zurückgezogen, nicht gültig' : l.stand === 'Abgelaufen' ? 'Abgelaufen' : l.stand === 'Abgeloest' ? 'Durch eine neuere Version ersetzt' : null)
  return (
    <div className="tw-listpage tw-vk-druckseite">
      <div className="tw-objhead-actions tw-objhead-actions-start tw-nicht-drucken">
        <button type="button" className="tw-btn tw-btn-emphasized" disabled={!l} onClick={() => window.print()}>Drucken</button>
        <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'preisliste', nummer, version })}>Zurück zur Liste</button>
      </div>
      {fehler ? <MessageStrip tone="negative" title="Preisliste nicht geladen.">{fehler}</MessageStrip> : null}
      {l ? (
        <article className="tw-vk-blatt" aria-labelledby="vk-druck-titel">
          <header>
            <p className="tw-vk-absender">{absender}</p>
            <h1 id="vk-druck-titel">{l.bezeichnung}</h1>
            {ungueltig ? <p className="tw-vk-ungueltig">{ungueltig}</p> : null}
            <p>{l.kunde ? <>für {l.kundenname} (Kundennummer {l.kunde})<br /></> : null}gültig ab {formatDate(l.gueltigAb)}{l.gueltigBis ? ` bis ${formatDate(l.gueltigBis)}` : ', bis eine neue Preisliste erscheint'}<br />Preisliste {l.nummer}, Version {l.versionsnummer}</p>
          </header>
          <table className="tw-table">
            <thead><tr><th scope="col">Material oder Artikel</th><th scope="col">Dicke</th><th scope="col">Preis</th>{mindest ? <th scope="col" className="tw-end">mindestens je Position</th> : null}</tr></thead>
            <tbody>
              {l.zeilen.map((z) => (
                <tr key={z.id}>
                  <td className="tw-cell-wrap">{text(z)}</td>
                  <td className="tw-nowrap">{z.artikel ? '' : dickeText(z.dickeVon, z.dickeBis)}</td>
                  <td><Staffeltabelle staffel={z.staffel} basis={z.basis} preismenge={z.preismenge} waehrung={l.waehrung} /></td>
                  {mindest ? <td className="tw-end tw-nowrap">{z.mindestpreis === null ? '' : `${preiswert(z.mindestpreis)} ${l.waehrung}`}</td> : null}
                </tr>
              ))}
            </tbody>
          </table>
          <footer><p>Alle Preise in {l.waehrung} zuzüglich Umsatzsteuer. Mengenstufen gelten für die ganze Menge einer Position. Maßgeblich ist der Tag, an dem die Bestellung eingeht.</p></footer>
        </article>
      ) : null}
    </div>
  )
}
