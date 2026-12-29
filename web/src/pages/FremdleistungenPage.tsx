import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Preisdialog } from '../components/kalkulation/Preisdialog'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate } from '../lib/datum'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber } from '../lib/format'
import { createFremdart, createUebliche, deleteFremdart, deleteFremdpreis, getFremdartAenderungen, getFremdleistungen, getFremdpreisAenderungen, updateFremdart, type Fremdleistungsart, type Fremdpreiszeile } from '../lib/fremdleistungen'
import { BASIS_TEXT, preiswert, stufeText } from '../lib/kalkulationFormular'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { Field, fieldAria } from '../components/Field'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
interface Artformular { bezeichnung: string; suchbegriffe: string; gesperrt: boolean }
const artformular = (a: Fremdleistungsart | null): Artformular => ({ bezeichnung: a?.bezeichnung ?? '', suchbegriffe: a?.suchbegriffe.join(', ') ?? '', gesperrt: a?.gesperrt ?? false })

/**
 * Preise für Fremdleistungen (KA12): links die Arten (Verzinken, Eloxieren …), rechts Suchbegriffe und Preise je Lieferant. Der Fremdarbeitsgang übernimmt daraus
 * den günstigsten gültigen; gesicherte Kalkulationen behalten ihren Stand. Strg+S sichert die Art, Einfg legt einen Preis an.
 */
export function FremdleistungenPage() {
  const pflegen = useDarf()('kalkulation.fremdleistung.aendern')
  const [arten, setArten] = useState<Fremdleistungsart[] | null>(null)
  const [wahl, setWahl] = useState<string | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Artformular>(() => artformular(null))
  const [fehler, setFehler] = useState<Record<string, string>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  /** Preis im Dialog; `preis: null` = neu. */
  const [dialog, setDialog] = useState<{ preis: Fremdpreiszeile | null } | null>(null)
  const [verlauf, setVerlauf] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useUngesichert(geaendert && pflegen)
  const art = arten?.find((a) => a.kennung === wahl) ?? null

  const zeige = useCallback((l: Fremdleistungsart[], kennung: string | null) => {
    const a = l.find((x) => x.kennung === kennung) ?? l[0] ?? null
    setArten(l)
    setWahl(a?.kennung ?? null)
    laden(artformular(a))
    setFehler({})
    setVerlauf(null)
  }, [laden])
  const lade = useCallback((kennung: string | null, signal?: AbortSignal) => getFremdleistungen(signal).then((l) => zeige(l, kennung), (e: unknown) => { if (!signal?.aborted) setMeldung({ tone: 'negative', title: 'Fremdleistungen nicht geladen.', text: fehlertext(e) }) }), [zeige])
  useEffect(() => {
    const ctrl = new AbortController()
    void lade(null, ctrl.signal)
    return () => ctrl.abort()
  }, [lade])

  const mitArt = (a: Fremdleistungsart) => (arten ?? []).map((x) => (x.kennung === a.kennung ? a : x))
  const fuehreAus = async (was: string, f: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      await f()
    } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) mitFehlerfokus(() => setFehler(e.fields))
      setMeldung({ tone: 'negative', title: was, text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally {
      setLaeuft(false)
    }
  }
  const waehle = async (kennung: string) => {
    if (geaendert && !(await bestaetige({ titel: 'Änderungen verwerfen?', text: `${art?.bezeichnung ?? 'Die Fremdleistung'} ist geändert und nicht gesichert.`, aktion: 'Verwerfen' }))) return
    zeige(arten ?? [], kennung)
    setMeldung(null)
  }
  const sichern = () => fuehreAus('Nicht gesichert.', async () => {
    if (!art || !geaendert || !pflegen) return
    const a = await updateFremdart(art, { bezeichnung: form.bezeichnung.trim(), suchbegriffe: form.suchbegriffe.split(',').map((s) => s.trim()).filter(Boolean), gesperrt: form.gesperrt })
    zeige(mitArt(a), a.kennung)
    setMeldung({ tone: 'positive', title: `${a.bezeichnung} gesichert.`, text: '' })
  })
  const legeAn = async () => {
    const name = await frageText({ titel: 'Fremdleistung anlegen', text: 'Danach Suchbegriffe und Preise eintragen.', aktion: 'Anlegen', ton: 'normal', feld: 'Bezeichnung', hinweis: 'z. B. Passivieren', maxLength: 60 })
    if (name === null) return
    await fuehreAus('Nicht angelegt.', async () => {
      const a = await createFremdart(name, [name])
      zeige([...(arten ?? []), a].sort((x, y) => x.bezeichnung.localeCompare(y.bezeichnung, 'de')), a.kennung)
      setMeldung({ tone: 'positive', title: `${a.bezeichnung} angelegt.`, text: 'Suchbegriff ist vorerst die Bezeichnung.' })
    })
  }
  const loesche = async () => {
    if (!art || !(await bestaetige({ titel: `${art.bezeichnung} löschen?`, text: art.preise.length > 0 ? `Mit ${art.preise.length === 1 ? 'einem Preis' : `${art.preise.length} Preisen`}. Das lässt sich nicht rückgängig machen.` : 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    await fuehreAus('Nicht gelöscht.', async () => {
      await deleteFremdart(art)
      zeige((arten ?? []).filter((a) => a.kennung !== art.kennung), null)
      setMeldung({ tone: 'positive', title: `${art.bezeichnung} gelöscht.`, text: '' })
    })
  }
  const loeschePreis = async (p: Fremdpreiszeile) => {
    if (!art || !(await bestaetige({ titel: 'Preis löschen?', text: `${p.lieferant ?? 'Richtwert ohne Lieferant'}, Stand ${formatDate(p.stand)}. Kalkulationen behalten ihren Stand und weisen darauf hin.`, aktion: 'Löschen' }))) return
    await fuehreAus('Preis nicht gelöscht.', async () => {
      await deleteFremdpreis(p)
      setArten(mitArt({ ...art, preise: art.preise.filter((x) => x.id !== p.id) }))
      setMeldung({ tone: 'positive', title: 'Preis gelöscht.', text: '' })
    })
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (document.querySelector('dialog[open]') || !pflegen) return
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
    else if (e.key === 'Insert' && art && !e.ctrlKey && !e.shiftKey) { e.preventDefault(); setDialog({ preis: null }) }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeVerlauf = useCallback((signal: AbortSignal) => (verlauf ? getFremdpreisAenderungen(verlauf, signal) : getFremdartAenderungen(wahl ?? '', signal)), [verlauf, wahl])

  const preise = arten?.reduce((n, a) => n + a.preise.length, 0) ?? 0
  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Preise Fremdleistungen</h1>
          <p className="tw-objhead-sub">{arten ? `${arten.length} Fremdleistungen, ${preise === 1 ? 'ein Preis' : `${preise} Preise`} für die Vorkalkulation` : 'wird geladen …'}</p>
        </div>
        {pflegen ? (
          <div className="tw-objhead-actions">
            <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || !geaendert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
            <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void legeAn()}>Fremdleistung anlegen</button>
          </div>
        ) : null}
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); void lade(wahl) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
        {arten?.length === 0 ? (
          <Card title="Noch keine Fremdleistungen" id="card-fl-leer">
            <p>Bis hier etwas steht, trägt der Kalkulator Preise am Fremdarbeitsgang von Hand ein.</p>
            {pflegen ? <p><button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void fuehreAus('Nicht angelegt.', async () => { zeige(await createUebliche(), null); setMeldung({ tone: 'positive', title: 'Übliche Fremdleistungen angelegt.', text: 'Mit Suchbegriffen, noch ohne Preise.' }) })}>Übliche anlegen (Verzinken, Eloxieren, Brünieren …)</button></p> : null}
          </Card>
        ) : null}
        {arten && arten.length > 0 ? (
          <div className="tw-fl">
            <nav className="tw-card tw-fl-arten" aria-label="Fremdleistungen">
              <ul>
                {arten.map((a) => (
                  <li key={a.kennung}>
                    <button type="button" className="tw-pos-zeile" aria-current={a.kennung === wahl ? 'true' : undefined} onClick={() => void waehle(a.kennung)}>
                      <span className="tw-pos-text"><span>{a.bezeichnung}</span><span className="tw-caption">{a.gesperrt ? 'gesperrt' : a.preise.length === 0 ? 'kein Preis' : a.preise.length === 1 ? 'ein Preis' : `${a.preise.length} Preise`}</span></span>
                    </button>
                  </li>
                ))}
              </ul>
            </nav>
            {art ? (
              <div className="tw-col-main">
                <Card title={art.bezeichnung} id="card-fl-art" actions={pflegen ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void loesche()}>Löschen</button> : null}>
                  <fieldset className={pflegen ? 'tw-fieldset-plain' : 'tw-fieldset-plain tw-nur-lesen'} disabled={!pflegen}>
                    <div className="tw-fl-kopf">
                      <Field id="fl-bezeichnung" label="Bezeichnung" required error={fehler.bezeichnung}>
                        <input id="fl-bezeichnung" className="tw-input" maxLength={60} autoComplete="off" value={form.bezeichnung} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, bezeichnung: wert })) }} {...fieldAria('fl-bezeichnung', fehler.bezeichnung)} />
                      </Field>
                      <Field id="fl-suchbegriffe" label="Erkennen an" error={fehler.suchbegriffe} hint="Wortanfänge aus der Oberfläche laut Zeichnung, mit Komma getrennt">
                        <input id="fl-suchbegriffe" className="tw-input" maxLength={500} autoComplete="off" value={form.suchbegriffe} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, suchbegriffe: wert })) }} {...fieldAria('fl-suchbegriffe', fehler.suchbegriffe, 'hint')} />
                      </Field>
                      <label className="tw-check"><input type="checkbox" checked={form.gesperrt} onChange={(e) => { const angehakt = e.target.checked; setForm((f) => ({ ...f, gesperrt: angehakt })) }} />Gesperrt, nicht mehr vorschlagen</label>
                    </div>
                  </fieldset>
                </Card>
                <Card title="Preise" id="card-fl-preise" actions={pflegen ? <button type="button" className="tw-btn" onClick={() => setDialog({ preis: null })}>Preis hinzufügen <span className="tw-btn-key" aria-hidden="true">Einfg</span></button> : null}>
                  <div className="tw-tabelle-region">
                    <table className="tw-table" aria-labelledby="card-fl-preise">
                      <thead>
                        <tr>
                          <th scope="col">Lieferant</th>
                          <th scope="col">Abrechnung</th>
                          <th scope="col" className="tw-end">Preis €</th>
                          <th scope="col" className="tw-end">Mindestpreis €</th>
                          <th scope="col" className="tw-end">Transport €</th>
                          <th scope="col" className="tw-end">Lieferzeit AT</th>
                          <th scope="col">Stand</th>
                          <th scope="col"><span className="tw-visually-hidden">Befehle</span></th>
                        </tr>
                      </thead>
                      <tbody>
                        {art.preise.map((p) => (
                          <tr key={p.id}>
                            <td className="tw-cell-wrap">
                              {p.lieferant ?? 'Richtwert ohne Lieferant'}{p.lieferantennummer ? <span className="tw-mono tw-muted">{` ${p.lieferantennummer}`}</span> : null}
                              {p.bemerkung ? <span className="tw-an-zusatz">{p.bemerkung}</span> : null}
                            </td>
                            <td>{BASIS_TEXT[p.basis]}</td>
                            <td className="tw-end">
                              {p.staffel[0]?.preisEuro === undefined ? '–' : preiswert(p.staffel[0].preisEuro)}
                              {p.staffel.slice(1).map((s) => <span key={s.abMenge} className="tw-an-zusatz">{stufeText(s, p.basis)}</span>)}
                            </td>
                            <td className="tw-end">{p.mindestpreisEuro === undefined ? '–' : formatNumber(p.mindestpreisEuro)}</td>
                            <td className="tw-end">{p.transportEuro === undefined ? '–' : formatNumber(p.transportEuro)}</td>
                            <td className="tw-end">{p.lieferzeitAt ?? '–'}</td>
                            <td className="tw-cell-wrap">
                              {formatDate(p.stand)}
                              {p.gueltigAb || p.gueltigBis ? <span className="tw-an-zusatz">{[p.gueltigAb ? `ab ${formatDate(p.gueltigAb)}` : null, p.gueltigBis ? `bis ${formatDate(p.gueltigBis)}` : null].filter(Boolean).join(' ')}</span> : null}
                              {!p.gueltig ? <StatusBadge tone="warning">nicht gültig</StatusBadge> : p.alt ? <span className="tw-an-zusatz tw-an-warnung">älter als 90 Tage, prüfen</span> : null}
                            </td>
                            <td className="tw-end">
                              <button type="button" className="tw-link" aria-label={`Verlauf ${p.lieferant ?? 'Richtwert'}`} aria-pressed={verlauf === p.id} onClick={() => setVerlauf((v) => (v === p.id ? null : p.id))}>Verlauf</button>{' '}
                              {pflegen ? <><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Preis ${p.lieferant ?? 'Richtwert'} ändern`} onClick={() => setDialog({ preis: p })}>Ändern</button><button type="button" className="tw-btn tw-btn-transparent" aria-label={`Preis ${p.lieferant ?? 'Richtwert'} löschen`} onClick={() => void loeschePreis(p)}>×</button></> : null}
                            </td>
                          </tr>
                        ))}
                        {art.preise.length === 0 ? <tr><td colSpan={8} className="tw-muted">Noch kein Preis.</td></tr> : null}
                      </tbody>
                    </table>
                  </div>
                </Card>
                <Aenderungen laden={ladeVerlauf} stand={`${wahl ?? ''}-${verlauf ?? ''}-${art.version}-${art.preise.map((p) => p.version).join('.')}`} />
              </div>
            ) : null}
          </div>
        ) : null}
      </div>
      {dialog && art ? (
        <Preisdialog art={art} preis={dialog.preis} onAbbruch={() => setDialog(null)} onKonflikt={() => { setDialog(null); void lade(art.kennung) }}
          onFertig={(a) => { setArten(mitArt(a)); setDialog(null); setMeldung({ tone: 'positive', title: 'Preis gesichert.', text: 'Neue Fremdarbeitsgänge schlagen ihn vor; gesicherte Kalkulationen behalten ihren Stand.' }) }} />
      ) : null}
    </div>
  )
}
