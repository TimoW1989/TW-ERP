import { Fragment, useEffect, useEffectEvent, useLayoutEffect, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Kamerascan, kameraMoeglich } from '../components/fertigung/Kamerascan'
import { LEERE_ZUORDNUNG, LEERER_REST, Materialstand, quellen, Restformular, Zuordnungsformular, type Quelle, type Restform, type Zuordnungsform } from '../components/fertigung/Werkstattmaterial'
import { useWerkstattfragen, Werkstattantworten, Werkstattfrage } from '../components/fertigung/Werkstattfrage'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { useUmlenken } from '../components/werkzeuge/useScan'
import { Werkzeuglistenverweis } from '../components/werkzeuge/Werkzeuglistenverweis'
import { ApiError, fehlertext, ungewiss } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, seit } from '../lib/datum'
import { inhaltUrl } from '../lib/dokumente'
import { FERTIGUNGSSTATUS, GANGSTATUS, getGruende, getVorrat, legeRestZurueck, melde, meldeGedruckt, mengentext, mitIndex, neuerSchluessel, nimmMaterialZurueck, ordneZu, PHASE, restaufkleberUrl, scanne, stueck, TOPF, type Einsatz, type Fertigungsauftrag, type Gang, type Grund, type Grundart, type Meldungsart, type Material, type Mengenzeile, type Restmeldung, type Rueckmeldung, type Scan, type Topf, type Vorrat, type Zuordnung } from '../lib/fertigung'
import { feldwert, formatNumber, parseNumber } from '../lib/format'
import { frageStueck } from '../lib/frageStueck'
import { lesePlatz, merkePlatz } from '../lib/geraet'
import type { Objektfrage } from '../lib/objektfragen'
import { hrefFor } from '../lib/router'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { useUngesichert } from '../lib/ungesichert'


/** Der Code einer Karte oder eines Aufklebers am Ende eines Textes: gescannt, während der Fokus in einem Textfeld stand. */
const scanIn = (text: string) => /(FA\d{4,}-\d{2,}|CH\d{2}-\d{6})$/i.exec(text.trim())?.[0]
/** Aufkleber am Material; Karten beginnen mit FA. „26-000013“ steht so auf dem Aufkleber und ist getippt keine Auftragsnummer. */
const MATERIAL = /^(CH.|\d{2}-\d{6}$)/i

type Schritt = 'haupt' | 'abweichung' | 'unterbrechen' | 'stoerung' | 'material' | 'rest' | 'frage'
type Materialbuchung = { art: 'zuordnen'; nummer: string; z: Zuordnung } | { art: 'rest'; nummer: string; r: Restmeldung } | { art: 'zurueck'; nummer: string; id: string; k: { schluessel: string; grund?: string; verbraucht?: number; gemeldet?: number } }
/** Ging hinaus, die Antwort fehlt. */
type Wartend = { m: Rueckmeldung } | { b: Materialbuchung }
interface Meldung { tone: Tone; title: string; text?: string; aufkleber?: string }
interface Eingabe { gut: string | null; weitere: Mengenzeile[]; mehrgrund: string; materialgrund: string; dauer: string }
const LEER: Eingabe = { gut: null, weitere: [], mehrgrund: '', materialgrund: '', dauer: '' }
/** Getippt, aber nicht gemeldet, als schon die nächste Karte kam. `anzahl`: Abweichung, zu der noch der Grund fehlt. */
interface Liegen { code: string; nummer: string; gang: string; wo: string; text: string; eingabe: Eingabe; topf: Exclude<Topf, 'Gut'>; anzahl: string | null }
const GEMELDET: Partial<Record<Meldungsart, string>> = { Start: 'Gestartet.', RuestenFertig: 'Rüsten fertig, jetzt läuft die Fertigung.', Teilmenge: 'Teilmenge gebucht.', Unterbrechung: 'Unterbrochen.', Stoerung: 'Störung gemeldet. Der Meister sieht sie als Aufgabe.' }

function Gruende({ gruende, art, onWahl, laeuft }: { gruende: readonly Grund[]; art: Grundart; onWahl: (schluessel: string) => void; laeuft: boolean }) {
  return <>{gruende.filter((g) => g.art === art && !g.gesperrt).map((g) => <button key={g.schluessel} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => onWahl(g.schluessel)}>{g.bezeichnung}</button>)}</>
}

/** Rückmelden (CO11): scannen, starten, fertig melden. Der ganze Hauptweg geht mit Scanner und Eingabetaste; Tasten sind mit Handschuhen zu treffen. */
export function RueckmeldenPage({ code: vonAussen }: { code?: string }) {
  const darf = useDarf()
  const [platz, setPlatz] = useState(lesePlatz)
  const [vorrat, setVorrat] = useState<Vorrat | null>(null)
  const [gruende, setGruende] = useState<Grund[]>([])
  const [code, setCode] = useState('')
  const [scan, setScan] = useState<Scan | null>(null)
  const [wahl, setWahl] = useState<string | null>(null)
  const [schritt, setSchritt] = useState<Schritt>('haupt')
  const [eingabe, setEingabe] = useState<Eingabe>(LEER)
  const [topf, setTopf] = useState<Exclude<Topf, 'Gut'>>('Ausschuss')
  const [anzahl, setAnzahl] = useState('1')
  const [liegen, setLiegen] = useState<Liegen | null>(null)
  const [person, setPerson] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [wartend, setWartend] = useState<Wartend | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [zuordnung, setZuordnung] = useState<Zuordnungsform>(LEERE_ZUORDNUNG)
  const [quelle, setQuelle] = useState<string | null>(null)
  const [rest, setRest] = useState<Restform>(LEERER_REST)
  const [kamera, setKamera] = useState(false)
  /** Nachfrage, die gerade beantwortet wird; ohne sie ist es eine neue Frage. */
  const [frageZu, setFrageZu] = useState<Objektfrage | null>(null)
  const [fokus, setFokus] = useState<{ ziel: 'scan' | 'haupt' | 'menge' | 'material'; n: number; falsch: string }>({ ziel: 'scan', n: 0, falsch: '' })
  const [stand, setStand] = useState(0)
  const scanfeld = useRef<HTMLInputElement>(null)
  const hauptknopf = useRef<HTMLButtonElement>(null)
  const mengenfeld = useRef<HTMLInputElement>(null)
  /** Zählt die gezeigten Karten: Eine Antwort zur vorigen ändert die neue nicht. */
  const folge = useRef(0)
  /** Die zuletzt geöffnete Karte: Wer Karte und Material schnell nacheinander scannt, bucht auf die neue, nie auf die vorige. */
  const offen = useRef<Promise<Scan | null>>(Promise.resolve(null))
  /** Materialscans laufen nacheinander; keiner geht verloren, weil der vorige noch bucht. */
  const reihe = useRef<Promise<void>>(Promise.resolve())
  const unklar = useRef(false)
  /** Arbeitsgang der letzten gebuchten Menge: Kam die Antwort erst nach dem nächsten Scan, ist nichts liegen geblieben. */
  const zuletztGebucht = useRef<string | null>(null)
  const warte = (w: Wartend | null) => { unklar.current = w !== null; setWartend(w) }
  useUngesichert(wartend !== null)
  // Ein Scanner tippt dorthin, wo der Fokus steht, und schließt mit Enter: Ohne das Umlenken löste die nächste Karte den Knopf der vorigen aus.
  const zeichenUnterwegs = useUmlenken(() => { setCode(''); return scanfeld.current })
  /** Niemand tippt oder scannt gerade die nächste Nummer. */
  const scanfeldFrei = () => !scanfeld.current?.value && !zeichenUnterwegs()
  const richte = (ziel: 'scan' | 'haupt' | 'menge' | 'material', falsch = '') => setFokus((f) => ({ ziel, n: f.n + 1, falsch }))
  // Gleich beim Zeichnen, nicht danach: Dazwischen käme sonst das erste Zeichen des nächsten Scans an und ginge mit dem Fokuswechsel verloren.
  useLayoutEffect(() => {
    const feld = scanfeld.current
    const scannt = document.activeElement === feld && (fokus.falsch === '' ? feld?.value !== '' || zeichenUnterwegs() : feld?.value !== fokus.falsch)
    if (fokus.n > 0 && !scannt) {
      const ziel = fokus.ziel === 'haupt' ? hauptknopf.current ?? scanfeld.current : fokus.ziel === 'menge' ? mengenfeld.current : fokus.ziel === 'material' ? document.querySelector<HTMLInputElement>('.tw-rm-form input[aria-invalid="true"]') ?? document.querySelector<HTMLInputElement>('[data-materialstart]') : scanfeld.current
      ziel?.focus()
      // Eine falsche Nummer steht markiert da und verschwindet mit dem nächsten Zeichen.
      if (ziel === scanfeld.current) scanfeld.current?.select()
    }
  }, [fokus, zeichenUnterwegs])

  const zeige = (s: Scan | null) => { if (!s) offen.current = Promise.resolve(null); setScan(s); setWahl(null); setSchritt('haupt'); setEingabe(LEER); setZuordnung(LEERE_ZUORDNUNG); setRest(LEERER_REST); setFehler({}) }
  const oeffne = async (was: string, danach: 'haupt' | 'scan' = 'haupt', am = platz, behalte = false): Promise<Scan | 'fehlt' | 'ueberholt'> => {
    const n = ++folge.current
    try {
      const anfrage = scanne(was, am)
      offen.current = anfrage.catch(() => null)
      const s = await anfrage
      if (n !== folge.current) return 'ueberholt'
      if (behalte) setScan(s)
      else {
        zeige(s)
        // „4000001/0020“ meint diesen Arbeitsgang, auch wenn der Auftrag nach einer Buchung neu gelesen wird.
        if (was.includes('/')) setWahl(s.naechster)
      }
      // Wer schon die nächste Karte scannt, behält Feld und Fokus.
      if (scanfeldFrei()) richte(danach)
      return s
    } catch (e) {
      if (n !== folge.current) return 'ueberholt'
      zeige(null)
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `„${was}“ gibt es nicht.` : 'Nicht gefunden.', text: fehlertext(e) })
      if (scanfeldFrei()) { setCode(was); richte('scan', was) }
      return 'fehlt'
    }
  }
  /** Dieselbe Karte noch einmal lesen. */
  const kartencode = (s: Scan) => (s.karte === null ? s.fertigungsauftrag.nummer : `FA${s.fertigungsauftrag.nummer}-${String(s.karte).padStart(2, '0')}`)
  const druckeAufkleber = async (id: string, fenster: Window | null) => {
    if (fenster) fenster.location.href = restaufkleberUrl(id)
    try { await meldeGedruckt(id) } catch (e) { setMeldung({ tone: 'negative', title: 'Der Rest ist gebucht, sein Aufkleber noch nicht als gedruckt vermerkt.', text: fehlertext(e), aufkleber: id }) }
  }
  const bucheMaterial = async (b: Materialbuchung, fenster: Window | null = null) => {
    const n = folge.current
    setLaeuft(true)
    setMeldung(null)
    setFehler({})
    try {
      const r = await (b.art === 'zuordnen' ? ordneZu(b.nummer, b.z) : b.art === 'rest' ? legeRestZurueck(b.nummer, b.r) : nimmMaterialZurueck(b.id, b.k))
      warte(null)
      setMeldung({ tone: r.schongebucht ? 'information' : 'positive', title: `${b.nummer}: ${r.text}`, ...(b.art === 'rest' && !fenster ? { aufkleber: r.buchung } : {}) })
      if (b.art === 'rest' && fenster) await druckeAufkleber(r.buchung, fenster)
      const s = await offen.current
      if (n === folge.current && s?.fertigungsauftrag.nummer === b.nummer) {
        setSchritt((x) => (x === 'material' || x === 'rest' ? 'haupt' : x))
        setZuordnung(LEERE_ZUORDNUNG)
        setRest(LEERER_REST)
        await oeffne(kartencode(s), b.art === 'rest' ? 'haupt' : 'scan', platz, true)
      }
    } catch (e) {
      fenster?.close()
      if (ungewiss(e)) warte({ b })
      else {
        warte(null)
        const felder = e instanceof ApiError ? e.fields : {}
        const s = await offen.current
        const hier = n === folge.current && s?.fertigungsauftrag.nummer === b.nummer
        if (hier && b.art === 'zuordnen' && ('menge' in felder || 'grund' in felder)) {
          // Der Bedarf ist gedeckt, oder die Charge reicht nicht: Jetzt braucht es eine Zahl.
          setZuordnung((z) => ({ ...z, charge: b.z.charge?.replace(/^CH/i, '') ?? '', material: b.z.material ?? null }))
          setSchritt('material')
          setFehler(felder)
          richte('material')
        } else if (hier && b.art === 'rest' && Object.keys(felder).length > 0) { setFehler(felder); richte('material') }
        else if (hier && b.art === 'zuordnen' && 'charge' in felder && schritt === 'material') setFehler(felder)
        else setMeldung({ tone: 'negative', title: b.art === 'zuordnen' ? 'Nicht zugeordnet.' : b.art === 'rest' ? 'Rest nicht zurückgelegt.' : 'Nicht zurückgenommen.', text: Object.values(felder).join(' ') || fehlertext(e) })
        // Eben gesperrt, angehalten oder von jemand anderem geändert: den neuen Stand zeigen, die Eingaben bleiben.
        if (hier && s && e instanceof ApiError && e.status === 409) await oeffne(kartencode(s), 'scan', platz, true)
      }
    }
    setLaeuft(false)
  }
  const reiheEin = (tun: () => Promise<void>) => { reihe.current = reihe.current.then(tun, tun) }
  const ordne = (charge: string | undefined, form: Zuordnungsform) => {
    const menge = form.menge.trim() ? parseNumber(form.menge) : undefined
    if (menge !== undefined && Number.isNaN(menge)) { setFehler({ menge: 'Bitte eine Zahl.' }); richte('material'); return }
    reiheEin(async () => {
      if (unklar.current) { setMeldung({ tone: 'warning', title: 'Nicht zugeordnet.', text: 'Bitte zuerst die letzte Meldung noch einmal senden, dann das Material neu scannen.' }); return }
      const s = await offen.current
      if (!s) { setMeldung({ tone: 'warning', title: 'Bitte zuerst die Auftragskarte scannen.', text: 'Dann das Material: So steht fest, zu welchem Auftrag es gehört.' }); richte('scan'); return }
      await bucheMaterial({ art: 'zuordnen', nummer: s.fertigungsauftrag.nummer, z: { schluessel: neuerSchluessel(), ...(s.karte === null ? {} : { karte: s.karte }), ...(charge ? { charge } : {}), ...(form.material ? { material: form.material } : {}), ...(menge === undefined ? {} : { menge }), ...(form.grund.trim() ? { grund: form.grund.trim() } : {}) } })
    })
  }
  const waehleQuelle = (q: Quelle | undefined) => { setQuelle(q?.key ?? null); setRest({ ...LEERER_REST, breiteMm: q?.e.restart === 'platte' ? feldwert(q.e.restBreiteMm) : '', dickeMm: q?.e.restart === 'platte' ? feldwert(q.e.restDickeMm) : '' }); setFehler({}) }
  const scanneMaterial = (code: string) => {
    if (schritt === 'rest' && scan) {
      const nummer = code.replace(/^CH/i, '').toUpperCase()
      const q = quellen(scan.fertigungsauftrag).find((x) => x.e.charge?.toUpperCase() === nummer)
      if (q) { waehleQuelle(q); richte('material') } else setMeldung({ tone: 'negative', title: `Charge ${nummer} gehört nicht zu diesem Auftrag.` })
      return
    }
    ordne(code, schritt === 'material' ? zuordnung : LEERE_ZUORDNUNG)
  }
  const a = scan?.fertigungsauftrag
  const fragen = useWerkstattfragen(a?.nummer ?? null, scan)
  const g: Gang | undefined = a?.arbeitsgaenge.find((x) => x.id === (wahl ?? scan?.naechster))
  const weitere = eingabe.weitere.reduce((s, z) => s + z.menge, 0)
  const gutText = eingabe.gut ?? formatNumber(Math.max(0, (g?.offen ?? 0) - weitere), 0)
  const gut = gutText.trim() ? parseNumber(gutText) : 0
  const summe = gut + weitere
  /** Selbst eingetragen und noch nicht gemeldet; die vorgeschlagene Gutmenge zählt nicht dazu. */
  const getippt = eingabe.gut === null ? 0 : gut
  const ungemeldet = Number.isNaN(getippt) || getippt + weitere > 0
  const eingetragen = Number.isNaN(getippt) ? `„${gutText.trim()}“ bei Gut` : [...(getippt > 0 ? [`${formatNumber(getippt, 0)} gut`] : []), ...eingabe.weitere.map((z) => `${formatNumber(z.menge, 0)} ${TOPF[z.topf]}`)].join(', ')
  const misst = g?.status === 'Laeuft'
  const mengen = g !== undefined && (misst || g.nurFertig)
  const zuViel = g !== undefined && summe > g.offen
  /** Gute Stück, die nach „Fertig“ zur Menge des Auftrags fehlen; was schon davor fehlte, kann dieser Arbeitsgang nicht ändern. */
  const ziel = Math.min(a?.menge ?? 0, g?.eingang ?? 0)
  const fehlen = mengen && !zuViel ? ziel - g.mengen.gut - gut : 0
  const halbeAbweichung = schritt === 'abweichung' && !['', '1'].includes(anzahl.trim()) ? anzahl.trim() : null
  const liegenGeblieben = (): Liegen | null => {
    // Was schon hinausging, steht unter „Keine Antwort vom Server“.
    if (!scan || !a || !g || !mengen || wartend || !(ungemeldet || halbeAbweichung)) return null
    const text = [...(ungemeldet ? [eingetragen] : []), ...(halbeAbweichung ? [`${halbeAbweichung} ${TOPF[topf]} ohne Grund`] : [])].join(', ')
    return { code: kartencode(scan), nummer: a.nummer, gang: g.id, wo: `${g.nummer} ${g.bezeichnung}`, text, eingabe, topf, anzahl: halbeAbweichung }
  }
  /** Eine andere Karte öffnen. Der Scan wartet auf keine Rückfrage: Nicht Gemeldetes bleibt liegen und steht an der neuen Karte einmal da; dieselbe Karte behält ihre Zahlen. */
  const wechsle = async (was: string, am = platz, zurueck: Liegen | null = null) => {
    const neu = liegenGeblieben()
    zuletztGebucht.current = null
    const s = await oeffne(was, 'haupt', am)
    if (s === 'ueberholt') return
    const blieb = neu && zuletztGebucht.current !== neu.gang ? neu : null
    if (s === 'fehlt') { setLiegen((alt) => blieb ?? alt); return }
    const eigen = zurueck ?? [blieb, liegen].find((x) => x?.nummer === s.fertigungsauftrag.nummer && x.gang === s.naechster)
    setLiegen(blieb === eigen ? null : blieb)
    if (!eigen) return
    const gang = s.fertigungsauftrag.arbeitsgaenge.find((x) => x.id === eigen.gang)
    if (gang?.status !== 'Laeuft' && !(gang?.nurFertig && gang.status !== 'Fertig' && gang.status !== 'Entfallen')) { setMeldung({ tone: 'warning', title: `${eigen.nummer}: ${eigen.wo} läuft nicht mehr.`, text: `Nicht gemeldet: ${eigen.text}.` }); return }
    setWahl(eigen.gang)
    setEingabe(eigen.eingabe)
    if (eigen.anzahl) { setTopf(eigen.topf); setAnzahl(eigen.anzahl); setSchritt('abweichung'); richte('menge') }
  }
  const scanne1 = (was: string) => {
    const code = was.trim()
    if (!code) return
    setMeldung(null)
    setCode('')
    if (MATERIAL.test(code)) { scanneMaterial(code); return }
    setPerson('')
    void wechsle(code)
  }
  const vonRoute = useEffectEvent((was: string) => scanne1(was))
  useEffect(() => {
    if (!vonAussen) return
    const uhr = window.setTimeout(() => vonRoute(vonAussen), 0)
    return () => window.clearTimeout(uhr)
  }, [vonAussen])
  useEffect(() => {
    const ctrl = new AbortController()
    getGruende(ctrl.signal).then(setGruende, () => undefined)
    return () => ctrl.abort()
  }, [])
  useEffect(() => {
    const ctrl = new AbortController()
    getVorrat(platz, ctrl.signal).then(setVorrat, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Arbeitsvorrat nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [platz, stand])

  const gebucht = async (m: Rueckmeldung, schon: boolean, nummer: string | null) => {
    setStand((s) => s + 1)
    const bleibt = m.art === 'Start' || m.art === 'RuestenFertig' || m.art === 'Teilmenge'
    const text = m.art === 'Fertig' ? `Fertig gemeldet: ${mengentext(m.zeilen?.reduce((s, z) => ({ ...s, [z.topf.toLowerCase()]: s[z.topf.toLowerCase() as keyof typeof s] + z.menge }), { gut: 0, ausschuss: 0, nacharbeit: 0, klaerung: 0 }) ?? { gut: 0, ausschuss: 0, nacharbeit: 0, klaerung: 0 }) || '0 Stück'}.` : GEMELDET[m.art] ?? 'Gebucht.'
    setMeldung({ tone: m.art === 'Unterbrechung' || m.art === 'Stoerung' ? 'information' : 'positive', title: nummer ? `${nummer}: ${text}` : text, text: schon ? 'Die Meldung war schon angekommen und zählt nur einmal.' : undefined })
    // Der Fokus geht zurück zum Scannen: Ein zweites Enter meldet nichts.
    if (bleibt && nummer) await oeffne(nummer, 'scan')
    else { folge.current++; zeige(null); setPerson(''); richte('scan') }
  }
  const schicke = async (m: Rueckmeldung) => {
    if (laeuft) return
    const n = folge.current
    const nummer = a?.arbeitsgaenge.some((x) => x.id === m.arbeitsgang) ? a.nummer : null
    setLaeuft(true)
    setMeldung(null)
    setFehler({})
    try {
      const r = await melde(m)
      warte(null)
      if (m.zeilen) { zuletztGebucht.current = m.arbeitsgang; setLiegen((x) => (x?.gang === m.arbeitsgang ? null : x)) }
      if (n === folge.current) await gebucht(m, r.schongebucht, nummer)
      else setStand((s) => s + 1)
    } catch (e) {
      if (ungewiss(e)) warte({ m })
      else {
        warte(null)
        const felder = e instanceof ApiError ? e.fields : {}
        const hier = 'mehrgrund' in felder || 'materialgrund' in felder || 'person' in felder || 'dauerMin' in felder
        setFehler(felder)
        if (!hier) setMeldung({ tone: 'negative', title: 'Nicht gebucht.', text: Object.values(felder).join(' ') || fehlertext(e) })
        // Jemand anderes hat gemeldet: den neuen Stand zeigen, ohne dass ein Enter ihn gleich bucht.
        if (e instanceof ApiError && e.status === 409 && nummer && n === folge.current) await oeffne(m.karte === undefined ? nummer : `FA${nummer}-${String(m.karte).padStart(2, '0')}`, 'scan', platz, true)
      }
    }
    setLaeuft(false)
  }
  const sende = (art: Meldungsart, teil: Partial<Rueckmeldung> = {}) => {
    if (!g || wartend) return
    void schicke({ schluessel: neuerSchluessel(), arbeitsgang: g.id, stand: g.version, art, ...(scan?.karte == null ? {} : { karte: scan.karte }), ...(g.personErfassen && person.trim() ? { person: person.trim() } : {}), ...teil })
  }
  const sendeMenge = (art: 'Fertig' | 'Teilmenge', gutmenge = gut) => {
    if (!Number.isInteger(gutmenge) || gutmenge < 0) { setFehler({ gut: 'Bitte eine ganze Zahl ab 0.' }); richte('menge'); return }
    const dauer = eingabe.dauer.trim() ? parseNumber(eingabe.dauer) : undefined
    if (dauer !== undefined && Number.isNaN(dauer)) { setFehler({ dauerMin: 'Bitte die Minuten als Zahl.' }); return }
    sende(art, { zeilen: [...(gutmenge > 0 ? [{ topf: 'Gut' as const, menge: gutmenge }] : []), ...eingabe.weitere], ...(eingabe.mehrgrund.trim() ? { mehrgrund: eingabe.mehrgrund.trim() } : {}), ...(eingabe.materialgrund.trim() ? { materialgrund: eingabe.materialgrund.trim() } : {}), ...(dauer === undefined ? {} : { dauerMin: dauer }) })
  }
  /** Den Text sofort lesen: Setzt die Seite währenddessen den Fokus, stellt React das Feld auf den alten Wert zurück, bevor es die Änderung ausrechnet. */
  const tippe = (feld: 'gut' | 'dauer' | 'mehrgrund' | 'materialgrund', wert: string) => setEingabe((x) => ({ ...x, [feld]: wert }))
  const nimmAbweichung = (grund: string) => {
    const n = parseNumber(anzahl)
    if (!Number.isInteger(n) || n < 1) { setFehler({ anzahl: 'Bitte eine ganze Zahl ab 1.' }); richte('menge'); return }
    setEingabe((e) => ({ ...e, weitere: [...e.weitere.filter((z) => z.topf !== topf || z.grund !== grund), { topf, menge: n + (e.weitere.find((z) => z.topf === topf && z.grund === grund)?.menge ?? 0), grund }] }))
    setSchritt('haupt')
    setFehler({})
    richte('haupt')
  }
  const legeZurueck = (x: Fertigungsauftrag) => {
    const q = quellen(x).find((y) => y.key === quelle)
    if (!q || wartend || laeuft) return
    const felder = q.e.restart === 'platte' ? (['laengeMm', 'breiteMm', 'dickeMm'] as const) : q.e.restart === 'stange' ? (['laengeMm'] as const) : (['menge'] as const)
    const werte: Partial<Record<keyof Restform, number>> = {}
    const falsch: Record<string, string> = {}
    for (const f of felder) {
      const n = rest[f].trim() ? parseNumber(rest[f]) : Number.NaN
      if (n > 0) werte[f] = n
      else falsch[f] = 'Bitte eine Zahl über 0.'
    }
    if (Object.keys(falsch).length > 0) { setFehler(falsch); richte('material'); return }
    // Das Fenster muss im Klick aufgehen; die Adresse bekommt es nach dem Buchen.
    void bucheMaterial({ art: 'rest', nummer: x.nummer, r: { schluessel: neuerSchluessel(), ...(q.e.charge ? { charge: q.e.charge } : { material: q.m.id }), ...werte } }, window.open('', '_blank'))
  }
  const nimmZurueck = async (x: Fertigungsauftrag, e: Einsatz) => {
    if (wartend || laeuft) return
    const was = e.art === 'Rest' ? `Rest ${e.restcharge ?? ''}`.trim() : e.charge ? `Charge ${e.charge}` : 'Zuordnung'
    let grund: string | undefined
    let verbraucht: number | undefined
    if (x.schonGemeldet > 0) {
      if (e.art === 'Einsatz' && e.charge) {
        // Sonst stünden die fertigen Teile danach ohne Herkunft da.
        const n = await frageStueck({ titel: `Teile aus ${was}`, text: `Schon gemeldete Stück: ${formatNumber(x.schonGemeldet, 0)}. Wie viele davon sind aus ${was}? Ihr Material bleibt zugeordnet. 0, wenn die Charge nie verwendet wurde.`, aktion: 'Weiter', feld: `Stück aus ${was}`, ton: 'normal' }, x.schonGemeldet)
        if (n === null) return
        verbraucht = n
      }
      const g = await frageText({ titel: `${was} zurücknehmen`, text: 'Es sind schon Teile gemeldet. Der Grund steht im Protokoll.', aktion: 'Zurücknehmen', feld: 'Grund', maxLength: 500 })
      if (g === null) return
      grund = g
    } else if (e.art === 'Rest' && !(await bestaetige({ titel: `${was} zurücknehmen?`, text: 'Sein Aufkleber gilt danach nicht mehr.', aktion: 'Zurücknehmen' }))) return
    await bucheMaterial({ art: 'zurueck', nummer: x.nummer, id: e.id, k: { schluessel: neuerSchluessel(), ...(grund ? { grund } : {}), ...(verbraucht === undefined ? {} : { verbraucht, gemeldet: x.schonGemeldet }) } })
  }
  const druckeNach = (id: string) => { void (async () => { await druckeAufkleber(id, null); setMeldung(null); const s = await offen.current; if (s) await oeffne(kartencode(s), 'haupt', platz, true) })() }
  const nochmal = () => {
    if (!wartend || laeuft) return
    if ('m' in wartend) void schicke(wartend.m)
    else void bucheMaterial(wartend.b, wartend.b.art === 'rest' ? window.open('', '_blank') : null)
  }
  const zurueckZumAuftrag = () => { setSchritt('haupt'); setFehler({}); richte('haupt') }
  const oeffneMaterial = (m: Material | null) => { setZuordnung({ ...LEERE_ZUORDNUNG, material: m?.id ?? null, menge: m ? feldwert(m.offen) : '' }); setFehler({}); setSchritt('material'); richte('material') }
  const oeffneRest = (x: Fertigungsauftrag) => { const alle = quellen(x); waehleQuelle(alle.length === 1 ? alle[0] : undefined); setSchritt('rest'); richte('material') }
  const waehlePlatz = (nummer: string) => {
    setPlatz(nummer)
    merkePlatz(nummer)
    if (a) void wechsle(a.nummer, nummer)
  }
  const plaetze = vorrat?.plaetze ?? []
  const eintraege = [...plaetze.map((p) => ({ wert: p.nummer, text: `${p.nummer} ${p.bezeichnung}` })), ...(platz && vorrat && !plaetze.some((p) => p.nummer === platz) ? [{ wert: platz, text: platz }] : [])]
  const name = (schluessel: string | null | undefined) => gruende.find((x) => x.schluessel === schluessel)?.bezeichnung ?? schluessel ?? ''
  const meldbar = a?.status === 'Freigegeben' || a?.status === 'InArbeit' || a?.status === 'Fertig'
  const gesperrt = !a || !meldbar || Boolean(scan?.kartenfehler)
  const halt = (a?.halte.length ?? 0) > 0
  const andere = a?.arbeitsgaenge.filter((x) => x.id !== g?.id && x.status !== 'Fertig' && x.status !== 'Entfallen') ?? []
  const personfeld = g?.personErfassen ? (
    <label className="tw-rm-feld">Ihr Name<input className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={200} aria-invalid={fehler.person ? true : undefined} value={person} onChange={(e) => setPerson(e.target.value)} />{fehler.person ? <span className="tw-msg-error" role="alert">{fehler.person}</span> : null}</label>
  ) : null
  const aufkleberlink = (id: string) => <a className="tw-btn tw-rm-knopf" href={restaufkleberUrl(id)} target="_blank" rel="noreferrer" onClick={() => druckeNach(id)}>Aufkleber drucken</a>
  const restknopf = a && quellen(a).length > 0 ? <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft || wartend !== null} onClick={() => oeffneRest(a)}>Rest zurück</button> : null
  const formular = g !== undefined && !gesperrt
  return (
    <div className="tw-listpage tw-rm">
      <header className="tw-objhead">
        <h1 className="tw-objhead-title">Rückmelden</h1>
        <form className="tw-rm-scan" role="search" noValidate onSubmit={(e) => { e.preventDefault(); scanne1(code) }}>
          <label htmlFor="rm-code" className="tw-label">Karte scannen oder Nummer eintippen</label>
          <div className="tw-rm-scanzeile">
            <input ref={scanfeld} id="rm-code" className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={60} value={code} onChange={(e) => setCode(e.target.value)} />
            {kameraMoeglich() ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => setKamera(true)}>Kamera</button> : null}
          </div>
        </form>
        <div className="tw-field tw-rm-platz">
          <label htmlFor="rm-platz" className="tw-label">Arbeitsplatz</label>
          <div className="tw-control tw-control-select"><Auswahlliste id="rm-platz" wirktSofort leer="Alle" eintraege={eintraege} value={platz} onChange={(e) => waehlePlatz(e.target.value)} /></div>
        </div>
      </header>
      <div className="tw-listbody">
        {wartend ? <MessageStrip tone="warning" title="Keine Antwort vom Server." actions={<button type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft} onClick={nochmal}>Noch einmal senden</button>}>Die Meldung ist vielleicht angekommen. Noch einmal gesendet zählt sie trotzdem nur einmal.</MessageStrip> : null}
        {liegen && !laeuft && !wartend ? <MessageStrip tone="warning" title={`${liegen.nummer}: nicht gemeldet, ${liegen.text}.`} onClose={() => setLiegen(null)} actions={<button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setMeldung(null); void wechsle(liegen.code, platz, liegen) }}>Zurück zum Auftrag</button>}>{`${liegen.wo}. Die Zahlen stehen dort wieder im Feld.`}</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.aufkleber ? aufkleberlink(meldung.aufkleber) : undefined}>{meldung.text}</MessageStrip> : null}
        {a && scan ? (
          <section className="tw-card tw-rm-karte" aria-labelledby="rm-titel">
            <div className="tw-rm-kopf">
              <div>
                <h2 id="rm-titel" className="tw-rm-titel">{a.bezeichnung}</h2>
                <p><span className="tw-mono">{a.nummer}</span>{a.artikel ? ` · ${a.artikel}` : ''} · {stueck(a.menge)}{a.werkstoff ? ` · ${[a.werkstoff, a.masse].filter(Boolean).join(' ')}` : ''}</p>
              </div>
              <div className="tw-rm-zeichnung">
                {a.zeichnung ? <a className="tw-btn tw-rm-knopf" href={inhaltUrl(a.zeichnung.dokument, a.zeichnung.version, true)} target="_blank" rel="noreferrer">Zeichnung</a> : null}
                {fragen.typ && schritt === 'haupt' ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setFrageZu(null); setSchritt('frage') }}>Frage</button> : null}
                {a.index ? <p className="tw-rm-index"><span className="tw-label">Index</span>{a.index}</p> : null}
              </div>
            </div>
            {scan.kartenfehler ? <MessageStrip tone="negative" title="Diese Karte gilt nicht.">{scan.kartenfehler}</MessageStrip> : null}
            {meldbar ? null : <MessageStrip tone="warning" title={a.status === 'Angelegt' ? 'Der Auftrag ist noch nicht freigegeben.' : `Der Auftrag ist ${FERTIGUNGSSTATUS[a.status].text.toLowerCase()}.`}>Hier lässt sich nichts melden.</MessageStrip>}
            {a.halte.map((h, i) => <MessageStrip key={i} tone="warning" title="Angehalten.">{h.grund}</MessageStrip>)}
            {fragen.blatt && schritt === 'haupt' ? <Werkstattantworten key={a.nummer} fragen={fragen.blatt.rueckfragen} onGelesen={fragen.uebernimm} onAntworten={(r) => { setFrageZu(r); setSchritt('frage') }} /> : null}
            {scan.hinweis && (wahl ?? scan.naechster) === scan.naechster && !gesperrt ? <MessageStrip tone="information">{scan.hinweis}</MessageStrip> : null}
            {a.bemerkung ? <p className="tw-rm-bemerkung">{a.bemerkung}</p> : null}
            {a.neuerIndex && !gesperrt ? <MessageStrip tone="information" title={`Es gibt einen neuen Index ${a.neuerIndex}.`}>{`Die Arbeitsvorbereitung entscheidet. Bis dahin gilt ${a.index ?? 'der bisherige'}.`}</MessageStrip> : null}
            {a.materialhinweis && !gesperrt && schritt === 'haupt' ? <MessageStrip tone="warning" title={a.material.some((m) => m.chargenpflichtig && m.einsaetze.length === 0) ? 'Welche Charge ist im Einsatz?' : 'Material fehlt.'}>{a.materialhinweis}</MessageStrip> : null}
            {schritt === 'frage' && fragen.blatt && (fragen.typ || frageZu) ? (
              <Werkstattfrage key={frageZu?.id ?? 'neu'} auftrag={a.nummer} gang={g ? `${g.nummer} ${g.bezeichnung}` : null} typ={fragen.typ} belege={fragen.blatt.belege} zu={frageZu} scanIn={scanIn} onScan={scanne1} onZurueck={zurueckZumAuftrag}
                onGesendet={(r) => { fragen.uebernimm(r); setMeldung({ tone: 'positive', title: frageZu ? 'Antwort gesendet.' : 'Frage gesendet.', text: `${r.nummer} liegt bei ${r.zustaendig ?? r.rolle}. Die Antwort steht hier, sobald die Karte wieder gescannt ist.` }); zurueckZumAuftrag() }} />
            ) : null}
            {gesperrt ? null : schritt === 'material' ? <Zuordnungsformular a={a} form={zuordnung} fehler={fehler} laeuft={laeuft || wartend !== null} onForm={setZuordnung} onZurueck={zurueckZumAuftrag} onSenden={() => { const getippt = zuordnung.charge.trim(); const karte = scanIn(getippt); if (karte && !MATERIAL.test(karte)) scanne1(karte); else if (!getippt && !zuordnung.material) { setFehler({ charge: 'Bitte die Nummer vom Aufkleber eintippen oder scannen.' }); richte('material') } else ordne(getippt || undefined, zuordnung) }} />
              : schritt === 'rest' ? <Restformular a={a} quelle={quelle} form={rest} fehler={fehler} laeuft={laeuft || wartend !== null} onQuelle={(key) => { waehleQuelle(quellen(a).find((x) => x.key === key)); richte('material') }} onForm={setRest} onZurueck={zurueckZumAuftrag} onSenden={() => legeZurueck(a)} /> : null}
            {g && !gesperrt && schritt !== 'material' && schritt !== 'rest' && schritt !== 'frage' ? (
              <>
                <div className="tw-rm-gang">
                  <h3>{g.nummer} {g.bezeichnung}</h3>
                  <p>{[g.fremd ? 'außer Haus' : g.arbeitsplatz ? `${g.arbeitsplatz} ${g.platz ?? ''}`.trim() : null, `${stueck(g.offen)} offen`, mengentext(g.mengen) ? `gemeldet: ${mengentext(g.mengen)}` : null].filter(Boolean).join(' · ')}</p>
                  {g.programm || g.werkzeugliste || g.pruefmitteltyp ? (
                    <p>{[g.programm ? `Programm ${g.programm}` : null, g.werkzeugliste ? <Werkzeuglistenverweis key="wl" nummer={g.werkzeugliste} vorsatz="Werkzeugliste " /> : null, g.pruefmitteltyp ? `Prüfmittel ${g.pruefmitteltyp}` : null].filter(Boolean).map((x, i) => <Fragment key={i}>{i > 0 ? ' · ' : ''}{x}</Fragment>)}</p>
                  ) : null}
                  <p><StatusBadge tone={GANGSTATUS[g.status].tone}>{misst && g.phase ? `${PHASE[g.phase]} seit ${g.laeuftSeit ? seit(g.laeuftSeit) : ''}` : GANGSTATUS[g.status].text}</StatusBadge></p>
                </div>
                {schritt === 'haupt' ? (
                  <form className="tw-rm-form" noValidate onSubmit={(e) => { e.preventDefault(); const naechste = scanIn(person) ?? scanIn(eingabe.mehrgrund) ?? scanIn(eingabe.materialgrund); if (naechste) scanne1(naechste); else if (mengen && !halt) sendeMenge('Fertig') }}>
                    {mengen ? (
                      <div className="tw-rm-mengen">
                        <label className="tw-rm-feld">Gut<input ref={mengenfeld} className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" autoComplete="off" maxLength={9} aria-invalid={fehler.gut ? true : undefined} aria-describedby={fehlen > 0 ? 'rm-fehlen' : undefined} value={gutText} onChange={(e) => tippe('gut', e.target.value)} />{fehler.gut ? <span className="tw-msg-error" role="alert">{fehler.gut}</span> : null}</label>
                        {g.nurFertig ? <label className="tw-rm-feld">Minuten (freiwillig)<input className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" autoComplete="off" maxLength={8} aria-invalid={fehler.dauerMin ? true : undefined} value={eingabe.dauer} onChange={(e) => tippe('dauer', e.target.value)} />{fehler.dauerMin ? <span className="tw-msg-error" role="alert">{fehler.dauerMin}</span> : null}</label> : null}
                        {eingabe.weitere.length > 0 ? <ul className="tw-list-plain tw-rm-weitere" aria-label="Abweichungen">{eingabe.weitere.map((z) => <li key={`${z.topf}${z.grund ?? ''}`}>{`${formatNumber(z.menge, 0)} ${TOPF[z.topf]}: ${name(z.grund)}`} <button type="button" className="tw-link" aria-label={`${TOPF[z.topf]} ${name(z.grund)} entfernen`} onClick={() => { setEingabe((x) => ({ ...x, weitere: x.weitere.filter((y) => y !== z) })); richte('haupt') }}>Entfernen</button></li>)}</ul> : null}
                        {fehlen > 0 ? <p id="rm-fehlen" className="tw-rm-weitere"><span className="tw-dringend">{`${formatNumber(fehlen, 0)} fehlen`}</span>{` zu ${formatNumber(ziel, 0)} guten.`}</p> : null}
                        {zuViel || fehler.mehrgrund ? <label className="tw-rm-feld tw-rm-breit">{`Offen sind nur ${stueck(g.offen)}. Warum mehr?`}<input className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={500} aria-invalid={fehler.mehrgrund ? true : undefined} value={eingabe.mehrgrund} onChange={(e) => tippe('mehrgrund', e.target.value)} />{fehler.mehrgrund ? <span className="tw-msg-error" role="alert">Bitte den Grund angeben.</span> : null}</label> : null}
                        {fehler.materialgrund || eingabe.materialgrund ? <label className="tw-rm-feld tw-rm-breit">Woraus sind die übrigen?<input className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={500} aria-invalid={fehler.materialgrund ? true : undefined} value={eingabe.materialgrund} onChange={(e) => tippe('materialgrund', e.target.value)} />{fehler.materialgrund ? <span className="tw-msg-error" role="alert">{fehler.materialgrund}</span> : null}</label> : null}
                      </div>
                    ) : null}
                    {personfeld}
                    <div className="tw-rm-knoepfe">
                      {mengen ? <button ref={hauptknopf} type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" disabled={laeuft || halt || wartend !== null}>Fertig</button>
                        : <button ref={hauptknopf} type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" disabled={laeuft || halt || wartend !== null} onClick={() => sende('Start')}>{g.status === 'Unterbrochen' ? 'Weiter' : 'Start'}</button>}
                      {mengen && !halt ? <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => { setTopf('Ausschuss'); setAnzahl('1'); setSchritt('abweichung'); richte('menge') }}>Abweichung</button> : null}
                      {mengen && !halt && summe < g.offen ? <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft || wartend !== null} onClick={() => sendeMenge('Teilmenge')}>Teilmenge, läuft weiter</button>
                        : misst && g.phase === 'Ruesten' && !halt ? <button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft || wartend !== null} onClick={() => sende('RuestenFertig')}>Rüsten fertig</button> : null}
                      {misst ? <><button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft || wartend !== null} onClick={() => setSchritt('unterbrechen')}>Unterbrechen</button><button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft || wartend !== null} onClick={() => setSchritt('stoerung')}>Störung</button></> : null}
                      {restknopf}
                      {(g.werkzeugliste || g.programm) && darf('werkzeuge.ruesten.buchen') ? <a className="tw-btn tw-rm-knopf" href={hrefFor({ page: 'ruesten', code: `${a.nummer}/${g.nummer}` })}>Werkzeuge rüsten</a> : null}
                    </div>
                  </form>
                ) : schritt === 'abweichung' ? (
                  <div className="tw-rm-form" role="group" aria-label="Abweichung">
                    <fieldset className="tw-rm-toepfe"><legend>Was ist mit den Teilen?</legend>
                      {(['Ausschuss', 'Nacharbeit', 'Klaerung'] as const).map((t) => <label key={t} className="tw-rm-topf"><input type="radio" name="rm-topf" checked={topf === t} onChange={() => setTopf(t)} />{t === 'Klaerung' ? 'Unklar' : TOPF[t]}</label>)}
                    </fieldset>
                    <label className="tw-rm-feld">Stück<input ref={mengenfeld} className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" autoComplete="off" maxLength={9} aria-invalid={fehler.anzahl ? true : undefined} value={anzahl} onFocus={(e) => e.target.select()} onChange={(e) => setAnzahl(e.target.value)} />{fehler.anzahl ? <span className="tw-msg-error" role="alert">{fehler.anzahl}</span> : null}</label>
                    <p className="tw-rm-frage">Grund antippen:</p>
                    <div className="tw-rm-knoepfe"><Gruende gruende={gruende} art={topf} laeuft={laeuft} onWahl={nimmAbweichung} /><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={() => { setSchritt('haupt'); setFehler({}); richte('haupt') }}>Zurück</button></div>
                  </div>
                ) : (
                  <div className="tw-rm-form" role="group" aria-label={schritt === 'stoerung' ? 'Störung' : 'Unterbrechen'}>
                    {mengen && !halt && ungemeldet ? <MessageStrip tone="warning" title="Noch nicht gemeldet." actions={<button type="button" className="tw-btn tw-rm-knopf" disabled={laeuft || wartend !== null} onClick={() => { setSchritt('haupt'); sendeMenge('Teilmenge', getippt) }}>Als Teilmenge melden</button>}>{`${eingetragen}. ${schritt === 'stoerung' ? 'Eine Störung' : 'Das Unterbrechen'} meldet keine Stückzahl.`}</MessageStrip> : null}
                    <p className="tw-rm-frage">{schritt === 'stoerung' ? 'Was ist gestört?' : 'Warum unterbrechen?'}</p>
                    <div className="tw-rm-knoepfe"><Gruende gruende={gruende} art={schritt === 'stoerung' ? 'Stoerung' : 'Unterbrechung'} laeuft={laeuft || wartend !== null} onWahl={(grund) => sende(schritt === 'stoerung' ? 'Stoerung' : 'Unterbrechung', { grund })} /><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={() => { setSchritt('haupt'); richte('haupt') }}>Zurück</button></div>
                  </div>
                )}
                {andere.length > 0 && schritt === 'haupt' ? (
                  <details className="tw-rm-andere"><summary>Anderer Arbeitsgang</summary>
                    <ul className="tw-list-plain">{andere.map((x) => <li key={x.id}><button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setLiegen((alt) => liegenGeblieben() ?? alt); setWahl(x.id); setEingabe(LEER); setFehler({}); richte('haupt') }}>{`${x.nummer} ${x.bezeichnung}`}</button></li>)}</ul>
                  </details>
                ) : null}
              </>
            ) : null}
            {!gesperrt && schritt === 'haupt' ? <Materialstand a={a} laeuft={laeuft || wartend !== null} zuruecknehmbar={a.schonGemeldet === 0 || darf('fertigung.rueckmeldung.korrigieren')} onEintippen={() => oeffneMaterial(null)} onOhneCharge={oeffneMaterial} onZurueck={(e) => void nimmZurueck(a, e)} onAufkleber={(e) => aufkleberlink(e.id)} rest={formular || !restknopf ? null : <div className="tw-rm-knoepfe">{restknopf}</div>} /> : null}
          </section>
        ) : (
          <section className="tw-card" aria-labelledby="rm-vorrat">
            <header className="tw-card-head"><h2 id="rm-vorrat" className="tw-card-title">{platz ? `Als Nächstes an ${platz}` : 'Arbeitsvorrat'}</h2></header>
            {!platz ? <p className="tw-card-section tw-muted">Oben den Arbeitsplatz wählen, dann steht hier, was als Nächstes dran ist. Scannen geht auch ohne.</p>
              : vorrat && vorrat.zeilen.length === 0 ? <p className="tw-card-section tw-muted">An diesem Arbeitsplatz ist nichts offen.</p> : null}
            {platz && vorrat && vorrat.zeilen.length > 0 ? (
              <ul className="tw-list-plain tw-rm-vorrat">
                {vorrat.zeilen.map((z) => (
                  <li key={z.gang}>
                    <button type="button" className="tw-rm-zeile" onClick={() => scanne1(z.nummer)}>
                      <span className="tw-rm-zeilentitel"><strong>{z.bezeichnung}</strong><span>{[z.nummer, mitIndex(z.artikel, z.index), `${z.gangnummer} ${z.gangbezeichnung}`].filter(Boolean).join(' · ')}</span></span>
                      <span className="tw-rm-zeilenende">{stueck(z.offen)}<span>{z.endtermin ? `bis ${formatDate(z.endtermin)}` : 'ohne Termin'}{z.ueberfaellig ? <>, <span className="tw-dringend">überfällig</span></> : null}</span></span>
                      {z.halt ? <StatusBadge tone="negative">Halt</StatusBadge> : z.status === 'Offen' ? null : <StatusBadge tone={GANGSTATUS[z.status].tone}>{z.laeuftSeit ? `Läuft seit ${seit(z.laeuftSeit)}` : GANGSTATUS[z.status].text}</StatusBadge>}
                    </button>
                  </li>
                ))}
              </ul>
            ) : null}
          </section>
        )}
      </div>
      {kamera ? <Kamerascan onAbbruch={() => setKamera(false)} onCode={(c) => { setKamera(false); scanne1(c) }} /> : null}
    </div>
  )
}
