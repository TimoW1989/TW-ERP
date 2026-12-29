import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import {
  einstellungsformularAus,
  einstellungZuEingabe,
  getAufgabeneinstellung,
  getAutomatiken,
  getEinstellungAenderungen,
  schalteAutomatik,
  STUFE_TEXT,
  updateAufgabeneinstellung,
  type Aufgabeneinstellung,
  type Automatik,
  type Einstellungsformular,
} from '../lib/automatiken'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { zeitpunkt } from '../lib/protokoll'
import { bestaetige } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

/** Automatiken (SM36): was das System selbst tut, je Mandant abschaltbar; darunter Zuständigkeit, Fristen und Eskalation der Aufgaben. */
export function AutomatikenPage() {
  const darf = useDarf()
  const schalten = darf('system.automatik.aendern')
  const [liste, setListe] = useState<Automatik[] | null>(null)
  const [stand, setStand] = useState(0)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [arbeitet, setArbeitet] = useState(false)

  useEffect(() => {
    const ctrl = new AbortController()
    getAutomatiken(ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Automatiken nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [stand])

  const schalte = async (a: Automatik) => {
    if (a.aktiv && !(await bestaetige({ titel: `„${a.bezeichnung}“ ausschalten?`, text: a.ruecknahme ?? 'Das System hilft an dieser Stelle dann nicht mehr.', aktion: 'Ausschalten' }))) return
    setArbeitet(true)
    try {
      const neu = await schalteAutomatik(a, !a.aktiv)
      setMeldung({ tone: 'positive', title: `„${neu.bezeichnung}“ ist ${neu.aktiv ? 'eingeschaltet' : 'ausgeschaltet'}.`, text: neu.stufe === 'Selbsttaetig' ? 'Das System zieht in wenigen Sekunden nach.' : '' })
      setStand((n) => n + 1)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht geschaltet.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally {
      setArbeitet(false)
    }
  }
  const mitVorschlaegen = liste?.some((a) => a.vorschlaege) ?? false

  return (
    <div className="tw-listpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <h1 className="tw-objhead-title">Automatiken</h1>
          <p className="tw-objhead-sub">Was das System in diesem Mandanten selbst tut. Nach außen bindet es nie: Angebote, Bestellungen und Freigaben bestätigt immer ein Mensch.</p>
        </div>
      </header>
      <div className="tw-listbody">
        {meldung ? (
          <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((n) => n + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip>
        ) : null}
        <section className="tw-card" aria-labelledby="sm-liste-titel">
          <h2 id="sm-liste-titel" className="tw-visually-hidden">Automatikliste</h2>
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="sm-liste-titel">
              <thead>
                <tr>
                  <th scope="col">Automatik</th>
                  <th scope="col">Modul</th>
                  <th scope="col">Stufe</th>
                  {mitVorschlaegen ? <th scope="col">Vorschläge</th> : null}
                  <th scope="col">Zustand</th>
                  {schalten ? <th scope="col"><span className="tw-visually-hidden">Aktion</span></th> : null}
                </tr>
              </thead>
              <tbody>
                {liste?.map((a) => (
                  <tr key={a.kennung}>
                    <td className="tw-aufgabe">{a.bezeichnung}<span className="tw-aufgabe-text">{a.beschreibung}</span></td>
                    <td>{a.modul}</td>
                    <td>{STUFE_TEXT[a.stufe]}</td>
                    {mitVorschlaegen ? <td>{a.vorschlaege ? `${a.vorschlaege.angenommen} angenommen, ${a.vorschlaege.geaendert} geändert, ${a.vorschlaege.abgelehnt} abgelehnt, ${a.vorschlaege.offen} offen` : '–'}</td> : null}
                    <td>{a.aktiv ? <StatusBadge tone="positive">ein</StatusBadge> : <StatusBadge tone="neutral">aus</StatusBadge>}</td>
                    {schalten ? (
                      <td className="tw-end"><button type="button" className="tw-btn" disabled={arbeitet} aria-label={`${a.bezeichnung} ${a.aktiv ? 'ausschalten' : 'einschalten'}`} onClick={() => void schalte(a)}>{a.aktiv ? 'Ausschalten' : 'Einschalten'}</button></td>
                    ) : null}
                  </tr>
                ))}
                {liste?.length === 0 ? <tr><td colSpan={5} className="tw-muted">Kein installiertes Modul bringt Automatiken mit.</td></tr> : null}
              </tbody>
            </table>
          </div>
        </section>
        {darf('vorgang.einstellung.aendern') ? <Aufgabenvorgaben onMeldung={setMeldung} /> : null}
      </div>
    </div>
  )
}

const LEER: Einstellungsformular = { arbeitsbeginn: '', arbeitsende: '', typen: [], eskalation: [] }

/** Wer welche Aufgaben bekommt, wie lange sie dauern dürfen und an wen es nach Fristablauf geht. */
function Aufgabenvorgaben({ onMeldung }: { onMeldung: (m: Meldung | null) => void }) {
  const [einstellung, setEinstellung] = useState<Aufgabeneinstellung | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Einstellungsformular>(() => LEER)
  useUngesichert(geaendert)
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [sichert, setSichert] = useState(false)
  const uebernimm = useEffectEvent((e: Aufgabeneinstellung) => { setEinstellung(e); laden(einstellungsformularAus(e)); setFehler({}) })
  const gescheitert = useEffectEvent((e: unknown) => onMeldung({ tone: 'negative', title: 'Vorgaben nicht geladen.', text: fehlertext(e) }))

  useEffect(() => {
    const ctrl = new AbortController()
    getAufgabeneinstellung(ctrl.signal).then((e) => uebernimm(e), (e: unknown) => { if (!ctrl.signal.aborted) gescheitert(e) })
    return () => ctrl.abort()
  }, [])

  const sichern = async () => {
    if (!einstellung || sichert) return
    const { eingabe, fehler: eigene } = einstellungZuEingabe(form, einstellung.version)
    if (Object.keys(eigene).length > 0) { mitFehlerfokus(() => setFehler(eigene)); return }
    setSichert(true)
    try {
      const neu = await updateAufgabeneinstellung(eingabe)
      setEinstellung(neu)
      laden(einstellungsformularAus(neu))
      setFehler({})
      onMeldung({ tone: 'positive', title: 'Vorgaben gesichert.', text: 'Neue Fristen gelten für neue Aufgaben; offene Aufgaben sind zur neuen Rolle umgezogen.' })
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) mitFehlerfokus(() => setFehler(e.fields))
      onMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
    } finally {
      setSichert(false)
    }
  }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  // Im Protokoll steht die Kennung des Typs; gezeigt wird sein Name.
  const typen = einstellung?.typen
  const ladeAenderungen = useCallback(async (signal: AbortSignal) => {
    const namen = new Map(typen?.map((t) => [`Aufgabentyp ${t.typ}.`, `Aufgabe „${t.bezeichnung}“.`]))
    return (await getEinstellungAenderungen(signal)).map((z) => ({ ...z, felder: z.felder.map((f) => {
      const teil = [...namen.keys()].find((k) => f.feld.startsWith(k))
      return teil ? { ...f, feld: (namen.get(teil) ?? '') + f.feld.slice(teil.length) } : f
    }) }))
  }, [typen])

  if (!einstellung) return null
  const rollen = einstellung.eskalation.map((g) => ({ wert: g.rolle, text: g.rolle }))
  const setzeTyp = (typ: string, feld: 'rolle' | 'fristStunden' | 'eskalationStunden') => (e: { target: { value: string } }) =>
    { const wert = e.target.value; setForm((f) => ({ ...f, typen: f.typen.map((t) => (t.typ === typ ? { ...t, [feld]: wert } : t)) })) }
  const stundenfeld = (typ: string, name: string, feld: 'fristStunden' | 'eskalationStunden', wert: string, was: string) => {
    const meldung = fehler[`${typ}.${feld}`]
    return (
      <>
        <input className="tw-input-cell tw-zahlfeld tw-input-end" inputMode="numeric" autoComplete="off" aria-label={`${was} ${name}`} value={wert} aria-invalid={meldung ? true : undefined} onChange={setzeTyp(typ, feld)} />
        {meldung ? <span className="tw-cell-msg" role="alert">{meldung}</span> : null}
      </>
    )
  }
  return (
    <>
      <Card title="Aufgaben: Zuständigkeit, Fristen und Eskalation" id="card-vorgaben">
        <form className="tw-form" aria-label="Vorgaben für Aufgaben" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
          {einstellung.lauffehler ? <MessageStrip tone="warning" title="Der letzte Abgleich ist teilweise gescheitert.">{`Betroffen: ${einstellung.lauffehler}. Er wird alle zehn Minuten wiederholt; Einzelheiten stehen im Protokoll des Dienstes.`}</MessageStrip> : null}
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-form" aria-label="Aufgabentypen">
              <thead>
                <tr><th scope="col">Aufgabe</th><th scope="col">Modul</th><th scope="col">Zuständige Rolle</th><th scope="col" className="tw-end">Frist (Arbeitsstunden)</th><th scope="col" className="tw-end">Eskalation nach (Arbeitsstunden, 0 = nie)</th></tr>
              </thead>
              <tbody>
                {einstellung.typen.map((t) => {
                  const f = form.typen.find((x) => x.typ === t.typ)
                  if (!f) return null
                  return (
                    <tr key={t.typ}>
                      <td>{t.bezeichnung}</td>
                      <td>{t.modul}</td>
                      <td>
                        <Auswahlliste zelle aria-label={`Rolle ${t.bezeichnung}`} value={f.rolle} onChange={setzeTyp(t.typ, 'rolle')} aria-invalid={fehler[`${t.typ}.rolle`] ? true : undefined}
                          eintraege={[...new Set([t.rolle, ...t.rollen])].map((r) => ({ wert: r, text: r }))} />
                        {fehler[`${t.typ}.rolle`] ? <span className="tw-cell-msg" role="alert">{fehler[`${t.typ}.rolle`]}</span> : null}
                      </td>
                      <td className="tw-end">{t.fristAmObjekt ? <span className="tw-muted">Termin am Objekt</span> : stundenfeld(t.typ, t.bezeichnung, 'fristStunden', f.fristStunden, 'Frist')}</td>
                      <td className="tw-end">{stundenfeld(t.typ, t.bezeichnung, 'eskalationStunden', f.eskalationStunden, 'Eskalation')}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
          <div className="tw-form-row">
            <Field id="sm-beginn" label="Arbeitsbeginn" short error={fehler.arbeitsbeginn}>
              <input id="sm-beginn" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={5} placeholder="07:00" value={form.arbeitsbeginn} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, arbeitsbeginn: wert })) }} {...fieldAria('sm-beginn', fehler.arbeitsbeginn)} />
            </Field>
            <Field id="sm-ende" label="Arbeitsende" short error={fehler.arbeitsende}>
              <input id="sm-ende" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={5} placeholder="15:00" value={form.arbeitsende} onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, arbeitsende: wert })) }} {...fieldAria('sm-ende', fehler.arbeitsende)} />
            </Field>
          </div>
          <p className="tw-caption tw-muted">In dieser Zeit laufen die Fristen, an Arbeitstagen des Betriebskalenders (SCAL). Feste Termine wie ein Prüfdatum gelten zum Arbeitsende ihres Tages.</p>
          <div className="tw-tabelle-region">
            <table className="tw-table tw-table-form" aria-label="Eskalation je Rolle">
              <thead><tr><th scope="col">Nach Fristablauf bei</th><th scope="col">geht die Aufgabe auch an</th></tr></thead>
              <tbody>
                {form.eskalation.map((g) => (
                  <tr key={g.rolle}>
                    <td>{g.rolle}</td>
                    <td>
                      <Auswahlliste zelle leer="Niemand" aria-label={`Eskalation von ${g.rolle}`} value={g.naechste} eintraege={rollen.filter((r) => r.wert !== g.rolle)}
                        onChange={(e) => { const wert = e.target.value; setForm((f) => ({ ...f, eskalation: f.eskalation.map((x) => (x.rolle === g.rolle ? { ...x, naechste: wert } : x)) })) }} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {fehler.eskalation ? <p className="tw-msg-error" role="alert">{fehler.eskalation}</p> : null}
          <div className="tw-form-row">
            <button type="submit" className="tw-btn tw-btn-emphasized" disabled={sichert}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
            {einstellung.letzterLauf ? <p className="tw-caption tw-muted">{`Fristen zuletzt geprüft: ${zeitpunkt(einstellung.letzterLauf)}`}</p> : null}
          </div>
        </form>
      </Card>
      <Aenderungen laden={ladeAenderungen} stand={String(einstellung.version)} />
    </>
  )
}
