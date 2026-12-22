import { hrefFor } from '../lib/router'

/** Direktaufruf (Lesezeichen, Link, T-Code) ohne Recht: sagt, welcher Schlüssel fehlt und wer hilft. */
export function KeineBerechtigungPage({ tcode, schluessel }: { tcode: string | null; schluessel: string }) {
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Keine Berechtigung</h1>
          <p className="tw-objhead-sub">{tcode ? <>Transaktion <span className="tw-mono">{tcode}</span></> : 'Diese Seite'} ist für Ihren Benutzer nicht freigegeben.</p>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          <div role="alert" className="tw-strip tw-strip-negative">
            <p>
              Fehlender Schlüssel: <span className="tw-mono" data-schluessel>{schluessel}</span>
            </p>
            <p className="tw-caption">
              {schluessel === 'systemverwalter'
                ? 'Mandanten verwaltet nur ein Systemverwalter der Installation.'
                : 'Der Administrator Ihres Mandanten kann Ihnen eine Rolle mit diesem Schlüssel zuordnen (PFCG, SU01).'}
            </p>
          </div>
          <p className="tw-card-note">
            <a className="tw-btn" href={hrefFor({ page: 'launchpad' })}>Zur Startseite</a>
          </p>
        </div>
      </div>
    </div>
  )
}
