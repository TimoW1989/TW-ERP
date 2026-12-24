import { fehlertext } from '../lib/api'
import { useEffect, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber } from '../lib/format'
import { useListe, useListenzustand } from '../lib/listen'
import { artikelUrl, indexText, listenbruecke, getArtikelStamm, getArtikelvorlagen, getWerkstoffe, type Artikel, type Artikelart, type Artikelauswahl, type Artikelliste, type ArtikelStamm, type Werkstoff } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'

const AUSWAHL: readonly { wert: Artikelauswahl; text: string }[] = [
  { wert: 'Freigegeben', text: 'Freigegebene' },
  { wert: 'MitVorartikeln', text: 'Mit Vorartikeln' },
  { wert: 'Vorartikel', text: 'Nur Vorartikel' },
  { wert: 'Archiviert', text: 'Archivierte' },
]
const WERKSTOFFSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Art', gedaempft: true }]

/** Artikel (MM02/MM03): Liste mit Suche und Filtern; je Artikel die wichtigste Umrechnung in die Basiseinheit. */
export function ArtikellistePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('material.artikel.aendern')
  const werkstoffSehen = darf('material.werkstoff.sehen')
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [stammfehler, setStammfehler] = useState<string | null>(null)
  const [arten, setArten] = useState<Artikelart[]>([])
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', art: '', form: '', werkstoff: '', auswahl: 'Freigegeben', gesperrte: '' }, 'nummer')
  // Ohne eigene Sortierung ordnet der Server nach Nummer und stellt bei einem Maß in der Suche genau dieses Maß nach vorn.
  const { liste, aktuell, fehler: listenfehler } = useListe<Artikelliste>(artikelUrl({
    suche: filter.suche, art: filter.art, form: filter.form, werkstoff: filter.werkstoff, auswahl: filter.auswahl as Artikelauswahl, gesperrt: filter.gesperrte ? undefined : false, sortierung: sortierung === 'nummer' ? undefined : sortierung, seite,
  }), blaettere)
  const fehler = listenfehler ?? stammfehler

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setStammfehler(fehlertext(e)) }
    getArtikelStamm(ctrl.signal).then(setStamm, fehlt)
    getArtikelvorlagen(ctrl.signal).then((v) => setArten(v.arten), fehlt)
    if (werkstoffSehen) getWerkstoffe('', ctrl.signal).then(setWerkstoffe, fehlt)
    return () => ctrl.abort()
  }, [werkstoffSehen])

  const zeilen = liste?.zeilen ?? []
  const vorartikel = liste?.vorartikel ?? 0
  const alleZeigen = () => zuruecksetzen({ auswahl: filter.auswahl })
  const ziel = (a: Artikel): Route => ({ page: 'artikel', nummer: a.nummer, nurAnzeigen: !aendern })

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Artikel</h1>
          <p className="tw-objhead-sub">
            Rohstoffe, Halbzeuge, Zuschnitte, Teile und Leistungen mit Umrechnung
          </p>
        </div>
        <div className="tw-objhead-actions">
          {werkstoffSehen ? <a className="tw-btn" href={hrefFor({ page: 'werkstoffe' })}>Werkstoffe</a> : null}
          {darf('system.mengeneinheit.sehen') ? <a className="tw-btn" href={hrefFor({ page: 'einheiten' })}>Mengeneinheiten</a> : null}
          {darf('material.artikel.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'artikel-anlegen', vorlage: filter.art || undefined })}>Artikel anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Artikel nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="mm-suche" placeholder="Nummer, Bezeichnung, Werkstoff, Farbe …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(a) => onOpen(ziel(a))} />
          <div className="tw-field">
            <label htmlFor="mm-artfilter" className="tw-label">Artikelart</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mm-artfilter" value={filter.art} onChange={(e) => setze({ art: e.target.value })} leer="Alle Arten" eintraege={arten.map((x) => ({ wert: x.art, text: `${x.ziffer} ${x.bezeichnung}` }))} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="mm-form" className="tw-label">Form</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mm-form" value={filter.form} onChange={(e) => setze({ form: e.target.value })} leer="Alle Formen" eintraege={stamm?.formen.map((x) => ({ wert: x.form, text: x.bezeichnung })) ?? []} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="mm-werkstoff" className="tw-label">Werkstoff</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mm-werkstoff" wirktSofort value={filter.werkstoff} onChange={(e) => setze({ werkstoff: e.target.value })} filter leer="Alle Werkstoffe" keineTreffer="Kein Werkstoff gefunden."
                spalten={WERKSTOFFSPALTEN} eintraege={werkstoffe.map((w) => ({ wert: w.nummer, text: `${w.nummer} · ${w.bezeichnung}`, zellen: [w.nummer, w.bezeichnung, w.art], suche: w.kurzname ?? undefined }))} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="mm-auswahl" className="tw-label">Status</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mm-auswahl" value={filter.auswahl} onChange={(e) => setze({ auswahl: e.target.value })} eintraege={AUSWAHL} />
            </div>
          </div>
          <label className="tw-check tw-filterbar-check">
            <input type="checkbox" role="switch" checked={filter.gesperrte !== ''} onChange={(e) => setze({ gesperrte: e.target.checked ? 'ja' : '' })} />
            Gesperrte anzeigen ({formatNumber(liste?.gesperrt ?? 0, 0)})
          </label>
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Artikeln" einzahl="Artikel" zusatz={vorartikel ? `davon ${formatNumber(vorartikel, 0)} Vorartikel` : undefined} />
        </div>

        <section className="tw-card" aria-labelledby="mm-liste-titel">
          <h2 id="mm-liste-titel" className="tw-visually-hidden">Artikelliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-list" aria-labelledby="mm-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Artikel</Sortierkopf>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Bezeichnung</Sortierkopf>
                  <th scope="col">Art · Vorlage</th>
                  <th scope="col">Maße</th>
                  <th scope="col">Werkstoff</th>
                  <Sortierkopf feld="zeichnungsnummer" sortierung={sortierung} onSortiere={sortiere}>Zeichnung · Index</Sortierkopf>
                  <th scope="col">Lager</th>
                  <th scope="col">Umrechnung</th>
                  <th scope="col">Charge</th>
                  <th scope="col">Status</th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => {
                  return (
                    <tr key={a.id} className="tw-row-link" onClick={() => onOpen(ziel(a))}>
                      <td className="tw-mono">
                        <a className="tw-link" href={hrefFor(ziel(a))} onClick={(e) => e.stopPropagation()}>{a.nummer}</a>
                      </td>
                      <td className="tw-cell-wrap">{a.bezeichnung}</td>
                      <td>{a.ziffer} · {a.vorlageBezeichnung ?? a.formBezeichnung}</td>
                      <td>{a.masskurz || '–'}</td>
                      <td>{a.werkstoff ?? '–'}</td>
                      <td>{a.zeichnungsnummer ? `${a.zeichnungsnummer} · ${indexText(a) || '–'}` : '–'}</td>
                      <td>{a.lagergefuehrt ? a.lagereinheit : '–'}</td>
                      <td>{listenbruecke(a, stamm?.einheiten.feste.find((e) => e.kennung === a.basiseinheit)?.anzeige ?? a.basiseinheit)}</td>
                      <td>{a.chargenpflichtig ? 'Pflicht' : <span className="tw-muted">–</span>}</td>
                      <td>
                        {a.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge>
                          : a.status === 'Freigegeben' ? <StatusBadge tone="positive">Aktiv</StatusBadge>
                            : <StatusBadge tone={a.status === 'Vorartikel' ? 'information' : 'neutral'}>{a.status}</StatusBadge>}
                      </td>
                    </tr>
                  )
                })}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={10} leer={liste.gesamt === 0} leerText="Noch keine Artikel angelegt. Mit „Artikel anlegen“ beginnen." text="Kein Artikel passt zur Suche." onZuruecksetzen={alleZeigen} />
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
