import { useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Arbeitsgaenge } from '../components/kalkulation/Arbeitsgaenge'
import type { Fremdhilfe } from '../components/kalkulation/Arbeitsgangzeile'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { ApiError, fehlertext, getKalkulationsArbeitsplaetze, type ArbeitsplatzAuswahl } from '../lib/api'
import { createFolge, deleteFolge, folgeAusZeilen, getFolgen, getFolgenAenderungen, updateFolge, verfahrenText, zeilenAusFolge, type Arbeitsgangfolge } from '../lib/arbeitsgangfolgen'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { getFremdleistungen, type Fremdleistungsart } from '../lib/fremdleistungen'
import { leereAgZeile, stammAus, type AgZeile, type Feldfehler } from '../lib/kalkulationFormular'
import { bestaetige } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }
interface Formular { bezeichnung: string; verfahren: string; zeilen: AgZeile[] }
/** Ohne Stamm: Die Folge trägt keine Sätze. */
const formular = (f: Arbeitsgangfolge | null): Formular => (f ? { bezeichnung: f.bezeichnung, verfahren: f.verfahren ?? '', zeilen: zeilenAusFolge(f, {}) } : { bezeichnung: '', verfahren: '', zeilen: [leereAgZeile()] })
const NEU = 'neu'

/**
 * Arbeitsgangfolgen (KA14): benannte Vorlagen mit Arbeitsplatz und Richtzeiten, je Verfahren vorgeschlagen, in der Kalkulation mit F7 übernommen. Sätze und Preise
 * kommen dort immer aus dem heutigen Stamm. Strg+S sichert, Einfg fügt einen Arbeitsgang ein.
 */
export function ArbeitsgangfolgenPage() {
  const darf = useDarf()
  const pflegen = darf('kalkulation.arbeitsgangfolge.aendern')
  const mitFremd = darf('kalkulation.fremdleistung.sehen')
  const [folgen, setFolgen] = useState<Arbeitsgangfolge[] | null>(null)
  const [verfahren, setVerfahren] = useState<string[]>([])
  const [wahl, setWahl] = useState<string | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Formular>(() => formular(null))
  const [auswahl, setAuswahl] = useState<ArbeitsplatzAuswahl[]>([])
  const [arten, setArten] = useState<Fremdleistungsart[]>([])
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const folge = folgen?.find((f) => f.id === wahl) ?? null
  useUngesichert(geaendert && pflegen)

  const zeige = useCallback((l: Arbeitsgangfolge[], id: string | null) => {
    const f = l.find((x) => x.id === id) ?? (id === NEU ? null : l[0] ?? null)
    setFolgen(l)
    setWahl(f?.id ?? (id === NEU ? NEU : null))
    laden(formular(f))
    setFehler({})
  }, [laden])
  const lade = useCallback((id: string | null, signal?: AbortSignal) => getFolgen(signal).then((l) => { setVerfahren(l.verfahren); zeige(l.folgen, id) }, (e: unknown) => { if (!signal?.aborted) setMeldung({ tone: 'negative', title: 'Arbeitsgangfolgen nicht geladen.', text: fehlertext(e) }) }), [zeige])
  useEffect(() => {
    const ctrl = new AbortController()
    void lade(null, ctrl.signal)
    getKalkulationsArbeitsplaetze(ctrl.signal).then(setAuswahl, () => undefined)
    if (mitFremd) getFremdleistungen(ctrl.signal).then(setArten, () => undefined)
    return () => ctrl.abort()
  }, [lade, mitFremd])
  /** Nur Bezeichnung und Sperre: Sätze gehören nicht in die Folge. */
  const stamm = useMemo(() => Object.fromEntries(Object.entries(stammAus(auswahl)).map(([nr, s]) => [nr, { ...s, saetze: false }])), [auswahl])
  const aendern = (f: (zeilen: AgZeile[]) => AgZeile[]) => setForm((x) => ({ ...x, zeilen: f(x.zeilen) }))
  const fremdhilfe: Fremdhilfe | undefined = arten.length === 0 ? undefined : {
    arten, vorschlaege: {}, onVergleichen: () => undefined, onAngebot: () => undefined,
    onArt: (key, art) => aendern((alle) => alle.map((z) => {
      const bezeichnung = arten.find((a) => a.kennung === art)?.bezeichnung
      const vorige = arten.find((a) => a.kennung === z.fremd?.art)?.bezeichnung
      return z.key === key && z.fremd ? { ...z, bezeichnung: bezeichnung && (!z.bezeichnung.trim() || z.bezeichnung === vorige) ? bezeichnung : z.bezeichnung, fremd: { ...z.fremd, art } } : z
    })),
  }

  const gescheitert = (title: string, e: unknown) => setMeldung({ tone: 'negative', title, text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
  const sichern = async () => {
    if (laeuft || !pflegen || wahl === null || !geaendert) return
    const { zeilen, fehler: offen } = folgeAusZeilen(form.zeilen)
    if (!form.bezeichnung.trim()) offen.bezeichnung = 'Die Bezeichnung fehlt.'
    if (Object.keys(offen).length > 0) {
      mitFehlerfokus(() => setFehler(offen))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(offen).join(' ') })
      return
    }
    setLaeuft(true)
    try {
      const angabe = { bezeichnung: form.bezeichnung.trim(), verfahren: form.verfahren || null, zeilen }
      const f = folge ? await updateFolge(folge, angabe) : await createFolge(angabe)
      zeige([...(folgen ?? []).filter((x) => x.id !== f.id), f].sort((a, b) => a.bezeichnung.localeCompare(b.bezeichnung, 'de')), f.id)
      setMeldung({ tone: 'positive', title: `„${f.bezeichnung}“ gesichert.`, text: '' })
    } catch (e) {
      // Meldungen des Servers je Zeile („zeilen[1].arbeitsplatz“) gehören an die Zeile mit derselben Stelle.
      if (e instanceof ApiError) mitFehlerfokus(() => setFehler(e.fields))
      gescheitert('Nicht gesichert.', e)
    } finally {
      setLaeuft(false)
    }
  }
  const waehle = async (id: string) => {
    if (geaendert && !(await bestaetige({ titel: 'Änderungen verwerfen?', text: `${folge ? `„${folge.bezeichnung}“` : 'Die neue Folge'} ist nicht gesichert.`, aktion: 'Verwerfen' }))) return
    zeige(folgen ?? [], id)
    setMeldung(null)
  }
  const loesche = async () => {
    if (!folge || !(await bestaetige({ titel: `„${folge.bezeichnung}“ löschen?`, text: 'Kalkulationen, die sie übernommen haben, bleiben unverändert.', aktion: 'Löschen' }))) return
    try {
      await deleteFolge(folge)
      zeige((folgen ?? []).filter((f) => f.id !== folge.id), null)
      setMeldung({ tone: 'positive', title: `„${folge.bezeichnung}“ gelöscht.`, text: '' })
    } catch (e) {
      gescheitert('Nicht gelöscht.', e)
    }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && !document.querySelector('dialog[open]')) { e.preventDefault(); void sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getFolgenAenderungen(wahl ?? '', signal), [wahl])

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Arbeitsgangfolgen</h1>
          <p className="tw-objhead-sub">Vorlagen für die Kalkulation, dort mit F7 übernommen; Sätze und Preise sind immer die von heute</p>
        </div>
        {pflegen ? (
          <div className="tw-objhead-actions">
            <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || !geaendert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
            <button type="button" className="tw-btn" disabled={laeuft || folgen === null} onClick={() => void waehle(NEU)}>Folge anlegen</button>
          </div>
        ) : null}
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); void lade(wahl) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip> : null}
        {folgen?.length === 0 && wahl === null ? <p className="tw-muted">Noch keine Arbeitsgangfolge. Hier anlegen oder in einer Kalkulation „Als Folge anlegen …“ wählen.</p> : null}
        {folgen && (folgen.length > 0 || wahl !== null) ? (
          <div className="tw-fl">
            <nav className="tw-card tw-fl-arten" aria-label="Arbeitsgangfolgen">
              <ul>
                {folgen.map((f) => (
                  <li key={f.id}>
                    <button type="button" className="tw-pos-zeile" aria-current={f.id === wahl ? 'true' : undefined} onClick={() => void waehle(f.id)}>
                      <span className="tw-pos-text"><span>{f.bezeichnung}</span><span className="tw-caption">{`${verfahrenText(f.verfahren) || 'ohne Verfahren'}, ${f.zeilen.length} AG`}</span></span>
                    </button>
                  </li>
                ))}
                {wahl === NEU ? <li><button type="button" className="tw-pos-zeile" aria-current="true"><span className="tw-pos-text"><span>{form.bezeichnung.trim() || 'Neue Folge'}</span><span className="tw-caption">nicht gesichert</span></span></button></li> : null}
              </ul>
            </nav>
            {wahl !== null ? (
              <div className="tw-col-main">
                {folge && folge.hinweise.length > 0 ? <MessageStrip tone="warning" title="Nicht mehr übernehmbar.">{folge.hinweise.join(' ')}</MessageStrip> : null}
                <fieldset className={pflegen ? 'tw-fieldset-plain' : 'tw-fieldset-plain tw-nur-lesen'} disabled={!pflegen || laeuft}>
                  <Card title="Folge" id="card-folge" actions={folge && pflegen ? <button type="button" className="tw-btn tw-btn-transparent" onClick={() => void loesche()}>Löschen</button> : null}>
                    <div className="tw-form-grid">
                      <Field id="fo-bezeichnung" label="Bezeichnung" required error={fehler.bezeichnung}>
                        <input id="fo-bezeichnung" className="tw-input" maxLength={80} autoComplete="off" value={form.bezeichnung} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, bezeichnung: wert })) }} {...fieldAria('fo-bezeichnung', fehler.bezeichnung)} />
                      </Field>
                      <Field id="fo-verfahren" label="Vorschlagen für" error={fehler.verfahren} hint="Verfahren des Teils">
                        <Auswahlliste id="fo-verfahren" leer="Nicht vorschlagen" value={form.verfahren} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, verfahren: wert })) }} eintraege={verfahren.map((v) => ({ wert: v, text: verfahrenText(v) }))} {...fieldAria('fo-verfahren', fehler.verfahren, 'hint')} />
                      </Field>
                    </div>
                  </Card>
                  <Arbeitsgaenge folge zeilen={form.zeilen} aendern={aendern} stamm={stamm} auswahl={auswahl} ergebnis={null} feldfehler={fehler} details={false} nurLesen={!pflegen} tasten={!laeuft} onZeile={() => undefined} onDetail={() => undefined} fremdhilfe={fremdhilfe} />
                </fieldset>
                {folge ? <Aenderungen laden={ladeAenderungen} stand={`${folge.id}-${folge.version}`} /> : null}
              </div>
            ) : null}
          </div>
        ) : null}
      </div>
    </div>
  )
}
