import { useCallback, useEffect, useState } from 'react'
import { Kundenfilter } from '../components/auftrag/Kundenfilter'
import { Pruefzeilen } from '../components/auftrag/Pruefliste'
import { Auswahlliste } from '../components/Auswahlliste'
import { AehnlicheTreffer, KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Fragezeichen } from '../components/Fragezeichen'
import { auftragsbezug, AUFTRAGSSTATUS, auftraegeUrl, RAHMENSTATUS, restText, sagtNurZu, terminspanne, WARTESTELLE, type Auftragsstatus, type AuftragZeile, type Pruefzeile, type Wartestelle } from '../lib/auftrag'
import { getPruefliste } from '../lib/auftragAenderung'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { feldwert } from '../lib/format'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { geldText } from '../lib/preise'
import { hrefFor, type Route } from '../lib/router'
import { useFragezeichen } from '../lib/objektfragen'

const STATUS = (Object.keys(AUFTRAGSSTATUS) as Auftragsstatus[]).map((s) => ({ wert: s, text: AUFTRAGSSTATUS[s].text }))
const STELLEN = (Object.keys(WARTESTELLE) as Wartestelle[]).map((w) => ({ wert: w, text: WARTESTELLE[w] }))

/** Wann welche Position kommt: ein Klick in der Zeile, ohne den Auftrag zu öffnen. */
function Einzeltermine({ a }: { a: AuftragZeile }) {
  const [auf, setAuf] = useState(false)
  const name = `Termine je Position, Auftrag ${a.nummer}`
  return (
    <>
      <button type="button" className="tw-link tw-vo-wer" aria-expanded={auf} aria-label={name} onClick={(e) => { e.stopPropagation(); setAuf((x) => !x) }}>Termine je Position</button>
      {auf ? (
        <ul className="tw-list-plain tw-vo-termine" aria-label={name}>
          {a.einzeltermine.map((t, i) => <li key={`${t.position}/${i}`}>{`${t.position} ${t.bezeichnung}${t.menge == null ? '' : `, ${feldwert(t.menge)}`}: `}{t.termin ? formatDate(t.termin) : `noch kein Termin${t.wunschtermin ? `, Wunsch ${formatDate(t.wunschtermin)}` : ''}`}</li>)}
        </ul>
      ) : null}
    </>
  )
}

/** Bestätigte Positionen, die eine Sperre oder geänderte Vorgabe trifft: ein Hinweis über der Liste, aufgeklappt mit der Entscheidung. */
function Pruefhinweis() {
  const [zeilen, setZeilen] = useState<Pruefzeile[]>([])
  const [auf, setAuf] = useState(false)
  const [stand, setStand] = useState(0)
  useEffect(() => {
    const ctrl = new AbortController()
    getPruefliste(ctrl.signal).then(setZeilen, () => undefined)
    return () => ctrl.abort()
  }, [stand])
  if (zeilen.length === 0) return null
  return (
    <MessageStrip tone="warning" title={zeilen.length === 1 ? 'Eine bestätigte Position ist zu prüfen.' : `${zeilen.length} bestätigte Positionen sind zu prüfen.`}
      actions={<button type="button" className="tw-btn" aria-expanded={auf} onClick={() => setAuf((x) => !x)}>{auf ? 'Zuklappen' : 'Ansehen'}</button>}>
      Seit der Bestätigung hat sich eine Sperre oder Kundenvorgabe geändert.
      {auf ? <Pruefzeilen zeilen={zeilen} mitAuftrag onEntschieden={() => setStand((s) => s + 1)} /> : null}
    </MessageStrip>
  )
}

/** Statt der Termine: was im Rahmen noch übrig ist und wie lange er läuft. */
const Reststand = ({ a }: { a: AuftragZeile }) => (
  <>
    {a.reste.slice(0, 3).map((r) => <span key={r.position} className="tw-vo-unten">{a.reste.length > 1 ? `${r.bezeichnung}: ` : ''}{`noch ${restText(r)}`}</span>)}
    {a.reste.length > 3 ? <span className="tw-caption tw-vo-unten">{`und ${a.reste.length - 3} weitere Waren`}</span> : null}
  </>
)

/** Offene Aufträge (VA05), auch der Einstieg für VA02 und VA03; mit `rahmen` nur die Rahmen (VA42, VA43). Die Arbeitsvorbereitung beginnt mit dem, was auf sie wartet. */
export function AuftraegePage({ nurAnzeigen, rahmen = false, onOpen }: { nurAnzeigen?: boolean; rahmen?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const nurTermine = sagtNurZu(darf) && !nurAnzeigen && !rahmen
  const preise = darf('auftrag.preis.sehen')
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', status: '', wartetAuf: nurTermine ? 'Arbeitsvorbereitung' : '', meine: '', kunde: '', von: '', bis: '' }, '-nummer')
  // Am Telefon sucht die Arbeitsvorbereitung auch, was gerade nicht bei ihr liegt: Eine Suche übergeht die Vorbelegung, eine selbst getroffene Auswahl nicht.
  const [eng, setEng] = useState(false)
  const weit = nurTermine && !eng && filter.wartetAuf === 'Arbeitsvorbereitung' && filter.suche.trim() !== ''
  const { liste, aktuell, fehler } = useListe<Listenseite<AuftragZeile> & { aehnlich?: boolean }>(auftraegeUrl({ ...(rahmen ? { art: 'Rahmen' } : {}), ...filter, ...(weit ? { wartetAuf: '' } : {}), sortierung, seite }), blaettere)
  const fragen = useFragezeichen(auftragsbezug(''), liste?.zeilen.map((a) => a.nummer))
  const oeffne = useCallback((a: AuftragZeile): Route => ({ page: 'auftrag', nummer: a.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}), ...(a.art === 'Rahmen' ? { rahmen: true } : {}) }), [nurAnzeigen])
  const zeilen = liste?.zeilen ?? []
  const heute = isoDate(new Date())
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{rahmen ? 'Rahmen' : 'Aufträge'}</h1>
          <p className="tw-objhead-sub">{rahmen ? 'Vereinbarte Gesamtmengen, was davon noch übrig ist und wie lange sie gelten' : 'Laufende Aufträge mit Termin und wer als Nächstes dran ist'}</p>
        </div>
        <div className="tw-objhead-actions">
          {darf('auftrag.auftrag.anlegen') ? <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'auftrag-anlegen', ...(rahmen ? { rahmen } : {}) })}>{rahmen ? 'Rahmen anlegen' : 'Auftrag anlegen'}</button> : null}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title={rahmen ? 'Rahmen nicht geladen.' : 'Aufträge nicht geladen.'}>{fehler}</MessageStrip> : null}
        {nurAnzeigen || rahmen ? null : <Pruefhinweis />}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="vo-suche" placeholder="Auftrag, Bestellung, Kunde oder Teil" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={liste?.aehnlich ? [] : zeilen} aktuell={aktuell} onOeffne={(a) => onOpen(oeffne(a))} />
          {rahmen ? null : <><div className="tw-field">
            <label htmlFor="vo-status" className="tw-label">Status</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="vo-status" leer="Laufende" value={filter.status} onChange={(e) => setze({ status: e.target.value })} eintraege={STATUS} /></div>
          </div>
          <div className="tw-field">
            <label htmlFor="vo-wartet" className="tw-label">Wartet auf</label>
            <div className="tw-control tw-control-select"><Auswahlliste id="vo-wartet" leer="alle" value={filter.wartetAuf} onChange={(e) => { setEng(true); setze({ wartetAuf: e.target.value }) }} eintraege={STELLEN} /></div>
          </div></>}
          <div className="tw-field">
            <label htmlFor="vo-von" className="tw-label">Eingang von</label>
            <div className="tw-control"><input id="vo-von" className="tw-input" type="date" max={filter.bis || undefined} value={filter.von} onChange={(e) => setze({ von: e.target.value })} /></div>
          </div>
          <div className="tw-field">
            <label htmlFor="vo-bis" className="tw-label">bis</label>
            <div className="tw-control"><input id="vo-bis" className="tw-input" type="date" min={filter.von || undefined} value={filter.bis} onChange={(e) => setze({ bis: e.target.value })} /></div>
          </div>
          {darf('auftrag.auftrag.aendern') ? <label className="tw-check"><input type="checkbox" checked={filter.meine === 'true'} onChange={(e) => setze({ meine: e.target.checked ? 'true' : '' })} />nur meine</label> : null}
          <Kundenfilter kunde={filter.kunde} name={zeilen[0]?.kunde} onAufheben={() => setze({ kunde: '' })} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl={rahmen ? 'Rahmen' : 'Aufträgen'} einzahl={rahmen ? 'Rahmen' : 'Auftrag'} />
        </div>
        {weit ? <p className="tw-caption">{`Gesucht wird in allen ${filter.status ? '' : 'laufenden '}Aufträgen, nicht nur in denen, die auf die Arbeitsvorbereitung warten. `}<button type="button" className="tw-link" onClick={() => setEng(true)}>Nur diese durchsuchen</button></p> : null}
        {aktuell && liste?.aehnlich ? <AehnlicheTreffer suche={filter.suche} /> : null}
        <section className="tw-card" aria-labelledby="vo-liste-titel">
          <h2 id="vo-liste-titel" className="tw-visually-hidden">{rahmen ? 'Rahmen' : 'Aufträge'}</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="vo-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Nummer</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <Sortierkopf feld="bestellnummer" sortierung={sortierung} onSortiere={sortiere}>Bestellnummer</Sortierkopf>
                  <Sortierkopf feld="eingang" sortierung={sortierung} onSortiere={sortiere}>Eingang</Sortierkopf>
                  {rahmen ? <><th scope="col">Rest</th><th scope="col">Laufzeit bis</th></> : <><Sortierkopf feld="wunschtermin" sortierung={sortierung} onSortiere={sortiere}>Wunsch</Sortierkopf>
                  <Sortierkopf feld="termin" sortierung={sortierung} onSortiere={sortiere}>Versand</Sortierkopf></>}
                  <th scope="col">Status</th>
                  <th scope="col">Wartet auf</th>
                  {preise ? <th scope="col" className="tw-end">Netto</th> : null}
                  <th scope="col">Bearbeitung</th>
                  <Sortierkopf feld="geaendertAm" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Geändert am</Sortierkopf>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={a.nummer} className="tw-row-link" onClick={() => onOpen(oeffne(a))}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(oeffne(a))} onClick={(e) => e.stopPropagation()}>{a.nummer}</a>{a.art === 'Abruf' ? <span className="tw-caption tw-vo-unten">Abruf</span> : a.art === 'Rahmen' && !rahmen ? <span className="tw-caption tw-vo-unten">Rahmen</span> : null}</td>
                    <td className="tw-cell-wrap">{a.kunde}</td>
                    <td className="tw-cell-wrap">{a.bestellnummer ?? 'am Telefon'}</td>
                    <td data-tag>{formatDate(a.eingang)}</td>
                    {a.art === 'Rahmen' ? <><td className="tw-cell-wrap"><Reststand a={a} /></td><td data-tag>{a.laufzeitBis ? `${rahmen ? '' : 'bis '}${formatDate(a.laufzeitBis)}` : '–'}</td></> : <><td data-tag>{terminspanne(a.wunschtermin, a.wunschterminBis, a.wunschtermine)}</td>
                    <td data-tag>{a.termin ? `${terminspanne(a.termin, a.terminBis, a.termine)}${a.termin < heute && (a.status === 'Erfasst' || a.status === 'Bestaetigt') ? ((a.terminBis ?? a.termin) < heute ? ' (vorbei)' : ' (der erste vorbei)') : ''}` : '–'}{a.offen > 0 && a.termin ? <span className="tw-caption tw-vo-wer">{`${a.offen} offen`}</span> : null}{(a.einzeltermine?.length ?? 0) > 0 ? <Einzeltermine a={a} /> : null}</td></>}
                    <td className="tw-zeichenzelle">{a.rahmenstatus ? <StatusBadge tone={RAHMENSTATUS[a.rahmenstatus].tone}>{RAHMENSTATUS[a.rahmenstatus].text}</StatusBadge> : <StatusBadge tone={AUFTRAGSSTATUS[a.status].tone}>{AUFTRAGSSTATUS[a.status].text}</StatusBadge>}{a.halt ? <> <StatusBadge tone="negative">Halt</StatusBadge></> : null}<Fragezeichen z={fragen.get(a.nummer)} />{a.aenderung ? <> <StatusBadge tone="warning">Änderung offen</StatusBadge></> : null}</td>
                    <td>{a.wartetAuf ? WARTESTELLE[a.wartetAuf] : '–'}</td>
                    {preise ? <td className="tw-end tw-nowrap">{a.netto == null ? '–' : geldText(a.netto, a.waehrung)}</td> : null}
                    <td className="tw-cell-wrap">{a.betreuer ?? '–'}</td>
                    <td className="tw-end" data-geaendert>{formatTag(a.geaendertAm)}</td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={preise ? 11 : 10} leer={liste.gesamt === 0} leerText={rahmen ? 'Noch kein Rahmen. „Rahmen anlegen“ beginnt mit einem angenommenen Angebot oder mit dem Kunden.' : 'Noch kein Auftrag. „Auftrag anlegen“ beginnt mit einem angenommenen Angebot oder mit dem Kunden.'} text={rahmen ? 'Kein Rahmen passt zu Suche und Filter.' : 'Kein Auftrag passt zu Suche und Filter.'} gefiltert={Boolean(filter.status || (filter.wartetAuf && !weit) || filter.meine || filter.kunde || filter.von || filter.bis)}
                    onZuruecksetzen={() => zuruecksetzen({ suche: filter.suche, wartetAuf: '' })} onSucheLeeren={filter.suche ? () => setze({ suche: '' }) : undefined} />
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
