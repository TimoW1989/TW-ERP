import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Abwesenheitskarte } from '../components/Abwesenheitskarte'
import { Aenderungen } from '../components/Aenderungen'
import { Aufgabenanlage } from '../components/Aufgabenanlage'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Beifilter, Faelligfilter } from '../components/Faelligfilter'
import { Field, fieldAria } from '../components/Field'
import { KeineTreffer, Seitenwahl, Sortierkopf, Suchfeld, Trefferzahl } from '../components/Liste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Rueckfrageeintrag } from '../components/Rueckfrageeintrag'
import { StatusBadge, type BadgeTone } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import {
  AUFGABEN_BEARBEITEN,
  aufgabenaktion,
  aufgabenUrl,
  aufgabenziel,
  fristText,
  getAufgabe,
  getAufgaben,
  getAufgabenAenderungen,
  getEmpfaenger,
  STATUS_TEXT,
  VERLAUF_TEXT,
  zustaendigText,
  type Aktionseingabe,
  type Aufgabe,
  type Aufgabenaktion,
  type Aufgabendetail,
  type Aufgabenstand,
  type Aufgabenstatus,
  type Empfaenger,
} from '../lib/aufgaben'
import { useDarf } from '../lib/berechtigungen'
import { addDays, formatDate, formatTag, isoDate } from '../lib/datum'
import { formatNumber } from '../lib/format'
import { mitFehlerfokus } from '../lib/fokus'
import { faelligwert } from '../lib/leitung'
import { useListe, useListenzustand, type Listenseite } from '../lib/listen'
import { getObjektfrage, istOffen, type Objektfrage } from '../lib/objektfragen'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string }

const STATUSTON: Readonly<Record<Aufgabenstatus, BadgeTone>> = { Offen: 'information', InArbeit: 'warning', Zurueckgestellt: 'neutral', Erledigt: 'positive', Zurueckgezogen: 'neutral' }
const GETAN: Readonly<Record<Aufgabenaktion, string>> = {
  annehmen: 'Angenommen.', weitergeben: 'Weitergegeben.', zurueckstellen: 'Zurückgestellt.', erledigen: 'Erledigt.', oeffnen: 'Wieder geöffnet.', kommentar: 'Kommentar gespeichert.',
}

/**
 * Meine Aufgaben (SBWP): was die eigenen Rollen zu tun haben, das Dringendste zuerst. Der Link führt zum Objekt, wo die Arbeit
 * geschieht; hier wird angenommen, weitergegeben, zurückgestellt und von Hand abgeschlossen.
 */
export function AufgabenPage({ onOpen }: { onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const { filter, setze, sortierung, sortiere, seite, blaettere, zuruecksetzen } = useListenzustand({ suche: '', sicht: 'Meine', stand: 'Offen', faellig: '', bei: '' }, '')
  const [geladen, setGeladen] = useState(0)
  const stand = filter.stand as Aufgabenstand
  const faellig = stand === 'Offen' ? faelligwert(filter.faellig) : ''
  const { liste, aktuell, fehler } = useListe<Listenseite<Aufgabe>>(aufgabenUrl({ suche: filter.suche, sicht: filter.sicht, stand, faellig, bei: filter.bei, sortierung, seite }), blaettere, { stand: geladen, ansicht: stand })
  const [auswahl, setAuswahl] = useState<string | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [oben, setOben] = useState<'aufgabe' | 'abwesenheit' | null>(null)
  const zeilen = liste?.zeilen ?? []
  const abgeschlossen = stand === 'Abgeschlossen'

  const waehle = (id: string) => { setMeldung(null); setOben(null); setAuswahl(id) }
  const oeffneOben = (was: 'aufgabe' | 'abwesenheit') => { setMeldung(null); setAuswahl(null); setOben((alt) => (alt === was ? null : was)) }
  const wechsle = (teil: Partial<typeof filter>) => { setAuswahl(null); setze(teil) }

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Meine Aufgaben</h1>
          <p className="tw-objhead-sub">Was Sie und Ihre Rollen zu tun haben, das Dringendste zuerst</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {darf(AUFGABEN_BEARBEITEN) ? <button type="button" className="tw-btn" aria-expanded={oben === 'aufgabe'} onClick={() => oeffneOben('aufgabe')}>Aufgabe anlegen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" aria-expanded={oben === 'abwesenheit'} onClick={() => oeffneOben('abwesenheit')}>Abwesenheit</button>
          </div>
        </div>
      </header>
      <div className="tw-listbody">
        {fehler ? <MessageStrip tone="negative" title="Aufgaben nicht geladen.">{fehler}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {oben === 'aufgabe' ? (
          <Card title="Aufgabe anlegen" id="card-handaufgabe">
            <Aufgabenanlage onAbbrechen={() => setOben(null)} onFertig={({ aufgabe }) => { setOben(null); setMeldung({ tone: 'positive', title: 'Aufgabe angelegt.', text: `Bei ${zustaendigText(aufgabe)}, fällig ${fristText(aufgabe.frist)}.` }); setGeladen((n) => n + 1) }} />
          </Card>
        ) : oben === 'abwesenheit' ? <Abwesenheitskarte onSchliessen={() => setOben(null)} onGeaendert={() => setGeladen((n) => n + 1)} /> : null}
        {auswahl ? <Detail key={auswahl} id={auswahl} onSchliessen={() => setAuswahl(null)} onGetan={(aktion, text) => {
          setGeladen((n) => n + 1)
          if (aktion === 'rueckfrage') return
          setMeldung({ tone: 'positive', title: GETAN[aktion], text })
          if (aktion !== 'annehmen' && aktion !== 'kommentar') setAuswahl(null)
        }} /> : null}

        <div className="tw-filterbar" role="search">
          <Suchfeld id="au-suche" placeholder="Nummer, Text oder Person" value={filter.suche} onChange={(suche) => setze({ suche })} treffer={zeilen} aktuell={aktuell} onOeffne={(a) => waehle(a.id)} />
          <div className="tw-field">
            <label htmlFor="au-sicht" className="tw-label">Zuständig</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="au-sicht" value={filter.sicht} onChange={(e) => wechsle({ sicht: e.target.value })} eintraege={[
                { wert: 'Meine', text: 'Ich' },
                { wert: 'Gruppe', text: 'Meine Rollen, alle' },
                ...(darf('vorgang.alle.sehen') ? [{ wert: 'Alle', text: 'Alle Rollen' }] : []),
              ]} />
            </div>
          </div>
          <div className="tw-field">
            <label htmlFor="au-stand" className="tw-label">Stand</label>
            <div className="tw-control tw-control-select">
              <Auswahlliste id="au-stand" value={stand} onChange={(e) => wechsle({ stand: e.target.value })} eintraege={[
                { wert: 'Offen', text: 'Offen' },
                { wert: 'Zurueckgestellt', text: 'Zurückgestellt' },
                { wert: 'Abgeschlossen', text: 'Abgeschlossen' },
              ]} />
            </div>
          </div>
          <Faelligfilter id="au-faellig" value={faellig} disabled={stand !== 'Offen'} onChange={(f) => wechsle({ faellig: f })} />
          <Beifilter bei={filter.bei} onWeg={() => wechsle({ bei: '' })} />
          <Trefferzahl sichtbar={liste?.treffer ?? 0} gesamt={liste?.gesamt ?? null} mehrzahl="Aufgaben" einzahl="Aufgabe" />
        </div>

        <section className="tw-card" aria-labelledby="au-liste-titel">
          <h2 id="au-liste-titel" className="tw-visually-hidden">Aufgabenliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="au-liste-titel" aria-busy={!aktuell}>
              <thead>
                <tr>
                  <Sortierkopf feld={abgeschlossen ? 'erledigtAm' : 'frist'} sortierung={sortierung} onSortiere={sortiere}>{abgeschlossen ? 'Abgeschlossen' : 'Fällig'}</Sortierkopf>
                  <Sortierkopf feld="bedarf" sortierung={sortierung} onSortiere={sortiere}>Wunschtermin</Sortierkopf>
                  <Sortierkopf feld="typ" sortierung={sortierung} onSortiere={sortiere}>Aufgabe</Sortierkopf>
                  <Sortierkopf feld="schluessel" sortierung={sortierung} onSortiere={sortiere}>Objekt</Sortierkopf>
                  <Sortierkopf feld="rolle" sortierung={sortierung} onSortiere={sortiere}>Zuständig</Sortierkopf>
                  <th scope="col">Status</th>
                  <th scope="col"><span className="tw-visually-hidden">Aktion</span></th>
                </tr>
              </thead>
              <tbody>
                {zeilen.map((a) => (
                  <tr key={a.id} className={a.id === auswahl ? 'tw-row-link tw-row-selected' : 'tw-row-link'} onClick={() => waehle(a.id)}>
                    <td>
                      {abgeschlossen ? (a.erledigtAm ? zeitpunkt(a.erledigtAm) : '–') : a.ueberfaellig ? <StatusBadge tone="negative">{`überfällig, ${fristText(a.frist)}`}</StatusBadge> : fristText(a.frist)}
                    </td>
                    <td data-tag>{a.bedarf ? formatDate(a.bedarf) : '–'}</td>
                    <td className="tw-aufgabe">{a.typBezeichnung}{a.vertretung ? <> <StatusBadge tone="neutral">Vertretung</StatusBadge></> : null}{a.text ? <span className="tw-aufgabe-text">{a.text}</span> : null}</td>
                    <td className="tw-cell-wrap"><Objektlink aufgabe={a} onOpen={onOpen} /></td>
                    <td>{abgeschlossen && a.erledigtVon ? abschliesser(a) : zustaendigText(a)}</td>
                    <td>
                      <StatusBadge tone={STATUSTON[a.status]}>{STATUS_TEXT[a.status]}</StatusBadge>
                      {a.status === 'Zurueckgestellt' && a.wiedervorlageAm ? <span className="tw-muted">{` bis ${formatTag(a.wiedervorlageAm)}`}</span> : null}
                      {a.eskalationsstufe > 0 && !abgeschlossen ? <> <StatusBadge tone="negative">eskaliert</StatusBadge></> : null}
                    </td>
                    <td className="tw-end" onClick={(e) => e.stopPropagation()}>
                      <Bearbeiten aufgabe={a} abgeschlossen={abgeschlossen} onOpen={onOpen} />
                      <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${a.rueckfrage ? 'Ansehen:' : 'Mehr zu'} Aufgabe ${a.schluessel || (a.text ?? '')}`} onClick={() => waehle(a.id)}>{a.rueckfrage ? 'Ansehen' : 'Mehr'}</button>
                    </td>
                  </tr>
                ))}
                {liste && zeilen.length === 0 ? (
                  <KeineTreffer spalten={7} leer={liste.gesamt === 0} text={filter.suche ? 'Keine Aufgabe passt zur Suche.' : 'Keine Aufgabe passt zum Filter.'} onZuruecksetzen={() => zuruecksetzen({ sicht: filter.sicht, stand })}
                    leerText={stand === 'Offen' ? <NichtsZuTun fragen={filter.sicht !== 'Alle' && darf('vorgang.alle.sehen')} meine={filter.sicht === 'Meine'} /> : stand === 'Zurueckgestellt' ? 'Nichts zurückgestellt.' : 'Noch nichts abgeschlossen.'} />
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

/** Leere Liste: Haben andere Rollen Überfälliges und darf der Benutzer es sehen, sagt sie das, statt nur „nichts zu tun“. */
function NichtsZuTun({ fragen, meine }: { fragen: boolean; meine: boolean }) {
  const [andere, setAndere] = useState<number | null>(fragen ? null : 0)
  useEffect(() => {
    if (!fragen) return
    const ctrl = new AbortController()
    getAufgaben({ sicht: 'Alle', faellig: 'Ueberfaellig', groesse: 1 }, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setAndere(l.treffer) }, () => { if (!ctrl.signal.aborted) setAndere(0) })
    return () => ctrl.abort()
  }, [fragen])
  if (andere === null) return null
  if (andere === 0) return <>Nichts zu tun. Neue Aufgaben legt das System an, sobald ein Fall eintritt.</>
  return (
    <>
      {meine ? 'Für Sie ist nichts offen. ' : 'Für Ihre Rollen ist nichts offen. '}
      <a className="tw-link" href="#/aufgaben?sicht=Alle&faellig=Ueberfaellig">{andere === 1 ? 'Bei anderen ist 1 Aufgabe überfällig' : `Bei anderen sind ${formatNumber(andere, 0)} Aufgaben überfällig`}</a>
    </>
  )
}

const abschliesser = (a: Aufgabe) => (a.erledigtVon?.startsWith('system') ? 'System' : a.erledigtVon)

function Objektlink({ aufgabe, onOpen }: { aufgabe: Aufgabe; onOpen: (r: Route) => void }) {
  const ziel = aufgabenziel(aufgabe)
  if (aufgabe.objekt === '') return <>–</>
  if (aufgabe.objekt === null) return <span className="tw-muted">{`${aufgabe.schluessel} nicht mehr vorhanden`}</span>
  return ziel ? <a className="tw-link" href={hrefFor(ziel)} onClick={(e) => { e.preventDefault(); e.stopPropagation(); onOpen(ziel) }}>{aufgabe.objekt}</a> : <>{aufgabe.objekt}</>
}

/** Führt gleich dorthin, wo die Arbeit geschieht; angenommen, weitergegeben und zurückgestellt wird unter „Mehr“. */
function Bearbeiten({ aufgabe, abgeschlossen, onOpen }: { aufgabe: Aufgabe; abgeschlossen: boolean; onOpen: (r: Route) => void }) {
  const ziel = abgeschlossen || aufgabe.rueckfrage ? null : aufgabenziel(aufgabe)
  return ziel ? <a className="tw-btn tw-btn-transparent" aria-label={`Aufgabe ${aufgabe.schluessel} bearbeiten`} href={hrefFor(ziel)} onClick={(e) => { e.preventDefault(); onOpen(ziel) }}>Bearbeiten</a> : null
}

const titel = (a: Aufgabe) => [a.typBezeichnung, a.objekt ?? a.schluessel].filter(Boolean).join(': ')

type Formular = 'weitergeben' | 'zurueckstellen' | 'erledigen' | 'kommentar'
const FORMULARTITEL: Readonly<Record<Formular, string>> = { weitergeben: 'Weitergeben', zurueckstellen: 'Zurückstellen', erledigen: 'Erledigen', kommentar: 'Kommentar speichern' }

/** Gewählte Aufgabe über der Liste: worum es geht, was sie von selbst erledigt, Aktionen und Verlauf. */
function Detail({ id, onSchliessen, onGetan }: { id: string; onSchliessen: () => void; onGetan: (aktion: Aufgabenaktion | 'rueckfrage', text: string) => void }) {
  const [detail, setDetail] = useState<Aufgabendetail | null>(null)
  const [stand, setStand] = useState(0)
  const [formular, setFormular] = useState<Formular | null>(null)
  const [fehler, setFehler] = useState<{ text: string; neuLaden: boolean } | null>(null)
  const [arbeitet, setArbeitet] = useState(false)
  const [protokoll, setProtokoll] = useState(false)
  /** Entschieden, aber am Objekt ist noch etwas zu tun: Das darf der Fragende auch von Hand abschließen. */
  const [folge, setFolge] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getAufgabe(id, ctrl.signal).then((d) => { setDetail(d); setFehler(null) }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler({ text: fehlertext(e), neuLaden: false }) })
    document.getElementById('card-aufgabe')?.scrollIntoView?.({ block: 'nearest' })
    return () => ctrl.abort()
  }, [id, stand])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getAufgabenAenderungen(id, signal), [id])

  /** Feldfehler (400) gibt es an das Formular zurück, alles andere steht über den Knöpfen. */
  const tue = async (aktion: Aufgabenaktion, eingabe: Omit<Aktionseingabe, 'version'> = {}): Promise<Readonly<Record<string, string>>> => {
    if (!detail || arbeitet) return {}
    setArbeitet(true)
    setFehler(null)
    try {
      const neu = await aufgabenaktion(id, aktion, { ...eingabe, version: detail.aufgabe.version })
      setDetail(neu)
      setFormular(null)
      onGetan(aktion, titel(neu.aufgabe))
      return {}
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).some((k) => k !== 'status')) return e.fields
      setFehler({ text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
      return {}
    } finally {
      setArbeitet(false)
    }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key !== 'Escape' || e.defaultPrevented) return
    e.preventDefault()
    if (formular) setFormular(null)
    else onSchliessen()
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const a = detail?.aufgabe
  const offen = a !== undefined && a.status !== 'Erledigt' && a.status !== 'Zurueckgezogen'
  const ziel = a ? aufgabenziel(a) : null
  const bearbeitbar = detail?.bearbeitbar === true
  return (
    <Card title={a ? titel(a) : 'Aufgabe'} id="card-aufgabe" actions={<button type="button" className="tw-btn tw-btn-transparent" onClick={onSchliessen}>Schließen <span className="tw-btn-key" aria-hidden="true">Esc</span></button>}>
      <div className="tw-aufgabe-detail">
        {fehler ? (
          <MessageStrip tone="negative" title="Nicht ausgeführt." actions={fehler.neuLaden ? <button type="button" className="tw-btn" onClick={() => setStand((n) => n + 1)}>Neu laden</button> : undefined}>{fehler.text}</MessageStrip>
        ) : null}
        {!detail && !fehler ? <p className="tw-muted">Aufgabe wird geladen …</p> : null}
        {a ? (
          <>
            <div>
              {a.text && !a.rueckfrage ? <p>{a.text}</p> : null}
              <p className="tw-caption tw-muted">
                {offen ? `Fällig ${zeitpunkt(a.frist)} · Zuständig: ${zustaendigText(a)}` : `${STATUS_TEXT[a.status]}${a.erledigtAm ? ` am ${zeitpunkt(a.erledigtAm)}` : ''}${a.erledigtVon ? ` von ${abschliesser(a) ?? ''}` : ''}`}
                {offen && detail.erledigtSichSobald ? ` · Erledigt sich selbst, sobald ${folge ? 'getan ist, was unten steht' : detail.erledigtSichSobald}.` : ''}
              </p>
            </div>
            {a.rueckfrage ? <Rueckfrageteil key={a.rueckfrage} id={a.rueckfrage} onFolge={setFolge} onGeaendert={() => { setStand((n) => n + 1); onGetan('rueckfrage', '') }} /> : null}
            <div className="tw-aufgabe-knoepfe">
              {ziel ? <a className={`tw-btn${a.rueckfrage ? '' : ' tw-btn-emphasized'}`} href={hrefFor(ziel)}>{`Öffnen (${a.transaktion?.split(' ')[0] ?? ''})`}</a> : null}
              {bearbeitbar && offen ? (
                <>
                  {a.rueckfrage ? null : <button type="button" className="tw-btn" disabled={arbeitet || (a.status === 'InArbeit' && a.meine)} onClick={() => void tue('annehmen')}>Annehmen</button>}
                  <Umschalter art="weitergeben" formular={formular} onWahl={setFormular} />
                  <Umschalter art="zurueckstellen" formular={formular} onWahl={setFormular} />
                  {a.rueckfrage && !folge ? null : <Umschalter art="erledigen" formular={formular} onWahl={setFormular} text={detail.erledigtSichSobald ? 'Von Hand erledigen' : 'Erledigen'} />}
                </>
              ) : null}
              {bearbeitbar && a.status === 'Erledigt' && !a.rueckfrage ? <button type="button" className="tw-btn" disabled={arbeitet} onClick={() => void tue('oeffnen')}>Wieder öffnen</button> : null}
              {bearbeitbar && !a.rueckfrage ? <Umschalter art="kommentar" formular={formular} onWahl={setFormular} text="Kommentieren" /> : null}
            </div>
            {formular ? <Aktionsformular key={formular} id={id} art={formular} begruendung={formular === 'zurueckstellen' || (formular === 'erledigen' && detail.erledigtSichSobald !== null)} arbeitet={arbeitet} onAbbrechen={() => setFormular(null)} onTue={(e) => tue(formular, e)} /> : null}
            {detail.verlauf.length > 0 && !a.rueckfrage ? (
              <div className="tw-tabelle-region">
                <table className="tw-table" aria-label="Verlauf">
                  <thead><tr><th scope="col">Zeit</th><th scope="col">Wer</th><th scope="col">Was</th><th scope="col">Text</th></tr></thead>
                  <tbody>
                    {detail.verlauf.map((v) => (
                      <tr key={v.id}>
                        <td>{zeitpunkt(v.zeit)}</td>
                        <td className={v.vomSystem ? undefined : 'tw-mono'}>{v.vomSystem ? 'System' : v.wer}</td>
                        <td>{VERLAUF_TEXT[v.art] ?? v.art}</td>
                        <td className="tw-aufgabe">{v.text}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            ) : null}
            {a.objekt !== null ? <div><button type="button" className="tw-link" aria-expanded={protokoll} onClick={() => setProtokoll((p) => !p)}>Änderungsprotokoll</button></div> : null}
          </>
        ) : null}
      </div>
      {protokoll && a ? <Aenderungen laden={ladeAenderungen} stand={String(a.version)} /> : null}
    </Card>
  )
}

/** Die Rückfrage hinter einer Aufgabe: hier beantworten, entscheiden oder die Antwort lesen. */
function Rueckfrageteil({ id, onFolge, onGeaendert }: { id: string; onFolge: (offen: boolean) => void; onGeaendert: () => void }) {
  const [frage, setFrage] = useState<Objektfrage | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const [laden, setLaden] = useState(0)
  useEffect(() => {
    const ctrl = new AbortController()
    getObjektfrage(id, ctrl.signal).then((r) => { if (!ctrl.signal.aborted) { setFrage(r); setFehler(null) } }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    return () => ctrl.abort()
  }, [id, laden])
  const folge = Boolean(frage?.folge)
  useEffect(() => { onFolge(folge) }, [folge, onFolge])
  if (fehler) return <MessageStrip tone="negative" title="Rückfrage nicht geladen.">{fehler}</MessageStrip>
  if (!frage) return <p className="tw-muted">Rückfrage wird geladen …</p>
  const ziel = aufgabenziel(frage)
  return <Rueckfrageeintrag r={frage} onNeuLaden={() => setLaden((n) => n + 1)} onGeaendert={(r) => { setFrage(r); onGeaendert() }} folgelink={ziel && !istOffen(frage) ? <a className="tw-link" href={hrefFor(ziel)}>{frage.objekt}</a> : undefined} />
}

function Umschalter({ art, formular, onWahl, text }: { art: Formular; formular: Formular | null; onWahl: (f: Formular | null) => void; text?: string }) {
  return <button type="button" className="tw-btn" aria-expanded={formular === art} onClick={() => onWahl(formular === art ? null : art)}>{text ?? FORMULARTITEL[art]}</button>
}

/** Angaben zu einer Aktion: Empfänger, Wiedervorlage oder nur ein Text. */
function Aktionsformular({ id, art, begruendung, arbeitet, onAbbrechen, onTue }: {
  id: string
  art: Formular
  begruendung: boolean
  arbeitet: boolean
  onAbbrechen: () => void
  onTue: (e: Omit<Aktionseingabe, 'version'>) => Promise<Readonly<Record<string, string>>>
}) {
  const morgen = addDays(isoDate(new Date()), 1)
  const [text, setText] = useState('')
  const [bis, setBis] = useState(morgen)
  const [an, setAn] = useState('')
  const [empfaenger, setEmpfaenger] = useState<Empfaenger | null>(null)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  useUngesichert(text.trim() !== '')
  const pflicht = begruendung || art === 'kommentar'

  useEffect(() => {
    document.getElementById(art === 'weitergeben' ? 'au-an' : art === 'zurueckstellen' ? 'au-bis' : 'au-text')?.focus()
    if (art !== 'weitergeben') return
    const ctrl = new AbortController()
    getEmpfaenger(id, ctrl.signal).then(setEmpfaenger, (e: unknown) => { if (!ctrl.signal.aborted) setFehler({ empfaenger: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [art, id])

  const ausfuehren = async () => {
    if (arbeitet) return
    const eigene: Record<string, string> = {}
    if (art === 'weitergeben' && !an) eigene.empfaenger = 'Eine Rolle oder eine Person wählen.'
    if (pflicht && !text.trim()) eigene.kommentar = art === 'kommentar' ? 'Der Kommentar fehlt.' : 'Die Begründung fehlt.'
    const e = Object.keys(eigene).length > 0 ? eigene : await onTue({
      kommentar: text.trim() || undefined,
      ...(art === 'zurueckstellen' ? { bis } : {}),
      ...(an.startsWith('r:') ? { rolle: an.slice(2) } : an.startsWith('p:') ? { person: an.slice(2) } : {}),
    })
    if (Object.keys(e).length > 0) mitFehlerfokus(() => setFehler(e))
  }
  return (
    <form className="tw-form" aria-label={FORMULARTITEL[art]} noValidate onSubmit={(e) => { e.preventDefault(); void ausfuehren() }}>
      <div className="tw-form-grid">
        {art === 'weitergeben' ? (
          <Field id="au-an" label="An" required error={fehler.empfaenger} hint="Zur Wahl steht, wer die Aufgabe und das Objekt sehen darf">
            <Auswahlliste id="au-an" filter value={an} onChange={(e) => setAn(e.target.value)} aria-required="true" keineTreffer="Niemand gefunden." {...fieldAria('au-an', fehler.empfaenger, 'hint')} eintraege={[
              ...(empfaenger?.rollen ?? []).map((r) => ({ wert: `r:${r}`, text: r, gruppe: 'Rollen' })),
              ...(empfaenger?.personen ?? []).map((p) => ({ wert: `p:${p.id}`, text: p.name, suche: p.rollen.join(' '), gruppe: 'Personen' })),
            ]} />
          </Field>
        ) : null}
        {art === 'zurueckstellen' ? (
          <Field id="au-bis" label="Wiedervorlage am" required error={fehler.bis} hint="Bis zum Arbeitsbeginn dieses Tages ausgeblendet">
            <input id="au-bis" className="tw-input" type="date" min={morgen} value={bis} aria-required="true" onChange={(e) => setBis(e.target.value)} {...fieldAria('au-bis', fehler.bis, 'hint')} />
          </Field>
        ) : null}
        <Field id="au-text" label={art === 'kommentar' ? 'Kommentar' : begruendung ? 'Begründung' : 'Kommentar'} required={pflicht} error={fehler.kommentar}
          hint={art === 'erledigen' && begruendung ? 'Der Anlass besteht noch. Warum ist trotzdem nichts mehr zu tun?' : undefined}>
          <input id="au-text" className="tw-input" maxLength={1000} autoComplete="off" value={text} aria-required={pflicht || undefined} onChange={(e) => setText(e.target.value)}
            {...fieldAria('au-text', fehler.kommentar, art === 'erledigen' && begruendung ? 'hint' : undefined)} />
        </Field>
      </div>
      <div className="tw-form-row">
        <button type="submit" className="tw-btn tw-btn-emphasized" disabled={arbeitet}>{FORMULARTITEL[art]}</button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>Abbrechen</button>
      </div>
    </form>
  )
}
