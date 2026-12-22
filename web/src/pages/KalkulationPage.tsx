import { useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { CalcSchema } from '../components/CalcSchema'
import { Card } from '../components/Card'
import { DetailDialog } from '../components/DetailDialog'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Arbeitsgaenge, Arbeitsgangmeldungen } from '../components/kalkulation/Arbeitsgaenge'
import { Einmalkostenkarte } from '../components/kalkulation/Einmalkostenkarte'
import { Ergebniskennzahlen, peText, Schemaergebnis, Staffelergebnis } from '../components/kalkulation/Ergebnis'
import { Kalkulationskopf, type Kopffehler } from '../components/kalkulation/Kalkulationskopf'
import { Schemasaetze } from '../components/kalkulation/Schemasaetze'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import {
  ApiError,
  berechne,
  berechneStaffel,
  createKalkulation,
  deleteKalkulation,
  findKalkulation,
  getBeispielauftrag,
  getDetailTechnologien,
  getKalkulationAenderungen,
  getKalkulationStaffel,
  getKalkulationsArbeitsplaetze,
  getKalkulationsvorgaben,
  getSchemaAuswahl,
  updateKalkulation,
  type ArbeitsplatzAuswahl,
  type Einmalkostenart,
  type GespeicherteKalkulation,
  type Kalkulation,
  type SchemaAuswahl,
  type Staffelpreis,
  type Technologiebeschreibung,
  type Verrechnung,
  fehlertext,
} from '../lib/api'
import { formatTag } from '../lib/datum'
import { kalkulationsbezug } from '../lib/dokumente'
import { formatCurrency, formatNumber } from '../lib/format'
import {
  behalteSchluessel,
  formularAusAuftrag,
  formularZuAuftrag,
  holeStammNach,
  gleicherBezug,
  leeresKalkulationsFormular,
  nachfolger,
  ohneDetail,
  parseStaffel,
  saetzeFuerSchema,
  schemaAusAuswahl,
  STANDARD_VERRECHNUNG,
  stammAus,
  uebernimmDetail,
  uebernimmStammsatz,
  type AgZeile,
  type Feldfehler,
  type KalkulationsFormular,
} from '../lib/kalkulationFormular'
import { useDarf } from '../lib/berechtigungen'
import { protokollnamen } from '../lib/protokoll'
import type { Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige } from '../lib/rueckfrage'
import { feldInZeile, fokussiere } from '../lib/tabellentasten'
import { meldeNachWechsel } from '../lib/seitenmeldung'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

const DEBOUNCE_MS = 250
const START_STAFFEL = '1 10 50 100 500'

/**
 * Kalkulation anlegen (KA01, leer oder mit Vorlage) und bearbeiten (KA02): Kopf, Arbeitsgänge mit
 * Arbeitsplatz und Stammsatz, Fremdleistungen, Zuschläge; Schema und Staffel rechnen live.
 * Strg+S sichert, F3 führt zur Liste (KA03), F6 öffnet die Detailkalkulation des Arbeitsgangs mit dem Fokus; Tasten der Tabelle siehe
 * Arbeitsgaenge. Die Seite hält Laden, Rechnen und Sichern, die Karten (components/kalkulation) nur Anzeige und Eingabe.
 */
export function KalkulationPage({ nummer, vorlage, onOpen }: { nummer: number | null; vorlage?: string; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  // Ohne details.sehen fehlen Sätze, Zuschläge und Kosten im JSON; ohne Schreibrecht ist das Formular nur lesbar.
  const details = darf('kalkulation.details.sehen')
  const nurLesen = !darf(nummer !== null ? 'kalkulation.kalkulation.aendern' : 'kalkulation.kalkulation.anlegen')
  const darfAnlegen = darf('kalkulation.kalkulation.anlegen')
  const darfLoeschen = darf('kalkulation.kalkulation.loeschen')
  const darfSchemata = darf('kalkulation.schema.sehen')
  /** Zuschläge, Gewinn und Schemawechsel; ohne das Recht weist der Server Änderungen daran mit 403 ab. */
  const darfZuschlaege = darf('kalkulation.zuschlaege.aendern')
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<KalkulationsFormular>(leeresKalkulationsFormular)
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [gespeichert, setGespeichert] = useState<GespeicherteKalkulation | null>(null)
  const [auswahl, setAuswahl] = useState<ArbeitsplatzAuswahl[]>([])
  const [feldfehler, setFeldfehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [ergebnis, setErgebnis] = useState<Kalkulation | null>(null)
  const [rechenfehler, setRechenfehler] = useState<string | null>(null)
  const [staffelText, setStaffelText] = useState(START_STAFFEL)
  const [staffel, setStaffel] = useState<Staffelpreis[] | null>(null)
  const [sichert, setSichert] = useState(false)
  /** Zahl der Dokumente für den Sprung im Kopf; null, solange unbekannt oder ohne Recht. */
  const [dokumente, setDokumente] = useState<number | null>(null)
  /** Detailkalkulation: Zeile (key) im Dialog, zuletzt fokussierte Zeile für F6, Technologien (einmal geladen). */
  const [detailZeile, setDetailZeile] = useState<number | null>(null)
  const [fokusZeile, setFokusZeile] = useState<number | null>(null)
  const [technologien, setTechnologien] = useState<Technologiebeschreibung[] | null>(null)
  /** Verrechnung je Einmalkostenart und Preiseinheiten vom Server; bis dahin die gleichen Vorgaben im Browser. */
  const [verrechnung, setVerrechnung] = useState<Readonly<Record<Einmalkostenart, Verrechnung>>>(STANDARD_VERRECHNUNG)
  /** Schemata zur Wahl (aktive und die Version der gesicherten Kalkulation). */
  const [schemata, setSchemata] = useState<SchemaAuswahl[]>([])
  /** Nummer der angezeigten gesicherten Kalkulation; null erzwingt das (Neu-)Laden. */
  const [geladen, setGeladen] = useState<number | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  // Wechsel der Adresse (Zustand beim Rendern anpassen statt setState im Effect).
  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    if (nummer === null && vorlage === undefined) {
      setGespeichert(null)
      setGeladen(null)
      laden(leeresKalkulationsFormular())
      setFeldfehler({})
      setLaedt(false)
    } else if (nummer === null || nummer !== geladen) {
      setLaedt(true)
    }
  }

  const stamm = useMemo(() => stammAus(auswahl, gespeichert?.abgleich), [auswahl, gespeichert])

  // Vorlage mit abgelöstem oder unbekanntem Schema: die neue Kalkulation nimmt die aktive Version bzw. die Vorgabe.
  const schemaNeu = !gespeichert && form.schema ? schemaAusAuswahl(form.schema, schemata, true) : undefined
  if (schemaNeu && form.schema && !gleicherBezug(form.schema, schemaNeu)) {
    vorbelegen((f) => ({ ...f, schema: { kennung: schemaNeu.kennung, version: schemaNeu.schemaVersion }, saetze: saetzeFuerSchema(f.saetze, schemaNeu) }))
  }

  // Auswahl der Arbeitsplätze (aktiv, mit Sätzen); Energie zum Stichtag = Anlagedatum der Kalkulation. Ohne Datenbank leer.
  // Bewusst das UTC-Datum: danach rechnet auch der Server die Energiepreise (KalkulationEndpunkte.Stichtag).
  const stichtag = gespeichert?.erstelltAm.slice(0, 10)
  useEffect(() => {
    const ctrl = new AbortController()
    getKalkulationsArbeitsplaetze(ctrl.signal, stichtag).then((liste) => {
      setAuswahl(liste)
      // Wer schneller tippt, als die Liste lädt, hat die Nummer schon eingetragen.
      const nach = stammAus(liste)
      setForm((f) => (f.arbeitsgaenge.some((z) => holeStammNach(z, nach) !== z) ? { ...f, arbeitsgaenge: f.arbeitsgaenge.map((z) => holeStammNach(z, nach)) } : f))
    }, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'warning', title: 'Arbeitsplätze nicht geladen.', text: `${fehlertext(e)} Sätze von Hand eintragen.` })
    })
    return () => ctrl.abort()
  }, [stichtag, setForm])

  useEffect(() => {
    const ctrl = new AbortController()
    getKalkulationsvorgaben(ctrl.signal).then((v) => setVerrechnung(v.verrechnung), () => undefined)
    return () => ctrl.abort()
  }, [])

  // Schemata zur Wahl; die gesicherte Version kommt mit, auch wenn sie inzwischen abgelöst ist.
  const wunschKennung = gespeichert?.auftrag.schema?.kennung
  const wunschVersion = gespeichert?.auftrag.schema?.version
  useEffect(() => {
    const ctrl = new AbortController()
    const bezug = wunschKennung && wunschVersion ? { kennung: wunschKennung, version: wunschVersion } : null
    getSchemaAuswahl(ctrl.signal, bezug).then(setSchemata, () => undefined)
    return () => ctrl.abort()
  }, [wunschKennung, wunschVersion])

  // Kalkulation laden (KA02) bzw. Vorlage übernehmen (KA01 mit Vorlage).
  useEffect(() => {
    if (nummer === null && vorlage === undefined) return
    if (nummer !== null && nummer === geladen) return
    const ctrl = new AbortController()
    const quelle = nummer !== null
      ? findKalkulation(nummer, ctrl.signal)
      : vorlage === 'beispiel'
        ? getBeispielauftrag(ctrl.signal).then((auftrag) => ({ auftrag }))
        : findKalkulation(Number(vorlage), ctrl.signal)
    Promise.all([quelle, nummer === null ? getKalkulationsArbeitsplaetze(ctrl.signal).catch(() => []) : Promise.resolve([])]).then(
      ([k, aktiv]) => {
        setLaedt(false)
        setFeldfehler({})
        if (!k) {
          setMeldung({ tone: 'negative', title: `Kalkulation ${nummer ?? vorlage} gibt es nicht.`, text: 'Nummer prüfen oder in der Liste suchen (KA03).' })
          return
        }
        if (nummer !== null && 'id' in k) {
          setGespeichert(k)
          setGeladen(k.nummer)
          laden(formularAusAuftrag(k.auftrag))
          return
        }
        // Vorlage: neue Kalkulation; nicht übersteuerte Sätze kommen beim Sichern ohnehin aus dem aktuellen Stamm.
        const neu = formularAusAuftrag(k.auftrag)
        const aktuell = stammAus(aktiv)
        setGespeichert(null)
        // Ohne Recht auf Zuschläge gelten die Sätze des Schemas; die Meldung unten nennt es (nichts entfällt still).
        const ohneSaetze = !darfZuschlaege && Object.keys(neu.saetze).length > 0
        laden({
          ...neu,
          saetze: ohneSaetze ? {} : neu.saetze,
          bezeichnung: vorlage === 'beispiel' ? neu.bezeichnung : `${neu.bezeichnung} (Kopie)`,
          arbeitsgaenge: neu.arbeitsgaenge.map((z) => (z.uebersteuert ? z : uebernimmStammsatz(z, aktuell))),
        })
        if (vorlage !== 'beispiel') setMeldung({ tone: 'information', title: `Vorlage Kalkulation ${vorlage}.`, text: `Werte sind übernommen; Bezeichnung anpassen und sichern.${ohneSaetze ? ` Die übersteuerten Zuschläge (Zeile ${Object.keys(neu.saetze).join(', ')}) sind nicht übernommen, dafür fehlt das Recht; es gelten die Sätze des Schemas.` : ''}` })
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Kalkulation nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, vorlage, geladen, laden, darfZuschlaege])

  // Live rechnen: Schema und Staffel über die Berechnungs-Endpunkte (ohne zu sichern).
  const live = useMemo(() => formularZuAuftrag(form), [form])
  const staffelLose = useMemo(() => parseStaffel(staffelText), [staffelText])
  useEffect(() => {
    const auftrag = live.auftrag
    if (!auftrag || nurLesen) return
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      berechne(auftrag, ctrl.signal).then(
        (k) => {
          setErgebnis(k)
          setRechenfehler(null)
        },
        (e: unknown) => {
          if (!ctrl.signal.aborted) setRechenfehler(fehlertext(e))
        },
      )
      if (staffelLose.length > 0) berechneStaffel(auftrag, staffelLose, ctrl.signal).then(setStaffel, () => undefined)
    }, DEBOUNCE_MS)
    return () => {
      window.clearTimeout(timer)
      ctrl.abort()
    }
  }, [live, staffelLose, nurLesen])

  // Nur lesen: Staffel der gesicherten Kalkulation rechnet der Server (Sätze fehlen im Browser).
  const gespeichertId = gespeichert?.id
  useEffect(() => {
    if (!nurLesen || !gespeichertId || staffelLose.length === 0) return
    const ctrl = new AbortController()
    getKalkulationStaffel(gespeichertId, staffelLose, ctrl.signal).then(setStaffel, () => undefined)
    return () => ctrl.abort()
  }, [nurLesen, gespeichertId, staffelLose])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getKalkulationAenderungen(gespeichertId ?? '', signal), [gespeichertId])

  const sichern = useCallback(async () => {
    if (sichert || laedt || nurLesen) return
    const { auftrag, fehler } = formularZuAuftrag(form)
    if (!auftrag) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const neu = gespeichert ? await updateKalkulation(gespeichert.id, gespeichert.version, auftrag) : await createKalkulation(auftrag)
      setGespeichert(neu)
      setGeladen(neu.nummer)
      laden(behalteSchluessel(formularAusAuftrag(neu.auftrag), form))
      setFeldfehler({})
      setMeldung({ tone: 'positive', title: `Kalkulation ${neu.nummer} ${gespeichert ? 'gesichert' : 'angelegt'}.`, text: `Verkaufspreis ${formatCurrency(neu.ergebnis.preisJePreiseinheit)} je ${peText(neu.ergebnis.preiseinheit)} bei ${formatNumber(neu.auftrag.losgroesse, 0)} Stk, Positionswert ${formatCurrency(neu.ergebnis.positionswert)}.` })
      if (!gespeichert) onOpen({ page: 'kalkulation-bearbeiten', nummer: neu.nummer })
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Kalkulation wurde inzwischen geändert.', text: `Jemand anderes hat sie gesichert oder gelöscht. „Neu laden“ holt den aktuellen Stand; Ihre Eingaben hier gehen dabei verloren. (${e.message})`, neuLaden: true })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [form, gespeichert, laden, laedt, nurLesen, onOpen, sichert])

  const loeschen = async () => {
    if (!gespeichert || !(await bestaetige({ titel: `Kalkulation ${gespeichert.nummer} löschen?`, text: 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
    try {
      await deleteKalkulation(gespeichert.id, gespeichert.version)
      freigeben()
      meldeNachWechsel(`Kalkulation ${gespeichert.nummer} gelöscht.`, gespeichert.auftrag.bezeichnung)
      onOpen({ page: 'kalkulationen' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    }
  }

  const neuLaden = () => {
    setMeldung(null)
    setLaedt(true)
    setGeladen(null)
  }

  const oeffneDetail = async (key: number) => {
    try {
      if (!technologien) setTechnologien(await getDetailTechnologien())
      setDetailZeile(key)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Detailkalkulation nicht verfügbar.', text: fehlertext(e) })
    }
  }

  /** Dialog schließen und in der Zeile weiterarbeiten: „platz“ (Arbeitsplatz eintragen) oder „tr“ (Zeiten von Hand). */
  const zurueckInZeile = (key: number, spalte: string) => {
    setDetailZeile(null)
    requestAnimationFrame(() => fokussiere(feldInZeile(document.body, String(key), spalte)))
  }

  // Tastatur: Strg+S sichert, F3 zurück zur Liste, F6 Detail. Im Detaildialog gelten dessen Tasten.
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (detailZeile !== null) return
    if (e.key === 'F6') {
      e.preventDefault()
      // Nur lesen: das Detail öffnet lesend, wenn der Arbeitsgang eines hat.
      const zeilen = nurLesen ? form.arbeitsgaenge.filter((z) => z.detail) : form.arbeitsgaenge
      const key = zeilen.find((z) => z.key === fokusZeile)?.key ?? zeilen[0]?.key
      if (key !== undefined) void oeffneDetail(key)
    } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    } else if (e.key === 'F3') {
      e.preventDefault()
      onOpen({ page: 'kalkulationen' })
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const waehleSchema = (s: SchemaAuswahl) =>
    setForm((f) => ({ ...f, schema: { kennung: s.kennung, version: s.schemaVersion }, saetze: saetzeFuerSchema(f.saetze, s) }))
  const aendereArbeitsgaenge = (f: (zeilen: AgZeile[]) => AgZeile[]) => setForm((x) => ({ ...x, arbeitsgaenge: f(x.arbeitsgaenge) }))

  // Meldungen des Rechenkerns zu Kopfangaben stehen am Feld (z. B. „Losgröße muss größer 0 sein“, „braucht das Fertiggewicht“).
  const amFeld = (name: string) => (rechenfehler?.includes(name) ? rechenfehler : undefined)
  const kopffehler: Kopffehler = {
    ...feldfehler,
    losgroesse: (form.losgroesse.trim() ? live.fehler.losgroesse : undefined) ?? amFeld('Losgröße') ?? feldfehler.losgroesse,
    fertiggewicht: live.fehler.fertiggewicht ?? amFeld('Fertiggewicht'),
    oberflaeche: live.fehler.oberflaeche ?? amFeld('Oberfläche'),
    einstellteile: live.fehler.einstellteile ?? amFeld('Einstellteile'),
    ausschuss: live.fehler.ausschuss ?? amFeld('Ausschuss'),
  }
  const sonstigerRechenfehler = rechenfehler && !rechenfehler.includes('Losgröße') ? rechenfehler : null
  const aktuell = nurLesen ? (gespeichert?.ergebnis ?? null) : live.auftrag && !rechenfehler ? ergebnis : null
  const pe = aktuell?.preiseinheit ?? form.preiseinheit
  const altbestand = gespeichert?.regelwerk === 1 ? gespeichert.schnappschuss : null
  const schema = schemaAusAuswahl(form.schema, schemata, !gespeichert)
  const gespeichertesSchema = gespeichert ? schemata.find((x) => gleicherBezug(gespeichert.auftrag.schema, x)) : undefined
  const neueresSchema = gleicherBezug(form.schema, gespeichertesSchema) ? nachfolger(gespeichertesSchema, schemata) : undefined
  /** Erste offene Eingabe, solange das Formular nicht rechenbar ist (nach Bezeichnung und Losgröße). */
  const offen = !live.auftrag && form.bezeichnung.trim() && form.losgroesse.trim() ? (Object.values(live.fehler)[0] ?? null) : null
  const vorschlag = aktuell?.preiseinheitVorschlag != null && aktuell.preiseinheitVorschlag !== form.preiseinheit ? aktuell.preiseinheitVorschlag : null
  const titel = gespeichert ? `${gespeichert.nummer} ${gespeichert.auftrag.bezeichnung}` : form.bezeichnung.trim() || 'Kalkulation anlegen'
  /** Sperre ohne Schreibrecht und beim Laden; Meldungen und ihre Knöpfe stehen außerhalb. */
  const sperre = { className: nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain', disabled: nurLesen || laedt }
  const namen = useMemo(() => protokollnamen(gespeichertesSchema), [gespeichertesSchema])

  return (
    <div className="tw-objpage tw-objpage-kalk">
      <header className="tw-objhead tw-objhead-fest">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {gespeichert ? <StatusBadge tone="information">In Kalkulation</StatusBadge> : <StatusBadge tone="neutral">Neu, nicht gesichert</StatusBadge>}
            {gespeichert && geaendert && !nurLesen ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
            {gespeichert || vorlage === 'beispiel' ? (
              <span className="tw-objhead-sub tw-caption">{gespeichert ? `Version ${gespeichert.version} · geändert ${formatTag(gespeichert.geaendertAm)}` : 'Beispielteil als Vorlage'}</span>
            ) : null}
          </div>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || laedt} onClick={() => void sichern()}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {gespeichert && dokumente !== null ? (
              <button type="button" className="tw-btn" onClick={() => document.getElementById('card-dokumente')?.closest('section')?.scrollIntoView({ block: 'center' })}>{`Dokumente (${dokumente})`}</button>
            ) : null}
            {gespeichert && darfAnlegen ? (
              <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'kalkulation', vorlage: String(gespeichert.nummer) })}>
                Als Vorlage kopieren
              </button>
            ) : null}
            {gespeichert && darfLoeschen ? (
              <button type="button" className="tw-btn tw-btn-negative" disabled={sichert} onClick={() => void loeschen()}>
                Löschen
              </button>
            ) : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'kalkulationen' })}>
              Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span>
            </button>
          </div>
        </div>
        <Ergebniskennzahlen ergebnis={aktuell} preiseinheit={pe} details={details} laedt={laedt} />
        {/* Im feststehenden Kopf: wer unten in der Tabelle sichert, sieht Erfolg, Fehler und Konflikt trotzdem. */}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip
              tone={meldung.tone}
              title={meldung.title}
              onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={neuLaden}>Neu laden</button> : undefined}
            >
              {meldung.text}
            </MessageStrip>
          </div>
        ) : null}
      </header>

      <div className={details ? 'tw-objbody tw-kalk-body' : 'tw-objbody tw-kalk-body tw-kalk-kurz'}>
        {/* Formular ohne eigene Box (display: contents): oben, unten und Ergebnis sind Felder desselben Rasters. */}
        <form className="tw-kalk-form" aria-label="Kalkulation" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
          <div className="tw-col-main tw-kalk-oben">
            <Arbeitsgangmeldungen zeilen={form.arbeitsgaenge} aendern={aendereArbeitsgaenge} stamm={stamm} auswahl={auswahl} details={details} nurLesen={nurLesen} />
            {altbestand ? (
              <MessageStrip
                tone="information"
                title={`Gerechnet mit Regelwerk 1 (Stand ${formatTag(altbestand.zeitpunkt)}).`}
                actions={nurLesen ? undefined : <button type="button" className="tw-btn" disabled={sichert || laedt} onClick={() => void sichern()}>Neu rechnen und sichern</button>}
              >
                {`Gültiger Preis bis zum neuen Sichern: ${formatCurrency(altbestand.preisJePreiseinheit)} je Stück bei ${formatNumber(altbestand.losgroesse, 0)} Stk (Positionswert ${formatCurrency(altbestand.positionswert)}). `
                  + (gespeichert && gespeichert.ergebnis.preiseinheit === altbestand.preiseinheit && gespeichert.ergebnis.preisJePreiseinheit === altbestand.preisJePreiseinheit
                    ? 'Der neue Rechenkern ergibt denselben Preis.'
                    : `Der neue Rechenkern ergibt ${gespeichert ? formatCurrency(gespeichert.ergebnis.preisJePreiseinheit) : '–'} je ${peText(gespeichert?.ergebnis.preiseinheit ?? 1)} (gerundet erst im Ergebnis statt je Zeile).`)}
              </MessageStrip>
            ) : null}
            {nurLesen ? <MessageStrip tone="information" title="Nur Anzeige.">{details ? 'Für Änderungen fehlt die Berechtigung.' : 'Sätze, Zuschläge und Kosten sind ohne Berechtigung ausgeblendet; Änderungen sind nicht möglich.'}</MessageStrip> : null}
            <fieldset {...sperre}>
              <Kalkulationskopf form={form} aendern={(teil) => setForm((f) => ({ ...f, ...teil }))} fehler={kopffehler} details={details} nurLesen={nurLesen} vorschlag={vorschlag} mengen={aktuell?.mengen} />
              <Arbeitsgaenge
                zeilen={form.arbeitsgaenge}
                aendern={aendereArbeitsgaenge}
                stamm={stamm}
                auswahl={auswahl}
                ergebnis={aktuell}
                feldfehler={feldfehler}
                details={details}
                nurLesen={nurLesen}
                tasten={!laedt && detailZeile === null}
                onZeile={setFokusZeile}
                onDetail={(key) => void oeffneDetail(key)}
              />
              <Einmalkostenkarte
                zeilen={form.einmalkosten}
                aendern={(f) => setForm((x) => ({ ...x, einmalkosten: f(x.einmalkosten) }))}
                verrechnung={verrechnung}
                separat={aktuell?.einmalkostenSeparat ?? []}
                feldfehler={feldfehler}
                details={details}
                nurLesen={nurLesen}
              />
            </fieldset>
          </div>
          <div className="tw-col-main tw-kalk-unten">
            <fieldset {...sperre}>
              <Schemasaetze
                schemata={schemata}
                schema={schema}
                bezug={form.schema}
                nachfolger={neueresSchema}
                saetze={form.saetze}
                fehler={{ ...feldfehler, ...live.fehler }}
                details={details}
                nurLesen={nurLesen}
                schemaFrei={darfZuschlaege || !gespeichert}
                darfZuschlaege={darfZuschlaege}
                schemaText={aktuell ? `${aktuell.schemaKennung}${aktuell.schemaBezeichnung ? ` – ${aktuell.schemaBezeichnung}` : ''}` : ''}
                onSchema={waehleSchema}
                onSaetze={(saetze) => setForm((f) => ({ ...f, saetze }))}
                onSchemata={darfSchemata ? () => onOpen({ page: 'schemata' }) : undefined}
              />
            </fieldset>
          </div>
        </form>

        <div className="tw-col-side tw-kalk-seite">
          {details ? (
            <Schemaergebnis
              ergebnis={aktuell}
              fehler={sonstigerRechenfehler}
              stand={gespeichert?.regelwerk === 2 ? gespeichert.schnappschuss : null}
              vergleichen={!nurLesen}
              platzhalter={laedt ? 'Kalkulation wird geladen …' : offen ? `Noch nicht rechenbar: ${offen}` : 'Bezeichnung, Losgröße und Arbeitsgänge eintragen; das Schema rechnet mit.'}
            />
          ) : null}
          {details && altbestand?.schema ? (
            <Card title="Stand von damals (Regelwerk 1)" id="card-altstand">
              <CalcSchema rows={altbestand.schema} caption="Kalkulationsschema Regelwerk 1" />
            </Card>
          ) : null}
          <Staffelergebnis
            staffel={aktuell ? (staffel ?? []).filter((s) => staffelLose.includes(s.losgroesse)) : []}
            losgroesse={aktuell?.losgroesse ?? null}
            preiseinheit={pe}
            details={details}
            text={staffelText}
            onText={setStaffelText}
          />
          {/* Dokumente der Kalkulation nennen Einkaufspreise (Lieferantenangebote): gleiches Recht wie die Kosten, der Server prüft es selbst. */}
          {gespeichert && details ? <Dokumentekarte objekt={kalkulationsbezug(gespeichert.nummer)} onAnzahl={setDokumente} /> : null}
        </div>
        {gespeichert ? <div className="tw-kalk-protokoll"><Aenderungen laden={ladeAenderungen} stand={`${gespeichert.id}-${gespeichert.version}`} namen={namen} /></div> : null}
      </div>
      {detailZeile !== null && technologien ? (() => {
        const z = form.arbeitsgaenge.find((x) => x.key === detailZeile)
        return z ? (
          <DetailDialog
            ag={`${z.nummer}${z.bezeichnung.trim() ? ` ${z.bezeichnung.trim()}` : ''}`}
            arbeitsplatz={z.arbeitsplatz.trim() || null}
            platz={auswahl.find((a) => a.nummer === z.arbeitsplatz.trim()) ?? null}
            detail={z.detail}
            technologien={technologien}
            nurLesen={nurLesen}
            onAbbrechen={() => setDetailZeile(null)}
            onArbeitsplatz={() => zurueckInZeile(z.key, 'platz')}
            onVonHand={(verwerfen) => {
              if (verwerfen) aendereArbeitsgaenge((alle) => alle.map((x) => (x.key === z.key ? ohneDetail(x) : x)))
              zurueckInZeile(z.key, 'tr')
            }}
            onUebernehmen={(detail, ergebnis) => {
              aendereArbeitsgaenge((alle) => alle.map((x) => (x.key === z.key ? uebernimmDetail(x, detail, ergebnis) : x)))
              setDetailZeile(null)
              setMeldung({ tone: 'positive', title: 'Detail übernommen.', text: `Arbeitsgang ${z.nummer}: tr ${formatNumber(ergebnis.trMin)} min, te ${formatNumber(ergebnis.teMin)} min. Zum Speichern sichern (Strg+S).` })
            }}
          />
        ) : null
      })() : null}
    </div>
  )
}
