import { useEffect, useEffectEvent, useMemo, useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import { Angabenschritt, type Indexwahl } from '../components/artikel/anlage/Angabenschritt'
import { Artwahl } from '../components/artikel/anlage/Artwahl'
import { Schrittleiste } from '../components/artikel/anlage/Schrittleiste'
import { bezeichnungVon, einordnungVon, Vorschaukarte, Zusammenfassung, type Anlagestand } from '../components/artikel/anlage/Uebersicht'
import { Werkstoffwahl } from '../components/artikel/anlage/Werkstoffwahl'
import { mitWert, werkstoffVon, type Feldkontext } from '../components/artikel/Artikelfelder'
import { Dublettenhinweis } from '../components/artikel/Dublettenhinweis'
import { Indexdokumente } from '../components/artikel/Indexdokumente'
import { Umrechnungskarte } from '../components/artikel/Umrechnungskarte'
import { Figure } from '../components/Figure'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import {
  angabenKurz,
  bildetBezeichnung,
  einstieg,
  ersterOffener,
  fehlerIn,
  gewicht,
  hatWerkstoffschritt,
  LETZTER,
  naechster,
  SCHRITTE,
  schrittZu,
  vorheriger,
  vorlagenZu,
  wechsleVorlage,
  werkstoffKurz,
  type Schritt,
} from '../lib/artikelanlage'
import { useArtikelvorschau } from '../lib/artikelvorschau'
import { useArtikelZu } from '../lib/auswahlsuche'
import { useDarf, useIch } from '../lib/berechtigungen'
import { getMitgebracht, GRUND_FEHLT, haeltAn, mitGrund, nimmMit, zuVerwenden } from '../lib/dubletten'
import { einordnungText } from '../lib/einordnung'
import { mitFehlerfokus, startfeld } from '../lib/fokus'
import {
  artikelformularAus,
  artikelformularAusVorlage,
  artikelformularZuEingabe,
  createArtikel,
  findArtikel,
  getArtikelStamm,
  getArtikelvorlagen,
  getNaechsteNummer,
  getWerkstoffe,
  leeresArtikelformular,
  mengeText,
  updateArtikel,
  zahlText,
  type Artikel,
  type ArtikelFeldfehler,
  type ArtikelFormular,
  type ArtikelStamm,
  type Artikelvorlagen,
  type Dublette,
  type Nummernvorschau,
  type Werkstoff,
} from '../lib/material'
import { auftragsbezug } from '../lib/artikelZumAuftrag'
import { hrefFor, type Route } from '../lib/router'
import { useFormular, useUngesichert } from '../lib/ungesichert'
import { gebeArtikelFrei } from '../lib/vorartikel'
import { merke } from '../lib/zuletzt'

type Anlageroute = Extract<Route, { page: 'artikel-anlegen' | 'vorartikel-freigeben' }>
interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean; zurueck?: ArtikelFormular }
/** In der Führung folgt Neuware/Rezyklat immer der Sorte, auch am schon gesicherten Vorartikel. */
const vorartikelformular = (a: Artikel): ArtikelFormular => {
  const f = artikelformularAus(a)
  // Das Gewicht steht auf der Zeichnung: vorbelegen, freigegeben wird es mit dem Artikel.
  return { ...f, rezyklat: '', stueckgewichtKg: f.stueckgewichtKg || (a.gewichtZeichnungKg ? a.gewichtZeichnungKg.toLocaleString('de-DE', { maximumFractionDigits: 6, useGrouping: false }) : '') }
}
const ERSTES_FELD = 'input:not([readonly]):not([type="checkbox"]), button[role="combobox"], [data-vorlage][aria-pressed="true"], #aa-werkstoff-aendern'

/**
 * Geführte Artikelanlage (MM01) in vier Schritten: Artikelart, Werkstoff, Angaben, Zusammenfassung. Dieselbe Führung ergänzt einen
 * Vorartikel und gibt ihn frei (aus MM05). Nach dem Anlegen beginnt „Weiteren Artikel anlegen“ oder MM01 einen neuen Durchlauf.
 */
export function ArtikelAnlegenPage({ route, onOpen }: { route: Anlageroute; onOpen: (r: Route) => void }) {
  const [lauf, setLauf] = useState<{ route: Anlageroute; nr: number; fertig: boolean; einstieg: string | undefined }>({ route, nr: 0, fertig: false, einstieg: route.page === 'artikel-anlegen' ? route.vorlage : undefined })
  if (lauf.route !== route) {
    const andere = hrefFor(lauf.route) !== hrefFor(route)
    // Dieselbe Adresse noch einmal (z. B. /nMM01): neu beginnen, wenn der vorige Durchlauf fertig ist; sonst bleiben die Eingaben.
    const neu = andere || lauf.fertig
    setLauf({ route, nr: lauf.nr + (neu ? 1 : 0), fertig: neu ? false : lauf.fertig, einstieg: neu ? (route.page === 'artikel-anlegen' ? route.vorlage : undefined) : lauf.einstieg })
  }
  return (
    <Anlage key={lauf.nr} neustart={lauf.nr > 0} einstiegswert={lauf.einstieg} vorartikelnummer={route.page === 'vorartikel-freigeben' ? route.nummer : null} onOpen={onOpen}
      onFertig={() => setLauf((l) => ({ ...l, fertig: true }))} onNeu={(vorlage) => setLauf((l) => ({ ...l, nr: l.nr + 1, fertig: false, einstieg: vorlage }))} />
  )
}

function Anlage({ neustart, einstiegswert, vorartikelnummer, onOpen, onFertig, onNeu }: {
  /** Weiterer Durchlauf auf derselben Seite: den Startfokus der App gibt es nur beim Seitenwechsel. */
  neustart: boolean
  /** Vorlage, Art, Ziffer oder Nummer des Artikels, der kopiert wird. */
  einstiegswert: string | undefined
  vorartikelnummer: string | null
  onOpen: (r: Route) => void
  onFertig: () => void
  onNeu: (vorlage: string) => void
}) {
  const darf = useDarf()
  const ich = useIch()
  const werkstoffSehen = darf('material.werkstoff.sehen')
  const freigabe = vorartikelnummer !== null
  /** Aus einem Auftrag geöffnet: Dorthin geht es nach der Freigabe zurück. */
  const [bezug] = useState(() => auftragsbezug(window.location.hash))
  const [stamm, setStamm] = useState<ArtikelStamm | null>(null)
  const [vorlagen, setVorlagen] = useState<Artikelvorlagen | null>(null)
  const [werkstoffe, setWerkstoffe] = useState<Werkstoff[]>([])
  const [vorartikel, setVorartikel] = useState<Artikel | null>(null)
  const { form, setForm, laden, vorbelegen, geaendert } = useFormular<ArtikelFormular>(leeresArtikelformular)
  const [schritt, setSchritt] = useState<Schritt>(0)
  const [erreicht, setErreicht] = useState<Schritt>(0)
  const [feldfehler, setFeldfehler] = useState<ArtikelFeldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [nummer, setNummer] = useState<{ art: string; stand: Nummernvorschau } | null>(null)
  const [index, setIndex] = useState<string | null>(null)
  /** Index, dessen Zeichnung daneben liegt; ohne Wahl der, der freigegeben wird. */
  const [dokumentindex, setDokumentindex] = useState<string | null>(null)
  const [fertig, setFertig] = useState<Artikel | null>(null)
  const [bereit, setBereit] = useState(false)
  const [arbeitet, setArbeitet] = useState(false)
  /** Sofort gesetzt: ein zweites Strg+Enter vor dem Rendern darf keinen zweiten Artikel anlegen. */
  const beschaeftigt = useRef(false)
  const inhalt = useRef<HTMLDivElement>(null)
  /** Warum es trotz eines sicheren Treffers ein eigener Artikel ist. */
  const [grund, setGrund] = useState('')
  const freigebenZumWechsel = useUngesichert(geaendert && fertig === null)

  // Laden: Stammlisten, dann der Einstieg (leer, Vorlage, Kopie oder Vorartikel).
  useEffect(() => {
    const ctrl = new AbortController()
    const starte = async () => {
      const [s, v, w] = await Promise.all([getArtikelStamm(ctrl.signal), getArtikelvorlagen(ctrl.signal), werkstoffSehen ? getWerkstoffe('', ctrl.signal) : []])
      const wert = vorartikelnummer ?? einstiegswert
      const direkt = vorartikelnummer === null && wert !== undefined ? einstieg(v, wert) : null
      const artikel = wert !== undefined && !direkt ? await findArtikel(wert, ctrl.signal) : null
      if (ctrl.signal.aborted) return
      setStamm(s)
      setVorlagen(v)
      setWerkstoffe(w)
      setBereit(true)
      const m = getMitgebracht()
      nimmMit(null)
      if (m?.zurueck && wert === undefined) {
        laden(leeresArtikelformular())
        setForm(() => m.form)
        setSchritt(m.schritt)
        setErreicht(LETZTER)
      } else if (direkt) {
        const vorlage = direkt.vorlage ?? (vorlagenZu(v, direkt.art.art).length === 1 ? vorlagenZu(v, direkt.art.art)[0] : undefined)
        laden(vorlage ? wechsleVorlage(leeresArtikelformular(), vorlage, undefined, s, w).form : { ...leeresArtikelformular(), art: direkt.art.art })
        if (direkt.vorlage) { const n = naechster(0, direkt.vorlage); setSchritt(n); setErreicht(n) }
      } else if (wert !== undefined && !artikel) {
        setMeldung({ tone: 'negative', title: `Artikel ${wert} gibt es nicht.`, text: vorartikelnummer ? 'Nummer in MM05 prüfen.' : 'Ohne Vorlage weiter: Artikelart wählen.' })
      } else if (artikel && vorartikelnummer !== null) {
        setVorartikel(artikel)
        laden(vorartikelformular(artikel))
        setErreicht(LETZTER)
        setIndex(artikel.indizes.some((i) => i.status === 'Freigegeben') ? null : (artikel.indizes.filter((i) => i.status === 'InArbeit').sort((a, b) => b.erstelltAm.localeCompare(a.erstelltAm))[0]?.index ?? null))
        if (artikel.status !== 'Vorartikel') setMeldung({ tone: 'information', title: `Artikel ${artikel.nummer} ist kein Vorartikel mehr.`, text: 'Weiter geht es in MM02.' })
      } else if (artikel) {
        const vorlage = v.vorlagen.find((x) => x.kennung === artikel.vorlage)
        laden(artikelformularAusVorlage(artikel))
        setSchritt(vorlage ? 2 : 0)
        setErreicht(vorlage ? LETZTER : 0)
        setMeldung({ tone: 'information', title: `Kopie von ${artikel.nummer}.`, text: vorlage ? 'Werte sind übernommen: ändern, was anders ist. Bezeichnung und Nummer entstehen neu.' : 'Werte sind übernommen; zuerst die Vorlage wählen.' })
      }
    }
    starte().then(() => {
      if (!neustart || ctrl.signal.aborted || window.matchMedia?.('(pointer: coarse)').matches) return
      window.setTimeout(() => { if (inhalt.current && document.activeElement === document.body) startfeld(inhalt.current)?.focus() })
    }).catch((e: unknown) => { if (!ctrl.signal.aborted) { setBereit(true); setMeldung({ tone: 'negative', title: 'Nicht geladen.', text: fehlertext(e) }) } })
    return () => ctrl.abort()
  }, [neustart, einstiegswert, vorartikelnummer, werkstoffSehen, laden, setForm])

  const vorlage = vorlagen?.vorlagen.find((v) => v.kennung === form.vorlage)
  const art = vorlagen?.arten.find((a) => a.art === form.art)
  const formInfo = stamm?.formen.find((f) => f.form === form.form)
  const entwurf = useMemo(() => artikelformularZuEingabe(form, formInfo, vorartikel?.gesperrt ?? false, vorartikel?.version ?? 0), [form, formInfo, vorartikel])
  const lesbar = Object.keys(entwurf.fehler).length === 0
  const { vorschau, aktuell, hole, frischAuf } = useArtikelvorschau(entwurf.eingabe, { id: vorartikel?.id, aktiv: bereit && lesbar && vorlage !== undefined && fertig === null && (!freigabe || vorartikel !== null), freigabe })

  // Voraussichtliche Nummer der Art; ohne Vorschau bleibt der allgemeine Hinweis stehen.
  useEffect(() => {
    if (freigabe || !form.art) return
    const ctrl = new AbortController()
    getNaechsteNummer(form.art, ctrl.signal).then((stand) => setNummer({ art: form.art, stand }), () => undefined)
    return () => ctrl.abort()
  }, [form.art, freigabe])
  const zuschnitt = form.vorlage === 'zuschnitt'
  const platte = useArtikelZu(form.ausgangsartikel, zuschnitt)
  // In einem anderen Fenster angelegte Werkstoffe und Sorten stehen nach der Rückkehr da.
  useEffect(() => {
    if (schritt !== 1 || !werkstoffSehen) return
    const nachladen = () => { getWerkstoffe('').then(setWerkstoffe, () => undefined) }
    window.addEventListener('focus', nachladen)
    return () => window.removeEventListener('focus', nachladen)
  }, [schritt, werkstoffSehen])

  // ---------- Prüfen und Schritte ----------

  const darfIndex = darf('material.index.freigeben')
  const mitIndex = darfIndex && index !== null && (vorartikel?.indizes.some((i) => i.index === index && i.status === 'InArbeit') ?? false)
  /** Alle offenen Punkte zur jetzigen Eingabe, wie sie der Server beim Sichern bzw. Freigeben melden würde. */
  const pruefe = async (): Promise<ArtikelFeldfehler> => {
    if (!form.art) return { art: 'Bitte eine Artikelart wählen (Klick oder Taste 1 bis 9).' }
    if (!vorlage) return { vorlage: 'Bitte wählen, was genau angelegt wird.' }
    if (!lesbar) return entwurf.fehler
    const v = await hole()
    return ohneIndex(mitDublette(v.fehler, v.dubletten))
  }
  /** Am Vorartikel entscheidet der Server beim Sichern: Nur was erst durch die Änderung derselbe wird, hält an. */
  const mitDublette = (fehler: ArtikelFeldfehler, dubletten: readonly Dublette[]): ArtikelFeldfehler => (!freigabe && haeltAn(dubletten, grund) ? { ...fehler, dublettengrund: GRUND_FEHLT } : fehler)
  // Der gewählte Index wird mit freigegeben und fehlt deshalb nicht.
  const ohneIndex = (fehler: ArtikelFeldfehler): ArtikelFeldfehler => (mitIndex ? Object.fromEntries(Object.entries(fehler).filter(([f]) => f !== 'index')) : fehler)
  const offen = !form.art || !vorlage ? { art: 'fehlt' } : !lesbar ? entwurf.fehler : aktuell && vorschau ? ohneIndex(mitDublette(vorschau.fehler, vorschau.dubletten)) : null
  const vollstaendig = offen !== null && Object.keys(offen).length === 0

  const zeige = (ziel: Schritt, fehler: ArtikelFeldfehler = {}) => {
    const mitFehlern = Object.keys(fehler).length > 0
    const setze = () => {
      setSchritt(ziel)
      setErreicht((e) => Math.max(e, ziel) as Schritt)
      setFeldfehler(fehler)
    }
    if (mitFehlern) mitFehlerfokus(setze)
    else {
      flushSync(setze)
      document.querySelector('main:not([hidden])')?.scrollTo({ top: 0 })
      const feld = inhalt.current?.querySelector<HTMLElement>(ERSTES_FELD)
      ;(feld && ziel !== LETZTER ? feld : document.getElementById('aa-weiter'))?.focus({ preventScroll: true })
    }
  }
  const unlesbar = (fehler: ArtikelFeldfehler) => fehler.vorschau !== undefined
  const versuche = async (aktion: () => Promise<void>) => {
    if (beschaeftigt.current || !bereit || fertig) return
    beschaeftigt.current = true
    setArbeitet(true)
    try {
      await aktion()
    } catch (e) {
      melde(e)
    } finally {
      beschaeftigt.current = false
      setArbeitet(false)
    }
  }
  const melde = (e: unknown) => {
    if (e instanceof ApiError && e.status === 409) setMeldung({ tone: 'negative', title: 'Nicht gesichert: Konflikt.', text: e.message, neuLaden: freigabe })
    else if (e instanceof ApiError && e.status === 400 && Object.keys(e.fields).length > 0) {
      if (e.fields.dublettengrund) frischAuf()
      zeigeOffenes(e.fields, 'Nicht gesichert.')
    }
    else setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) })
  }
  /** Zum ersten Schritt springen, dem etwas fehlt, mit dem Fokus im Feld. */
  const zeigeOffenes = (fehler: ArtikelFeldfehler, titel: string) => {
    const s = ersterOffener(fehler, vorlage)
    if (s === null) return
    setMeldung({ tone: 'negative', title: titel, text: Object.values(fehlerIn(fehler, s, vorlage)).join(' ') })
    zeige(s, fehlerIn(fehler, s, vorlage))
  }
  /** Zu einem Schritt; nach vorn nur, wenn bis dahin nichts fehlt. */
  const gehe = (ziel: Schritt) => {
    if (ziel <= schritt) { setMeldung(null); zeige(ziel); return }
    void versuche(async () => {
      const fehler = await pruefe()
      if (unlesbar(fehler)) { setMeldung({ tone: 'negative', title: 'Nicht geprüft.', text: fehler.vorschau ?? '' }); return }
      const vorher = Object.fromEntries(Object.entries(fehler).filter(([f]) => schrittZu(f, vorlage) < ziel))
      const s = ersterOffener(vorher, vorlage)
      if (s === null) { setMeldung(null); zeige(ziel); return }
      if (s < schritt) setMeldung({ tone: 'negative', title: `Im Schritt ${SCHRITTE[s]} fehlt noch etwas.`, text: '' })
      zeige(s, fehlerIn(vorher, s, vorlage))
    })
  }
  const abschluss = (x: Artikel) => {
    laden(artikelformularAus(x))
    setFertig(x)
    onFertig()
    if (ich) merke(window.localStorage, ich, { page: 'artikel', nummer: x.nummer })
  }
  // Nach dem Anlegen steht der Fokus auf dem nächsten naheliegenden Schritt.
  useEffect(() => {
    if (!fertig) return
    document.querySelector('main:not([hidden])')?.scrollTo({ top: 0 })
    document.getElementById('aa-danach')?.focus({ preventScroll: true })
  }, [fertig])
  const anlegen = () => versuche(async () => {
    const fehler = await pruefe()
    if (Object.keys(fehler).length > 0) { zeigeOffenes(fehler, 'Noch nicht vollständig.'); return }
    const x = await createArtikel(mitGrund(entwurf.eingabe, vorschau?.dubletten ?? [], grund))
    setMeldung({ tone: 'positive', title: `Artikel ${x.nummer} angelegt.`, text: x.indizes[0] ? `Index ${x.indizes[0].index} ist ${x.indizes[0].status === 'Freigegeben' ? 'freigegeben' : 'in Arbeit, bis ihn die Arbeitsvorbereitung freigibt'}.` : '' })
    abschluss(x)
  })
  /** Vorartikel zwischensichern: geht jederzeit, fehlen darf noch etwas. */
  const sichereVorartikel = async (v: Artikel): Promise<Artikel> => {
    if (!geaendert) return v
    if (!lesbar) throw new ApiError(400, 'Eine Zahl ist nicht lesbar.', Object.fromEntries(Object.entries(entwurf.fehler).map(([f, t]) => [f, t ?? ''])))
    const x = await updateArtikel(v.id, mitGrund(entwurf.eingabe, vorschau?.dubletten ?? [], grund))
    setVorartikel(x)
    laden(vorartikelformular(x))
    return x
  }
  const zwischensichern = () => versuche(async () => {
    if (!vorartikel) return
    const x = await sichereVorartikel(vorartikel)
    setFeldfehler({})
    setMeldung({ tone: 'positive', title: `Vorartikel ${x.nummer} gesichert.`, text: 'Freigegeben ist er noch nicht.' })
  })
  const freigeben = () => versuche(async () => {
    if (!vorartikel) return
    const fehler = await pruefe()
    if (Object.keys(fehler).length > 0) { zeigeOffenes(fehler, 'Zur Freigabe fehlt noch etwas.'); return }
    const x = await gebeArtikelFrei(vorartikel.id, (await sichereVorartikel(vorartikel)).version, mitIndex ? index : null)
    setMeldung({ tone: 'positive', title: `Artikel ${x.nummer} freigegeben.`, text: `${mitIndex ? `Index ${index ?? ''} ist mit freigegeben. ` : ''}Lager, Einkauf und Fertigung können ihn verwenden.` })
    abschluss(x)
  })
  /** Zum vorhandenen Artikel; die Eingaben gehen mit und kommen mit „Zurück zur Anlage“ wieder. */
  const verwende = (d: Dublette) => {
    nimmMit({ zu: zuVerwenden(d), form, schritt })
    freigebenZumWechsel()
    onOpen({ page: 'artikel', nummer: zuVerwenden(d), nurAnzeigen: !darf('material.artikel.aendern') })
  }
  const weiter = () => {
    if (schritt < LETZTER) gehe(naechster(schritt, vorlage))
    else void (freigabe ? freigeben() : anlegen())
  }

  // Vorartikel: einmal zum ersten Schritt springen, dem zur Freigabe etwas fehlt.
  const gesprungen = useRef(false)
  const springe = useEffectEvent(() => {
    if (!vorartikel || gesprungen.current || !vorschau || !aktuell) return
    gesprungen.current = true
    const s = ersterOffener(ohneIndex(vorschau.fehler), vorlage) ?? LETZTER
    const fehlt = Object.keys(fehlerIn(ohneIndex(vorschau.fehler), s, vorlage))
    window.setTimeout(() => {
      zeige(s)
      document.getElementById(`mm-${fehlt[0] ?? ''}`)?.focus()
    })
  })
  useEffect(() => { springe() }, [vorartikel, vorschau, aktuell])

  // ---------- Eingaben ----------

  const loesche = (feld: string) => { if (Object.values(feldfehler).some(Boolean)) setFeldfehler((f) => Object.fromEntries(Object.entries(f).filter(([k]) => k !== feld && !(feld === 'einheiten' && k.startsWith('einheiten')) && k !== 'rezyklat'))) }
  const setze = (feld: keyof ArtikelFormular, wert: string) => {
    setForm((f) => mitWert(f, feld, wert, stamm, vorlage))
    loesche(feld)
  }
  /** Zuletzt gewählte Vorlage: beim Wechsel der Art ist die Vorlage kurz leer, verglichen wird mit der davor. */
  const letzteVorlage = useRef<typeof vorlage>(undefined)
  useEffect(() => { if (vorlage) letzteVorlage.current = vorlage }, [vorlage])
  /** Stand vor dem Wechsel der Art, solange die neue Vorlage noch fehlt (für „Rückgängig“). */
  const vorArtwechsel = useRef<ArtikelFormular | null>(null)
  const waehleVorlage = (kennung: string) => {
    const neu = vorlagen?.vorlagen.find((v) => v.kennung === kennung)
    if (!neu || kennung === form.vorlage) return
    // Eine reine Wahl ohne Eingaben ist keine Änderung; verworfene Angaben nennt die Meldung.
    const bisher = letzteVorlage.current
    const { form: danach, verworfen } = wechsleVorlage(form, neu, bisher, stamm, werkstoffe)
    letzteVorlage.current = neu
    ;(geaendert ? setForm : vorbelegen)(() => danach)
    setFeldfehler({})
    if (!freigabe) setErreicht((e) => (e > 1 && !hatWerkstoffschritt(neu) ? 2 : e > 1 ? 1 : e) as Schritt)
    setMeldung(verworfen.length ? { tone: 'warning', title: `Bei ${neu.bezeichnung} gibt es das nicht:`, text: `${verworfen.join(', ')} verworfen, alles andere bleibt.`, zurueck: vorArtwechsel.current ?? form } : null)
    vorArtwechsel.current = null
  }
  const waehleArt = (neu: string) => {
    const einzige = vorlagenZu(vorlagen, neu)
    if (form.vorlage && neu !== form.art) vorArtwechsel.current = form
    if (neu === form.art) { document.querySelector<HTMLElement>('[data-vorlage]')?.focus(); return }
    if (einzige.length === 1 && einzige[0]) waehleVorlage(einzige[0].kennung)
    else {
      // Bis zur Vorlage bleibt alles stehen: erst sie entscheidet, was nicht mehr passt.
      flushSync(() => {
        ;(geaendert ? setForm : vorbelegen)((f) => ({ ...f, art: neu, vorlage: '' }))
        setErreicht(0)
        setFeldfehler({})
        setMeldung(null)
      })
      document.querySelector<HTMLElement>('[data-vorlage]')?.focus()
    }
  }
  const waehleWerkstoff = (nr: string) => {
    flushSync(() => {
      // Chargenpflicht folgt wieder dem Vorschlag aus dem neuen Werkstoff.
      setForm((f) => (nr ? { ...f, werkstoff: nr, chargenpflicht: '' } : { ...f, werkstoff: '', sorte: '', farbe: '' }))
      setFeldfehler({})
    })
    const w = werkstoffe.find((x) => x.nummer === nr)
    // Weiter mit dem nächsten Feld: Sorte beim Kunststoff, sonst geht Enter gleich zum nächsten Schritt.
    document.getElementById(!nr ? 'aa-werkstoffsuche' : w?.art === 'Kunststoff' && document.getElementById('mm-sorte') ? 'mm-sorte' : 'aa-weiter')?.focus()
  }

  // Wer den Code kennt, tippt weiter, bevor die Kacheln da sind: Ziffern und Enter warten auf das Ende des Ladens.
  const vorgetippt = useRef<string[]>([])
  const waehleZiffer = (ziffer: string) => {
    const gewaehlt = vorlagen?.arten.find((a) => String(a.ziffer) === ziffer)
    if (gewaehlt) waehleArt(gewaehlt.art)
  }
  const holeNach = useEffectEvent(() => {
    const tasten = vorgetippt.current
    vorgetippt.current = []
    for (const taste of tasten) {
      if (taste !== 'Enter') waehleZiffer(taste)
      else if (document.activeElement instanceof HTMLElement && document.activeElement.dataset.vorlage) document.activeElement.click()
    }
  })
  useEffect(() => {
    if (!bereit) return
    // Nach dem Rendern: die Kacheln und Vorlagen müssen für den Fokus schon stehen.
    const t = window.setTimeout(holeNach)
    return () => window.clearTimeout(t)
  }, [bereit])

  const zurListe = () => onOpen({ page: freigabe ? 'vorartikel' : 'artikelliste' })
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    const strg = e.ctrlKey || e.metaKey
    if (strg && e.key === 'Enter') {
      e.preventDefault()
      if (!fertig) weiter()
    } else if (strg && e.key.toLowerCase() === 's') {
      e.preventDefault()
      if (!fertig) void (freigabe ? zwischensichern() : anlegen())
    } else if (e.key === 'F3' || (e.key === 'Escape' && !e.defaultPrevented && !strg && !(e.target instanceof HTMLInputElement && e.target.type === 'search' && e.target.value))) {
      e.preventDefault()
      zurListe()
    } else if (schritt === 0 && !strg && !e.altKey && !fertig && !freigabe && !(e.target as HTMLElement).closest('input, textarea, [role="combobox"], [role="alertdialog"]')) {
      if (!bereit && (e.key === 'Enter' ? e.target === document.body && vorgetippt.current.length > 0 : /^[1-9]$/.test(e.key))) { e.preventDefault(); vorgetippt.current.push(e.key) }
      else if (/^[1-9]$/.test(e.key)) { e.preventDefault(); waehleZiffer(e.key) }
    }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  // ---------- Anzeige ----------

  const k: Feldkontext = {
    form, setForm: (f) => { setForm(f); loesche('einheiten') }, setze, fehler: feldfehler, stamm, vorlagen, vorlage, werkstoffe, platte, artikel: vorartikel, vorschau: vorlage ? vorschau : null, darfIndexFreigeben: darfIndex,
  }
  const stand: Anlagestand = { k, art, nummer: nummer?.art === form.art ? nummer.stand : null }
  const indexwahl: Indexwahl | null = vorartikel && vorartikel.indizes.length > 0 ? {
    indizes: vorartikel.indizes, frei: vorartikel.zeichnungsindex ?? vorartikel.indizes.find((i) => i.status === 'Freigegeben')?.index ?? null, darf: darfIndex, gewaehlt: index ?? '', fehler: feldfehler.index,
    onWahl: (i) => { setIndex(i || null); loesche('index') },
  } : null
  const bezeichnung = fertig?.bezeichnung ?? bezeichnungVon(k)
  const g = gewicht(k.vorschau, form.lagereinheit, stamm)
  // Gewicht aus Maß und Dichte gibt es nur bei Halbzeugen und Zuschnitten; sonst bliebe der Strich für immer stehen.
  const wiegbar = vorlage !== undefined && (formInfo?.brauchtDichte ?? false)
  const einordnung = einordnungVon(k)
  const titel = fertig ? `${fertig.nummer} ${fertig.bezeichnung}` : freigabe ? `Vorartikel ${vorartikelnummer} freigeben` : 'Artikel anlegen'
  const offene = offen ? Object.keys(offen).length : 0

  return (
    <div className="tw-objpage">
      <div className="tw-anlage-kopf">
        <header className="tw-objhead">
          <div className="tw-objhead-main">
            <div className="tw-objhead-titlerow">
              <h1 className="tw-objhead-title">{titel}</h1>
              {art ? <StatusBadge tone="information">{`${art.ziffer} · ${art.bezeichnung}`}</StatusBadge> : null}
              {vorlage ? <StatusBadge tone="neutral">{vorlage.bezeichnung}</StatusBadge> : null}
              {einordnung ? <StatusBadge tone={einordnung === 'Neuware' ? 'positive' : 'warning'}>{einordnungText(einordnung)}</StatusBadge> : null}
            </div>
            <p className="tw-objhead-sub">
              {fertig ? (freigabe ? 'Zum Auftrag freigegeben' : 'Angelegt') : bezeichnung || (vorlage ? (bildetBezeichnung(vorlage) ? 'Die Bezeichnung entsteht aus den Angaben.' : 'Die Bezeichnung tragen Sie bei den Angaben ein.') : 'In vier Schritten; die Nummer vergibt das System beim Sichern.')}
            </p>
            <div className="tw-objhead-actions tw-objhead-actions-start">
              {fertig ? (
                <>
                  {freigabe && bezug ? <a id="aa-danach" className="tw-btn tw-btn-emphasized" href={hrefFor({ page: 'auftrag', nummer: bezug.auftrag })}>{`Zurück zum Auftrag ${bezug.auftrag}`}</a>
                    : freigabe ? <button type="button" id="aa-danach" className="tw-btn tw-btn-emphasized" onClick={zurListe}>Zur Arbeitsliste</button>
                    : <button type="button" id="aa-danach" className="tw-btn tw-btn-emphasized" onClick={() => onNeu(form.vorlage)}>Weiteren Artikel anlegen</button>}
                  <button type="button" className="tw-btn" onClick={() => onOpen({ page: 'artikel', nummer: fertig.nummer })}>Artikel öffnen</button>
                  {freigabe ? null : <button type="button" className="tw-btn" onClick={() => onNeu(fertig.nummer)}>Als Vorlage kopieren</button>}
                </>
              ) : (
                <>
                  <button type="button" id="aa-weiter" className="tw-btn tw-btn-emphasized" disabled={!bereit} aria-disabled={arbeitet || undefined} onClick={weiter}>
                    {schritt < LETZTER ? 'Weiter' : freigabe ? 'Artikel freigeben' : 'Artikel anlegen'} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span>
                  </button>
                  <button type="button" className="tw-btn" disabled={schritt === 0} onClick={() => gehe(vorheriger(schritt, vorlage))}>Zurück</button>
                  {freigabe ? <button type="button" className="tw-btn" disabled={!vorartikel || !geaendert} onClick={() => void zwischensichern()}>Sichern <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button>
                    : vollstaendig && schritt < LETZTER ? <button type="button" className="tw-btn" onClick={() => void anlegen()}>Gleich anlegen <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
                </>
              )}
              <button type="button" className="tw-btn tw-btn-transparent" onClick={zurListe}>{freigabe ? 'Zur Arbeitsliste' : 'Zur Liste'} <span className="tw-btn-key" aria-hidden="true">F3</span></button>
            </div>
          </div>
          <div className="tw-objhead-figures" aria-live="polite">
            {k.vorschau?.dichteWirksam || wiegbar ? <Figure label="Dichte" value={k.vorschau?.dichteWirksam ? zahlText(k.vorschau.dichteWirksam) : '–'} unit={k.vorschau?.dichteWirksam ? 'g/cm³' : undefined} /> : null}
            {g || wiegbar ? <Figure label={g?.label ?? 'Gewicht'} value={g ? mengeText(g.kg) : '–'} unit={g ? 'kg' : undefined} emphasized /> : null}
          </div>
        </header>
        {fertig ? null : (
          <Schrittleiste schritt={schritt} erreicht={erreicht} entfaellt={(s) => s === 1 && !hatWerkstoffschritt(vorlage)} onSchritt={gehe}
            werte={[vorlage && art ? `${art.ziffer} · ${vorlage.bezeichnung}` : '', werkstoffKurz(form, vorlage, werkstoffVon(k)) || (erreicht >= 2 ? 'ohne' : ''), erreicht >= 2 ? angabenKurz(form, stamm) : '', '']} />
        )}
      </div>
      <p className="tw-visually-hidden" role="status">{fertig ? '' : `Schritt ${schritt + 1} von 4: ${SCHRITTE[schritt]}`}</p>

      <div className="tw-objbody">
        <div className="tw-col-main" ref={inhalt}>
          {meldung ? (
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.zurueck ? <button type="button" className="tw-btn" onClick={() => { const alt = meldung.zurueck; if (alt) { setForm(() => alt); letzteVorlage.current = vorlagen?.vorlagen.find((v) => v.kennung === alt.vorlage) } setMeldung(null) }}>Rückgängig</button>
                : meldung.neuLaden && vorartikelnummer ? <button type="button" className="tw-btn" onClick={() => onNeu('')}>Neu laden</button> : undefined}>
              {meldung.text}
            </MessageStrip>
          ) : null}
          {fertig ? <Zusammenfassung stand={stand} nummer={fertig.nummer} /> : (
            <form className="tw-form" aria-label={SCHRITTE[schritt]} noValidate onSubmit={(e) => { e.preventDefault(); weiter() }}>
              <fieldset className="tw-fieldset-plain" disabled={!bereit}>
                {schritt === 0 ? <Artwahl vorlagen={vorlagen} form={form} fehler={feldfehler} vorartikel={vorartikel} onArt={waehleArt} onVorlage={waehleVorlage} /> : null}
                {schritt === 1 ? <Werkstoffwahl k={k} darfAnlegen={darf('material.werkstoff.anlegen')} onWerkstoff={waehleWerkstoff} /> : null}
                {schritt === 2 ? <Angabenschritt k={k} indexwahl={indexwahl} /> : null}
                {schritt >= 2 ? (
                  <Dublettenhinweis dubletten={k.vorschau?.dubletten ?? []} onVerwenden={freigabe ? undefined : verwende}
                    grund={!freigabe || geaendert || feldfehler.dublettengrund ? { wert: grund, onChange: (w) => { setGrund(w); loesche('dublettengrund') }, fehler: feldfehler.dublettengrund } : undefined} />
                ) : null}
                {schritt === 3 ? (
                  <>
                    <Zusammenfassung stand={stand} nummer={vorartikel?.nummer ?? null} onSchritt={gehe} />
                    {mitIndex ? <MessageStrip tone="information" title={`Index ${index ?? ''} wird mit freigegeben.`}>Die Fertigung arbeitet dann nach diesem Stand der Zeichnung.</MessageStrip> : null}
                    {offen && offene > 0 ? <MessageStrip tone="warning" title="Es fehlt noch etwas.">{Object.values(offen).join(' ')}</MessageStrip>
                      : <MessageStrip tone="information" title="Bitte prüfen.">{freigabe ? 'Mit der Freigabe können Lager, Einkauf und Fertigung den Artikel verwenden.' : 'Die Nummer wird erst mit „Artikel anlegen“ vergeben.'}</MessageStrip>}
                  </>
                ) : null}
              </fieldset>
              {/* Enter in einem Feld geht zum nächsten Schritt. */}
              <button type="submit" hidden tabIndex={-1} aria-hidden="true">Weiter</button>
            </form>
          )}
        </div>
        <div className="tw-col-side">
          {fertig ? null : <Vorschaukarte stand={stand} />}
          {vorartikel && vorartikel.indizes.length > 0 ? <Indexdokumente artikel={fertig ?? vorartikel} index={dokumentindex ?? index} onIndex={setDokumentindex} /> : null}
          {vorlage && k.vorschau?.basiseinheit && k.vorschau.einheiten.length > 0 ? <Umrechnungskarte form={form} basis={k.vorschau.basiseinheit} tabelle={k.vorschau.einheiten} stamm={stamm} /> : null}
        </div>
      </div>
    </div>
  )
}
