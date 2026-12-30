import { useCallback, useEffect, useMemo, useState } from 'react'
import { ApiError, fehlertext } from '../../lib/api'
import { dauer, getMeldungen, klaere, MELDUNGSART, neuerSchluessel, nimmZurueck, PHASE, stueck, TOPF, zeilentext, type Fertigungsauftrag, type Gang, type Grund, type Grundart, type Meldung, type Mengenzeile, type Topf } from '../../lib/fertigung'
import { feldwert, parseNumber } from '../../lib/format'
import { zeitpunkt } from '../../lib/protokoll'
import { frageText } from '../../lib/rueckfrage'
import { Auswahlliste } from '../Auswahlliste'
import { Card } from '../Card'
import { Dialog } from '../Dialog'
import { Field, fieldAria } from '../Field'
import { MessageStrip } from '../MessageStrip'

const ZUERST = 20
const meldetext = (e: unknown) => (e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e))
const zusatz = (m: Meldung) => [m.grund, m.begruendung, m.materialgrund ? `Material: ${m.materialgrund}` : null, m.bemerkung].filter(Boolean).join(' · ')
const wahl = (gruende: readonly Grund[], art: Grundart) => gruende.filter((g) => g.art === art && !g.gesperrt).map((g) => ({ wert: g.schluessel, text: g.bezeichnung }))
const ganz = (text: string) => { const n = text.trim() ? parseNumber(text) : 0; return Number.isInteger(n) && n >= 0 ? n : NaN }

/** Falsche Menge oder Zeit der letzten Meldung: bucht die alte zurück und die richtige neu. */
function Berichtigung({ m, stand, gruende, onFertig, onAbbruch }: { m: Meldung; stand: number; gruende: readonly Grund[]; onFertig: () => void; onAbbruch: () => void }) {
  const [schluessel] = useState(neuerSchluessel)
  const [zeilen, setZeilen] = useState(() => [...m.zeilen, ...(['Gut', 'Ausschuss', 'Nacharbeit', 'Klaerung'] as const).filter((t) => !m.zeilen.some((z) => z.topf === t)).map((topf): Mengenzeile => ({ topf, menge: 0, grund: null }))].map((z) => ({ topf: z.topf, menge: feldwert(z.menge), grund: z.grund ?? '' })))
  const [min, setMin] = useState(() => feldwert(Math.round(m.dauerMin * 10) / 10))
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const setze = (i: number, teil: { menge?: string; grund?: string }) => setZeilen((alt) => alt.map((z, n) => (n === i ? { ...z, ...teil } : z)))
  const sichern = async () => {
    const mengen = zeilen.map((z) => ({ topf: z.topf, menge: ganz(z.menge), grund: z.topf === 'Gut' ? null : z.grund || null }))
    const zeit = min.trim() ? parseNumber(min) : 0
    if (mengen.some((z) => Number.isNaN(z.menge)) || Number.isNaN(zeit)) { setFehler('Mengen sind ganze Zahlen ab 0, die Zeit eine Zahl in Minuten.'); return }
    if (!grund.trim()) { setFehler('Bitte kurz angeben, warum die Meldung falsch ist.'); return }
    setLaeuft(true)
    try {
      // Unveränderte Zeit geht nicht mit, sonst ersetzte der gerundete Wert den gemessenen.
      await nimmZurueck(m.id, { schluessel, stand, grund: grund.trim(), zeilen: mengen.filter((z) => z.menge > 0), ...(min === feldwert(Math.round(m.dauerMin * 10) / 10) ? {} : { dauerMin: zeit }), mehrgrund: m.begruendung ?? undefined })
      onFertig()
    } catch (e) { setFehler(meldetext(e)); setLaeuft(false) }
  }
  return (
    <Dialog id="fa-berichtigen" titel={`Meldung an Arbeitsgang ${m.gangnummer} berichtigen`} text="Die alte Meldung bleibt als zurückgenommen stehen." onAbbruch={onAbbruch} formular>
      {fehler ? <MessageStrip tone="negative">{fehler}</MessageStrip> : null}
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); if (!laeuft) void sichern() }}>
        <table className="tw-table tw-table-form" aria-label="Richtige Mengen">
          <thead><tr><th scope="col">Topf</th><th scope="col" className="tw-end">Stück</th><th scope="col">Grund</th></tr></thead>
          <tbody>
            {zeilen.map((z, i) => (
              <tr key={i}>
                <th scope="row">{TOPF[z.topf]}</th>
                <td><input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" maxLength={10} aria-label={`Stück ${TOPF[z.topf]}`} data-startfokus={i === 0 || undefined} value={z.menge} onChange={(e) => setze(i, { menge: e.target.value })} /></td>
                <td>{z.topf === 'Gut' ? null : <Auswahlliste zelle leer="–" eintraege={wahl(gruende, z.topf)} value={z.grund} aria-label={`Grund für ${TOPF[z.topf]}`} onChange={(e) => setze(i, { grund: e.target.value })} />}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <div className="tw-form-grid">
          <Field id="fa-ber-zeit" label="Zeit" unit="min" number><input id="fa-ber-zeit" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={10} value={min} onChange={(e) => setMin(e.target.value)} /></Field>
          <Field id="fa-ber-grund" label="Warum ist die Meldung falsch?" required><input id="fa-ber-grund" className="tw-input" autoComplete="off" maxLength={500} aria-required value={grund} onChange={(e) => setGrund(e.target.value)} /></Field>
        </div>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Berichtigen</button></div>
      </form>
    </Dialog>
  )
}

/** Stück aus der Klärung entscheiden. */
export function Klaerungsdialog({ g, gruende, onFertig, onAbbruch }: { g: Gang; gruende: readonly Grund[]; onFertig: () => void; onAbbruch: () => void }) {
  const [schluessel] = useState(neuerSchluessel)
  const [topf, setTopf] = useState<Topf>('Gut')
  const [menge, setMenge] = useState(feldwert(g.mengen.klaerung))
  const [grund, setGrund] = useState('')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sichern = async () => {
    const n = ganz(menge)
    if (Number.isNaN(n) || n < 1) { setFehler('Bitte eine ganze Zahl ab 1.'); return }
    setLaeuft(true)
    try { await klaere(g.id, { schluessel, stand: g.version, topf, menge: n, grund: topf === 'Gut' ? undefined : grund || undefined }); onFertig() } catch (e) { setFehler(meldetext(e)); setLaeuft(false) }
  }
  return (
    <Dialog id="fa-klaeren" titel={`${stueck(g.mengen.klaerung)} an Arbeitsgang ${g.nummer} klären`} onAbbruch={onAbbruch} formular>
      {fehler ? <MessageStrip tone="negative">{fehler}</MessageStrip> : null}
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); if (!laeuft) void sichern() }}>
        <fieldset className="tw-checks tw-checks-compact"><legend className="tw-label">Die Teile sind</legend>
          {(['Gut', 'Ausschuss', 'Nacharbeit'] as const).map((t) => <label key={t} className="tw-check"><input type="radio" name="fa-klaer-topf" data-startfokus={t === 'Gut' || undefined} checked={topf === t} onChange={() => { setTopf(t); setGrund('') }} />{t === 'Nacharbeit' ? 'nachzuarbeiten' : t === 'Gut' ? 'gut' : 'Ausschuss'}</label>)}
        </fieldset>
        <div className="tw-form-grid">
          <Field id="fa-klaer-menge" label="Menge" unit="St" number><input id="fa-klaer-menge" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" maxLength={10} value={menge} onChange={(e) => setMenge(e.target.value)} /></Field>
          {topf === 'Gut' ? null : <Field id="fa-klaer-grund" label="Grund" required><Auswahlliste id="fa-klaer-grund" leer="Bitte wählen" eintraege={wahl(gruende, topf as Grundart)} value={grund} onChange={(e) => setGrund(e.target.value)} {...fieldAria('fa-klaer-grund')} /></Field>}
        </div>
        <div className="tw-frage-aktionen"><button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button><button type="submit" className="tw-btn tw-btn-emphasized" disabled={laeuft}>Buchen</button></div>
      </form>
    </Dialog>
  )
}

/** Rückmeldungen des Auftrags, die neueste zuerst. */
export function Meldungskarte({ a, gruende, korrigieren, onGeaendert }: { a: Fertigungsauftrag; gruende: readonly Grund[]; korrigieren: boolean; onGeaendert: (titel: string) => void }) {
  const [stand, setStand] = useState<{ meldungen: Meldung[]; fehler: string | null } | null>(null)
  const [alle, setAlle] = useState(false)
  const [offen, setOffen] = useState<Meldung | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const namen = useMemo(() => new Map(gruende.map((g) => [g.schluessel, g.bezeichnung])), [gruende])
  const versionen = a.arbeitsgaenge.map((g) => g.version).join('.')
  const lade = useCallback((signal: AbortSignal) => getMeldungen(a.nummer, signal), [a.nummer])
  useEffect(() => {
    const ctrl = new AbortController()
    lade(ctrl.signal).then((meldungen) => setStand({ meldungen, fehler: null }), (e: unknown) => { if (!ctrl.signal.aborted) setStand({ meldungen: [], fehler: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [lade, a.version, versionen])
  const gangstand = (m: Meldung) => a.arbeitsgaenge.find((g) => g.id === m.gang)?.version ?? 0
  const zurueck = async (m: Meldung) => {
    const grund = await frageText({ titel: `${MELDUNGSART[m.art]} an Arbeitsgang ${m.gangnummer} zurücknehmen`, text: 'Der Arbeitsgang steht danach wieder wie vor dieser Meldung.', aktion: 'Zurücknehmen', feld: 'Grund', maxLength: 500 })
    if (grund === null) return
    try { await nimmZurueck(m.id, { schluessel: neuerSchluessel(), stand: gangstand(m), grund }); setFehler(null); onGeaendert('Meldung zurückgenommen.') } catch (e) { setFehler(meldetext(e)) }
  }
  const meldungen = stand?.meldungen ?? []
  const melder = meldungen.some((m) => m.melder !== undefined)
  return (
    <Card title="Rückmeldungen" id="card-fa-meldungen">
      {stand?.fehler ?? fehler ? <p className="tw-msg-error" role="alert">{stand?.fehler ?? fehler}</p> : null}
      {stand && meldungen.length === 0 && !stand.fehler ? <p className="tw-muted">Noch nichts gemeldet.</p> : null}
      {meldungen.length > 0 ? (
        <div className="tw-tabelle-region">
          <table className="tw-table" aria-labelledby="card-fa-meldungen">
            <thead><tr><th scope="col">Zeit</th><th scope="col">Arbeitsgang</th><th scope="col">Meldung</th><th scope="col">Mengen</th><th scope="col" className="tw-end">Dauer</th>{melder ? <th scope="col">Von</th> : null}{korrigieren ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}</tr></thead>
            <tbody>
              {(alle ? meldungen : meldungen.slice(0, ZUERST)).map((m) => (
                <tr key={m.id} className={m.storniert ? 'tw-fa-entfaellt' : undefined}>
                  <td data-tag>{zeitpunkt(m.zeit)}</td>
                  <td className="tw-mono">{m.gangnummer}</td>
                  <td className="tw-cell-wrap">{MELDUNGSART[m.art]}{m.storniert ? ' (zurückgenommen)' : ''}{zusatz(m) ? <span className="tw-caption tw-vo-unten">{zusatz(m)}</span> : null}</td>
                  <td className="tw-cell-wrap">{zeilentext(m.zeilen, namen) || '–'}</td>
                  <td className="tw-end tw-nowrap">{m.dauerMin === 0 ? '–' : dauer(m.dauerMin)}{m.phase && m.dauerMin !== 0 ? <span className="tw-caption tw-vo-unten">{PHASE[m.phase]}</span> : null}</td>
                  {melder ? <td className="tw-cell-wrap">{m.quelle === 'Maschine' ? 'Maschine' : m.melder}{m.person ? <span className="tw-caption tw-vo-unten">{m.person}</span> : null}</td> : null}
                  {korrigieren ? <td className="tw-end tw-nowrap">{m.letzte ? <>{m.art === 'Fertig' || m.art === 'Teilmenge' ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => setOffen(m)}>Berichtigen …</button> : null}{m.art === 'Klaerung' ? null : <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void zurueck(m)}>Zurücknehmen …</button>}</> : null}</td> : null}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
      {!alle && meldungen.length > ZUERST ? <p className="tw-card-note"><button type="button" className="tw-link" onClick={() => setAlle(true)}>{`Alle ${meldungen.length} zeigen`}</button></p> : null}
      {offen ? <Berichtigung m={offen} stand={gangstand(offen)} gruende={gruende} onAbbruch={() => setOffen(null)} onFertig={() => { setOffen(null); setFehler(null); onGeaendert('Meldung berichtigt.') }} /> : null}
    </Card>
  )
}
