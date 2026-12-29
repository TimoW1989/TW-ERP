import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useInfos } from '../components/werkzeuge/useInfos'
import { useScan } from '../components/werkzeuge/useScan'
import { ApiError, fehlertext, getArbeitsplaetze, type Arbeitsplatz } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber } from '../lib/format'
import { getWerkstoffStamm } from '../lib/material'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import {
  STANDGROESSE, ZUSTAND, aendereKomplettwerkzeug, gesendeteStelle, getKlassen, getKomponente, getKomplettwerkzeug, getKomplettwerkzeugaenderungen, leererTyp, legeKomplettwerkzeugAn, loescheKomplettwerkzeug, mass, massText, schnittwertZaehlt, stueck, stuecklistenzeileZaehlt, sucheKomponente, typAus, typZuEingabe, zeilenkey,
  type Feldfehler, type Klasse, type Komplettwerkzeug, type Typfeld,
} from '../lib/werkzeuge'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean }
const TEILSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Werkzeug' }, { kopf: 'Bestellnummer', mono: true, gedaempft: true }]
const KOMPONENTENNUMMER = /^WK-\d{6,}$/
const PLATZSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }]

/** Komplettwerkzeug anlegen (WZ11), ändern (WZ12) oder anzeigen (WZ13): Stückliste, Sollmaße, passende Maschinen und Schnittwerte. */
export function KomplettwerkzeugPage({ nummer, vorlage, nurAnzeigen, onOpen }: { nummer: string | null; vorlage?: string; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const pflegen = darf('werkzeuge.stamm.aendern')
  const nurLesen = Boolean(nurAnzeigen) || !pflegen
  const [t, setT] = useState<Komplettwerkzeug | null>(null)
  const [klassen, setKlassen] = useState<readonly Klasse[]>([])
  const [plaetze, setPlaetze] = useState<readonly Arbeitsplatz[]>([])
  const [gruppen, setGruppen] = useState<readonly { wert: string; text: string }[]>([])
  const { form, setForm, laden, gesichert, geaendert } = useFormular(leererTyp)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [laedt, setLaedt] = useState(!neu || vorlage !== undefined)
  const [fehlt, setFehlt] = useState(false)
  const [stoss, setStoss] = useState(0)

  useEffect(() => {
    if (nurLesen) return
    const ctrl = new AbortController()
    getKlassen(ctrl.signal).then(setKlassen, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Klassen nicht geladen.', text: fehlertext(e) }) })
    getArbeitsplaetze(ctrl.signal).then(setPlaetze, () => undefined)
    getWerkstoffStamm(ctrl.signal).then((s) => setGruppen(s.zerspanungsgruppen.map((g) => ({ wert: g.kennung, text: `${g.kennung} · ${g.bezeichnung}` }))), () => undefined)
    return () => ctrl.abort()
  }, [nurLesen])
  const quelle = nummer ?? vorlage
  useEffect(() => {
    if (quelle === undefined) return
    const ctrl = new AbortController()
    getKomplettwerkzeug(quelle, ctrl.signal).then((x) => {
      setLaedt(false)
      if (neu) { laden({ ...typAus(x), gesperrt: false }); return }
      setT(x)
      laden(typAus(x))
      setFehler({})
    }, (e: unknown) => {
      if (ctrl.signal.aborted) return
      setLaedt(false)
      const weg = e instanceof ApiError && e.status === 404
      setFehlt(weg)
      setMeldung({ tone: 'negative', title: weg ? `Komplettwerkzeug ${quelle} gibt es nicht.` : 'Komplettwerkzeug nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [quelle, neu, laden, stoss])
  useScan((n) => {
    // Beim Zusammenstellen kommt ein gescanntes Teil in die Stückliste.
    if (nurLesen) { onOpen({ page: 'werkzeugkomponente', nummer: n, nurAnzeigen: true }); return }
    setForm((f) => (f.stueckliste.some((z) => z.komponente === n) ? f : { ...f, stueckliste: [...f.stueckliste.filter(stuecklistenzeileZaehlt), { key: zeilenkey(), komponente: n, menge: '1' }] }))
  })

  const sichern = async () => {
    if (laeuft || laedt || nurLesen || fehlt) return
    const gesendet = form
    const { eingabe, fehler: falsch } = typZuEingabe(gesendet, t?.version ?? 0)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(falsch).join(' ') }); return }
    setLaeuft(true)
    try {
      const x = nummer === null ? await legeKomplettwerkzeugAn(eingabe) : await aendereKomplettwerkzeug(nummer, eingabe)
      if (neu) {
        freigeben()
        meldeNachWechsel(`${x.nummer} ${x.bezeichnung} angelegt.`)
        onOpen({ page: 'komplettwerkzeug', nummer: x.nummer }, true)
        return
      }
      setT(x)
      gesichert(gesendet, typAus(x))
      setFehler({})
      setMeldung({ tone: 'positive', title: `${x.nummer} gesichert.` })
    } catch (e) {
      const felder = e instanceof ApiError ? e.fields : {}
      mitFehlerfokus(() => setFehler(felder))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.keys(felder).length > 0 ? Object.values(felder).join(' ') : fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 && !neu })
    }
    setLaeuft(false)
  }
  const loesche = async () => {
    if (!t || laeuft || !(await bestaetige({ titel: `${t.nummer} ${t.bezeichnung} löschen?`, text: 'Das lässt sich nicht rückgängig machen. Die Komponenten bleiben.', aktion: 'Löschen' }))) return
    setLaeuft(true)
    try {
      await loescheKomplettwerkzeug(t)
      freigeben()
      meldeNachWechsel(`${t.nummer} gelöscht.`)
      onOpen({ page: 'komplettwerkzeuge' })
    } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e) }); setLaeuft(false) }
  }
  const liste: Route = nurAnzeigen ? { page: 'komplettwerkzeuge', nurAnzeigen } : { page: 'komplettwerkzeuge' }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const tnr = t?.nummer
  const ladeAenderungen = useCallback((signal: AbortSignal) => getKomplettwerkzeugaenderungen(tnr ?? '', signal), [tnr])

  const setze = (feld: Typfeld) => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const feld = (name: Typfeld, label: string, x: { hint?: string; required?: boolean; max?: number; wide?: boolean; unit?: string } = {}) => {
    const zahl = x.unit !== undefined
    return (
      <Field id={`kw-${name}`} label={label} error={fehler[name]} hint={x.hint} required={x.required} wide={x.wide} number={zahl} unit={x.unit || undefined}>
        <input id={`kw-${name}`} className={zahl ? 'tw-input tw-input-end' : 'tw-input'} inputMode={zahl ? 'decimal' : undefined} maxLength={x.max ?? (zahl ? 15 : 80)} autoComplete="off" aria-required={x.required || undefined} value={form[name]} onChange={setze(name)} {...fieldAria(`kw-${name}`, fehler[name], x.hint)} />
      </Field>
    )
  }
  const klasse = klassen.find((x) => x.schluessel === form.klasse)
  const art = klasse?.standgroessenart ? STANDGROESSE[klasse.standgroessenart] : null
  const setzeTeil = (key: string, teil: object) => { setForm((f) => ({ ...f, stueckliste: f.stueckliste.map((z) => (z.key === key ? { ...z, ...teil } : z)) })); setFehler({}) }
  const setzeWert = (key: string, teil: object) => { setForm((f) => ({ ...f, schnittwerte: f.schnittwerte.map((z) => (z.key === key ? { ...z, ...teil } : z)) })); setFehler({}) }
  const namen = useInfos(nurLesen ? [] : form.stueckliste.map((z) => z.komponente), KOMPONENTENNUMMER, getKomponente)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Komplettwerkzeug anlegen' : t ? `${t.nummer} ${t.bezeichnung}` : `Komplettwerkzeug ${nummer}`}</h1>
            {neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
            {t?.gesperrt ? <StatusBadge tone="neutral">Nicht mehr verwenden</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{neu ? 'Komponenten zusammenstellen, Sollmaße eintragen, sichern' : t ? [massText(t) === '–' ? null : massText(t), t.aufnahme].filter(Boolean).join(' · ') || t.klasseText : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : <button type="button" className={neu || geaendert ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || laedt} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>}
            {t && !nurLesen ? <a className="tw-btn" href={hrefFor({ page: 'komplettwerkzeug-anlegen', vorlage: t.nummer })}>Ähnliches anlegen</a> : null}
            {t && nurAnzeigen && pflegen ? <a className="tw-btn" href={hrefFor({ page: 'komplettwerkzeug', nummer: t.nummer })}>Ändern</a> : null}
            {t && !nurLesen && t.verwendung.length === 0 ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void loesche()}>Löschen</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setLaedt(true); setStoss((n) => n + 1) }}>Neu laden</button> : undefined}>{meldung.text}</MessageStrip>
          </div>
        ) : null}
      </header>
      <div className="tw-objbody">
        <div className="tw-col-main">
          {nurLesen ? (t ? <Angaben t={t} /> : null) : (
            <form className="tw-form" aria-label="Komplettwerkzeug" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
              <fieldset className="tw-fieldset-plain" disabled={laedt || fehlt || klassen.length === 0 || (neu && laeuft)}>
                <Card title="Werkzeug" id="card-kw-grund">
                  <div className="tw-form-grid">
                    <Field id="kw-klasse" label="Klasse" required error={fehler.klasse} hint={klasse ? undefined : 'Danach richtet sich auch die Nummer'}>
                      <Auswahlliste id="kw-klasse" filter leer={form.klasse ? undefined : 'Bitte wählen'} keineTreffer="Keine Klasse gefunden." aria-required="true" value={form.klasse} onChange={setze('klasse')}
                        eintraege={klassen.filter((x) => !x.gesperrt || x.schluessel === form.klasse).map((x) => ({ wert: x.schluessel, text: x.bezeichnung }))} {...fieldAria('kw-klasse', fehler.klasse, klasse ? undefined : 'hint')} />
                    </Field>
                    {feld('bezeichnung', 'Bezeichnung', { required: true, max: 200 })}
                    {feld('aufnahme', 'Aufnahme', { max: 40, hint: 'z. B. SK40, HSK-A63, VDI30' })}
                    {feld('schneiden', 'Schneiden', { unit: '', max: 3 })}
                  </div>
                </Card>
                <Card title="Stückliste" id="card-kw-teile">
                  {fehler.stueckliste ? <p className="tw-msg tw-msg-error" role="alert">{fehler.stueckliste}</p> : null}
                  <div className="tw-tabelle-region">
                    <table className="tw-table tw-table-form tw-wz-tabelle" aria-labelledby="card-kw-teile">
                      <thead><tr><th scope="col">Komponente</th><th scope="col" className="tw-wz-schmal">Menge</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
                      <tbody>
                        {form.stueckliste.map((z, i) => {
                          const n = gesendeteStelle(form.stueckliste, z.key, stuecklistenzeileZaehlt)
                          const meldungen = [fehler[`stueckliste[${n}].komponente`], fehler[`stueckliste[${n}].menge`]].filter(Boolean)
                          const info = namen.get(z.komponente)
                          return (
                            <tr key={z.key}>
                              <td><Auswahlliste zelle freitext lade={sucheKomponente} spalten={TEILSPALTEN} keineTreffer="Keine Komponente gefunden." maxLength={40} aria-label={`Komponente ${i + 1}`} aria-invalid={fehler[`stueckliste[${n}].komponente`] ? true : undefined} value={z.komponente} onChange={(e) => setzeTeil(z.key, { komponente: e.target.value })} />
                                {info ? <span className="tw-caption tw-vo-unten">{[info.bezeichnung, info.kurztext].filter(Boolean).join(' ')}</span> : null}{meldungen.length > 0 ? <span className="tw-cell-msg" role="alert">{meldungen.join(' ')}</span> : null}</td>
                              <td className="tw-wz-schmal"><input className="tw-input-cell tw-input-end" inputMode="numeric" maxLength={3} autoComplete="off" aria-label={`Menge ${i + 1}`} aria-invalid={fehler[`stueckliste[${n}].menge`] ? true : undefined} value={z.menge} onChange={(e) => setzeTeil(z.key, { menge: e.target.value })} /></td>
                              <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Komponente ${i + 1} entfernen`} title="Entfernen" onClick={() => setForm((f) => ({ ...f, stueckliste: f.stueckliste.filter((x) => x.key !== z.key) }))}>×</button></td>
                            </tr>
                          )
                        })}
                        {form.stueckliste.length === 0 ? <tr><td colSpan={3} className="tw-muted">Noch keine Komponente. Suchen oder die Etiketten der Fächer scannen.</td></tr> : null}
                      </tbody>
                    </table>
                  </div>
                  <p className="tw-card-note"><button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, stueckliste: [...f.stueckliste, { key: zeilenkey(), komponente: '', menge: '1' }] }))}>Komponente hinzufügen</button></p>
                </Card>
                <Card title="Sollmaße" id="card-kw-mass">
                  <div className="tw-form-grid">
                    {feld('laengeMm', 'Länge', { unit: 'mm' })}{feld('laengeToleranzMm', 'Länge ±', { unit: 'mm' })}
                    {feld('durchmesserMm', 'Durchmesser', { unit: 'mm' })}{feld('durchmesserToleranzMm', 'Durchmesser ±', { unit: 'mm' })}
                    {feld('auskraglaengeMm', 'Auskraglänge', { unit: 'mm', hint: 'So weit steht die Schneide aus dem Halter' })}{feld('auskraglaengeToleranzMm', 'Auskraglänge ±', { unit: 'mm' })}
                    {klasse && !art && !form.standgroesse ? null : feld('standgroesse', art ? `Hält ${art.text}` : 'Standgröße', { unit: art?.einheit ?? '', hint: klasse?.standgroesse ? `Leer: ${mass(klasse.standgroesse, art?.einheit)} der Klasse${klasse.standgroesseAbWerk ? ', ein Richtwert' : ''}` : undefined })}
                  </div>
                </Card>
                <Card title="Passende Maschinen" id="card-kw-maschinen">
                  {form.maschinen.length > 0 ? (
                    <ul className="tw-list-plain tw-wz-auswahl">{form.maschinen.map((m) => <li key={m}><span><span className="tw-mono">{m}</span> {plaetze.find((p) => p.nummer === m)?.bezeichnung ?? t?.maschinen.find((x) => x.arbeitsplatz === m)?.bezeichnung ?? ''}</span><button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Maschine ${m} entfernen`} title="Entfernen" onClick={() => setForm((f) => ({ ...f, maschinen: f.maschinen.filter((x) => x !== m) }))}>×</button></li>)}</ul>
                  ) : null}
                  <Field id="kw-maschine" label="Maschine hinzufügen" error={fehler.maschinen}>
                    <Auswahlliste id="kw-maschine" filter wirktSofort leer="Bitte wählen" keineTreffer="Kein Arbeitsplatz gefunden." value="" spalten={PLATZSPALTEN} onChange={(e) => { const w = e.target.value; if (w) setForm((f) => ({ ...f, maschinen: f.maschinen.includes(w) ? f.maschinen : [...f.maschinen, w] })) }}
                      eintraege={plaetze.filter((p) => !form.maschinen.includes(p.nummer)).map((p) => ({ wert: p.nummer, text: `${p.nummer} · ${p.bezeichnung}`, zellen: [p.nummer, p.bezeichnung] }))} {...fieldAria('kw-maschine', fehler.maschinen)} />
                  </Field>
                </Card>
                <Card title="Schnittwerte je Werkstoff" id="card-kw-werte">
                  {form.schnittwerte.length > 0 ? (
                    <div className="tw-tabelle-region">
                      <table className="tw-table tw-table-form tw-wz-tabelle" aria-labelledby="card-kw-werte">
                        <thead><tr><th scope="col">Werkstoff</th><th scope="col" className="tw-wz-schmal">vc m/min</th><th scope="col" className="tw-wz-schmal">Vorschub mm</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
                        <tbody>
                          {form.schnittwerte.map((s, i) => {
                            const n = gesendeteStelle(form.schnittwerte, s.key, schnittwertZaehlt)
                            const meldungen = ['gruppe', 'vc', 'vorschub'].map((x) => fehler[`schnittwerte[${n}].${x}`]).filter(Boolean)
                            return (
                              <tr key={s.key}>
                                <td><Auswahlliste zelle leer="Bitte wählen" aria-label={`Werkstoff ${i + 1}`} aria-invalid={fehler[`schnittwerte[${n}].gruppe`] ? true : undefined} value={s.gruppe} onChange={(e) => setzeWert(s.key, { gruppe: e.target.value })} eintraege={gruppen.length > 0 ? gruppen : (t?.schnittwerte ?? []).map((x) => ({ wert: x.gruppe, text: `${x.gruppe} · ${x.gruppeText}` }))} />{meldungen.length > 0 ? <span className="tw-cell-msg" role="alert">{meldungen.join(' ')}</span> : null}</td>
                                <td className="tw-wz-schmal"><input className="tw-input-cell tw-input-end" inputMode="decimal" maxLength={10} autoComplete="off" aria-label={`Schnittgeschwindigkeit ${i + 1}`} value={s.vc} onChange={(e) => setzeWert(s.key, { vc: e.target.value })} /></td>
                                <td className="tw-wz-schmal"><input className="tw-input-cell tw-input-end" inputMode="decimal" maxLength={10} autoComplete="off" aria-label={`Vorschub ${i + 1}`} value={s.vorschub} onChange={(e) => setzeWert(s.key, { vorschub: e.target.value })} /></td>
                                <td className="tw-end"><button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Schnittwert ${i + 1} entfernen`} title="Entfernen" onClick={() => setForm((f) => ({ ...f, schnittwerte: f.schnittwerte.filter((x) => x.key !== s.key) }))}>×</button></td>
                              </tr>
                            )
                          })}
                        </tbody>
                      </table>
                    </div>
                  ) : <p className="tw-muted">Hier stehen die Werte, die sich bei euch bewährt haben. Beim Fräsen gilt der Vorschub je Zahn, sonst je Umdrehung.</p>}
                  <p className="tw-card-note"><button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, schnittwerte: [...f.schnittwerte, { key: zeilenkey(), gruppe: '', vc: '', vorschub: '' }] }))}>Werkstoff hinzufügen</button></p>
                </Card>
                <Card title="Sonstiges" id="card-kw-sonst">
                  <div className="tw-form-grid">{feld('bemerkung', 'Bemerkung', { max: 500, wide: true })}</div>
                  {t ? <label className="tw-check"><input type="checkbox" checked={form.gesperrt} onChange={(e) => { const w = e.target.checked; setForm((f) => ({ ...f, gesperrt: w })) }} />Nicht mehr verwenden</label> : null}
                </Card>
              </fieldset>
              <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
            </form>
          )}
          {t ? <Aenderungen laden={ladeAenderungen} stand={`${t.nummer}-${t.version}`} /> : null}
        </div>
        <div className="tw-col-side">
          {t ? (
            <>
              <Card title="Wo die Teile liegen" id="card-kw-orte">
                {t.stueckliste.length === 0 ? <p className="tw-muted">Die Stückliste ist noch leer.</p> : (
                  <ul className="tw-list-plain">{t.stueckliste.map((z) => (
                    <li key={z.komponente}><a className="tw-link" href={hrefFor({ page: 'werkzeugkomponente', nummer: z.komponente, ...(nurLesen ? { nurAnzeigen: true } : {}) })}><span className="tw-mono">{z.komponente}</span> {z.bezeichnung}</a>{z.menge > 1 ? ` (${stueck(z.menge)})` : ''}{z.gesperrt ? <> <StatusBadge tone="warning">Nicht mehr verwenden</StatusBadge></> : null}
                      {z.orte.length === 0 ? <span className="tw-vo-unten"><StatusBadge tone="warning">Nichts da</StatusBadge></span> : z.orte.map((o) => <span key={`${o.lagerortId}${o.zustand}`} className="tw-caption tw-vo-unten">{`${o.lagerort}, ${ZUSTAND[o.zustand]}: ${formatNumber(o.menge, 0)}`}</span>)}</li>
                  ))}</ul>
                )}
              </Card>
              <Card title="Steht in" id="card-kw-verwendung">
                {t.verwendung.length === 0 ? <p className="tw-muted">In keiner Werkzeugliste.</p> : <ul className="tw-list-plain">{t.verwendung.map((n) => <li key={n}><a className="tw-link tw-mono" href={hrefFor({ page: 'werkzeugliste', nummer: n, nurAnzeigen: true })}>{n}</a></li>)}</ul>}
              </Card>
              <Dokumentekarte objekt={{ modul: 'werkzeuge', objektart: 'Komplettwerkzeug', schluessel: t.nummer }} nurLesen={nurLesen} />
            </>
          ) : null}
        </div>
      </div>
    </div>
  )
}

/** Stamm ohne Eingabefelder, für alle, die nur nachsehen. */
function Angaben({ t }: { t: Komplettwerkzeug }) {
  const mitToleranz = (n: number | null, tol: number | null) => (n === null ? null : `${mass(n)}${tol ? ` ± ${mass(tol)}` : ''}\u00A0mm`)
  const art = t.standgroessenart ? STANDGROESSE[t.standgroessenart] : null
  const zeilen: readonly (readonly [string, string | null])[] = [
    ['Klasse', t.klasseText], ['Länge', mitToleranz(t.laengeMm, t.laengeToleranzMm)], ['Durchmesser', mitToleranz(t.durchmesserMm, t.durchmesserToleranzMm)], ['Auskraglänge', mitToleranz(t.auskraglaengeMm, t.auskraglaengeToleranzMm)], ['Schneiden', t.schneiden === null ? null : String(t.schneiden)], ['Aufnahme', t.aufnahme],
    [art ? `Hält ${art.text}` : 'Standgröße', t.standgroesse ?? t.standgroesseKlasse ? `${mass(t.standgroesse ?? t.standgroesseKlasse, art?.einheit)}${t.standgroesse === null && t.klasseAbWerk ? ' (Richtwert)' : ''}` : null], ['Passt auf', t.maschinen.map((m) => [m.arbeitsplatz, m.bezeichnung].filter(Boolean).join(' ')).join(', ') || null], ['Bemerkung', t.bemerkung],
  ]
  return (
    <>
      <Card title="Angaben" id="card-kw-angaben">
        <dl className="tw-va-angaben">{zeilen.map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd>{wert}</dd></div> : null))}</dl>
      </Card>
      {t.schnittwerte.length > 0 ? (
        <Card title="Schnittwerte je Werkstoff" id="card-kw-werte">
          <div className="tw-tabelle-region">
            <table className="tw-table" aria-labelledby="card-kw-werte">
              <thead><tr><th scope="col">Werkstoff</th><th scope="col" className="tw-end">vc</th><th scope="col" className="tw-end">Vorschub</th></tr></thead>
              <tbody>{t.schnittwerte.map((s) => <tr key={s.gruppe}><td className="tw-cell-wrap">{`${s.gruppe} · ${s.gruppeText}`}</td><td className="tw-end tw-nowrap">{mass(s.vc, 'm/min')}</td><td className="tw-end tw-nowrap">{mass(s.vorschub, 'mm')}</td></tr>)}</tbody>
            </table>
          </div>
        </Card>
      ) : null}
    </>
  )
}
