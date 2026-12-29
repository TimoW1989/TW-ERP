import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useInfos } from '../components/werkzeuge/useInfos'
import { useScan } from '../components/werkzeuge/useScan'
import { ApiError, fehlertext, getArbeitsplaetze, type Arbeitsplatz } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber, parseNumber } from '../lib/format'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { meldeNachWechsel } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import {
  LISTENSTATUS, STANDGROESSE, aendereWerkzeugliste, gesendeteStelle, getKomplettwerkzeug, getListenaenderungen, getWerkzeugliste, gibWerkzeuglisteFrei, leereListe, leereListenzeile, legeWerkzeuglisteAn, listeAus, listeZuEingabe, listenzeileZaehlt, loescheWerkzeugliste, mass, naechsterPlatz, neueListenversion, sperreWerkzeugliste, sucheKomplettwerkzeug,
  type Feldfehler, type Listenfeld, type Listenzeile, type Werkzeugliste,
} from '../lib/werkzeuge'

interface Meldung { tone: Tone; title: string; text?: string; neuLaden?: boolean }
const PLATZSPALTEN = [{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }]
const TYPSPALTEN = [{ kopf: 'Nummer', mono: true }, { kopf: 'Werkzeug' }, { kopf: 'Maße', gedaempft: true }]
const TYPNUMMER = /^T-\d{5,}$/

/** Werkzeugliste anlegen (WZ21), ändern (WZ22) oder anzeigen (WZ23). Freigegebene Versionen bleiben, wie sie sind; geändert wird in der nächsten. */
export function WerkzeuglistePage({ nummer, version, nurAnzeigen, onOpen }: { nummer: string | null; version?: number; nurAnzeigen?: boolean; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  const neu = nummer === null
  const aendern = darf('werkzeuge.liste.aendern') && !nurAnzeigen
  const freigabe = darf('werkzeuge.liste.freigeben') && !nurAnzeigen
  const [l, setL] = useState<Werkzeugliste | null>(null)
  const [plaetze, setPlaetze] = useState<readonly Arbeitsplatz[]>([])
  const { form, setForm, laden, gesichert, geaendert } = useFormular(leereListe)
  const letzte = l === null || l.versionen.every((v) => v.versionsnummer <= l.versionsnummer)
  const bearbeitbar = neu || (aendern && l !== null && l.status === 'InArbeit' && letzte && !l.gesperrt)
  const freigeben = useUngesichert(geaendert && bearbeitbar)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [laedt, setLaedt] = useState(!neu)
  const [stoss, setStoss] = useState(0)
  const [mehr, setMehr] = useState<ReadonlySet<string>>(new Set())

  useEffect(() => {
    if (!aendern) return
    const ctrl = new AbortController()
    getArbeitsplaetze(ctrl.signal).then(setPlaetze, () => undefined)
    return () => ctrl.abort()
  }, [aendern])
  const neueste = version === undefined && (aendern || freigabe)
  useEffect(() => {
    if (nummer === null) return
    const ctrl = new AbortController()
    getWerkzeugliste(nummer, version === undefined ? { neueste: neueste || undefined } : { version }, ctrl.signal).then((x) => {
      setLaedt(false)
      setL(x)
      laden(listeAus(x))
      setFehler({})
    }, (e: unknown) => {
      if (ctrl.signal.aborted) return
      setLaedt(false)
      const weg = e instanceof ApiError && e.status === 404
      setMeldung({ tone: 'negative', title: weg ? `Werkzeugliste ${nummer}${version ? `/${version}` : ''} gibt es nicht.` : 'Werkzeugliste nicht geladen.', text: weg ? 'Bitte die Nummer prüfen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [nummer, version, neueste, laden, stoss])
  // Ein Fachetikett gehört nicht in die Liste; ohne das hier schriebe der Scanner es ins Feld und sein Enter sicherte.
  useScan((n) => { if (bearbeitbar) setMeldung({ tone: 'information', title: `${n} ist eine einzelne Komponente.`, text: 'In die Werkzeugliste gehören Komplettwerkzeuge (T-…).' }); else onOpen({ page: 'werkzeugkomponente', nummer: n, nurAnzeigen: true }) })
  const infos = useInfos(bearbeitbar ? form.zeilen.map((z) => z.werkzeug) : [], TYPNUMMER, getKomplettwerkzeug)

  const abgelehnt = (e: unknown, titel: string) => {
    const felder = e instanceof ApiError ? e.fields : {}
    if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFehler(felder))
    setMeldung({ tone: 'negative', title: titel, text: Object.keys(felder).length > 0 ? [...new Set(Object.values(felder))].join(' ') : fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 && !neu })
  }
  const zeige = (x: Werkzeugliste, m: Meldung) => { setL(x); laden(listeAus(x)); setFehler({}); setMeldung(m) }
  /** Sichert die Eingaben; null, wenn etwas dagegen spricht. */
  const sichere = async (): Promise<Werkzeugliste | null> => {
    const gesendet = form
    const { eingabe, fehler: falsch } = listeZuEingabe(gesendet, l?.version ?? 0)
    if (Object.keys(falsch).length > 0) { mitFehlerfokus(() => setFehler(falsch)); setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(falsch).join(' ') }); return null }
    try {
      const x = l === null ? await legeWerkzeuglisteAn(eingabe) : await aendereWerkzeugliste(l.nummer, l.versionsnummer, eingabe)
      if (l !== null) { setL(x); gesichert(gesendet, listeAus(x)); setFehler({}) }
      return x
    } catch (e) { abgelehnt(e, 'Nicht gesichert.'); return null }
  }
  const sichern = async () => {
    if (laeuft || laedt || !bearbeitbar) return
    setLaeuft(true)
    const x = await sichere()
    if (x && neu) {
      freigeben()
      meldeNachWechsel(`Werkzeugliste ${x.nummer} angelegt.`, freigabe ? 'An der Maschine gilt sie nach der Freigabe.' : '')
      onOpen({ page: 'werkzeugliste', nummer: x.nummer }, true)
      return
    }
    if (x) setMeldung({ tone: 'positive', title: `${x.nummer} gesichert.` })
    setLaeuft(false)
  }
  const gibFrei = async () => {
    if (laeuft || !l) return
    setLaeuft(true)
    const x = geaendert ? await sichere() : l
    if (x) {
      try { zeige(await gibWerkzeuglisteFrei(x.nummer, x.versionsnummer, x.version), { tone: 'positive', title: `Version ${x.versionsnummer} ist freigegeben.` }) } catch (e) { abgelehnt(e, 'Nicht freigegeben.') }
    }
    setLaeuft(false)
  }
  const tue = async (was: () => Promise<Werkzeugliste>, titel: string, ablehnen: string) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      const x = await was()
      zeige(x, { tone: 'positive', title: titel })
      if (version !== undefined && x.versionsnummer !== version) onOpen({ page: 'werkzeugliste', nummer: x.nummer }, true)
    } catch (e) { abgelehnt(e, ablehnen) }
    setLaeuft(false)
  }
  const loesche = async () => {
    if (!l || laeuft) return
    const ganz = l.versionen.length <= 1
    if (!(await bestaetige({ titel: ganz ? `Werkzeugliste ${l.nummer} löschen?` : `Version ${l.versionsnummer} von ${l.nummer} verwerfen?`, text: ganz ? 'Das lässt sich nicht rückgängig machen.' : 'Danach gilt wieder nur die freigegebene Version.', aktion: ganz ? 'Löschen' : 'Verwerfen' }))) return
    setLaeuft(true)
    try {
      await loescheWerkzeugliste(l)
      freigeben()
      if (ganz) { meldeNachWechsel(`Werkzeugliste ${l.nummer} gelöscht.`); onOpen({ page: 'werkzeuglisten' }); return }
      setMeldung({ tone: 'positive', title: `Version ${l.versionsnummer} verworfen.` })
      if (version !== undefined) onOpen({ page: 'werkzeugliste', nummer: l.nummer }, true)
      setLaedt(true)
      setStoss((n) => n + 1)
    } catch (e) { abgelehnt(e, 'Nicht gelöscht.') }
    setLaeuft(false)
  }
  const liste: Route = nurAnzeigen ? { page: 'werkzeuglisten', nurAnzeigen } : { page: 'werkzeuglisten' }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const lnr = l?.nummer
  const ladeAenderungen = useCallback((signal: AbortSignal) => getListenaenderungen(lnr ?? '', signal), [lnr])

  const setze = (feld: Listenfeld) => (e: { target: { value: string } }) => { const w = e.target.value; setForm((f) => ({ ...f, [feld]: w })); setFehler((f) => ({ ...f, [feld]: undefined })) }
  const feld = (name: Listenfeld, label: string, x: { hint?: string; required?: boolean; max?: number; gesperrt?: boolean } = {}) => (
    <Field id={`wl-${name}`} label={label} error={fehler[name]} hint={x.hint} required={x.required}>
      <input id={`wl-${name}`} className="tw-input" maxLength={x.max ?? 80} autoComplete="off" readOnly={x.gesperrt} aria-required={x.required || undefined} value={form[name]} onChange={setze(name)} {...fieldAria(`wl-${name}`, fehler[name], x.hint)} />
    </Field>
  )
  const setzeZeile = (key: string, teil: object) => { setForm((f) => ({ ...f, zeilen: f.zeilen.map((z) => (z.key === key ? { ...z, ...teil } : z)) })); setFehler({}) }
  const fest = l?.schonFreigegeben ?? false
  const entwurf = l?.versionen.find((v) => v.status === 'InArbeit' && v.versionsnummer !== l.versionsnummer)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{neu ? 'Werkzeugliste anlegen' : l ? `${l.nummer} ${l.programm}` : `Werkzeugliste ${nummer}`}</h1>
            {l ? <StatusBadge tone={LISTENSTATUS[l.status].tone}>{`Version ${l.versionsnummer}: ${LISTENSTATUS[l.status].text}`}</StatusBadge> : neu ? <StatusBadge tone="information">Neu</StatusBadge> : null}
            {l?.gesperrt ? <StatusBadge tone="neutral">Nicht mehr verwenden</StatusBadge> : null}
          </div>
          <p className="tw-objhead-sub">{neu ? 'Maschine und Programm eintragen, Werkzeuge der Reihe nach' : l ? [`Maschine ${l.arbeitsplatz} ${l.arbeitsplatzText ?? ''}`.trim(), l.artikel ? `Artikel ${l.artikel}${l.index ? ` Index ${l.index}` : ''}` : null].filter(Boolean).join(' · ') : ''}</p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {bearbeitbar ? <button type="button" className={neu || geaendert ? 'tw-btn tw-btn-emphasized' : 'tw-btn'} disabled={laeuft || laedt} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {l && freigabe && bearbeitbar ? <button type="button" className={geaendert ? 'tw-btn' : 'tw-btn tw-btn-emphasized'} disabled={laeuft} onClick={() => void gibFrei()}>{geaendert ? 'Sichern und freigeben' : 'Freigeben'}</button> : null}
            {l && aendern && l.status === 'Freigegeben' && letzte && !l.gesperrt ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void tue(() => neueListenversion(l.nummer), 'Neue Version in Arbeit. Bis zu ihrer Freigabe gilt die alte.', 'Keine neue Version.')}>Ändern (neue Version)</button> : null}
            {l && nurAnzeigen && darf('werkzeuge.liste.aendern') ? <a className="tw-btn" href={hrefFor({ page: 'werkzeugliste', nummer: l.nummer })}>Ändern</a> : null}
            {l && aendern && letzte && l.status === 'InArbeit' ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void loesche()}>{l.versionen.length <= 1 ? 'Löschen' : 'Version verwerfen'}</button> : null}
            {l && freigabe && !geaendert ? <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void tue(() => sperreWerkzeugliste(l.nummer, l.kopfversion, !l.gesperrt), l.gesperrt ? 'Wieder in Verwendung.' : 'Die Liste wird nicht mehr verwendet.', 'Nicht geändert.')}>{l.gesperrt ? 'Wieder verwenden' : 'Nicht mehr verwenden'}</button> : null}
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
          {l && nurAnzeigen && l.status === 'InArbeit' ? <MessageStrip tone="warning" title="Noch nicht freigegeben.">Diese Fassung kann sich noch ändern.</MessageStrip> : null}
          {l && !letzte ? <MessageStrip tone="information" title="Eine ältere Version.">{entwurf ? `Version ${entwurf.versionsnummer} ist in Arbeit.` : 'Es gibt eine neuere.'}</MessageStrip> : null}
          {bearbeitbar ? (
            <form className="tw-form" aria-label="Werkzeugliste" noValidate onSubmit={(e) => { e.preventDefault(); void sichern() }}>
              <fieldset className="tw-fieldset-plain" disabled={laedt || (neu && laeuft)}>
                <Card title="Wofür" id="card-wl-kopf">
                  <div className="tw-form-grid">
                    <Field id="wl-arbeitsplatz" label="Maschine" required error={fehler.arbeitsplatz} hint={fest ? 'Steht seit der ersten Freigabe fest' : undefined}>
                      <Auswahlliste id="wl-arbeitsplatz" filter leer={form.arbeitsplatz ? undefined : 'Bitte wählen'} disabled={fest} keineTreffer="Kein Arbeitsplatz gefunden." aria-required="true" value={form.arbeitsplatz} spalten={PLATZSPALTEN} onChange={setze('arbeitsplatz')}
                        eintraege={plaetze.length > 0 ? plaetze.map((p) => ({ wert: p.nummer, text: `${p.nummer} · ${p.bezeichnung}`, zellen: [p.nummer, p.bezeichnung] })) : form.arbeitsplatz ? [{ wert: form.arbeitsplatz, text: form.arbeitsplatz, zellen: [form.arbeitsplatz, l?.arbeitsplatzText ?? ''] }] : []} {...fieldAria('wl-arbeitsplatz', fehler.arbeitsplatz, fest ? 'hint' : undefined)} />
                    </Field>
                    {feld('programm', 'Programm', { required: true, max: 100, gesperrt: fest, hint: fest ? undefined : 'Name wie an der Steuerung' })}
                    {feld('bezeichnung', 'Bezeichnung', { max: 120 })}
                    {feld('artikel', 'Artikel', { max: 40, hint: 'Nur wenn das Programm zu einem Teil gehört' })}
                    {form.artikel || form.index || form.arbeitsgang ? <>{feld('index', 'Index', { max: 20 })}{feld('arbeitsgang', 'Arbeitsgang', { max: 10, hint: 'z. B. 0020' })}</> : null}
                  </div>
                </Card>
                <Card title="Werkzeuge" id="card-wl-zeilen">
                  {fehler.zeilen ? <p className="tw-msg tw-msg-error" role="alert">{fehler.zeilen}</p> : null}
                  <div className="tw-tabelle-region">
                    <table className="tw-table tw-table-form tw-wz-tabelle" aria-labelledby="card-wl-zeilen">
                      <thead><tr><th scope="col" className="tw-wz-platznr">Platz</th><th scope="col">Komplettwerkzeug</th><th scope="col" className="tw-wz-schmal">Je Teil</th><th scope="col"><span className="tw-visually-hidden">Aktion</span></th></tr></thead>
                      <tbody>
                        {form.zeilen.map((z, i) => {
                          const n = gesendeteStelle(form.zeilen, z.key, listenzeileZaehlt)
                          const falsch = (x: string) => fehler[`zeilen[${n}].${x}`]
                          const meldungen = ['platz', 'werkzeug', 'eingriffJeTeil', 'bemerkung'].map(falsch).filter(Boolean)
                          const info = infos.get(z.werkzeug)
                          const art = info?.standgroessenart ? STANDGROESSE[info.standgroessenart] : null
                          const offen = mehr.has(z.key) || Boolean(z.betriebsmittel || z.bemerkung)
                          return (
                            <tr key={z.key}>
                              <td className="tw-wz-platznr"><input className="tw-input-cell" maxLength={10} autoComplete="off" aria-label={`Platz ${i + 1}`} aria-invalid={falsch('platz') ? true : undefined} value={z.platz} onChange={(e) => setzeZeile(z.key, { platz: e.target.value })} /></td>
                              <td><Auswahlliste zelle freitext lade={sucheKomplettwerkzeug} spalten={TYPSPALTEN} keineTreffer="Kein Komplettwerkzeug gefunden." maxLength={40} aria-label={`Komplettwerkzeug ${i + 1}`} aria-invalid={falsch('werkzeug') ? true : undefined} value={z.werkzeug} onChange={(e) => setzeZeile(z.key, { werkzeug: e.target.value })} />
                                {info ? <span className="tw-caption tw-vo-unten">{info.bezeichnung}</span> : null}
                                {offen ? (
                                  <span className="tw-wz-mehr">
                                    <label className="tw-label">Betriebsmittel statt Komplettwerkzeug<input className="tw-input-cell" maxLength={40} autoComplete="off" value={z.betriebsmittel} onChange={(e) => setzeZeile(z.key, { betriebsmittel: e.target.value })} /></label>
                                    <label className="tw-label">Bemerkung<input className="tw-input-cell" maxLength={300} autoComplete="off" value={z.bemerkung} onChange={(e) => setzeZeile(z.key, { bemerkung: e.target.value })} /></label>
                                  </span>
                                ) : null}
                                {meldungen.length > 0 ? <span className="tw-cell-msg" role="alert">{meldungen.join(' ')}</span> : null}</td>
                              <td className="tw-wz-schmal"><input className="tw-input-cell tw-input-end" inputMode="decimal" maxLength={12} autoComplete="off" aria-label={`${art?.eingriff ?? 'Im Schnitt je Teil'}, Zeile ${i + 1}`} aria-invalid={falsch('eingriffJeTeil') ? true : undefined} value={z.eingriffJeTeil} onChange={(e) => setzeZeile(z.key, { eingriffJeTeil: e.target.value })} />{art ? <span className="tw-caption tw-vo-unten">{art.einheit}</span> : null}</td>
                              <td className="tw-end tw-nowrap">{offen ? null : <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Mehr zu Zeile ${i + 1}`} onClick={() => setMehr((alt) => new Set(alt).add(z.key))}>Mehr</button>}<button type="button" className="tw-btn tw-btn-transparent tw-btn-negative" aria-label={`Zeile ${i + 1} entfernen`} title="Entfernen" onClick={() => setForm((f) => ({ ...f, zeilen: f.zeilen.filter((x) => x.key !== z.key) }))}>×</button></td>
                            </tr>
                          )
                        })}
                        {form.zeilen.length === 0 ? <tr><td colSpan={4} className="tw-muted">Noch kein Werkzeug.</td></tr> : null}
                      </tbody>
                    </table>
                  </div>
                  <div className="tw-card-note">
                    <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, zeilen: [...f.zeilen, leereListenzeile(naechsterPlatz(f.zeilen))] }))}>Werkzeug hinzufügen</button>
                    <p className="tw-caption tw-caption-start">„Je Teil“ sagt, wie lange oder wie weit das Werkzeug an einem Teil arbeitet. Daraus rechnet TW-ERP, wie viele ein Los braucht.</p>
                  </div>
                </Card>
              </fieldset>
              <button type="submit" hidden aria-hidden="true" tabIndex={-1} />
            </form>
          ) : l ? (
            <Card title="Werkzeuge" id="card-wl-zeilen">
              {l.bezeichnung ? <p className="tw-card-note">{l.bezeichnung}</p> : null}
              <div className="tw-tabelle-region">
                <table className="tw-table" aria-labelledby="card-wl-zeilen">
                  <thead><tr><th scope="col">Platz</th><th scope="col">Werkzeug</th><th scope="col">Je Teil</th></tr></thead>
                  <tbody>
                    {l.zeilen.map((z) => (
                      <tr key={z.zeile}>
                        <td className="tw-mono">{z.platz ?? '–'}</td>
                        <td className="tw-cell-wrap"><Werkzeugname z={z} />{z.gesperrt ? <> <StatusBadge tone="warning">Nicht mehr verwenden</StatusBadge></> : null}{z.bemerkung ? <span className="tw-caption tw-vo-unten">{z.bemerkung}</span> : null}</td>
                        <td className="tw-nowrap">{mass(z.eingriffJeTeil, z.standgroessenart ? STANDGROESSE[z.standgroessenart].einheit : null)}</td>
                      </tr>
                    ))}
                    {l.zeilen.length === 0 ? <tr><td colSpan={3} className="tw-muted">Noch kein Werkzeug.</td></tr> : null}
                  </tbody>
                </table>
              </div>
            </Card>
          ) : null}
          {l ? <Aenderungen laden={ladeAenderungen} stand={`${l.nummer}-${l.versionsnummer}-${l.version}-${l.kopfversion}`} /> : null}
        </div>
        {l ? (
          <div className="tw-col-side">
            <Losbedarf key={`${l.versionsnummer}-${l.version}`} l={l} />
            <Card title="Versionen" id="card-wl-versionen">
              <ul className="tw-list-plain">
                {l.versionen.map((v) => (
                  <li key={v.versionsnummer}>{v.versionsnummer === l.versionsnummer ? <strong>{`Version ${v.versionsnummer}`}</strong> : <a className="tw-link" href={hrefFor({ page: 'werkzeugliste', nummer: l.nummer, version: v.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>{`Version ${v.versionsnummer}`}</a>} <StatusBadge tone={LISTENSTATUS[v.status].tone}>{LISTENSTATUS[v.status].text}</StatusBadge>
                    {v.freigegebenAm ? <span className="tw-caption tw-vo-unten">{`${zeitpunkt(v.freigegebenAm)} ${v.freigegebenVon ?? ''}`}</span> : null}</li>
                ))}
              </ul>
            </Card>
            {l.verwendung.length > 0 ? (
              <Card title="Gebraucht für" id="card-wl-verwendung">
                <ul className="tw-list-plain">{l.verwendung.map((v) => <li key={v.beleg}>{v.transaktion ? <a className="tw-link" href={`#/fertigungsauftraege-anzeigen/${encodeURIComponent(v.transaktion.split(' ')[1] ?? '')}`}>{v.beleg}</a> : v.beleg}</li>)}</ul>
              </Card>
            ) : null}
          </div>
        ) : null}
      </div>
    </div>
  )
}

function Werkzeugname({ z }: { z: Listenzeile }) {
  if (z.komplettwerkzeug) return <><a className="tw-link tw-mono" href={hrefFor({ page: 'komplettwerkzeug', nummer: z.komplettwerkzeug, nurAnzeigen: true })}>{z.komplettwerkzeug}</a> {z.bezeichnung}</>
  return <><span className="tw-mono">{z.betriebsmittel}</span> {z.bezeichnung}</>
}

/** Wie viele gleiche Werkzeuge ein Los braucht, wenn jedes neu anfängt. */
function Losbedarf({ l }: { l: Werkzeugliste }) {
  const [text, setText] = useState('')
  const [bedarf, setBedarf] = useState<{ zu: number; zeilen: readonly Listenzeile[] } | null>(null)
  const n = parseNumber(text)
  const gueltig = text.trim() !== '' && Number.isInteger(n) && n >= 1 && n <= 100_000
  const { nummer, versionsnummer } = l
  useEffect(() => {
    if (!gueltig) return
    const ctrl = new AbortController()
    const uhr = window.setTimeout(() => { getWerkzeugliste(nummer, { version: versionsnummer, stueck: n }, ctrl.signal).then((x) => setBedarf({ zu: n, zeilen: x.zeilen }), () => undefined) }, 200)
    return () => { window.clearTimeout(uhr); ctrl.abort() }
  }, [nummer, versionsnummer, n, gueltig])
  const falsch = text.trim() && !gueltig ? 'Bitte eine ganze Zahl von 1 bis 100.000.' : null
  return (
    <Card title="Wie viele für ein Los?" id="card-wl-los">
      <Field id="wl-stueck" label="Losgröße" unit="Stück" number error={falsch}>
        <input id="wl-stueck" className="tw-input tw-input-end" inputMode="numeric" maxLength={9} autoComplete="off" value={text} onChange={(e) => setText(e.target.value)} {...fieldAria('wl-stueck', falsch)} />
      </Field>
      {gueltig && bedarf?.zu === n ? (
        <ul className="tw-list-plain tw-wz-bestand" aria-label={`Bedarf für ${formatNumber(n, 0)} Stück`}>
          {bedarf.zeilen.map((z) => {
            const einheit = z.standgroessenart ? STANDGROESSE[z.standgroessenart].einheit : null
            return <li key={z.zeile}><span className="tw-wz-ort">{[z.platz, z.bezeichnung ?? z.betriebsmittel].filter(Boolean).join(' · ')}{z.bedarf === null ? null : <span className="tw-caption tw-vo-unten">{`${mass(z.bedarf, einheit)} nötig${z.standgroesse ? `, eines hält ${mass(z.standgroesse, einheit)}` : ''}`}</span>}</span><strong className="tw-wz-menge">{z.anzahl === null ? '–' : `${formatNumber(z.anzahl, 0)}\u00A0×`}</strong></li>
          })}
        </ul>
      ) : <p className="tw-caption">Gerechnet mit neuen Werkzeugen; was noch in der Maschine steckt, zählt nicht mit.</p>}
    </Card>
  )
}
