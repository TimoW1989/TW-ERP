import { useCallback } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Beifilter, Faelligfilter } from '../components/Faelligfilter'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { angebotskennung, ANGEBOTSSTATUS, angeboteUrl, type AngebotZeile, type Angebotsstatus } from '../lib/angebot'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { faelligwert } from '../lib/leitung'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { geldText } from '../lib/preise'
import { hrefFor, type Route } from '../lib/router'

const STATUS = (Object.keys(ANGEBOTSSTATUS) as Angebotsstatus[]).map((s) => ({ wert: s, text: ANGEBOTSSTATUS[s].text }))

/** Angebote finden (VA22, VA23): eine Zeile je Version; Abgelöstes und Verworfenes nur auf Wunsch. */
export function AngebotePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', status: '', faellig: '', bei: '' }, '-nummer')
  // Eine Frist hat nur, was beim Kunden liegt oder zu ihm soll.
  const mitFrist = ['', 'Freigegeben', 'Versendet'].includes(filter.status)
  const faellig = mitFrist ? faelligwert(filter.faellig) : ''
  const { liste, aktuell, fehler } = useListe<Listenseite<AngebotZeile>>(angeboteUrl({ ...filter, faellig, sortierung, seite }), blaettere)
  const oeffne = useCallback((a: AngebotZeile): Route => ({ page: 'angebot', nummer: a.nummer, version: a.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) }), [nurAnzeigen])
  const zeilen = liste?.zeilen ?? []
  const heute = isoDate(new Date())
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Angebote</h1>
          <p className="tw-objhead-sub">Entwürfe, ausgegebene und versendete Angebote, je Version eine Zeile</p>
        </div>
        <div className="tw-objhead-actions">
          {darf('angebot.angebot.anlegen') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'angebot-anlegen' })}>Angebot anlegen</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Angebote nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="va-suche" placeholder="Nummer, Kunde, Referenz oder Anfrage" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(a) => onOpen(oeffne(a))} />
          <div className="tw-field">
            <label htmlFor="va-status" className="tw-label">Status</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="va-status" leer="Laufende" value={filter.status} onChange={(e) => setze({ status: e.target.value })} eintraege={STATUS} /></div>
          </div>
          <Faelligfilter id="va-faellig" value={faellig} disabled={!mitFrist} onChange={(f) => setze({ faellig: f })} />
          <Beifilter bei={filter.bei} onWeg={() => setze({ bei: '' })} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Versionen" einzahl="Version" />
        </div>
        <section className="tw-card" aria-labelledby="va-liste-titel">
          <h2 id="va-liste-titel" className="tw-visually-hidden">Angebote</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="va-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <th scope="col">Referenz</th>
                  <Sortierkopf feld="anfrage" sortierung={sortierung} onSortiere={sortiere}>Anfrage</Sortierkopf>
                  <th scope="col">Status</th>
                  <Sortierkopf feld="gueltigBis" sortierung={sortierung} onSortiere={sortiere}>Gültig bis</Sortierkopf>
                  <Sortierkopf feld="angebotswert" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Angebotswert</Sortierkopf>
                  <th scope="col">Bearbeitung</th>
                  <Sortierkopf feld="geaendertAm" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Geändert am</Sortierkopf>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={a.id} className="tw-row-link" onClick={() => onOpen(oeffne(a))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(oeffne(a))} onClick={(e) => e.stopPropagation()}>{angebotskennung(a)}</a></td>
                    <td className="tw-cell-wrap">{a.kunde}</td>
                    <td className="tw-cell-wrap">{a.kundenreferenz ?? '–'}</td>
                    <td className="tw-mono">{a.anfrage ?? '–'}</td>
                    <td className="tw-nowrap"><StatusBadge tone={ANGEBOTSSTATUS[a.status].tone}>{ANGEBOTSSTATUS[a.status].text}</StatusBadge></td>
                    <td data-tag>{formatDate(a.gueltigBis)}{a.gueltigBis < heute && (a.status === 'Freigegeben' || a.status === 'Versendet') ? ' (vorbei)' : ''}</td>
                    <td className="tw-end tw-nowrap">{`${a.netto === null ? 'bis ' : ''}${geldText(a.angebotswert, a.waehrung)}`}</td>
                    <td className="tw-cell-wrap">{a.betreuer ?? '–'}</td>
                    <td className="tw-end" data-geaendert>{formatTag(a.geaendertAm)}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={9} leer={liste.gesamt === 0} leerText="Noch kein Angebot. „Angebot anlegen“ beginnt mit einer Anfrage oder direkt mit dem Kunden." text="Kein Angebot passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} />
                ) : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
    </div>
  )
}
