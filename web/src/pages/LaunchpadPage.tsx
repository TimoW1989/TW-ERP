import type { SystemInfo } from '../lib/api'
import type { Route } from '../lib/router'

interface Placeholder { title: string; sub: string }
const PLATZHALTER: Placeholder[] = [
  { title: 'Angebot anlegen', sub: 'Vertrieb' },
  { title: 'Auftrag anlegen', sub: 'Vertrieb' },
  { title: 'Arbeitspläne pflegen', sub: 'Arbeitsvorbereitung' },
  { title: 'Schachtelplan erstellen', sub: 'Blechbearbeitung' },
  { title: 'Werker-Terminal', sub: 'Fertigung' },
]

export function LaunchpadPage({ system, onOpen }: { system: SystemInfo | null; onOpen: (r: Route) => void }) {
  return (
    <div className="tw-launchpad">
      <h1 className="tw-visually-hidden">Launchpad</h1>
      <div className="tw-tilegroup-row">
      <section className="tw-tilegroup" aria-labelledby="grp-kalk">
        <h2 id="grp-kalk" className="tw-group-title">Kalkulation</h2>
        <div className="tw-tiles">
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'kalkulation' })}>
            <span className="tw-tile-title">Kalkulation anlegen</span>
            <span className="tw-tile-sub">Zuschlagskalkulation mit Staffelpreisen</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">KA01</span>
            </span>
          </button>
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'kalkulationen' })}>
            <span className="tw-tile-title">Kalkulationen anzeigen</span>
            <span className="tw-tile-sub">Gespeicherte Kalkulationen öffnen, ändern, kopieren</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">KA03</span>
            </span>
          </button>
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'schnittwerte' })}>
            <span className="tw-tile-title">Schnittwerte pflegen</span>
            <span className="tw-tile-sub">vc, f, ap je Werkstoffgruppe für die Detailkalkulation</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">KA11</span>
            </span>
          </button>
        </div>
      </section>
      <section className="tw-tilegroup" aria-labelledby="grp-av">
        <h2 id="grp-av" className="tw-group-title">Arbeitsvorbereitung</h2>
        <div className="tw-tiles">
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'arbeitsplaetze' })}>
            <span className="tw-tile-title">Arbeitsplätze</span>
            <span className="tw-tile-sub">Maschinen, Stundensätze und Kapazität</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">CR01</span>
            </span>
          </button>
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'betriebskalender' })}>
            <span className="tw-tile-title">Betriebskalender</span>
            <span className="tw-tile-sub">Feiertage und Betriebsurlaub</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">SCAL</span>
            </span>
          </button>
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'schichtmodelle' })}>
            <span className="tw-tile-title">Gruppen und Schichtmodelle</span>
            <span className="tw-tile-sub">Arbeitsplatzgruppen und Schichten</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">OP4A</span>
            </span>
          </button>
          <button type="button" className="tw-tile" onClick={() => onOpen({ page: 'kapazitaet' })}>
            <span className="tw-tile-title">Kapazitätsübersicht</span>
            <span className="tw-tile-sub">Stunden je Gruppe und Kalenderwoche</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">CM01</span>
            </span>
          </button>
        </div>
      </section>
      </div>
      <section className="tw-tilegroup" aria-labelledby="grp-plan">
        <h2 id="grp-plan" className="tw-group-title">Weitere Module</h2>
        <ul className="tw-tiles" aria-label="Geplante Module">
          {PLATZHALTER.map((p) => (
            <li key={p.title} className="tw-tile tw-tile-planned">
              <span className="tw-tile-title">{p.title}</span>
              <span className="tw-tile-sub">{p.sub}</span>
              <span className="tw-tile-foot">
                <span>Noch nicht installiert</span>
              </span>
            </li>
          ))}
        </ul>
      </section>
      <section className="tw-card tw-modules" aria-labelledby="grp-mod">
        <header className="tw-card-head">
          <h2 id="grp-mod" className="tw-card-title">Installierte Module</h2>
          {system ? <span className="tw-caption">TW-ERP {system.version}</span> : null}
        </header>
        <table className="tw-table" aria-labelledby="grp-mod">
          <thead>
            <tr>
              <th scope="col">Modul</th>
              <th scope="col">Kennung</th>
              <th scope="col" className="tw-end">Version</th>
              <th scope="col">Benötigt</th>
            </tr>
          </thead>
          <tbody>
            {system?.module.map((m) => (
              <tr key={m.id}>
                <td>{m.name}</td>
                <td className="tw-mono">{m.id}</td>
                <td className="tw-end">{m.version}</td>
                <td>{m.dependsOn.length ? m.dependsOn.join(', ') : '–'}</td>
              </tr>
            )) ?? (
              <tr>
                <td colSpan={4} className="tw-muted">Module werden geladen …</td>
              </tr>
            )}
          </tbody>
        </table>
      </section>
    </div>
  )
}
