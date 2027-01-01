import { useCallback } from 'react'
import { Angebotswert } from '../components/angebot/Angebotswert'
import { Auswahlliste } from '../components/Auswahlliste'
import { Beifilter, Faelligfilter } from '../components/Faelligfilter'
import { AehnlicheTreffer, AndereStaende, KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Fragezeichen } from '../components/Fragezeichen'
import { angebotskennung, ANGEBOTSSTATUS, angeboteUrl, type Angebotsseite, type AngebotZeile, type Angebotsstatus } from '../lib/angebot'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { faelligwert } from '../lib/leitung'
import { useListe, useListenzustand } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'
import { angebotsfragen, useFragezeichen } from '../lib/objektfragen'

const STATUS = (Object.keys(ANGEBOTSSTATUS) as Angebotsstatus[]).map((s) => ({ wert: s, text: ANGEBOTSSTATUS[s].text }))

/** Angebote finden (VA22, VA23): eine Zeile je Version; Abgelöstes und Verworfenes nur auf Wunsch. */
export function AngebotePage({ nurAnzeigen, onOpen }: { nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', status: '', faellig: '', bei: '', staende: '' }, '-nummer')
  // Eine Frist hat nur, was beim Kunden liegt oder zu ihm soll.
  const alleStaende = filter.staende === 'alle' && filter.suche.trim() !== ''
  const mitFrist = !alleStaende && ['', 'Freigegeben', 'Versendet'].includes(filter.status)
  const faellig = mitFrist ? faelligwert(filter.faellig) : ''
  const { liste, aktuell, fehler } = useListe<Angebotsseite>(angeboteUrl({ suche: filter.suche, status: alleStaende ? '' : filter.status, bei: filter.bei, faellig, alleStaende: alleStaende || undefined, sortierung, seite }), blaettere)
  const oeffne = useCallback((a: AngebotZeile): Route => ({ page: 'angebot', nummer: a.nummer, version: a.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) }), [nurAnzeigen])
  const zeilen = liste?.zeilen ?? []
  const fragen = useFragezeichen(angebotsfragen(''), liste?.zeilen.map((a) => a.nummer))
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
          <Suchfeld id="va-suche" placeholder="Nummer, Kunde, Zeichnung oder Teil" value={filter.suche} onChange={(suche) => setze({ suche, ...(suche.trim() ? {} : { staende: '' }) })} treffer={liste?.aehnlich ? [] : zeilen} aktuell={aktuell} onOeffne={(a) => onOpen(oeffne(a))} />
          <div className="tw-field">
            <label htmlFor="va-status" className="tw-label">Status</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="va-status" leer="Laufende" value={filter.status} onChange={(e) => setze({ status: e.target.value, staende: '' })} eintraege={STATUS} /></div>
          </div>
          <Faelligfilter id="va-faellig" value={faellig} disabled={!mitFrist} onChange={(f) => setze({ faellig: f })} />
          <Beifilter bei={filter.bei} onWeg={() => setze({ bei: '' })} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Versionen" einzahl="Version" />
          <AndereStaende anzahl={liste?.andereStaende ?? 0} alle={alleStaende} onAlle={(an) => setze({ staende: an ? 'alle' : '' })} />
        </div>
        {aktuell && liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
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
                    <td className="tw-zeichenzelle"><StatusBadge tone={ANGEBOTSSTATUS[a.status].tone}>{ANGEBOTSSTATUS[a.status].text}</StatusBadge>{a.restOffen ? <> <StatusBadge tone="information">Rest offen</StatusBadge></> : null}<Fragezeichen z={fragen.get(a.nummer)} /></td>
                    <td data-tag>{formatDate(a.gueltigBis)}{a.gueltigBis < heute && (a.status === 'Freigegeben' || a.status === 'Versendet') ? ' (vorbei)' : ''}</td>
                    <td className="tw-end tw-nowrap"><Angebotswert a={a} /></td>
                    <td className="tw-cell-wrap">{a.betreuer ?? '–'}</td>
                    <td className="tw-end" data-geaendert>{formatTag(a.geaendertAm)}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={9} leer={liste.gesamt === 0} leerText="Noch kein Angebot. „Angebot anlegen“ beginnt mit einer Anfrage oder direkt mit dem Kunden." text="Kein Angebot passt zu Suche und Filter." andereStaende={liste.andereStaende} onAndere={() => setze({ staende: 'alle' })} gefiltert={filter.status !== '' || faellig !== '' || filter.bei !== ''} onZuruecksetzen={() => zuruecksetzen({ suche: filter.suche })} onSucheLeeren={filter.suche.trim() ? () => setze({ suche: '', staende: '' }) : undefined} />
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
