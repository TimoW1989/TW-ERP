import { useEffect, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { KeineTreffer, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useDarf } from '../lib/berechtigungen'
import { indexText, listenbruecke, getArtikelliste, getArtikelStamm, getWerkstoffe, type Artikel, type ArtikelStamm, type Werkstoff } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { sucher } from '../lib/suche'

/** Suche (lib/suche) über Nummer, Bezeichnung, Werkstoff mit Kurznamen, Farbe und Sorte; Filter Form und Werkstoff; gesperrte optional. */
export function filterArtikel(liste: readonly Artikel[], suche: string, form: string, werkstoff: string, gesperrteAnzeigen = true): Artikel[] {
  const trifft = sucher(suche)
  return liste.filter(
    (a) =>
      (gesperrteAnzeigen || !a.gesperrt) &&
      (!form || a.form === form) &&
      (!werkstoff || a.werkstoff === werkstoff) &&
      trifft(a.nummer, a.bezeichnung, a.werkstoff, a.werkstoffBezeichnung, a.werkstoffKurzname, a.farbe, a.sorte, a.zeichnungsnummer),
  )
}

const WERKSTOFFSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Art', gedaempft: true }]

/** Artikel (MM02/MM03): Liste mit Suche und Filtern; je Artikel die wichtigste Umrechnung in die Basiseinheit. */
export function ArtikellistePage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('material.artikel.aendern')
  const werkstoffSehen = darf('material.werkstoff.sehen')
  const [liste, setListe] = useState<Artikel[] | null>(null)
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [fehler, setFehler] = useState<string | null>(null)
  const [suche, setSuche] = useState('')
  const [form, setForm] = useState('')
  const [werkstoff, setWerkstoff] = useState('')
  const [gesperrteAnzeigen, setGesperrteAnzeigen] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    const fehlt = (e: unknown) => { if (!ctrl.signal.aborted) setFehler(e instanceof Error ? e.message : String(e)) }
    getArtikelliste({}, ctrl.signal).then(setListe, fehlt)
    getArtikelStamm(ctrl.signal).then(setStamm, fehlt)
    if (werkstoffSehen) getWerkstoffe('', ctrl.signal).then(setWerkstoffe, fehlt)
    return () => ctrl.abort()
  }, [werkstoffSehen])

  const sichtbar = useMemo(() => filterArtikel(liste ?? [], suche, form, werkstoff, gesperrteAnzeigen), [liste, suche, form, werkstoff, gesperrteAnzeigen])
  const gesperrt = liste?.filter((a) => a.gesperrt).length ?? 0
  const zuruecksetzen = () => { setSuche(''); setForm(''); setWerkstoff(''); setGesperrteAnzeigen(false) }
  const ziel = (a: Artikel): Route => ({ page: 'artikel', nummer: a.nummer, nurAnzeigen: !aendern })

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Artikel</h1>
          <p className="tw-objhead-sub">
            Rohstoffe, Halbzeuge und Hilfsstoffe mit Umrechnung
          </p>
        </div>
        <div className="tw-objhead-actions">
          {werkstoffSehen ? <a className="tw-btn" href={hrefFor({ page: 'werkstoffe' })}>Werkstoffe</a> : null}
          {darf('system.mengeneinheit.sehen') ? <a className="tw-btn" href={hrefFor({ page: 'einheiten' })}>Mengeneinheiten</a> : null}
          {darf('material.artikel.anlegen') ? (
            <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => onOpen({ page: 'artikel-anlegen' })}>Artikel anlegen</button>
          ) : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Artikel nicht geladen.">{fehler}</MessageStrip> : null}
        <div className="tw-filterbar" role="search">
          <Suchfeld id="mm-suche" placeholder="Nummer, Bezeichnung, Werkstoff, Farbe …" value={suche} onChange={setSuche} treffer={sichtbar} onOeffne={(a) => onOpen(ziel(a))} />
          <div className="tw-field">
            <label htmlFor="mm-form" className="tw-label">Form</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mm-form" value={form} onChange={(e) => setForm(e.target.value)} leer="Alle Formen" eintraege={stamm?.formen.map((x) => ({ wert: x.form, text: x.bezeichnung })) ?? []} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="mm-werkstoff" className="tw-label">Werkstoff</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="mm-werkstoff" value={werkstoff} onChange={(e) => setWerkstoff(e.target.value)} filter leer="Alle Werkstoffe" keineTreffer="Kein Werkstoff gefunden."
                spalten={WERKSTOFFSPALTEN} eintraege={werkstoffe.map((w) => ({ wert: w.nummer, text: `${w.nummer} · ${w.bezeichnung}`, zellen: [w.nummer, w.bezeichnung, w.art], suche: w.kurzname ?? undefined }))} />
            </div>
          </div>
          <label className="tw-check tw-filterbar-check">
            <input type="checkbox" role="switch" checked={gesperrteAnzeigen} onChange={(e) => setGesperrteAnzeigen(e.target.checked)} />
            Gesperrte anzeigen ({gesperrt})
          </label>
          <Trefferzahl sichtbar={sichtbar.length} gesamt={liste?.length ?? null} mehrzahl="Artikeln" einzahl="Artikel" />
        </div>

        <section className="tw-card" aria-labelledby="mm-liste-titel">
          <h2 id="mm-liste-titel" className="tw-visually-hidden">Artikelliste</h2>
          <table className="tw-table tw-table-list" aria-labelledby="mm-liste-titel">
            <thead>
              <tr>
                <th scope="col" className="tw-col-key">Artikel</th>
                <th scope="col">Bezeichnung</th>
                <th scope="col">Form · Maße</th>
                <th scope="col">Werkstoff</th>
                <th scope="col">Zeichnung · Index</th>
                <th scope="col">Basis</th>
                <th scope="col">Lager</th>
                <th scope="col">Umrechnung</th>
                <th scope="col">Charge</th>
                <th scope="col">Status</th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((a) => {
                return (
                  <tr key={a.id} className="tw-row-link" onClick={() => onOpen(ziel(a))}>
                    <td className="tw-mono">
                      <a className="tw-link" href={hrefFor(ziel(a))} onClick={(e) => e.stopPropagation()}>{a.nummer}</a>
                    </td>
                    <td>{a.bezeichnung}</td>
                    <td>{a.formBezeichnung}{a.masskurz ? ` · ${a.masskurz}` : ''}</td>
                    <td>{a.werkstoff ?? '–'}</td>
                    <td>{a.zeichnungsnummer ? `${a.zeichnungsnummer} · ${indexText(a) || '–'}` : '–'}</td>
                    <td>{a.basiseinheit}</td>
                    <td>{a.lagereinheit}</td>
                    <td className="tw-cell-wrap">{listenbruecke(a, stamm?.einheiten.feste.find((e) => e.kennung === a.basiseinheit)?.anzeige ?? a.basiseinheit)}</td>
                    <td>{a.chargenpflichtig ? 'Pflicht' : <span className="tw-muted">–</span>}</td>
                    <td>{a.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Aktiv</StatusBadge>}</td>
                  </tr>
                )
              })}
              {liste && sichtbar.length === 0 ? (
                <KeineTreffer spalten={10} leer={liste.length === 0} leerText="Noch keine Artikel angelegt. Mit „Artikel anlegen“ beginnen." text="Kein Artikel passt zur Suche." onZuruecksetzen={zuruecksetzen} />
              ) : null}
            </tbody>
          </table>
        </section>
      </div>
    </div>
  )
}
