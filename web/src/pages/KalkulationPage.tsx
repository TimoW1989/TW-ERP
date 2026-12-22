import { Fragment, useCallback, useEffect, useEffectEvent, useMemo, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { CalcSchema } from '../components/CalcSchema'
import { DetailDialog } from '../components/DetailDialog'
import { Card } from '../components/Card'
import { Field, fieldAria } from '../components/Field'
import { Figure } from '../components/Figure'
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
  getDetailStamm,
  getKalkulationAenderungen,
  getKalkulationStaffel,
  getKalkulationsArbeitsplaetze,
  getKalkulationsvorgaben,
  getSchemaAuswahl,
  updateKalkulation,
  type Abrechnungsbasis,
  type ArbeitsplatzAuswahl,
  type DetailStamm,
  type Eigentum,
  type Einmalkostenart,
  type GespeicherteKalkulation,
  type Kalkulation,
  type SchemaAuswahl,
  type Staffelpreis,
  type Verrechnung,
} from '../lib/api'
import { formatDate } from '../lib/datum'
import { formatCurrency, formatNumber } from '../lib/format'
import {
  agHinweis,
  BASIS_TEXT,
  bezugText,
  EINMALKOSTENARTEN,
  formularAusAuftrag,
  feldwert,
  formularZuAuftrag,
  gleicherBezug,
  hatSatz,
  laufsatz,
  leereAgZeile,
  leereEkZeile,
  leererFremdarbeitsgang,
  leeresKalkulationsFormular,
  nachfolger,
  naechsteAgNummer,
  parseStaffel,
  PREISEINHEITEN,
  saetzeFuerSchema,
  satzSchluessel,
  schemaAusAuswahl,
  schemasatz,
  setzeEinmalkostenart,
  setzeSatz,
  setzeSchemasatz,
  setzeZeit,
  STANDARD_VERRECHNUNG,
  stammAus,
  uebernimmDetail,
  uebernimmStammsatz,
  waehleArbeitsplatz,
  type AgZeile,
  type EkZeile,
  type Feldfehler,
  type FremdFormular,
  type KalkulationsFormular,
  type SatzFeld,
} from '../lib/kalkulationFormular'
import { useDarf } from '../lib/berechtigungen'
import type { Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean }

const DEBOUNCE_MS = 250
const START_STAFFEL = '1 10 50 100 500'
const text = (e: unknown) => (e instanceof Error ? e.message : String(e))

const schemaWert = (s: SchemaAuswahl) => `${s.kennung}|${s.schemaVersion}`
const ART_TEXT: Readonly<Record<Einmalkostenart, string>> = { Programmierung: 'Programmierung', Vorrichtung: 'Vorrichtung', Werkzeug: 'Werkzeug', Erstmuster: 'Erstmuster', Sonstiges: 'Sonstiges' }
const VERRECHNUNG_TEXT: Readonly<Record<Verrechnung, string>> = { Separat: 'separat ausweisen', Umlegen: 'umlegen', Amortisation: 'amortisieren' }
const BASEN: readonly Abrechnungsbasis[] = ['JeStueck', 'JeKg', 'JeM2', 'Pauschal']
const peText = (pe: number) => (pe === 1 ? 'Stück' : `${formatNumber(pe, 0)} Stk`)

/**
 * Kalkulation anlegen (KA01, leer oder mit Vorlage) und bearbeiten (KA02): Kopf, Arbeitsgänge mit
 * Arbeitsplatz und Stammsatz, Fremdleistungen, Zuschläge; Schema und Staffel rechnen live.
 * Strg+S sichert, F3 führt zur Liste (KA03), F6 öffnet die Detailkalkulation des Arbeitsgangs mit dem Fokus.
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
  const [loeschenFragen, setLoeschenFragen] = useState(false)
  /** Detailkalkulation: Zeile (key) im Dialog, zuletzt fokussierte Zeile für F6, Stammlisten (einmal geladen). */
  const [detailZeile, setDetailZeile] = useState<number | null>(null)
  const [fokusZeile, setFokusZeile] = useState<number | null>(null)
  const [detailStamm, setDetailStamm] = useState<DetailStamm | null>(null)
  /** Verrechnung je Einmalkostenart und Preiseinheiten vom Server; bis dahin die gleichen Vorgaben im Browser. */
  const [verrechnung, setVerrechnung] = useState<Readonly<Record<Einmalkostenart, Verrechnung>>>(STANDARD_VERRECHNUNG)
  /** Schemata zur Wahl (aktive und die Version der gesicherten Kalkulation). */
  const [schemata, setSchemata] = useState<SchemaAuswahl[]>([])
  /** Schema ungerundet anzeigen (Rechenweg prüfen). */
  const [genau, setGenau] = useState(false)
  /** Nummer der angezeigten gesicherten Kalkulation; null erzwingt das (Neu-)Laden. */
  const [geladen, setGeladen] = useState<number | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  // Wechsel der Adresse (Zustand beim Rendern anpassen statt setState im Effect).
  const [adresse, setAdresse] = useState({ nummer, vorlage })
  if (adresse.nummer !== nummer || adresse.vorlage !== vorlage) {
    setAdresse({ nummer, vorlage })
    setLoeschenFragen(false)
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
  const stichtag = gespeichert?.erstelltAm.slice(0, 10)
  useEffect(() => {
    const ctrl = new AbortController()
    getKalkulationsArbeitsplaetze(ctrl.signal, stichtag).then(setAuswahl, (e: unknown) => {
      if (!ctrl.signal.aborted) setMeldung({ tone: 'warning', title: 'Arbeitsplätze nicht geladen.', text: `${text(e)} Sätze von Hand eintragen.` })
    })
    return () => ctrl.abort()
  }, [stichtag])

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
        setMeldung({ tone: 'negative', title: 'Kalkulation nicht geladen.', text: text(e) })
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
          if (!ctrl.signal.aborted) setRechenfehler(text(e))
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
      setFeldfehler(fehler)
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return
    }
    setSichert(true)
    try {
      const neu = gespeichert ? await updateKalkulation(gespeichert.id, gespeichert.version, auftrag) : await createKalkulation(auftrag)
      setGespeichert(neu)
      setGeladen(neu.nummer)
      laden(formularAusAuftrag(neu.auftrag))
      setFeldfehler({})
      setMeldung({ tone: 'positive', title: `Kalkulation ${neu.nummer} ${gespeichert ? 'gesichert' : 'angelegt'}.`, text: `Verkaufspreis ${formatCurrency(neu.ergebnis.preisJePreiseinheit)} je ${peText(neu.ergebnis.preiseinheit)} bei ${formatNumber(neu.auftrag.losgroesse, 0)} Stk, Positionswert ${formatCurrency(neu.ergebnis.positionswert)}.` })
      if (!gespeichert) onOpen({ page: 'kalkulation-bearbeiten', nummer: neu.nummer })
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Kalkulation wurde inzwischen geändert.', text: `Jemand anderes hat sie gesichert oder gelöscht. „Neu laden“ holt den aktuellen Stand; Ihre Eingaben hier gehen dabei verloren. (${e.message})`, neuLaden: true })
      } else {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: text(e) })
      }
    } finally {
      setSichert(false)
    }
  }, [form, gespeichert, laden, laedt, nurLesen, onOpen, sichert])

  const loeschen = async () => {
    if (!gespeichert) return
    try {
      await deleteKalkulation(gespeichert.id, gespeichert.version)
      freigeben()
      onOpen({ page: 'kalkulationen' })
    } catch (e) {
      setLoeschenFragen(false)
      setMeldung({ tone: 'negative', title: 'Nicht gelöscht.', text: text(e), neuLaden: e instanceof ApiError && e.status === 409 })
    }
  }

  const neuLaden = () => {
    setMeldung(null)
    setLaedt(true)
    setGeladen(null)
  }

  const oeffneDetail = async (key: number) => {
    try {
      if (!detailStamm) setDetailStamm(await getDetailStamm())
      setDetailZeile(key)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Detailkalkulation nicht verfügbar.', text: text(e) })
    }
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

  const setzeKopf = (feld: 'bezeichnung' | 'losgroesse' | 'mek' | 'materialHinweis' | 'fertiggewicht' | 'oberflaeche' | 'einstellteile' | 'ausschuss') => (e: { target: { value: string } }) =>
    setForm((f) => ({ ...f, [feld]: e.target.value }))
  const waehleSchema = (s: SchemaAuswahl) =>
    setForm((f) => ({ ...f, schema: { kennung: s.kennung, version: s.schemaVersion }, saetze: saetzeFuerSchema(f.saetze, s) }))
  const aendereAg = (key: number, aendern: (z: AgZeile) => AgZeile) =>
    setForm((f) => ({ ...f, arbeitsgaenge: f.arbeitsgaenge.map((z) => (z.key === key ? aendern(z) : z)) }))
  const aendereEk = (key: number, aendern: (z: EkZeile) => EkZeile) =>
    setForm((f) => ({ ...f, einmalkosten: f.einmalkosten.map((z) => (z.key === key ? aendern(z) : z)) }))
  const aendereFremd = (key: number, feld: keyof FremdFormular, wert: string) =>
    aendereAg(key, (x) => (x.fremd ? { ...x, fremd: { ...x.fremd, [feld]: wert } } : x))

  const hinweise = form.arbeitsgaenge.map((z) => agHinweis(z, stamm))
  const abweichend = form.arbeitsgaenge.filter((_, i) => hinweise[i]?.art === 'abweichung')
  const ungeteilt = form.arbeitsgaenge.filter((_, i) => hinweise[i]?.art === 'ungeteilt')
  const gesperrt = form.arbeitsgaenge.filter((_, i) => hinweise[i]?.art === 'gesperrt')

  // Losgröße: eigene Prüfung sofort, Meldung des Servers (z. B. „muss größer 0 sein“) am Feld.
  const losFehler = (form.losgroesse.trim() ? live.fehler.losgroesse : undefined) ?? (rechenfehler?.includes('Losgröße') ? rechenfehler : undefined) ?? feldfehler.losgroesse
  const sonstigerRechenfehler = rechenfehler && !rechenfehler.includes('Losgröße') ? rechenfehler : null
  const aktuell = nurLesen ? (gespeichert?.ergebnis ?? null) : live.auftrag && !rechenfehler ? ergebnis : null
  const pe = aktuell?.preiseinheit ?? form.preiseinheit
  const vkLabel = `Verkaufspreis je ${peText(pe)}`
  const altbestand = gespeichert?.regelwerk === 1 ? gespeichert.schnappschuss : null
  /** Eingefrorener Stand (Regelwerk 2): Schemaversion und Preis beim Sichern. */
  const stand = gespeichert?.regelwerk === 2 ? gespeichert.schnappschuss : null
  const standAbweichung = stand && aktuell && !nurLesen && (aktuell.preisJePreiseinheit !== stand.preisJePreiseinheit || aktuell.preiseinheit !== stand.preiseinheit)
    ? aktuell.preisJePreiseinheit - stand.preisJePreiseinheit
    : null
  const schema = schemaAusAuswahl(form.schema, schemata, !gespeichert)
  const gespeichertesSchema = gespeichert ? schemata.find((x) => gleicherBezug(gespeichert.auftrag.schema, x)) : undefined
  const neueresSchema = gleicherBezug(form.schema, gespeichertesSchema) ? nachfolger(gespeichertesSchema, schemata) : undefined
  const fremdSumme = aktuell?.arbeitsgaenge.reduce((n, a) => n + (a.fremdkosten ?? 0), 0)
  const spalten = details ? 9 : 5
  /** Detailspalte: beim Bearbeiten immer, nur lesend, wenn ein Arbeitsgang eine Detailkalkulation hat. */
  const mitDetail = !nurLesen || form.arbeitsgaenge.some((z) => z.detail)
  const zusatzspalten = (mitDetail ? 1 : 0) + (nurLesen ? 0 : 1)
  /** Erste offene Eingabe, solange das Formular nicht rechenbar ist (nach Bezeichnung und Losgröße). */
  const offen = !live.auftrag && form.bezeichnung.trim() && form.losgroesse.trim() ? (Object.values(live.fehler)[0] ?? null) : null
  const vorschlag = aktuell?.preiseinheitVorschlag != null && aktuell.preiseinheitVorschlag !== form.preiseinheit ? aktuell.preiseinheitVorschlag : null
  const titel = gespeichert ? `${gespeichert.nummer} ${gespeichert.auftrag.bezeichnung}` : form.bezeichnung.trim() || 'Kalkulation anlegen'

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {gespeichert ? <StatusBadge tone="information">In Kalkulation</StatusBadge> : <StatusBadge tone="neutral">Neu, nicht gesichert</StatusBadge>}
          </div>
          <p className="tw-objhead-sub">
            {gespeichert ? (nurLesen ? 'Kalkulation anzeigen' : 'Kalkulation bearbeiten') : 'Kalkulation anlegen'} <span className="tw-mono">{gespeichert ? 'KA02' : 'KA01'}</span>
            {gespeichert ? ` · Version ${gespeichert.version} · geändert ${formatDate(gespeichert.geaendertAm.slice(0, 10))}` : vorlage === 'beispiel' ? ' · Beispielteil als Vorlage' : null}
          </p>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || laedt} onClick={() => void sichern()}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {gespeichert && darfAnlegen ? (
              <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'kalkulation', vorlage: String(gespeichert.nummer) })}>
                Als Vorlage kopieren
              </button>
            ) : null}
            {gespeichert && darfLoeschen ? (
              <button type="button" className="tw-btn tw-btn-negative" disabled={sichert} onClick={() => setLoeschenFragen(true)}>
                Löschen
              </button>
            ) : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'kalkulationen' })}>
              Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span>
            </button>
          </div>
        </div>
        <div className="tw-objhead-figures" aria-busy={laedt}>
          <Figure label="Losgröße" value={aktuell ? formatNumber(aktuell.losgroesse, 0) : '–'} unit={aktuell ? 'Stk' : undefined} />
          {details ? <Figure label="Herstellkosten je Stück" value={aktuell?.herstellkostenJeStueck !== undefined ? formatNumber(aktuell.herstellkostenJeStueck) : '–'} unit={aktuell ? '€' : undefined} /> : null}
          <Figure label={vkLabel} value={aktuell ? formatNumber(aktuell.preisJePreiseinheit) : '–'} unit={aktuell ? '€' : undefined} emphasized />
          <Figure label="Positionswert" value={aktuell ? formatNumber(aktuell.positionswert) : '–'} unit={aktuell ? '€' : undefined} />
          {aktuell && aktuell.einmalkostenSeparat.length > 0 ? <Figure label="Einmalkosten separat" value={formatNumber(aktuell.einmalkostenSeparatSumme)} unit="€" /> : null}
        </div>
      </header>

      <div className="tw-objbody">
        <div className="tw-col-main">
          {loeschenFragen && gespeichert ? (
            <MessageStrip
              tone="warning"
              title={`Kalkulation ${gespeichert.nummer} löschen?`}
              actions={(
                <>
                  <button type="button" className="tw-btn tw-btn-negative" onClick={() => void loeschen()}>Endgültig löschen</button>
                  <button type="button" className="tw-btn" onClick={() => setLoeschenFragen(false)}>Abbrechen</button>
                </>
              )}
            >
              Das lässt sich nicht rückgängig machen.
            </MessageStrip>
          ) : null}
          {meldung ? (
            <MessageStrip
              tone={meldung.tone}
              title={meldung.title}
              onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={neuLaden}>Neu laden</button> : undefined}
            >
              {meldung.text}
            </MessageStrip>
          ) : null}
          {abweichend.length > 0 ? (
            <MessageStrip
              tone="warning"
              title="Stammsatz geändert."
              actions={(
                <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, arbeitsgaenge: f.arbeitsgaenge.map((z) => (agHinweis(z, stamm).art === 'abweichung' ? uebernimmStammsatz(z, stamm) : z)) }))}>
                  Stammsätze übernehmen
                </button>
              )}
            >
              {`Arbeitsgang ${abweichend.map((z) => z.nummer).join(', ')}: Die Sätze im Arbeitsplatzstamm haben sich seit dem Anlegen geändert.`}
            </MessageStrip>
          ) : null}
          {altbestand ? (
            <MessageStrip
              tone="information"
              title={`Gerechnet mit Regelwerk 1 (Stand ${formatDate(altbestand.zeitpunkt.slice(0, 10))}).`}
              actions={nurLesen ? undefined : <button type="button" className="tw-btn" disabled={sichert || laedt} onClick={() => void sichern()}>Neu rechnen und sichern</button>}
            >
              {`Gültiger Preis bis zum neuen Sichern: ${formatCurrency(altbestand.preisJePreiseinheit)} je Stück bei ${formatNumber(altbestand.losgroesse, 0)} Stk (Positionswert ${formatCurrency(altbestand.positionswert)}). `
                + (gespeichert && gespeichert.ergebnis.preiseinheit === altbestand.preiseinheit && gespeichert.ergebnis.preisJePreiseinheit === altbestand.preisJePreiseinheit
                  ? 'Der neue Rechenkern ergibt denselben Preis.'
                  : `Der neue Rechenkern ergibt ${gespeichert ? formatCurrency(gespeichert.ergebnis.preisJePreiseinheit) : '–'} je ${peText(gespeichert?.ergebnis.preiseinheit ?? 1)} (gerundet erst im Ergebnis statt je Zeile).`)}
            </MessageStrip>
          ) : null}
          {ungeteilt.length > 0 && details && !nurLesen ? (
            <MessageStrip
              tone="information"
              title="Satz ungeteilt aus dem Altbestand."
              actions={(
                <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, arbeitsgaenge: f.arbeitsgaenge.map((z) => (agHinweis(z, stamm).art === 'ungeteilt' ? uebernimmStammsatz(z, stamm) : z)) }))}>
                  Nach Stamm aufteilen
                </button>
              )}
            >
              {`Arbeitsgang ${ungeteilt.map((z) => z.nummer).join(', ')}: Der alte Gesamtsatz steht im Maschinensatz. „Nach Stamm aufteilen“ übernimmt Maschinen- und Lohnsatz aus dem Arbeitsplatz.`}
            </MessageStrip>
          ) : null}
          {gesperrt.length > 0 ? (
            <MessageStrip tone="warning" title="Arbeitsplatz gesperrt.">
              {`Arbeitsgang ${gesperrt.map((z) => `${z.nummer} (${z.arbeitsplatz})`).join(', ')}: Der Arbeitsplatz ist gesperrt. Die Kalkulation bleibt gültig; für neue Arbeitsgänge einen anderen wählen.`}
            </MessageStrip>
          ) : null}

          {nurLesen ? <MessageStrip tone="information" title="Nur Anzeige.">{details ? 'Für Änderungen fehlt die Berechtigung.' : 'Sätze, Zuschläge und Kosten sind ohne Berechtigung ausgeblendet; Änderungen sind nicht möglich.'}</MessageStrip> : null}
          <form className="tw-form" aria-label="Kalkulation" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
            <fieldset className="tw-fieldset-plain" disabled={nurLesen || laedt}>
            <Card title="Kopf" id="card-kopf">
              <div className="tw-form-grid">
                <Field id="ka-bezeichnung" label="Bezeichnung" required wide error={feldfehler.bezeichnung}>
                  <input id="ka-bezeichnung" className="tw-input" value={form.bezeichnung} autoComplete="off" maxLength={200} aria-required="true" placeholder="Teil, z. B. Halter 5 mm S355" onChange={setzeKopf('bezeichnung')} {...fieldAria('ka-bezeichnung', feldfehler.bezeichnung)} />
                </Field>
                <Field id="losgroesse" label="Losgröße" unit="Stk" number required error={losFehler}>
                  <input id="losgroesse" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={form.losgroesse} aria-required="true" onChange={setzeKopf('losgroesse')} {...fieldAria('losgroesse', losFehler)} />
                </Field>
                <Field
                  id="ka-preiseinheit"
                  label="Preiseinheit"
                  unit="Stk"
                  number
                  hint={vorschlag ? `Preis unter ${vorschlag === 100 ? '1 €' : '0,10 €'} je Stück: Preiseinheit ${formatNumber(vorschlag, 0)} empfohlen.` : 'Preis gilt je 1, 10, 100 oder 1.000 Stück.'}
                  extra={vorschlag && !nurLesen ? <button type="button" className="tw-link" onClick={() => setForm((f) => ({ ...f, preiseinheit: vorschlag }))}>{`Preiseinheit ${formatNumber(vorschlag, 0)} übernehmen`}</button> : null}
                >
                  <select id="ka-preiseinheit" className="tw-input tw-select tw-input-end" value={form.preiseinheit} onChange={(e) => setForm((f) => ({ ...f, preiseinheit: Number(e.target.value) }))} {...fieldAria('ka-preiseinheit', null, 'hint')}>
                    {PREISEINHEITEN.map((n) => <option key={n} value={n}>{formatNumber(n, 0)}</option>)}
                  </select>
                </Field>
                {details ? (
                  <Field id="ka-mek" label="Materialeinzelkosten je Stück" unit="€" number error={feldfehler.mek}>
                    <input id="ka-mek" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.mek} onChange={setzeKopf('mek')} {...fieldAria('ka-mek', feldfehler.mek)} />
                  </Field>
                ) : null}
                {/* Der Rechenweg nennt Preise: nur mit Recht auf die Kosten (der Server lässt ihn sonst weg). */}
                {details ? <Field id="ka-material" label="Material (Rechenweg)" hint="z. B. S355 5 mm, 0,82 kg inkl. Verschnitt">
                  <input id="ka-material" className="tw-input" autoComplete="off" maxLength={200} value={form.materialHinweis} onChange={setzeKopf('materialHinweis')} {...fieldAria('ka-material', null, 'hint')} />
                </Field> : null}
                <Field id="ka-fertiggewicht" label="Fertiggewicht je Stück" unit="kg" number hint="für Fremdleistung je kg" error={feldfehler.fertiggewicht}>
                  <input id="ka-fertiggewicht" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.fertiggewicht} onChange={setzeKopf('fertiggewicht')} {...fieldAria('ka-fertiggewicht', feldfehler.fertiggewicht, 'hint')} />
                </Field>
                <Field id="ka-oberflaeche" label="Oberfläche je Stück" unit="m²" number hint="für Fremdleistung je m²" error={feldfehler.oberflaeche}>
                  <input id="ka-oberflaeche" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.oberflaeche} onChange={setzeKopf('oberflaeche')} {...fieldAria('ka-oberflaeche', feldfehler.oberflaeche, 'hint')} />
                </Field>
                <Field id="ka-einstellteile" label="Einstellteile je Los" unit="Stk" number hint="zum Einfahren, nicht verkauft" error={feldfehler.einstellteile}>
                  <input id="ka-einstellteile" className="tw-input tw-input-end" inputMode="numeric" autoComplete="off" value={form.einstellteile} onChange={setzeKopf('einstellteile')} {...fieldAria('ka-einstellteile', feldfehler.einstellteile, 'hint')} />
                </Field>
                <Field id="ka-ausschuss" label="Ausschuss" unit="%" number hint="Mehrmenge, aufgerundet" error={feldfehler.ausschuss}>
                  <input id="ka-ausschuss" className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" value={form.ausschuss} onChange={setzeKopf('ausschuss')} {...fieldAria('ka-ausschuss', feldfehler.ausschuss, 'hint')} />
                </Field>
              </div>
              {aktuell && aktuell.mengen.fertigungsmenge !== aktuell.mengen.menge ? (
                <p className="tw-caption">{`Gefertigt werden ${formatNumber(aktuell.mengen.fertigungsmenge, 0)} Stk in ${formatNumber(aktuell.mengen.lose, 0)} Los${aktuell.mengen.lose === 1 ? '' : 'en'} für ${formatNumber(aktuell.mengen.menge, 0)} Stk.`}</p>
              ) : null}
            </Card>

            <Card title="Arbeitsgänge" id="card-ag">
              <datalist id="ka-arbeitsplaetze">
                {auswahl.map((a) => (
                  <option key={a.nummer} value={a.nummer}>{a.maschinenstundensatzEuro === undefined ? a.bezeichnung : `${a.bezeichnung} · Maschine ${formatNumber(a.maschinenstundensatzEuro)} €/h, Lohn ${formatNumber(a.lohnstundensatzEuro ?? 0)} €/h`}</option>
                ))}
              </datalist>
              <table className="tw-table tw-table-form" aria-labelledby="card-ag">
                <thead>
                  <tr>
                    <th scope="col" className="tw-col-key">AG</th>
                    <th scope="col">Arbeitsplatz</th>
                    <th scope="col">Arbeitsgang</th>
                    <th scope="col" className="tw-end">tr min</th>
                    <th scope="col" className="tw-end">te min</th>
                    {details ? <th scope="col" className="tw-end">Maschine €/h</th> : null}
                    {details ? <th scope="col" className="tw-end">Lohn €/h</th> : null}
                    {details ? <th scope="col" className="tw-end">Rüsten €</th> : null}
                    {details ? <th scope="col" className="tw-end">Laufen €</th> : null}
                    {mitDetail ? <th scope="col"><span className="tw-visually-hidden">Detailkalkulation</span></th> : null}
                    {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
                  </tr>
                </thead>
                <tbody>
                  {form.arbeitsgaenge.map((z, i) => {
                    const h = hinweise[i] ?? { art: 'keiner' as const }
                    const k = aktuell?.arbeitsgaenge[i]
                    const f = (feld: string) => (feldfehler[`ag-${z.key}-${feld}`] ? true : undefined)
                    const setze = (feld: 'nummer' | 'bezeichnung') => (e: { target: { value: string } }) => aendereAg(z.key, (x) => ({ ...x, [feld]: e.target.value }))
                    const zeit = (feld: 'tr' | 'te') => (e: { target: { value: string } }) => aendereAg(z.key, (x) => setzeZeit(x, feld, e.target.value))
                    const satz = (feld: SatzFeld) => (e: { target: { value: string } }) => aendereAg(z.key, (x) => setzeSatz(x, feld, e.target.value, stamm))
                    const entfernen = nurLesen ? null : (
                      <td>
                        <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Arbeitsgang ${z.nummer} entfernen`} onClick={() => setForm((x) => ({ ...x, arbeitsgaenge: x.arbeitsgaenge.filter((y) => y.key !== z.key) }))}>×</button>
                      </td>
                    )
                    const nummerZelle = (
                      <td>
                        <input className="tw-input-cell tw-input-key tw-mono" aria-label={`AG-Nummer Zeile ${i + 1}`} value={z.nummer} maxLength={20} aria-invalid={f('nummer')} onChange={setze('nummer')} />
                      </td>
                    )
                    const bezeichnungZelle = (
                      <td>
                        <input className="tw-input-cell" aria-label={`Bezeichnung ${z.nummer}`} title={z.bezeichnung || undefined} value={z.bezeichnung} maxLength={200} aria-invalid={f('bezeichnung')} onChange={setze('bezeichnung')} />
                      </td>
                    )
                    if (z.fremd) {
                      const fr = z.fremd
                      return (
                        <Fragment key={z.key}>
                          <tr onFocusCapture={() => setFokusZeile(z.key)} data-fremd="true">
                            {nummerZelle}
                            <td><StatusBadge tone="neutral">Fremd</StatusBadge></td>
                            {bezeichnungZelle}
                            <td colSpan={2}>
                              <select className="tw-input-cell" aria-label={`Abrechnung ${z.nummer}`} value={fr.basis} onChange={(e) => aendereFremd(z.key, 'basis', e.target.value)}>
                                {BASEN.map((b) => <option key={b} value={b}>{BASIS_TEXT[b]}</option>)}
                              </select>
                            </td>
                            {details ? <td>
                              <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Preis ${z.nummer} ${BASIS_TEXT[fr.basis]}`} title={`Preis ${BASIS_TEXT[fr.basis]}`} value={fr.preis} aria-invalid={f('preis')} onChange={(e) => aendereFremd(z.key, 'preis', e.target.value)} />
                              <p className="tw-caption">{`€ ${BASIS_TEXT[fr.basis]}`}</p>
                            </td> : null}
                            {details ? <td>
                              <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Mindestpreis ${z.nummer}`} title="Mindestpreis je Los" value={fr.mindest} aria-invalid={f('mindest')} onChange={(e) => aendereFremd(z.key, 'mindest', e.target.value)} />
                              <p className="tw-caption">Mindestpreis</p>
                            </td> : null}
                            {details ? <td className="tw-end" colSpan={2}>
                              {k?.fremdkosten === undefined ? '–' : formatCurrency(k.fremdkosten)}
                              {k?.mindestpreisGreift ? <p className="tw-caption">Mindestpreis greift</p> : null}
                            </td> : null}
                            {mitDetail ? <td /> : null}
                            {entfernen}
                          </tr>
                          <tr className="tw-row-sub">
                            <td />
                            <td colSpan={spalten - 1 + zusatzspalten}>
                              <div className="tw-subfields">
                                {details ? (
                                  <label className="tw-subfield">
                                    Transport
                                    <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Transport ${z.nummer}`} value={fr.transport} aria-invalid={f('transport')} onChange={(e) => aendereFremd(z.key, 'transport', e.target.value)} />
                                    € je Los
                                  </label>
                                ) : null}
                                <label className="tw-subfield">
                                  Lieferzeit
                                  <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="numeric" aria-label={`Lieferzeit ${z.nummer}`} value={fr.lieferzeit} aria-invalid={f('lieferzeit')} onChange={(e) => aendereFremd(z.key, 'lieferzeit', e.target.value)} />
                                  AT
                                </label>
                                <label className="tw-subfield">
                                  Lieferant
                                  <input className="tw-input-cell" aria-label={`Lieferant ${z.nummer}`} maxLength={200} value={fr.lieferant} onChange={(e) => aendereFremd(z.key, 'lieferant', e.target.value)} />
                                </label>
                                {details && k?.kostenweg ? <span className="tw-subfield">{k.kostenweg}</span> : null}
                              </div>
                            </td>
                          </tr>
                        </Fragment>
                      )
                    }
                    const energie = stamm[z.arbeitsplatz.trim()]?.energieGetrennt === true || (z.eb.trim() !== '' && z.eb.trim() !== '0') || (z.es.trim() !== '' && z.es.trim() !== '0')
                    return (
                      <Fragment key={z.key}>
                        <tr onFocusCapture={() => setFokusZeile(z.key)}>
                          {nummerZelle}
                          <td>
                            <input className="tw-input-cell tw-input-key tw-mono" list="ka-arbeitsplaetze" aria-label={`Arbeitsplatz ${z.nummer}`} placeholder="Suche" autoComplete="off" value={z.arbeitsplatz} maxLength={20} onChange={(e) => aendereAg(z.key, (x) => waehleArbeitsplatz(x, e.target.value, stamm))} />
                            {h.art === 'gesperrt' ? <p className="tw-caption tw-msg-error">gesperrt</p> : h.art === 'unbekannt' ? <p className="tw-caption tw-msg-error">nicht im Stamm</p> : null}
                          </td>
                          {bezeichnungZelle}
                          <td>
                            <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Rüstzeit ${z.nummer}`} value={z.tr} aria-invalid={f('tr')} onChange={zeit('tr')} />
                          </td>
                          <td>
                            <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Stückzeit ${z.nummer}`} value={z.te} aria-invalid={f('te')} onChange={zeit('te')} />
                            {z.detail ? <p className="tw-caption">{z.zeitenUebersteuert ? 'übersteuert' : 'aus Detail'}</p> : null}
                          </td>
                          {details ? <td>
                            <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Maschinensatz ${z.nummer}`} value={z.ms} aria-invalid={f('ms')} onChange={satz('ms')} />
                          </td> : null}
                          {details ? <td>
                            <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Lohnsatz ${z.nummer}`} value={z.ls} aria-invalid={f('ls')} onChange={satz('ls')} />
                          </td> : null}
                          {details ? <td className="tw-end">{k?.ruestkosten === undefined ? '–' : formatCurrency(k.ruestkosten)}</td> : null}
                          {details ? <td className="tw-end">{k?.laufkosten === undefined ? '–' : formatCurrency(k.laufkosten + (k.verbrauchskosten ?? 0))}</td> : null}
                          {mitDetail ? <td>
                            {nurLesen ? (z.detail ? (
                              // Kein <button>: das gesperrte Formular (fieldset disabled) würde ihn mitsperren.
                              <a role="button" tabIndex={0} className="tw-btn tw-btn-detail-on" title="Detailkalkulation anzeigen (F6)" onClick={() => void oeffneDetail(z.key)}
                                onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); void oeffneDetail(z.key) } }}>
                                Detail<span className="tw-visually-hidden">{` Arbeitsgang ${z.nummer}`}</span>
                              </a>
                            ) : null) : (
                              <button type="button" className={z.detail ? 'tw-btn tw-btn-detail-on' : 'tw-btn tw-btn-transparent'} title="Detailkalkulation (F6)" onClick={() => void oeffneDetail(z.key)}>
                                Detail<span className="tw-visually-hidden">{` Arbeitsgang ${z.nummer}`}</span>
                              </button>
                            )}
                          </td> : null}
                          {entfernen}
                        </tr>
                        {details ? (
                          <tr className="tw-row-sub">
                            <td />
                            <td colSpan={spalten - 1 + zusatzspalten}>
                              <div className="tw-subfields">
                                <label className="tw-subfield" title="Bedienanteil: 1 = eine Person je Maschine, 0,5 = eine Person für zwei">
                                  Bedienanteil
                                  <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Bedienanteil ${z.nummer}`} value={z.bed} aria-invalid={f('bed')} onChange={(e) => aendereAg(z.key, (x) => ({ ...x, bed: e.target.value }))} />
                                </label>
                                <label className="tw-subfield">
                                  Rüstlohn
                                  <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Rüstlohnsatz ${z.nummer}`} placeholder="wie Lohn" value={z.rl} aria-invalid={f('rl')} onChange={satz('rl')} />
                                  €/h
                                </label>
                                {energie ? (
                                  <>
                                    <label className="tw-subfield">
                                      Energie Betrieb
                                      <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Energie Betrieb ${z.nummer}`} value={z.eb} aria-invalid={f('eb')} onChange={satz('eb')} />
                                      €/h
                                    </label>
                                    <label className="tw-subfield">
                                      Bereitschaft
                                      <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Energie Bereitschaft ${z.nummer}`} value={z.es} aria-invalid={f('es')} onChange={satz('es')} />
                                      €/h
                                    </label>
                                  </>
                                ) : null}
                                <label className="tw-subfield">
                                  Verbrauch
                                  <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" aria-label={`Verbrauch je Stück ${z.nummer}`} value={z.verbrauch} aria-invalid={f('verbrauch')} onChange={(e) => aendereAg(z.key, (x) => ({ ...x, verbrauch: e.target.value }))} />
                                  € je Stk
                                </label>
                                <span className="tw-subfield">{`Laufsatz ${formatNumber(laufsatz(z))} €/h`}</span>
                                {h.art === 'uebersteuert' || h.art === 'abweichung' || h.art === 'ungeteilt' ? (
                                  <span className="tw-subfield">
                                    {h.art === 'uebersteuert' ? 'übersteuert' : h.art === 'ungeteilt' ? 'ungeteilt (Altbestand)' : 'Stamm geändert'}
                                    {`, Stamm Maschine ${formatNumber(h.stamm.ms)} / Lohn ${formatNumber(h.stamm.ls)} €/h`}
                                    {h.stamm.energieGetrennt ? `, Energie ${formatNumber(h.stamm.eb)} / ${formatNumber(h.stamm.es)} €/h` : ''}
                                    {nurLesen ? null : <button type="button" className="tw-link" aria-label={`Stammsätze ${z.nummer} übernehmen`} onClick={() => aendereAg(z.key, (x) => uebernimmStammsatz(x, stamm))}>übernehmen</button>}
                                  </span>
                                ) : null}
                              </div>
                            </td>
                          </tr>
                        ) : null}
                      </Fragment>
                    )
                  })}
                </tbody>
                {details ? (
                  <tfoot>
                    <tr>
                      <td colSpan={7}>{`Fertigungskosten${fremdSumme ? ' · Fremdleistungen' : ''}`}</td>
                      <td className="tw-end" colSpan={2}>
                        {aktuell?.fertigungskosten !== undefined ? formatCurrency(aktuell.fertigungskosten) : '–'}
                        {fremdSumme ? ` · ${formatCurrency(fremdSumme)}` : ''}
                      </td>
                      {mitDetail ? <td /> : null}
                      {nurLesen ? null : <td />}
                    </tr>
                  </tfoot>
                ) : null}
              </table>
              {nurLesen ? null : (
                <p className="tw-card-note tw-form-row">
                  <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, arbeitsgaenge: [...f.arbeitsgaenge, leereAgZeile(naechsteAgNummer(f.arbeitsgaenge))] }))}>
                    Arbeitsgang hinzufügen
                  </button>
                  <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, arbeitsgaenge: [...f.arbeitsgaenge, leererFremdarbeitsgang(naechsteAgNummer(f.arbeitsgaenge))] }))}>
                    Fremdarbeitsgang hinzufügen
                  </button>
                </p>
              )}
            </Card>

            <Card title="Einmalkosten" id="card-ek">
              <table className="tw-table tw-table-form" aria-labelledby="card-ek">
                <thead>
                  <tr>
                    <th scope="col">Art</th>
                    <th scope="col">Bezeichnung</th>
                    {details ? <th scope="col" className="tw-end">Betrag €</th> : null}
                    <th scope="col">Verrechnung</th>
                    <th scope="col">Menge / Los</th>
                    <th scope="col">Eigentum</th>
                    {nurLesen ? null : <th scope="col"><span className="tw-visually-hidden">Entfernen</span></th>}
                  </tr>
                </thead>
                <tbody>
                  {form.einmalkosten.map((z, i) => {
                    const f = (feld: string) => (feldfehler[`ek-${z.key}-${feld}`] ? true : undefined)
                    return (
                      <tr key={z.key}>
                        <td>
                          <select className="tw-input-cell" aria-label={`Art Einmalkosten Zeile ${i + 1}`} value={z.art} onChange={(e) => aendereEk(z.key, (x) => setzeEinmalkostenart(x, e.target.value as Einmalkostenart, verrechnung))}>
                            {EINMALKOSTENARTEN.map((a) => <option key={a} value={a}>{ART_TEXT[a]}</option>)}
                          </select>
                        </td>
                        <td>
                          <input className="tw-input-cell" aria-label={`Bezeichnung Einmalkosten Zeile ${i + 1}`} value={z.bezeichnung} maxLength={200} aria-invalid={f('bezeichnung')} onChange={(e) => aendereEk(z.key, (x) => ({ ...x, bezeichnung: e.target.value }))} />
                        </td>
                        {details ? <td>
                          <input className="tw-input-cell tw-input-short tw-input-end" inputMode="decimal" aria-label={`Betrag Einmalkosten Zeile ${i + 1}`} value={z.betrag} aria-invalid={f('betrag')} onChange={(e) => aendereEk(z.key, (x) => ({ ...x, betrag: e.target.value }))} />
                        </td> : null}
                        <td>
                          <select className="tw-input-cell" aria-label={`Verrechnung Einmalkosten Zeile ${i + 1}`} value={z.verrechnung} onChange={(e) => aendereEk(z.key, (x) => ({ ...x, verrechnung: e.target.value as Verrechnung }))}>
                            {(['Separat', 'Umlegen', 'Amortisation'] as const).map((v) => <option key={v} value={v}>{VERRECHNUNG_TEXT[v]}</option>)}
                          </select>
                        </td>
                        <td>
                          {z.verrechnung === 'Amortisation' ? (
                            <input className="tw-input-cell tw-input-short tw-input-end" inputMode="numeric" aria-label={`Amortisationsmenge Einmalkosten Zeile ${i + 1}`} placeholder="Stk" value={z.amortisation} aria-invalid={f('amortisation')} onChange={(e) => aendereEk(z.key, (x) => ({ ...x, amortisation: e.target.value }))} />
                          ) : z.verrechnung === 'Umlegen' ? (
                            <label className="tw-check">
                              <input type="checkbox" checked={z.jeLos} onChange={(e) => aendereEk(z.key, (x) => ({ ...x, jeLos: e.target.checked }))} />
                              je Los
                            </label>
                          ) : <span className="tw-muted">–</span>}
                        </td>
                        <td>
                          <select className="tw-input-cell" aria-label={`Eigentum Einmalkosten Zeile ${i + 1}`} value={z.eigentum} onChange={(e) => aendereEk(z.key, (x) => ({ ...x, eigentum: e.target.value as Eigentum }))}>
                            <option value="Eigen">eigen</option>
                            <option value="Kunde">Kunde</option>
                          </select>
                        </td>
                        {nurLesen ? null : <td>
                          <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Einmalkosten Zeile ${i + 1} entfernen`} onClick={() => setForm((x) => ({ ...x, einmalkosten: x.einmalkosten.filter((y) => y.key !== z.key) }))}>×</button>
                        </td>}
                      </tr>
                    )
                  })}
                  {form.einmalkosten.length === 0 ? (
                    <tr><td colSpan={7} className="tw-muted">Keine Einmalkosten.</td></tr>
                  ) : null}
                </tbody>
              </table>
              {aktuell && aktuell.einmalkostenSeparat.length > 0 ? (
                <table className="tw-table" aria-label="Einmalkosten separat ausgewiesen">
                  <caption className="tw-caption tw-caption-start tw-caption-inset">Separat ausgewiesen, nicht im Stückpreis</caption>
                  <thead>
                    <tr>
                      <th scope="col">Einmalkosten</th>
                      <th scope="col">Eigentum</th>
                      <th scope="col" className="tw-end">Angebotswert</th>
                    </tr>
                  </thead>
                  <tbody>
                    {aktuell.einmalkostenSeparat.map((e, i) => (
                      <tr key={`${e.bezeichnung}-${i}`}>
                        <td>{`${ART_TEXT[e.art]}: ${e.bezeichnung}`}{details && e.betragEuro !== undefined ? <span className="tw-caption">{` · ${formatCurrency(e.betragEuro)} + ${formatNumber(e.zuschlagProzent ?? 0, 1)} %`}</span> : null}</td>
                        <td>{e.eigentum === 'Kunde' ? 'Kunde' : 'eigen'}</td>
                        <td className="tw-end">{formatCurrency(e.angebotswert)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              ) : null}
              {nurLesen ? null : (
                <p className="tw-card-note">
                  <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, einmalkosten: [...f.einmalkosten, leereEkZeile('Werkzeug', verrechnung.Werkzeug)] }))}>
                    Einmalkosten hinzufügen
                  </button>
                </p>
              )}
            </Card>

            <Card title="Schema und Sätze" id="card-saetze">
              {neueresSchema && form.schema && !nurLesen && (darfZuschlaege || !gespeichert) ? (
                <MessageStrip
                  tone="information"
                  title={`Schema ${bezugText(form.schema)} ist abgelöst.`}
                  actions={<button type="button" className="tw-btn" onClick={() => waehleSchema(neueresSchema)}>{`Auf ${neueresSchema.kennung} ${neueresSchema.schemaVersion} umstellen`}</button>}
                >
                  {`Aktuell ist Version ${neueresSchema.schemaVersion}. Der gesicherte Preis bleibt, bis neu gesichert wird; umstellen rechnet mit der neuen Version und zeigt die Abweichung im Kalkulationsschema.`}
                </MessageStrip>
              ) : null}
              <div className="tw-form-grid">
                {nurLesen ? (
                  <Field id="ka-schema" label="Kalkulationsschema" wide>
                    <input id="ka-schema" className="tw-input" readOnly value={aktuell ? `${aktuell.schemaKennung}${aktuell.schemaBezeichnung ? ` – ${aktuell.schemaBezeichnung}` : ''}` : ''} />
                  </Field>
                ) : (
                  <Field
                    id="ka-schema"
                    label="Kalkulationsschema"
                    wide
                    hint={schema ? `${schema.bezeichnung}${schema.status === 'Abgeloest' ? ' · abgelöst' : ''}${darfZuschlaege ? '' : gespeichert ? ' · Schema und Zuschläge ändert der Kalkulator' : ' · Zuschläge ändert der Kalkulator'}` : null}
                    extra={darfSchemata ? <button type="button" className="tw-link" onClick={() => onOpen({ page: 'schemata' })}>Schemata anzeigen (KS03)</button> : null}
                  >
                    <select id="ka-schema" className="tw-input tw-select" disabled={!darfZuschlaege && gespeichert !== null} value={schema ? schemaWert(schema) : ''} onChange={(e) => { const s = schemata.find((x) => schemaWert(x) === e.target.value); if (s) waehleSchema(s) }} {...fieldAria('ka-schema', null, schema ? 'hint' : null)}>
                      {schemata.length === 0 ? <option value="">Vorgabeschema</option> : schemata.map((x) => (
                        <option key={schemaWert(x)} value={schemaWert(x)}>{`${x.kennung} ${x.schemaVersion}${x.vorgabe ? ' (Vorgabe)' : ''}${x.status === 'Abgeloest' ? ' (abgelöst)' : ''}`}</option>
                      ))}
                    </select>
                  </Field>
                )}
                {details && schema && !nurLesen ? schema.zeilen.filter(hatSatz).map((z) => {
                  const id = `ka-${satzSchluessel(z.nummer)}`
                  const vorgabe = schemasatz(z)
                  const eigen = form.saetze[z.nummer]
                  const einheit = z.typ === 'Festbetrag' ? '€' : '%'
                  const fehler = feldfehler[satzSchluessel(z.nummer)] ?? live.fehler[satzSchluessel(z.nummer)]
                  const hint = !z.uebersteuerbar ? 'im Schema fest' : eigen !== undefined ? `übersteuert; Schema ${feldwert(vorgabe)} ${einheit}` : 'aus dem Schema'
                  return (
                    <Field
                      key={z.nummer}
                      id={id}
                      label={`${z.nummer} ${z.bezeichnung}`}
                      unit={einheit}
                      number
                      hint={hint}
                      error={fehler}
                      extra={eigen !== undefined && darfZuschlaege ? <button type="button" className="tw-link" onClick={() => setForm((f) => ({ ...f, saetze: setzeSchemasatz(f.saetze, z, '') }))}>Schemasatz übernehmen</button> : null}
                    >
                      <input id={id} className="tw-input tw-input-end" inputMode="decimal" autoComplete="off" disabled={!z.uebersteuerbar || !darfZuschlaege} value={eigen ?? feldwert(vorgabe)} onChange={(e) => { const t = e.target.value; setForm((f) => ({ ...f, saetze: setzeSchemasatz(f.saetze, z, t) })) }} {...fieldAria(id, fehler, hint)} />
                    </Field>
                  )
                }) : null}
              </div>
            </Card>
            </fieldset>
          </form>
          {gespeichert ? <Aenderungen laden={ladeAenderungen} stand={`${gespeichert.id}-${gespeichert.version}`} /> : null}
        </div>

        <div className="tw-col-side">
          {details ? (
            <Card title="Kalkulationsschema" id="card-schema">
              {sonstigerRechenfehler ? <MessageStrip tone="negative" title="Nicht rechenbar.">{sonstigerRechenfehler}</MessageStrip> : null}
              {aktuell?.schema ? (
                <>
                  <div className="tw-form-row tw-caption-inset">
                    <span className="tw-caption">{`Je Staffelmenge ${formatNumber(aktuell.losgroesse, 0)} Stk und je ${peText(aktuell.preiseinheit)}; gerundet wird erst im Ergebnis.`}</span>
                    <label className="tw-check tw-caption">
                      <input type="checkbox" checked={genau} onChange={(e) => setGenau(e.target.checked)} />
                      genau (ungerundet)
                    </label>
                  </div>
                  <p className="tw-caption tw-caption-inset">{`Schema ${aktuell.schemaKennung}${aktuell.schemaBezeichnung ? ` · ${aktuell.schemaBezeichnung}` : ''}`}</p>
                  <CalcSchema rows={aktuell.schema} preiseinheit={aktuell.preiseinheit} genau={genau} />
                  <p className="tw-card-note tw-caption">
                    {`Belegwert ${formatCurrency(aktuell.preisJePreiseinheit)} je ${peText(aktuell.preiseinheit)} · Positionswert ${formatCurrency(aktuell.positionswert)}`}
                    {aktuell.rundungPreiseinheit !== 0 ? ` · Rundung durch Preiseinheit ${formatCurrency(aktuell.rundungPreiseinheit)}` : ''}
                  </p>
                  {stand ? (
                    <p className="tw-card-note tw-caption" aria-label="Gesicherter Stand">
                      {`Gesichert ${formatDate(stand.zeitpunkt.slice(0, 10))}${stand.benutzer ? ` von ${stand.benutzer}` : ''} mit Schema ${stand.schemaBezug ? bezugText(stand.schemaBezug) : '–'}: ${formatCurrency(stand.preisJePreiseinheit)} je ${peText(stand.preiseinheit)}; der Preis bleibt so, bis neu gesichert wird.`}
                      {standAbweichung !== null ? ` Jetzt gerechnet ${formatCurrency(aktuell.preisJePreiseinheit)} je ${peText(aktuell.preiseinheit)} (${standAbweichung >= 0 ? '+' : '−'}${formatCurrency(Math.abs(standAbweichung))}).` : ''}
                    </p>
                  ) : null}
                </>
              ) : <p className="tw-muted">{laedt ? 'Kalkulation wird geladen …' : offen ? `Noch nicht rechenbar: ${offen}` : 'Bezeichnung, Losgröße und Arbeitsgänge eintragen; das Schema rechnet mit.'}</p>}
              {aktuell && aktuell.hinweise.length > 0 ? (
                <ul className="tw-caption tw-caption-inset" aria-label="Hinweise zur Rechnung">
                  {aktuell.hinweise.map((t) => <li key={t}>{t}</li>)}
                </ul>
              ) : null}
            </Card>
          ) : null}
          {details && altbestand?.schema ? (
            <Card title="Stand von damals (Regelwerk 1)" id="card-altstand">
              <CalcSchema rows={altbestand.schema} caption="Kalkulationsschema Regelwerk 1" />
            </Card>
          ) : null}
          <Card title="Staffelpreise" id="card-staffel">
            <table className="tw-table" aria-labelledby="card-staffel">
              <thead>
                <tr>
                  <th scope="col" className="tw-end">Menge Stk</th>
                  {details ? <th scope="col" className="tw-end">HK je Stk</th> : null}
                  <th scope="col" className="tw-end">{`Preis je ${pe === 1 ? 'Stk' : `${formatNumber(pe, 0)} Stk`}`}</th>
                  <th scope="col" className="tw-end">Positionswert</th>
                </tr>
              </thead>
              <tbody>
                {aktuell ? staffel?.filter((s) => staffelLose.includes(s.losgroesse)).map((s) => {
                  const aktiv = aktuell.losgroesse === s.losgroesse
                  return (
                    <tr key={s.losgroesse} className={aktiv ? 'tw-row-selected' : undefined} aria-current={aktiv ? 'true' : undefined}>
                      <td className="tw-end">{formatNumber(s.losgroesse, 0)}</td>
                      {details ? <td className="tw-end">{s.herstellkosten === undefined ? '–' : formatCurrency(s.herstellkosten / s.losgroesse)}</td> : null}
                      <td className="tw-end">{formatCurrency(s.preisJePreiseinheit)}</td>
                      <td className="tw-end">{formatCurrency(s.positionswert)}</td>
                    </tr>
                  )
                }) : null}
              </tbody>
            </table>
            <div className="tw-card-note">
              <Field id="ka-staffel" label="Staffelmengen" unit="Stk" hint="mit Leerzeichen getrennt, z. B. 50 200 500; Losgröße = Menge">
                <input id="ka-staffel" className="tw-input" autoComplete="off" value={staffelText} onChange={(e) => setStaffelText(e.target.value)} {...fieldAria('ka-staffel', null, 'hint')} />
              </Field>
            </div>
          </Card>
        </div>
      </div>
      {detailZeile !== null && detailStamm ? (() => {
        const z = form.arbeitsgaenge.find((x) => x.key === detailZeile)
        return z ? (
          <DetailDialog
            ag={`${z.nummer}${z.bezeichnung.trim() ? ` ${z.bezeichnung.trim()}` : ''}`}
            arbeitsplatz={z.arbeitsplatz.trim() || null}
            detail={z.detail}
            stamm={detailStamm}
            nurLesen={nurLesen}
            onAbbrechen={() => setDetailZeile(null)}
            onUebernehmen={(detail, ergebnis) => {
              aendereAg(z.key, (x) => uebernimmDetail(x, detail, ergebnis))
              setDetailZeile(null)
              setMeldung({ tone: 'positive', title: 'Detail übernommen.', text: `Arbeitsgang ${z.nummer}: tr ${formatNumber(ergebnis.trMin)} min, te ${formatNumber(ergebnis.teMin)} min. Zum Speichern sichern (Strg+S).` })
            }}
          />
        ) : null
      })() : null}
    </div>
  )
}
