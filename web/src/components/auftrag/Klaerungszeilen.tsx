import { useState, type ReactNode } from 'react'
import { KLAERUNGSART, type Auftragsposition, type Klaerung, type KlaerungEingabe } from '../../lib/auftrag'
import { formatDate, formatTag } from '../../lib/datum'
import { feldwert, parseNumber } from '../../lib/format'

export interface Klaerungsrechte { av: boolean; vertrieb: boolean }
type Eintrag = Omit<KlaerungEingabe, 'position' | 'art' | 'version'>
/** Liefert die Meldung des Servers oder null, wenn es geklappt hat. */
export type Klaeren = (e: KlaerungEingabe) => Promise<string | null>

/** Punkte einer Position, die ein Mensch klärt: wer, wann, was. Jeder wird für sich gesichert. */
export function Klaerungszeilen({ p, name, rechte, offen, sperre, onKlaeren }: { p: Auftragsposition; name: string; rechte: Klaerungsrechte; offen: boolean; sperre: boolean; onKlaeren?: Klaeren }) {
  const stand = (art: Klaerung['art']) => p.klaerung.find((k) => k.art === art)
  const frage = stand('Rueckfrage')
  const fremd = stand('Fremdleistung')
  const neueFrage = offen && onKlaeren && rechte.av && (!frage || frage.erledigt)
  const zeigeFremd = fremd || (offen && onKlaeren && rechte.av)
  return (
    <div className="tw-vo-klaerung">
      {p.klaerung.filter((k) => k.art !== 'Fremdleistung').map((k) => <Punkt key={`${k.art}${k.version}`} k={k} p={p} name={name} rechte={rechte} sperre={sperre} onKlaeren={onKlaeren} />)}
      {zeigeFremd ? <Fremdleistung key={`f${fremd?.version ?? 0}`} k={fremd} p={p} name={name} aendern={Boolean(onKlaeren) && rechte.av && (offen || !fremd)} sperre={sperre} onKlaeren={onKlaeren} /> : null}
      {neueFrage ? <Rueckfrage key={`r${frage?.version ?? 0}`} version={frage?.version ?? 0} p={p} name={name} sperre={sperre} onKlaeren={onKlaeren} /> : null}
    </div>
  )
}

/** Ein Feld mit Knopf und der Meldung des Servers darunter. */
function Eingabe({ label, name, knopf, wert, setWert, sperre, onAb, mehr }: { label: string; name: string; knopf: string; wert: string; setWert: (w: string) => void; sperre: boolean; onAb: () => Promise<string | null>; mehr?: ReactNode }) {
  const [fehler, setFehler] = useState<string | null>(null)
  const sende = async () => setFehler(await onAb())
  return (
    <>
      <div className="tw-vo-grund">
        {mehr}
        <label className="tw-label">{label}<input className="tw-input-cell" autoComplete="off" maxLength={500} aria-label={`${label}, ${name}`} aria-invalid={fehler ? true : undefined} data-spalte="klaerung" value={wert} onChange={(e) => { setWert(e.target.value); setFehler(null) }}
          onKeyDown={(e) => { if (e.key === 'Enter' && !e.ctrlKey && !e.metaKey) { e.preventDefault(); void sende() } }} /></label>
        <button type="button" className="tw-btn" disabled={sperre} aria-label={`${knopf}, ${name}`} onClick={() => void sende()}>{knopf}</button>
      </div>
      {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
    </>
  )
}

const wann = (von: string | null, am: string | null) => (von ? ` (${von}${am ? `, ${formatTag(am)}` : ''})` : '')

function Punkt({ k, p, name, rechte, sperre, onKlaeren }: { k: Klaerung; p: Auftragsposition; name: string; rechte: Klaerungsrechte; sperre: boolean; onKlaeren?: Klaeren }) {
  const [text, setText] = useState('')
  const [tag, setTag] = useState(k.tag ?? '')
  const ab = async (e: Eintrag) => (onKlaeren ? await onKlaeren({ position: p.nummer, art: k.art, version: k.version, ...e }) : null)
  const vermerk = text.trim() || null
  if (k.art === 'Rueckfrage') {
    return (
      <div>
        <p className={k.erledigt ? 'tw-caption tw-va-belegzeilen' : 'tw-va-hinweis'}>{`Rückfrage${wann(k.von, k.am)}: ${k.vermerk ?? ''}`}</p>
        {k.antwort ? <p className="tw-caption tw-va-belegzeilen">{`Antwort${wann(k.antwortVon, k.antwortAm)}: ${k.antwort}`}</p> : k.erledigt ? <p className="tw-caption tw-va-belegzeilen">Hat sich ohne Antwort erledigt.</p> : null}
        {!k.erledigt && onKlaeren && rechte.vertrieb ? <Eingabe label="Antwort an die Arbeitsvorbereitung" name={name} knopf="Antworten" wert={text} setWert={setText} sperre={sperre} onAb={async () => (vermerk ? await ab({ antwort: vermerk }) : 'Bitte die Antwort eintragen.')} /> : null}
        {!k.erledigt && onKlaeren && rechte.av ? <button type="button" className="tw-link" disabled={sperre} aria-label={`Rückfrage zurückziehen, ${name}`} onClick={() => void ab({ erledigt: true })}>Rückfrage zurückziehen</button> : null}
      </div>
    )
  }
  if (k.erledigt || k.art === 'Zeugnis') {
    if (!k.erledigt) return null
    return <p className="tw-caption tw-va-belegzeilen" data-tag>{`${KLAERUNGSART[k.art]} geklärt${wann(k.von, k.am)}: ${[k.tag ? `erwartet am ${formatDate(k.tag)}` : null, k.menge === null ? null : `${feldwert(k.menge)} ${p.einheitText}`, k.vermerk].filter(Boolean).join(', ')}`}</p>
  }
  const darf = onKlaeren && (k.bei === 'Arbeitsvorbereitung' ? rechte.av : rechte.vertrieb)
  if (k.art === 'Beistellung') {
    return darf ? <Eingabe label="Menge und Absprache" name={name} knopf="Festhalten" wert={text} setWert={setText} sperre={sperre} onAb={() => ab({ erledigt: true, tag: tag || null, vermerk })}
      mehr={<label className="tw-label">Material des Kunden kommt am<input type="date" className="tw-input-cell" aria-label={`Material des Kunden kommt am, ${name}`} value={tag} onChange={(e) => setTag(e.target.value)} /></label>} /> : <p className="tw-caption tw-va-belegzeilen">Der Eingang des beigestellten Materials ist noch offen.</p>
  }
  const [label, hinweis] = k.art === 'Erstmuster' ? ['Ablauf der Bemusterung', 'Der Kunde verlangt Erstmuster vor der Serie.'] : ['Grund, warum es trotzdem geht', 'Der Kunde schließt Regenerat aus, der Artikel enthält es.']
  return darf ? <Eingabe label={label} name={name} knopf="Geklärt" wert={text} setWert={setText} sperre={sperre} onAb={() => ab({ erledigt: true, vermerk })} /> : <p className="tw-va-hinweis">{hinweis}</p>
}

function Rueckfrage({ version, p, name, sperre, onKlaeren }: { version: number; p: Auftragsposition; name: string; sperre: boolean; onKlaeren: Klaeren }) {
  const [text, setText] = useState('')
  return <Eingabe label="Rückfrage an den Vertrieb" name={name} knopf="Fragen" wert={text} setWert={setText} sperre={sperre} onAb={() => onKlaeren({ position: p.nummer, art: 'Rueckfrage', version, vermerk: text.trim() || null })} />
}

function Fremdleistung({ k, p, name, aendern, sperre, onKlaeren }: { k: Klaerung | undefined; p: Auftragsposition; name: string; aendern: boolean; sperre: boolean; onKlaeren?: Klaeren }) {
  const [text, setText] = useState(k?.vermerk ?? '')
  const [tage, setTage] = useState(k?.tage ? String(k.tage) : '')
  if (!aendern || !onKlaeren) return k ? <p className="tw-caption tw-va-belegzeilen">{`Fremdleistung${wann(k.von, k.am)}: ${[`${k.tage ?? 0} Arbeitstage zusätzlich`, k.vermerk].filter(Boolean).join(', ')}`}</p> : null
  return <Eingabe label="Fremdleistung" name={name} knopf="Festhalten" wert={text} setWert={setText} sperre={sperre}
    mehr={<label className="tw-label tw-vo-tage">Arbeitstage zusätzlich<input className="tw-input-cell tw-input-end" inputMode="numeric" autoComplete="off" maxLength={3} aria-label={`Arbeitstage zusätzlich für Fremdleistung, ${name}`} value={tage} onChange={(e) => setTage(e.target.value)} /></label>}
    onAb={async () => { const n = tage.trim() ? parseNumber(tage) : 0; return Number.isInteger(n) ? await onKlaeren({ position: p.nummer, art: 'Fremdleistung', version: k?.version ?? 0, erledigt: true, tage: n, vermerk: text.trim() || null }) : 'Bitte ganze Arbeitstage eintragen.' }} />
}
