import { useEffect, useMemo, useState } from 'react'
import { Card } from '../components/Card'
import { StatusBadge } from '../components/StatusBadge'
import { MessageStrip } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { ApiError, fehlertext } from '../lib/api'
import { abrufziel, getAngebotsannahmen, getLaufendeRahmen, restText, type Angebotsannahme, type Rahmenzeile } from '../lib/auftrag'
import { legeAuftragAn } from '../lib/auftragAnlegen'
import { formatDate } from '../lib/datum'
import { hrefFor, type Route } from '../lib/router'
import { sucher } from '../lib/suche'

/** Auftrag anlegen (VA01): aus einem angenommenen Angebot mit einem Klick, aus einem laufenden Rahmen, oder ohne beides für einen Kunden. Mit `rahmen` entsteht auf denselben Wegen ein Rahmen (VA41). */
export function AuftragAnlegenPage({ rahmen = false, onOpen }: { rahmen?: boolean; onOpen: (r: Route) => void }) {
  const [laufende, setLaufende] = useState<Rahmenzeile[]>([])
  const wort = rahmen ? 'Rahmen' : 'Auftrag'
  const [annahmen, setAnnahmen] = useState<Angebotsannahme[] | null>(null)
  const [suche, setSuche] = useState('')
  const [meldung, setMeldung] = useState<{ titel: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    const ctrl = new AbortController()
    getAngebotsannahmen(ctrl.signal).then(setAnnahmen, (e: unknown) => { if (!ctrl.signal.aborted) { setAnnahmen([]); setMeldung({ titel: 'Angebote nicht geladen.', text: fehlertext(e) }) } })
    // Ohne die Rahmen geht alles andere weiter; ihre Liste steht auch in VA42.
    if (!rahmen) getLaufendeRahmen(undefined, ctrl.signal).then(setLaufende, () => undefined)
    return () => ctrl.abort()
  }, [rahmen])
  const abrufbar = useMemo(() => {
    const passt = sucher(suche)
    return laufende.filter((r) => passt(`${r.rahmen} ${r.kunde} ${r.partner} ${r.bestellnummer ?? ''} ${r.artikel ?? ''} ${r.zeichnungsnummer ?? ''} ${r.bezeichnung}`))
  }, [laufende, suche])
  const zeilen = useMemo(() => {
    const passt = sucher(suche)
    return (annahmen ?? []).filter((a) => passt(`${a.nummer} ${a.kunde} ${a.partner ?? ''} ${a.bestellnummer ?? ''}`))
  }, [annahmen, suche])
  const lege = async (a: Angebotsannahme) => {
    if (laeuft) return
    setLaeuft(true)
    setMeldung(null)
    try {
      const ziel = await legeAuftragAn(a.nummer, a.bestellung, rahmen)
      if (ziel) { onOpen(ziel); return }
    } catch (e) { setMeldung({ titel: `${wort} nicht angelegt.`, text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) }) }
    setLaeuft(false)
  }
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{wort} anlegen</h1>
          <p className="tw-objhead-sub">{rahmen ? 'Gesamtmenge, Preis und Laufzeit vereinbaren; geliefert wird erst mit den Abrufen' : 'Aus einem angenommenen Angebot mit Preisen und Bestellung, oder ohne Angebot für einen Kunden'}</p>
        </div>
        <div className="tw-objhead-actions">
          <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'auftraege', ...(rahmen ? { rahmen } : {}) })}>{rahmen ? 'Rahmen' : 'Aufträge'}</button>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone="negative" title={meldung.titel} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <Card title="Ohne Angebot" id="card-vo-ohne">
          <div className="tw-va-ohne">
            <Partnerwahl id="vo-kunde" label="Kunde" rolle="Kunde" value="" hint="Wiederholteil, Lagerartikel oder Zuschnitt; das Formular öffnet sich gleich" onChange={(partner) => { if (partner) onOpen({ page: 'auftrag-anlegen', partner, ...(rahmen ? { rahmen } : {}) }) }} />
          </div>
        </Card>
        <div className="tw-filterbar" role="search">
          <div className="tw-field tw-vo-suche">
            <label htmlFor="vo-angebot" className="tw-label">Angenommene Angebote</label>
            <div className="tw-control"><input id="vo-angebot" type="search" className="tw-input" autoComplete="off" placeholder={laufende.length > 0 ? 'Angebot, Rahmen, Kunde oder Bestellnummer' : 'Angebot, Kunde oder Bestellnummer'} value={suche} onChange={(e) => setSuche(e.target.value)} /></div>
          </div>
          <p className="tw-caption" role="status">{annahmen ? `${zeilen.length} von ${annahmen.length} ohne Auftrag` : ''}</p>
        </div>
        <section className="tw-card" aria-labelledby="vo-anlegen-titel">
          <h2 id="vo-anlegen-titel" className="tw-visually-hidden">Angenommene Angebote ohne Auftrag</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="vo-anlegen-titel" aria-busy={annahmen === null}>
              <thead><tr><th scope="col" className="tw-col-key">Angebot</th><th scope="col">Kunde</th><th scope="col">Bestellnummer</th><th scope="col">Bestellt am</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={`${a.nummer}-${a.bestellung}`}>
                    <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'angebot', nummer: a.nummer, version: a.version })}>{a.nummer}/{a.version}</a></td>
                    <td className="tw-cell-wrap">{a.kunde}</td>
                    <td className="tw-cell-wrap">{a.bestellnummer ?? 'am Telefon'}</td>
                    <td data-tag>{a.bestelldatum ? formatDate(a.bestelldatum) : '–'}</td>
                    <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} aria-label={`${wort} anlegen zu Angebot ${a.nummer}${a.bestellung > 1 ? `, Bestellung ${a.bestellung}` : ''}`} onClick={() => void lege(a)}>{wort} anlegen</button></td>
                  </tr>
                ))}
                {annahmen && zeilen.length === 0 ? <tr><td colSpan={5} className="tw-muted">{annahmen.length === 0 ? 'Kein angenommenes Angebot ohne Auftrag. Die Bestellung zuerst am Angebot erfassen (VA22), oder oben den Kunden wählen.' : 'Kein Angebot passt zur Suche.'}</td></tr> : null}
              </tbody>
            </table>
          </div>
        </section>
        {laufende.length > 0 ? (
          <Card title="Laufende Rahmen" id="card-vo-laufende">
            <div className="tw-tabelle-region">
              <table className="tw-table tw-table-umbruch" aria-labelledby="card-vo-laufende">
                <thead><tr><th scope="col" className="tw-col-key">Rahmen</th><th scope="col">Kunde</th><th scope="col">Ware</th><th scope="col">Bestellnummer</th><th scope="col" className="tw-end">Rest</th><th scope="col">Bis</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
                <tbody>
                  {abrufbar.map((r) => (
                    <tr key={`${r.rahmen}/${r.position}`}>
                      <td className="tw-mono"><a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: r.rahmen, rahmen: true })}>{r.rahmen}</a></td>
                      <td className="tw-cell-wrap">{r.kunde}</td>
                      <td className="tw-cell-wrap">{[r.artikel ?? r.zeichnungsnummer, r.bezeichnung].filter(Boolean).join(' ')}</td>
                      <td className="tw-cell-wrap">{r.bestellnummer ?? 'am Telefon'}</td>
                      <td className="tw-end tw-nowrap">{restText(r)}</td>
                      <td data-tag>{formatDate(r.laufzeitBis)}</td>
                      <td className="tw-end">{r.halt ? <StatusBadge tone="negative">Halt</StatusBadge> : <a className="tw-btn tw-btn-transparent" aria-label={`Abruf aus Rahmen ${r.rahmen}, Position ${r.position}`} href={hrefFor(abrufziel(r))}>Abruf</a>}</td>
                    </tr>
                  ))}
                  {abrufbar.length === 0 ? <tr><td colSpan={7} className="tw-muted">Kein Rahmen passt zur Suche.</td></tr> : null}
                </tbody>
              </table>
            </div>
          </Card>
        ) : null}
      </div>
    </div>
  )
}
