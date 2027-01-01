import { Fragment, useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Absagedialog, Annahmedialog, Freigabedialog, Nachfassdialog, Vereinbarungsdialog } from '../components/angebot/Abschlussdialoge'
import { Antwortkarte, Freigabehinweis, Nachfasskarte, OffenerWert } from '../components/angebot/Abschlusskarten'
import { Angebotspositionen } from '../components/angebot/Angebotspositionen'
import { Auftragsknopf } from '../components/auftrag/Auftragsknopf'
import { Kalkulationswahl, type GewaehlteKalkulation } from '../components/angebot/Kalkulationswahl'
import { Kopierdialog } from '../components/angebot/Kopierdialog'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dialog } from '../components/Dialog'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field, fieldAria } from '../components/Field'
import { Fehlliste } from '../components/angebot/Fehlliste'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Partnerwahl } from '../components/partner/Partnerwahl'
import { StatusBadge } from '../components/StatusBadge'
import { Verschnittebene } from '../components/verschnitt/Verschnittebene'
import { Rueckfragenkarte } from '../components/Rueckfragenkarte'
import {
  abweichungen, angebotsbezug, angebotskennung, ANGEBOTSSTATUS, entscheideFreigabe, fehlerImFormular, fehlerzusammenfassung, formularAus, formularZuEingabe, getAngebot, getAngebotAenderungen, getAngebotsstamm, gibAus, holeAnfrageposition, holeKalkulation, holeKundendaten, holePreise,
  holeNeueKalkulation, meldeVersand, neueAngebotsversion, nimmAbsageZurueck, oeffneWieder, rechne, updateAngebot, vereinbar, VERSANDWEG, verwirfAngebot, vorschauUrl, type Angebot, type AngebotFormular, type Angebotsstamm, type Angebotsverweis, type Belegsprache, type Feldfehler, type Versandweg,
} from '../lib/angebot'
import { ApiError, fehlertext, type FehlendeAngabe } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, formatTag, isoDate } from '../lib/datum'
import { inhaltUrl } from '../lib/dokumente'
import { mitFehlerfokus } from '../lib/fokus'
import { feldwert, formatNumber } from '../lib/format'
import { blaetterAusAngebot, type Planaufruf } from '../lib/planaufruf'
import { geldText } from '../lib/preise'
import { ANGEBOTSPROTOKOLL } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel, schliesseSeitenmeldung } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { angebotsfragen } from '../lib/objektfragen'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean; pdf?: string; fehlend?: readonly FehlendeAngabe[] }
type Kopffeld = 'kundenreferenz' | 'anfragedatum' | 'angebotsdatum' | 'gueltigBis' | 'ansprechpartner' | 'ansprechpartnerEMail' | 'zahlungsbedingung' | 'lieferbedingung'
const LEER: AngebotFormular = { sprache: 'de', anfragedatum: '', kundenreferenz: '', angebotsdatum: '', gueltigBis: '', anschrift: '', ansprechpartner: '', ansprechpartnerEMail: '', zahlungsbedingung: '', lieferbedingung: '', kopftext: null, fusstext: null, positionen: [] }
const KEINE: readonly number[] = []
const SPRACHEN = [{ wert: 'de', text: 'Deutsch' }, { wert: 'en', text: 'Englisch' }]
const RECHENPAUSE_MS = 250
const TON = { Fehlt: 'negative', Warnung: 'warning', Information: 'information' } as const
const TITEL = { Fehlt: 'Fehlt noch', Warnung: 'Prüfen', Information: 'Hinweis' } as const
const pdfUrl = (a: Angebot) => (a.beleg ? inhaltUrl(a.beleg.dokument, a.beleg.version, true) : undefined)

/** Angebot ändern (VA22) und anzeigen (VA23). Nur ein Entwurf ist änderbar; ab der Ausgabe geht es über eine neue Version weiter. */
export function AngebotPage({ nummer, version, nurAnzeigen, absender, onOpen }: { nummer: string; version?: number; nurAnzeigen?: boolean; absender?: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const aendern = darf('angebot.angebot.aendern')
  const ausgeben = darf('angebot.angebot.ausgeben') && !nurAnzeigen
  const [a, setA] = useState<Angebot | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<AngebotFormular>(() => LEER)
  const nurLesen = Boolean(nurAnzeigen) || !aendern || a?.status !== 'Entwurf'
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [stamm, setStamm] = useState<Angebotsstamm | null>(null)
  const [vorschau, setVorschau] = useState<{ form: AngebotFormular; antwort: Angebot | null; gesendet: number[]; fehler: string | null } | null>(null)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [dialog, setDialog] = useState<'versand' | 'freigabe' | 'nachfassen' | 'annahme' | 'absage' | 'vereinbarung' | 'kopie' | 'rest' | 'kalkulation' | null>(null)
  const [stand, setStand] = useState(0)
  /** Offener Verschnittplan zu den Zuschnitten; das Angebot bleibt darunter, wie es ist. */
  const [plan, setPlan] = useState<Planaufruf | null>(null)

  const uebernimm = useCallback((x: Angebot) => { setA(x); laden(formularAus(x)); setVorschau(null); setFehler({}) }, [laden])
  useEffect(() => {
    const ctrl = new AbortController()
    getAngebot(nummer, version, ctrl.signal).then(uebernimm,
      (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `Das Angebot ${nummer}${version ? `/${version}` : ''} gibt es nicht.` : 'Angebot nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer, version, stand, uebernimm])
  useEffect(() => {
    const ctrl = new AbortController()
    if (!nurLesen) getAngebotsstamm(ctrl.signal).then(setStamm, () => undefined)
    return () => ctrl.abort()
  }, [nurLesen])

  // Jede Änderung rechnet der Server mit derselben Regel wie beim Sichern; angezeigt wird immer nur seine Antwort.
  // Beim Sichern ruht das Rechnen: Es käme sonst mit der eben abgelösten Version an (409).
  useEffect(() => {
    if (!a || nurLesen || !geaendert || laeuft) return
    const ctrl = new AbortController()
    const uhr = setTimeout(() => {
      const { eingabe, fehler: hier, plaetze } = formularZuEingabe(form, a.version, true)
      const ohne = (text: string) => setVorschau((alt) => ({ form, antwort: alt?.antwort ?? null, gesendet: alt?.gesendet ?? [], fehler: text }))
      if (Object.keys(hier).length > 0) { ohne(fehlerzusammenfassung(hier, form.positionen)); return }
      rechne(a, eingabe, ctrl.signal).then((antwort) => setVorschau({ form, antwort, gesendet: plaetze.map((i) => form.positionen[i]?.key ?? 0), fehler: null }), (e: unknown) => {
        if (!ctrl.signal.aborted) ohne(e instanceof ApiError && Object.keys(e.fields).length > 0 ? fehlerzusammenfassung(fehlerImFormular(e.fields, plaetze), form.positionen) : fehlertext(e))
      })
    }, RECHENPAUSE_MS)
    return () => { clearTimeout(uhr); ctrl.abort() }
  }, [a, form, geaendert, nurLesen, laeuft])
  const gerechnet = geaendert && !nurLesen ? vorschau : null
  const zeige = gerechnet?.antwort ?? a
  const rechnet = geaendert && !nurLesen && vorschau?.form !== form

  const melde = (e: unknown, titel: string) => setMeldung({ tone: 'negative', title: titel, text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409, fehlend: e instanceof ApiError ? e.fehlend : [] })
  /** Eine Aktion zur Zeit; ein zweiter Klick zählt nicht. */
  const einmal = async (tu: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    try { await tu() } finally { setLaeuft(false) }
  }
  /** Sichert den Entwurf; null, wenn etwas nicht stimmt (Fehler und Meldung stehen dann da). */
  const sichere = async (): Promise<Angebot | null> => {
    if (!a) return null
    if (!geaendert) return a
    const { eingabe, fehler: hier, plaetze } = formularZuEingabe(form, a.version)
    const falsch = (f: Feldfehler) => {
      mitFehlerfokus(() => setFehler(f))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlerzusammenfassung(f, form.positionen) })
    }
    if (Object.keys(hier).length > 0) { falsch(hier); return null }
    try {
      const x = await updateAngebot(a, eingabe)
      uebernimm(x)
      return x
    } catch (e) {
      if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length > 0) falsch(fehlerImFormular(e.fields, plaetze))
      else melde(e, 'Nicht gesichert.')
      return null
    }
  }
  const sichern = () => einmal(async () => {
    if (nurLesen) return
    const x = await sichere()
    if (x) { schliesseSeitenmeldung(); setMeldung({ tone: 'positive', title: `Entwurf ${angebotskennung(x)} gesichert.`, text: '' }) }
  })
  /** Aktion am gesicherten Stand: erst sichern, dann ausführen und die Antwort zeigen. */
  const fuehreAus = (titel: string, erfolg: (x: Angebot) => string, tu: (x: Angebot) => Promise<Angebot>) => einmal(async () => {
    const x = await sichere()
    if (!x) return
    try {
      const y = await tu(x)
      uebernimm(y)
      setMeldung({ tone: 'positive', title: erfolg(y), text: '' })
    } catch (e) { melde(e, titel) }
  })
  /** Das Fenster muss im Klick aufgehen; die Adresse bekommt es nach dem Sichern. */
  const zeigeVorschau = () => {
    const fenster = window.open('', '_blank')
    void einmal(async () => {
      const x = await sichere()
      if (x && fenster) fenster.location.href = vorschauUrl(x)
      else fenster?.close()
    })
  }
  const gebeAus = () => einmal(async () => {
    if (nurLesen || !ausgeben) return
    const x = await sichere()
    if (!x) return
    const fehlt = x.hinweise.filter((h) => h.art === 'Fehlt')
    if (fehlt.length > 0) { setMeldung({ tone: 'negative', title: 'Angebot noch nicht vollständig.', text: fehlt.map((h) => h.text).join(' '), fehlend: fehlt.map((h) => ({ text: h.text, sprungziel: h.sprungziel ?? null })) }); return }
    if (x.freigabe.sperrt) {
      if (x.freigabe.status === 'Angefordert') setMeldung({ tone: 'information', title: 'Das Angebot wartet auf die Freigabe.', text: 'Sobald jemand entschieden hat, steht eine Aufgabe auf der Startseite.' })
      else setDialog('freigabe')
      return
    }
    const pruefen = x.hinweise.filter((h) => h.art === 'Warnung').map((h) => h.text)
    if (!(await bestaetige({ titel: `Angebot ${angebotskennung(x)} ausgeben?`, text: `${x.belegfaehig ? 'Das PDF wird erzeugt und bei den Dokumenten abgelegt. ' : ''}Danach ist diese Version unveränderlich.`, aktion: 'Ausgeben', ton: 'normal', ...(pruefen.length > 0 ? { liste: { titel: 'Vorher prüfen', zeilen: pruefen } } : {}) }))) return
    try {
      const y = await gibAus(x)
      uebernimm(y)
      schliesseSeitenmeldung()
      setMeldung({ tone: 'positive', title: `Angebot ${angebotskennung(y)} ausgegeben.`, text: y.beleg ? `Das PDF ${y.beleg.demobeleg ? 'ist ein Demobeleg, gilt nicht und ' : ''}liegt bei den Dokumenten.` : 'Ohne PDF, weil Belegdruck oder Dokumente nicht installiert sind.', pdf: pdfUrl(y) })
    } catch (e) { melde(e, 'Nicht ausgegeben.') }
  })
  const legeVersionAn = (neueKalkulation = false) => einmal(async () => {
    if (!a) return
    const grund = neueKalkulation ? 'Neue Kalkulation' : await frageText({ titel: `Neue Version von Angebot ${a.nummer}`, text: 'Kopie als Entwurf mit heutigem Datum und neuer Gültigkeit. Die bisherige Version bleibt mit ihrem PDF stehen.', aktion: 'Neue Version', ton: 'normal', feld: 'Was ändert sich?', maxLength: 200 })
    if (grund === null) return
    try {
      const x = await neueAngebotsversion(a, grund, neueKalkulation)
      meldeNachWechsel(`Version ${angebotskennung(x)} angelegt.`, neueKalkulation ? `Kopie von Version ${a.versionsnummer} mit den Mengen und Preisen der neuen Kalkulation; Nachlässe gelten weiter.` : `Kopie von Version ${a.versionsnummer}.`)
      onOpen({ page: 'angebot', nummer: x.nummer, version: x.versionsnummer })
    } catch (e) { melde(e, 'Keine neue Version.') }
  })
  const verwerfe = () => einmal(async () => {
    if (!a) return
    const grund = await frageText({ titel: `Entwurf ${angebotskennung(a)} verwerfen`, text: 'Er lässt sich danach nur noch ansehen.', aktion: 'Verwerfen', feld: 'Grund', maxLength: 200 })
    if (grund === null) return
    try {
      const x = await verwirfAngebot(a, grund)
      freigeben()
      uebernimm(x)
      setMeldung({ tone: 'positive', title: `Entwurf ${angebotskennung(x)} verworfen.`, text: '' })
    } catch (e) { melde(e, 'Nicht verworfen.') }
  })
  /** Freigeben oder zurückgeben; gilt immer dem gesicherten Stand, den der Server zuletzt gezeigt hat. */
  const entscheide = (ja: boolean) => einmal(async () => {
    if (!a) return
    const grund = ja ? null : await frageText({ titel: `Angebot ${angebotskennung(a)} zurückgeben`, text: 'Wer die Freigabe angefordert hat, bekommt den Grund als Aufgabe.', aktion: 'Zurückgeben', feld: 'Was muss sich ändern?', maxLength: 200 })
    if (ja ? !(await bestaetige({ titel: `Angebot ${angebotskennung(a)} freigeben?`, text: 'Danach lässt es sich ausgeben. Wird ein Preis gesenkt, gilt die Freigabe nicht mehr.', aktion: 'Freigeben', ton: 'normal', liste: { titel: 'Grund für die Freigabe', zeilen: a.freigabe.gruende } })) : grund === null) return
    try {
      const x = await entscheideFreigabe(a, ja, grund)
      uebernimm(x)
      setMeldung({ tone: 'positive', title: ja ? `Angebot ${angebotskennung(x)} freigegeben.` : `Angebot ${angebotskennung(x)} zurückgegeben.`, text: `${x.freigabe.angefordertVon ?? 'Die Bearbeitung'} bekommt eine Aufgabe.` })
    } catch (e) { melde(e, 'Nicht entschieden.') }
  })
  /** Kopiert wird der gesicherte Stand; beim Entwurf also erst sichern. */
  const oeffneKopie = () => einmal(async () => { if (nurLesen || (await sichere())) setDialog('kopie') })
  const oeffne = () => einmal(async () => {
    if (!a) return
    const letzte = (a.bestellungen?.length ?? 0) > 1 ? a.bestellungen?.at(-1) : undefined
    const grund = await frageText({ titel: `Angebot ${angebotskennung(a)} wieder öffnen`, text: `${letzte ? `Bestellung ${letzte.nummer} wird zurückgenommen, ihre Positionen sind wieder offen; die früheren Bestellungen bleiben.` : 'Bestellung oder Absage wird zurückgenommen, das Angebot wartet wieder auf Antwort.'} Schon vereinbarte Preise bleiben und lassen sich in VK19 beenden.`, aktion: 'Wieder öffnen', ton: 'normal', feld: 'Grund', maxLength: 200 })
    if (grund === null) return
    try {
      const x = await oeffneWieder(a, grund)
      uebernimm(x)
      setMeldung({ tone: 'positive', title: x.restOffen ? `Der Rest von Angebot ${angebotskennung(x)} ist wieder offen.` : `Angebot ${angebotskennung(x)} ist wieder offen.`, text: '' })
    } catch (e) { melde(e, 'Nicht geöffnet.') }
  })
  /** Dialog fertig: neuen Stand zeigen und sagen, was geschehen ist. */
  const fertig = (titel: (x: Angebot) => string, text: (x: Angebot) => string = () => '') => (x: Angebot) => { setDialog(null); uebernimm(x); schliesseSeitenmeldung(); setMeldung({ tone: 'positive', title: titel(x), text: text(x) }) }
  const setzeZurueck = async () => {
    if (a && geaendert && (await bestaetige({ titel: 'Änderungen zurücknehmen?', text: 'Das Angebot steht dann wieder wie zuletzt gesichert.', aktion: 'Zurücknehmen' }))) { uebernimm(a); setMeldung(null) }
  }

  const liste: Route = { page: 'angebote', ...(nurAnzeigen ? { nurAnzeigen } : {}) }
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.defaultPrevented || dialog || plan) return
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
    else if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); void gebeAus() }
    else if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if (e.key === 'Escape' && !nurLesen && geaendert) { e.preventDefault(); void setzeZurueck() }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const id = a?.id ?? ''
  const ladeAenderungen = useCallback((signal: AbortSignal) => getAngebotAenderungen(id, signal), [id])
  const setze = (teil: Partial<AngebotFormular>) => {
    setForm((f) => ({ ...f, ...teil }))
    setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !(k in teil) && !('positionen' in teil && k.startsWith('positionen')))))
  }
  const feld = (name: Kopffeld, label: string, mehr: { type?: string; max?: number; hint?: string; required?: boolean } = {}) => (
    <Field id={`va-${name}`} label={label} error={fehler[name]} hint={mehr.hint} required={mehr.required}>
      <input id={`va-${name}`} className="tw-input" type={mehr.type} maxLength={mehr.max} autoComplete="off" aria-required={mehr.required || undefined} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`va-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const belegtext = (name: 'kopftext' | 'fusstext', label: string) => {
    const eigen = form[name] !== null
    return (
      <Field id={`va-${name}`} label={label} wide error={fehler[name]} hint={eigen ? 'Eigener Text für dieses Angebot' : 'Aus dem Textbaustein (OVT1); „gültig bis“ zieht nach'}
        extra={eigen ? <button type="button" className="tw-link tw-va-vorgabe" onClick={() => setze({ [name]: null })}>Wieder den Textbaustein nehmen</button> : null}>
        <textarea id={`va-${name}`} className="tw-input" rows={4} maxLength={6000} value={form[name] ?? zeige?.[name] ?? ''} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`va-${name}`, fehler[name], 'h')} />
      </Field>
    )
  }

  const person = darf('partner.ansprechpartner.sehen')
  const konditionen = darf('partner.konditionen.sehen')
  const entwurf = a?.versionen.find((v) => v.status === 'Entwurf' && v.versionsnummer !== a.versionsnummer)
  const lebend = a && (a.status === 'Freigegeben' || a.status === 'Versendet' || a.status === 'Abgeloest')
  const nachkalkuliert = Boolean(lebend && a.positionen.some((p) => p.neuer))
  const pdf = a ? pdfUrl(a) : undefined
  const abweichung = zeige ? abweichungen(zeige) : ''
  const preise = darf('angebot.preis.aendern')
  const schreibt = aendern && !nurAnzeigen
  const abschliessen = darf('angebot.angebot.abschliessen') && !nurAnzeigen
  const anlegen = darf('angebot.angebot.anlegen')
  const beimKunden = a?.status === 'Freigegeben' || a?.status === 'Versendet'
  const bestellt = a?.status === 'Angenommen' || a?.status === 'TeilweiseAngenommen'
  /** Teilweise bestellt, und der Rest lässt sich noch bestellen (auch nach dem Ablauf, wenn die Bestellung davor kam). */
  const restBestellbar = Boolean(a?.restOffen || a?.restAbgelaufen)
  const entscheidet = Boolean(a?.freigabe.darfEntscheiden) && !geaendert && !nurAnzeigen
  const zuAbbruch = () => setDialog(null)
  const planblaetter = darf('kalkulation.verschnitt.rechnen') ? blaetterAusAngebot(form.positionen) : []

  return (
    <Verschnittebene aufruf={plan} absender={absender} onZurueck={() => setPlan(null)}>
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{a ? `Angebot ${angebotskennung(a)} · ${a.kunde}` : `Angebot ${nummer}`}</h1>
            {a ? <StatusBadge tone={ANGEBOTSSTATUS[a.status].tone}>{ANGEBOTSSTATUS[a.status].text}</StatusBadge> : null}
            {geaendert && !nurLesen ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
          </div>
          {a ? (
            <p className="tw-objhead-sub">
              {a.anfrage && darf('kalkulation.anfrage.sehen') ? <><a className="tw-link" href={hrefFor({ page: 'anfrage', nummer: a.anfrage })}>Anfrage {a.anfrage}</a> · </> : null}
              {a.partner ? <><a className="tw-link" href={hrefFor({ page: 'partner', nummer: a.partner, nurAnzeigen: true })}>Kunde {a.partner}</a> · </> : null}
              gültig bis {formatDate(a.gueltigBis)}{a.betreuer ? ` · Bearbeitung: ${a.betreuer}` : ''}
              {a.ausgegebenAm ? ` · ausgegeben ${formatTag(a.ausgegebenAm)} von ${a.ausgegebenVon ?? '–'}` : ''}
              {a.versendetAm && a.versandweg ? ` · versendet ${formatTag(a.versendetAm)} (${VERSANDWEG[a.versandweg]}${a.versandempfaenger ? ` an ${a.versandempfaenger}` : ''})` : ''}
            </p>
          ) : null}
          {a ? <Kopierverweise a={a} nurAnzeigen={nurAnzeigen} /> : null}
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {entscheidet ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void entscheide(true)}>Freigeben</button> : null}
            {entscheidet ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void entscheide(false)}>Zurückgeben …</button> : null}
            {a && !nurLesen && ausgeben && !entscheidet ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft || (a.freigabe.status === 'Angefordert' && !geaendert)} onClick={() => void gebeAus()}>{zeige?.freigabe.sperrt ? 'Freigabe anfordern' : 'Ausgeben'} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button> : null}
            {a && !nurLesen ? <button type="button" className={`tw-btn${ausgeben ? '' : ' tw-btn-emphasized'}`} disabled={laeuft || !geaendert} onClick={() => void sichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {a?.status === 'Entwurf' && a.belegfaehig ? (geaendert && !nurLesen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={zeigeVorschau}>Sichern und Vorschau</button> : <a className="tw-btn" href={vorschauUrl(a)} target="_blank" rel="noreferrer">Vorschau</a>) : null}
            {bestellt && !nurAnzeigen ? <Auftragsknopf angebot={a.nummer} stand={a.version} onOpen={onOpen} onFehler={(e) => melde(e, 'Auftrag nicht angelegt.')} /> : null}
            {pdf ? <a className={`tw-btn${bestellt ? '' : ' tw-btn-emphasized'}`} href={pdf} target="_blank" rel="noreferrer">PDF öffnen</a> : null}
            {a?.status === 'Freigegeben' && ausgeben ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('versand')}>Versendet …</button> : null}
            {beimKunden && abschliessen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('annahme')}>Bestellung …</button> : null}
            {beimKunden && abschliessen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('absage')}>Absage …</button> : null}
            {restBestellbar && abschliessen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('annahme')}>Rest bestellt …</button> : null}
            {restBestellbar && abschliessen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('absage')}>Rest absagen …</button> : null}
            {(bestellt || a?.status === 'Abgesagt') && abschliessen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void oeffne()}>Wieder öffnen …</button> : null}
            {lebend && schreibt ? (entwurf ? <a className="tw-btn" href={hrefFor({ page: 'angebot', nummer: a.nummer, version: entwurf.versionsnummer })}>Zum Entwurf {entwurf.versionsnummer}</a> : <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void legeVersionAn()}>Neue Version</button>) : null}
            {nachkalkuliert && schreibt && !entwurf ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void legeVersionAn(true)}>Neue Version mit neuer Kalkulation</button> : null}
            {a?.restpositionen && anlegen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => setDialog('rest')}>Offene Positionen in neues Angebot …</button> : null}
            {a && anlegen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void oeffneKopie()}>Kopieren …</button> : null}
            {a && nurAnzeigen && aendern && a.status === 'Entwurf' ? <a className="tw-btn" href={hrefFor({ page: 'angebot', nummer: a.nummer, version: a.versionsnummer })}>Ändern</a> : null}
            {a && !nurLesen ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void verwerfe()}>Verwerfen …</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : meldung.pdf ? <a className="tw-btn" href={meldung.pdf} target="_blank" rel="noreferrer">PDF öffnen</a> : undefined}>{meldung.fehlend?.length ? <Fehlliste angaben={meldung.fehlend} /> : meldung.text}</MessageStrip>
          </div>
        ) : null}
      </header>
      {a && zeige ? (
        <div className="tw-objbody tw-va-body">
          <div className="tw-col-main">
            <form className="tw-form" aria-label="Angebot" noValidate onSubmit={(e) => e.preventDefault()}>
            {nurLesen ? null : (
              <Card title="Kopf" id="card-va-kopf">
                <div className="tw-form-grid tw-va-kopf">
                  {a.partner || a.anfrage ? null : (
                    <Partnerwahl id="va-kunde" label="Kunde zuordnen" rolle="Kunde" value="" hint={`„${a.kunde}“ hat noch keinen Stammsatz; es gelten Standardpreise`} disabled={laeuft}
                      onChange={(nr) => { if (nr) void fuehreAus('Kunde nicht zugeordnet.', (x) => `Kunde ${x.kunde} zugeordnet; Preise, Anschrift und Bedingungen übernommen.`, (x) => holeKundendaten(x, nr)) }} />
                  )}
                  {feld('kundenreferenz', 'Anfragenummer des Kunden', { max: 100 })}
                  {feld('anfragedatum', 'Anfrage vom', { type: 'date' })}
                  {feld('angebotsdatum', 'Angebotsdatum', { type: 'date', required: true })}
                  {feld('gueltigBis', 'Gültig bis', { type: 'date', required: true })}
                  {person ? feld('ansprechpartner', 'Zu Händen', { max: 100 }) : null}
                  <Field id="va-sprache" label="Sprache des Belegs" error={fehler.sprache}>
                    <Auswahlliste id="va-sprache" value={form.sprache} eintraege={SPRACHEN} onChange={(e) => setze({ sprache: e.target.value as Belegsprache })} />
                  </Field>
                </div>
              </Card>
            )}
            <Card title="Positionen" id="card-va-positionen" actions={planblaetter.length > 0 ? (
              <button type="button" className="tw-btn" title="Welche Platte passt, und wie wird sie gesägt? Ändert keinen Preis." onClick={() => setPlan({ herkunft: `Zuschnitte aus Angebot ${angebotskennung(a)}`, zurueck: 'Zurück zum Angebot', blaetter: planblaetter })}>Verschnittplan zeigen</button>
            ) : undefined}>
              <Angebotspositionen positionen={form.positionen} stand={zeige} gesendet={gerechnet?.gesendet ?? KEINE} stamm={stamm} fehler={fehler} waehrung={a.waehrung} nurLesen={nurLesen} englisch={form.sprache === 'en'} preise={preise} rechnet={rechnet}
                onAendern={(f) => { setForm((alt) => ({ ...alt, positionen: f(alt.positionen) })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('positionen')))) }}
                onNeueKalkulation={(p) => void fuehreAus('Nicht übernommen.', () => 'Neue Kalkulation übernommen; Nachlässe gelten weiter.', (x) => holeNeueKalkulation(x, p))}
                onAusKalkulation={darf('kalkulation.kalkulation.sehen') ? () => setDialog('kalkulation') : undefined} />
            </Card>
            <Card title="Anschrift, Bedingungen und Texte" id="card-va-texte" actions={nurLesen || !(a.partner ?? a.anfrage) ? undefined : <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void fuehreAus('Kundendaten nicht übernommen.', () => 'Anschrift, Ansprechpartner und Bedingungen aus dem Kundenstamm übernommen.', (x) => holeKundendaten(x))}>Kundendaten neu übernehmen</button>}>
              {nurLesen ? (
                <dl className="tw-va-angaben">
                  {([['Anschrift', a.anschrift], ['Zu Händen', a.ansprechpartner], ['Anfragenummer des Kunden', a.kundenreferenz], ['Anfrage vom', a.anfragedatum && formatDate(a.anfragedatum)], ['Sprache des Belegs', a.sprache === 'de' ? 'Deutsch' : 'Englisch'], ['Ansprechpartner bei uns', [a.betreuer, a.betreuerTelefon, a.betreuerEMail].filter(Boolean).join(' · ')], ['Angebotsdatum', formatDate(a.angebotsdatum)], ['Zahlung', a.zahlungsbedingung], ['Lieferung', a.lieferbedingung], ['Text vor den Positionen', a.kopftext], ['Text nach den Positionen', a.fusstext]] as const)
                    .map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd data-tag={label === 'Angebotsdatum' || label === 'Anfrage vom' || undefined}>{wert}</dd></div> : null))}
                </dl>
              ) : (
                <div className="tw-form-grid tw-va-texte">
                  <Field id="va-anschrift" label="Anschrift" required error={fehler.anschrift} hint="Höchstens 8 Zeilen">
                    <textarea id="va-anschrift" className="tw-input" rows={5} aria-required="true" value={form.anschrift} onChange={(e) => setze({ anschrift: e.target.value })} {...fieldAria('va-anschrift', fehler.anschrift, 'h')} />
                  </Field>
                  <div className="tw-va-spalte">
                    {konditionen ? feld('zahlungsbedingung', 'Zahlung', { max: 500 }) : null}
                    {konditionen ? feld('lieferbedingung', 'Lieferung', { max: 500 }) : null}
                    {person ? feld('ansprechpartnerEMail', 'E-Mail des Ansprechpartners', { max: 200, hint: 'Vorschlag beim Versand, steht nicht im Beleg' }) : null}
                  </div>
                  {belegtext('kopftext', 'Text vor den Positionen')}
                  {belegtext('fusstext', 'Text nach den Positionen')}
                </div>
              )}
            </Card>
            </form>
            <Dokumentekarte objekt={angebotsbezug(a.nummer)} nurLesen={!schreibt} stand={`${a.id}-${a.version}`} />
            <Aenderungen laden={ladeAenderungen} stand={`${a.id}-${a.version}`} namen={ANGEBOTSPROTOKOLL} />
          </div>
          <div className="tw-col-side">
            <Card title="Summe" id="card-va-summe">
              <div className="tw-va-summe" aria-busy={rechnet || undefined} aria-live="polite">
                <p className="tw-vk-preis"><strong>{zeige.summe.netto === null ? '–' : `${geldText(zeige.summe.netto, a.waehrung)}`}</strong></p>
                <OffenerWert a={a} />
                {zeige.zuschlaege.some((z) => z.ort === 'Summe') ? (
                  <dl className="tw-va-zuschlaege">
                    {zeige.positionssumme === null ? null : <div><dt>Summe der Positionen</dt><dd>{formatNumber(zeige.positionssumme)}</dd></div>}
                    {zeige.zuschlaege.map((z) => (z.ort === 'Summe' ? <div key={z.text}><dt>{z.text}</dt><dd>{z.betrag === null ? '–' : formatNumber(z.betrag)}</dd></div> : null))}
                  </dl>
                ) : null}
                {zeige.zuschlaege.map((z) => (z.ort === 'Summe' ? null : <p key={`${z.position ?? ''}${z.text}`} className="tw-caption">{z.position === null ? '' : `Position ${z.position}: `}{z.text}{z.betrag === null ? '' : ` ${formatNumber(z.betrag)}`}</p>))}
                {zeige.zuschlagVerdeckt ? <p className="tw-caption">Enthält einen Zuschlag aus den Bedingungen des Kunden; Einzelheiten brauchen das Recht auf Konditionen.</p> : null}
                {zeige.summe.netto !== null && zeige.summe.endbetrag === null ? <p className="tw-caption">netto, ohne Umsatzsteuer</p> : null}
                {zeige.summe.steuer !== null && zeige.summe.endbetrag !== null ? <p>{`+ ${feldwert(zeige.steuersatz)}\u00A0% Umsatzsteuer ${formatNumber(zeige.summe.steuer)} = `}<strong>{`${geldText(zeige.summe.endbetrag, a.waehrung)}`}</strong></p> : null}
                {zeige.summe.staffel ? <p>{`Staffelangebot ohne Summe; die größten Mengen ergeben ${geldText(zeige.summe.angebotswert, a.waehrung)}.`}</p> : zeige.summe.netto === null ? <p>Die Summe steht da, sobald alle Preise feststehen.</p> : null}
                {abweichung ? <p className="tw-va-abweichung">{abweichung}</p> : <p className="tw-caption">Kein Nachlass, kein Preis von Hand.</p>}
                {gerechnet?.fehler ? <p className="tw-msg tw-msg-error" role="status">Noch nicht gerechnet: {gerechnet.fehler}</p> : null}
              </div>
              <Freigabehinweis a={zeige} ungesichert={geaendert && !nurLesen} />
            </Card>
            <Rueckfragenkarte objekt={angebotsfragen(a.nummer)} stand={`${a.status}-${a.version}`} />
            <Antwortkarte a={a} onVereinbaren={bestellt && abschliessen && vereinbar(a) && darf('preise.vereinbarung.aendern') ? () => setDialog('vereinbarung') : undefined}
              onZuruecknehmen={abschliessen && (beimKunden || (a.status === 'TeilweiseAngenommen' && a.gueltigBis >= isoDate(new Date()))) ? (position) => void fuehreAus('Absage nicht zurückgenommen.', () => `Position ${position} ist wieder offen.`, (x) => nimmAbsageZurueck(x, position)) : undefined} />
            <Nachfasskarte a={a} onNachfassen={(beimKunden || a.restOffen) && abschliessen ? () => setDialog('nachfassen') : undefined} />
            {zeige.hinweise.length > 0 ? (
              <Card title="Vor dem Ausgeben" id="card-va-hinweise">
                <ul className="tw-list-plain">
                  {zeige.hinweise.map((h) => (
                    <li key={h.text} className="tw-va-punkt">
                      <StatusBadge tone={TON[h.art]}>{TITEL[h.art]}</StatusBadge>
                      <span>{h.sprungziel?.startsWith('#/') ? <a className="tw-link" href={h.sprungziel}>{h.text}</a> : h.text}{h.anfrageposition !== null && !nurLesen ? <> <button type="button" className="tw-link" onClick={() => void fuehreAus('Nicht übernommen.', () => `Position ${h.anfrageposition ?? ''} der Anfrage übernommen.`, (x) => holeAnfrageposition(x, h.anfrageposition ?? 0))}>Übernehmen</button></> : null}</span>
                    </li>
                  ))}
                </ul>
                {!nurLesen && zeige.hinweise.some((h) => h.preiseNeu) ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void fuehreAus('Preise nicht geholt.', () => 'Preise und Zuschläge von heute; Nachlässe gelten weiter.', holePreise)}>Preise neu holen</button> : null}
              </Card>
            ) : null}
            {a.verwerfungsgrund ? <MessageStrip tone="information" title="Verworfen.">{a.verwerfungsgrund}</MessageStrip> : null}
            <Card title="Versionen" id="card-va-versionen">
              <ul className="tw-list-plain">
                {a.versionen.map((v) => (
                  <li key={v.id} className="tw-va-version">
                    <span>{v.versionsnummer === a.versionsnummer ? <strong>Version {v.versionsnummer} (diese)</strong> : <a className="tw-link" href={hrefFor({ page: 'angebot', nummer: a.nummer, version: v.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>Version {v.versionsnummer}</a>}</span>
                    <StatusBadge tone={ANGEBOTSSTATUS[v.status].tone}>{ANGEBOTSSTATUS[v.status].text}</StatusBadge>
                    <span className="tw-caption" data-tag>{[formatDate(v.angebotsdatum), v.netto === null ? null : `${geldText(v.netto, a.waehrung)}`, v.aenderungsgrund].filter(Boolean).join(' · ')}</span>
                  </li>
                ))}
              </ul>
            </Card>
          </div>
        </div>
      ) : null}
      {dialog === 'versand' && a ? (
        <Versanddialog a={a} onAbbruch={zuAbbruch} onFertig={fertig((x) => `Angebot ${angebotskennung(x)} ist als versendet gemeldet.`, (x) => [x.anfrage ? 'Die Anfrage steht jetzt auf „Angeboten“.' : '', x.nachfassenAm ? `Nachfassen am ${formatDate(x.nachfassenAm)}.` : ''].filter(Boolean).join(' '))} />
      ) : null}
      {dialog === 'freigabe' && a ? <Freigabedialog a={a} onAbbruch={zuAbbruch} onFertig={fertig((x) => `Freigabe für Angebot ${angebotskennung(x)} angefordert.`, (x) => x.freigabe.hindernis ?? 'Sobald jemand entschieden hat, steht eine Aufgabe auf der Startseite.')} /> : null}
      {dialog === 'nachfassen' && a ? <Nachfassdialog a={a} onAbbruch={zuAbbruch} onFertig={fertig(() => 'Notiz festgehalten.', (x) => (x.nachfassenAm ? `Nächster Termin: ${formatDate(x.nachfassenAm)}.` : ''))} /> : null}
      {dialog === 'kalkulation' ? (
        <Kalkulationsdialog kunde={a?.kunde ?? ''} onAbbruch={zuAbbruch} onWahl={(k) => { setDialog(null); void fuehreAus('Kalkulation nicht übernommen.', () => `Kalkulation ${k.nummer} übernommen: ${k.bezeichnung}.`, (x) => holeKalkulation(x, k.nummer)) }} />
      ) : null}
      {(dialog === 'kopie' || dialog === 'rest') && a ? <Kopierdialog a={a} art={dialog === 'rest' ? 'Offene' : 'Alles'} onAbbruch={zuAbbruch} onFertig={(ziel) => { setDialog(null); onOpen(ziel) }} /> : null}
      {dialog === 'annahme' && a ? <Annahmedialog a={a} onAbbruch={zuAbbruch} onFertig={fertig((x) => `Bestellung zu Angebot ${angebotskennung(x)} erfasst.`, (x) => [x.restOffen ? `Der Rest bleibt offen${x.nachfassenAm ? `; nachfassen am ${formatDate(x.nachfassenAm)}` : ''}.` : '', vereinbar(x) && darf('preise.vereinbarung.aendern') ? '„Preise vereinbaren …“ schreibt die Preise für weitere Bestellungen fest.' : ''].filter(Boolean).join(' '))} /> : null}
      {dialog === 'absage' && a ? <Absagedialog a={a} onAbbruch={zuAbbruch} onFertig={fertig((x) => (x.status === 'Abgesagt' ? `Angebot ${angebotskennung(x)} ist abgesagt.` : x.status === 'TeilweiseAngenommen' && !x.restOffen ? 'Der Rest ist abgesagt; die Bestellung bleibt.' : 'Absage festgehalten; der Rest des Angebots bleibt offen.'))} /> : null}
      {dialog === 'vereinbarung' && a ? <Vereinbarungsdialog a={a} onAbbruch={zuAbbruch} onFertig={(nummern, wartend) => { setDialog(null); setMeldung({ tone: 'positive', title: nummern.length === 1 ? 'Preis vereinbart.' : `${nummern.length} Preise vereinbart.`, text: `${nummern.join(', ')} in VK19.${wartend.length === 0 ? '' : ` ${wartend.join(', ')} ${wartend.length === 1 ? 'wartet' : 'warten'} auf die Freigabe durch eine zweite Person.`}` }) }} /> : null}
    </div>
    </Verschnittebene>
  )
}

/** Position aus einer freigegebenen Kalkulation: Mengen, Preise und Einmalkosten kommen vom Server. */
function Kalkulationsdialog({ kunde, onAbbruch, onWahl }: { kunde: string; onAbbruch: () => void; onWahl: (k: GewaehlteKalkulation) => void }) {
  const [k, setK] = useState<GewaehlteKalkulation | null>(null)
  return (
    <Dialog id="va-kalkulation" formular titel="Position aus Kalkulation" text="Übernimmt Staffelmengen, Preise und separate Einmalkosten der freigegebenen Fassung." onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); if (k) onWahl(k) }}>
        <Kalkulationswahl id="va-kalkulation-nr" label="Kalkulation" wert={k} onWahl={setK} hint={k?.kunde && k.kunde !== kunde ? `Kalkuliert ist für „${k.kunde}“, das Angebot geht an „${kunde}“.` : undefined} />
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" disabled={k === null}>Übernehmen</button>
        </div>
      </form>
    </Dialog>
  )
}

const HOECHSTENS_KOPIEN = 5
/** Verweise in beide Richtungen: woraus dieses Angebot kopiert ist und was aus ihm entstanden ist, das Neueste zuerst. */
function Kopierverweise({ a, nurAnzeigen }: { a: Angebot; nurAnzeigen?: boolean }) {
  const link = (x: Angebotsverweis) => <a className="tw-link" href={hrefFor({ page: 'angebot', nummer: x.nummer, version: x.versionsnummer, ...(nurAnzeigen ? { nurAnzeigen } : {}) })}>Angebot {angebotskennung(x)}</a>
  const kopien = [...(a.kopien ?? [])].reverse()
  if (!a.herkunft && kopien.length === 0) return null
  return (
    <p className="tw-objhead-sub">
      {a.herkunft ? <>{a.herkunft.art === 'Offene' ? 'Offene Positionen aus ' : 'Kopiert aus '}{link(a.herkunft)}</> : null}
      {a.herkunft && kopien.length > 0 ? ' · ' : ''}
      {kopien.length > 0 ? 'Daraus entstanden: ' : ''}
      {kopien.slice(0, HOECHSTENS_KOPIEN).map((x, i) => <Fragment key={x.nummer}>{i > 0 ? ', ' : ''}{link(x)}{` (${[x.kunde === a.kunde ? null : x.kunde, x.status ? ANGEBOTSSTATUS[x.status].text : null].filter(Boolean).join(', ')})`}</Fragment>)}
      {kopien.length > HOECHSTENS_KOPIEN ? ` und ${kopien.length - HOECHSTENS_KOPIEN} ältere` : ''}
    </p>
  )
}

/** „Versendet“ mit Weg und Empfänger; das Programm verschickt selbst nichts. */
function Versanddialog({ a, onAbbruch, onFertig }: { a: Angebot; onAbbruch: () => void; onFertig: (x: Angebot) => void }) {
  const [weg, setWeg] = useState<Versandweg>('EMail')
  const [empfaenger, setEmpfaenger] = useState(a.ansprechpartnerEMail ?? '')
  const [fehler, setFehler] = useState<string | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const sende = async () => {
    if (laeuft) return
    setLaeuft(true)
    try { onFertig(await meldeVersand(a, weg, empfaenger)) } catch (e) { setLaeuft(false); setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e)) }
  }
  return (
    <Dialog id="va-versand" formular titel={`Angebot ${angebotskennung(a)} ist versendet`} text="Das Programm verschickt nichts. Bitte erst bestätigen, wenn das PDF beim Kunden ist oder unterwegs." onAbbruch={onAbbruch}>
      <form className="tw-form" noValidate onSubmit={(e) => { e.preventDefault(); void sende() }}>
        {fehler ? <MessageStrip tone="negative" title="Nicht gemeldet.">{fehler}</MessageStrip> : null}
        <Field id="va-weg" label="Weg">
          <Auswahlliste id="va-weg" value={weg} eintraege={(Object.keys(VERSANDWEG) as Versandweg[]).map((w) => ({ wert: w, text: VERSANDWEG[w] }))} onChange={(e) => { setWeg(e.target.value as Versandweg); if (e.target.value !== 'EMail' && empfaenger === a.ansprechpartnerEMail) setEmpfaenger(a.ansprechpartner ?? '') }} />
        </Field>
        <Field id="va-empfaenger" label="Empfänger"><input id="va-empfaenger" className="tw-input" maxLength={200} autoComplete="off" value={empfaenger} onChange={(e) => setEmpfaenger(e.target.value)} /></Field>
        <div className="tw-frage-aktionen">
          <button type="button" className="tw-btn" onClick={onAbbruch}>Abbrechen</button>
          <button type="submit" className="tw-btn tw-btn-emphasized" data-startfokus disabled={laeuft}>Versendet</button>
        </div>
      </form>
    </Dialog>
  )
}
