import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Sortenkarte } from '../components/artikel/Sortenkarte'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import {
  createWerkstoff,
  deleteWerkstoff,
  findWerkstoff,
  getWerkstoffAenderungen,
  getWerkstoffStamm,
  leeresWerkstoffformular,
  updateWerkstoff,
  werkstoffformularAus,
  werkstoffformularAusVorlage,
  werkstoffformularZuEingabe,
  zahlText,
  type Werkstoff,
  type WerkstoffFeldfehler,
  type WerkstoffFormular,
  type WerkstoffStamm,
} from '../lib/material'
import type { Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

/** Werkstoff anlegen (MW01) bzw. ändern (MW02). Strg+S sichert, F3 führt zur Liste. */
export function WerkstoffPage({ nummer, vorlage, onOpen }: { nummer: string | null; vorlage?: string; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const nurLesen = !darf(neu ? 'material.werkstoff.anlegen' : 'material.werkstoff.aendern')
  const [stamm, setStamm] = useState<WerkstoffStamm | null>(null)
  const [w, setW] = useState<Werkstoff | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<WerkstoffFormular>(leeresWerkstoffformular)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [feldfehler, setFeldfehler] = useState<WerkstoffFeldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [sichert, setSichert] = useState(false)
  const [nichtGefunden, setNichtGefunden] = useState(false)
  const [geladen, setGeladen] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    setNichtGefunden(false)
    if (nummer === null && vorlage === undefined) {
      setW(null)
      setGeladen(null)
      laden(leeresWerkstoffformular())
      setLaedt(false)
    } else if (nummer === null || nummer !== geladen) {
      setLaedt(true)
    }
  }

  useEffect(() => {
    const ctrl = new AbortController()
    getWerkstoffStamm(ctrl.signal).then(setStamm, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Auswahllisten nicht geladen.', text: fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [])

  useEffect(() => {
    const ziel = nummer ?? vorlage
    if (ziel === undefined || (nummer !== null && nummer === geladen)) return
    const ctrl = new AbortController()
    findWerkstoff(ziel, ctrl.signal).then(
      (x) => {
        setLaedt(false)
        if (!x) {
          setNichtGefunden(true)
          setMeldung({ tone: 'negative', title: `Werkstoff ${ziel} gibt es nicht.`, text: 'Nummer prüfen oder den Werkstoff anlegen.' })
          return
        }
        if (nummer !== null) {
          setGeladen(x.nummer)
          setW(x)
          laden(werkstoffformularAus(x))
        } else {
          setW(null)
          laden(werkstoffformularAusVorlage(x))
          setMeldung({ tone: 'information', title: `Vorlage ${x.nummer}.`, text: 'Werte sind übernommen; neue Nummer und Bezeichnung eintragen.' })
        }
        setFeldfehler({})
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Werkstoff nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, vorlage, geladen, laden])

  const sichern = useCallback(async (gesperrt: boolean, erfolg: string) => {
    if (sichert || nurLesen) return
    const { eingabe, fehler } = werkstoffformularZuEingabe(form, gesperrt, w?.version ?? 0)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const x = w ? await updateWerkstoff(w.id, eingabe) : await createWerkstoff(eingabe)
      const dichteGeaendert = w !== null && w.dichteGcm3 !== x.dichteGcm3
      setGeladen(x.nummer)
      setW(x)
      laden(werkstoffformularAus(x))
      setFeldfehler({})
      setMeldung({
        tone: 'positive',
        title: `Werkstoff ${x.nummer} ${w ? erfolg : 'angelegt'}.`,
        text: dichteGeaendert && x.anzahlArtikel > 0
          ? `Dichte ${zahlText(x.dichteGcm3)} g/cm³: die berechneten Umrechnungen von ${x.anzahlArtikel} Artikeln ohne eigene Dichte sind neu gerechnet.`
          : `Dichte ${zahlText(x.dichteGcm3)} g/cm³.`,
      })
      if (!w) onOpen({ page: 'werkstoff', nummer: x.nummer }, true)
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: true })
      } else if (e instanceof ApiError && e.status === 400) {
        mitFehlerfokus(() => setFeldfehler(e.fields as WerkstoffFeldfehler))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: e.message })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [form, laden, nurLesen, onOpen, sichert, w])

  const loeschen = async () => {
    if (!w || !(await bestaetige({ titel: `Werkstoff ${w.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteWerkstoff(w.id, w.version)
      freigeben()
      meldeNachWechsel(`Werkstoff ${w.nummer} gelöscht.`)
      onOpen({ page: 'werkstoffe' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) })
    }
  }

  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern(w?.gesperrt ?? false, 'gesichert')
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'werkstoffe' })
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const setze = (feld: keyof WerkstoffFormular) => (e: { target: { value: string } }) => {
    const wert = e.target.value
    setForm((f) => ({ ...f, [feld]: wert }))
    if (feldfehler[feld]) setFeldfehler((ff) => ({ ...ff, [feld]: undefined }))
  }
  const f = (feld: keyof WerkstoffFormular) => ({ id: `mw-${feld}`, error: feldfehler[feld] })
  const wId = w?.id
  const ladeAenderungen = useCallback((signal: AbortSignal) => getWerkstoffAenderungen(wId ?? '', signal), [wId])
  const titel = neu ? 'Werkstoff anlegen' : w ? `${w.nummer} ${w.bezeichnung}` : `Werkstoff ${nummer}`
  const gruppe = stamm?.zerspanungsgruppen.find((g) => g.kennung === form.zerspanungsgruppe)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {w ? (w.gesperrt ? <StatusBadge tone="warning">Gesperrt</StatusBadge> : <StatusBadge tone="positive">Aktiv</StatusBadge>) : neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">
            {neu ? 'Werkstoff anlegen' : nurLesen ? 'Werkstoff anzeigen' : 'Werkstoff ändern'} <span className="tw-mono">{neu ? 'MW01' : 'MW02'}</span>
            {w ? ` · ${w.art} · Version ${w.version} · geändert ${formatTag(w.geaendertAm)}` : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || nichtGefunden || laedt} onClick={() => void sichern(w?.gesperrt ?? false, 'gesichert')}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {w && !nurLesen ? (
              <button type="button" className={`tw-btn ${w.gesperrt ? 'tw-btn-positive' : 'tw-btn-negative'}`} disabled={sichert} onClick={() => void sichern(!w.gesperrt, w.gesperrt ? 'freigegeben' : 'gesperrt')}>
                {w.gesperrt ? 'Freigeben' : 'Sperren'}
              </button>
            ) : null}
            {w && darf('material.werkstoff.anlegen') ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'werkstoff-anlegen', vorlage: w.nummer })}>Als Vorlage kopieren</button> : null}
            {w && darf('material.werkstoff.loeschen') ? <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'werkstoffe' })}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Dichte" value={w ? zahlText(w.dichteGcm3) : '–'} unit={w ? 'g/cm³' : undefined} emphasized />
          <Figure label="Artikel" value={w ? String(w.anzahlArtikel) : '–'} />
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setGeladen(null) }}>Neu laden</button> : undefined}>
              {meldung.text}
            </MessageStrip>
          ) : null}
          {w?.gesperrt ? <MessageStrip tone="warning" title="Gesperrt.">Für neue Artikel nicht wählbar; bestehende Artikel behalten den Werkstoff.</MessageStrip> : null}
          {nurLesen ? <MessageStrip tone="information" title="Nur Anzeige.">Für Änderungen fehlt die Berechtigung.</MessageStrip> : null}

          <form className="tw-form" aria-label="Werkstoff" onSubmit={(e) => { e.preventDefault(); void sichern(w?.gesperrt ?? false, 'gesichert') }}>
            <fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt}>
              <Card title="Grunddaten" id="card-mw-grund">
                <div className="tw-form-grid">
                  <Field {...f('nummer')} label="Nummer" required hint={neu ? 'Bis 20 Zeichen, z. B. EN AW-7075. Später nicht änderbar.' : 'Nicht änderbar.'}>
                    <input id="mw-nummer" className="tw-input tw-mono" value={form.nummer} readOnly={!neu} maxLength={20} autoComplete="off" aria-required="true" onChange={setze('nummer')} {...fieldAria('mw-nummer', feldfehler.nummer, 'hint')} />
                  </Field>
                  <Field {...f('bezeichnung')} label="Bezeichnung" required wide>
                    <input id="mw-bezeichnung" className="tw-input" value={form.bezeichnung} maxLength={80} autoComplete="off" aria-required="true" placeholder="z. B. AlZn5,5MgCu" onChange={setze('bezeichnung')} {...fieldAria('mw-bezeichnung', feldfehler.bezeichnung)} />
                  </Field>
                  <Field {...f('kurzname')} label="Kurzname" hint="üblicher Name, z. B. PE 1000">
                    <input id="mw-kurzname" className="tw-input" value={form.kurzname} maxLength={40} autoComplete="off" onChange={setze('kurzname')} {...fieldAria('mw-kurzname', feldfehler.kurzname, 'hint')} />
                  </Field>
                  <Field {...f('art')} label="Art" required>
                    <Auswahlliste id="mw-art" value={form.art} aria-required="true" onChange={setze('art')} placeholder="Art wählen …" eintraege={stamm?.arten.map((a) => ({ wert: a, text: a })) ?? []} {...fieldAria('mw-art', feldfehler.art)} />
                  </Field>
                  <Field {...f('werkstoffnummer')} label="Werkstoffnummer" hint="z. B. 3.4365">
                    <input id="mw-werkstoffnummer" className="tw-input tw-mono" value={form.werkstoffnummer} maxLength={40} autoComplete="off" onChange={setze('werkstoffnummer')} {...fieldAria('mw-werkstoffnummer', feldfehler.werkstoffnummer, 'hint')} />
                  </Field>
                  <Field {...f('norm')} label="Norm" hint="z. B. EN 573-3">
                    <input id="mw-norm" className="tw-input" value={form.norm} maxLength={60} autoComplete="off" onChange={setze('norm')} {...fieldAria('mw-norm', feldfehler.norm, 'hint')} />
                  </Field>
                </div>
              </Card>
              {form.art === 'Kunststoff' || form.sorten.length > 0 ? (
                <Sortenkarte sorten={form.sorten} fehler={feldfehler} nurLesen={nurLesen} setSorten={(sorten) => { setForm((alt) => ({ ...alt, sorten })); setFeldfehler((ff) => Object.fromEntries(Object.entries(ff).filter(([k]) => !k.startsWith('sorten')))) }} />
              ) : null}
              <Card title="Kalkulation" id="card-mw-kalk">
                <div className="tw-form-grid">
                  <Field {...f('dichteGcm3')} label="Dichte ρ" unit="g/cm³" number required hint="Für kg/m, kg/m² und kg/Stk der Halbzeuge">
                    <input id="mw-dichteGcm3" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" aria-required="true" value={form.dichteGcm3} onChange={setze('dichteGcm3')} {...fieldAria('mw-dichteGcm3', feldfehler.dichteGcm3, 'hint')} />
                  </Field>
                  <Field {...f('zerspanungsgruppe')} label="Zerspanungsgruppe" wide hint={gruppe ? `Schnittwerte der Gruppe ${gruppe.kennung} (KA11)` : 'Leer = nicht zerspanbar (z. B. Granulat)'}>
                    <Auswahlliste id="mw-zerspanungsgruppe" filter leer="Keine" keineTreffer="Keine Gruppe gefunden." value={form.zerspanungsgruppe} onChange={setze('zerspanungsgruppe')}
                      eintraege={stamm?.zerspanungsgruppen.map((g) => ({ wert: g.kennung, text: `${g.kennung} · ${g.bezeichnung}` })) ?? []} {...fieldAria('mw-zerspanungsgruppe', feldfehler.zerspanungsgruppe, 'hint')} />
                  </Field>
                </div>
                {w && w.anzahlArtikel > 0 ? (
                  <p className="tw-caption tw-card-note">Eine neue Dichte rechnet die berechneten Umrechnungen von {w.anzahlArtikel} Artikeln ohne eigene Dichte beim Sichern neu.</p>
                ) : null}
              </Card>
            </fieldset>
          </form>
          {w ? <Aenderungen laden={ladeAenderungen} stand={`${w.id}-${w.version}`} /> : null}
        </div>
      </div>
    </div>
  )
}
