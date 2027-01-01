import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Gaengetabelle } from '../components/fertigung/Gaengetabelle'
import { Materialtabelle } from '../components/fertigung/Materialtabelle'
import { Planuebernahme } from '../components/fertigung/Planuebernahme'
import { Klaerungsdialog, Meldungskarte } from '../components/fertigung/Meldungskarte'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Rueckfragenkarte } from '../components/Rueckfragenkarte'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatTag } from '../lib/datum'
import { inhaltUrl } from '../lib/dokumente'
import { abweichungstext, aendere, dauer, eingabeZu, FERTIGUNGSART, FORDERUNG, FERTIGUNGSSTATUS, formularZu, fuehreAus, getFertigungsaenderungen, getFertigungsauftrag, getGruende, gibFrei, kartenUrl, mitIndex, sperrkarteUrl, stueck, beendet, wunschtext, type Auftragsform, type Fertigungsauftrag, type Gang, type Grund, type Schritt } from '../lib/fertigung'
import { mitFehlerfokus } from '../lib/fokus'
import { formatNumber, parseNumber } from '../lib/format'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { frageStueck } from '../lib/frageStueck'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { fertigungsfragen } from '../lib/objektfragen'

interface Meldung { tone: Tone; title: string; text?: string; pdf?: string; neuLaden?: boolean }
const LEER: Auftragsform = { menge: '', einstellteile: '', ausschussProzent: '', endtermin: '', bemerkung: '', gaenge: [], material: [] }

/** Fertigungsauftrag ändern und anzeigen (CO02, CO03). */
export function FertigungsauftragPage({ nummer, nurAnzeigen, onOpen }: { nummer: string; nurAnzeigen?: boolean; onOpen: (r: Route) => void }) {
  const recht = useDarf()
  const darf = (r: string) => recht(r) && !nurAnzeigen
  const [a, setA] = useState<Fertigungsauftrag | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<Auftragsform>(() => LEER)
  const [grund, setGrund] = useState('')
  const [gruende, setGruende] = useState<Grund[]>([])
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [behaelter, setBehaelter] = useState('1')
  const [klaerung, setKlaerung] = useState<Gang | null>(null)
  const [plan, setPlan] = useState(false)
  const [laeuft, setLaeuft] = useState(false)
  const [stand, setStand] = useState(0)
  const zu = a?.status === 'Abgeschlossen' || a?.status === 'Abgebrochen'
  const nurLesen = !darf('fertigung.auftrag.aendern') || zu || a === null
  const zeiten = recht('fertigung.vorgabezeit.sehen')
  useUngesichert(geaendert && !nurLesen)
  const uebernimm = useCallback((x: Fertigungsauftrag) => { setA(x); laden(formularZu(x)); setGrund(''); setFehler({}) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getFertigungsauftrag(nummer, ctrl.signal).then(uebernimm, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Fertigungsauftrag nicht geladen.', text: fehlertext(e) }) })
    getGruende(ctrl.signal).then(setGruende, () => undefined)
    return () => ctrl.abort()
  }, [nummer, stand, uebernimm])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getFertigungsaenderungen(nummer, signal), [nummer])

  const melde = (e: unknown, title: string) => setMeldung({ tone: 'negative', title, text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 && e.aktuelleVersion !== null })
  const einmal = async (tun: () => Promise<void>) => { if (laeuft) return; setLaeuft(true); setMeldung(null); try { await tun() } finally { setLaeuft(false) } }
  /** Sichert, was geändert ist; null, wenn es nicht geht. */
  const sichere = async (): Promise<Fertigungsauftrag | null> => {
    if (!a || !geaendert || nurLesen) return a
    const { eingabe, fehler: hier } = eingabeZu(form, a, grund, zeiten, parseNumber)
    if (a.status !== 'Angelegt' && !grund.trim()) hier.grund = 'Bitte kurz angeben, warum sich der Auftrag ändert.'
    if (Object.keys(hier).length > 0) { mitFehlerfokus(() => setFehler(hier)); return null }
    try { const x = await aendere(a.nummer, eingabe); uebernimm(x); return x } catch (e) {
      if (e instanceof ApiError && Object.keys(e.fields).length > 0) { mitFehlerfokus(() => setFehler(e.fields)); setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: 'Bitte die markierten Angaben prüfen.' }) } else melde(e, 'Nicht gesichert.')
      return null
    }
  }
  const sichern = () => einmal(async () => { if (await sichere()) setMeldung({ tone: 'positive', title: 'Gesichert.' }) })
  const schritt = (was: Schritt, angaben: object, titel: string, falsch: string) => einmal(async () => {
    if (!a) return
    try { uebernimm(await fuehreAus(a, was, angaben)); setMeldung({ tone: 'positive', title: titel }) } catch (e) { melde(e, falsch) }
  })
  const freigeben = () => {
    const fenster = window.open('', '_blank')
    void einmal(async () => {
      const x = await sichere()
      if (!x) { fenster?.close(); return }
      try {
        const { freigegeben, abgelehnt } = await gibFrei([x])
        if (freigegeben.length === 0) { fenster?.close(); setMeldung({ tone: 'negative', title: 'Nicht freigegeben.', text: abgelehnt[0]?.text }); return }
        const pdf = kartenUrl(freigegeben)
        if (fenster) fenster.location.href = pdf
        uebernimm(await getFertigungsauftrag(x.nummer))
        setMeldung({ tone: 'positive', title: 'Freigegeben.', pdf })
      } catch (e) { fenster?.close(); melde(e, 'Nicht freigegeben.') }
    })
  }
  const druckeNeu = () => {
    const n = parseNumber(behaelter)
    if (!a || !Number.isInteger(n) || n < 1) { setFehler((f) => ({ ...f, behaelter: 'Bitte eine ganze Zahl ab 1.' })); return }
    const fenster = window.open('', '_blank')
    void einmal(async () => {
      try {
        uebernimm(await fuehreAus(a, 'karten', { behaelter: n }))
        const pdf = kartenUrl([a.nummer])
        if (fenster) fenster.location.href = pdf
        setMeldung({ tone: 'positive', title: n === 1 ? 'Neue Karte gedruckt.' : `${n} neue Karten gedruckt.`, text: 'Die bisherigen gelten nicht mehr.', pdf })
      } catch (e) { fenster?.close(); melde(e, 'Keine Karte gedruckt.') }
    })
  }
  const mitGrund = async (was: Schritt, titel: string, text: string, aktion: string, danach: string, falsch: string) => {
    const g = await frageText({ titel, text, aktion, feld: 'Grund', maxLength: 500 })
    if (g !== null) await schritt(was, { grund: g }, danach, falsch)
  }
  const entscheide = async (x: Fertigungsauftrag, uebernehmen: boolean) => {
    if (uebernehmen && beendet(x.wunsch) && !(await bestaetige({ titel: `Fertigungsauftrag ${x.nummer} abbrechen?`, text: 'Was schon gemeldet ist, bleibt sichtbar. Weitergefertigt wird nicht.', aktion: 'Fertigung abbrechen' }))) return
    if (uebernehmen && x.wunsch?.artikel && !beendet(x.wunsch) && x.schonGemeldet > 0) {
      const nachAltemIndex = await frageNachAltem(x, 'Kundenänderung übernehmen?', x.wunsch.artikel === x.artikel ? `Index ${x.index ?? '–'}` : `${x.artikel ?? 'dem bisherigen Teil'}`, 'Der Auftrag bleibt angehalten, bis die neue Karte gedruckt ist.')
      if (nachAltemIndex !== null) await schritt('kundenaenderung', { uebernehmen, nachAltemIndex }, 'Kundenänderung übernommen.', 'Kundenänderung nicht übernommen.')
      return
    }
    await schritt('kundenaenderung', { uebernehmen }, uebernehmen ? 'Kundenänderung übernommen.' : 'Der Auftrag läuft weiter wie bisher.', 'Kundenänderung nicht entschieden.')
  }
  /** Ein Fertigungslos trägt nur einen Index: Bleiben Teile nach dem alten, lehnt der Server ab und nennt den Weg. */
  const frageNachAltem = (x: Fertigungsauftrag, titel: string, alt: string, danach: string) => frageStueck({ titel, text: `Schon gemeldete Stück: ${formatNumber(x.schonGemeldet, 0)}. Wie viele davon sind nach ${alt} gefertigt und bleiben so? 0, wenn alle dem neuen Stand entsprechen. ${danach}`, aktion: 'Weiter', feld: `Stück nach ${alt}`, ton: 'normal' }, x.schonGemeldet)
  const entscheideIndex = async (x: Fertigungsauftrag, umstellen: boolean) => {
    const danach = 'Der Auftrag bleibt angehalten, bis die neue Karte gedruckt ist. Arbeitsplan und Material bitte prüfen, sie bleiben wie sie sind.'
    if (umstellen && x.schonGemeldet > 0) {
      const nachAltemIndex = await frageNachAltem(x, `Auf Index ${x.neuerIndex ?? ''} umstellen?`, `Index ${x.index ?? '–'}`, danach)
      if (nachAltemIndex !== null) await schritt('index', { umstellen, nachAltemIndex }, 'Umgestellt. Bitte prüfen und die neue Karte drucken.', 'Nicht umgestellt.')
      return
    }
    if (umstellen && !(await bestaetige({ titel: `Auf Index ${x.neuerIndex ?? ''} umstellen?`, text: danach, aktion: 'Umstellen' }))) return
    await schritt('index', { umstellen }, umstellen ? 'Umgestellt. Bitte prüfen und die neue Karte drucken.' : 'Der Auftrag läuft mit dem bisherigen Index weiter.', 'Index nicht entschieden.')
  }
  const uebernimmPlan = (x: Fertigungsauftrag, von: string) => {
    setPlan(false)
    return einmal(async () => {
      try {
        const neu = await fuehreAus(x, 'arbeitsplan', { von, ersetzen: x.arbeitsgaenge.length > 0 })
        uebernimm(neu)
        const platz = neu.pruefung.find((p) => p.merkmal === 'Arbeitsplatz')?.text
        setMeldung({ tone: platz ? 'warning' : 'positive', title: `Arbeitsplan aus ${von} übernommen.`, text: platz ? `${platz} Bitte an den Arbeitsgängen ändern.` : undefined })
      } catch (e) { melde(e, 'Arbeitsplan nicht übernommen.') }
    })
  }
  const schliesseAb = async (x: Fertigungsauftrag) => {
    const letzter = x.arbeitsgaenge.filter((g) => g.status !== 'Entfallen').at(-1)
    const gut = letzter?.mengen.gut ?? 0
    const nacharbeit = x.arbeitsgaenge.reduce((n, g) => n + g.mengen.nacharbeit, 0)
    const text = [gut < x.menge ? `Gut sind ${stueck(gut)} von ${stueck(x.menge)}.` : '', nacharbeit > 0 ? `${stueck(nacharbeit)} sind noch in Nacharbeit.` : ''].filter(Boolean).join(' ')
    if (text && !(await bestaetige({ titel: `Fertigungsauftrag ${x.nummer} abschließen?`, text: `${text} Danach lässt sich nichts mehr melden, und für den Rest entsteht kein neuer Fertigungsauftrag.`, aktion: 'Trotzdem abschließen' }))) return
    await schritt('abschliessen', {}, 'Abgeschlossen.', 'Nicht abgeschlossen.')
  }
  const liste: Route = { page: 'fertigungsauftraege', ...(nurAnzeigen ? { nurAnzeigen } : {}) }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); if (geaendert && !nurLesen) void sichern() }
    else if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])
  const setze = (teil: Partial<Auftragsform>) => { setForm((f) => ({ ...f, ...teil })); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => !(k in teil)))) }
  const feld = (name: 'menge' | 'einstellteile' | 'ausschussProzent' | 'endtermin' | 'bemerkung', label: string, x: { einheit?: string; type?: string; max?: number; hint?: string; wide?: boolean } = {}) => (
    <Field id={`fa-${name}`} label={label} unit={x.einheit} number={Boolean(x.einheit)} error={fehler[name]} hint={x.hint} wide={x.wide}>
      <input id={`fa-${name}`} className={x.einheit ? 'tw-input tw-input-end' : 'tw-input'} type={x.type} inputMode={x.einheit ? 'decimal' : undefined} autoComplete="off" maxLength={x.max} readOnly={nurLesen} data-startfeld={name === 'menge' || undefined} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`fa-${name}`, fehler[name], x.hint)} />
    </Field>
  )
  const fehlt = a?.pruefung.filter((p) => p.text) ?? []
  const gueltig = a?.karten.filter((k) => k.gueltig) ?? []
  const meldbar = a?.status === 'Freigegeben' || a?.status === 'InArbeit' || a?.status === 'Fertig'
  const haelt = darf('fertigung.halt.setzen') && !zu
  const vonHand = a?.halte.some((h) => h.vonHand)
  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{`Fertigungsauftrag ${nummer}`}</h1>
            {a ? <StatusBadge tone={FERTIGUNGSSTATUS[a.status].tone}>{FERTIGUNGSSTATUS[a.status].text}</StatusBadge> : null}
            {a && a.halte.length > 0 ? <StatusBadge tone="negative">Halt</StatusBadge> : null}
          </div>
          {a ? <p className="tw-objhead-sub">{a.bezeichnung}{a.artikel ? ' · ' : ''}{a.artikel && recht('material.artikel.sehen') ? <a className="tw-link" href={hrefFor({ page: 'artikel', nummer: a.artikel, nurAnzeigen: true })}>{mitIndex(a.artikel, a.index)}</a> : mitIndex(a.artikel, a.index)}
            {a.auftrag ? <> · {recht('auftrag.auftrag.sehen') ? <a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: a.auftrag, nurAnzeigen: true })}>{`Auftrag ${a.auftrag}, Position ${a.auftragsposition ?? ''}`}</a> : `Auftrag ${a.auftrag}`}</> : ` · ${FERTIGUNGSART[a.art]}`}{a.kunde ? ` · ${a.kunde}` : ''}</p> : null}
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {a?.status === 'Angelegt' && darf('fertigung.auftrag.freigeben') && a.halte.length === 0 ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={freigeben}>Freigeben und Karte drucken</button> : null}
            {a && !nurLesen ? <button type="button" className="tw-btn" disabled={laeuft || !geaendert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {a?.status === 'Fertig' && darf('fertigung.auftrag.aendern') ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || geaendert} onClick={() => void schliesseAb(a)}>Abschließen</button> : null}
            {a && haelt && !vonHand ? <button type="button" className="tw-btn" disabled={laeuft || geaendert} onClick={() => void mitGrund('halt', `Fertigungsauftrag ${a.nummer} anhalten`, 'Bis zum Aufheben lässt sich nichts starten oder fertig melden. Der Grund steht an jedem Gerät.', 'Anhalten', 'Angehalten.', 'Nicht angehalten.')}>Anhalten …</button> : null}
            {a && a.halte.length > 0 && recht('fertigung.halt.setzen') ? <a className="tw-btn" href={sperrkarteUrl(a.nummer)} target="_blank" rel="noreferrer">Sperrkarte drucken</a> : null}
            {a?.zeichnung ? <a className="tw-btn" href={inhaltUrl(a.zeichnung.dokument, a.zeichnung.version, true)} target="_blank" rel="noreferrer">Zeichnung</a> : null}
            {nurAnzeigen && recht('fertigung.auftrag.aendern') && a && !zu ? <a className="tw-btn" href={hrefFor({ page: 'fertigungsauftrag', nummer })}>Ändern</a> : null}
            {a && !nurLesen ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft || geaendert} onClick={() => void mitGrund('abbrechen', `Fertigungsauftrag ${a.nummer} abbrechen`, 'Er lässt sich danach nicht wieder aufnehmen.', 'Fertigung abbrechen', 'Abgebrochen.', 'Nicht abgebrochen.')}>Abbrechen …</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {meldung ? <div className="tw-objhead-meldung"><MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : meldung.pdf ? <a className="tw-btn" href={meldung.pdf} target="_blank" rel="noreferrer">Karte öffnen</a> : undefined}>{meldung.text}</MessageStrip></div> : null}
      </header>
      {a ? (
        <div className="tw-objbody tw-va-body">
          <div className="tw-col-main">
            {a.halte.map((h, i) => <MessageStrip key={i} tone="warning" title="Der Auftrag ist angehalten." actions={h.vonHand && haelt ? <button type="button" className="tw-btn" disabled={laeuft || geaendert} onClick={() => void schritt('halt/aufheben', {}, 'Halt aufgehoben.', 'Halt nicht aufgehoben.')}>Halt aufheben</button> : undefined}>{h.grund}{h.vonHand || h.grund.startsWith('Umgestellt') ? '' : ' Er löst sich, sobald die Sperre dort aufgehoben ist.'}</MessageStrip>)}
            {a.wunsch ? <MessageStrip tone="warning" title={wunschtext(a.wunsch)} actions={darf('fertigung.auftrag.aendern') ? <><button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || geaendert} onClick={() => void entscheide(a, true)}>{beendet(a.wunsch) ? 'Fertigung abbrechen' : 'Übernehmen'}</button><button type="button" className="tw-btn" disabled={laeuft || geaendert} onClick={() => void entscheide(a, false)}>Weiter wie bisher</button></> : undefined}>{beendet(a.wunsch) ? 'Bis zur Entscheidung läuft die Fertigung weiter.' : darf('fertigung.auftrag.aendern') ? 'Übernehmen macht gedruckte Karten ungültig.' : 'Das entscheidet die Arbeitsvorbereitung. Bis dahin gilt die bisherige Karte.'}</MessageStrip> : null}
            {a.bestellung?.abweichung && !a.wunsch && !zu ? <MessageStrip tone="warning" title={`${abweichungstext(a.bestellung.abweichung)}.`}>{`Bestellt sind ${stueck(a.bestellung.bestellt)}${a.bestellung.geliefert > 0 ? `, geliefert ${stueck(a.bestellung.geliefert)}` : ''}. Gezählt sind alle Fertigungsaufträge der Position.`}</MessageStrip> : null}
            {a.fehlmenge > 0 ? <MessageStrip tone="warning" title={`${formatNumber(a.fehlmenge, 0)} von ${stueck(a.menge)} fehlen.`}>{nurLesen ? 'Die Arbeitsvorbereitung entscheidet, ob nachgefertigt wird.' : `Nachfertigen: „Einstellteile“ um mindestens ${formatNumber(a.fehlmenge, 0)} erhöhen und sichern, dann geht es an jedem Arbeitsgang weiter. Sonst den Kunden fragen${a.status === 'Fertig' ? ' und abschließen' : ''}.`}</MessageStrip> : null}
            {a.neuerIndex && !zu ? <MessageStrip tone="warning" title={`Zeichnungsindex ${a.neuerIndex} ist freigegeben, dieser Auftrag läuft mit ${a.index ?? '–'}.`} actions={darf('fertigung.auftrag.aendern') ? <><button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || geaendert} onClick={() => void entscheideIndex(a, true)}>{`Auf ${a.neuerIndex} umstellen`}</button>{a.indexGesperrt ? null : <button type="button" className="tw-btn" disabled={laeuft || geaendert} onClick={() => void entscheideIndex(a, false)}>{`Bei ${a.index ?? '–'} bleiben`}</button>}</> : undefined}>{`${a.schonGemeldet > 0 ? `Schon gemeldet: ${stueck(a.schonGemeldet)}. ` : ''}${a.indexGesperrt ? `Index ${a.index ?? ''} ist gesperrt, der Auftrag steht.` : 'Bis zur Entscheidung läuft die Fertigung weiter.'}`}</MessageStrip> : null}
            {a.abgleichhindernis ? <MessageStrip tone="warning" title="Die Rückverfolgung ist unvollständig.">{`${a.abgleichhindernis} Das Programm versucht es alle zwei Minuten wieder.`}</MessageStrip> : null}
            {a.materialhinweis && a.schonGemeldet > 0 ? <MessageStrip tone="warning" title="Material fehlt.">{a.materialhinweis}</MessageStrip> : null}
            {a.angerechnet?.length && !zu ? <MessageStrip tone="information" title="Hier entsteht nur der Rest.">{a.angerechnet.map((x) => <span key={x.nummer}>{stueck(x.menge)} deckt schon <a className="tw-link tw-mono" href={hrefFor({ page: 'fertigungsauftrag', nummer: x.nummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>{x.nummer}</a>, von Hand angelegt. </span>)}</MessageStrip> : null}
            {a.abbruchgrund ? <MessageStrip tone="information" title="Abgebrochen.">{a.abbruchgrund}</MessageStrip> : null}
            {geaendert && a.status !== 'Angelegt' && !nurLesen ? (
              <Card title="Grund der Änderung" id="card-fa-grund"><Field id="fa-grund" label="Warum ändert sich der freigegebene Auftrag?" required error={fehler.grund}><input id="fa-grund" className="tw-input" autoComplete="off" maxLength={500} aria-required value={grund} onChange={(e) => { setGrund(e.target.value); setFehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => k !== 'grund'))) }} {...fieldAria('fa-grund', fehler.grund)} /></Field></Card>
            ) : null}
            <Card title="Menge und Termin" id="card-fa-kopf">
              <div className="tw-form-grid tw-va-kopf">
                {feld('menge', 'Menge', { einheit: 'St', max: 12 })}
                {feld('einstellteile', 'Einstellteile', { einheit: 'St', max: 10 })}
                {feld('ausschussProzent', 'Ausschuss', { einheit: '%', max: 6, hint: `zu fertigen: ${stueck(a.fertigungsmenge)}` })}
                {feld('endtermin', 'Endtermin', { type: 'date' })}
                {feld('bemerkung', 'Bemerkung für die Werkstatt', { max: 1000, wide: true })}
              </div>
            </Card>
            <Card title="Arbeitsgänge" id="card-fa-gaenge">
              <Gaengetabelle a={a} gaenge={form.gaenge} fehler={fehler} nurLesen={nurLesen} zeiten={zeiten} klaeren={darf('fertigung.rueckmeldung.korrigieren') && meldbar} onKlaeren={setKlaerung} onUebernehmen={a.planquellen.length > 0 ? () => setPlan(true) : undefined} gesperrt={laeuft || geaendert} onAendern={(f) => { setForm((alt) => ({ ...alt, gaenge: f(alt.gaenge) })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('arbeitsgaenge')))) }} />
            </Card>
            <Card title="Material" id="card-fa-material">
              <Materialtabelle a={a} material={form.material} fehler={fehler} nurLesen={nurLesen} onAendern={(f) => { setForm((alt) => ({ ...alt, material: f(alt.material) })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('material')))) }} />
            </Card>
            {a.status === 'Angelegt' ? null : <Meldungskarte a={a} gruende={gruende} korrigieren={darf('fertigung.rueckmeldung.korrigieren') && !geaendert} onGeaendert={(title) => { setMeldung({ tone: 'positive', title }); setStand((s) => s + 1) }} />}
            <Aenderungen laden={ladeAenderungen} stand={`${a.nummer}-${a.version}`} />
          </div>
          <div className="tw-col-side">
            <Rueckfragenkarte objekt={fertigungsfragen(a.nummer)} stand={`${a.status}-${a.version}`} />
            {a.status === 'Angelegt' ? (
              <Card title="Vor der Freigabe" id="card-fa-pruefung">
                {fehlt.length === 0 ? <p>Es fehlt nichts.</p> : <ul className="tw-list-plain">{fehlt.map((p) => <li key={p.merkmal}><StatusBadge tone={p.sperrt ? 'negative' : 'warning'}>{p.merkmal}</StatusBadge> {p.text}</li>)}</ul>}
                {fehlt.length > 0 && !fehlt.some((p) => p.sperrt) ? <p className="tw-caption">Freigeben geht trotzdem.</p> : null}
              </Card>
            ) : (
              <Card title="Karten" id="card-fa-karten">
                {gueltig.length > 0 ? <p>{gueltig.length === 1 ? `Eine Karte gilt, gedruckt am ${zeitpunkt(gueltig[0]?.gedrucktAm ?? '')}.` : `${gueltig.length} Karten gelten, je Behälter eine.`} {recht('fertigung.auftrag.freigeben') ? <a className="tw-link" href={kartenUrl([a.nummer])} target="_blank" rel="noreferrer">Karte öffnen</a> : null}</p>
                  : <p>{meldbar ? 'Keine Karte gilt mehr. Bitte neu drucken.' : 'Es gilt keine Karte.'}</p>}
                {meldbar && darf('fertigung.auftrag.freigeben') ? (
                  <form className="tw-form-row" aria-label="Karten neu drucken" noValidate onSubmit={(e) => { e.preventDefault(); druckeNeu() }}>
                    <Field id="fa-behaelter" label="Behälter" number short error={fehler.behaelter}><input id="fa-behaelter" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" maxLength={2} value={behaelter} onChange={(e) => setBehaelter(e.target.value)} {...fieldAria('fa-behaelter', fehler.behaelter)} /></Field>
                    <button type="submit" className="tw-btn" disabled={laeuft || geaendert}>Neu drucken</button>
                  </form>
                ) : null}
              </Card>
            )}
            <Card title="Teil und Vorgaben" id="card-fa-teil">
              <dl className="tw-va-angaben">
                {([['Zeichnung', a.zeichnungsnummer], ['Index', a.index], ['Werkstoff', a.werkstoff], ['Maße', a.masse], ['Oberfläche', a.oberflaeche], ['Zeugnis', a.zeugnis], ['Fertigungslos', a.fertigungslos], ['Bestellung', a.bestellnummer], ['Freigegeben', a.freigegebenAm ? `${formatTag(a.freigegebenAm)}, ${a.freigegebenVon ?? ''}` : null], ['Kalkulation', a.kalkulation ? `${a.kalkulation}/${a.kalkulationsversion ?? ''}` : null]] as const)
                  .map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd data-tag={label === 'Freigegeben' || undefined}>{label === 'Fertigungslos' && recht('material.charge.sehen') ? <a className="tw-link tw-mono" href={hrefFor({ page: 'verwendung', nummer: wert })}>{wert}</a> : wert}</dd></div> : null))}
              </dl>
              {a.erstmuster || a.beistellung ? <p>{a.erstmuster ? <StatusBadge tone="warning">Erstmuster</StatusBadge> : null} {a.beistellung ? <StatusBadge tone="warning">Material vom Kunden</StatusBadge> : null}</p> : null}
              {a.forderungen.length > 0 ? <><h3 className="tw-label">Forderungen des Kunden</h3><ul className="tw-list-plain">{a.forderungen.map((f) => <li key={f.art}>{`${FORDERUNG[f.art] ?? f.art}: ${f.text}`}</li>)}</ul></> : null}
            </Card>
            {a.sollGesamtMin === undefined || a.istGesamtMin === 0 ? null : (
              <Card title="Zeit gesamt" id="card-fa-zeit"><dl className="tw-va-angaben"><div><dt className="tw-label">{`Soll für ${formatNumber(a.fertigungsmenge, 0)} St`}</dt><dd>{dauer(a.sollGesamtMin)}</dd></div><div><dt className="tw-label">Ist bisher</dt><dd>{dauer(a.istGesamtMin)}</dd></div></dl></Card>
            )}
          </div>
        </div>
      ) : null}
      {a && plan ? <Planuebernahme a={a} onUebernehmen={(von) => void uebernimmPlan(a, von)} onAbbruch={() => setPlan(false)} /> : null}
      {klaerung ? <Klaerungsdialog g={klaerung} gruende={gruende} onAbbruch={() => setKlaerung(null)} onFertig={() => { setKlaerung(null); setMeldung({ tone: 'positive', title: 'Klärung gebucht.' }); setStand((s) => s + 1) }} /> : null}
    </div>
  )
}
