import { useEffect, useEffectEvent, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { ApiError, fehlertext } from '../lib/api'
import { formatDate, isoDate } from '../lib/datum'
import { inhaltUrl } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import { eingabeschluessel, entscheidungstext, fragenaktion, fragestand, istOffen, meldeGelesen, TEXT_MAX, verlaufstext, werIstDran, type Antwort, type Frageaktion, type Frageoption, type Objektfrage } from '../lib/objektfragen'
import { zeitpunkt } from '../lib/protokoll'
import { bestaetige } from '../lib/rueckfrage'
import { useUngesichert } from '../lib/ungesichert'
import { Field, fieldAria } from './Field'
import { MessageStrip } from './MessageStrip'
import { StatusBadge } from './StatusBadge'

type Fehler = Readonly<Record<string, string>>

/** Meldet eine Antwort als gelesen, sobald sie wirklich auf dem Bildschirm steht, nicht schon mit dem Laden der Seite. */
function useGelesen(r: Objektfrage, onGelesen: (r: Objektfrage) => void) {
  const ort = useRef<HTMLDivElement>(null)
  const ungelesen = r.neu || r.kenntnis
  const melde = useEffectEvent(() => { meldeGelesen(r.id).then(onGelesen, () => undefined) })
  useEffect(() => {
    const ziel = ort.current
    if (!ungelesen || !ziel) return
    if (typeof IntersectionObserver === 'undefined') { melde(); return }
    const beobachter = new IntersectionObserver((e) => { if (e.some((x) => x.isIntersecting)) { beobachter.disconnect(); melde() } })
    beobachter.observe(ziel)
    return () => beobachter.disconnect()
  }, [ungelesen, r.id])
  return ort
}

/**
 * Eine Rückfrage: worum es geht, bei wem sie liegt, die Antwort und was der Benutzer jetzt tun kann. Eine Entscheidung ist ein Klick auf ihren Namen;
 * Text und Tag stehen davor. Dieselbe Darstellung am Objekt und in „Meine Aufgaben“.
 */
export function Rueckfrageeintrag({ r, onGeaendert, onNeuLaden, folgelink }: {
  r: Objektfrage
  onGeaendert: (r: Objektfrage) => void
  onNeuLaden: () => void
  /** Weg zum Objekt, wenn nach der Entscheidung dort noch etwas zu tun ist. */
  folgelink?: ReactNode
}) {
  const ort = useGelesen(r, onGeaendert)
  const [frisch] = useState(r.neu)
  const [hakt, setHakt] = useState(false)
  const [laeuft, setLaeuft] = useState(false)
  const [fehler, setFehler] = useState<{ text: string; neuLaden: boolean } | null>(null)
  const [schluessel] = useState(eingabeschluessel)
  const sende = async (aktion: Frageaktion, e: Antwort = {}): Promise<Fehler | null> => {
    if (laeuft) return {}
    setLaeuft(true)
    setFehler(null)
    try {
      onGeaendert(await fragenaktion(r, aktion, schluessel({ aktion, version: r.version, e }), e))
      setHakt(false)
      return null
    } catch (x) {
      if (x instanceof ApiError && x.status === 400 && Object.keys(x.fields).length > 0) return x.fields
      setFehler({ text: fehlertext(x), neuLaden: x instanceof ApiError && x.status === 409 })
      return {}
    } finally { setLaeuft(false) }
  }
  const ziehZurueck = async () => {
    if (await bestaetige({ titel: `Rückfrage ${r.nummer} zurückziehen?`, text: 'Niemand muss mehr antworten. Sie bleibt im Verlauf stehen.', aktion: 'Zurückziehen', ton: 'normal' })) await sende('zurueckziehen')
  }
  const stand = fragestand(r)
  const antwortet = r.darf.antworten || r.darf.ergaenzen || hakt
  const dran = werIstDran(r)
  return (
    <div className="tw-of-eintrag" ref={ort}>
      <p className="tw-of-kopf">
        <strong>{r.typBezeichnung}</strong> <StatusBadge tone={stand.ton}>{stand.text}</StatusBadge>{frisch ? <> <StatusBadge tone="information">neu</StatusBadge></> : null}
      </p>
      <p className="tw-of-text">{r.text}</p>
      {r.datum ? <p>{`${r.datumsfeld ?? 'Termin'}: ${formatDate(r.datum)}`}</p> : null}
      {r.belege.length > 0 ? <ul className="tw-list-plain" aria-label="Dokumente zur Rückfrage">{r.belege.map((b) => <li key={`${b.dokument}-${b.version}`}><a className="tw-link" href={inhaltUrl(b.dokument, b.version, true)} target="_blank" rel="noreferrer">{b.bezeichnung}</a></li>)}</ul> : null}
      <p className="tw-caption">{[r.nummer, `${r.meine ? 'von Ihnen' : `von ${r.absender}`} am ${zeitpunkt(r.erstelltAm)}`, dran].filter(Boolean).join(' · ')}</p>
      {r.status === 'Beantwortet' ? (
        <div className="tw-of-antwort">
          {r.antwort ? <p className="tw-of-text">{r.antwort}</p> : null}
          <p className="tw-caption">{`${entscheidungstext(r.entscheidung, r.entscheidungsdatum) || 'Antwort'} · ${r.beantwortetVon ?? ''}${r.beantwortetAm ? ` am ${zeitpunkt(r.beantwortetAm)}` : ''}`}</p>
          {r.folge ? <p>{`Noch zu tun: ${r.folge}`} {folgelink}</p> : null}
        </div>
      ) : r.status === 'Nachgefragt' ? <div className="tw-of-antwort"><p className="tw-of-text">{r.verlauf.findLast((b) => b.art === 'Nachgefragt')?.text}</p></div> : null}
      {fehler ? <MessageStrip tone="negative" title="Nicht gesendet." actions={fehler.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setFehler(null); onNeuLaden() }}>Neu laden</button> : undefined}>{fehler.text}</MessageStrip> : null}
      {antwortet ? <Antwortformular key={r.status} r={r} hakt={hakt} laeuft={laeuft} onSende={sende} onAbbrechen={hakt ? () => setHakt(false) : undefined} /> : null}
      {!hakt && (r.darf.uebernehmen || r.darf.zurueckziehen || (r.status === 'Beantwortet' && r.darf.nachfragen)) ? (
        <div className="tw-aufgabe-knoepfe">
          {r.darf.uebernehmen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void sende('uebernehmen')}>Ich kümmere mich</button> : null}
          {r.status === 'Beantwortet' && r.darf.nachfragen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setHakt(true)}>Nachfragen</button> : null}
          {r.darf.zurueckziehen ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void ziehZurueck()}>Zurückziehen</button> : null}
        </div>
      ) : null}
      {r.verlauf.length > 1 ? (
        <details className="tw-of-verlauf"><summary>Verlauf</summary>
          <ol className="tw-list-plain">{r.verlauf.map((b) => <li key={b.id}><span className="tw-caption">{`${zeitpunkt(b.zeit)} · ${b.wer}`}</span><br />{verlaufstext(b)}{b.text ? `: ${b.text}` : ''}</li>)}</ol>
        </details>
      ) : null}
    </div>
  )
}

/** Text, wo nötig ein Tag, und je Entscheidung ein Knopf. Was noch fehlt, sagt das Feld; der Text bleibt stehen, bis die Antwort angekommen ist. */
function Antwortformular({ r, hakt, laeuft, onSende, onAbbrechen }: {
  r: Objektfrage; hakt: boolean; laeuft: boolean; onSende: (aktion: Frageaktion, e?: Antwort) => Promise<Fehler | null>; onAbbrechen?: () => void
}) {
  const [text, setText] = useState('')
  const [datum, setDatum] = useState(r.datum ?? '')
  const [fehler, setFehler] = useState<Fehler>({})
  useUngesichert(text.trim() !== '')
  const entscheidet = r.darf.antworten && istOffen(r) && !hakt
  const mitDatum = entscheidet && r.optionen.some((o) => o.mitDatum)
  const [id, tag] = [`of-text-${r.id}`, `of-tag-${r.id}`]
  const sende = async (aktion: Frageaktion, option?: Frageoption) => {
    const x = await onSende(aktion, { ...(text.trim() ? { text: text.trim() } : {}), ...(option ? { option: option.kennung } : {}), ...(option?.mitDatum && datum ? { datum } : {}) })
    if (x === null) { setText(''); setFehler({}) } else mitFehlerfokus(() => setFehler(x))
  }
  const haupt = () => { if (hakt) void sende('nachfragen'); else if (!entscheidet || r.optionen.length === 0) void sende('antworten') }
  const onTaste = (e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); e.stopPropagation(); if (!laeuft) haupt() }
    else if (e.key === 'Escape' && onAbbrechen) { e.preventDefault(); e.stopPropagation(); onAbbrechen() }
  }
  return (
    <form className="tw-of-form" aria-label={`Antwort auf ${r.nummer}`} noValidate onKeyDown={onTaste} onSubmit={(e) => { e.preventDefault(); haupt() }}>
      <Field id={id} label={hakt ? 'Was fehlt noch?' : 'Antwort'} error={fehler.text}>
        <textarea id={id} className="tw-input" rows={2} maxLength={TEXT_MAX} value={text} onChange={(e) => setText(e.target.value)} {...fieldAria(id, fehler.text)} />
      </Field>
      {mitDatum ? (
        <Field id={tag} label="Termin" error={fehler.datum}>
          <input id={tag} className="tw-input" type="date" min={isoDate(new Date())} value={datum} onChange={(e) => setDatum(e.target.value)} {...fieldAria(tag, fehler.datum)} />
        </Field>
      ) : null}
      {fehler.option ? <p className="tw-msg tw-msg-error" role="alert">{fehler.option}</p> : null}
      <div className="tw-aufgabe-knoepfe">
        {hakt ? <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Senden</button>
          : entscheidet && r.optionen.length > 0 ? r.optionen.map((o, i) => <button key={o.kennung} type="button" className={`tw-btn${i === 0 ? ' tw-btn-emphasized' : ''}`} disabled={laeuft} onClick={() => void sende('antworten', o)}>{o.bezeichnung}</button>)
            : <button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Antworten</button>}
        {!hakt && r.darf.nachfragen && istOffen(r) ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void sende('nachfragen')}>Nachfragen</button> : null}
        {onAbbrechen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbrechen}>Abbrechen</button> : null}
      </div>
    </form>
  )
}
