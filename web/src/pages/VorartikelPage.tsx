import { zahlmeldung } from '../lib/format'
import { useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import { Anfrageabgleich } from '../components/artikel/Anfrageabgleich'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dateiannahme } from '../components/dokumente/Dateiannahme'
import { Zeichnungsblatt } from '../components/dokumente/Zeichnungsblatt'
import { Field, fieldAria } from '../components/Field'
import { Kundenname } from '../components/partner/Kundenname'
import { Partnermarke } from '../components/partner/Partnermarke'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { bekanntText, getBekannte, type BekannteKalkulation } from '../lib/anfragen'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import { bilanzText, getDokumentstamm, groesseText, indexbezug, legeAlle, vorpruefung, type Dokumentstamm } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import { useListe, useListenzustand } from '../lib/listen'
import { auftragsbezug, bestelltText, formularAus, freigabeUrl, ladeBezug, ordneNeuenZu, type Auftragsbezug } from '../lib/artikelZumAuftrag'
import { getArtikelvorlagen, getWerkstoffe, indexAktion, INDEXSTATUS, type Artikelvorlage, type Werkstoff } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { useZeichnungslauf } from '../lib/zeichnungslauf'
import { angebote, bestaetigt, istStep, istZeichnungsdatei, lageAus, naechstesAngebot, stelleZu, uebernimmDatei, type Zeichnungsdatei, type Zeilenlage } from '../lib/zeichnungen'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { hatUngesichertes, useFormular, useUngesichert } from '../lib/ungesichert'
import {
  archiviereVorartikel,
  befundText,
  createVorartikel,
  gewichtAus,
  getAehnliche,
  getBekannteZeichnung,
  istIndexOffen,
  leeresVorartikelformular,
  naechsterVorartikel,
  nehmeArtikelWiederAuf,
  reicheIndexAmArtikelNach,
  updateArchivfrist,
  updateVorartikel,
  vorartikelBerichtigung,
  vorartikelEingabe,
  vorartikelformularAus,
  vorartikelUrl,
  type AehnlicherArtikel,
  type BekannteZeichnung,
  type VorartikelAntwort,
  type VorartikelFormular,
  type Vorartikelansicht,
  type Vorartikelliste,
  type Vorartikelzeile,
} from '../lib/vorartikel'

interface Meldung { tone: Tone; title: string; text: string; artikel?: string; antwort?: VorartikelAntwort; /** Letzte Kalkulation des erfassten Teils. */ bekannt?: BekannteKalkulation; /** Angelegt für diese Auftragsposition. */ bezug?: Auftragsbezug }
const WERKSTOFFSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Art', gedaempft: true }]

/**
 * Vorartikel (MM05): Teile aus Anfragen erfassen und berichtigen, Arbeitsliste zur Freigabe, neue Indizes freigegebener Artikel,
 * Archivvorschläge gesammelt bestätigen.
 */
export function VorartikelPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const archivieren = darf('material.artikel.archivieren')
  const { filter, setze, sortierung, sortiere, seite, blaettere } = useListenzustand({ suche: '', ansicht: 'Offen' })
  const ansicht = filter.ansicht as Vorartikelansicht
  const [stand, setStand] = useState(0)
  const { liste, aktuell, fehler } = useListe<Vorartikelliste>(vorartikelUrl(filter.suche, ansicht, sortierung, seite), blaettere, { stand, ansicht })
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  /** Offenes Formular: neues Teil oder der Vorartikel, der berichtigt wird. */
  const [formular, setFormular] = useState<'neu' | Vorartikelzeile | null>(null)
  const erfassen = formular !== null
  /** Aus einer Auftragsposition geöffnet: Das Formular ist vorbelegt, der Artikel wird danach zugeordnet. */
  const [bezug] = useState(() => auftragsbezug(window.location.hash))
  const [bestellt, setBestellt] = useState<{ form: VorartikelFormular; text: string } | null>(null)
  useEffect(() => {
    if (!bezug) return
    const ctrl = new AbortController()
    ladeBezug(bezug, ctrl.signal).then((x) => {
      if (x) { setBestellt({ form: formularAus(x.a, x.p), text: bestelltText(x.p) }); setFormular('neu') }
      else setMeldung({ tone: 'information', title: `Auftrag ${bezug.auftrag}, Position ${bezug.position} hat schon einen Artikel.`, text: '', bezug })
    }, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auftrag nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [bezug])
  const uebernimm = async (m: Meldung) => {
    let gezeigt = m
    if (bezug && bestellt && m.artikel) {
      const grund = await ordneNeuenZu(bezug, m.artikel)
      gezeigt = { ...m, bezug, ...(grund === null ? { text: `${m.text} Auftrag ${bezug.auftrag}, Position ${bezug.position} ist zugeordnet.`.trim() } : { tone: 'warning', text: `${m.text} Im Auftrag ${bezug.auftrag} noch nicht zugeordnet: ${grund}`.trim() }) }
      setBestellt(null)
      setFormular(null)
    }
    setMeldung(gezeigt)
    if (gezeigt.artikel) { if (ansicht !== 'Offen') wechsle('Offen'); setStand((s) => s + 1) }
  }
  const [gewaehlt, setGewaehlt] = useState<ReadonlySet<string>>(new Set())
  const [arbeitet, setArbeitet] = useState(false)

  const zeilen = liste?.zeilen ?? []
  const kunden = useMemo(() => [...new Set((liste?.zeilen ?? []).flatMap((z) => (z.kunde ? [z.kunde] : [])))], [liste])
  const wechsle = (a: Vorartikelansicht) => { setze({ ansicht: a }); setGewaehlt(new Set()) }
  // Wer freigeben darf, kommt in die Führung und dort zum ersten fehlenden Schritt; alle anderen in den Artikel.
  const oeffne = (z: Vorartikelzeile): Route => (darf('material.artikel.freigeben') && ansicht !== 'Archiviert' && ansicht !== 'IndexOffen' ? { page: 'vorartikel-freigeben', nummer: z.nummer } : { page: 'artikel', nummer: z.nummer, nurAnzeigen: !darf('material.artikel.aendern') })
  const auswahl = zeilen.filter((z) => gewaehlt.has(z.id))

  const ausfuehren = async (aktion: () => Promise<Meldung>) => {
    setArbeitet(true)
    try {
      setMeldung(await aktion())
      setGewaehlt(new Set())
      setStand((s) => s + 1)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht ausgeführt.', text: fehlertext(e) })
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
  const gebeIndexFrei = async (z: Vorartikelzeile) => {
    if (z.indexId === null || !(await bestaetige({
      titel: `Index ${z.index ?? ''} an Artikel ${z.nummer} freigeben?`, aktion: 'Freigeben', ton: 'normal',
      text: `Er wird aktuell und gilt für neue Vorgänge.${z.aktuellerIndex ? ` Index ${z.aktuellerIndex} bleibt freigegeben und bestellbar.` : ''}`,
    }))) return
    void ausfuehren(async () => {
      const a = await indexAktion(z.id, z.indexId ?? '', 'freigeben', z.version)
      return { tone: 'positive', title: `Index ${z.index ?? ''} an Artikel ${a.nummer} freigegeben.`, text: `Aktueller Index ist jetzt ${a.zeichnungsindex ?? '–'}.`, artikel: a.nummer }
    })
  }
  const nehmeAuf = (z: Vorartikelzeile) => void ausfuehren(async () => {
    const a = await nehmeArtikelWiederAuf(z.id, z.version)
    return { tone: 'positive', title: `Artikel ${a.nummer} wieder aufgenommen.`, text: 'Er steht wieder unter den offenen Vorartikeln.', artikel: a.nummer }
  })

  const reicheNach = async (z: Vorartikelzeile) => {
    const index = await frageText({ titel: `Index zu Artikel ${z.nummer} nachreichen`, text: `${z.zeichnungsnummer ?? ''} ${z.bezeichnung}: Er ersetzt „offen“, auch in Anfragen und Kalkulationen.`, aktion: 'Index eintragen', ton: 'normal', feld: 'Index', hinweis: 'z. B. B oder 02', maxLength: 10 })
    if (index === null) return
    void ausfuehren(async () => {
      const a = await reicheIndexAmArtikelNach(z.id, index)
      return { tone: 'positive', title: `Index ${index} an Artikel ${a.nummer} nachgereicht.`, text: 'Anfragen und Kalkulationen in Arbeit übernehmen ihn in wenigen Sekunden.', artikel: a.nummer }
    })
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'Insert' && !erfassen) {
      e.preventDefault()
      setFormular('neu')
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  /** Ein halb ausgefülltes Formular wird nicht still ersetzt. */
  const berichtige = async (z: Vorartikelzeile) => {
    if (hatUngesichertes() && !(await bestaetige({ titel: 'Eingaben verwerfen?', text: 'Das Teil im Formular ist noch nicht angelegt.', aktion: 'Verwerfen' }))) return
    setMeldung(null)
    setFormular(z)
  }

  const waehlbar = archivieren && ansicht === 'Archivvorschlag'
  const indexAnsicht = ansicht === 'IndexOffen'
  const indexFreigeben = indexAnsicht && darf('material.index.freigeben')
  // Wer Artikel ändern darf, berichtigt im Artikel selbst; der Knopf ist für den Vertrieb und seine eigenen Teile.
  const berichtigen = ansicht === 'Offen' && !darf('material.artikel.aendern') && zeilen.some((z) => z.berichtigbar)
  const indexFehlt = (ansicht === 'Offen' || indexAnsicht) && zeilen.some((z) => istIndexOffen(z.index))
  const mitAktion = (archivieren && ansicht === 'Archiviert') || indexFreigeben || berichtigen || indexFehlt
  const spalten = 9 + (waehlbar ? 1 : 0) + (mitAktion ? 1 : 0)
  const gemeldet = meldung?.artikel ? zeilen.find((z) => z.nummer === meldung.artikel && z.berichtigbar) : undefined
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Vorartikel</h1>
          <p className="tw-objhead-sub">Zeichnungsteile aus Anfragen; zum Auftrag ergänzt und gibt sie die Arbeitsvorbereitung frei</p>
        </div>
        <div className="tw-objhead-actions">
          {erfassen ? null : <button type="button" className="tw-btn tw-btn-emphasized" onClick={() => setFormular('neu')}>Vorartikel erfassen <span className="tw-btn-key" aria-hidden="true">Einfg</span></button>}
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Vorartikel nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? (
          <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
            actions={meldung.artikel || meldung.bezug ? (
              <>
                {meldung.bezug ? <a className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'auftrag', nummer: meldung.bezug.auftrag })}>{`Zurück zum Auftrag ${meldung.bezug.auftrag}`}</a> : null}
                {meldung.bezug && meldung.artikel && meldung.antwort?.status === 'Vorartikel' && darf('material.artikel.freigeben') ? <a className="tw-btn" href={freigabeUrl(meldung.artikel, meldung.bezug)}>Artikel freigeben</a> : null}
                {gemeldet && ansicht === 'Offen' && formular === 'neu' ? <button type="button" className="tw-btn" onClick={() => void berichtige(gemeldet)}>Berichtigen</button> : null}
                {meldung.artikel ? <a className="tw-btn" href={hrefFor({ page: 'artikel', nummer: meldung.artikel })}>Artikel öffnen</a> : null}
              </>
            ) : undefined}>
            {meldung.text}
            {meldung.bekannt ? <> {bekanntText(meldung.bekannt, meldung.antwort?.index)}. <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: meldung.bekannt.nummer })}>Kalkulation ansehen</a></> : null}
          </MessageStrip>
        ) : null}
        {meldung?.antwort ? <Anfrageabgleich key={`${meldung.antwort.id}-${meldung.antwort.version}-${meldung.antwort.befund}`} antwort={meldung.antwort} onGeaendert={() => setStand((s) => s + 1)} /> : null}
        {formular === 'neu' && bezug && bestellt ? <MessageStrip tone="information" title={`Für Auftrag ${bezug.auftrag}, Position ${bezug.position}:`}>{`${bestellt.text.replace(/\.$/, '')}. Nach dem Anlegen ist der Artikel zugeordnet.`}</MessageStrip> : null}
        {formular ? <Erfassen key={formular === 'neu' ? 'neu' : formular.id} vorgabe={formular === 'neu' ? bestellt?.form : undefined} vorartikel={formular === 'neu' ? null : formular} kunden={kunden} onSchliessen={() => setFormular(null)}
          onMeldung={(m) => void uebernimm(m)} /> : null}

        <div className="tw-filterbar" role="search">
          <Suchfeld id="va-suche" placeholder="Kunde, Zeichnung, Nummer, Bezeichnung …" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(z) => onOpen(oeffne(z))} />
          <div className="tw-field">
            <label htmlFor="va-ansicht" className="tw-label">Ansicht</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="va-ansicht" value={ansicht} onChange={(e) => wechsle(e.target.value as Vorartikelansicht)} eintraege={[
                { wert: 'Offen', text: `Offen${liste ? ` (${liste.offen})` : ''}` },
                { wert: 'IndexOffen', text: `Index offen${liste ? ` (${liste.indexOffen})` : ''}` },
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
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl={indexAnsicht ? 'Artikeln' : 'Vorartikeln'} einzahl={indexAnsicht ? 'Artikel' : 'Vorartikel'} />
        </div>
        {ansicht === 'Offen' && liste && liste.indexOffen > 0 ? (
          <div className="tw-form-row">
            <p className="tw-caption">{liste.indexOffen === 1 ? 'Ein freigegebener Artikel hat einen neuen, noch nicht freigegebenen Index.' : `${liste.indexOffen} freigegebene Artikel haben einen neuen, noch nicht freigegebenen Index.`}</p>
            <button type="button" className="tw-btn" onClick={() => wechsle('IndexOffen')}>Index offen anzeigen</button>
          </div>
        ) : null}
        {indexAnsicht ? <p className="tw-caption">Freigegebene Artikel mit einem Zeichnungsindex in Arbeit, der älteste zuerst. Bis die Arbeitsvorbereitung ihn freigibt, gilt der bisherige Index.</p> : null}
        {ansicht === 'Archivvorschlag' && liste ? (
          <p className="tw-caption">{`Seit ${liste.archivfristMonate} Monaten weder angefragt noch geändert und in keinem offenen Vorgang. Archiviert wird nur, was Sie hier bestätigen.`}</p>
        ) : null}

        <section className="tw-card" aria-labelledby="va-liste-titel">
          <h2 id="va-liste-titel" className="tw-visually-hidden">Vorartikelliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="va-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  {waehlbar ? (
                    <th scope="col">
                      <input type="checkbox" aria-label={liste && liste.treffer > zeilen.length ? 'Alle auf dieser Seite auswählen' : 'Alle auswählen'} checked={zeilen.length > 0 && auswahl.length === zeilen.length} onChange={(e) => setGewaehlt(new Set(e.target.checked ? zeilen.map((z) => z.id) : []))} />
                    </th>
                  ) : null}
                  <Sortierkopf feld="nummer" className="tw-col-key" sortierung={sortierung} onSortiere={sortiere}>Artikel</Sortierkopf>
                  <Sortierkopf feld="kunde" sortierung={sortierung} onSortiere={sortiere}>Kunde</Sortierkopf>
                  <Sortierkopf feld="zeichnungsnummer" sortierung={sortierung} onSortiere={sortiere}>Zeichnung</Sortierkopf>
                  <th scope="col">Index</th>
                  <Sortierkopf feld="bezeichnung" sortierung={sortierung} onSortiere={sortiere}>Bezeichnung</Sortierkopf>
                  <th scope="col">Verfahren</th>
                  <th scope="col">Werkstoff</th>
                  <Sortierkopf feld="zuletztAm" sortierung={sortierung} onSortiere={sortiere}>Zuletzt</Sortierkopf>
                  <th scope="col">{indexAnsicht ? 'Aktueller Index' : 'Zur Freigabe fehlt'}</th>
                  {mitAktion ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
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
                    <td>{z.index ? <>{istIndexOffen(z.index) ? <StatusBadge tone="warning">Index offen</StatusBadge> : <span className="tw-mono">{z.index}</span>}{z.indexstatus && !istIndexOffen(z.index) ? <span className="tw-muted">{` ${INDEXSTATUS[z.indexstatus]}`}</span> : null}{z.weitereIndizes ? <span className="tw-muted">{` (+${z.weitereIndizes})`}</span> : null}</> : '–'}</td>
                    <td className="tw-cell-wrap">{z.bezeichnung}</td>
                    <td>{z.vorlageBezeichnung ?? '–'}</td>
                    <td className="tw-cell-wrap">{z.werkstoff ?? (z.werkstoffText ? <>{z.werkstoffText}<span className="tw-muted"> laut Zeichnung</span></> : '–')}</td>
                    <td>{formatTag(z.zuletztAm)}</td>
                    <td className="tw-cell-wrap">
                      {z.gesperrt ? <><StatusBadge tone="warning">gesperrt</StatusBadge>{z.sperrgrund ? ` ${z.sperrgrund}. ` : ' '}</> : null}
                      {ansicht === 'Archiviert' ? <StatusBadge tone="neutral">archiviert</StatusBadge>
                        : indexAnsicht ? <span className="tw-mono">{z.aktuellerIndex ?? '–'}</span>
                        : z.fehlend.length === 0 ? <StatusBadge tone="positive">freigebbar</StatusBadge> : z.fehlend.join(', ')}
                    </td>
                    {mitAktion ? (
                      <td className="tw-end" onClick={(e) => e.stopPropagation()}>
                        {istIndexOffen(z.index) && ansicht !== 'Archiviert' ? <button type="button" className="tw-btn" disabled={arbeitet} aria-label={`Index nachreichen, Artikel ${z.nummer}`} onClick={() => void reicheNach(z)}>Index nachreichen</button> : null}
                        {indexFreigeben && istIndexOffen(z.index) ? null : indexFreigeben ? <button type="button" className="tw-btn" disabled={arbeitet} aria-label={`Index ${z.index ?? ''} freigeben, Artikel ${z.nummer}`} onClick={() => void gebeIndexFrei(z)}>{`Index ${z.index ?? ''} freigeben`}</button>
                          : ansicht === 'Archiviert' ? <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`Artikel ${z.nummer} wieder aufnehmen`} onClick={() => nehmeAuf(z)}>Wieder aufnehmen</button>
                          : z.berichtigbar ? <button type="button" className="tw-btn tw-btn-transparent" disabled={arbeitet} aria-label={`Vorartikel ${z.nummer} berichtigen`} onClick={() => void berichtige(z)}>Berichtigen</button> : null}
                      </td>
                    ) : null}
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={spalten} leer={liste.gesamt === 0} leerText={ansicht === 'Offen' ? 'Keine offenen Vorartikel. Mit „Vorartikel erfassen“ beginnen.' : indexAnsicht ? 'Kein freigegebener Artikel wartet auf eine Indexfreigabe.' : ansicht === 'Archivvorschlag' ? 'Nichts vorzuschlagen.' : 'Das Archiv ist leer.'}
                    text="Kein Vorartikel passt zur Suche." onZuruecksetzen={() => setze({ suche: '' })} />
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

const ZEILENFELD = { zeichnungsnummer: 'zeichnungsnummer', index: 'index', bezeichnung: 'bezeichnung', werkstoff: 'werkstoff', oberflaeche: 'oberflaeche', gewichtKg: 'gewicht' } as const
type Lesefeld = keyof typeof ZEILENFELD
const LESEFELDER = Object.keys(ZEILENFELD) as Lesefeld[]
const LESEFELDTEXT: Readonly<Record<Lesefeld, string>> = { zeichnungsnummer: 'Zeichnungsnummer', index: 'Index', bezeichnung: 'Bezeichnung', werkstoff: 'Werkstoff', oberflaeche: 'Oberfläche', gewichtKg: 'Gewicht in kg' }
/** Vorbelegung eines Formularfelds; das Gewicht kommt als Zahl, die der Server eindeutig gelesen hat. */
const formularwert = (lage: Zeilenlage, feld: Lesefeld, dateien: readonly Zeichnungsdatei[]): string | null => {
  const l = lage[ZEILENFELD[feld]]
  if (!l || l.wert === null || feld !== 'gewichtKg') return l?.wert ?? null
  return dateien.find((d) => d.id === l.datei)?.ergebnis?.gewichtKg?.toLocaleString('de-DE', { maximumFractionDigits: 6 }) ?? null
}

/**
 * Ein Teil einer Anfrage erfassen; nach dem Anlegen bleiben Kunde und Verfahren für das nächste Teil stehen. Mit `vorartikel`
 * dieselben Felder zum Berichtigen; der Index steht dann fest.
 */
function Erfassen({ vorartikel, vorgabe, kunden, onSchliessen, onMeldung }: { vorartikel: Vorartikelzeile | null; /** Aus dem Auftrag bekannt. */ vorgabe?: VorartikelFormular; kunden: string[]; onSchliessen: () => void; onMeldung: (m: Meldung) => void }) {
  const darf = useDarf()
  const werkstoffSehen = darf('material.werkstoff.sehen')
  const darfAblegen = vorartikel === null && darf('dms.dokument.ablegen')
  const [vorlagen, setVorlagen] = useState<Artikelvorlage[]>([])
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const vorher = useMemo(() => (vorartikel ? vorartikelformularAus(vorartikel) : vorgabe ?? leeresVorartikelformular()), [vorartikel, vorgabe])
  const { form, setForm, laden, geaendert } = useFormular<VorartikelFormular>(() => vorher)
  /** Dateien zum Teil; abgelegt werden sie mit dem Anlegen am Index. */
  const [dateien, setDateien] = useState<readonly File[]>([])
  const [dokumentstamm, setDokumentstamm] = useState<Dokumentstamm | null>(null)
  const [dateifehler, setDateifehler] = useState<string | null>(null)
  /** Zeichnung und Modell werden ausgelesen: Leere Felder füllen sich, Unsicheres steht zur Wahl. */
  const [lage, setLage] = useState<Zeilenlage>({})
  const [aktiv, setAktiv] = useState<Lesefeld | null>(null)
  const lauf = useZeichnungslauf((_, alle) => {
    const neu = lageAus(alle.filter((d) => d.stand === 'fertig'))
    setLage(neu)
    // Eingetragenes bleibt; nur was leer ist oder selbst aus einer Zeichnung kam, folgt der Lesung.
    setForm((f) => ({ ...f, ...Object.fromEntries(LESEFELDER.flatMap((feld) => { const wert = formularwert(neu, feld, alle); return wert !== null && (!f[feld].trim() || f[feld] === formularwert(lage, feld, alle)) ? [[feld, wert]] : [] })) }))
  })
  const ungesichert = geaendert || dateien.length > 0 || lauf.dateien.length > 0
  useUngesichert(ungesichert)
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [sichert, setSichert] = useState(false)
  /** Strg+S während des Auslesens: die Angaben in diesem Augenblick; angelegt wird, sobald alles gelesen ist. */
  const [wartet, setWartet] = useState<VorartikelFormular | null>(null)
  /** Warum danach doch nicht angelegt ist. */
  const [halt, setHalt] = useState<string | null>(null)
  /** Artikel zu Kunde und Zeichnung, sobald beide dastehen, mit seiner letzten Kalkulation. */
  const [bekannt, setBekannt] = useState<{ fuer: string; zeichnung: BekannteZeichnung; kalkulation: BekannteKalkulation | null } | null>(null)
  /** Das Verfahren ist für dieses Teil selbst gewählt, nicht vom vorigen übernommen: Eine später erkannte Zeichnung ändert es nicht mehr. */
  const verfahrenGewaehlt = useRef(false)
  const kalkulationSehen = darf('kalkulation.kalkulation.sehen')
  const partner = form.partner
  const gesucht = vorartikel === null && form.kunde.trim() && form.zeichnungsnummer.trim() ? `${form.kunde.trim()}\n${form.zeichnungsnummer.trim()}` : null
  useEffect(() => {
    if (gesucht === null) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      const [kunde = '', nummer = ''] = gesucht.split('\n')
      getBekannteZeichnung(kunde, nummer, partner, ctrl.signal).then(async (zeichnung) => {
        if (!zeichnung) { setBekannt(null); return }
        const kalkulation = kalkulationSehen ? ((await getBekannte([zeichnung.artikel], ctrl.signal).catch(() => []))[0] ?? null) : null
        if (ctrl.signal.aborted) return
        setBekannt({ fuer: gesucht, zeichnung, kalkulation })
        // Was der Artikel weiß, fragt das Formular nicht noch einmal (B14); eingetragene Werte bleiben.
        const gewaehlt = verfahrenGewaehlt.current
        setForm((f) => ({ ...f, bezeichnung: f.bezeichnung.trim() ? f.bezeichnung : zeichnung.bezeichnung, vorlage: zeichnung.vorlage && !gewaehlt && !f.bezeichnung.trim() ? zeichnung.vorlage : f.vorlage || (zeichnung.vorlage ?? '') }))
      }, () => undefined)
    }, 300)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [gesucht, partner, kalkulationSehen, setForm])
  const treffer = bekannt?.fuer === gesucht ? bekannt : null
  /** Andere Schreibweise, anderer Kunde oder gleicher Name: nur gefragt, wenn die Zeichnung selbst nicht bekannt ist. */
  const [aehnlich, setAehnlich] = useState<{ fuer: string; artikel: AehnlicherArtikel[] } | null>(null)
  const frage = vorartikel === null && treffer === null && form.kunde.trim() && (form.zeichnungsnummer.trim() || form.bezeichnung.trim()) ? JSON.stringify([form.kunde, form.partner, form.zeichnungsnummer, form.index, form.bezeichnung, form.vorlage]) : null
  const frageAehnliche = useEffectEvent((signal: AbortSignal, fuer: string) => { getAehnliche(form, signal).then((artikel) => setAehnlich({ fuer, artikel }), () => undefined) })
  useEffect(() => {
    if (frage === null) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => frageAehnliche(ctrl.signal, frage), 300)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [frage])
  const aehnliche = aehnlich?.fuer === frage ? aehnlich.artikel : []

  useEffect(() => {
    const ctrl = new AbortController()
    getArtikelvorlagen(ctrl.signal).then((v) => setVorlagen(v.vorlagen.filter((x) => x.vorartikel)), () => undefined)
    if (werkstoffSehen) getWerkstoffe('', ctrl.signal).then((l) => setWerkstoffe(l.filter((w) => !w.gesperrt)), () => undefined)
    if (darfAblegen) getDokumentstamm(ctrl.signal).then(setDokumentstamm, () => undefined)
    document.getElementById(vorgabe ? 've-vorlage' : 've-kunde')?.focus()
    document.getElementById('card-va-neu')?.scrollIntoView?.({ block: 'nearest' })
    return () => ctrl.abort()
  }, [werkstoffSehen, darfAblegen, vorgabe])

  const verfahren = useMemo(() => vorlagen.map((v) => ({ wert: v.kennung, text: v.bezeichnung })), [vorlagen])
  const setze = (feld: keyof VorartikelFormular) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    if (feld === 'vorlage') verfahrenGewaehlt.current = true
    setForm((f) => ({ ...f, [feld]: wert }))
    // Wer weiterschreibt, ist noch nicht fertig: Angelegt wird erst beim nächsten Strg+S.
    if (form[feld] !== wert) { setWartet(null); setHalt(null) }
    if (fehler[feld]) setFehler((alt) => Object.fromEntries(Object.entries(alt).filter(([k]) => k !== feld)))
  }
  const laeuft = lauf.dateien.filter((d) => d.stand !== 'fertig' && d.stand !== 'fehler')
  const liest = laeuft.length > 0
  const titel = vorartikel ? `Vorartikel ${vorartikel.nummer} berichtigen` : 'Vorartikel erfassen'
  const anlegen = async (ausZeichnung: readonly string[] = []) => {
    if (sichert) return
    setHalt(null)
    if (laeuft.length > 0) { setWartet(form); return }
    setWartet(null)
    if (gewichtAus(form.gewichtKg) === undefined) { mitFehlerfokus(() => setFehler({ gewichtKg: zahlmeldung(form.gewichtKg.replace(/\s*kg$/i, ''), 'Eine Zahl in kg, z. B. 1,41.') })); return }
    const berichtigung = vorartikel ? vorartikelBerichtigung(vorher, form, vorartikel.version) : null
    if (vorartikel && !berichtigung) { onSchliessen(); return }
    setSichert(true)
    try {
      const r = await (vorartikel && berichtigung ? updateVorartikel(vorartikel.id, berichtigung) : createVorartikel(vorartikelEingabe(form)))
      const b = befundText(r)
      setFehler({})
      // Der Artikel steht schon: scheitert eine Datei, sagt die Meldung welche, und sie lässt sich am Artikel nachreichen.
      const bilanz = await legeAlle(indexbezug(r.artikel, r.index), dateien, { stamm: dokumentstamm })
      const gelesen = lauf.dateien.filter((d) => d.stand === 'fertig')
      for (const d of gelesen) {
        // Das Gewicht steht auf der Zeichnung mit Einheit; so findet das System die Stelle wieder.
        const gewicht = form.gewichtKg && form.gewichtKg === formularwert(lage, 'gewichtKg', lauf.dateien) ? lage.gewicht?.wert : form.gewichtKg
        await uebernimmDatei(d.id, indexbezug(r.artikel, r.index), form.kunde.trim(), bestaetigt({ ...form, gewicht })).then(
          (x) => { if (x.befund === 'Vorhanden') bilanz.vorhanden.push(x.dateiname); else if (x.befund === 'NeueVersion') bilanz.versionen.push(`${x.dateiname} hat eine neue Version`); else bilanz.angelegt.push(x.dateiname) },
          (e: unknown) => { bilanz.fehler.push(`${d.datei.name}: ${fehlertext(e)}`) },
        )
      }
      const abgelegt = dateien.length + gelesen.length ? bilanzText(bilanz) : null
      const ergaenzt = ausZeichnung.length ? ` Aus der Zeichnung ergänzt: ${ausZeichnung.join(', ')}.` : ''
      const dateienOk = abgelegt?.tone === 'positive' || abgelegt?.tone === 'information'
      const letzte = kalkulationSehen && !vorartikel && r.befund !== 'Angelegt' ? (await getBekannte([r.artikel]).catch(() => []))[0] : undefined
      onMeldung({ ...b, bekannt: letzte, ...(abgelegt ? { tone: dateienOk ? b.tone : 'warning', text: `${b.text} ${abgelegt.title} ${abgelegt.text}${ergaenzt}`.trim() } : {}), artikel: r.artikel, antwort: r })
      if (vorartikel) { laden(form); onSchliessen(); return }
      laden(naechsterVorartikel(form))
      verfahrenGewaehlt.current = false
      setDateien([])
      lauf.entferne(gelesen.map((d) => d.id), true)
      setLage({})
      setDateifehler(null)
      document.getElementById('ve-zeichnungsnummer')?.focus()
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      onMeldung({ tone: 'negative', title: vorartikel ? 'Nicht berichtigt.' : 'Nicht angelegt.', text: fehlertext(e) })
    } finally {
      setSichert(false)
    }
  }
  /** Alles gelesen: anlegen, außer die Lesung verlangt einen Blick. Was sie ergänzt hat, nennt die Meldung. */
  const weiterNachLesen = useEffectEvent((vorLesung: VorartikelFormular) => {
    setWartet(null)
    const neu = LESEFELDER.filter((f) => form[f] !== vorLesung[f] && form[f] === formularwert(lage, f, lauf.dateien))
    const pruefen = neu.filter((f) => lage[ZEILENFELD[f]]?.pruefen)
    const offen = lauf.dateien.filter((d) => d.stand === 'fehler')
    if (offen.length > 0) setHalt(`Noch nicht angelegt: ${offen.map((d) => d.datei.name).join(', ')} ist nicht übertragen.`)
    else if (pruefen.length > 0) {
      setHalt(`Noch nicht angelegt: Aus der Zeichnung kam ${pruefen.map((f) => LESEFELDTEXT[f]).join(', ')}. Bitte prüfen, dann noch einmal Strg+S.`)
      document.getElementById(`ve-${pruefen[0] ?? ''}`)?.focus()
    } else void anlegen(neu.map((f) => `${LESEFELDTEXT[f]} ${form[f]}`))
  })
  useEffect(() => { if (wartet !== null && !liest) weiterNachLesen(wartet) }, [wartet, liest])
  const schliesse = async () => {
    if (ungesichert && !(await bestaetige({ titel: 'Eingaben verwerfen?', text: vorartikel ? 'Der Vorartikel bleibt, wie er ist.' : 'Das Teil ist noch nicht angelegt.', aktion: 'Verwerfen' }))) return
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
  const nimmDateien = (neu: File[]) => {
    const abgelehnt = neu.map((d) => vorpruefung(d, dokumentstamm)).filter((t) => t !== null)
    setDateifehler(abgelehnt.length ? abgelehnt.join(' ') : null)
    // Gleicher Name ersetzt: am Index wäre es sonst sofort eine zweite Version.
    const gut = neu.filter((d) => vorpruefung(d, dokumentstamm) === null)
    const zeichnungen = gut.filter((d) => istZeichnungsdatei(d.name))
    if (zeichnungen.length) {
      lauf.entferne(lauf.dateien.filter((a) => zeichnungen.some((g) => g.name.toLowerCase() === a.datei.name.toLowerCase())).map((a) => a.id))
      lauf.nimm(zeichnungen, form.kunde.trim() || null)
    }
    const uebrige = gut.filter((d) => !istZeichnungsdatei(d.name))
    setDateien((alt) => [...alt.filter((a) => !uebrige.some((g) => g.name.toLowerCase() === a.name.toLowerCase())), ...uebrige])
  }
  const lageZu = (name: Lesefeld) => lage[ZEILENFELD[name]]
  const stelle = aktiv ? stelleZu(lageZu(aktiv), aktiv === 'gewichtKg' ? null : form[aktiv]) : null
  const blatt = lauf.dateien.find((d) => d.id === stelle?.datei) ?? lauf.dateien.find((d) => d.stand === 'fertig' && !istStep(d.datei.name)) ?? null
  /** Unter dem Feld: warum hinzusehen ist, und was sonst noch auf der Zeichnung steht. */
  const wahl = (name: Lesefeld, titel: string) => {
    const l = lageZu(name)
    const gelesen = formularwert(lage, name, lauf.dateien)
    const zurWahl = angebote(l, form[name]).filter((a) => name !== 'gewichtKg' || a.wert !== l?.wert)
    const pruefen = l?.pruefen && gelesen !== null && form[name] === gelesen
    return pruefen || zurWahl.length ? (
      <span className="tw-an-lage">
        {pruefen ? <span className="tw-an-warnung">{`Bitte prüfen: ${l?.pruefen ?? ''}`}</span> : null}
        {zurWahl.slice(0, 3).map((a) => <button key={a.wert} type="button" className="tw-an-angebot" title={a.hinweis} aria-label={`${titel}: ${a.wert} übernehmen`} onClick={() => setze(name)({ target: { value: a.wert } })}>{a.wert}?</button>)}
      </span>
    ) : null
  }
  const feld = (name: Exclude<keyof VorartikelFormular, 'partner'>, hint?: string) => ({ id: `ve-${name}`, value: form[name], onChange: setze(name), ...fieldAria(`ve-${name}`, fehler[name], hint) })

  return (
    <Card title={titel} id="card-va-neu">
      {treffer ? (
        <MessageStrip tone={treffer.zeichnung.gesperrt ? 'warning' : 'information'} title={`Zeichnung schon bekannt: Artikel ${treffer.zeichnung.artikel} ${treffer.zeichnung.bezeichnung}.`} actions={treffer.kalkulation ? <a className="tw-btn" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: treffer.kalkulation.nummer })}>Kalkulation ansehen</a> : undefined}>
          {[
            treffer.zeichnung.gesperrt ? `Gesperrt${treffer.zeichnung.sperrgrund ? `: ${treffer.zeichnung.sperrgrund.replace(/\.$/, '')}` : ''}.` : null,
            `Index ${treffer.zeichnung.indizes.map((i) => `${i.index} ${INDEXSTATUS[i.status as keyof typeof INDEXSTATUS] ?? ''}`.trim()).join(', ') || '–'}.`,
            treffer.kalkulation ? `${bekanntText(treffer.kalkulation, form.index.trim() || undefined)}.` : null,
          ].filter(Boolean).join(' ')}
        </MessageStrip>
      ) : null}
      {aehnliche.length ? (
        <MessageStrip tone="warning" title={aehnliche.length === 1 ? 'Den Artikel gibt es vielleicht schon.' : 'Diese Artikel gibt es vielleicht schon.'}>
          Anlegen geht trotzdem.
          <ul className="tw-punkte">
            {aehnliche.map((a) => (
              <li key={a.artikel}>
                <a className="tw-link" href={hrefFor({ page: 'artikel', nummer: a.artikel, nurAnzeigen: true })} target="_blank" rel="noreferrer">{a.artikel}<span className="tw-visually-hidden"> (neues Fenster)</span></a>
                {` ${a.bezeichnung} (${a.grund})`}
                {a.zeichnungsnummer !== null ? <> <button type="button" className="tw-btn" onClick={() => { setForm((f) => ({ ...f, zeichnungsnummer: a.zeichnungsnummer ?? f.zeichnungsnummer, index: f.index.trim() ? f.index : (a.index ?? '') })); document.getElementById('ve-index')?.focus() }}>{`${a.artikel} verwenden`}</button></> : null}
              </li>
            ))}
          </ul>
        </MessageStrip>
      ) : null}
      <div className={blatt ? 'tw-an-neben tw-va-neben' : undefined}>
      <form className="tw-form-grid tw-form-grid-4" aria-label={titel} onSubmit={(e) => { e.preventDefault(); void anlegen() }}
        onFocus={(e) => { const name = LESEFELDER.find((f) => e.target.id === `ve-${f}`); if (name) setAktiv(name) }}
        onKeyDown={(e) => {
          // In der Werkstoffliste öffnet F4 wie überall die Auswahl.
          if (e.key !== 'F4' || !aktiv || !(e.target instanceof HTMLInputElement) || e.target.id !== `ve-${aktiv}` || aktiv === 'werkstoff' || aktiv === 'gewichtKg') return
          const wert = naechstesAngebot(lageZu(aktiv), form[aktiv])
          if (wert !== null) { e.preventDefault(); setze(aktiv)({ target: { value: wert } }) }
        }}>
        <Field id="ve-kunde" label="Kunde" required error={fehler.kunde} hint="Gleicher Kunde und gleiche Zeichnung ergeben denselben Artikel" extra={<Partnermarke nummer={form.partner} text={form.kunde} />}>
          <Kundenname {...feld('kunde', 'hint')} onChange={(e, partner) => { setze('kunde')(e); setForm((f) => ({ ...f, partner: partner ?? undefined })) }} maxLength={80} aria-required="true" bekannt={kunden} />
        </Field>
        <Field id="ve-zeichnungsnummer" extra={wahl('zeichnungsnummer', 'Zeichnungsnummer')} label="Zeichnungsnummer" required error={fehler.zeichnungsnummer}>
          <input className="tw-input tw-mono" maxLength={40} autoComplete="off" aria-required="true" {...feld('zeichnungsnummer')} />
        </Field>
        <Field id="ve-index" extra={wahl('index', 'Index')} label="Index" required={!vorartikel} error={fehler.index} hint={vorartikel ? 'Ein anderer Stand ist ein neuer Index' : 'z. B. A oder 02; fehlt er auf der Zeichnung: offen'}>
          <input className="tw-input tw-mono" maxLength={10} readOnly={vorartikel !== null} autoComplete="off" aria-required="true" {...feld('index', 'hint')} />
        </Field>
        <Field id="ve-vorlage" label="Verfahren" required error={fehler.vorlage} hint="Bis zur Freigabe änderbar">
          <Auswahlliste {...feld('vorlage', 'hint')} aria-required="true" placeholder="Wählen …" eintraege={verfahren} />
        </Field>
        <div className="tw-field-span-2">
          <Field id="ve-bezeichnung" extra={wahl('bezeichnung', 'Bezeichnung')} label="Bezeichnung" required error={fehler.bezeichnung}>
            <input className="tw-input" maxLength={120} autoComplete="off" aria-required="true" {...feld('bezeichnung')} />
          </Field>
        </div>
        <Field id="ve-werkstoff" extra={wahl('werkstoff', 'Werkstoff')} label="Werkstoff" error={fehler.werkstoff} hint="Wie auf der Zeichnung, falls bekannt">
          <Auswahlliste {...feld('werkstoff', 'hint')} className="tw-auswahl-mono" freitext maxLength={100} keineTreffer="Nicht im Stamm; der Text wird so gespeichert." spalten={WERKSTOFFSPALTEN}
            eintraege={werkstoffe.map((w) => ({ wert: w.nummer, text: w.nummer, zellen: [w.nummer, w.bezeichnung, w.art], suche: w.kurzname ?? undefined }))} />
        </Field>
        <Field id="ve-kundenSachnummer" label="Kunden-Sachnummer" error={fehler.kundenSachnummer}>
          <input className="tw-input tw-mono" maxLength={40} autoComplete="off" {...feld('kundenSachnummer')} />
        </Field>
        <Field id="ve-oberflaeche" extra={wahl('oberflaeche', 'Oberfläche')} label="Oberfläche" error={fehler.oberflaeche} hint="Wie auf der Zeichnung">
          <input className="tw-input" maxLength={100} autoComplete="off" {...feld('oberflaeche', 'hint')} />
        </Field>
        <Field id="ve-gewichtKg" extra={wahl('gewichtKg', 'Gewicht')} label="Gewicht laut Zeichnung" unit="kg" error={fehler.gewichtKg}>
          <input className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" {...feld('gewichtKg')} />
        </Field>
        {darfAblegen ? (
          <div className="tw-field-wide">
            <Dateiannahme id="ve-dateien" stamm={dokumentstamm} onDateien={nimmDateien} ueberall hinweis="Zeichnung und STEP hierher ziehen oder mit Strg+V einfügen; sie werden ausgelesen und mit dem Anlegen abgelegt">
              {dateifehler ? <p className="tw-msg tw-msg-error" role="alert">{dateifehler}</p> : null}
              {dateien.length + lauf.dateien.length ? (
                <ul className="tw-list-plain" aria-label="Dateien zum Teil">
                  {lauf.dateien.map((d) => (
                    <li key={d.id}>{d.datei.name} <span className={d.stand === 'fehler' ? 'tw-an-ablehnung' : 'tw-muted'}>{d.stand === 'fertig' ? d.meldung ?? 'gelesen' : d.stand === 'fehler' ? d.meldung : 'wird gelesen …'}</span>{' '}
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${d.datei.name} weglassen`} onClick={() => { lauf.entferne([d.id]); setLage(lageAus(lauf.dateien.filter((x) => x.id !== d.id && x.stand === 'fertig'))) }}>Weglassen</button>
                    </li>
                  ))}
                  {dateien.map((d) => (
                    <li key={d.name}>{d.name} <span className="tw-muted">{groesseText(d.size)}</span>{' '}
                      <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`${d.name} weglassen`} onClick={() => setDateien((alt) => alt.filter((x) => x !== d))}>Weglassen</button>
                    </li>
                  ))}
                </ul>
              ) : null}
            </Dateiannahme>
          </div>
        ) : null}
        <div className="tw-form-row">
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>{vorartikel ? 'Berichtigen' : 'Anlegen'} <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
          <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void schliesse()}>Schließen <span className="tw-btn-key" aria-hidden="true">Esc</span></button>
          {wartet ? <span role="status" className="tw-caption">{`${laeuft.length === 1 ? `${laeuft[0]?.datei.name ?? ''} wird` : `${laeuft.length} Dateien werden`} noch gelesen. Danach wird das Teil angelegt.`} <button type="button" className="tw-link" onClick={() => setWartet(null)}>Doch noch nicht</button></span> : null}
          {halt ? <span role="alert" className="tw-an-warnung">{halt}</span> : null}
        </div>
      </form>
      {blatt ? <div className="tw-an-blatt"><Zeichnungsblatt key={blatt.id} datei={blatt} stelle={stelle?.fundstelle ?? null} feld={null} ruht={sichert} /></div> : null}
      </div>
    </Card>
  )
}
