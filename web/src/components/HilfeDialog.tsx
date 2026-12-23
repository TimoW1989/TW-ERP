import { useState } from 'react'
import type { Ich } from '../lib/api'
import { darf } from '../lib/benutzer'
import { HILFE, STARTHILFE, sucheHilfe } from '../lib/hilfe'
import { seitencode } from '../lib/pfad'
import { berechtigungFuer, hrefFor, TCODES, type Route } from '../lib/router'
import { Dialog } from './Dialog'

/** Transaktionen, die der Benutzer öffnen darf; die Hilfe nennt nichts, was danach nur abgelehnt würde. */
const erlaubteCodes = (ich: Ich): string[] => Object.entries(TCODES).filter(([, r]) => {
  const noetig = berechtigungFuer(r)
  return (noetig === null || darf(ich, noetig)) && !(ich.art === 'gast' && (r.page === 'passwort' || r.page === 'abmelden'))
}).map(([code]) => code)

/**
 * Hilfe (F1, „?“ im Kopf): links zur aktuellen Seite, rechts alle Transaktionen in Alltagssprache. Die Seite darunter bleibt mit ihren
 * Eingaben stehen; erst ein Klick auf eine Transaktion verlässt sie, und dann fragt sie wie immer nach.
 */
export default function HilfeDialog({ ich, route, onOpen, onSchliessen }: { ich: Ich; route: Route; onOpen: (r: Route) => void; onSchliessen: () => void }) {
  const [suche, setSuche] = useState('')
  const codes = erlaubteCodes(ich)
  const code = seitencode(route, (recht) => darf(ich, recht))
  const hilfe = (code ? HILFE[code] : undefined) ?? STARTHILFE
  const treffer = sucheHilfe(suche, codes)
  const verwandt = hilfe.verwandt.filter((c) => codes.includes(c))
  const eintrag = (c: string, titel: string) => {
    const ziel = TCODES[c]
    return ziel ? <a className="tw-link" href={hrefFor(ziel)} onClick={(e) => { if (e.ctrlKey || e.metaKey || e.shiftKey) return; e.preventDefault(); onOpen(ziel) }}><span className="tw-mono">{c}</span> {titel}</a> : null
  }
  return (
    <Dialog id="hilfe" titel={`Hilfe: ${hilfe.titel}${code ? ` (${code})` : ''}`} text={hilfe.wozu} onAbbruch={onSchliessen} formular>
      <div className="tw-hilfe">
        <section aria-labelledby="hilfe-seite">
          <h3 id="hilfe-seite">So geht es</h3>
          <ol>{hilfe.schritte.map((s) => <li key={s}>{s}</li>)}</ol>
          {hilfe.tasten ? (
            <>
              <h3>Tasten</h3>
              <dl>{hilfe.tasten.map(([taste, wirkung]) => <div key={taste}><dt><kbd>{taste}</kbd></dt><dd>{wirkung}</dd></div>)}</dl>
            </>
          ) : null}
          {verwandt.length > 0 ? (
            <>
              <h3>Passt dazu</h3>
              <ul>{verwandt.map((c) => <li key={c}>{eintrag(c, HILFE[c]?.titel ?? '')}</li>)}</ul>
            </>
          ) : null}
        </section>
        <section aria-labelledby="hilfe-alle">
          <h3 id="hilfe-alle"><label htmlFor="hilfe-suche">Was möchten Sie tun?</label></h3>
          <div className="tw-control">
            <input id="hilfe-suche" type="search" className="tw-input" data-startfokus placeholder="z. B. Angebot schreiben" value={suche} autoComplete="off" spellCheck={false} onChange={(e) => setSuche(e.target.value)}
              onKeyDown={(e) => { const ziel = treffer[0] ? TCODES[treffer[0].code] : undefined; if (e.key === 'Enter' && suche.trim() && ziel) { e.preventDefault(); onOpen(ziel) } }} />
          </div>
          <p className="tw-caption" role="status">{treffer.length === 0 ? 'Nichts gefunden. Ein anderes Wort versuchen.' : suche.trim() ? `${treffer.length} gefunden, Enter öffnet das erste` : `${treffer.length} Anwendungen`}</p>
          <div className="tw-hilfe-liste" role="region" aria-label="Anwendungen" tabIndex={0}>
            <ul>{treffer.map((t) => <li key={t.code}>{eintrag(t.code, t.hilfe.titel)}<span>{t.hilfe.wozu}</span></li>)}</ul>
          </div>
        </section>
      </div>
      <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onSchliessen}>Schließen <span className="tw-btn-key" aria-hidden="true">Esc</span></button></div>
    </Dialog>
  )
}
