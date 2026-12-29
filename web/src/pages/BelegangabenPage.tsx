import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import {
  BELEGANGABENFELDER, BELEGZWECK, getBelegangaben, getBelegangabenAenderungen, getBelegmuster, getBelegvorlagen, mitStufe, resetBelegangaben, STUFE, updateBelegangaben, verschiebe, WAEHLBAR,
  type Belegangabenvorlage, type Belegmuster, type Belegregel, type Belegvorlagenliste, type Stufe,
} from '../lib/belegangaben'
import { useDarf } from '../lib/berechtigungen'
import { bestaetige } from '../lib/rueckfrage'
import { feldwert, parseNumber } from '../lib/format'
import { liesToleranz, TOLERANZ_HINWEIS, getToleranzen, toleranzText, updateToleranzen, type Toleranzvorgaben } from '../lib/toleranz'
import { useFormular, useUngesichert } from '../lib/ungesichert'

const VORSCHAUPAUSE_MS = 250
const SPRACHEN = [{ wert: 'de', text: 'Deutsch' }, { wert: 'en', text: 'Englisch' }]

/**
 * Belegangaben (OMB1): was Angebot, Bestellung, Lieferschein und Rechnung zu einem Artikel nennen und ohne welche Angabe es keinen endgültigen Beleg gibt.
 * Die Vorgabe kommt mit dem Programm; gespeichert wird nur, wovon der Mandant abweicht. Das Muster rechnet der Server, auch mit ungesicherten Stufen.
 */
export function BelegangabenPage() {
  const aendern = useDarf()('material.belegangabe.aendern')
  const [liste, setListe] = useState<Belegvorlagenliste | null>(null)
  const [vorlage, setVorlage] = useState('')
  const [v, setV] = useState<Belegangabenvorlage | null>(null)
  const { form: regeln, setForm: setRegeln, laden, geaendert } = useFormular<Belegregel[]>(() => [])
  useUngesichert(geaendert)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [stand, setStand] = useState(0)

  const zeige = useCallback((x: Belegangabenvorlage) => { setV(x); laden(x.regeln) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getBelegvorlagen(ctrl.signal).then(
      (l) => { setListe(l); setVorlage((alt) => alt || (l.vorlagen.find((x) => x.vorlage === 'zuschnitt') ?? l.vorlagen[0])?.vorlage || '') },
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Belegangaben nicht geladen.', text: fehlertext(e) }) },
    )
    return () => ctrl.abort()
  }, [stand])
  useEffect(() => {
    if (!vorlage) return
    const ctrl = new AbortController()
    getBelegangaben(vorlage, ctrl.signal).then(zeige, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Vorlage nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [vorlage, zeige])

  const waehle = async (neu: string) => {
    if (neu === vorlage) return
    if (geaendert && !(await bestaetige({ titel: 'Änderungen verwerfen?', text: `Die Stufen von „${v?.bezeichnung ?? vorlage}“ sind nicht gesichert.`, aktion: 'Verwerfen' }))) return
    setMeldung(null)
    setVorlage(neu)
  }
  const ausfuehren = async (tu: (x: Belegangabenvorlage) => Promise<Belegangabenvorlage>, titel: string) => {
    if (!v || laeuft) return
    setLaeuft(true)
    try {
      zeige(await tu(v))
      setStand((s) => s + 1)
      setMeldung({ tone: 'positive', title: titel, text: 'Gilt für jeden Beleg ab jetzt; ausgegebene Belege bleiben, wie sie sind.' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 409 ? 'Nicht gesichert: Konflikt.' : 'Nicht gesichert.', text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) })
    } finally {
      setLaeuft(false)
    }
  }
  const sichern = () => { if (aendern && geaendert) void ausfuehren((x) => updateBelegangaben(x, regeln), `Belegangaben „${v?.bezeichnung ?? ''}“ gesichert.`) }
  const zuruecksetzen = async () => {
    if (v && (await bestaetige({ titel: `„${v.bezeichnung}“ auf die Vorgabe zurücksetzen?`, text: 'Alle eigenen Stufen und Reihenfolgen dieser Vorlage entfallen.', aktion: 'Zurücksetzen' }))) void ausfuehren(resetBelegangaben, `„${v.bezeichnung}“ folgt wieder der Vorgabe.`)
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !document.querySelector('dialog[open]')) { e.preventDefault(); sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeVerlauf = useCallback((signal: AbortSignal) => (vorlage ? getBelegangabenAenderungen(vorlage, signal) : Promise.resolve([])), [vorlage])
  const belegarten = liste?.belegarten ?? []

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Belegangaben</h1>
          <p className="tw-objhead-sub">Was ein Beleg zu einem Artikel nennt, je Artikelvorlage und Belegart; Fehlendes meldet das Programm vor dem Ausgeben</p>
        </div>
        {aendern ? (
          <div className="tw-objhead-actions">
            <button type="button" className="tw-btn tw-btn-emphasized" disabled={!geaendert || laeuft} onClick={sichern}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
            <button type="button" className="tw-btn" disabled={!v?.angepasst || laeuft} onClick={() => void zuruecksetzen()}>Auf Vorgabe zurücksetzen</button>
          </div>
        ) : null}
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        <div className="tw-form-row">
          <Field id="ob-vorlage" label="Artikelvorlage">
            <Auswahlliste id="ob-vorlage" wirktSofort value={vorlage} filter onChange={(e) => void waehle(e.target.value)} eintraege={(liste?.vorlagen ?? []).map((x) => ({ wert: x.vorlage, text: `${x.bezeichnung}${x.angepasst ? ' (angepasst)' : ''}` }))} />
          </Field>
          {v?.angepasst ? <StatusBadge tone="information">angepasst</StatusBadge> : null}
          {geaendert ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
        </div>
        <div className="tw-ob-raster">
          <Card title={v?.bezeichnung ?? 'Angaben'} id="card-ob-regeln">
            <div className="tw-tabelle-region">
              <table className="tw-table tw-ob-tabelle" aria-labelledby="card-ob-regeln">
                <thead><tr><th scope="col">Angabe</th><th scope="col">Zeile</th>{belegarten.map((b) => <th scope="col" key={b}>{BELEGZWECK[b] ?? b}</th>)}{aendern ? <th scope="col"><span className="tw-visually-hidden">Reihenfolge</span></th> : null}</tr></thead>
                <tbody>
                  {regeln.map((r) => (
                    <tr key={r.angabe}>
                      <th scope="row" className="tw-cell-wrap">{r.beschriftung}{r.stufen.includes('Bedingt') ? <span className="tw-caption tw-va-herkunft">bedingt: {r.bedingung}</span> : null}</th>
                      <td>{r.zeile}</td>
                      {r.stufen.map((s, i) => {
                        const art = belegarten[i] ?? ''
                        const abweichend = s !== r.vorgabe[i]
                        return (
                          <td key={art} className={abweichend ? 'tw-ob-geaendert' : undefined} title={abweichend ? `Vorgabe: ${STUFE[r.vorgabe[i] ?? 'Entfaellt']}` : undefined}>
                            {!aendern || r.fest[i] ? <span className={s === 'Entfaellt' || s === 'Intern' ? 'tw-muted' : undefined}>{STUFE[s]}{r.fest[i] && s === 'Pflicht' ? ' (fest)' : ''}</span> : (
                              <Auswahlliste zelle value={s} aria-label={`${r.beschriftung}, ${BELEGZWECK[art] ?? art}`} eintraege={WAEHLBAR.map((x) => ({ wert: x, text: STUFE[x] }))} onChange={(e) => { const wert = e.target.value; setRegeln((alt) => mitStufe(alt, r.angabe, i, wert as Stufe)) }} />
                            )}
                          </td>
                        )
                      })}
                      {aendern ? (
                        <td className="tw-nowrap tw-end">
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${r.beschriftung} weiter vorn`} onClick={() => setRegeln((alt) => verschiebe(alt, r.angabe, -1))}>↑</button>
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`${r.beschriftung} weiter hinten`} onClick={() => setRegeln((alt) => verschiebe(alt, r.angabe, 1))}>↓</button>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <p className="tw-caption">Pflicht: Ohne die Angabe gibt es keinen endgültigen Beleg. Bedingt: Pflicht nur, wenn die Bedingung zutrifft. Wenn da: wird gedruckt, fehlt aber still.</p>
          </Card>
          {v ? <Muster stand={stand} vorlage={v.vorlage} regeln={regeln} belegarten={belegarten} /> : null}
        </div>
        <Toleranzen aendern={aendern} onGesichert={() => setStand((s) => s + 1)} />
        <Aenderungen laden={ladeVerlauf} stand={`${vorlage}-${stand}`} namen={BELEGANGABENFELDER} />
      </div>
    </div>
  )
}

const GRENZE_HINWEIS = 'Millimeter über 0, höchstens 1.000.'
const LEER = { gehobelt: '', pressblank: '', laengeBreite: '', duenn: '', mittel: '', dick: '', duennBisMm: '', mittelBisMm: '' }
const grenze = (text: string): number | null => { const n = parseNumber(text); return n > 0 && n <= 1000 ? n : null }
/** Toleranzen, die ohne andere Vereinbarung gelten; an der Position lässt sich jede ändern. */
function Toleranzen({ aendern, onGesichert }: { aendern: boolean; onGesichert: () => void }) {
  const [vorgaben, setVorgaben] = useState<Toleranzvorgaben | null>(null)
  const { form, setForm, laden, geaendert } = useFormular(() => LEER)
  useUngesichert(geaendert)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const zeige = useCallback((x: Toleranzvorgaben) => { setVorgaben(x); laden({ gehobelt: toleranzText(x.gehobelt), pressblank: toleranzText(x.pressblank), laengeBreite: x.laengeBreite,
    duenn: toleranzText(x.platte.duenn), mittel: toleranzText(x.platte.mittel), dick: toleranzText(x.platte.dick), duennBisMm: feldwert(x.platte.duennBisMm), mittelBisMm: feldwert(x.platte.mittelBisMm) }) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getToleranzen(ctrl.signal).then(zeige, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Toleranzen nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [zeige])
  const [gehobelt, pressblank] = [liesToleranz(form.gehobelt), liesToleranz(form.pressblank)]
  const [duenn, mittel, dick] = [liesToleranz(form.duenn), liesToleranz(form.mittel), liesToleranz(form.dick)]
  const [duennBisMm, mittelBisMm] = [grenze(form.duennBisMm), grenze(form.mittelBisMm)]
  const platte = duenn && mittel && dick && duennBisMm && mittelBisMm && mittelBisMm > duennBisMm ? { duenn, mittel, dick, duennBisMm, mittelBisMm } : null
  const sichern = async () => {
    if (!vorgaben || !gehobelt || !pressblank || !platte || !form.laengeBreite.trim() || laeuft) return
    setLaeuft(true)
    try {
      zeige(await updateToleranzen({ gehobelt, pressblank, laengeBreite: form.laengeBreite.trim(), version: vorgaben.version, platte }))
      setMeldung({ tone: 'positive', title: 'Toleranzen gesichert.', text: 'Sie gelten für Angebote ab jetzt; ausgegebene bleiben, wie sie sind.' })
      onGesichert()
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) })
    } finally { setLaeuft(false) }
  }
  const feld = (name: keyof typeof form, label: string, fehler: string | null, unit?: string) => (
    <Field id={`ob-tol-${name}`} label={label} unit={unit} required error={vorgaben ? fehler : null}>
      <input id={`ob-tol-${name}`} className="tw-input" autoComplete="off" maxLength={name === 'laengeBreite' ? 40 : 16} readOnly={!aendern} value={form[name]} onChange={(e) => { const wert = e.target.value; setForm((alt) => ({ ...alt, [name]: wert })) }} {...fieldAria(`ob-tol-${name}`, vorgaben ? fehler : null)} />
    </Field>
  )
  return (
    <Card title="Toleranzen ohne andere Vereinbarung" id="card-ob-toleranz" actions={aendern ? <button type="button" className="tw-btn" disabled={!geaendert || laeuft || !gehobelt || !pressblank || !platte || !form.laengeBreite.trim()} onClick={() => void sichern()}>Toleranzen sichern</button> : undefined}>
      {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
      <div className="tw-form-grid">
        {feld('gehobelt', 'Dicke, gehobelter Zuschnitt', gehobelt ? null : TOLERANZ_HINWEIS, 'mm')}
        {feld('pressblank', 'Dicke, pressblank', pressblank ? null : TOLERANZ_HINWEIS, 'mm')}
        {feld('laengeBreite', 'Länge und Breite von Zuschnitten nach', form.laengeBreite.trim() ? null : 'Eine Norm angeben.')}
      </div>
      <h3 className="tw-detail-section" id="ob-tol-platte">Dicke ganzer gehobelter Platten</h3>
      <div className="tw-form-grid" role="group" aria-labelledby="ob-tol-platte">
        {feld('duennBisMm', 'Erste Stufe bis einschließlich', duennBisMm ? null : GRENZE_HINWEIS, 'mm')}
        {feld('mittelBisMm', 'Zweite Stufe bis einschließlich', !mittelBisMm ? GRENZE_HINWEIS : duennBisMm && mittelBisMm <= duennBisMm ? 'Muss über der ersten Stufe liegen.' : null, 'mm')}
        {feld('duenn', `Toleranz bis ${form.duennBisMm || '…'} mm`, duenn ? null : TOLERANZ_HINWEIS, 'mm')}
        {feld('mittel', `Toleranz über ${form.duennBisMm || '…'} bis ${form.mittelBisMm || '…'} mm`, mittel ? null : TOLERANZ_HINWEIS, 'mm')}
        {feld('dick', `Toleranz über ${form.mittelBisMm || '…'} mm`, dick ? null : TOLERANZ_HINWEIS, 'mm')}
      </div>
      <p className="tw-caption">Für Kunststoffplatten und Zuschnitte daraus. Im Angebot lässt sich jede Position anders vereinbaren.</p>
    </Card>
  )
}

/** So stünde die Position im Beleg; mit erfundenen Werten und den Stufen am Bildschirm. */
function Muster({ stand, vorlage, regeln, belegarten }: { stand: number; vorlage: string; regeln: Belegregel[]; belegarten: readonly string[] }) {
  const [zweck, setZweck] = useState('Angebot')
  const [sprache, setSprache] = useState('de')
  const [muster, setMuster] = useState<Belegmuster | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  useEffect(() => {
    if (regeln.length === 0) return
    const ctrl = new AbortController()
    const uhr = setTimeout(() => {
      getBelegmuster(vorlage, regeln, zweck, sprache === 'en', ctrl.signal).then((m) => { setMuster(m); setFehler(null) }, (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) })
    }, VORSCHAUPAUSE_MS)
    return () => { clearTimeout(uhr); ctrl.abort() }
  }, [stand, vorlage, regeln, zweck, sprache])
  return (
    <Card title="So steht es im Beleg" id="card-ob-muster">
      <div className="tw-form-row">
        <Field id="ob-zweck" label="Belegart"><Auswahlliste id="ob-zweck" value={zweck} onChange={(e) => setZweck(e.target.value)} eintraege={belegarten.map((b) => ({ wert: b, text: BELEGZWECK[b] ?? b }))} /></Field>
        <Field id="ob-sprache" label="Sprache"><Auswahlliste id="ob-sprache" value={sprache} onChange={(e) => setSprache(e.target.value)} eintraege={SPRACHEN} /></Field>
      </div>
      {fehler ? <p className="tw-msg tw-msg-error" role="alert">{fehler}</p> : null}
      <div className="tw-ob-muster" aria-live="polite" lang={sprache}>
        <p><strong>{muster?.bezeichnung}</strong></p>
        {muster?.zeilen.map((z) => <p key={z}>{z}</p>)}
      </div>
      <p className="tw-caption">Mit erfundenen Werten.</p>
    </Card>
  )
}
