import { useEffect, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Trefferzahl } from '../components/Liste'
import { MessageStrip } from '../components/MessageStrip'
import { Richtwertpflege } from '../components/Richtwertpflege'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, getDetailStamm, getDetailTechnologien, getSchnittwerte, uebernehmeRichtwerte, updateSchnittwert, type Richtwertergebnis, type SchnittwertZeile, type Technologiebeschreibung, type Werkstoffgruppe, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber, parseNumber, zahlmeldung } from '../lib/format'
import { formularstand, useUngesichert } from '../lib/ungesichert'

type Spalte = 'vcMMin' | 'fMmU' | 'apMm' | 'fzMm' | 'zaehne' | 'aeProzent'
const SPALTEN: readonly { feld: Spalte; titel: string; stellen: number }[] = [
  { feld: 'vcMMin', titel: 'vc m/min', stellen: 0 },
  { feld: 'fMmU', titel: 'f mm', stellen: 3 },
  { feld: 'apMm', titel: 'ap mm', stellen: 2 },
  { feld: 'fzMm', titel: 'fz mm', stellen: 3 },
  { feld: 'zaehne', titel: 'z', stellen: 0 },
  { feld: 'aeProzent', titel: 'ae %', stellen: 0 },
]
/** Zahl ohne Nullen am Ende („0,3“, „200“). */
const anzeige = (n: number | null, stellen: number) => (n === null ? '' : stellen === 0 ? formatNumber(n, 0) : formatNumber(n, stellen).replace(/,?0+$/, ''))

/** Schnittwerte filtern nach Werkstoffgruppe, Schneidstoff und Technologie. */
export function filterSchnittwerte(liste: readonly SchnittwertZeile[], gruppe: string, schneidstoff: string, technologie: string): SchnittwertZeile[] {
  return liste.filter((z) => (!gruppe || z.werkstoffgruppe === gruppe) && (!schneidstoff || z.schneidstoff === schneidstoff) && (!technologie || z.technologie === technologie))
}

/**
 * Gruppen der Tabelle in der Reihenfolge des Stamms, mit Klartext („P3 – Legierter Stahl, vergütet (42CrMo4, …)“);
 * Kennungen ohne Stammeintrag (alte Daten) erscheinen am Ende nur mit Kennung.
 */
export function gruppenAuswahl(kennungen: readonly string[], stamm: readonly Werkstoffgruppe[]): { kennung: string; text: string }[] {
  const vorhanden = new Set(kennungen)
  const bekannt = stamm.filter((g) => vorhanden.has(g.kennung)).map((g) => ({ kennung: g.kennung, text: `${g.kennung} – ${g.bezeichnung} (${g.beispiele})` }))
  const rest = [...vorhanden].filter((k) => !stamm.some((g) => g.kennung === k)).sort().map((k) => ({ kennung: k, text: k }))
  return [...bekannt, ...rest]
}

/** Der Knopf ergänzt alle Tabellen; die Seite zeigt eine. Darum nennt die Meldung die Schnittwerte und den Rest getrennt. */
export function richtwertmeldung(r: Richtwertergebnis): string {
  if (r.angelegt > 0) return `${r.angelegt} Richtwerte ergänzt; eigene Werte bleiben.`
  const weitere = r.vorhanden - r.schnittwerte
  return `Alle Richtwerte sind schon vorhanden (${r.schnittwerte} Zeilen${weitere > 0 ? `, dazu ${weitere} in den weiteren Tabellen` : ''}).`
}

/**
 * Schnittwerte pflegen (KA11): Tabelle je Mandant für die Detailkalkulation. Startbestand sind Richtwerte
 * („Richtwert, firmenspezifisch anpassen“); jede geänderte Zeile wird „Firma“. Enter sichert die Zeile, Esc verwirft.
 * Bringt eine Technologie eigene Richtwerttabellen mit, stehen sie über „Tabelle“ zur Wahl (Richtwertpflege).
 */
export function SchnittwertePage() {
  // Ohne schnittwerte.aendern nur Anzeige.
  const aendern = useDarf()('kalkulation.schnittwerte.aendern')
  const [liste, setListe] = useState<SchnittwertZeile[] | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<{ ok: boolean; text: string } | null>(null)
  const [gruppe, setGruppe] = useState('P2')
  const [werkstoffe, setWerkstoffe] = useState<Werkstoffgruppe[]>([])
  const [schneidstoff, setSchneidstoff] = useState('HM')
  const [technologie, setTechnologie] = useState('')
  const [bearbeiten, setBearbeiten] = useState<{ id: string; werte: Record<Spalte, string>; hinweis: string } | null>(null)
  /** Stand der Zeile beim Öffnen: nur Abweichungen davon sind ungesicherte Änderungen. */
  const [geoeffnet, setGeoeffnet] = useState('')
  useUngesichert(bearbeiten !== null && formularstand(bearbeiten) !== geoeffnet)
  const [neuLaden, setNeuLaden] = useState(0)
  const [beschreibungen, setBeschreibungen] = useState<Technologiebeschreibung[]>([])
  /** Gewählte Tabelle „<Technologie>/<Tabelle>“; leer = Schnittwerte der Zerspanung. */
  const [tabelle, setTabelle] = useState('')

  useEffect(() => {
    const ctrl = new AbortController()
    getSchnittwerte(ctrl.signal).then((l) => { setListe(l); setFehler(null) }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [neuLaden])

  useEffect(() => {
    const ctrl = new AbortController()
    getDetailStamm(ctrl.signal).then((s) => setWerkstoffe(s.werkstoffgruppen), () => setWerkstoffe([]))
    getDetailTechnologien(ctrl.signal).then(setBeschreibungen, () => undefined)
    return () => ctrl.abort()
  }, [])

  const gruppen = useMemo(() => gruppenAuswahl((liste ?? []).map((z) => z.werkstoffgruppe), werkstoffe), [liste, werkstoffe])
  const technologien = useMemo(() => [...new Set((liste ?? []).map((z) => z.technologie))], [liste])
  const sichtbar = useMemo(() => filterSchnittwerte(liste ?? [], gruppe, schneidstoff, technologie), [liste, gruppe, schneidstoff, technologie])
  const tabellen = beschreibungen.flatMap((t) => t.tabellen.map((x) => ({ schluessel: `${t.kennung}/${x.kennung}`, technologie: t, tabelle: x })))
  const eigene = tabellen.find((t) => t.schluessel === tabelle)
  const firma = (liste ?? []).filter((z) => z.herkunft !== 'Richtwert').length

  const starte = (z: SchnittwertZeile) => {
    const zeile = { id: z.id, hinweis: z.herkunft === 'Richtwert' ? '' : (z.hinweis ?? ''), werte: Object.fromEntries(SPALTEN.map((s) => [s.feld, anzeige(z[s.feld], s.stellen === 0 ? 1 : s.stellen)])) as Record<Spalte, string> }
    setGeoeffnet(formularstand(zeile))
    setBearbeiten(zeile)
  }

  const sichere = async (z: SchnittwertZeile) => {
    if (!bearbeiten) return
    const zahl = (t: string) => (t.trim() ? parseNumber(t) : null)
    const werte = Object.fromEntries(SPALTEN.map((s) => [s.feld, zahl(bearbeiten.werte[s.feld])])) as Record<Spalte, number | null>
    if (Object.values(werte).some((v) => v !== null && Number.isNaN(v))) {
      setMeldung({ ok: false, text: zahlmeldung(Object.values(bearbeiten.werte).find((t) => t.trim() && Number.isNaN(parseNumber(t))), 'Nur Zahlen eintragen, z. B. 0,25.') })
      return
    }
    try {
      const neu = await updateSchnittwert(z.id, { ...werte, hinweis: bearbeiten.hinweis.trim() || null, version: z.version })
      setListe((l) => (l ?? []).map((x) => (x.id === neu.id ? neu : x)))
      setBearbeiten(null)
      setMeldung({ ok: true, text: `${z.werkstoffgruppe}/${z.schneidstoff} ${z.bearbeitungBezeichnung}: eigener Wert gesichert (Herkunft Firma).` })
    } catch (e) {
      setMeldung({ ok: false, text: e instanceof ApiError && e.status === 409 ? 'Die Zeile wurde inzwischen geändert. Liste neu laden.' : fehlertext(e) })
    }
  }

  const richtwerte = async () => {
    try {
      const r = await uebernehmeRichtwerte()
      setMeldung({ ok: true, text: richtwertmeldung(r) })
      setNeuLaden((n) => n + 1)
    } catch (e) {
      setMeldung({ ok: false, text: fehlertext(e) })
    }
  }

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Schnittwerte</h1>
          <p className="tw-objhead-sub">
            Grundlage der Detailkalkulation; {liste ? `${firma} von ${liste.length} Zeilen mit eigenen Werten` : 'wird geladen …'}
          </p>
        </div>
        <div className="tw-objhead-actions">
          {aendern ? <button type="button" className="tw-btn" onClick={() => void richtwerte()}>Fehlende Richtwerte ergänzen</button> : null}
        </div>
      </header>

      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Schnittwerte nicht geladen.">{fehler}</MessageStrip> : null}
        <MessageStrip tone="information" title="Richtwerte sind Startwerte.">
          Sie sind aus allgemeinen Basiswerten je Werkstoffgruppe abgeleitet und firmenspezifisch anzupassen: eigene Maschinen, Spannung und Werkzeuge bestimmen die erreichbaren Werte. Geänderte Zeilen sind als „Firma“ gekennzeichnet.
        </MessageStrip>
        {meldung ? <MessageStrip tone={meldung.ok ? 'positive' : 'negative'} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}

        {tabellen.length > 0 ? (
          <div className="tw-filterbar">
            <div className="tw-field">
              <label htmlFor="sw-tabelle" className="tw-label">Tabelle</label>
              <div className="tw-control tw-control-select">
                <Auswahlliste id="sw-tabelle" leer="Zerspanung: Schnittwerte" value={tabelle} onChange={(e) => setTabelle(e.target.value)} eintraege={tabellen.map((t) => ({ wert: t.schluessel, text: `${t.technologie.bezeichnung}: ${t.tabelle.bezeichnung}` }))} />
              </div>
            </div>
          </div>
        ) : null}
        {eigene ? <Richtwertpflege key={eigene.schluessel} technologie={eigene.technologie.kennung} tabelle={eigene.tabelle} aendern={aendern} stand={neuLaden} /> : <>
        <div className="tw-filterbar" role="search">
          <div className="tw-field">
            <label htmlFor="sw-gruppe" className="tw-label">Werkstoffgruppe</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="sw-gruppe" wirktSofort filter leer="alle" keineTreffer="Keine Gruppe gefunden." value={gruppe} onChange={(e) => setGruppe(e.target.value)} eintraege={gruppen.map((g) => ({ wert: g.kennung, text: g.text }))} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="sw-ss" className="tw-label">Schneidstoff</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="sw-ss" leer="alle" value={schneidstoff} onChange={(e) => setSchneidstoff(e.target.value)} eintraege={[{ wert: 'HM', text: 'HM' }, { wert: 'HSS', text: 'HSS' }]} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="sw-tech" className="tw-label">Technologie</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="sw-tech" leer="alle" value={technologie} onChange={(e) => setTechnologie(e.target.value)} eintraege={technologien.map((t) => ({ wert: t, text: t }))} />
            </div>
          </div>
          <Trefferzahl sichtbar={sichtbar.length} gesamt={liste?.length ?? null} mehrzahl="Zeilen" einzahl="Zeile" />
        </div>

        <section className="tw-card" aria-labelledby="sw-titel">
          <h2 id="sw-titel" className="tw-visually-hidden">Schnittwerttabelle</h2>
          <table className="tw-table tw-table-form" aria-labelledby="sw-titel">
            <thead>
              <tr>
                <th scope="col">Gruppe</th>
                <th scope="col">Schneidstoff</th>
                <th scope="col">Bearbeitung</th>
                {SPALTEN.map((s) => <th key={s.feld} scope="col" className="tw-end">{s.titel}</th>)}
                <th scope="col">Herkunft</th>
                <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
              </tr>
            </thead>
            <tbody>
              {sichtbar.map((z) => {
                const b = bearbeiten?.id === z.id ? bearbeiten : null
                const bez = `${z.werkstoffgruppe}/${z.schneidstoff} ${z.bearbeitungBezeichnung}`
                return (
                  <tr key={z.id}
                    onKeyDown={(e) => {
                      if (!b) return
                      if (e.key === 'Enter') { e.preventDefault(); void sichere(z) }
                      if (e.key === 'Escape') { e.preventDefault(); setBearbeiten(null) }
                    }}>
                    <td className="tw-mono">{z.werkstoffgruppe}</td>
                    <td className="tw-mono">{z.schneidstoff}</td>
                    <td>{z.bearbeitungBezeichnung}</td>
                    {SPALTEN.map((s) => (
                      <td key={s.feld} className="tw-end">
                        {b ? (
                          <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`${s.titel} ${bez}`} value={b.werte[s.feld]}
                            onChange={(e) => setBearbeiten({ ...b, werte: { ...b.werte, [s.feld]: e.target.value } })} />
                        ) : anzeige(z[s.feld], s.stellen === 0 ? 1 : s.stellen)}
                      </td>
                    ))}
                    <td>
                      {b ? (
                        <input className="tw-input-cell" aria-label={`Hinweis ${bez}`} placeholder="Hinweis, z. B. Quelle" maxLength={200} value={b.hinweis} onChange={(e) => setBearbeiten({ ...b, hinweis: e.target.value })} />
                      ) : (
                        <span title={z.hinweis ?? undefined}>
                          <StatusBadge tone={z.herkunft === 'Richtwert' ? 'warning' : 'positive'}>{z.herkunft}</StatusBadge>
                        </span>
                      )}
                    </td>
                    <td>
                      {b ? (
                        <>
                          <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => void sichere(z)}>Sichern</button>{' '}
                          <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setBearbeiten(null)}>Abbrechen</button>
                        </>
                      ) : aendern ? (
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${bez} ändern`} onClick={() => starte(z)}>Ändern</button>
                      ) : null}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </section>
        </>}
      </div>
    </div>
  )
}
