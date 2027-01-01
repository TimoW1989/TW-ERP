import { useCallback, useEffect, useEffectEvent, useMemo, useRef, useState, type ReactNode } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { KalkulationAnbieten } from '../components/angebot/KalkulationAnbieten'
import { CalcSchema } from '../components/CalcSchema'
import { Card } from '../components/Card'
import { DetailDialog } from '../components/DetailDialog'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Arbeitsgaenge, Arbeitsgangmeldungen } from '../components/kalkulation/Arbeitsgaenge'
import { Einmalkostenkarte } from '../components/kalkulation/Einmalkostenkarte'
import { Ergebniskennzahlen, peText, Schemaergebnis, Staffelband, Staffelergebnis } from '../components/kalkulation/Ergebnis'
import { Fremdabweichungen, Oberflaechenhinweis } from '../components/kalkulation/Fremdmeldungen'
import { Kalkulationskopf, type Kopffehler } from '../components/kalkulation/Kalkulationskopf'
import { Bausteindialog } from '../components/kalkulation/Bausteindialog'
import { Materialkarte } from '../components/kalkulation/Materialkarte'
import { Schemasaetze } from '../components/kalkulation/Schemasaetze'
import { Teilekarte, Verwendungskarte } from '../components/kalkulation/Teilekarte'
import { Aehnlichliste, Folgenwahl } from '../components/kalkulation/Vorlagenwahl'
import { Versionskarte } from '../components/kalkulation/Versionskarte'
import { Wiederholteilkarte } from '../components/kalkulation/Wiederholteilkarte'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Verschnittebene } from '../components/verschnitt/Verschnittebene'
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
import { zeitenText } from '../lib/anfragen'
import { createFolge, folgeAusZeilen, folgeZu, getAehnliche, getFolgen, getKopie, verfahrenText, zeilenAusFolge, zeilenAusKopie, type Aehnlichteil, type Arbeitsgangfolge } from '../lib/arbeitsgangfolgen'
import { formatTag, isoDate } from '../lib/datum'
import { indexbezug, kalkulationsbezug } from '../lib/dokumente'
import { positionsfragen } from '../lib/objektfragen'
import { feldwert, formatCurrency, formatNumber } from '../lib/format'
import { useFremdhilfe } from '../lib/fremdhilfe'
import {
  behalteSchluessel,
  fuegeAgEin,
  istLeereZeile,
  leererFremdarbeitsgang,
  leereUtZeile,
  zaehleZeiten,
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
  teilfehler,
  uebernimmTeil,
  STANDARD_VERRECHNUNG,
  stammAus,
  uebernimmBaustein,
  uebernimmDetail,
  uebernimmStammsatz,
  type AgZeile,
  type Feldfehler,
  type KalkulationsFormular,
  type UtZeile,
} from '../lib/kalkulationFormular'
import {
  findTeil,
  freigabehinweise,
  freigabetext,
  freigabewarnungen,
  getFreigabevorschau,
  gewichtsabweichung,
  getMaterialauswahl,
  getWiederholteil,
  gibFrei,
  neueVersion,
  VERSIONSSTATUS,
  VERSIONSTON,
  verwirf,
  vorschauHindernisse,
  type Freigabezeile,
  type Materialauswahl,
  type Teilauswahl,
  type Wiederholteil,
} from '../lib/kalkulationsteil'
import { getKostenbausteine, holeUngesicherte, mitHeutigenTeilen, OBERFLAECHE, type Kostenbausteininfo } from '../lib/unterteile'
import { ausArtikel, ausWerkstoff, detailvorgabe, fertigmasse, istFlach, ohneAltenPlan, planformular, plattenartikel, rohteilAusDetail, rohteilWeichtAb, uebernimmPlan, uebernimmRohteil, type MatZeile } from '../lib/materialFormular'
import { useMaterialpreise } from '../lib/materialpreise'
import type { Planaufruf } from '../lib/planaufruf'
import type { Planuebernahme } from '../lib/verschnitt'
import { Kalkulationskunde } from '../components/partner/Kalkulationskunde'
import { useDarf } from '../lib/berechtigungen'
import type { Nachkalkulationsvergleich } from '../lib/anfragen'
import { Nachkalkulationskarte } from '../components/kalkulation/Nachkalkulationskarte'
import { Rueckfragenkarte } from '../components/Rueckfragenkarte'
import { setzeKalkulationskunde } from '../lib/ueberfuehrung'
import { protokollnamen } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { mitFehlerfokus } from '../lib/fokus'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { feldInZeile, fokussiere } from '../lib/tabellentasten'
import { meldeNachWechsel } from '../lib/seitenmeldung'

/** `vorher`: Arbeitsgänge und Material vor einer Übernahme, zum Zurücknehmen. */
interface Meldung { tone: Tone; title: string; text: string; /** Einzelne Punkte zum Prüfen unter dem Text. */ punkte?: readonly string[]; neuLaden?: boolean; vorher?: Pick<KalkulationsFormular, 'arbeitsgaenge' | 'material'> }

/** Position einer Anfrage, zu der hier kalkuliert wird (AnfragepositionPage). Neue Kalkulationen beginnen mit ihren Angaben und Mengen. */
export interface Positionsbezug {
  id: string
  /** Nummer der Anfrage und der Position, z. B. 1000001 und 10. */
  anfrage: number
  position: number
  teil: { artikel: string; index: string; kunde: string; zeichnungsnummer: string }
  bezeichnung: string
  staffelmengen: number[]
  hauptmenge: number
  preiseinheit: number
  schema: { kennung: string; version: number } | null
  /** Laut Anfrage; danach richten sich Arbeitsgangfolge und Fremdleistung. */
  verfahren: string
  oberflaeche: string | null
  /** Der Vertrieb hat Angaben geändert: alt gegen neu, sonst null. */
  vergleich: Nachkalkulationsvergleich | null
  /** Neue Angaben in eine neue Fassung bzw. in die Version in Arbeit. */
  onNeueAngaben: (v: Nachkalkulationsvergleich) => Promise<GespeicherteKalkulation>
  /** Warum hier nichts geändert werden kann, z. B. bearbeitet ein Kollege die Position. */
  gesperrt: string | null
  /** Kopfzeile mit Stand der Position und Weg zur nächsten. */
  leiste: ReactNode
  /** Nach jedem Sichern, Freigeben oder einer neuen Version: Der Stand der Position hat sich geändert. */
  onGesichert: () => void
  /** Strg+Enter: gesichert und fertig, weiter zur nächsten offenen Position. */
  onFertig: () => void
}

const DEBOUNCE_MS = 250
/** Nach der letzten Taste so lange warten, bis die Nummer im Stamm gesucht wird. */
const SUCHE_MS = 150

/**
 * Kalkulation anlegen (KA01, leer, zu einem Artikel oder mit Vorlage) und bearbeiten (KA02): Teil mit Index, Material, Arbeitsgänge mit
 * Arbeitsplatz und Stammsatz, Fremdleistungen, Zuschläge; Schema und Staffel rechnen live. Freigegebene Versionen sind nur lesbar; eine
 * Änderung beginnt mit „Neue Version“.
 * Strg+S sichert, F3 führt zur Liste (KA03), F7 übernimmt die gewählte Arbeitsgangfolge, F6 öffnet die Detailkalkulation des Arbeitsgangs mit dem Fokus; Tasten der Tabelle siehe
 * Arbeitsgaenge. Die Seite hält Laden, Rechnen und Sichern, die Karten (components/kalkulation) nur Anzeige und Eingabe.
 */
export function KalkulationPage({ nummer, version, vorlage, artikel, position, absender, onOpen }: { nummer: number | null; version?: number; vorlage?: string; artikel?: string; position?: Positionsbezug; absender?: string; onOpen: (r: Route, angelegt?: boolean) => void }) {
  const darf = useDarf()
  // Ohne details.sehen fehlen Sätze, Zuschläge und Kosten im JSON; ohne Schreibrecht ist das Formular nur lesbar.
  const details = darf('kalkulation.details.sehen')
  const darfAendern = darf(nummer !== null ? 'kalkulation.kalkulation.aendern' : 'kalkulation.kalkulation.anlegen')
  const darfFreigeben = darf('kalkulation.kalkulation.freigeben')
  const darfAnlegen = darf('kalkulation.kalkulation.anlegen')
  const darfLoeschen = darf('kalkulation.kalkulation.loeschen')
  const darfSchemata = darf('kalkulation.schema.sehen')
  const darfFolgen = darf('kalkulation.arbeitsgangfolge.aendern')
  /** Zuschläge, Gewinn und Schemawechsel; ohne das Recht weist der Server Änderungen daran mit 403 ab. */
  const darfZuschlaege = darf('kalkulation.zuschlaege.aendern')
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<KalkulationsFormular>(leeresKalkulationsFormular)
  const [gespeichert, setGespeichert] = useState<GespeicherteKalkulation | null>(null)
  const status = gespeichert?.fassung.status ?? 'InArbeit'
  /** Kein Recht zum Ändern oder eine freigegebene, abgelöste oder verworfene Version. */
  const nurLesen = !darfAendern || status !== 'InArbeit' || (position?.gesperrt ?? null) !== null
  const freigeben = useUngesichert(geaendert && !nurLesen)
  const [auswahl, setAuswahl] = useState<ArbeitsplatzAuswahl[]>([])
  const [feldfehler, setFeldfehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [ergebnis, setErgebnis] = useState<Kalkulation | null>(null)
  const [rechenfehler, setRechenfehler] = useState<string | null>(null)
  /** Nur Anzeige: andere Mengen ansehen, ohne sie zu sichern; null = die gesicherte Staffel. */
  const [ansichtText, setAnsichtText] = useState<string | null>(null)
  const [ansichtFehler, setAnsichtFehler] = useState<string | null>(null)
  const [staffel, setStaffel] = useState<Staffelpreis[] | null>(null)
  const [sichert, setSichert] = useState(false)
  /** Zahl der Dokumente für den Sprung im Kopf; null, solange unbekannt oder ohne Recht. */
  const [dokumente, setDokumente] = useState<number | null>(null)
  /** Detailkalkulation: Zeile (key) im Dialog, zuletzt fokussierte Zeile für F6, Technologien (einmal geladen). */
  const [detailZeile, setDetailZeile] = useState<number | null>(null)
  const [fokusZeile, setFokusZeile] = useState<number | null>(null)
  const [technologien, setTechnologien] = useState<Technologiebeschreibung[] | null>(null)
  /** Kostenbausteine und der gerade offene Dialog. */
  const [bausteine, setBausteine] = useState<Kostenbausteininfo[]>([])
  const [bausteinDialog, setBausteinDialog] = useState<{ key: number; typ: string } | null>(null)
  /** Verrechnung je Einmalkostenart und Preiseinheiten vom Server; bis dahin die gleichen Vorgaben im Browser. */
  const [verrechnung, setVerrechnung] = useState<Readonly<Record<Einmalkostenart, Verrechnung>>>(STANDARD_VERRECHNUNG)
  /** Schemata zur Wahl (aktive und die Version der gesicherten Kalkulation). */
  const [schemata, setSchemata] = useState<SchemaAuswahl[]>([])
  /** Artikel aus dem Stamm zur eingegebenen Nummer, Auswahl für Material, Vorschlag aus der letzten Kalkulation des Teils. */
  const [teil, setTeil] = useState<Teilauswahl | null>(null)
  const [material, setMaterial] = useState<Materialauswahl | null>(null)
  const [wiederholteil, setWiederholteil] = useState<Wiederholteil | null>(null)
  /** Teil, für das der Vorschlag schon entschieden ist (übernommen oder „Neu kalkulieren“). */
  const [entschieden, setEntschieden] = useState<string | null>(null)
  /** Angezeigte gesicherte Version „12/“ bzw. „12/1“; null erzwingt das (Neu-)Laden. */
  const [geladen, setGeladen] = useState<string | null>(null)
  const [laedt, setLaedt] = useState(nummer !== null || vorlage !== undefined)

  // Wechsel der Adresse (Zustand beim Rendern anpassen statt setState im Effect).
  const ziel = nummer === null ? null : `${nummer}/${version ?? ''}`
  const [adresse, setAdresse] = useState({ ziel, vorlage, artikel })
  if (adresse.ziel !== ziel || adresse.vorlage !== vorlage || adresse.artikel !== artikel) {
    setAdresse({ ziel, vorlage, artikel })
    setAnsichtText(null)
    if (ziel === null && vorlage === undefined) {
      setGespeichert(null)
      setGeladen(null)
      laden(leeresKalkulationsFormular())
      setFeldfehler({})
      setTeil(null)
      setEntschieden(null)
      setLaedt(false)
    } else if (ziel === null || ziel !== geladen) {
      setLaedt(true)
    }
  }

  const stamm = useMemo(() => stammAus(auswahl, gespeichert?.abgleich), [auswahl, gespeichert])

  // Preise aus KA12, Arbeitsgangfolgen und Ähnlichteile: Vorschläge, damit niemand Bekanntes noch einmal eingibt.
  const { hilfe: fremdhilfe, ergaenzePreise } = useFremdhilfe(!nurLesen && darf('kalkulation.fremdleistung.sehen'), form, setForm)
  const [folgen, setFolgen] = useState<Arbeitsgangfolge[]>([])
  /** Von Hand gewählte Folge; null = die zum Verfahren des Teils. */
  const [folgenwahl, setFolgenwahl] = useState<string | null>(null)
  const [aehnliche, setAehnliche] = useState<Aehnlichteil[]>([])
  /** Auf- oder zugeklappt von Hand; null = offen, solange es noch keinen Arbeitsgang gibt. */
  const [aehnlichOffen, setAehnlichOffen] = useState<boolean | null>(null)
  useEffect(() => {
    if (nurLesen) return
    const ctrl = new AbortController()
    getFolgen(ctrl.signal).then((l) => setFolgen(l.folgen), () => undefined)
    return () => ctrl.abort()
  }, [nurLesen])

  // Vorlage mit abgelöstem oder unbekanntem Schema: die neue Kalkulation nimmt die aktive Version bzw. die Vorgabe.
  const schemaNeu = !gespeichert && form.schema ? schemaAusAuswahl(form.schema, schemata, true) : undefined
  if (schemaNeu && form.schema && !gleicherBezug(form.schema, schemaNeu)) {
    vorbelegen((f) => ({ ...f, schema: { kennung: schemaNeu.kennung, version: schemaNeu.schemaVersion }, saetze: saetzeFuerSchema(f.saetze, schemaNeu) }))
  }

  // Auswahl der Arbeitsplätze (aktiv, mit Sätzen); Energie zum Stichtag = Anlagedatum der Kalkulation. Ohne Datenbank leer.
  // Derselbe Tag, nach dem der Server die Energiepreise rechnet (KalkulationEndpunkte.Stichtag).
  const stichtag = gespeichert ? isoDate(new Date(gespeichert.erstelltAm)) : undefined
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

  useEffect(() => {
    if (nurLesen || !details) return
    const ctrl = new AbortController()
    getKostenbausteine(ctrl.signal).then(setBausteine, () => undefined)
    return () => ctrl.abort()
  }, [nurLesen, details])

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
    if (ziel !== null && ziel === geladen) return
    const ctrl = new AbortController()
    const quelle = nummer !== null
      ? findKalkulation(nummer, ctrl.signal, version)
      : vorlage === 'beispiel'
        ? getBeispielauftrag(ctrl.signal).then((auftrag) => ({ auftrag }))
        : findKalkulation(Number(vorlage), ctrl.signal).then((k) => k && mitHeutigenTeilen(k, ctrl.signal))
    Promise.all([quelle, nummer === null ? getKalkulationsArbeitsplaetze(ctrl.signal).catch(() => []) : Promise.resolve([])]).then(
      ([k, aktiv]) => {
        setLaedt(false)
        setFeldfehler({})
        if (!k) {
          setMeldung({ tone: 'negative', title: `Kalkulation ${ziel?.replace(/\/$/, '') ?? vorlage} gibt es nicht.`, text: 'Nummer prüfen oder in der Liste suchen (KA03).' })
          return
        }
        if (nummer !== null && 'id' in k) {
          setGespeichert(k)
          setGeladen(ziel)
          laden(formularAusAuftrag(k.auftrag))
          return
        }
        // Vorlage: neue Kalkulation; nicht übersteuerte Sätze kommen beim Sichern ohnehin aus dem aktuellen Stamm.
        const neu = formularAusAuftrag(k.auftrag)
        const aktuell = stammAus(aktiv)
        setGespeichert(null)
        // Ohne Recht auf Zuschläge gelten die Sätze des Schemas; die Meldung unten nennt es (nichts entfällt still).
        setTeil(null)
        setEntschieden(neu.teil.artikel || null)
        const ohneSaetze = !darfZuschlaege && Object.keys(neu.saetze).length > 0
        laden({
          ...neu,
          saetze: ohneSaetze ? {} : neu.saetze,
          bezeichnung: vorlage === 'beispiel' ? neu.bezeichnung : `${neu.bezeichnung} (Kopie)`,
          arbeitsgaenge: neu.arbeitsgaenge.map((z) => (z.uebersteuert ? z : uebernimmStammsatz(z, aktuell))),
        })
        if (vorlage !== 'beispiel') setMeldung({ tone: 'information', title: `Vorlage Kalkulation ${vorlage}.`, text: `Werte sind übernommen; Bezeichnung anpassen und sichern.${ohneSaetze ? ` Die übersteuerten Zuschläge (Zeile ${Object.keys(neu.saetze).join(', ')}) sind nicht übernommen, dafür fehlt das Recht; es gelten die Sätze des Schemas.` : ''}${'neueTeile' in k && k.neueTeile.length > 0 ? ` Teile auf heutigem Stand: ${k.neueTeile.join(', ')}.` : ''}` })
      },
      (e: unknown) => {
        if (ctrl.signal.aborted) return
        setLaedt(false)
        setMeldung({ tone: 'negative', title: 'Kalkulation nicht geladen.', text: fehlertext(e) })
      },
    )
    return () => ctrl.abort()
  }, [nummer, version, ziel, vorlage, geladen, laden, darfZuschlaege])

  // Auswahl für Materialpositionen (Werkstoffe, Formen); ohne Modul Material leer.
  useEffect(() => {
    const ctrl = new AbortController()
    getMaterialauswahl(ctrl.signal).then(setMaterial, () => undefined)
    return () => ctrl.abort()
  }, [])
  const formen = material?.formen

  // Artikel zur Nummer: was der Stamm weiß, füllt das Formular nur nach einer Eingabe des Benutzers (nicht beim Laden).
  const teilnummer = form.teil.ohneArtikel ? '' : form.teil.artikel.trim()
  const eingegeben = useRef<string | null>(null)
  const vorher = useRef<Teilauswahl | null>(null)
  const onArtikel = useCallback((text: string) => {
    eingegeben.current = text.trim()
    setForm((f) => ({ ...f, teil: { ...f.teil, artikel: text, ...(text.trim() === f.teil.artikel.trim() ? {} : { index: '' }) } }))
  }, [setForm])
  useEffect(() => {
    if (!teilnummer) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      findTeil(teilnummer, ctrl.signal).then((a) => {
        if (ctrl.signal.aborted) return
        setTeil(a)
        if (!a) return
        // Aus dem Artikel geöffnet ist das Übernommene keine Eingabe des Benutzers.
        if (eingegeben.current === teilnummer) (artikel === teilnummer || vorgabe.current?.teil.artikel === teilnummer ? vorbelegen : setForm)((f) => (f.teil.artikel.trim() === a.nummer ? uebernimmTeil(f, a, vorher.current) : f))
        vorher.current = a
      }, () => undefined)
    }, SUCHE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [teilnummer, artikel, setForm, vorbelegen])
  const bekanntesTeil = teil?.nummer === teilnummer ? teil : null
  const verfahren = position?.verfahren ?? bekanntesTeil?.verfahren ?? null
  const folge = folgenwahl === null ? folgeZu(folgen, verfahren) : (folgen.find((f) => f.id === folgenwahl) ?? null)
  const aehnlichFuer = !nurLesen && darfAnlegen && bekanntesTeil ? teilnummer : null
  const aehnlichWerkstoff = form.material.find((z) => z.werkstoff)?.werkstoff ?? null
  const positionsId = position?.id
  useEffect(() => {
    if (!aehnlichFuer) return
    const ctrl = new AbortController()
    getAehnliche({ artikel: aehnlichFuer, werkstoff: aehnlichWerkstoff, anfrageposition: positionsId, kalkulation: nummer }, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setAehnliche(l) }, () => undefined)
    return () => ctrl.abort()
  }, [aehnlichFuer, aehnlichWerkstoff, positionsId, nummer])
  // KA01 mit Artikel („Kalkulieren“ am Artikel, Transaktionscode): wie eine Eingabe.
  useEffect(() => {
    if (!artikel) return
    eingegeben.current = artikel
    vorbelegen((f) => ({ ...f, teil: { ...f.teil, artikel } }))
  }, [artikel, vorbelegen])

  // Position einer Anfrage: Teil, Mengen und Schema stehen dort schon; was der Artikel weiß, kommt über denselben Weg dazu.
  const vorgabe = useRef(position)
  useEffect(() => {
    const p = vorgabe.current
    if (!p || nummer !== null) return
    eingegeben.current = p.teil.artikel
    vorbelegen((f) => ({
      ...f, teil: { ...f.teil, ...p.teil }, bezeichnung: p.bezeichnung, losgroesse: String(p.hauptmenge), staffel: p.staffelmengen.join(' '), preiseinheit: p.preiseinheit, schema: p.schema ?? f.schema,
    }))
  }, [nummer, vorbelegen])

  // Neues Formular zu einem schon kalkulierten Teil: letzte Kalkulation anbieten.
  const vorschlagFuer = nummer === null && bekanntesTeil && bekanntesTeil.kalkulationen > 0 && form.teil.index && entschieden !== teilnummer ? teilnummer : null
  const vorschlagIndex = form.teil.index
  useEffect(() => {
    if (!vorschlagFuer) return
    const ctrl = new AbortController()
    getWiederholteil(vorschlagFuer, vorschlagIndex, ctrl.signal).then((w) => { if (!ctrl.signal.aborted) setWiederholteil(w) }, () => undefined)
    return () => ctrl.abort()
  }, [vorschlagFuer, vorschlagIndex])
  const uebernimmWiederholteil = (w: Wiederholteil) => {
    // Teil und Index dieser Anfrage bleiben; alles andere kommt aus der alten Kalkulation mit heutigen Sätzen und Preisen.
    // Zu einer Anfrageposition bleiben auch die angefragten Mengen.
    setForm((f) => ({ ...formularAusAuftrag(w.auftrag), teil: f.teil, ...(position ? { losgroesse: f.losgroesse, staffel: f.staffel, preiseinheit: f.preiseinheit } : {}) }))
    setEntschieden(teilnummer)
    setMeldung({ tone: 'positive', title: `Kalkulation ${w.nummer}/${w.versionsnummer} übernommen.`, text: w.abweichungen.length > 0 ? 'Sätze und Materialpreise sind auf dem heutigen Stand; die Hinweise prüfen und sichern.' : 'Nichts hat sich geändert; prüfen und sichern.' })
  }

  const aendereMaterial = useCallback((f: (zeilen: MatZeile[]) => MatZeile[]) => setForm((x) => ({ ...x, material: ohneAltenPlan(x.material, f(x.material)) })), [setForm])
  // Freigegebene Versionen fragen nicht: Sie behalten ihren Preis.
  const materialpreise = useMaterialpreise(form.material, formen, details && status === 'InArbeit', aendereMaterial)
  const aendereTeile = useCallback((f: (zeilen: UtZeile[]) => UtZeile[]) => setForm((x) => ({ ...x, unterteile: f(x.unterteile) })), [setForm])
  const materialsuche = useRef<AbortController | null>(null)
  /** Artikel oder Werkstoff einer Materialposition: Werkstoffe kennt die Seite, Artikel sucht sie am Server. */
  const onMaterial = (key: number, text: string) => {
    const nr = text.trim()
    materialsuche.current?.abort()
    const w = material?.werkstoffe.find((x) => x.nummer.toLowerCase() === nr.toLowerCase())
    aendereMaterial((alle) => alle.map((z) => (z.key !== key ? z : w ? ausWerkstoff(z, w) : { ...z, material: text, quelle: null, werkstoff: '' })))
    if (w || nr.length < 3) return
    const ctrl = new AbortController()
    materialsuche.current = ctrl
    window.setTimeout(() => {
      if (ctrl.signal.aborted) return
      findTeil(nr, ctrl.signal).then((t) => {
        if (t && !ctrl.signal.aborted) aendereMaterial((alle) => alle.map((z) => (z.key === key && z.material.trim() === nr ? ausArtikel(z, t, material?.formen ?? []) : z)))
      }, () => undefined)
    }, SUCHE_MS)
  }

  /** Offener Verschnittplan zu einer Materialzeile (null = neue Zeile). */
  const [plan, setPlan] = useState<{ aufruf: Planaufruf; key: number | null } | null>(null)

  // Live rechnen: Schema und Staffel über die Berechnungs-Endpunkte (ohne zu sichern).
  const live = useMemo(() => formularZuAuftrag(form, formen), [form, formen])
  const staffelLose = useMemo(() => {
    const haupt = parseStaffel(form.losgroesse).slice(0, 1)
    return ansichtText !== null ? parseStaffel(ansichtText) : [...new Set([...parseStaffel(form.staffel), ...haupt])].sort((a, b) => a - b)
  }, [form.staffel, form.losgroesse, ansichtText])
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

  // Nur lesen: die gesicherte Staffel steht im Schnappschuss; andere Mengen rechnet der Server (Sätze fehlen im Browser).
  const gespeichertId = gespeichert?.id
  const gesicherteStaffel = gespeichert?.schnappschuss?.staffel
  const ausSchnappschuss = nurLesen && !!gesicherteStaffel && staffelLose.every((m) => gesicherteStaffel.some((s) => s.losgroesse === m))
  useEffect(() => {
    if (!nurLesen || !gespeichertId || staffelLose.length === 0 || ausSchnappschuss) return
    const ctrl = new AbortController()
    const timer = window.setTimeout(() => {
      getKalkulationStaffel(gespeichertId, staffelLose, ctrl.signal).then(setStaffel, (e: unknown) => { if (!ctrl.signal.aborted) setAnsichtFehler(fehlertext(e)) })
    }, DEBOUNCE_MS)
    return () => {
      window.clearTimeout(timer)
      ctrl.abort()
    }
  }, [nurLesen, gespeichertId, staffelLose, ausSchnappschuss])
  const ladeAenderungen = useCallback((signal: AbortSignal) => getKalkulationAenderungen(gespeichertId ?? '', signal), [gespeichertId])

  const sichern = useCallback(async (): Promise<GespeicherteKalkulation | null> => {
    if (sichert || laedt || nurLesen) return null
    const { auftrag, fehler: offen } = formularZuAuftrag(form, formen)
    const fehler = { ...teilfehler(form.teil), ...offen }
    if (!auftrag || Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: Object.values(fehler).join(' ') })
      return null
    }
    setSichert(true)
    try {
      const neu = gespeichert ? await updateKalkulation(gespeichert.id, gespeichert.version, auftrag) : await createKalkulation(auftrag, position?.id)
      // Der Beleg ist gesichert; scheitert die Zuordnung des Kunden, bleibt es beim Namen und er steht in BP09.
      await setzeKalkulationskunde(neu.nummer, form.teil.partner).catch(() => undefined)
      setGespeichert(neu)
      setGeladen(`${neu.nummer}/`)
      // Das Teil ist gesichert, keine neue Eingabe mehr: Sonst übernähme der Adresswechsel den Stamm ein zweites Mal („nicht gesichert“).
      eingegeben.current = null
      laden(behalteSchluessel(formularAusAuftrag(neu.auftrag), form))
      setFeldfehler({})
      setMeldung({ tone: 'positive', title: `Kalkulation ${neu.nummer} ${gespeichert ? 'gesichert' : 'angelegt'}.`, text: `Verkaufspreis ${formatCurrency(neu.ergebnis.preisJePreiseinheit)} je ${peText(neu.ergebnis.preiseinheit)} bei ${formatNumber(neu.auftrag.losgroesse, 0)} Stk, Positionswert ${formatCurrency(neu.ergebnis.positionswert)}.` })
      if (position) position.onGesichert()
      else if (!gespeichert || version !== undefined) onOpen({ page: 'kalkulation-bearbeiten', nummer: neu.nummer }, true)
      return neu
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.fields.unterteile) {
        // Ein eben gewähltes Teil hat sich inzwischen geändert: neuen Stand zeigen, gesichert wird erst mit dem nächsten Strg+S.
        const teile = await holeUngesicherte(form.unterteile, gespeichert?.auftrag.unterteile ?? []).catch(() => null)
        if (teile) setForm((f) => ({ ...f, unterteile: f.unterteile.map((z) => teile.find((t) => t.key === z.key) ?? z) }))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Ein Teil hat sich geändert.', text: teile ? 'Sein neuer Stand ist übernommen; den Preis prüfen und noch einmal sichern.' : e.message })
      } else if (e instanceof ApiError && e.status === 409) {
        setMeldung({ tone: 'negative', title: 'Nicht gesichert: Kalkulation wurde inzwischen geändert.', text: `Jemand anderes hat sie gesichert oder gelöscht. „Neu laden“ holt den aktuellen Stand; Ihre Eingaben hier gehen dabei verloren. (${e.message})`, neuLaden: true })
      } else {
        const felder = e instanceof ApiError ? e.fields : {}
        if (Object.keys(felder).length > 0) mitFehlerfokus(() => setFeldfehler({ ...felder, ...(felder.staffelmengen ? { staffel: felder.staffelmengen } : {}) }))
        setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
      }
      return null
    } finally {
      setSichert(false)
    }
  }, [form, formen, gespeichert, laden, laedt, nurLesen, onOpen, position, setForm, sichert, version])

  /** Neuer Stand derselben oder einer neuen Version nach freigeben, verwerfen, neue Version. */
  const zeige = (neu: GespeicherteKalkulation, titel: string, text: string) => {
    setGespeichert(neu)
    setGeladen(`${neu.nummer}/`)
    laden(formularAusAuftrag(neu.auftrag))
    setFeldfehler({})
    setAnsichtText(null)
    setMeldung({ tone: 'positive', title: titel, text })
    if (position) position.onGesichert()
    else if (version !== undefined) onOpen({ page: 'kalkulation-bearbeiten', nummer: neu.nummer })
  }
  const versionsaktion = async (was: string, aktion: () => Promise<void>) => {
    setSichert(true)
    try {
      await aktion()
    } catch (e) {
      setMeldung({ tone: 'negative', title: `Nicht ${was}.`, text: fehlertext(e), neuLaden: e instanceof ApiError && e.status === 409 })
    } finally {
      setSichert(false)
    }
  }
  /** `frisch`: eben übernommene Fassung, die der Zustand dieses Durchlaufs noch nicht kennt. */
  const gebeFrei = async (frisch?: GespeicherteKalkulation) => {
    if (!gespeichert) return
    // Ungesicherte Eingaben gehören zum freigegebenen Stand: erst sichern, dann mit dem gesicherten Preis fragen.
    const stand = frisch ?? (geaendert ? await sichern() : gespeichert)
    if (!stand) return
    // Fehlt nur die Freigabe von Teilen, zeigt die Vorschau, was zusammen freigegeben würde.
    const felder = Object.keys(stand.fassung.freigabehindernisse)
    let teile: Freigabezeile[] | undefined
    let hindernisse = Object.values(stand.fassung.freigabehindernisse)
    if (felder.length === 1 && felder[0] === 'unterteile') {
      setSichert(true)
      try {
        const v = await getFreigabevorschau(stand.id)
        if (v.teile.length > 0) { teile = v.teile; hindernisse = vorschauHindernisse(v) }
      } catch (e) {
        setMeldung({ tone: 'negative', title: 'Nicht freigegeben.', text: fehlertext(e) })
        return
      } finally {
        setSichert(false)
      }
    }
    if (hindernisse.length > 0) {
      setMeldung({ tone: 'negative', title: 'Noch nicht freigebbar.', text: hindernisse.join(' ') })
      return
    }
    const kennung = `${stand.nummer}/${stand.fassung.versionsnummer}`
    const andere = stand.fassung.versionen.find((v) => v.status === 'Freigegeben')
    const zeiten = zeitenText(zaehleZeiten(formularAusAuftrag(stand.auftrag).arbeitsgaenge))
    const warnungen = freigabewarnungen(stand.fassung.freigabewarnungen, teile)
    const ungeprueft = freigabehinweise(stand.fassung.freigabehinweise, teile)
    const zuordnen = darf('material.artikel.aendern') ? ungeprueft.find((h) => h.artikel !== null)?.artikel ?? null : null
    const frage = {
      titel: teile ? `Kalkulation ${kennung} und ${teile.length === 1 ? '1 Teil' : `${teile.length} Teile`} freigeben?` : `Kalkulation ${kennung} freigeben?`,
      liste: teile ? { titel: 'Diese Teile werden mit freigegeben:', zeilen: teile.map(freigabetext) } : undefined,
      warnung: warnungen.length + ungeprueft.length > 0 ? { titel: warnungen.length > 0 ? 'Vor der Freigabe prüfen.' : 'Werkstoff nicht geprüft.', zeilen: [...warnungen, ...ungeprueft.map((h) => h.text)] } : undefined,
      link: zuordnen === null ? undefined : { text: `Werkstoff am Artikel ${zuordnen} zuordnen`, href: hrefFor({ page: 'artikel', nummer: zuordnen }) },
      text: `${formatCurrency(stand.ergebnis.preisJePreiseinheit)} je ${peText(stand.ergebnis.preiseinheit)} bei ${formatNumber(stand.auftrag.losgroesse, 0)} Stk${zeiten ? `, ${zeiten}` : ''}. Danach ist die Version unveränderlich und der Vertrieb wird benachrichtigt.${andere ? ` Version ${andere.versionsnummer} gilt dann als abgelöst.` : ''}`,
      aktion: warnungen.length > 0 ? 'Trotzdem freigeben' : ungeprueft.length > 0 ? 'Material stimmt, freigeben' : teile ? 'Alle freigeben' : 'Freigeben',
      ton: warnungen.length > 0 ? 'negativ' : 'normal',
    } as const
    // Mit Warnung nur mit Grund; er steht im Änderungsprotokoll.
    const grund = warnungen.length > 0 ? await frageText({ ...frage, feld: 'Grund', hinweis: 'z. B. „Werkstoff mit dem Kunden abgestimmt“', maxLength: 200 }) : (await bestaetige(frage)) ? '' : null
    if (grund === null) return
    await versionsaktion('freigegeben', async () => zeige(await gibFrei(stand.id, stand.version, teile, grund, ungeprueft.length > 0), `Kalkulation ${kennung}${teile ? ` und ${teile.length === 1 ? '1 Teil' : `${teile.length} Teile`}` : ''} freigegeben.`, 'Änderungen gehen ab jetzt über eine neue Version.'))
  }
  /** Neue Angaben des Vertriebs übernehmen; passt sonst alles, folgt gleich die Rückfrage zur Freigabe. */
  const uebernimmAngaben = async (v: Nachkalkulationsvergleich, freigeben: boolean) => {
    if (!position) return
    let neu: GespeicherteKalkulation | undefined
    await versionsaktion('übernommen', async () => {
      neu = await position.onNeueAngaben(v)
      zeige(neu, `Version ${neu.nummer}/${neu.fassung.versionsnummer} rechnet mit den neuen Angaben.`, v.pruefen.length > 0 ? 'Bitte die genannten Punkte prüfen, dann freigeben.' : 'Sie ist in Arbeit, bis sie freigegeben wird.')
    })
    if (neu && freigeben) await gebeFrei(neu)
  }
  const legeVersionAn = async () => {
    if (!gespeichert) return
    const grund = await frageText({ titel: `Neue Version von Kalkulation ${gespeichert.nummer}`, text: `Alle Eingaben von Version ${gespeichert.fassung.versionsnummer} werden übernommen.`, aktion: 'Neue Version', ton: 'normal', feld: 'Änderungsgrund', hinweis: 'z. B. Menge, Index, Preisstand, Kundenwunsch', maxLength: 200 })
    if (grund === null) return
    await versionsaktion('angelegt', async () => {
      const neu = await neueVersion(gespeichert.id, gespeichert.version, grund)
      zeige(neu, `Version ${neu.nummer}/${neu.fassung.versionsnummer} angelegt.`, 'Sie ist in Arbeit; die bisherige bleibt mit ihrem Preis lesbar.')
    })
  }
  /** Bekanntes Teil: neue Version der vorhandenen Kalkulation statt einer zweiten Nummer. */
  const neueVersionAus = async (w: Wiederholteil) => {
    const index = form.teil.index
    await versionsaktion('angelegt', async () => {
      const neu = await neueVersion(w.id, 0, `${position ? 'Anfrage' : 'Neu kalkuliert'}, Index ${index}`, { index, heute: true, anfrageposition: position?.id })
      setEntschieden(teilnummer)
      eingegeben.current = null
      zeige(neu, `Version ${neu.nummer}/${neu.fassung.versionsnummer} angelegt.`, `Mit heutigen Sätzen und Materialpreisen für Index ${index}. ${w.abweichungen.length > 0 ? `Prüfen: ${w.abweichungen.join(' ')}` : 'Sonst hat sich nichts geändert.'}`)
      if (!position) onOpen({ page: 'kalkulation-bearbeiten', nummer: neu.nummer })
    })
  }
  /** Position fertig: sichern, wenn etwas offen ist, dann entscheidet die Anfrage, wohin es weitergeht. */
  const fertig = async () => {
    if (!position || sichert || laedt) return
    if (nurLesen || (gespeichert && !geaendert) || await sichern()) position.onFertig()
  }
  const verwerfeVersion = async () => {
    if (!gespeichert) return
    const kennung = `${gespeichert.nummer}/${gespeichert.fassung.versionsnummer}`
    const grund = await frageText({ titel: `Version ${kennung} verwerfen?`, text: 'Sie bleibt lesbar, lässt sich aber nicht mehr ändern oder freigeben.', aktion: 'Verwerfen', feld: 'Grund', maxLength: 200 })
    if (grund === null) return
    await versionsaktion('verworfen', async () => zeige(await verwirf(gespeichert.id, gespeichert.version, grund), `Version ${kennung} verworfen.`, grund))
  }

  const loeschen = async () => {
    if (!gespeichert || !(await bestaetige({ titel: `Kalkulation ${gespeichert.nummer} löschen?`, text: gespeichert.fassung.versionen.length > 1 ? `Gelöscht wird nur Version ${gespeichert.fassung.versionsnummer}. Das lässt sich nicht rückgängig machen.` : 'Das lässt sich nicht rückgängig machen.', aktion: 'Löschen' }))) return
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
    position?.onGesichert()
  }

  const oeffneDetail = async (key: number) => {
    try {
      if (!technologien) setTechnologien(await getDetailTechnologien())
      setDetailZeile(key)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Detailkalkulation nicht verfügbar.', text: fehlertext(e) })
    }
  }

  /** Umschalt+F8: zur Oberfläche in m²; im Kopf liegt sie unter „Weitere Angaben“. */
  const zurOberflaeche = () => {
    const feld = document.getElementById('ka-oberflaeche')
    const gruppe = feld?.closest('details')
    if (gruppe) gruppe.open = true
    fokussiere(feld)
  }

  /** Dialog schließen und in der Zeile weiterarbeiten: „platz“ (Arbeitsplatz eintragen) oder „tr“ (Zeiten von Hand). */
  const zurueckInZeile = (key: number, spalte: string) => {
    setDetailZeile(null)
    requestAnimationFrame(() => fokussiere(feldInZeile(document.body, String(key), spalte)))
  }

  // ---------- Arbeitsgänge übernehmen statt eingeben ----------

  /** Ersetzt die Arbeitsgänge (belegte nur nach Rückfrage); „Zurücknehmen“ stellt sie wieder her. */
  const ersetzeArbeitsgaenge = async (neu: AgZeile[], title: string, text: string, material?: MatZeile[], punkte?: string[]) => {
    const belegt = form.arbeitsgaenge.filter((z) => !istLeereZeile(z)).length
    if (belegt > 0 && !(await bestaetige({ titel: 'Arbeitsgänge ersetzen?', text: `${belegt === 1 ? 'Der vorhandene Arbeitsgang wird' : `Die ${belegt} vorhandenen Arbeitsgänge werden`} ersetzt; gesichert ist das erst mit Strg+S.`, aktion: 'Ersetzen', ton: 'normal' }))) return
    setForm((f) => ({ ...f, arbeitsgaenge: neu, ...(material ? { material } : {}) }))
    setFeldfehler({})
    setAehnlichOffen(false)
    setMeldung({ tone: punkte?.length ? 'warning' : 'positive', title, text, punkte: punkte?.length ? punkte : undefined, vorher: { arbeitsgaenge: form.arbeitsgaenge, material: form.material } })
    ergaenzePreise(neu)
    const erste = neu.find((z) => !z.fremd)
    if (erste) requestAnimationFrame(() => fokussiere(feldInZeile(document.body, String(erste.key), 'te')))
  }
  const uebernimmFolge = async () => {
    if (!folge || nurLesen || laedt) return
    await ersetzeArbeitsgaenge(zeilenAusFolge(folge, stamm), `„${folge.bezeichnung}“ übernommen.`, ['Die Zeiten sind Richtwerte und zählen als geschätzt; anpassen.', ...folge.hinweise].join(' '))
  }
  const kopiereAehnliches = async (t: Aehnlichteil) => {
    try {
      const k = await getKopie(t.id, { anfrageposition: position?.id, artikel: form.teil.artikel })
      // Material nur, wenn hier noch keines steht: Werkstoff und Maße des eigenen Teils haben Vorrang (Server), der Rest ist zu prüfen.
      const material = form.material.length === 0 && !form.mek.trim() ? formularAusAuftrag(k.auftrag).material : []
      await ersetzeArbeitsgaenge(zeilenAusKopie(k), `Arbeitsgänge von ${k.nummer}/${k.versionsnummer} ${k.bezeichnung} kopiert.`, ['Die Zeiten gelten für das andere Teil; anpassen.', ...k.abweichungen].join(' '), material.length > 0 ? material : undefined, material.length > 0 ? k.pruefen : undefined)
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Nicht kopiert.', text: fehlertext(e) })
    }
  }
  const legeFolgeAn = async () => {
    const { zeilen, fehler } = folgeAusZeilen(form.arbeitsgaenge)
    if (Object.keys(fehler).length > 0) {
      mitFehlerfokus(() => setFeldfehler(fehler))
      setMeldung({ tone: 'negative', title: 'Keine Folge angelegt.', text: Object.values(fehler).join(' ') })
      return
    }
    const name = await frageText({ titel: 'Arbeitsgangfolge anlegen', text: `${zeilen.length === 1 ? 'Ein Arbeitsgang' : `${zeilen.length} Arbeitsgänge`} mit Arbeitsplatz und Zeiten, ohne Sätze und Preise.${verfahren ? ` Vorgeschlagen wird sie für ${verfahrenText(verfahren)}.` : ''}`, aktion: 'Anlegen', ton: 'normal', feld: 'Bezeichnung', hinweis: 'z. B. Drehteil von der Stange', maxLength: 80 })
    if (name === null) return
    try {
      const neu = await createFolge({ bezeichnung: name, verfahren, zeilen })
      setFolgen((l) => [...l, neu].sort((a, b) => a.bezeichnung.localeCompare(b.bezeichnung, 'de')))
      setFolgenwahl(neu.id)
      setMeldung({ tone: 'positive', title: `Arbeitsgangfolge „${neu.bezeichnung}“ angelegt.`, text: 'Pflegen lässt sie sich in KA14.' })
    } catch (e) {
      setMeldung({ tone: 'negative', title: 'Keine Folge angelegt.', text: fehlertext(e) })
    }
  }
  /** Fremdarbeitsgang, dessen Preis noch geholt wird: Erst muss die Zeile im Formular stehen. */
  const neuesFremd = useRef<{ key: number; art: string } | null>(null)
  const fuegeFremdleistungHinzu = (art: string) => {
    const { neu } = fuegeAgEin(form.arbeitsgaenge, null, leererFremdarbeitsgang)
    // Die leere Startzeile bleibt für den ersten eigenen Arbeitsgang stehen; das Verzinken kommt ans Ende.
    const zeile = form.arbeitsgaenge.every(istLeereZeile) ? { ...neu, nummer: '0090' } : neu
    neuesFremd.current = { key: zeile.key, art }
    setForm((f) => ({ ...f, arbeitsgaenge: [...f.arbeitsgaenge, zeile] }))
  }
  useEffect(() => {
    const n = neuesFremd.current
    if (!n || !fremdhilfe || !form.arbeitsgaenge.some((z) => z.key === n.key)) return
    neuesFremd.current = null
    fremdhilfe.onArt(n.key, n.art)
    requestAnimationFrame(() => fokussiere(feldInZeile(document.body, String(n.key), 'preis')))
  }, [form.arbeitsgaenge, fremdhilfe])

  // Tastatur: Strg+S sichert, F3 zurück zur Liste, F6 Detail. Im Detaildialog gelten dessen Tasten.
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (detailZeile !== null || bausteinDialog !== null || plan !== null) return
    if (e.key === 'F8' && !nurLesen && !e.ctrlKey && !e.altKey && !e.metaKey && !document.querySelector('dialog[open]')) {
      e.preventDefault()
      if (e.shiftKey) zurOberflaeche()
      else document.getElementById('ka-oberflaeche-hinzu')?.click()
    } else if (e.key === 'F6') {
      e.preventDefault()
      // Nur lesen: das Detail öffnet lesend, wenn der Arbeitsgang eines hat.
      const zeilen = nurLesen ? form.arbeitsgaenge.filter((z) => z.detail) : form.arbeitsgaenge
      const key = zeilen.find((z) => z.key === fokusZeile)?.key ?? zeilen[0]?.key
      if (key !== undefined) void oeffneDetail(key)
    } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
      e.preventDefault()
      void sichern()
    } else if (e.key === 'F7' && !document.querySelector('dialog[open]')) {
      e.preventDefault()
      void uebernimmFolge()
    } else if (position && (e.ctrlKey || e.metaKey) && e.key === 'Enter' && !document.querySelector('dialog[open]')) {
      e.preventDefault()
      void fertig()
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
  /** Kostenbaustein mit anderer Fläche als im Kopf: gerechnet bleibt, was dasteht, bis er neu übernommen wird. */
  const andereFlaeche = form.arbeitsgaenge.filter((z) => z.baustein?.werte[OBERFLAECHE] != null && live.auftrag?.oberflaecheM2 != null && z.baustein.werte[OBERFLAECHE] !== live.auftrag.oberflaecheM2)
  const kopffehler: Kopffehler = {
    ...feldfehler,
    staffel: live.fehler.staffel ?? feldfehler.staffel,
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
  const gruppe = bekanntesTeil?.zerspanungsgruppe ?? gespeichert?.teilhinweis?.zerspanungsgruppe ?? material?.werkstoffe.find((w) => w.nummer === form.material[0]?.werkstoff)?.zerspanungsgruppe ?? null
  const rohteil = rohteilAusDetail(form.arbeitsgaenge)
  /** Teile je Los mit Einstellteilen und Ausschuss: dafür wird geplant. */
  const losmenge = aktuell ? Math.ceil(aktuell.mengen.fertigungsmenge / aktuell.mengen.lose) : null
  const planbar = (werkstoff: string | null | undefined) => darf('kalkulation.verschnitt.rechnen') && Boolean(material?.werkstoffe.some((w) => w.nummer === werkstoff && w.kunststoff))
  const findeRohmass = async (key: number | null) => {
    const z = form.material.find((m) => m.key === key) ?? null
    const werkstoff = z ? z.werkstoff : (bekanntesTeil?.werkstoff ?? '')
    // Eine schon gewählte Platte gibt Sorte und Farbe vor.
    const lager = z?.quelle === 'artikel' ? await findTeil(z.material.trim()).catch(() => null) : null
    const masse = fertigmasse(bekanntesTeil, form.bezeichnung)
    const stueck = losmenge ?? parseStaffel(form.losgroesse)[0] ?? null
    const mehr = aktuell && losmenge !== null && losmenge !== aktuell.mengen.fertigungslos
    setPlan({ key, aufruf: {
      herkunft: `Rohmaß für ${form.bezeichnung.trim() || 'das Fertigteil'}`, zurueck: 'Zurück zur Kalkulation',
      blaetter: [{ name: werkstoff, formular: planformular(z, werkstoff, masse, stueck, lager), hinweise: [
        masse ? 'Fertigmaße aus Artikel oder Bezeichnung übernommen; bitte mit der Zeichnung vergleichen.' : 'Fertigmaße laut Zeichnung eintragen; das Aufmaß kommt dazu.',
        ...(mehr ? [`Menge je Los: ${formatNumber(losmenge, 0)} Teile, ${formatNumber(aktuell.mengen.fertigungslos, 0)} und dazu Einstellteile und Ausschuss.`] : []),
      ] }],
    } })
  }
  const uebernimmRohmass = async (key: number | null, u: Planuebernahme) => {
    const alt = form.material.find((m) => m.key === key) ?? null
    const nr = plattenartikel(alt, u)
    const platte = nr === null ? null : await findTeil(nr)
    const vorher = { arbeitsgaenge: form.arbeitsgaenge, material: form.material }
    const neu = uebernimmPlan(form.material, key, u, { artikel: platte, werkstoff: material?.werkstoffe.find((w) => w.nummer === u.werkstoff) ?? null, formen: formen ?? [] })
    const zeile = neu.find((z) => z.plan === u.nachweis)
    setForm((f) => ({ ...f, material: neu }))
    setFeldfehler({})
    setPlan(null)
    const punkte = [
      ...(alt && alt.verschnitt.trim() && alt.verschnitt !== zeile?.verschnitt ? [`Verschnitt ${alt.verschnitt} % ist durch ${zeile?.verschnitt ?? ''} % ersetzt${zeile?.verschnitt === '0' ? ', weil der Preis je Zuschnitt ihn schon enthält' : ''}.`] : []),
      ...(platte === null && u.artikel.length > 1 ? ['Für dieses Format gibt es mehrere Platten: Artikel wählen, wenn der Preis von Sorte oder Farbe abhängt.'] : []),
      ...(zeile?.herkunft === 'Manuell' && zeile.preis.trim() ? ['Der Preis ist von Hand eingetragen und unverändert.'] : []),
    ]
    setMeldung({ tone: 'positive', title: 'Rohmaß aus dem Verschnittplan übernommen.', text: 'Material und Kosten rechnen damit; gesichert ist es erst mit Strg+S.', punkte: punkte.length > 0 ? punkte : undefined, vorher })
  }
  const hinweis = gespeichert?.teilhinweis
  const einsatzKg = aktuell && aktuell.material?.length ? aktuell.material.reduce((s, m) => s + (m.einsatzKg ?? 0), 0) / aktuell.losgroesse : null
  const gewichtHinweis = gewichtsabweichung(bekanntesTeil?.lautZeichnung?.gewichtKg, live.auftrag?.fertiggewichtKg ?? null, einsatzKg)
  const kennung = gespeichert ? `${gespeichert.nummer}/${gespeichert.fassung.versionsnummer}` : ''
  const fest = gespeichert && status !== 'InArbeit' ? gespeichert.fassung.versionen.find((v) => v.versionsnummer === gespeichert.fassung.versionsnummer) : undefined
  const inArbeit = gespeichert?.fassung.versionen.find((v) => v.status === 'InArbeit')
  const gezeigteStaffel = ausSchnappschuss ? gesicherteStaffel : staffel
  const gezeigt = aktuell ? (gezeigteStaffel ?? []).filter((s) => staffelLose.includes(s.losgroesse)) : []
  const ohneArbeitsgang = form.arbeitsgaenge.every(istLeereZeile)
  const gezeigteAehnliche = aehnlichFuer ? aehnliche : []
  const mitAehnlichen = gezeigteAehnliche.length > 0 && (aehnlichOffen ?? ohneArbeitsgang)
  const oberflaechentext = position?.oberflaeche ?? bekanntesTeil?.lautZeichnung?.oberflaeche ?? null
  const titel = gespeichert ? `${gespeichert.nummer} ${gespeichert.auftrag.bezeichnung}` : form.bezeichnung.trim() || 'Kalkulation anlegen'
  /** Sperre ohne Schreibrecht und beim Laden; Meldungen und ihre Knöpfe stehen außerhalb. */
  const sperre = { className: nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain', disabled: nurLesen || laedt }
  const namen = useMemo(() => protokollnamen(gespeichertesSchema), [gespeichertesSchema])

  return (
    <Verschnittebene aufruf={plan && { ...plan.aufruf, uebernehmen: (u) => uebernimmRohmass(plan.key, u) }} absender={absender} onZurueck={() => setPlan(null)}>
    <div className="tw-objpage tw-objpage-kalk">
      <header className="tw-objhead tw-objhead-fest">
        {position ? <div className="tw-objhead-leiste">{position.leiste}</div> : null}
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {gespeichert ? <StatusBadge tone={VERSIONSTON[status]}>{VERSIONSSTATUS[status]}</StatusBadge> : <StatusBadge tone="neutral">Neu, nicht gesichert</StatusBadge>}
            {gespeichert && geaendert && !nurLesen ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
            {gespeichert || vorlage === 'beispiel' ? (
              <span className="tw-objhead-sub tw-caption">{gespeichert ? `Version ${gespeichert.fassung.versionsnummer} · geändert ${formatTag(gespeichert.geaendertAm)}` : 'Beispielteil als Vorlage'}</span>
            ) : null}
          </div>
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {nurLesen ? null : (
              <button type="button" className="tw-btn tw-btn-emphasized" disabled={sichert || laedt} onClick={() => void sichern()}>
                Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span>
              </button>
            )}
            {position && darfAendern && position.gesperrt === null ? <button type="button" className="tw-btn" disabled={sichert || laedt} onClick={() => void fertig()}>Fertig, nächste <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button> : null}
            {gespeichert && status === 'InArbeit' && darfFreigeben && (!nurLesen || (position?.gesperrt ?? null) !== null) ? <button type="button" className="tw-btn" data-hauptaktion disabled={sichert || laedt} onClick={() => void gebeFrei()}>Freigeben</button> : null}
            {gespeichert && status !== 'InArbeit' && !inArbeit && darfAendern ? <button type="button" className={position?.vergleich?.offen ? 'tw-btn' : 'tw-btn tw-btn-emphasized'} disabled={sichert || laedt} onClick={() => void legeVersionAn()}>Neue Version</button> : null}
            {gespeichert && !position && status === 'Freigegeben' ? <KalkulationAnbieten nummer={gespeichert.nummer} gesperrt={sichert || laedt} onOpen={onOpen} onFehler={(text) => setMeldung({ tone: 'negative', title: 'Kein Angebot erstellt.', text })} /> : null}
            {gespeichert && dokumente !== null ? (
              <button type="button" className="tw-btn" onClick={() => document.getElementById('card-dokumente')?.closest('section')?.scrollIntoView({ block: 'center' })}>{`Dokumente (${dokumente})`}</button>
            ) : null}
            {gespeichert && darfAnlegen ? (
              <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'kalkulation', vorlage: String(gespeichert.nummer) })}>
                Als Vorlage kopieren
              </button>
            ) : null}
            {gespeichert && status === 'InArbeit' && darfFreigeben && gespeichert.fassung.versionen.length > 1 ? <button type="button" className="tw-btn" disabled={sichert} onClick={() => void verwerfeVersion()}>Verwerfen</button> : null}
            {gespeichert && darfLoeschen && (status === 'InArbeit' || status === 'Verworfen') ? (
              <button type="button" className="tw-btn tw-btn-negative" disabled={sichert} onClick={() => void loeschen()}>
                Löschen
              </button>
            ) : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen({ page: 'kalkulationen' })}>
              {position ? 'Zur Anfrage' : 'Zur Liste'} <span className="tw-btn-key" aria-hidden="true">F3</span>
            </button>
          </div>
        </div>
        {position ? <Staffelband staffel={gezeigt} ergebnis={aktuell} preiseinheit={pe} details={details} laedt={laedt} /> : <Ergebniskennzahlen ergebnis={aktuell} preiseinheit={pe} details={details} laedt={laedt} />}
        {/* Im feststehenden Kopf: wer unten in der Tabelle sichert, sieht Erfolg, Fehler und Konflikt trotzdem. */}
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip
              tone={meldung.tone}
              title={meldung.title}
              onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={neuLaden}>Neu laden</button>
                : meldung.vorher && !nurLesen ? <button type="button" className="tw-btn" onClick={() => { const v = meldung.vorher; if (v) setForm((f) => ({ ...f, ...v })); setMeldung(null) }}>Zurücknehmen</button> : undefined}
            >
              {meldung.text}
              {meldung.punkte ? <ul className="tw-meldung-punkte">{meldung.punkte.map((p) => <li key={p}>{p}</li>)}</ul> : null}
            </MessageStrip>
          </div>
        ) : null}
      </header>

      <div className={details ? 'tw-objbody tw-kalk-body' : 'tw-objbody tw-kalk-body tw-kalk-kurz'}>
        {/* Formular ohne eigene Box (display: contents): oben, unten und Ergebnis sind Felder desselben Rasters. */}
        <form className="tw-kalk-form" aria-label="Kalkulation" onSubmit={(e) => { e.preventDefault(); void sichern() }}>
          <div className="tw-col-main tw-kalk-oben">
            <Arbeitsgangmeldungen zeilen={form.arbeitsgaenge} aendern={aendereArbeitsgaenge} stamm={stamm} auswahl={auswahl} details={details} nurLesen={nurLesen} />
            {andereFlaeche.length > 0 ? (
              <MessageStrip tone="warning" title="Oberfläche geändert." actions={nurLesen ? undefined : <button type="button" className="tw-btn" onClick={() => { const z = andereFlaeche[0]; if (z?.baustein) setBausteinDialog({ key: z.key, typ: z.baustein.typ }) }}>Neu rechnen …</button>}>
                {`Arbeitsgang ${andereFlaeche.map((z) => `${z.nummer} rechnet mit ${feldwert(z.baustein?.werte[OBERFLAECHE] ?? 0)} m²`).join(', ')}, im Kopf stehen ${form.oberflaeche.trim()} m².`}
              </MessageStrip>
            ) : null}
            <Fremdabweichungen zeilen={form.arbeitsgaenge} abgleich={gespeichert?.fremdabgleich ?? []} aendern={aendereArbeitsgaenge} nurLesen={nurLesen} />
            {fremdhilfe && !nurLesen && teilnummer && oberflaechentext ? <Oberflaechenhinweis key={teilnummer} artikel={teilnummer} index={form.teil.index} oberflaeche={oberflaechentext} zeilen={form.arbeitsgaenge} onHinzufuegen={fuegeFremdleistungHinzu} /> : null}
            {position?.vergleich ? (
              <Nachkalkulationskarte vergleich={position.vergleich} sperre={position.gesperrt ?? (sichert || laedt ? 'Bitte warten.' : geaendert && !nurLesen ? 'Erst die eigenen Änderungen sichern (Strg+S).' : null)}
                darfFreigeben={darfFreigeben} onUebernehmen={(v, frei) => void uebernimmAngaben(v, frei)} />
            ) : null}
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
            {nummer === null && vorschlagFuer && wiederholteil?.auftrag.teil?.artikel === teilnummer ? (
              <Wiederholteilkarte teil={wiederholteil} onUebernehmen={() => uebernimmWiederholteil(wiederholteil)} onNeueVersion={() => void neueVersionAus(wiederholteil)} onVerwerfen={() => setEntschieden(teilnummer)} />
            ) : null}
            {hinweis?.neuererIndex && form.teil.index === gespeichert?.auftrag.teil?.index && status !== 'Abgeloest' && status !== 'Verworfen' ? (
              <MessageStrip tone="warning" title="Neuer Zeichnungsindex." actions={nurLesen ? undefined : <button type="button" className="tw-btn" onClick={() => setForm((f) => ({ ...f, teil: { ...f.teil, index: hinweis.neuererIndex ?? f.teil.index } }))}>{`Auf Index ${hinweis.neuererIndex} umstellen`}</button>}>
                {`Kalkuliert ist Index ${gespeichert?.auftrag.teil?.index}, am Artikel gibt es Index ${hinweis.neuererIndex}${hinweis.neuererIndexstatus === 'InArbeit' ? ' (in Arbeit)' : ''}. ${nurLesen ? 'Dafür eine neue Version anlegen.' : 'Zeichnung vergleichen und die Kalkulation anpassen.'}`}
              </MessageStrip>
            ) : null}
            {fest ? (
              <MessageStrip tone="information" title={`Version ${kennung} ist ${VERSIONSSTATUS[status].toLowerCase()}.`} actions={inArbeit ? <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'kalkulation-bearbeiten', nummer: gespeichert?.nummer ?? 0 })}>{`Version ${inArbeit.versionsnummer} öffnen`}</button> : undefined}>
                {`${fest.freigegebenAm ? `Freigegeben ${formatTag(fest.freigegebenAm)}${fest.freigegebenVon ? ` von ${fest.freigegebenVon}` : ''}. ` : ''}${fest.verwerfungsgrund ? `Grund: ${fest.verwerfungsgrund}. ` : ''}Sie ist unveränderlich${inArbeit ? `; Version ${inArbeit.versionsnummer} ist in Arbeit.` : '; Änderungen gehen über eine neue Version.'}`}
              </MessageStrip>
            ) : null}
            {nurLesen && !fest ? <MessageStrip tone="information" title="Nur Anzeige.">{position?.gesperrt ? position.gesperrt : details ? 'Für Änderungen fehlt die Berechtigung.' : 'Sätze, Zuschläge und Kosten sind ohne Berechtigung ausgeblendet; Änderungen sind nicht möglich.'}</MessageStrip> : null}
            {gewichtHinweis && !nurLesen ? <MessageStrip tone="warning" title="Gewicht prüfen.">{gewichtHinweis}</MessageStrip> : null}
            <fieldset {...sperre}>
              <Kalkulationskopf form={form} aendern={(teil) => setForm((f) => ({ ...f, ...teil }))} fehler={kopffehler} details={details} nurLesen={nurLesen} teilFest={position !== undefined} kompakt={position !== undefined} vorschlag={vorschlag} mengen={aktuell?.mengen} teil={bekanntesTeil} onArtikel={onArtikel} kunde={<Kalkulationskunde gespeichert={gespeichert} teil={form.teil} />} />
              <Materialkarte
                zeilen={form.material}
                aendern={aendereMaterial}
                onMaterial={onMaterial}
                auswahl={material}
                bedarf={aktuell?.material ?? []}
                rohteil={rohteil && rohteilWeichtAb(rohteil, form.material) ? rohteil : null}
                planbar={(z) => istFlach(z) && z.art === 'Zuschnitt' && planbar(z.werkstoff)}
                planbarNeu={planbar(bekanntesTeil?.werkstoff) && !form.material.some((z) => z.art === 'Zuschnitt')}
                onRohmass={(key) => void findeRohmass(key)}
                losmenge={losmenge}
                onRohteil={() => { if (rohteil) aendereMaterial((alle) => uebernimmRohteil(alle, rohteil)) }}
                feldfehler={feldfehler}
                details={details}
                nurLesen={nurLesen}
                preise={materialpreise}
                materialpreise={darf('preise.einsatz.sehen')}
                vorgabe={position ? { werkstoff: bekanntesTeil?.werkstoff ?? null, form: verfahren === 'drehteil' ? 'StangeRund' : verfahren === 'blechteil' ? 'Blech' : 'Platte' } : undefined}
                mitKaufteil={form.unterteile.length > 0}
                zusatz={form.unterteile.length === 0 ? <button id="ka-teil-hinzu" type="button" className={position ? 'tw-btn' : 'tw-btn tw-btn-transparent'} title="Baugruppe aus schon kalkulierten Teilen" onClick={() => aendereTeile((alle) => [...alle, leereUtZeile()])}>Teil hinzufügen</button> : undefined}
              />
              {form.unterteile.length > 0 ? (
                <Teilekarte
                  zeilen={form.unterteile}
                  aendern={aendereTeile}
                  kosten={aktuell?.unterteile ?? []}
                  baugruppe={gespeichert?.nummer ?? null}
                  gesichert={gespeichert?.auftrag.unterteile ?? []}
                  abgleich={gespeichert?.unterteilabgleich ?? []}
                  fertiggewicht={form.fertiggewicht}
                  onFertiggewicht={(kg) => setForm((f) => ({ ...f, fertiggewicht: kg }))}
                  feldfehler={feldfehler}
                  details={details}
                  nurLesen={nurLesen}
                  onLeer={() => requestAnimationFrame(() => document.getElementById('ka-teil-hinzu')?.focus())}
                />
              ) : null}
              <Arbeitsgaenge
                zeilen={form.arbeitsgaenge}
                aendern={aendereArbeitsgaenge}
                stamm={stamm}
                auswahl={auswahl}
                ergebnis={aktuell}
                feldfehler={feldfehler}
                details={details}
                nurLesen={nurLesen}
                tasten={!laedt && detailZeile === null && bausteinDialog === null && plan === null}
                onZeile={setFokusZeile}
                onDetail={(key) => void oeffneDetail(key)}
                fremdhilfe={fremdhilfe}
                bausteinhilfe={{ bausteine, onOeffnen: (key, typ) => setBausteinDialog({ key, typ }) }}
                verweise={[...(darf('kalkulation.fremdleistung.sehen') ? [{ page: 'fremdleistungen' as const, text: 'Preise Fremdleistungen' }] : []), { page: 'arbeitsgangfolgen' as const, text: 'Arbeitsgangfolgen' }]}
                actions={nurLesen ? undefined : (
                  <Folgenwahl folgen={folgen} wahl={folge?.id ?? ''} onWahl={setFolgenwahl} onUebernehmen={() => void uebernimmFolge()} onAnlegen={darfFolgen && !ohneArbeitsgang ? () => void legeFolgeAn() : undefined}
                    aehnliche={gezeigteAehnliche} offen={mitAehnlichen} onAehnliche={() => setAehnlichOffen(!mitAehnlichen)} />
                )}
                vorspann={mitAehnlichen && !nurLesen ? <Aehnlichliste teile={gezeigteAehnliche} sperre={sichert || laedt} onKopieren={(t) => void kopiereAehnliches(t)} /> : undefined}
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
            staffel={gezeigt}
            losgroesse={aktuell?.losgroesse ?? null}
            preiseinheit={pe}
            details={details}
            ansicht={nurLesen ? { text: ansichtText ?? staffelLose.join(' '), fehler: ansichtFehler, onText: (text) => { setAnsichtFehler(null); setAnsichtText(text) } } : null}
          />
          {position ? <Rueckfragenkarte objekt={positionsfragen(position.anfrage, position.position)} /> : gespeichert ? <Rueckfragenkarte objekt={kalkulationsbezug(gespeichert.nummer)} stand={`${gespeichert.id}-${gespeichert.version}`} /> : null}
          {gespeichert && (gespeichert.fassung.versionen.length > 1 || status !== 'InArbeit') ? <Versionskarte nummer={gespeichert.nummer} fassung={gespeichert.fassung} /> : null}
          {gespeichert?.verwendetIn && gespeichert.verwendetIn.length > 0 ? <Verwendungskarte verwendung={gespeichert.verwendetIn} /> : null}
          {/* Zeichnung genau des kalkulierten Index, nur zum Ansehen: abgelegt wird sie am Artikel. */}
          {bekanntesTeil && form.teil.index ? <Dokumentekarte objekt={indexbezug(bekanntesTeil.nummer, form.teil.index)} titel={`Zeichnung Index ${form.teil.index}`} id="card-zeichnung" nurLesen /> : null}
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
            vorgabe={detailvorgabe(form.material, gruppe)}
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
      {bausteinDialog ? (() => {
        const z = form.arbeitsgaenge.find((x) => x.key === bausteinDialog.key)
        const info = bausteine.find((b) => b.typ === bausteinDialog.typ)
        return z && info ? (
          <Bausteindialog info={info} zeile={z} oberflaeche={form.oberflaeche} onAbbrechen={() => setBausteinDialog(null)}
            onUebernehmen={(eingabe, e) => {
              const flaeche = eingabe.werte[OBERFLAECHE]
              // Im Kopf nur ergänzen, nie ersetzen.
              setForm((f) => ({ ...f, oberflaeche: f.oberflaeche.trim() || flaeche == null ? f.oberflaeche : feldwert(flaeche), arbeitsgaenge: f.arbeitsgaenge.map((x) => (x.key === z.key ? uebernimmBaustein(x, eingabe, e) : x)) }))
              setBausteinDialog(null)
            }} />
        ) : null
      })() : null}
    </div>
    </Verschnittebene>
  )
}
