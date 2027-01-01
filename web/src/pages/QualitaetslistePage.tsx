import type { ReactNode } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { AehnlicheTreffer, KeineTreffer, Schalterzahl, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag } from '../lib/datum'
import { mitIndex, stueck } from '../lib/fertigung'
import { formatCurrency } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import type { Listenseite } from '../lib/listenseite'
import {
  BEFUNDSTATUS, befundUrl, HERKUNFT, KOSTEN, MASSNAHMENART, MASSNAHMENSTATUS, massnahmenUrl, PARTNER, REKLAMATIONSSTATUS, reklamationUrl, RICHTUNG,
  type Befundseite, type Massnahmenzeile, type Reklamationsseite,
} from '../lib/qualitaet'
import { hrefFor, type Route } from '../lib/router'

type Bereich = 'befunde' | 'reklamationen' | 'massnahmen'
const BEREICHE: readonly { wert: Bereich; text: string; sub: string }[] = [
  { wert: 'befunde', text: 'Befunde', sub: 'Teile, die nicht in Ordnung sind, und was mit ihnen geschieht' },
  { wert: 'reklamationen', text: 'Reklamationen', sub: 'Vom Kunden, an Lieferanten und im Haus, mit Antwortfrist' },
  { wert: 'massnahmen', text: 'Maßnahmen', sub: 'Wer was bis wann erledigt, und ob es gewirkt hat' },
]
interface Eigenschaften { nurAnzeigen?: boolean; onOpen: (r: Route) => void }

/** Befunde, Reklamationen und Maßnahmen (QM05); dieselbe Liste zum Bearbeiten (QM02) und Anzeigen (QM03). */
export function QualitaetslistePage({ bereich = 'befunde', nurAnzeigen, onOpen }: Eigenschaften & { bereich?: Bereich }) {
  const darf = useDarf()
  const hier = BEREICHE.find((b) => b.wert === bereich)
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{hier?.text}</h1>
          <p className="tw-objhead-sub">{hier?.sub}</p>
        </div>
        <div className="tw-objhead-actions">
          {darf('qualitaet.einstellung.aendern') && !nurAnzeigen ? <a className="tw-btn" href={hrefFor({ page: 'qualitaet-einstellen' })}>Einstellen</a> : null}
          {darf('qualitaet.befund.melden') && !nurAnzeigen ? <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'befund-anlegen' })}>Erfassen</a> : null}
        </div>
      </header>
      <div className="tw-listbody">
        <nav className="tw-qm-bereiche" aria-label="Bereich">
          {BEREICHE.map((b) => <a key={b.wert} href={hrefFor({ page: 'qualitaetsliste', ...(b.wert === 'befunde' ? {} : { bereich: b.wert }), ...(nurAnzeigen ? { nurAnzeigen } : {}) })} aria-current={b.wert === bereich ? 'page' : undefined}>{b.text}</a>)}
        </nav>
        {bereich === 'reklamationen' ? <Reklamationen nurAnzeigen={nurAnzeigen} onOpen={onOpen} /> : bereich === 'massnahmen' ? <Massnahmen nurAnzeigen={nurAnzeigen} onOpen={onOpen} /> : <Befunde nurAnzeigen={nurAnzeigen} onOpen={onOpen} />}
      </div>
    </div>
  )
}

/** Schalter über der Liste; ohne Auswahl gilt „Offen“. */
function Schalter({ werte, wert, onWahl, zahlen }: { werte: readonly { wert: string; text: string; ohneZahl?: boolean }[]; wert: string; onWahl: (wert: string) => void; zahlen?: Partial<Record<string, number>> | null }) {
  return (
    <div className="tw-fa-schalter" role="group" aria-label="Stand">
      {werte.map((w) => <button key={w.wert} type="button" className="tw-btn" aria-pressed={(wert || 'Offen') === w.wert} onClick={() => onWahl(w.wert === 'Offen' ? '' : w.wert)}>{w.text}{w.ohneZahl ? null : <> <Schalterzahl zahl={zahlen ? zahlen[w.wert] ?? 0 : undefined} /></>}</button>)}
    </div>
  )
}

const Filterwahl = ({ id, label, leer, wert, texte, onWahl }: { id: string; label: string; leer: string; wert: string; texte: Readonly<Record<string, string>>; onWahl: (wert: string) => void }) => (
  <div className="tw-field">
    <label htmlFor={id} className="tw-label">{label}</label>
    <div className="tw-control tw-control-select"><Auswahlliste id={id} wirktSofort leer={leer} value={wert} eintraege={Object.entries(texte).map(([w, text]) => ({ wert: w, text }))} onChange={(e) => onWahl(e.target.value)} /></div>
  </div>
)

function Tabelle({ id, titel, aktuell, liste, onSeite, kopf, children }: { id: string; titel: string; aktuell: boolean; liste: Listenseite<unknown> | null; onSeite: (seite: number) => void; kopf: ReactNode; children: ReactNode }) {
  return (
    <Card title={titel} id={id}>
      <div className="tw-tabelle-region">
        <table className="tw-table tw-fa-liste" aria-labelledby={id} aria-busy={!aktuell}>
          <thead><tr>{kopf}</tr></thead>
          <tbody>{children}</tbody>
        </table>
      </div>
      <Seitenwahl liste={liste} onSeite={onSeite} />
    </Card>
  )
}

const teil = (z: { artikel: string | null; index: string | null }) => mitIndex(z.artikel, z.index) || '–'

function Befunde({ nurAnzeigen, onOpen }: Eigenschaften) {
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', zustand: '', herkunft: '', fehlerart: '', fertigungsauftrag: '' }, '-nummer')
  const { liste, aktuell, fehler } = useListe<Befundseite>(befundUrl({ ...filter, sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  const ziel = (nummer: string): Route => ({ page: 'befund', nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })
  return (
    <>
      {fehler ? <MessageStrip tone="negative" title="Befunde nicht geladen.">{fehler}</MessageStrip> : null}
      <Schalter werte={[{ wert: 'Offen', text: 'Zu entscheiden' }, { wert: 'Beantragt', text: 'Freigabe beantragt' }, { wert: 'Gesperrt', text: 'Hält etwas an' }, { wert: 'Alle', text: 'Alle', ohneZahl: true }]} wert={filter.zustand} onWahl={(zustand) => setze({ zustand })} zahlen={liste?.zahlen} />
      <div className="tw-filterbar" role="search">
        <Suchfeld id="qb-suche" placeholder="Nummer, Auftrag, Teil, Charge …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z.nummer))} />
        <Filterwahl id="qb-herkunft" label="Woher" leer="Alle" wert={filter.herkunft} texte={HERKUNFT} onWahl={(herkunft) => setze({ herkunft })} />
        {filter.fertigungsauftrag ? <button type="button" className="tw-btn" onClick={() => setze({ fertigungsauftrag: '' })}>{`Nur Auftrag ${filter.fertigungsauftrag}: aufheben`}</button> : null}
        <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Befunden" einzahl="Befund" />
      </div>
      {liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
      <Tabelle id="qb-liste" titel="Befunde" aktuell={aktuell} liste={liste} onSeite={blaettere} kopf={<>
        <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
        <th scope="col">Was ist nicht in Ordnung</th>
        <Sortierkopf feld="artikel" sortierung={sortierung} onSortiere={sortiere}>Teil</Sortierkopf>
        <th scope="col">Auftrag</th>
        <Sortierkopf feld="menge" sortierung={sortierung} onSortiere={sortiere} className="tw-end">Stück</Sortierkopf>
        <Sortierkopf feld="gemeldetAm" sortierung={sortierung} onSortiere={sortiere}>Gemeldet</Sortierkopf>
        <th scope="col">Stand</th>
      </>}>
        {zeilen.map((z) => (
          <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z.nummer))}>
            <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z.nummer))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
            <td className="tw-cell-wrap">{z.fehler}<span className="tw-caption tw-vo-unten">{HERKUNFT[z.herkunft]}{z.charge ? ` · Charge ${z.charge}` : ''}</span></td>
            <td className="tw-mono">{teil(z)}</td>
            <td className="tw-cell-wrap">{z.fertigungsauftrag ?? '–'}{z.arbeitsgang ? <span className="tw-caption tw-vo-unten">{`Arbeitsgang ${z.arbeitsgang}${z.arbeitsplatz ? ` an ${z.arbeitsplatz}` : ''}`}</span> : null}</td>
            <td className="tw-end">{z.menge === null ? 'offen' : stueck(z.menge)}{z.offen > 0 && z.offen !== z.menge ? <span className="tw-caption tw-vo-unten">{`${stueck(z.offen)} offen`}</span> : null}</td>
            <td data-tag>{formatTag(z.gemeldetAm)}</td>
            <td className="tw-cell-wrap"><StatusBadge tone={BEFUNDSTATUS[z.status].tone}>{BEFUNDSTATUS[z.status].text}</StatusBadge>{z.gesperrt ? <> <StatusBadge tone="negative">Gesperrt</StatusBadge></> : null}{z.reklamation ? <span className="tw-vo-unten"><a className="tw-link tw-mono" href={hrefFor({ page: 'reklamation', nummer: z.reklamation, ...(nurAnzeigen ? { nurAnzeigen } : {}) })} onClick={(e) => e.stopPropagation()}>{z.reklamation}</a></span> : null}</td>
          </tr>
        ))}
        {liste && zeilen.length === 0 ? <KeineTreffer spalten={7} leer={!filter.suche && !filter.herkunft && !filter.fehlerart && !filter.fertigungsauftrag} leerText={filter.zustand === 'Alle' ? 'Noch keine Befunde.' : filter.zustand === 'Gesperrt' ? 'Nichts ist angehalten.' : filter.zustand === 'Beantragt' ? 'Keine Freigabe beantragt.' : 'Es ist über nichts zu entscheiden.'} text="Kein Befund passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
      </Tabelle>
    </>
  )
}

function Reklamationen({ nurAnzeigen, onOpen }: Eigenschaften) {
  const darf = useDarf()
  const [partner, kosten] = [darf(PARTNER), darf(KOSTEN)]
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', zustand: '', richtung: '' }, '-nummer')
  const { liste, aktuell, fehler } = useListe<Reklamationsseite>(reklamationUrl({ ...filter, sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  const ziel = (nummer: string): Route => ({ page: 'reklamation', nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })
  return (
    <>
      {fehler ? <MessageStrip tone="negative" title="Reklamationen nicht geladen.">{fehler}</MessageStrip> : null}
      <Schalter werte={[{ wert: 'Offen', text: 'Offen' }, { wert: 'Ueberfaellig', text: 'Überfällig' }, { wert: 'Abgeschlossen', text: 'Abgeschlossen', ohneZahl: true }, { wert: 'Alle', text: 'Alle', ohneZahl: true }]} wert={filter.zustand} onWahl={(zustand) => setze({ zustand })} zahlen={liste?.zahlen} />
      <div className="tw-filterbar" role="search">
        <Suchfeld id="qr-suche" placeholder={partner ? 'Nummer, Firma, deren Zeichen, Teil …' : 'Nummer, Teil …'} value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z.nummer))} />
        <Filterwahl id="qr-richtung" label="Richtung" leer="Alle" wert={filter.richtung} texte={RICHTUNG} onWahl={(richtung) => setze({ richtung })} />
        <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Reklamationen" einzahl="Reklamation" />
      </div>
      <Tabelle id="qr-liste" titel="Reklamationen" aktuell={aktuell} liste={liste} onSeite={blaettere} kopf={<>
        <Sortierkopf feld="nummer" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
        {partner ? <Sortierkopf feld="partnername" sortierung={sortierung} onSortiere={sortiere}>Von oder an</Sortierkopf> : <th scope="col">Richtung</th>}
        <th scope="col">Worum es geht</th>
        <Sortierkopf feld="frist" sortierung={sortierung} onSortiere={sortiere}>Antwort bis</Sortierkopf>
        <th scope="col">Offene Maßnahmen</th>
        <th scope="col">Stand</th>
        {kosten ? <th scope="col" className="tw-end">Kosten</th> : null}
      </>}>
        {zeilen.map((z) => (
          <tr key={z.nummer} className="tw-row-link" onClick={() => onOpen(ziel(z.nummer))}>
            <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z.nummer))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
            <td className="tw-cell-wrap">{z.partnername ?? RICHTUNG[z.richtung]}{z.partnername ? <span className="tw-caption tw-vo-unten">{RICHTUNG[z.richtung]}</span> : null}</td>
            <td className="tw-cell-wrap">{z.fehler ?? '–'}{z.artikel ? <span className="tw-caption tw-vo-unten">{`Teil ${teil(z)}`}</span> : null}</td>
            <td data-tag>{z.ueberfaellig ? <StatusBadge tone="negative">{formatDate(z.frist)}</StatusBadge> : formatDate(z.frist)}</td>
            <td>{z.offeneMassnahmen || '–'}</td>
            <td className="tw-cell-wrap"><StatusBadge tone={REKLAMATIONSSTATUS[z.status].tone}>{REKLAMATIONSSTATUS[z.status].text}</StatusBadge>{z.berechtigt === false ? <span className="tw-caption tw-vo-unten">nicht berechtigt</span> : null}</td>
            {kosten ? <td className="tw-end">{z.kostenEuro == null ? '–' : formatCurrency(z.kostenEuro)}</td> : null}
          </tr>
        ))}
        {liste && zeilen.length === 0 ? <KeineTreffer spalten={kosten ? 7 : 6} leer={!filter.suche && !filter.richtung} leerText={filter.zustand === 'Alle' ? 'Noch keine Reklamationen.' : filter.zustand === 'Abgeschlossen' ? 'Noch keine abgeschlossen.' : filter.zustand === 'Ueberfaellig' ? 'Keine ist überfällig.' : 'Keine Reklamation ist offen.'} text="Keine Reklamation passt zu Suche und Filter." onZuruecksetzen={() => zuruecksetzen()} /> : null}
      </Tabelle>
    </>
  )
}

function Massnahmen({ nurAnzeigen, onOpen }: Eigenschaften) {
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', zustand: '' }, 'frist')
  const { liste, aktuell, fehler } = useListe<Listenseite<Massnahmenzeile>>(massnahmenUrl({ ...filter, sortierung, seite }), blaettere)
  const zeilen = liste?.zeilen ?? []
  const ziel = (nummer: string): Route => ({ page: 'reklamation', nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })
  return (
    <>
      {fehler ? <MessageStrip tone="negative" title="Maßnahmen nicht geladen.">{fehler}</MessageStrip> : null}
      <Schalter werte={[{ wert: 'Offen', text: 'Offen', ohneZahl: true }, { wert: 'Meine', text: 'Meine', ohneZahl: true }, { wert: 'Ueberfaellig', text: 'Überfällig', ohneZahl: true }, { wert: 'Alle', text: 'Alle', ohneZahl: true }]} wert={filter.zustand} onWahl={(zustand) => setze({ zustand })} />
      <div className="tw-filterbar" role="search">
        <Suchfeld id="qn-suche" placeholder="Text, Name, Reklamation …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(ziel(z.reklamation))} />
        <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Maßnahmen" einzahl="Maßnahme" />
      </div>
      <Tabelle id="qn-liste" titel="Maßnahmen" aktuell={aktuell} liste={liste} onSeite={blaettere} kopf={<>
        <Sortierkopf feld="reklamation" sortierung={sortierung} onSortiere={sortiere}>Reklamation</Sortierkopf>
        <th scope="col">Maßnahme</th>
        <th scope="col">Wer</th>
        <Sortierkopf feld="frist" sortierung={sortierung} onSortiere={sortiere}>Bis</Sortierkopf>
        <th scope="col">Stand</th>
      </>}>
        {zeilen.map((z) => {
          const bis = z.status === 'Pruefen' && z.pruefenAm ? z.pruefenAm : z.frist
          return (
            <tr key={`${z.reklamation}/${z.nr}`} className="tw-row-link" onClick={() => onOpen(ziel(z.reklamation))}>
              <td className="tw-mono"><a className="tw-link" href={hrefFor(ziel(z.reklamation))} aria-label={`Reklamation ${z.reklamation}, Maßnahme ${z.nr}`} onClick={(e) => e.stopPropagation()}>{z.reklamation}</a></td>
              <td className="tw-cell-wrap">{z.text}<span className="tw-caption tw-vo-unten">{MASSNAHMENART[z.art]}</span></td>
              <td className="tw-cell-wrap">{z.person ?? '–'}</td>
              <td data-tag>{z.ueberfaellig ? <StatusBadge tone="negative">{formatDate(bis)}</StatusBadge> : formatDate(bis)}</td>
              <td><StatusBadge tone={MASSNAHMENSTATUS[z.status].tone}>{MASSNAHMENSTATUS[z.status].text}</StatusBadge></td>
            </tr>
          )
        })}
        {liste && zeilen.length === 0 ? <KeineTreffer spalten={5} leer={!filter.suche} leerText={filter.zustand === 'Alle' ? 'Noch keine Maßnahmen.' : filter.zustand === 'Meine' ? 'Für Sie ist keine offen.' : filter.zustand === 'Ueberfaellig' ? 'Keine ist überfällig.' : 'Keine Maßnahme ist offen.'} text="Keine Maßnahme passt zur Suche." onZuruecksetzen={() => zuruecksetzen()} /> : null}
      </Tabelle>
    </>
  )
}
