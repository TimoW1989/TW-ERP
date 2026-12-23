import { fehlertext } from '../lib/api'
import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { chargenUrl, getChargenstamm, kgText, prozentText, restText, type ChargeKurz, type Chargenstamm } from '../lib/chargen'
import { formatDate } from '../lib/datum'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { mengeText } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'

/** Chargen (MSC2/MSC3): Liste mit Masse, Rezyklatanteil und Status; neueste zuerst. */
export function ChargenlistePage({ nurAnzeigen, artikel, onOpen }: { nurAnzeigen?: boolean; artikel?: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('material.charge.aendern') && !nurAnzeigen
  const [stamm, setStamm] = useState<Chargenstamm | null>(null)
  const [stammfehler, setStammfehler] = useState<string | null>(null)
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: artikel ?? '', stufe: '', status: '' }, '-nummer')
  const { liste, aktuell, fehler: listenfehler } = useListe<Listenseite<ChargeKurz>>(chargenUrl({ ...filter, sortierung, seite }), blaettere)
  const fehler = listenfehler ?? stammfehler

  useEffect(() => {
    const ctrl = new AbortController()
    getChargenstamm(ctrl.signal).then(setStamm, (e: unknown) => { if (!ctrl.signal.aborted) setStammfehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [])

  const zeilen = liste?.zeilen ?? []
  const ziel = (c: ChargeKurz): Route => ({ page: 'charge', nummer: c.nummer, nurAnzeigen: !aendern })

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Chargen</h1>
          <p className="tw-objhead-sub">
            Herkunft, Masse und Regeneratanteil
          </p>
        </div>
        <div className="tw-objhead-actions">
          <a className="tw-btn" href={hrefFor({ page: 'verwendung' })}>Verwendungsnachweis</a>
          {darf('material.charge.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'charge-anlegen' })}>Charge anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Chargen nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="msc-suche" placeholder="Charge, Artikel, Werkstoff …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(c) => onOpen(ziel(c))} />
          <div className="tw-field">
            <label htmlFor="msc-stufe" className="tw-label">Stufe</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="msc-stufe" value={filter.stufe} onChange={(e) => setze({ stufe: e.target.value })} leer="Alle Stufen" eintraege={stamm?.stufen ?? []} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="msc-status" className="tw-label">Status</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="msc-status" value={filter.status} onChange={(e) => setze({ status: e.target.value })} leer="Alle" eintraege={[{ wert: 'Frei', text: 'Frei' }, { wert: 'Gesperrt', text: 'Gesperrt' }]} />
            </div>
          </div>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Chargen" einzahl="Charge" />
        </div>

        <section className="tw-card" aria-labelledby="msc-liste-titel">
          <h2 id="msc-liste-titel" className="tw-visually-hidden">Chargenliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="msc-liste-titel" aria-busy={!aktuell}>
            <thead>
              <tr>
                <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Charge</Sortierkopf>
                <Sortierkopf feld="artikel" sortierung={sortierung} onSortiere={sortiere}>Artikel</Sortierkopf>
                <th scope="col">Stufe</th>
                <th scope="col" className="tw-end">Menge</th>
                <Sortierkopf feld="masseKg" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Masse</Sortierkopf>
                <th scope="col" className="tw-end" title="Entstehung minus Verwendung in Folgechargen; kein Lagerbestand">Nicht verwendet</th>
                <Sortierkopf feld="rezyklatAnteilProzent" className="tw-end" sortierung={sortierung} onSortiere={sortiere}>Regenerat</Sortierkopf>
                <Sortierkopf feld="entstandenAm" sortierung={sortierung} onSortiere={sortiere}>Entstanden</Sortierkopf>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {zeilen.map((c) => (
                <tr key={c.id} className="tw-row-link" onClick={() => onOpen(ziel(c))}>
                  <td className="tw-mono">
                    <a className="tw-link" href={hrefFor(ziel(c))} onClick={(e) => e.stopPropagation()}>{c.nummer}</a>
                  </td>
                  <td className="tw-cell-wrap"><span className="tw-mono">{c.artikel}</span> · {c.artikelBezeichnung}</td>
                  <td>{c.stufeText}</td>
                  <td className="tw-end">{mengeText(c.menge)} {c.einheitAnzeige}</td>
                  <td className="tw-end">{kgText(c.masseKg)}</td>
                  <td className="tw-end">{c.nichtVerwendetKg < 0 ? <StatusBadge tone="negative">{`überbucht ${restText({ ...c, nichtVerwendetKg: -c.nichtVerwendetKg, nichtVerwendeteMenge: -c.nichtVerwendeteMenge })}`}</StatusBadge> : restText(c)}</td>
                  <td className="tw-end">{prozentText(c.rezyklatAnteilProzent)}</td>
                  <td>{formatDate(c.entstandenAm)}</td>
                  <td>{c.status === 'Gesperrt' ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Frei</StatusBadge>}</td>
                </tr>
              ))}
              {liste && zeilen.length === 0 ? (
                <KeineTreffer spalten={9} leer={liste.gesamt === 0} leerText="Noch keine Chargen. Chargen gibt es nur für chargenpflichtige Artikel." text="Keine Charge passt zur Suche." onZuruecksetzen={() => zuruecksetzen({ suche: '' })} />
              ) : null}
            </tbody>
          </table>
          <Seitenwahl liste={liste} onSeite={blaettere} />
          <p className="tw-caption tw-caption-inset">„Nicht verwendet“ = Entstehung minus Verwendung in Folgechargen, kein Lagerbestand (Entnahmen und Bestand kommen mit dem Lager).</p>
        </section>
      </div>
    </div>
  )
}
