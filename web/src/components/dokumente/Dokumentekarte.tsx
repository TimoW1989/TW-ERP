import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { useDarf } from '../../lib/berechtigungen'
import { formatTag } from '../../lib/datum'
import {
  bilanzText,
  DOKUMENTART,
  entferneDokument,
  getDokumente,
  getDokumentstamm,
  groesseText,
  inhaltUrl,
  istBeleg,
  legeAlle,
  updateDokumentart,
  type Dokument,
  type Dokumentart,
  type Dokumentliste,
  type Dokumentstamm,
  type Dokumentversion,
  type Objektbezug,
} from '../../lib/dokumente'
import { frageText } from '../../lib/rueckfrage'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { MessageStrip, type Tone } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'
import { Dateiannahme } from './Dateiannahme'
import { Dokumentansicht } from './Dokumentansicht'

const ARTEN = Object.entries(DOKUMENTART).filter(([wert]) => !istBeleg(wert as Dokumentart)).map(([wert, text]) => ({ wert, text }))
const frageGrund = (text: string) => frageText({ titel: 'Freigegebene Zeichnung ersetzen?', text: `${text} Der Grund steht dauerhaft an der neuen Version, die alte bleibt erhalten.`, aktion: 'Ersetzen', feld: 'Grund', maxLength: 200 })

/**
 * Karte „Dokumente“ für jedes Objekt, an dem Dokumente hängen können: ansehen, ablegen (ziehen, wählen, einfügen), neue Version, Art,
 * entfernen. Gesichert wird sofort, unabhängig vom Formular der Seite. Was geht, sagt der Server zum Objekt; ohne Recht fehlt die Karte.
 */
export function Dokumentekarte({ objekt, titel = 'Dokumente', id = 'card-dokumente', actions, nurLesen = false, stand = '', art = null, onAnzahl }: {
  objekt: Objektbezug
  titel?: string
  /** Eigene Id, wenn zwei Karten auf einer Seite stehen. */
  id?: string
  actions?: ReactNode
  nurLesen?: boolean
  /** Zustand des Objekts, der die Rechte ändert (z. B. Status des Index): neuer Wert lädt neu. */
  stand?: string
  /** Dokumentart neuer Dateien, wenn sie hier feststeht (z. B. Bestellung am Auftrag). */
  art?: Dokumentart | null
  /** Zahl der Dokumente nach jedem Laden, z. B. für einen Sprung im Seitenkopf (muss stabil sein). */
  onAnzahl?: (anzahl: number) => void
}) {
  const { modul, objektart, schluessel } = objekt
  if (!useDarf()('dms.dokument.sehen')) return null
  return (
    <Card title={titel} id={id} actions={actions} className="tw-dok-karte">
      <Inhalt key={`${modul}|${objektart}|${schluessel}`} objekt={objekt} nurLesen={nurLesen} stand={stand} art={art} onAnzahl={onAnzahl} />
    </Card>
  )
}

function Inhalt({ objekt: { modul, objektart, schluessel }, nurLesen, stand, art: neueArt, onAnzahl }: { objekt: Objektbezug; nurLesen: boolean; stand: string; art: Dokumentart | null; onAnzahl?: (anzahl: number) => void }) {
  const [liste, setListe] = useState<Dokumentliste | null>(null)
  const [stamm, setStamm] = useState<Dokumentstamm | null>(null)
  const [entfernte, setEntfernte] = useState(false)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState<string | null>(null)
  const [ansicht, setAnsicht] = useState<{ id: string; version: Dokumentversion } | null>(null)
  const [ueber, setUeber] = useState<string | null>(null)
  const versionswahl = useRef<HTMLInputElement>(null)
  const versionsziel = useRef<Dokument | null>(null)

  const hole = useCallback((signal?: AbortSignal) => getDokumente({ modul, objektart, schluessel }, entfernte, signal), [modul, objektart, schluessel, entfernte])
  useEffect(() => {
    const ctrl = new AbortController()
    hole(ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Dokumente nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [hole, stand])
  useEffect(() => {
    if (nurLesen) return
    const ctrl = new AbortController()
    getDokumentstamm(ctrl.signal).then(setStamm, () => undefined)
    return () => ctrl.abort()
  }, [nurLesen])

  const anzahl = liste?.dokumente.filter((d) => !d.entfernt).length
  useEffect(() => { if (anzahl !== undefined) onAnzahl?.(anzahl) }, [anzahl, onAnzahl])

  const darfAblegen = !nurLesen && (liste?.objekt.darfAblegen ?? false)
  const darfEntfernen = !nurLesen && (liste?.objekt.darfEntfernen ?? false)
  const fest = liste?.objekt.festgeschrieben ?? null
  const beschreibtTeil = (art: Dokumentart) => art === 'Zeichnung' || art === 'Step'
  /** Festgeschriebenes ändert nur, wer Indizes freigibt; einen ausgegebenen Beleg niemand. */
  const gesperrt = (d: Dokument) => istBeleg(d.art) || (fest !== null && beschreibtTeil(d.art) && !(liste?.objekt.darfFestesAendern ?? false))

  const ausfuehren = async (aktion: () => Promise<{ tone: Tone; title: string; text: string }>) => {
    setMeldung(null)
    try {
      setMeldung(await aktion())
    } catch (e) {
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Inzwischen geändert.' : 'Nicht ausgeführt.', text: fehlertext(e) })
    } finally {
      setLaeuft(null)
    }
    // Auch nach einem Fehler: der angezeigte Stand kann veraltet sein.
    await hole().then(setListe, () => undefined)
  }
  const ablegen = (dateien: File[], ziel: Dokument | null = null) => void ausfuehren(async () => {
    setLaeuft('Wird abgelegt …')
    // Eingefügt wird von überall auf der Seite: das Ergebnis soll zu sehen sein.
    document.getElementById('card-dokumente')?.scrollIntoView?.({ block: 'nearest' })
    return bilanzText(await legeAlle({ modul, objektart, schluessel }, ziel ? dateien.slice(0, 1) : dateien, {
      ziel, stamm, art: neueArt, frageGrund, onFortschritt: (nr, name) => setLaeuft(dateien.length > 1 && !ziel ? `${nr} von ${dateien.length}: ${name} …` : `${name} wird abgelegt …`),
    }))
  })
  const aendereArt = (d: Dokument, art: Dokumentart) => void ausfuehren(async () => {
    const mitGrund = async () => {
      try {
        await updateDokumentart(d, art)
        return true
      } catch (e) {
        if (!(e instanceof ApiError) || !e.fields.grund) throw e
        const grund = await frageText({ titel: `Dokumentart von ${d.dateiname} ändern?`, text: e.fields.grund, aktion: 'Ändern', feld: 'Grund', maxLength: 200 })
        if (grund === null) return false
        await updateDokumentart(d, art, grund)
        return true
      }
    }
    return await mitGrund() ? { tone: 'positive', title: `${d.dateiname} ist jetzt ${DOKUMENTART[art]}.`, text: '' } : { tone: 'information', title: 'Nichts geändert.', text: '' }
  })
  const entferne = async (d: Dokument) => {
    const grund = await frageText({ titel: `${d.dateiname} entfernen?`, text: 'Das Dokument verschwindet aus der Liste. Alle Versionen bleiben mit Grund, Name und Zeitpunkt nachvollziehbar.', aktion: 'Entfernen', feld: 'Grund', maxLength: 200 })
    if (grund !== null) void ausfuehren(async () => { await entferneDokument(d, grund); return { tone: 'positive', title: `${d.dateiname} entfernt.`, text: '' } })
  }

  const dokumente = liste?.dokumente ?? []
  const link = (d: Dokument, v: Dokumentversion, text: string) => (v.ansicht
    ? <button type="button" className="tw-link" onClick={() => setAnsicht({ id: d.id, version: v })}>{text}</button>
    : <a className="tw-link" href={inhaltUrl(d.id, v.nummer)} download={v.dateiname}>{text}</a>)
  const zeilen = dokumente.length > 0 ? (
    <ul className="tw-dok-liste" aria-label="Dokumente">
      {dokumente.map((d) => {
        const v = d.versionen[0]
        if (!v) return null
        const frei = darfAblegen && !d.entfernt && !gesperrt(d)
        return (
          <li key={d.id} className={ueber === d.id ? 'tw-dok tw-dok-ueber' : 'tw-dok'}
            onDragOver={(e) => { if (frei && e.dataTransfer.types.includes('Files')) setUeber(d.id) }}
            onDragLeave={() => setUeber((x) => (x === d.id ? null : x))}
            onDrop={(e) => {
              setUeber(null)
              if (!frei || laeuft || e.dataTransfer.files.length !== 1) return
              e.preventDefault()
              e.stopPropagation()
              ablegen([...e.dataTransfer.files], d)
            }}>
            <div className="tw-dok-name">
              {link(d, v, d.dateiname)}
              {d.entfernt ? <> <StatusBadge tone="neutral">entfernt</StatusBadge></> : null}
              <span className="tw-caption tw-dok-angaben">{`Version ${v.nummer} · ${groesseText(v.groesse)} · ${formatTag(v.abgelegtAm)} ${v.abgelegtVon}`}</span>
              {istBeleg(d.art) ? <span className="tw-caption tw-dok-angaben">Ausgegebener Beleg, unveränderlich</span> : null}
              {v.grund ? <span className="tw-caption tw-dok-angaben">{`Ersetzt: ${v.grund}`}</span> : null}
              {d.entfernt ? <span className="tw-caption tw-dok-angaben">{`Entfernt ${formatTag(d.entfernt.am)} ${d.entfernt.von}: ${d.entfernt.grund ?? ''}`}</span> : null}
              {d.versionen.length > 1 ? (
                <details className="tw-caption">
                  <summary>{d.versionen.length === 2 ? 'Eine frühere Version' : `${d.versionen.length - 1} frühere Versionen`}</summary>
                  <ul className="tw-list-plain">
                    {d.versionen.slice(1).map((x) => <li key={x.nummer}>{link(d, x, `Version ${x.nummer}`)}{` ${x.dateiname} · ${groesseText(x.groesse)} · ${formatTag(x.abgelegtAm)} ${x.abgelegtVon}${x.grund ? ` · ersetzt: ${x.grund}` : ''}`}</li>)}
                  </ul>
                </details>
              ) : null}
            </div>
            <div className="tw-dok-art">
              {frei ? <Auswahlliste zelle aria-label={`Dokumentart ${d.dateiname}`} value={d.art} disabled={laeuft !== null} onChange={(e) => { if (e.target.value !== d.art) aendereArt(d, e.target.value as Dokumentart) }} eintraege={ARTEN} />
                : <span className="tw-muted">{DOKUMENTART[d.art]}</span>}
            </div>
            <div className="tw-dok-aktionen">
              {frei ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft !== null} aria-label={`Neue Version von ${d.dateiname}`} onClick={() => { versionsziel.current = d; versionswahl.current?.click() }}>Neue Version</button> : null}
              {v.ansicht ? <a className="tw-btn tw-btn-transparent" href={inhaltUrl(d.id, v.nummer)} download={v.dateiname} aria-label={`${d.dateiname} herunterladen`}>Herunterladen</a> : null}
              {darfEntfernen && !d.entfernt && !gesperrt(d) ? <button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" disabled={laeuft !== null} aria-label={`${d.dateiname} entfernen`} onClick={() => void entferne(d)}>Entfernen</button> : null}
            </div>
          </li>
        )
      })}
    </ul>
  ) : liste ? <p className="tw-muted">Noch keine Dokumente.</p> : meldung ? null : <p className="tw-muted">Dokumente werden geladen …</p>

  return (
    <div className="tw-form">
      {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
      {darfAblegen ? (
        <Dateiannahme id="dokumente" stamm={stamm} laeuft={laeuft} onDateien={(dateien) => ablegen(dateien)}
          hinweis={dokumente.length > 0 ? 'oder hierher ziehen oder mit Strg+V einfügen; auf ein Dokument gezogen wird es dessen neue Version' : undefined}>
          {zeilen}
        </Dateiannahme>
      ) : zeilen}
      {darfAblegen ? (
        <input ref={versionswahl} type="file" hidden accept={stamm?.endungen.join(',')} aria-label="Datei für die neue Version" data-testid="dokumente-version"
          onChange={(e) => { const dateien = [...(e.target.files ?? [])]; e.target.value = ''; if (dateien.length && versionsziel.current) ablegen(dateien, versionsziel.current) }} />
      ) : null}
      {fest && dokumente.some((d) => beschreibtTeil(d.art) && !d.entfernt) ? (
        <p className="tw-caption">{`${fest}: Zeichnung und STEP sind festgeschrieben. ${liste?.objekt.darfFestesAendern && !nurLesen ? 'Ersetzen und Entfernen verlangen einen Grund; ein geänderter Stand ist ein neuer Index.' : 'Ein geänderter Stand ist ein neuer Index.'}`}</p>
      ) : null}
      {darfEntfernen ? <label className="tw-check tw-caption"><input type="checkbox" checked={entfernte} onChange={(e) => setEntfernte(e.target.checked)} /> Entfernte anzeigen</label> : null}
      {ansicht ? <Dokumentansicht id={ansicht.id} version={ansicht.version} onSchliessen={() => setAnsicht(null)} /> : null}
    </div>
  )
}
