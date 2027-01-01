import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Kamerascan, kameraMoeglich } from '../components/fertigung/Kamerascan'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { useScancode } from '../components/werkzeuge/useScan'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { sucheArtikelMitVorartikeln, sucheCharge, useArtikelZu } from '../lib/auswahlsuche'
import { useDarf } from '../lib/berechtigungen'
import { mitIndex, neuerSchluessel, stueck } from '../lib/fertigung'
import { mitFehlerfokus } from '../lib/fokus'
import { auftragsnummer, geordnet, getAuftragsvorschlag, getFehlerwahl, meldeBefund, REKLAMATION, SEHEN, stueckzahl, type Auftragsvorschlag, type Grundwahl, type Richtung } from '../lib/qualitaet'
import type { Route } from '../lib/router'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useUngesichert } from '../lib/ungesichert'

const ARTIKELSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Bezeichnung' }, { kopf: 'Zeichnung', gedaempft: true }]
const CHARGENSPALTEN = [{ kopf: 'Charge', mono: true }, { kopf: 'Artikel' }, { kopf: 'Rest', gedaempft: true }]
const WOHER: readonly { wert: '' | Richtung; text: string }[] = [{ wert: '', text: 'Im Haus aufgefallen' }, { wert: 'Kunde', text: 'Kunde beanstandet' }, { wert: 'Lieferant', text: 'Lieferant hat so geliefert' }]
const LEER = { fehlerart: '', menge: '', gang: '', beschreibung: '', artikel: '', index: '', charge: '', richtung: '' as '' | Richtung, partner: '', auftrag: '', fremdreferenz: '', frist: '' }
type Form = typeof LEER

/** Erfassen (QM01): Am Gerät genügen Karte scannen, Grund antippen, melden. Wer Reklamationen führt, nimmt hier auch die des Kunden oder an den Lieferanten auf. */
export function QualitaetAnlegenPage({ auftrag: vonAussen, onOpen }: { auftrag?: string; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const [gruende, setGruende] = useState<readonly Grundwahl[]>([])
  const [code, setCode] = useState(vonAussen ?? '')
  const [a, setA] = useState<Auftragsvorschlag | null>(null)
  const [form, setForm] = useState<Form>(LEER)
  const [schluessel, setSchluessel] = useState(neuerSchluessel)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [kamera, setKamera] = useState(false)
  const scanfeld = useRef<HTMLInputElement>(null)
  const artikel = useArtikelZu(form.artikel, a === null && darf('material.artikel.sehen'))
  const freigeben = useUngesichert(JSON.stringify(form) !== JSON.stringify(LEER) || a !== null)
  const setze = (teil: Partial<Form>) => { setForm((f) => ({ ...f, ...teil })); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => !(k in teil) && !(k === 'arbeitsgang' && 'gang' in teil)))) }

  useEffect(() => {
    const ctrl = new AbortController()
    getFehlerwahl(ctrl.signal).then((g) => setGruende(geordnet(g)), (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Gründe nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [])
  const suche = async (text: string) => {
    const nummer = auftragsnummer(text)
    setKamera(false)
    setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => k !== 'fertigungsauftrag')))
    if (!nummer) { setA(null); return }
    try {
      const x = await getAuftragsvorschlag(nummer)
      setA(x)
      setCode(x.nummer)
      // Gute Stück liegen meist dort, wo zuletzt gemeldet wurde.
      setForm((f) => ({ ...f, artikel: '', index: '', gang: x.arbeitsgaenge.at(-1)?.id ?? '' }))
    } catch (e) {
      setA(null)
      setFehler((f) => ({ ...f, fertigungsauftrag: e instanceof ApiError && e.status === 404 ? `Den Fertigungsauftrag ${nummer} gibt es nicht.` : fehlertext(e) }))
    }
  }
  const start = useEffectEvent(() => { if (vonAussen) void suche(vonAussen) })
  useEffect(() => { start() }, [vonAussen])
  useScancode((c) => { setCode(c); void suche(c) })

  const kunde = form.richtung === 'Kunde'
  const melden = async () => {
    if (laeuft) return
    const falsch: Record<string, string> = {}
    const menge = form.menge.trim() ? stueckzahl(form.menge) : undefined
    if (!form.fehlerart) falsch.fehlerart = 'Bitte antippen, was nicht in Ordnung ist.'
    if (menge === null) falsch.menge = 'Bitte eine ganze Zahl ab 1, oder leer lassen.'
    if (form.richtung && !form.partner) falsch.partner = kunde ? 'Bitte den Kunden wählen.' : 'Bitte den Lieferanten wählen.'
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); return }
    const text = (w: string) => w.trim() || undefined
    setLaeuft(true)
    setMeldung(null)
    try {
      const r = await meldeBefund({
        schluessel, fehlerart: form.fehlerart, menge: menge ?? undefined, beschreibung: text(form.beschreibung), fertigungsauftrag: a?.nummer ?? text(auftragsnummer(code)),
        // Was beim Kunden liegt oder vom Lieferanten kam, lässt sich an keinem Arbeitsgang sperren.
        arbeitsgang: menge && !form.richtung ? text(form.gang) : undefined, artikel: a ? undefined : text(form.artikel), index: a ? undefined : text(form.index), charge: text(form.charge),
        ...(form.richtung ? { richtung: form.richtung, partner: text(form.partner), auftrag: kunde ? text(form.auftrag) : undefined, fremdreferenz: text(form.fremdreferenz), frist: text(form.frist) } : {}),
      })
      freigeben()
      const was = form.richtung ? `Reklamation ${r.nummer} ist erfasst.` : `Befund ${r.nummer} ist gemeldet.`
      if (darf(SEHEN)) {
        meldeNachWechsel(was, r.hinweis ?? '')
        onOpen(form.richtung ? { page: 'reklamation', nummer: r.nummer } : { page: 'befund', nummer: r.nummer })
        return
      }
      setForm(LEER); setA(null); setCode(''); setSchluessel(neuerSchluessel())
      setMeldung({ tone: r.hinweis ? 'warning' : 'positive', title: was, text: r.hinweis ?? 'Der Meister sieht ihn als Aufgabe. Die Teile bitte zur Seite legen.' })
      scanfeld.current?.focus()
    } catch (e) {
      if (ungewiss(e)) setMeldung({ tone: 'warning', title: 'Keine Antwort vom Server.', text: 'Vielleicht ist es schon angekommen. Bitte noch einmal „Melden“ antippen, doppelt erfasst wird nichts.' })
      else {
        const felder = e instanceof ApiError ? e.fields : {}
        if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
        setMeldung({ tone: 'negative', title: 'Nicht gemeldet.', text: Object.values(felder).join(' ') || fehlertext(e) })
      }
    }
    setLaeuft(false)
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3' && darf(SEHEN)) { e.preventDefault(); onOpen({ page: 'qualitaetsliste' }) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void melden() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const feld = (name: 'auftrag' | 'fremdreferenz' | 'frist', label: string, x: { max?: number; hint?: string; type?: string } = {}) => (
    <Field id={`qm-${name}`} label={label} error={fehler[name]} hint={x.hint}>
      <input id={`qm-${name}`} className="tw-input" type={x.type} maxLength={x.max} autoComplete="off" value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`qm-${name}`, fehler[name], x.hint)} />
    </Field>
  )
  const indizes = artikel?.indizes ?? []
  const gaenge = form.richtung ? [] : a?.arbeitsgaenge ?? []
  return (
    <div className="tw-listpage tw-qm-melden">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">{form.richtung ? 'Reklamation erfassen' : 'Befund melden'}</h1>
          <p className="tw-objhead-sub">Karte scannen, antippen was nicht in Ordnung ist, melden</p>
        </div>
        {darf(SEHEN) ? <div className="tw-objhead-actions"><button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'qualitaetsliste' })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button></div> : null}
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip></div> : null}
      </header>
      <div className="tw-listbody">
        <Card title="Worum geht es?" id="qm-teil">
          {darf(REKLAMATION) ? (
            <fieldset className="tw-rm-toepfe tw-qm-woher"><legend className="tw-visually-hidden">Woher kommt es?</legend>
              {WOHER.map((w) => <label key={w.wert} className="tw-rm-topf"><input type="radio" name="qm-woher" checked={form.richtung === w.wert} onChange={() => setze({ richtung: w.wert, partner: '' })} />{w.text}</label>)}
            </fieldset>
          ) : null}
          <div className="tw-qm-bezug">
            <form className="tw-rm-scan" noValidate onSubmit={(e) => { e.preventDefault(); void suche(code) }}>
              <label htmlFor="qm-code" className="tw-label">{form.richtung ? 'Fertigungsauftrag, falls bekannt' : 'Auftragskarte scannen oder Nummer tippen'}</label>
              <div className="tw-rm-scanzeile">
                <input ref={scanfeld} id="qm-code" className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={60} value={code} aria-invalid={fehler.fertigungsauftrag ? true : undefined} aria-describedby={fehler.fertigungsauftrag ? 'qm-code-msg' : undefined}
                  onChange={(e) => { setCode(e.target.value); setA(null) }} onBlur={() => { if (code.trim() && !a) void suche(code) }} />
                {kameraMoeglich() ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => setKamera(true)}>Kamera</button> : null}
              </div>
              {fehler.fertigungsauftrag ? <p id="qm-code-msg" className="tw-msg tw-msg-error" role="alert">{fehler.fertigungsauftrag}</p> : null}
            </form>
            {a ? <p className="tw-qm-gefunden"><strong>{a.bezeichnung}</strong><span className="tw-caption">{[mitIndex(a.artikel, a.index), `Auftrag ${a.nummer}`].filter(Boolean).join(' · ')}</span></p> : null}
          </div>
          {kamera ? <Kamerascan onCode={(c) => { setCode(c); void suche(c) }} onAbbruch={() => setKamera(false)} /> : null}
          {!a && darf('material.artikel.sehen') ? (
            <div className="tw-form-grid tw-qm-stamm">
              <Field id="qm-artikel" label="Oder Artikel" error={fehler.artikel}><Auswahlliste id="qm-artikel" freitext lade={sucheArtikelMitVorartikeln} spalten={ARTIKELSPALTEN} value={form.artikel} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Kein Artikel gefunden." onChange={(e) => setze({ artikel: e.target.value, index: '' })} {...fieldAria('qm-artikel', fehler.artikel)} /></Field>
              <Field id="qm-index" label="Index" error={fehler.index}>
                {indizes.length > 0 ? <Auswahlliste id="qm-index" leer="Bitte wählen" value={form.index} eintraege={indizes.map((i) => ({ wert: i.index, text: i.index }))} onChange={(e) => setze({ index: e.target.value })} {...fieldAria('qm-index', fehler.index)} />
                  : <input id="qm-index" className="tw-input" autoComplete="off" maxLength={20} value={form.index} onChange={(e) => setze({ index: e.target.value })} {...fieldAria('qm-index', fehler.index)} />}
              </Field>
            </div>
          ) : null}
        </Card>
        {form.richtung ? (
          <Card title={kunde ? 'Kunde' : 'Lieferant'} id="qm-partner-karte">
            <div className="tw-form-grid">
              <Partnerwahl key={form.richtung} id="qm-partner" label={kunde ? 'Kunde' : 'Lieferant'} rolle={form.richtung === 'Kunde' ? 'Kunde' : 'Lieferant'} required value={form.partner} onChange={(partner) => setze({ partner })} error={fehler.partner} />
              {feld('fremdreferenz', kunde ? 'Deren Reklamationsnummer' : 'Lieferschein oder deren Zeichen', { max: 200 })}
              {kunde ? feld('auftrag', 'Kundenauftrag', { max: 20, hint: 'Unsere Nummer, falls bekannt' }) : null}
              {feld('frist', 'Antwort bis', { type: 'date', hint: 'Leer heißt: die eingestellte Frist' })}
            </div>
          </Card>
        ) : null}
        <Card title="Was ist nicht in Ordnung?" id="qm-was">
          <div className="tw-rm-knoepfe" role="group" aria-labelledby="qm-was" aria-describedby={fehler.fehlerart ? 'qm-fehlerart-msg' : undefined}>
            {gruende.map((g) => <button key={g.schluessel} type="button" className="tw-btn tw-rm-knopf" aria-pressed={form.fehlerart === g.schluessel} onClick={() => setze({ fehlerart: g.schluessel })}>{g.bezeichnung}</button>)}
          </div>
          {fehler.fehlerart ? <p id="qm-fehlerart-msg" className="tw-msg tw-msg-error" role="alert">{fehler.fehlerart}</p> : null}
          <form className="tw-form tw-qm-rest" aria-label="Menge und Beschreibung" noValidate onSubmit={(e) => { e.preventDefault(); void melden() }}>
            <div className="tw-form-grid">
              <label className="tw-rm-feld">Stück<input className="tw-rm-eingabe tw-rm-zahl" inputMode="numeric" autoComplete="off" maxLength={9} aria-invalid={fehler.menge ? true : undefined} aria-describedby="qm-menge-msg" value={form.menge} onChange={(e) => setze({ menge: e.target.value })} />
                <span id="qm-menge-msg" className={fehler.menge ? 'tw-msg tw-msg-error' : 'tw-msg'} role={fehler.menge ? 'alert' : undefined}>{fehler.menge ?? 'Leer lassen, wenn es noch niemand weiß'}</span></label>
              {gaenge.length > 0 && form.menge.trim() ? (
                <Field id="qm-gang" label="Sperren an Arbeitsgang" error={fehler.arbeitsgang} hint="Dort sind sie gut gemeldet und kommen in die Klärung">
                  <Auswahlliste id="qm-gang" leer="Nicht sperren, nur melden" value={form.gang} eintraege={gaenge.map((g) => ({ wert: g.id, text: `${g.nummer} ${g.bezeichnung}, ${stueck(g.gut)} gut` }))} onChange={(e) => setze({ gang: e.target.value })} {...fieldAria('qm-gang', fehler.arbeitsgang, 'hint')} />
                </Field>
              ) : null}
              {darf('material.charge.sehen') ? <Field id="qm-charge" label="Materialcharge, falls es daran liegt" error={fehler.charge}><Auswahlliste id="qm-charge" freitext lade={sucheCharge} spalten={CHARGENSPALTEN} value={form.charge} maxLength={40} placeholder="Nummer oder Suchwort" keineTreffer="Keine Charge gefunden." onChange={(e) => setze({ charge: e.target.value })} {...fieldAria('qm-charge', fehler.charge)} /></Field> : null}
              <Field id="qm-beschreibung" label="Beschreibung" wide error={fehler.beschreibung}><textarea id="qm-beschreibung" className="tw-input tw-qm-text" rows={2} maxLength={2000} placeholder="Freiwillig, z. B. Ø 25 H7 um 0,03 zu groß" value={form.beschreibung} onChange={(e) => setze({ beschreibung: e.target.value })} {...fieldAria('qm-beschreibung', fehler.beschreibung)} /></Field>
            </div>
            <button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" disabled={laeuft}>{form.richtung ? 'Reklamation anlegen' : 'Melden'}</button>
          </form>
        </Card>
      </div>
    </div>
  )
}
