import { useEffect, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { getDokumente, indexbezug, inhaltUrl, type Dokument } from '../../lib/dokumente'
import { istStep, istZeichnungsdatei, seiteUrl } from '../../lib/zeichnungen'
import { Auswahlliste } from '../Auswahlliste'
import { Blattbild, useBlattzoom } from './Zeichnungsblatt'
import { istOhneZeichnung } from '../../lib/vorartikel'

/** Dokumente mit einem Bild, Zeichnungen zuerst; Zeugnisse, Mails und 3D-Modelle nicht. */
const blaetter = (l: readonly Dokument[]) => l.filter((d) => !d.entfernt && istZeichnungsdatei(d.dateiname) && !istStep(d.dateiname) && d.art !== 'Zeugnis' && d.art !== 'EMail').sort((a, b) => Number(b.art === 'Zeichnung') - Number(a.art === 'Zeichnung'))

/** Zeichnung eines Artikelindex neben der Arbeit: nur ansehen, blättern, vergrößern. Welche Seite es gibt, zeigt erst der Versuch: fehlt sie, bleibt die vorige stehen. */
export function Zeichnungsansicht({ artikel, index, onSchliessen }: { artikel: string; index: string; onSchliessen: () => void }) {
  const [stand, setStand] = useState<{ fuer: string; liste: Dokument[]; fehler: string | null } | null>(null)
  const [wahl, setWahl] = useState('')
  const [blatt, setBlatt] = useState({ dokument: '', seite: 1, letzte: Infinity })
  const [ohneBild, setOhneBild] = useState<string | null>(null)
  const { zoom, knoepfe } = useBlattzoom(0)
  const fuer = `${artikel}/${index}`
  useEffect(() => {
    const ctrl = new AbortController()
    getDokumente(indexbezug(artikel, index), false, ctrl.signal).then((l) => setStand({ fuer: `${artikel}/${index}`, liste: blaetter(l.dokumente), fehler: null }),
      (e: unknown) => { if (!ctrl.signal.aborted) setStand({ fuer: `${artikel}/${index}`, liste: [], fehler: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [artikel, index])
  const liste = stand?.fuer === fuer ? stand.liste : null
  const d = liste?.find((x) => x.id === wahl) ?? liste?.[0]
  const version = d ? Math.max(...d.versionen.map((v) => v.nummer)) : 0
  const { seite, letzte } = d && blatt.dokument === d.id ? blatt : { seite: 1, letzte: Infinity }
  const gehe = (n: number) => { if (d) setBlatt({ dokument: d.id, seite: n, letzte }) }
  return (
    <aside className="tw-zeichnung" aria-label={`Zeichnung Index ${index}`}>
      <div className="tw-blatt-kopf">
        <h2 className="tw-card-title">Zeichnung</h2>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onSchliessen}>Ausblenden <span className="tw-btn-key" aria-hidden="true">F9</span></button>
      </div>
      {!liste ? <p className="tw-muted">Zeichnung wird geladen …</p>
        : !d ? <p className="tw-muted">{stand?.fehler ?? istOhneZeichnung(index) ? 'Zu diesem Teil gibt es noch keine Zeichnung.' : `Zu Index ${index} ist keine Zeichnung abgelegt.`}</p>
        : (
          <>
            <div className="tw-blatt-kopf">
              {liste.length > 1
                ? <div className="tw-control tw-zeichnung-wahl"><Auswahlliste aria-label="Dokument" value={d.id} onChange={(e) => setWahl(e.target.value)} eintraege={liste.map((x) => ({ wert: x.id, text: x.dateiname }))} /></div>
                : <span className="tw-blatt-name">{d.dateiname}</span>}
              {knoepfe('Schriftfeld')}
            </div>
            {ohneBild === `${d.id}/${version}`
              ? <p className="tw-blatt-leer tw-muted">Zu dieser Datei gibt es kein Bild. <a className="tw-link" href={inhaltUrl(d.id, version, true)} target="_blank" rel="noopener noreferrer">Datei öffnen</a></p>
              : <Blattbild url={seiteUrl({ id: d.id, version }, seite)} name={d.dateiname} seite={seite} zoom={zoom} stelle={null} onFehlt={() => { if (seite > 1) setBlatt({ dokument: d.id, seite: seite - 1, letzte: seite - 1 }); else setOhneBild(`${d.id}/${version}`) }} />}
            <div className="tw-form-row">
              <button type="button" className="tw-btn tw-btn-transparent" disabled={seite <= 1} onClick={() => gehe(seite - 1)}>Vorige Seite</button>
              <span className="tw-caption">{`Seite ${seite}`}</span>
              <button type="button" className="tw-btn tw-btn-transparent" disabled={seite >= letzte || !/\.pdf$/i.test(d.dateiname)} onClick={() => gehe(seite + 1)}>Nächste Seite</button>
            </div>
          </>
        )}
    </aside>
  )
}
