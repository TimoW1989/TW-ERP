import { hrefFor } from '../lib/router'

/** Adresse ohne Seite (Tippfehler, altes Lesezeichen): sagt es, statt still die Startseite zu zeigen. */
export function UnbekannteSeitePage({ adresse }: { adresse: string }) {
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Seite nicht gefunden</h1>
          <p className="tw-objhead-sub">Zur Adresse <span className="tw-mono">{`#${adresse}`}</span> gibt es keine Seite.</p>
        </div>
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          <div role="alert" className="tw-strip tw-strip-warning">
            <p>Bitte die Adresse prüfen oder oben ein Kürzel wie KA03 eingeben.</p>
          </div>
          <p className="tw-card-note">
            <a className="tw-btn" href={hrefFor({ page: 'launchpad' })}>Zur Startseite</a>
          </p>
        </div>
      </div>
    </div>
  )
}
