import { zuVerwenden } from '../../lib/dubletten'
import type { Dublette } from '../../lib/material'
import { hrefFor } from '../../lib/router'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const artikellink = (nummer: string) => <a className="tw-link" href={hrefFor({ page: 'artikel', nummer, nurAnzeigen: true })} target="_blank" rel="noreferrer">{nummer}<span className="tw-visually-hidden"> (neues Fenster)</span></a>

function Treffer({ d, onVerwenden }: { d: Dublette; onVerwenden?: (d: Dublette) => void }) {
  return (
    <li>
      {artikellink(d.nummer)}
      {` ${d.bezeichnung} (${[d.grund, d.gesperrt ? 'gesperrt' : '', d.status === 'Vorartikel' ? 'Vorartikel' : '', d.kunde ? `Kunde ${d.kunde}` : ''].filter(Boolean).join(', ')})`}
      {d.nachfolger ? <>. Ersetzt durch {artikellink(d.nachfolger.nummer)} {d.nachfolger.bezeichnung}</> : null}
      {d.neuerIndex ? '. Ein anderer Stand derselben Zeichnung ist dort ein neuer Index, kein neuer Artikel' : null}
      {onVerwenden ? <> <button type="button" className="tw-btn" onClick={() => onVerwenden(d)}>{`${zuVerwenden(d)} verwenden`}</button></> : null}
    </li>
  )
}

/**
 * Vorhandene Artikel, die derselbe sein können. Ein sicherer Treffer hält an: den vorhandenen verwenden oder begründen (`grund`); alles
 * andere ist nur eine Warnung. Ohne `grund` (nichts geändert) ist auch der sichere nur ein Hinweis.
 */
export function Dublettenhinweis({ dubletten, onVerwenden, grund }: {
  dubletten: readonly Dublette[]
  /** Zum vorhandenen Artikel wechseln und die Eingaben mitnehmen. */
  onVerwenden?: (d: Dublette) => void
  grund?: { wert: string; onChange: (wert: string) => void; fehler: string | undefined }
}) {
  const sichere = dubletten.filter((d) => d.sicher)
  const andere = dubletten.filter((d) => !d.sicher)
  return (
    <>
      {sichere.length ? (
        <MessageStrip tone="warning" title={sichere.length === 1 ? 'Den Artikel gibt es schon.' : 'Diese Artikel gibt es schon.'}>
          {onVerwenden ? 'Bitte den vorhandenen verwenden; Ihre Eingaben gehen mit.' : null}
          <ul className="tw-punkte">{sichere.map((d) => <Treffer key={d.nummer} d={d} onVerwenden={onVerwenden} />)}</ul>
          {grund ? (
            <Field id="mm-dublettengrund" label="Trotzdem ein eigener Artikel, weil" required error={grund.fehler} hint="Steht danach am Artikel und im Protokoll">
              <input id="mm-dublettengrund" className="tw-input" value={grund.wert} maxLength={200} autoComplete="off" aria-required="true" onChange={(e) => grund.onChange(e.target.value)} {...fieldAria('mm-dublettengrund', grund.fehler, 'hint')} />
            </Field>
          ) : null}
        </MessageStrip>
      ) : null}
      {andere.length ? (
        <MessageStrip tone="warning" title={andere.length === 1 ? 'Den Artikel gibt es vielleicht schon.' : 'Diese Artikel gibt es vielleicht schon.'}>
          Sichern geht trotzdem.
          <ul className="tw-punkte">{andere.map((d) => <Treffer key={d.nummer} d={d} onVerwenden={onVerwenden} />)}</ul>
        </MessageStrip>
      ) : null}
    </>
  )
}
