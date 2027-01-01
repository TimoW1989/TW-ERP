import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { Auswahlliste } from '../components/Auswahlliste'
import { StatusBadge } from '../components/StatusBadge'
import { Fragezeichen } from '../components/Fragezeichen'
import { kalkulationenUrl, type Kalkulationsliste } from '../lib/api'
import { formatTag } from '../lib/datum'
import { formatCurrency, formatNumber } from '../lib/format'
import { useDarf } from '../lib/berechtigungen'
import { VERSIONSSTATUS, VERSIONSTON } from '../lib/kalkulationsteil'
import { useListe, useListenzustand } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { kalkulationsbezug } from '../lib/dokumente'
import { useFragezeichen } from '../lib/objektfragen'

/** Kalkulationen anzeigen (KA03): Liste mit Suche; Zeile öffnet die Kalkulation (KA02). */
export function KalkulationenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const details = darf('kalkulation.details.sehen')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', status: '' }, '-nummer')
  const { liste, aktuell, fehler } = useListe<Kalkulationsliste>(kalkulationenUrl({ suche: filter.suche, status: filter.status, sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  const fragen = useFragezeichen(kalkulationsbezug(0), liste?.zeilen.map((k) => k.nummer))

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Kalkulationen</h1>
          <p className="tw-objhead-sub">
            {liste ? `${formatNumber(liste.inArbeit, 0)} in Arbeit, ${formatNumber(liste.freigegeben, 0)} freigegeben` : 'Gespeicherte Kalkulationen des Mandanten'}
          </p>
        </div>
        <div className="tw-objhead-actions">
          {darf('kalkulation.kalkulation.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'kalkulation' })}>
              Kalkulation anlegen
            </button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Kalkulationen nicht geladen.">{fehler}</MessageStrip> : null}

        <div className="tw-filterbar" role="search">
          <Suchfeld id="ka-suche" placeholder="Nummer, Teil, Zeichnung oder Kunde" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(k) => onOpen({ page: 'kalkulation-bearbeiten', nummer: k.nummer })} />
          <div className="tw-field">
            <label htmlFor="ka-status" className="tw-label">Status</label>
            <div className="tw-control">
              <Auswahlliste id="ka-status" value={filter.status} leer="Alle" onChange={(e) => setze({ status: e.target.value })} eintraege={Object.entries(VERSIONSSTATUS).map(([wert, text]) => ({ wert, text }))} />
            </div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Kalkulationen" einzahl="Kalkulation" />
        </div>

        <section className="tw-card" aria-labelledby="ka-liste-titel">
          <h2 id="ka-liste-titel" className="tw-visually-hidden">Kalkulationsliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="ka-liste-titel" aria-busy={!aktuell}>
            <thead>
              <tr>
                <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Bezeichnung</Sortierkopf>
                <Sortierkopf feld="artikel" sortierung={sortierung} onSortiere={sortiere}>Artikel, Index</Sortierkopf>
                <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                <th scope="col">Status</th>
                <th scope="col">Schema</th>
                <Sortierkopf feld="losgroesse" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Losgröße Stk</Sortierkopf>
                {details ? <Sortierkopf feld="herstellkostenJeStueck" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>HK je Stk</Sortierkopf> : null}
                <Sortierkopf feld="preisJePreiseinheit" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Preis</Sortierkopf>
                <th scope="col" className="tw-end">PE Stk</th>
                <Sortierkopf feld="positionswert" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Positionswert</Sortierkopf>
                <Sortierkopf feld="geaendertAm" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Geändert am</Sortierkopf>
              </tr>
            </thead>
            <tbody>
              {zeilen.map((k) => (
                <tr key={k.id} className="tw-row-link" onClick={() => onOpen({ page: 'kalkulation-bearbeiten', nummer: k.nummer })}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: k.nummer })} onClick={(e) => e.stopPropagation()}>
                      {k.nummer}
                    </a>
                    {k.versionsnummer > 1 ? <span className="tw-caption">{`/${k.versionsnummer}`}</span> : null}
                  </td>
                  <td>
                    {k.bezeichnung}
                    {k.regelwerk === 1 ? <span className="tw-caption">{' · Regelwerk 1, Stand von damals'}</span> : null}
                  </td>
                  <td><span className="tw-mono">{k.artikel ?? '–'}</span>{k.index ? ` ${k.index}` : ''}</td>
                  <td>{k.kunde ?? '–'}</td>
                  <td>
                    <StatusBadge tone={VERSIONSTON[k.status]}>{VERSIONSSTATUS[k.status]}</StatusBadge>
                    <Fragezeichen z={fragen.get(String(k.nummer))} />
                    {k.freigegebeneVersion !== null && k.freigegebeneVersion !== k.versionsnummer ? <span className="tw-caption">{` frei: /${k.freigegebeneVersion}`}</span> : null}
                  </td>
                  <td className="tw-mono">{k.kalkulationsschema ?? '–'}</td>
                  <td className="tw-end">{formatNumber(k.losgroesse, 0)}</td>
                  {details ? <td className="tw-end">{k.herstellkostenJeStueck === undefined ? '–' : formatCurrency(k.herstellkostenJeStueck)}</td> : null}
                  <td className="tw-end">{formatCurrency(k.preisJePreiseinheit)}</td>
                  <td className="tw-end">{formatNumber(k.preiseinheit, 0)}</td>
                  <td className="tw-end">{formatCurrency(k.positionswert)}</td>
                  <td className="tw-end" data-geaendert>{formatTag(k.geaendertAm)}</td>
                </tr>
              ))}
              {liste && zeilen.length === 0 ? (
                <KeineTreffer spalten={details ? 12 : 11} leer={liste.gesamt === 0} leerText="Noch keine Kalkulation gespeichert. Mit „Kalkulation anlegen“ beginnen." text="Keine Kalkulation passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} />
              ) : null}
            </tbody>
          </table>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
    </div>
  )
}
