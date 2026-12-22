import { useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { KeineTreffer, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { getArtikelvorlagen, getWerkstoffe, INDEXSTATUS, type Artikelvorlage, type Werkstoff } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import {
  archiviereVorartikel,
  befundText,
  createVorartikel,
  getVorartikel,
  leeresVorartikelformular,
  naechsterVorartikel,
  nehmeArtikelWiederAuf,
  updateArchivfrist,
  vorartikelEingabe,
  type VorartikelFormular,
  type Vorartikelansicht,
  type Vorartikelliste,
  type Vorartikelzeile,
} from '../lib/vorartikel'

interface Meldung { tone: Tone; title: string; text: string; artikel?: string }
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))
const WERKSTOFFSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Art', gedaempft: true }]

/** Vorartikel (MM05): Teile aus Anfragen erfassen, Arbeitsliste zur Freigabe, Archivvorschläge gesammelt bestätigen. */
export function VorartikelPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const archivieren = darf('material.artikel.archivieren')
  const [liste, setListe] = useState<Vorartikelliste | null>(null)
  const [ansicht, setAnsicht] = useState<Vorartikelansicht>('Offen')
  const [suche, setSuche] = useState('')
  const [stand, setStand] = useState(0)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [erfassen, setErfassen] = useState(false)
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [arbeitet, setArbeitet] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      getVorartikel(suche, ansicht, ctrl.signal).then(setListe, (e: unknown) => {
        if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Vorartikel nicht geladen.', text: text(e) })
      })
    }, suche ? 200 : 0)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [suche, ansicht, stand])

  const zeilen = liste?.zeilen ?? []
  const wechsle = (a: Vorartikelansicht) => { setListe(null); setAnsicht(a); setGewaehlt(new Set()) }
  // Wer freigeben darf, kommt in die Führung und dort zum ersten fehlenden Schritt; alle anderen in den Artikel.
  const oeffne = (z: Vorartikelzeile): Route => (darf('material.artikel.freigeben') && ansicht !== 'Archiviert' ? { page: 'vorartikel-freigeben', nummer: z.nummer } : { page: 'artikel', nummer: z.nummer, nurAnzeigen: !darf('material.artikel.aendern') })
  const auswahl = zeilen.filter((z) => gewaehlt.has(z.id))

  const ausfuehren = async (aktion: () => Promise<Meldung>) => {
    setArbeitet(true)
    try {
      setMeldung(await aktion())
      setGewaehlt(new Set())
      setStand((s) => s + 1)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: text(e) })
    } finally {
      setArbeitet(false)
    }
  }
  const archiviere = async () => {
    const n = auswahl.length
    if (!(await bestaetige({
      titel: n === 1 ? 'Einen Vorartikel archivieren?' : `${n} Vorartikel archivieren?`,
      text: 'Gelöscht wird nichts. Kommt die Zeichnung wieder, wird der Artikel gefunden und ist wieder Vorartikel.', aktion: 'Archivieren',
    }))) return
    void ausfuehren(async () => {
      const r = await archiviereVorartikel(auswahl)
      return { tone: r.uebersprungen.length ? 'warning' : 'positive', title: `${r.archiviert.length} archiviert.`, text: r.uebersprungen.length ? `Nicht archiviert: ${r.uebersprungen.join(' ')}` : r.archiviert.join(', ') }
    })
  }
  const nehmeAuf = (z: Vorartikelzeile) => void ausfuehren(async () => {
    const a = await nehmeArtikelWiederAuf(z.id, z.version)
    return { tone: 'positive', title: `Artikel ${a.nummer} wieder aufgenommen.`, text: 'Er steht wieder unter den offenen Vorartikeln.', artikel: a.nummer }
  })

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'Insert' && !erfassen) {
      e.preventDefault()
      setErfassen(true)
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const waehlbar = archivieren && ansicht === 'Archivvorschlag'
  const spalten = 9 + (waehlbar ? 1 : 0) + (archivieren && ansicht === 'Archiviert' ? 1 : 0)
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Vorartikel</h1>
          <p className="tw-objhead-sub">Zeichnungsteile aus Anfragen; zum Auftrag ergänzt und gibt sie die Arbeitsvorbereitung frei</p>
        </div>
        <div className="tw-objhead-actions">
          {erfassen ? null : <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => setErfassen(true)}>Vorartikel erfassen <span className="tw-btn-key" aria-hidden="true">Einfg</span></button>}
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? (
          <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
            actions={meldung.artikel ? <a className="tw-btn" href={hrefFor({ page: 'artikel', nummer: meldung.artikel })}>Artikel öffnen</a> : undefined}>
            {meldung.text}
          </MessageStrip>
        ) : null}
        {erfassen ? <Erfassen kunden={[...new Set(zeilen.flatMap((z) => (z.kunde ? [z.kunde] : [])))]} onSchliessen={() => setErfassen(false)}
          onMeldung={(m) => { setMeldung(m); if (m.artikel) { if (ansicht !== 'Offen') wechsle('Offen'); setStand((s) => s + 1) } }} /> : null}

        <div className="tw-filterbar" role="search">
          <Suchfeld id="va-suche" placeholder="Kunde, Zeichnung, Nummer, Bezeichnung …" value={suche} onChange={setSuche} treffer={zeilen} onOeffne={(z) => onOpen(oeffne(z))} />
          <div className="tw-field">
            <label htmlFor="va-ansicht" className="tw-label">Ansicht</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="va-ansicht" value={ansicht} onChange={(e) => wechsle(e.target.value as Vorartikelansicht)} eintraege={[
                { wert: 'Offen', text: `Offen${liste ? ` (${liste.offen})` : ''}` },
                { wert: 'Archivvorschlag', text: `Archiv: Vorschläge${liste ? ` (${liste.archivvorschlag})` : ''}` },
                { wert: 'Archiviert', text: `Archiviert${liste ? ` (${liste.archiviert})` : ''}` },
              ]} />
            </div>
          </div>
          {waehlbar && liste ? <Archivfrist key={liste.einstellungVersion} monate={liste.archivfristMonate} onSichern={(monate) => void ausfuehren(async () => {
            await updateArchivfrist(monate, liste.einstellungVersion)
            return { tone: 'positive', title: 'Frist gesichert.', text: `Vorgeschlagen wird, was ${monate} Monate weder angefragt noch geändert wurde.` }
          })} /> : null}
          {waehlbar ? <button type="button" className="tw-btn" disabled={arbeitet || auswahl.length === 0} onClick={() => void archiviere()}>{auswahl.length ? `${auswahl.length} archivieren` : 'Archivieren'}</button> : null}
          <Trefferzahl sichtbar={zeilen.length} gesamt={liste?.gesamt ?? null} mehrzahl="Vorartikeln" einzahl="Vorartikel" zusatz={liste && liste.gesamt > zeilen.length ? 'Suche eingrenzen, um die übrigen zu sehen' : undefined} />
        </div>
        {ansicht === 'Archivvorschlag' && liste ? (
          <p className="tw-caption">{`Seit ${liste.archivfristMonate} Monaten weder angefragt noch geändert und in keinem offenen Vorgang. Archiviert wird nur, was Sie hier bestätigen.`}</p>
        ) : null}

        <section className="tw-card" aria-labelledby="va-liste-titel">
          <h2 id="va-liste-titel" className="tw-visually-hidden">Vorartikelliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="va-liste-titel">
              <thead>
                <tr>
                  {waehlbar ? (
                    <th scope="col">
                      <input type="checkbox" aria-label="Alle auswählen" checked={zeilen.length > 0 && auswahl.length === zeilen.length} onChange={(e) => setGewaehlt(new Set(e.target.checked ? zeilen.map((z) => z.id) : []))} />
                    </th>
                  ) : null}
                  <th scope="col" className="tw-col-key">Artikel</th>
                  <th scope="col">Kunde</th>
                  <th scope="col">Zeichnung</th>
                  <th scope="col">Index</th>
                  <th scope="col">Bezeichnung</th>
                  <th scope="col">Verfahren</th>
                  <th scope="col">Werkstoff</th>
                  <th scope="col">Zuletzt</th>
                  <th scope="col">Zur Freigabe fehlt</th>
                  {archivieren && ansicht === 'Archiviert' ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
                </tr>
              </thead>
              <tbody>
                {zeilen.map((z) => (
                  <tr key={z.id} className="tw-row-link" onClick={() => onOpen(oeffne(z))}>
                    {waehlbar ? (
                      <td onClick={(e) => e.stopPropagation()}>
                        <input type="checkbox" aria-label={`Artikel ${z.nummer} auswählen`} checked={gewaehlt.has(z.id)} onChange={(e) => {
                          const neu = new Set(gewaehlt)
                          if (e.target.checked) neu.add(z.id)
                          else neu.delete(z.id)
                          setGewaehlt(neu)
                        }} />
                      </td>
                    ) : null}
                    <td className="tw-mono"><a className="tw-link" href={hrefFor(oeffne(z))} onClick={(e) => e.stopPropagation()}>{z.nummer}</a></td>
                    <td className="tw-cell-wrap">{z.kunde ?? '–'}</td>
                    <td className="tw-mono">{z.zeichnungsnummer ?? '–'}</td>
                    <td>{z.index ? <><span className="tw-mono">{z.index}</span>{z.indexstatus ? <span className="tw-muted">{` ${INDEXSTATUS[z.indexstatus]}`}</span> : null}{z.weitereIndizes ? <span className="tw-muted">{` (+${z.weitereIndizes})`}</span> : null}</> : '–'}</td>
                    <td className="tw-cell-wrap">{z.bezeichnung}</td>
                    <td>{z.vorlageBezeichnung ?? '–'}</td>
                    <td>{z.werkstoff ?? '–'}</td>
                    <td>{formatTag(z.zuletztAm)}</td>
                    <td className="tw-cell-wrap">
                      {ansicht === 'Archiviert' ? <StatusBadge tone="neutral">archiviert</StatusBadge>
                        : z.fehlend.length === 0 ? <StatusBadge tone="positive">freigebbar</StatusBadge> : z.fehlend.join(', ')}
                    </td>
                    {archivieren && ansicht === 'Archiviert' ? (
                      <td className="tw-end" onClick={(e) => e.stopPropagation()}>
                        <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`Artikel ${z.nummer} wieder aufnehmen`} onClick={() => nehmeAuf(z)}>Wieder aufnehmen</button>
                      </td>
                    ) : null}
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={spalten} leer={!suche.trim()} leerText={ansicht === 'Offen' ? 'Keine offenen Vorartikel. Mit „Vorartikel erfassen“ beginnen.' : ansicht === 'Archivvorschlag' ? 'Nichts vorzuschlagen.' : 'Das Archiv ist leer.'}
                    text="Kein Vorartikel passt zur Suche." onZuruecksetzen={() => setSuche('')} />
                ) : null}
              </tbody>
            </table>
          </div>
        </section>
      </div>
    </div>
  )
}

/** Frist des Archivvorschlags je Mandant. */
function Archivfrist({ monate, onSichern }: { monate: number; onSichern: (monate: number) => void }) {
  const [wert, setWert] = useState(String(monate))
  const zahl = /^\d{1,3}$/.test(wert.trim()) ? Number(wert) : null
  return (
    <form className="tw-form-row" aria-label="Archivfrist" onSubmit={(e) => { e.preventDefault(); if (zahl !== null) onSichern(zahl) }}>
      <Field id="va-frist" label="Frist" unit="Monate" number short>
        <input id="va-frist" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={wert} onChange={(e) => setWert(e.target.value)} />
      </Field>
      <button type="submit" className="tw-btn" disabled={zahl === null || zahl === monate}>Frist sichern</button>
    </form>
  )
}

/** Ein Teil einer Anfrage erfassen; nach dem Anlegen bleiben Kunde und Verfahren für das nächste Teil stehen. */
function Erfassen({ kunden, onSchliessen, onMeldung }: { kunden: string[]; onSchliessen: () => void; onMeldung: (m: Meldung) => void }) {
  const werkstoffSehen = useDarf()('material.werkstoff.sehen')
  const [vorlagen, setVorlagen] = useState<Artikelvorlage[]>([])
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const { form, setForm, laden, geaendert } = useFormular<VorartikelFormular>(leeresVorartikelformular)
  useUngesichert(geaendert)
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [sichert, setSichert] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getArtikelvorlagen(ctrl.signal).then((v) => setVorlagen(v.vorlagen.filter((x) => x.vorartikel)), () => undefined)
    if (werkstoffSehen) getWerkstoffe('', ctrl.signal).then((l) => setWerkstoffe(l.filter((w) => !w.gesperrt)), () => undefined)
    document.getElementById('ve-kunde')?.focus()
    return () => ctrl.abort()
  }, [werkstoffSehen])

  const verfahren = useMemo(() => vorlagen.map((v) => ({ wert: v.kennung, text: v.bezeichnung })), [vorlagen])
  const setze = (feld: keyof VorartikelFormular) => (e: { target: { value: string } }) => {
    setForm((f) => ({ ...f, [feld]: e.target.value }))
    if (fehler[feld]) setFehler((alt) => Object.fromEntries(Object.entries(alt).filter(([k]) => k !== feld)))
  }
  const anlegen = async () => {
    if (sichert) return
    setSichert(true)
    try {
      const r = await createVorartikel(vorartikelEingabe(form))
      const b = befundText(r)
      setFehler({})
      laden(naechsterVorartikel(form))
      onMeldung({ ...b, artikel: r.artikel })
      document.getElementById('ve-zeichnungsnummer')?.focus()
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      onMeldung({ tone: 'negative', title: 'Nicht angelegt.', text: text(e) })
    } finally {
      setSichert(false)
    }
  }
  const schliesse = async () => {
    if (geaendert && !(await bestaetige({ titel: 'Eingaben verwerfen?', text: 'Das Teil ist noch nicht angelegt.', aktion: 'Verwerfen' }))) return
    onSchliessen()
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void anlegen()
    } else if (e.key === 'Escape' && !e.defaultPrevented) {
      e.preventDefault()
      void schliesse()
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])
  const feld = (name: keyof VorartikelFormular, hint?: string) => ({ id: `ve-${name}`, value: form[name], onChange: setze(name), ...fieldAria(`ve-${name}`, fehler[name], hint) })

  return (
    <Card title="Vorartikel erfassen" id="card-va-neu">
      <form className="tw-form-grid tw-form-grid-4" aria-label="Vorartikel erfassen" onSubmit={(e) => { e.preventDefault(); void anlegen() }}>
        <Field id="ve-kunde" label="Kunde" required error={fehler.kunde} hint="Gleicher Kunde und gleiche Zeichnung ergeben denselben Artikel">
          <Auswahlliste {...feld('kunde', 'hint')} freitext maxLength={80} aria-required="true" keineTreffer="Neuer Kunde." eintraege={kunden.map((k) => ({ wert: k, text: k }))} />
        </Field>
        <Field id="ve-zeichnungsnummer" label="Zeichnungsnummer" required error={fehler.zeichnungsnummer}>
          <input className="tw-input tw-mono" maxLength={40} autoComplete="off" aria-required="true" {...feld('zeichnungsnummer')} />
        </Field>
        <Field id="ve-index" label="Index" required error={fehler.index} hint="z. B. A oder 02">
          <input className="tw-input tw-mono" maxLength={10} autoComplete="off" aria-required="true" {...feld('index', 'hint')} />
        </Field>
        <Field id="ve-vorlage" label="Verfahren" required error={fehler.vorlage} hint="Bis zur Freigabe änderbar">
          <Auswahlliste {...feld('vorlage', 'hint')} aria-required="true" placeholder="Wählen …" eintraege={verfahren} />
        </Field>
        <div className="tw-field-span-2">
          <Field id="ve-bezeichnung" label="Bezeichnung" required error={fehler.bezeichnung}>
            <input className="tw-input" maxLength={120} autoComplete="off" aria-required="true" {...feld('bezeichnung')} />
          </Field>
        </div>
        <Field id="ve-werkstoff" label="Werkstoff" error={fehler.werkstoff} hint="Falls schon bekannt">
          <Auswahlliste {...feld('werkstoff', 'hint')} className="tw-auswahl-mono" freitext maxLength={100} keineTreffer="Kein Werkstoff gefunden." spalten={WERKSTOFFSPALTEN}
            eintraege={werkstoffe.map((w) => ({ wert: w.nummer, text: w.nummer, zellen: [w.nummer, w.bezeichnung, w.art], suche: w.kurzname ?? undefined }))} />
        </Field>
        <Field id="ve-kundenSachnummer" label="Kunden-Sachnummer" error={fehler.kundenSachnummer}>
          <input className="tw-input tw-mono" maxLength={40} autoComplete="off" {...feld('kundenSachnummer')} />
        </Field>
        <div className="tw-form-row">
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>Anlegen <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
          <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void schliesse()}>Schließen <span className="tw-btn-key" aria-hidden="true">Esc</span></button>
        </div>
      </form>
    </Card>
  )
}
