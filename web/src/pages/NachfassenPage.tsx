import { useState } from 'react'
import { Nachfassdialog } from '../components/angebot/Abschlussdialoge'
import { Kopierdialog } from '../components/angebot/Kopierdialog'
import { Angebotswert } from '../components/angebot/Angebotswert'
import { Auswahlliste } from '../components/Auswahlliste'
import { AehnlicheTreffer, AndereStaende, KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { angebotskennung, ANGEBOTSSTATUS, angeboteUrl, getAngebot, NACHFASSANSICHT, type Angebot, type Angebotsseite, type AngebotZeile, type Nachfassansicht } from '../lib/angebot'
import { fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { useListe, useListenzustand } from '../lib/listen'
import { hrefFor, type Route } from '../lib/router'

const ANSICHTEN = (Object.keys(NACHFASSANSICHT) as Nachfassansicht[]).map((wert) => ({ wert, text: NACHFASSANSICHT[wert] }))

/** Offene Angebote nachfassen (VA25): was beim Kunden liegt, der nächste Termin zuerst. */
export function NachfassenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const abschliessen = darf('angebot.angebot.abschliessen')
  const anlegen = darf('angebot.angebot.anlegen')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', ansicht: '', staende: '' }, 'nachfassenAm')
  const ansicht = filter.ansicht in NACHFASSANSICHT ? filter.ansicht : 'Offen'
  const alleStaende = filter.staende === 'alle' && filter.suche.trim() !== ''
  const [stand, setStand] = useState(0)
  const [offen, setOffen] = useState<Angebot | null>(null)
  const [kopie, setKopie] = useState<AngebotZeile | null>(null)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const { liste, aktuell, fehler } = useListe<Angebotsseite>(angeboteUrl({ suche: filter.suche, ...(alleStaende ? { alleStaende } : { nachfassen: ansicht }), sortierung, seite }), blaettere, { stand })
  const zeilen = liste?.zeilen ?? []
  const oeffne = (a: AngebotZeile): Route => ({ page: 'angebot', nummer: a.nummer, version: a.versionsnummer })
  const nachfassen = async (a: AngebotZeile) => {
    try { setOffen(await getAngebot(a.nummer, a.versionsnummer)) } catch (e) { setMeldung({ tone: 'negative', title: 'Angebot nicht geladen.', text: fehlertext(e) }) }
  }
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Angebote nachfassen</h1>
          <p className="tw-objhead-sub">Ausgegebene und versendete Angebote ohne Antwort oder mit offenem Rest, der nächste Termin zuerst <span className="tw-mono">VA25</span></p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'angebote' })}>Alle Angebote</button>
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'angebote-einstellen' })}>Fristen</button>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Angebote nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="va25-suche" placeholder="Nummer, Kunde, Zeichnung oder Teil" value={filter.suche} onChange={(suche) => setze({ suche, ...(suche.trim() ? {} : { staende: '' }) })} treffer={liste?.aehnlich ? [] : zeilen} aktuell={aktuell} onOeffne={(a) => onOpen(oeffne(a))} />
          <div className="tw-field">
            <label htmlFor="va25-ansicht" className="tw-label">Anzeigen</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="va25-ansicht" value={ansicht} onChange={(e) => setze({ ansicht: e.target.value === 'Offen' ? '' : e.target.value, staende: '' })} eintraege={ANSICHTEN} /></div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Angeboten" einzahl="Angebot" />
          <AndereStaende anzahl={liste?.andereStaende ?? 0} alle={alleStaende} onAlle={(an) => setze({ staende: an ? 'alle' : '' })} />
        </div>
        {aktuell && liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
        <section className="tw-card" aria-labelledby="va25-titel">
          <h2 id="va25-titel" className="tw-visually-hidden">Offene Angebote</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="va25-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <Sortierkopf feld="angebotswert" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Angebotswert</Sortierkopf>
                  <Sortierkopf feld="nachfassenAm" sortierung={sortierung} onSortiere={sortiere}>Nachfassen</Sortierkopf>
                  <Sortierkopf feld="versendetAm" sortierung={sortierung} onSortiere={sortiere}>Versendet</Sortierkopf>
                  <Sortierkopf feld="gueltigBis" sortierung={sortierung} onSortiere={sortiere}>Gültig bis</Sortierkopf>
                  <th scope="col">Letzte Notiz</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktionen</span></th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={a.id} className="tw-row-link" onClick={() => onOpen(oeffne(a))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(oeffne(a))} onClick={(e) => e.stopPropagation()}>{angebotskennung(a)}</a></td>
                    <td className="tw-cell-wrap">{a.kunde}</td>
                    <td className="tw-end tw-nowrap"><Angebotswert a={a} /></td>
                    <td className="tw-nowrap" data-tag>{a.nachfassenAm ? formatDate(a.nachfassenAm) : '–'}{a.faellig ? <> <StatusBadge tone="warning">fällig</StatusBadge></> : null}{a.freigabe === 'Angefordert' && a.status === 'Entwurf' ? <> <StatusBadge tone="information">wartet auf Freigabe</StatusBadge></> : null}{a.restOffen ? <> <StatusBadge tone="information">Rest offen</StatusBadge></> : alleStaende ? <> <StatusBadge tone={ANGEBOTSSTATUS[a.status].tone}>{ANGEBOTSSTATUS[a.status].text}</StatusBadge></> : null}</td>
                    <td className="tw-nowrap" data-tag>{a.versendetAm ? formatTag(a.versendetAm) : a.status === 'Freigegeben' ? <StatusBadge tone="warning">nicht gemeldet</StatusBadge> : '–'}</td>
                    <td className="tw-nowrap" data-tag>{formatDate(a.gueltigBis)}{a.abgelaufen ? <> <StatusBadge tone="negative">abgelaufen</StatusBadge></> : null}</td>
                    <td className="tw-cell-wrap">{a.letzteNotiz ?? '–'}</td>
                    <td className="tw-end tw-nowrap">{abschliessen && (a.status === 'Freigegeben' || a.status === 'Versendet' || a.restOffen) ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Nachgefasst, ${angebotskennung(a)}`} onClick={(e) => { e.stopPropagation(); void nachfassen(a) }}>Nachgefasst …</button> : null}
                      {anlegen ? <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Kopieren, ${angebotskennung(a)}`} onClick={(e) => { e.stopPropagation(); setKopie(a) }}>Kopieren …</button> : null}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? <KeineTreffer spalten={8} leer={liste.gesamt === 0} leerText="Kein Angebot wartet auf Antwort." text="Kein Angebot passt zu Suche und Auswahl." andereStaende={liste.andereStaende} onAndere={() => setze({ staende: 'alle' })} gefiltert={ansicht !== 'Offen'} onZuruecksetzen={() => zuruecksetzen({ suche: filter.suche })} onSucheLeeren={filter.suche.trim() ? () => setze({ suche: '', staende: '' }) : undefined} /> : null}
              </tbody>
            </table>
          </div>
          <Seitenwahl liste={liste} onSeite={blaettere} />
        </section>
      </div>
      {kopie ? <Kopierdialog a={kopie} art={null} onAbbruch={() => setKopie(null)} onFertig={onOpen} /> : null}
      {offen ? <Nachfassdialog a={offen} onAbbruch={() => setOffen(null)} onFertig={(x) => { setOffen(null); setStand((s) => s + 1); setMeldung({ tone: 'positive', title: `Notiz zu Angebot ${angebotskennung(x)} festgehalten.`, text: x.nachfassenAm ? `Nächster Termin: ${formatDate(x.nachfassenAm)}.` : '' }) }} /> : null}
    </div>
  )
}
