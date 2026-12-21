import type { Ich } from '../lib/api'
import { darf } from '../lib/benutzer'
import { berechtigungFuer, type Route } from '../lib/router'

interface Placeholder { title: string; sub: string }
const PLATZHALTER: Placeholder[] = [
  { title: 'Angebot anlegen', sub: 'Vertrieb' },
  { title: 'Auftrag anlegen', sub: 'Vertrieb' },
  { title: 'Arbeitspläne pflegen', sub: 'Arbeitsvorbereitung' },
  { title: 'Schachtelplan erstellen', sub: 'Blechbearbeitung' },
  { title: 'Werker-Terminal', sub: 'Fertigung' },
]

interface Kachel { title: string; sub: string; tcode: string; route: Route }
interface Gruppe { id: string; title: string; kacheln: Kachel[] }

const GRUPPEN: Gruppe[] = [
  {
    id: 'grp-kalk',
    title: 'Kalkulation',
    kacheln: [
      { title: 'Kalkulation anlegen', sub: 'Zuschlagskalkulation mit Staffelpreisen', tcode: 'KA01', route: { page: 'kalkulation' } },
      { title: 'Kalkulationen anzeigen', sub: 'Gespeicherte Kalkulationen öffnen, ändern, kopieren', tcode: 'KA03', route: { page: 'kalkulationen' } },
      { title: 'Schnittwerte pflegen', sub: 'vc, f, ap je Werkstoffgruppe für die Detailkalkulation', tcode: 'KA11', route: { page: 'schnittwerte' } },
    ],
  },
  {
    id: 'grp-av',
    title: 'Arbeitsvorbereitung',
    kacheln: [
      { title: 'Arbeitsplätze', sub: 'Maschinen, Stundensätze und Kapazität', tcode: 'CR01', route: { page: 'arbeitsplaetze' } },
      { title: 'Betriebskalender', sub: 'Feiertage und Betriebsurlaub', tcode: 'SCAL', route: { page: 'betriebskalender' } },
      { title: 'Gruppen und Schichtmodelle', sub: 'Arbeitsplatzgruppen und Schichten', tcode: 'OP4A', route: { page: 'schichtmodelle' } },
      { title: 'Kapazitätsübersicht', sub: 'Stunden je Gruppe und Kalenderwoche', tcode: 'CM01', route: { page: 'kapazitaet' } },
    ],
  },
]

const SYSTEM: Kachel[] = [
  { title: 'Benutzer', sub: 'Anmeldung, Mandanten und Rollen', tcode: 'SU01', route: { page: 'benutzer' } },
  { title: 'Rollen', sub: 'Berechtigungen bündeln', tcode: 'PFCG', route: { page: 'rollen' } },
  { title: 'Mandanten', sub: 'Mandanten anlegen, umbenennen, sperren', tcode: 'SCC4', route: { page: 'mandanten' } },
  { title: 'Eigenes Profil', sub: 'Passwort ändern', tcode: 'SU3', route: { page: 'passwort' } },
]

/** Kacheln, die der Benutzer öffnen darf; Gruppen ohne erlaubte Kachel entfallen. */
export function erlaubteGruppen(ich: Ich | null): Gruppe[] {
  const erlaubt = (k: Kachel) => {
    const noetig = berechtigungFuer(k.route)
    if (k.route.page === 'passwort') return ich?.art !== 'gast'
    return noetig === null || darf(ich, noetig)
  }
  return [...GRUPPEN, { id: 'grp-sys', title: 'System', kacheln: SYSTEM }]
    .map((g) => ({ ...g, kacheln: g.kacheln.filter(erlaubt) }))
    .filter((g) => g.kacheln.length > 0)
}

export function LaunchpadPage({ version, ich, onOpen }: { version: string | null; ich: Ich | null; onOpen: (r: Route) => void }) {
  const gruppen = erlaubteGruppen(ich)
  const gruppe = (g: Gruppe) => (
    <section key={g.id} className="tw-tilegroup" aria-labelledby={g.id}>
      <h2 id={g.id} className="tw-group-title">{g.title}</h2>
      <div className="tw-tiles">
        {g.kacheln.map((k) => (
          <button key={k.tcode} type="button" className="tw-tile" onClick={() => onOpen(k.route)}>
            <span className="tw-tile-title">{k.title}</span>
            <span className="tw-tile-sub">{k.sub}</span>
            <span className="tw-tile-foot">
              <span className="tw-tile-tcode">{k.tcode}</span>
            </span>
          </button>
        ))}
      </div>
    </section>
  )
  const fach = gruppen.filter((g) => g.id !== 'grp-sys')
  const system = gruppen.find((g) => g.id === 'grp-sys')
  return (
    <div className="tw-launchpad">
      <h1 className="tw-visually-hidden">Launchpad</h1>
      {fach.length > 0 ? <div className="tw-tilegroup-row">{fach.map(gruppe)}</div> : null}
      {system ? gruppe(system) : null}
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
          {version ? <span className="tw-caption">TW-ERP {version}</span> : null}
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
            {ich?.module.map((m) => (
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
