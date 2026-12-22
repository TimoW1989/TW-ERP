import type { Ich } from '../lib/api'

const GEPLANT = [
  { title: 'Angebot anlegen', sub: 'Vertrieb' },
  { title: 'Auftrag anlegen', sub: 'Vertrieb' },
  { title: 'Arbeitspläne pflegen', sub: 'Arbeitsvorbereitung' },
  { title: 'Schachtelplan erstellen', sub: 'Blechbearbeitung' },
  { title: 'Werker-Terminal', sub: 'Fertigung' },
]

/** Module (SM01): installierte Module mit Version und Abhängigkeiten, darunter die geplanten. */
export function ModulePage({ version, ich }: { version: string | null; ich: Ich }) {
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Module</h1>
          <p className="tw-objhead-sub">Installierte und geplante Module{version ? ` · TW-ERP ${version}` : ''}</p>
        </div>
      </header>
      <div className="tw-listbody">
        <section className="tw-card tw-modules" aria-labelledby="grp-mod">
          <header className="tw-card-head">
            <h2 id="grp-mod" className="tw-card-title">Installierte Module</h2>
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
              {ich.module.map((m) => (
                <tr key={m.id}>
                  <td>{m.name}</td>
                  <td className="tw-mono">{m.id}</td>
                  <td className="tw-end">{m.version}</td>
                  <td>{m.dependsOn.length ? m.dependsOn.join(', ') : '–'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
        <section className="tw-tilegroup" aria-labelledby="grp-plan">
          <h2 id="grp-plan" className="tw-group-title">Weitere Module</h2>
          <ul className="tw-tiles" aria-label="Geplante Module">
            {GEPLANT.map((p) => (
              <li key={p.title} className="tw-tile tw-tile-planned">
                <span className="tw-tile-title">{p.title}</span>
                <span className="tw-tile-sub">{p.sub}</span>
                <span className="tw-tile-foot">Noch nicht installiert</span>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </div>
  )
}
