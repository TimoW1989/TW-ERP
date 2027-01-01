import { useCallback, useEffect, useEffectEvent, useState } from 'react'
import { Aenderungen } from '../components/Aenderungen'
import { Fehlliste } from '../components/angebot/Fehlliste'
import { Abgleichkarte } from '../components/auftrag/Abgleichkarte'
import { Aenderungskarte } from '../components/auftrag/Aenderungskarte'
import { Antragskarte } from '../components/auftrag/Antragskarte'
import { Bestaetigungskarte, Offenkarte, Summenkarte, Terminlastkarte } from '../components/auftrag/Auftragskarten'
import { Auftragspositionen, type Feldsprung } from '../components/auftrag/Auftragspositionen'
import { Fertigungsstand } from '../components/auftrag/Fertigungsstand'
import { Lieferkarte } from '../components/auftrag/Lieferkarte'
import { Pruefzeilen } from '../components/auftrag/Pruefliste'
import { Abrufkarte, abrufbareWaren, Rahmenkarte, Rahmenliste } from '../components/auftrag/Rahmenkarten'
import { Zuletztkarte } from '../components/auftrag/Zuletztkarte'
import { Terminverlauf } from '../components/auftrag/Terminverlauf'
import { Auswahlliste } from '../components/Auswahlliste'
import { Card } from '../components/Card'
import { Dateiannahme } from '../components/dokumente/Dateiannahme'
import { Dokumentekarte } from '../components/dokumente/Dokumentekarte'
import { Field, fieldAria } from '../components/Field'
import { Menueknopf } from '../components/Menueknopf'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Rueckfragenkarte } from '../components/Rueckfragenkarte'
import { StatusBadge } from '../components/StatusBadge'
import { fehlerImFormular, type Feldfehler } from '../lib/angebot'
import { ApiError, fehlertext, type FehlendeAngabe } from '../lib/api'
import {
  abrufformular, abrufziel, auftragsbezug, AUFTRAGSSTATUS, BESTELLART, bestaetigeAuftrag, bestellungText, createAuftrag, deleteAuftrag, doppelhinweis, entferneAbweichung, fehlertextGesamt, formularAus, freigabezeilen, formularZuEingabe, getAuftrag, getAuftragAenderungen, getAuftragsstamm, getBestellnummer, getLaufendeRahmen, gibFrei, gibZurueck, haltAbweichungFest, klaere, legeErneutVor, LEERES_FORMULAR, naechsterWartender,
  neuePosition, ordneArtikelZu, passendeRahmen, RAHMENSTATUS, rechne, rechneAbruf, rechneNeu, restText, sageTermineZu, updateAuftrag, verfehlteTermine, vorschauUrl, WARTESTELLE, zusagenAus, type Abweichung, type AbweichungEingabe, type Auftrag, type AuftragFormular, type Bestellart, type Bestellnummertreffer, type Einheit, type KlaerungEingabe, type OffenerPunkt, type Rahmenzeile, type Zusagen, type Terminvorschlag,
  verwirfVorschlag, vorschlagNuetzt, vorschlagstitel, zusagenZuVorschlag,
} from '../lib/auftrag'
import { aenderbar, auftragAenderbar, lieferbar, setzeHalt } from '../lib/auftragAenderung'
import { getVorlage, mitPositionen, positionenAusVorlage, vorlagenhinweise, vorlagentitel, type Auftragsvorlage, type Bestelltesteil } from '../lib/auftragTermine'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, isoDate } from '../lib/datum'
import { getDokumentstamm, inhaltUrl, legeAlle, type Dokumentstamm } from '../lib/dokumente'
import { fokussiereFeld, mitFehlerfokus } from '../lib/fokus'
import { parseNumber } from '../lib/format'
import type { Objektfrage } from '../lib/objektfragen'
import { AUFTRAGSPROTOKOLL } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'
import { bestaetige, frageText } from '../lib/rueckfrage'
import { meldeNachWechsel, schliesseSeitenmeldung } from '../lib/seitenmeldung'
import { useFormular, useUngesichert } from '../lib/ungesichert'

interface Meldung { tone: Tone; title: string; text: string; neuLaden?: boolean; pdf?: string; naechster?: string; fehlend?: readonly FehlendeAngabe[] }
type Kopffeld = 'abrufnummer' | 'abrufgrund' | 'laufzeitVon' | 'laufzeitBis' | 'bestellnummer' | 'bestelldatum' | 'eingang' | 'besteller' | 'doppelgrund' | 'ansprechpartner' | 'ansprechpartnerEMail' | 'zahlungsbedingung' | 'lieferbedingung' | 'eingangsgrund'
const KEINE: readonly number[] = []
const BESTELLARTEN = (Object.keys(BESTELLART) as Bestellart[]).map((wert) => ({ wert, text: BESTELLART[wert] }))
const RECHENPAUSE_MS = 250
/** So oft und nach so langer Pause sieht die Seite nach, ob aus der Entscheidung ein Vorschlag geworden ist. */
const VORSCHLAG_MS = [500, 1000, 2000, 4000]
const pdfUrl = (a: Auftrag) => { const b = a.bestaetigungen[0]?.beleg; return b ? inhaltUrl(b.dokument, b.version, true) : undefined }

/**
 * Auftrag anlegen (VA01, mit `partner`, `vorlage` oder `abruf` statt `nummer`; mit `rahmen` einen Rahmen, VA41), ändern (VA02) und anzeigen (VA03). Bis zur Bestätigung ändert man ihn direkt, danach über einen Änderungsantrag. Die Arbeitsvorbereitung sagt hier
 * die Versandtermine zu und sieht keine Preise.
 */
/** Was am Feld falsch ist; ohne Feldangabe die Meldung selbst. */
const eingabefehler = (e: ApiError) => Object.values(e.fields).join(' ') || fehlertext(e)

export function AuftragPage({ nummer, partner, vorlage, abruf, abrufposition, rahmen: alsRahmen = false, nurAnzeigen, liefern, onOpen }: { nummer?: string; partner?: string; vorlage?: string; /** Rahmen, aus dem abgerufen wird. */ abruf?: string; abrufposition?: number; rahmen?: boolean; nurAnzeigen?: boolean; liefern?: boolean; onOpen: (r: Route) => void }) {
  const darf = useDarf()
  const neu = nummer === undefined
  const [a, setA] = useState<Auftrag | null>(null)
  const { form, setForm, laden, geaendert } = useFormular<AuftragFormular>(() => LEERES_FORMULAR)
  const erfasst = a?.status === 'Erfasst' && !nurAnzeigen
  const nurLesen = !erfasst || !darf(neu ? 'auftrag.auftrag.anlegen' : 'auftrag.auftrag.aendern')
  const preise = darf('auftrag.preis.sehen')
  const bestaetigen = darf('auftrag.auftrag.bestaetigen') && !nurAnzeigen
  const [zusagen, setZusagen] = useState<Zusagen>({})
  const [dateien, setDateien] = useState<File[]>([])
  const freigeben = useUngesichert((geaendert && !nurLesen) || Object.keys(zusagen).length > 0 || dateien.length > 0)
  const [einheiten, setEinheiten] = useState<Einheit[]>([])
  const [dokumentstamm, setDokumentstamm] = useState<Dokumentstamm | null>(null)
  const [doppelt, setDoppelt] = useState<Bestellnummertreffer[]>([])
  const [vorschau, setVorschau] = useState<{ form: AuftragFormular; antwort: Auftrag | null; gesendet: number[]; fehler: string | null } | null>(null)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [sprung, setSprung] = useState<Feldsprung | null>(null)
  const [stand, setStand] = useState(0)
  const [aendert, setAendert] = useState(false)
  /** Hochzählen lädt die Rückfragen neu. */
  const [fragen, setFragen] = useState(0)
  const [liefert, setLiefert] = useState(false)
  /** Termin aus einer Rückfrage, der gerade übernommen wird. */
  const [vorschlag, setVorschlag] = useState<Terminvorschlag | null>(null)
  /** Übernommene Vorlagen, solange ihr Hinweis offen ist; `ausAuftrag` bleibt für das Protokoll. */
  const [uebernommen, setUebernommen] = useState<Auftragsvorlage[]>([])
  const [ausAuftrag, setAusAuftrag] = useState<string | null>(null)
  const [abweichend, setAbweichend] = useState<{ position: number; folge: number } | null>(null)

  const uebernimm = useCallback((x: Auftrag, mitLeererZeile = false) => {
    const f = x.art === 'Abruf' && !x.nummer ? abrufformular(x) : formularAus(x)
    setA(x)
    laden(mitLeererZeile && x.art !== 'Abruf' ? { ...f, positionen: [neuePosition('Artikel')] } : f)
    setVorschau(null)
    setFehler({})
    setZusagen({})
    setAendert(false)
    setLiefert(false)
    setVorschlag(null)
  }, [laden])
  /** Positionen eines früheren Auftrags in das neue Formular; gerechnet wird mit der nächsten Änderung wie bei jeder Eingabe. */
  const nimmAuf = useCallback((v: Auftragsvorlage) => {
    setForm((f) => mitPositionen(f, positionenAusVorlage(v.neu)))
    setUebernommen((alt) => [...alt, v])
    setAusAuftrag((alt) => alt ?? v.auftrag)
  }, [setForm])
  const zuDenWaren = useEffectEvent((rahmen: string) => { meldeNachWechsel('Bitte die Ware wählen.', `Rahmen ${rahmen} hat mehrere; „Abruf“ steht daneben.`); onOpen({ page: 'auftrag', nummer: rahmen, rahmen: true }) })
  useEffect(() => {
    const ctrl = new AbortController()
    const holen = abruf !== undefined ? rechneAbruf(abruf, abrufposition, ctrl.signal).then((x) => { uebernimm(x); setSprung({ position: x.positionen[0]?.nummer ?? 0, feld: 'menge', folge: 1 }) })
      : vorlage !== undefined ? getVorlage(vorlage, undefined, ctrl.signal).then((v) => { uebernimm(v.neu, true); setUebernommen([]); nimmAuf(v) })
      : nummer === undefined ? rechneNeu({ partner: partner ?? null, ...(alsRahmen ? { art: 'Rahmen' } : {}) }, ctrl.signal).then((x) => uebernimm(x, true))
        : getAuftrag(nummer, ctrl.signal).then((x) => { uebernimm(x); if (liefern && auftragAenderbar(x) && !x.halt && x.positionen.some(lieferbar)) setLiefert(true) })
    holen.catch(
      (e: unknown) => { if (ctrl.signal.aborted) return; if (abruf !== undefined && e instanceof ApiError && e.fields.rahmenposition && abrufposition === undefined) { zuDenWaren(abruf); return } setMeldung({ tone: 'negative', title: abruf !== undefined ? `Kein Abruf aus Rahmen ${abruf}.` : nummer === undefined ? 'Für diesen Kunden geht kein Auftrag.' : e instanceof ApiError && e.status === 404 ? `Den Auftrag ${nummer} gibt es nicht.` : 'Auftrag nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [nummer, partner, vorlage, abruf, abrufposition, alsRahmen, liefern, stand, uebernimm, nimmAuf])
  useEffect(() => {
    const ctrl = new AbortController()
    if (!nurLesen || aendert) getAuftragsstamm(ctrl.signal).then((s) => setEinheiten(s.einheiten), () => undefined)
    if (!nurLesen && neu) getDokumentstamm(ctrl.signal).then(setDokumentstamm, () => undefined)
    return () => ctrl.abort()
  }, [nurLesen, neu, aendert])

  const eingabe = (f: AuftragFormular, nurFertige = false) => formularZuEingabe(f, a?.version ?? 0, partner ?? a?.partner ?? null, nurFertige)
  // Jede Änderung rechnet der Server mit derselben Regel wie beim Sichern. Beim Sichern ruht das Rechnen: Es käme sonst mit der eben abgelösten Version an (409).
  const starteRechnen = useEffectEvent((signal: AbortSignal) => {
    const { eingabe: e, fehler: hier, plaetze } = eingabe(form, true)
    const ohne = (text: string) => setVorschau((alt) => ({ form, antwort: alt?.antwort ?? null, gesendet: alt?.gesendet ?? [], fehler: text }))
    if (!a) return
    if (Object.keys(hier).length > 0) { ohne(fehlertextGesamt(hier, form.positionen)); return }
    void (neu ? rechneNeu(e, signal) : rechne(a, e, signal)).then((antwort) => setVorschau({ form, antwort, gesendet: plaetze.map((i) => form.positionen[i]?.key ?? 0), fehler: null }), (x: unknown) => {
      if (!signal.aborted) ohne(x instanceof ApiError && Object.keys(x.fields).length > 0 ? fehlertextGesamt(fehlerImFormular(x.fields, plaetze), form.positionen) : fehlertext(x))
    })
  })
  useEffect(() => {
    if (!a || nurLesen || !geaendert || laeuft) return
    const ctrl = new AbortController()
    const uhr = setTimeout(() => starteRechnen(ctrl.signal), RECHENPAUSE_MS)
    return () => { clearTimeout(uhr); ctrl.abort() }
  }, [a, form, geaendert, nurLesen, laeuft])
  const gerechnet = geaendert && !nurLesen ? vorschau : null
  const zeige = gerechnet?.antwort ?? a
  const rechnet = geaendert && !nurLesen && vorschau?.form !== form

  // Doppelte Bestellnummer schon beim Eintippen sagen, nicht erst beim Sichern.
  const kunde = a?.partner ?? null
  const bestellnummer = form.bestellnummer.trim()
  const ware = form.art === 'Abruf' ? form.positionen.find((p) => p.ausRahmen) : undefined
  const [abrufmenge, abruftag] = [ware?.menge ?? '', ware?.wunschtermin ?? '']
  const { rahmen: ausRahmen, rahmenposition, abrufnummer } = form
  useEffect(() => {
    if (nurLesen || !kunde || !(bestellnummer || ausRahmen)) return
    const ctrl = new AbortController()
    const uhr = setTimeout(() => { getBestellnummer(kunde, bestellnummer, nummer ?? null, ctrl.signal, ausRahmen ? { rahmen: ausRahmen, rahmenposition, abrufnummer, menge: parseNumber(abrufmenge) || null, tag: abruftag } : undefined).then(setDoppelt, () => undefined) }, RECHENPAUSE_MS)
    return () => { clearTimeout(uhr); ctrl.abort() }
  }, [kunde, bestellnummer, nummer, nurLesen, ausRahmen, rahmenposition, abrufnummer, abrufmenge, abruftag])
  const treffer = bestellnummer || ausRahmen ? doppelt[0] : undefined

  // Ein laufender Rahmen des Kunden hat den vereinbarten Preis: beim neuen Auftrag gleich zeigen.
  const istRahmen = (a?.art ?? (alsRahmen ? 'Rahmen' : 'Auftrag')) === 'Rahmen'
  const wort = istRahmen ? 'Rahmen' : 'Auftrag'
  const [laufende, setLaufende] = useState<Rahmenzeile[]>([])
  const rahmenkunde = neu && a?.art === 'Auftrag' ? kunde : null
  useEffect(() => {
    if (!rahmenkunde) return
    const ctrl = new AbortController()
    getLaufendeRahmen(rahmenkunde, ctrl.signal).then(setLaufende, () => undefined)
    return () => ctrl.abort()
  }, [rahmenkunde])

  const melde = (e: unknown, titel: string) => setMeldung({ tone: 'negative', title: titel, text: fehlertext(e), neuLaden: !neu && e instanceof ApiError && e.status === 409, fehlend: e instanceof ApiError ? e.fehlend : [] })
  /** Eine Aktion zur Zeit; ein zweiter Klick zählt nicht. */
  const einmal = async (tu: () => Promise<void>) => {
    if (laeuft) return
    setLaeuft(true)
    try { await tu() } finally { setLaeuft(false) }
  }
  /** Preis oder Index im Rahmen sind neu: Erst ausdrückliches Sichern übernimmt sie in den Abruf. */
  const neuerRahmen = Boolean(erfasst && !nurLesen && a?.offen.some((o) => o.feld === 'rahmenstand'))
  /** Sichert oder legt an; null, wenn etwas nicht stimmt (Fehler und Meldung stehen dann da). */
  const sichere = async (auchUnveraendert = false): Promise<Auftrag | null> => {
    if (!a) return null
    if (!neu && ((!geaendert && !auchUnveraendert) || nurLesen)) return a
    const { eingabe: e, fehler: hier, plaetze } = eingabe(form)
    const falsch = (f: Feldfehler) => {
      mitFehlerfokus(() => setFehler(f))
      setMeldung({ tone: 'negative', title: neu ? 'Nicht angelegt.' : 'Nicht gesichert.', text: fehlertextGesamt(f, form.positionen) })
    }
    if (Object.keys(hier).length > 0) { falsch(hier); return null }
    try {
      const x = neu ? await createAuftrag(ausAuftrag ? { ...e, vorlage: ausAuftrag } : e) : await updateAuftrag(a, e)
      if (!neu) uebernimm(x)
      return x
    } catch (x) {
      if (x instanceof ApiError && x.status === 400 && Object.keys(x.fields).length > 0) falsch(fehlerImFormular(x.fields, plaetze))
      else melde(x, neu ? 'Nicht angelegt.' : 'Nicht gesichert.')
      return null
    }
  }
  /** Nach dem Anlegen: Bestellung ablegen und zur Seite des Auftrags wechseln. */
  const wechsle = async (x: Auftrag, titel: string, text: string) => {
    const bilanz = dateien.length > 0 ? await legeAlle(auftragsbezug(x.nummer), dateien, { stamm: dokumentstamm, art: 'Bestellung' }) : null
    freigeben()
    meldeNachWechsel(titel, [bilanz?.fehler.length ? `Bestellung nicht abgelegt: ${bilanz.fehler.join(' ')} Bitte bei den Dokumenten noch einmal ablegen.` : '', text].filter(Boolean).join(' '))
    onOpen({ page: 'auftrag', nummer: x.nummer, ...(x.art === 'Rahmen' ? { rahmen: true } : {}) })
  }
  const sichern = () => einmal(async () => {
    if (nurLesen) return
    const x = await sichere(neuerRahmen)
    if (!x) return
    if (neu) { await wechsle(x, `${wort} ${x.nummer} angelegt.`, x.offen.length > 0 ? 'Was vor der Bestätigung noch fehlt, steht rechts.' : ''); return }
    schliesseSeitenmeldung()
    setMeldung({ tone: 'positive', title: `${wort} ${x.nummer} gesichert.`, text: '' })
  })
  const zusage = zeige && !geaendert ? zusagenAus(zeige.positionen, zusagen) : { zusagen: [], ohne: [] }
  const sageZu = () => einmal(async () => {
    if (!a) return
    const x = await sichere()
    if (!x) return
    const { zusagen: alle, ohne } = zusagenAus(x.positionen, zusagen)
    if (alle.length === 0) { setMeldung({ tone: 'information', title: 'Kein Termin zugesagt.', text: ohne.length > 0 ? `Für Position ${ohne.join(', ')} gibt es keinen Vorschlag; bitte den Termin eintragen.` : 'Alle Termine stehen schon.' }); return }
    try {
      const y = await sageTermineZu(x, alle, vorschlag?.rueckfrage)
      uebernimm(y)
      schliesseSeitenmeldung()
      setMeldung({ tone: ohne.length > 0 ? 'warning' : 'positive', title: alle.length === 1 ? 'Termin zugesagt.' : `${alle.length} Termine zugesagt.`, text: ohne.length > 0 ? `Position ${ohne.join(', ')} hat keinen Vorschlag; bitte den Termin eintragen.` : '', naechster: ohne.length > 0 ? undefined : await naechsterWartender(y.nummer) })
    } catch (e) {
      const felder = e instanceof ApiError ? Object.entries(e.fields) : []
      if (felder.length > 0) setMeldung({ tone: 'negative', title: 'Kein Termin zugesagt.', text: felder.map(([k, v]) => { const p = alle[Number(/\[(\d+)\]/.exec(k)?.[1])]?.position; return p ? `Position ${p}: ${v}` : v }).join(' ') })
      else melde(e, 'Kein Termin zugesagt.')
    }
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
  const bestaetigeNun = () => einmal(async () => {
    if (!bestaetigen || !erfasst) return
    const x = await sichere()
    if (!x) return
    if (x.offen.length > 0) {
      // Zusage oder Freigabe können gekommen sein, während die Seite offen stand.
      const frisch = neu ? null : await getAuftrag(x.nummer).catch(() => null)
      if (frisch && JSON.stringify(frisch.offen) !== JSON.stringify(x.offen)) {
        uebernimm(frisch)
        schliesseSeitenmeldung()
        setMeldung(frisch.offen.length > 0 ? { tone: 'negative', title: 'Noch nicht bestätigt.', text: '', fehlend: frisch.offen } : { tone: 'information', title: 'Es ist nichts mehr offen.', text: 'Termin oder Freigabe sind inzwischen da. Bitte prüfen und noch einmal bestätigen.' })
        return
      }
      if (neu) await wechsle(x, `${wort} ${x.nummer} angelegt, noch nicht bestätigt.`, 'Was noch fehlt, steht rechts.')
      else setMeldung({ tone: 'negative', title: 'Noch nicht bestätigt.', text: '', fehlend: x.offen })
      return
    }
    // Beim Anlegen liegt die Bestellung gleich noch nicht am Auftrag; das ist dann kein Hinweis.
    const pruefen = neu && dateien.length > 0 ? x.hinweise.filter((h) => !h.startsWith('Die Bestellung des Kunden liegt')) : x.hinweise
    const spaeter = verfehlteTermine(x)
    if (pruefen.length + spaeter.length > 0 && !(await bestaetige({
      titel: `${wort} ${x.nummer} bestätigen?`, text: istRahmen ? 'Danach stehen Mengen, Preise und Laufzeit fest.' : 'Danach stehen Preise und Termine fest.', aktion: 'Bestätigen', ton: 'normal',
      ...(spaeter.length > 0 ? { warnung: { titel: 'Später als vom Kunden gewünscht', zeilen: spaeter } } : {}), ...(pruefen.length > 0 ? { liste: { titel: 'Vorher prüfen', zeilen: pruefen } } : {}),
    }))) {
      if (neu) await wechsle(x, `${wort} ${x.nummer} angelegt, noch nicht bestätigt.`, '')
      return
    }
    try {
      const y = await bestaetigeAuftrag(x)
      const beleg = y.bestaetigungen[0]?.beleg
      const text = beleg ? `Das PDF ${beleg.demobeleg ? 'ist ein Demobeleg, gilt nicht und ' : ''}liegt bei den Dokumenten.` : 'Ohne PDF, weil Belegdruck oder Dokumente nicht installiert sind.'
      if (neu) { await wechsle(y, `${wort} ${y.nummer} angelegt und bestätigt.`, text); return }
      uebernimm(y)
      schliesseSeitenmeldung()
      setMeldung({ tone: 'positive', title: `${wort} ${y.nummer} bestätigt.`, text, pdf: pdfUrl(y) })
    } catch (e) {
      if (neu) await wechsle(x, `${wort} ${x.nummer} angelegt, noch nicht bestätigt.`, fehlertext(e))
      else melde(e, 'Nicht bestätigt.')
    }
  })
  const gebeFrei = () => einmal(async () => {
    if (!a || !(await bestaetige({ titel: `${a.art === 'Rahmen' ? 'Rahmen' : 'Auftrag'} ${a.nummer} freigeben?`, text: 'Danach lässt er sich bestätigen. Ändert sich ein Teil, ein Preis oder eine Bedingung, gilt die Freigabe nicht mehr.', aktion: 'Freigeben', ton: 'normal', liste: { titel: 'Grund für die Freigabe', zeilen: freigabezeilen(a) } }))) return
    try {
      const x = await gibFrei(a)
      uebernimm(x)
      setMeldung({ tone: 'positive', title: `${x.art === 'Rahmen' ? 'Rahmen' : 'Auftrag'} ${x.nummer} freigegeben.`, text: '' })
    } catch (e) { melde(e, 'Nicht freigegeben.') }
  })
  const gebeZurueck = () => einmal(async () => {
    if (!a) return
    const grund = await frageText({ titel: `Auftrag ${a.nummer} zurückgeben`, text: 'Der Vertrieb bekommt eine Aufgabe und sieht den Grund am Auftrag.', aktion: 'Zurückgeben', feld: 'Was muss sich ändern?', maxLength: 200 })
    if (grund === null) return
    try {
      const x = await gibZurueck(a, grund)
      uebernimm(x)
      setMeldung({ tone: 'information', title: `Auftrag ${x.nummer} zurückgegeben.`, text: 'Er liegt wieder beim Vertrieb.' })
    } catch (e) { melde(e, 'Nicht zurückgegeben.') }
  })
  const legeVor = () => einmal(async () => {
    if (!a) return
    try { uebernimm(await legeErneutVor(a)); setMeldung({ tone: 'positive', title: `Auftrag ${a.nummer} erneut vorgelegt.`, text: '' }) } catch (e) { melde(e, 'Nicht vorgelegt.') }
  })
  /** Gesicherter Stand für eine Aktion an einer Zeile; ungesicherte Eingaben gehen vorher mit. */
  const mitStand = async <T,>(tu: (x: Auftrag) => Promise<T>, sonst: T): Promise<T> => {
    let ergebnis = sonst
    await einmal(async () => { const x = await sichere(); if (x) ergebnis = await tu(x) })
    return ergebnis
  }
  const halteFest = (e: AbweichungEingabe) => mitStand<Feldfehler | null>(async (x) => {
    try { uebernimm(await haltAbweichungFest(x, e)); setMeldung(null); return null } catch (f) {
      if (f instanceof ApiError && f.status === 400) return Object.keys(f.fields).length > 0 ? f.fields : { laut: fehlertext(f) }
      melde(f, 'Abweichung nicht gesichert.')
      return {}
    }
  }, {})
  const entferne = (x: Abweichung) => mitStand(async (stand) => { try { uebernimm(await entferneAbweichung(stand, x.id ?? '')); setMeldung(null) } catch (e) { melde(e, 'Abweichung nicht entfernt.') } }, undefined)
  /** Klärungspunkte ändern weder Formular noch Zusagen; Eingetragenes bleibt stehen. */
  const klaereNun = async (e: KlaerungEingabe): Promise<string | null> => {
    let text: string | null = null
    await einmal(async () => {
      if (!a) return
      try { setA(await klaere(a, e)); setVorschau(null); setMeldung(null) } catch (f) {
        if (f instanceof ApiError && f.status === 400) text = eingabefehler(f)
        else { melde(f, 'Nicht gesichert.'); text = fehlertext(f) }
      }
    })
    return text
  }
  const ordneZu = (position: number, artikel: string, grund: string | null) => mitStand<string | null>(async (x) => {
    try {
      const stand = await ordneArtikelZu(x, position, artikel, grund)
      uebernimm(stand)
      setMeldung({ tone: 'positive', title: `Position ${position}: Artikel ${artikel} zugeordnet.`, text: '' })
      // Der Knopf ist weg; weiter geht es beim nächsten Teil ohne Artikel, sonst beim Termin dieser Zeile.
      const naechste = stand.positionen.find((p) => p.ohneArtikel)
      setSprung((s) => ({ position: naechste?.nummer ?? position, feld: naechste ? 'artikel' : zusagt ? 'termin' : 'wunschtermin', folge: (s?.folge ?? 0) + 1 }))
      return null
    } catch (e) {
      if (e instanceof ApiError && e.status === 400) return eingabefehler(e)
      melde(e, 'Artikel nicht zugeordnet.')
      return null
    }
  }, null)
  const loesche = () => einmal(async () => {
    if (!a || !(await bestaetige({ titel: `${wort} ${a.nummer} löschen?`, text: 'Das geht nur, solange er nicht bestätigt ist und keine Dokumente daran liegen. Die Nummer wird nicht noch einmal vergeben.', aktion: 'Löschen' }))) return
    try {
      await deleteAuftrag(a)
      freigeben()
      meldeNachWechsel(`${wort} ${a.nummer} gelöscht.`)
      onOpen({ page: 'auftraege', ...(istRahmen ? { rahmen: true } : {}) })
    } catch (e) { melde(e, 'Nicht gelöscht.') }
  })
  const setzeZurueck = async () => {
    if (a && (await bestaetige({ titel: neu ? 'Eingaben verwerfen?' : 'Änderungen zurücknehmen?', text: neu ? 'Das Formular ist danach wieder leer.' : 'Der Auftrag steht dann wieder wie zuletzt gesichert.', aktion: neu ? 'Verwerfen' : 'Zurücknehmen' }))) { uebernimm(a, neu); setUebernommen([]); setAusAuftrag(null); setDateien([]); setMeldung(null) }
  }
  /** Ein Teil aus „Zuletzt bestellt“. */
  const uebernimmTeil = (t: Bestelltesteil) => einmal(async () => {
    try { nimmAuf(await getVorlage(t.auftrag, t.position)); setMeldung(null) } catch (e) { melde(e, 'Nicht übernommen.') }
  })
  /** Halt für den ganzen Auftrag (`null`) oder eine Position; aufgehoben wird ohne Rückfrage. */
  const halte = (halt: boolean, position: number | null) => einmal(async () => {
    if (!a) return
    const wo = position === null ? `${wort} ${a.nummer}` : `Position ${position}`
    const grund = halt ? await frageText({ titel: `${wo} anhalten`, text: `Bis zum Aufheben lässt sich nichts ${istRahmen ? 'abrufen' : 'liefern'}. Die Auftragsbestätigung bleibt, wie sie ist.`, aktion: 'Anhalten', feld: 'Grund', hinweis: 'z. B. Zeichnung in Klärung', maxLength: 200 }) : null
    if (halt && grund === null) return
    try { uebernimm(await setzeHalt(a, halt, position, grund)); setMeldung({ tone: 'positive', title: halt ? `${wo} steht auf Halt.` : 'Halt aufgehoben.', text: '' }) } catch (e) { melde(e, halt ? 'Nicht angehalten.' : 'Halt nicht aufgehoben.') }
  })
  /** Antwort aus einer der Karten (Änderung, Lieferung) übernehmen und sagen, was geschah. */
  const fertig = (x: Auftrag, title: string, text = '', pdf?: string, naechster?: string) => { uebernimm(x); schliesseSeitenmeldung(); setMeldung({ tone: 'positive', title, text, pdf, naechster }) }
  const aenderungFertig = (x: Auftrag, bestaetigt: boolean) => {
    if (bestaetigt) { fertig(x, 'Änderung bestätigt.', `Auftragsbestätigung Version ${x.bestaetigungen[0]?.nummer ?? ''} ersetzt die vorige.`, pdfUrl(x)); return }
    const stelle = x.aenderung?.wartetAuf
    fertig(x, 'Änderung gesichert.', stelle && stelle !== 'Vertrieb' ? `Sie liegt bei: ${WARTESTELLE[stelle]}. Bis zur Bestätigung gilt der bisherige Stand.` : 'Bis zur Bestätigung gilt der bisherige Stand.')
  }
  /** Nichts gilt von selbst: Vor der Bestätigung steht der Termin in den Feldern der Zusage, danach im Änderungsantrag. */
  const uebernimmVorschlag = (v: Terminvorschlag) => {
    if (!a) return
    const neue = zusagt ? zusagenZuVorschlag(a.positionen, v) : {}
    if (zusagt ? Object.keys(neue).length === 0 : !vorschlagNuetzt(a.positionen, v)) { setMeldung({ tone: 'information', title: 'Keine Lieferung liegt später.', text: 'Der Vorschlag lässt sich verwerfen.' }); return }
    if (zusagt) {
      setVorschlag(v)
      setZusagen((alt) => ({ ...alt, ...neue }))
      setMeldung({ tone: 'information', title: `${formatDate(v.termin)} ist eingetragen.`, text: 'Bitte ansehen; gültig wird er mit „Termine zusagen“.' })
      return
    }
    setMeldung(null)
    setVorschlag(v)
    setAendert(true)
  }
  const verwirf = (v: Terminvorschlag) => einmal(async () => {
    if (!a || !(await bestaetige({ titel: `Vorschlag ${formatDate(v.termin)} verwerfen?`, text: 'Der Auftrag bleibt, wie er ist. Wer gefragt hat, sieht das an der Rückfrage.', aktion: 'Verwerfen', ton: 'normal' }))) return
    try {
      const x = await verwirfVorschlag(a, v.rueckfrage)
      setA((alt) => (alt ? { ...alt, terminvorschlaege: x.terminvorschlaege } : alt))
      setVorschlag(null)
      setFragen((n) => n + 1)
    } catch (e) { melde(e, 'Nicht verworfen.') }
  })
  /** Der Vorschlag entsteht kurz nach der Entscheidung; Eingaben auf der Seite bleiben stehen. */
  const holeVorschlag = async (r: Objektfrage) => {
    if (!r.folge || !a) return
    for (const ms of VORSCHLAG_MS) {
      await new Promise((weiter) => setTimeout(weiter, ms))
      const x = await getAuftrag(a.nummer).catch(() => null)
      if (x?.terminvorschlaege?.some((v) => v.rueckfrage === r.nummer)) { setA((alt) => (alt?.nummer === x.nummer ? { ...alt, terminvorschlaege: x.terminvorschlaege } : alt)); return }
    }
  }
  const springe = (o: OffenerPunkt) => {
    if (o.feld === 'rahmenstand') { void sichern(); return }
    if (o.position !== null && o.feld) { const { position, feld } = o; setSprung((s) => ({ position, feld, folge: (s?.folge ?? 0) + 1 })); return }
    if (o.feld === 'positionen') { document.getElementById('card-vo-positionen')?.scrollIntoView({ block: 'nearest' }); return }
    if (o.feld) fokussiereFeld(`vo-${o.feld}`)
  }

  const liste: Route = { page: 'auftraege', ...(nurAnzeigen ? { nurAnzeigen } : {}), ...(istRahmen ? { rahmen: true } : {}) }
  const zusagt = darf('auftrag.termin.zusagen') && erfasst && !neu && !istRahmen
  const klaert = { av: darf('auftrag.klaerung.bearbeiten'), vertrieb: darf('auftrag.auftrag.aendern') }
  const klaerbar = erfasst && !neu && (klaert.av || klaert.vertrieb)
  const bestaetigbar = bestaetigen && erfasst
  const aenderungOffen = Boolean(a?.aenderung)
  const laufend = Boolean(a && !neu && !nurAnzeigen && auftragAenderbar(a))
  const aendertGern = laufend && darf('auftrag.auftrag.aendern')
  const haelt = aendertGern && !aendert
  const meldetLieferung = laufend && darf('auftrag.lieferung.melden')
  const kannLiefern = Boolean(meldetLieferung && !istRahmen && !aendert && !liefert && !a?.halt && a?.positionen.some(lieferbar))
  const onTaste = useEffectEvent((e: KeyboardEvent) => {
    if (e.defaultPrevented || (aendert && e.key !== 'F3')) return
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); void sichern() }
    else if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); void (bestaetigbar || !zusagt ? bestaetigeNun() : sageZu()) }
    else if (e.key === 'F3') { e.preventDefault(); onOpen(liste) }
    else if (e.key === 'Escape' && !nurLesen && geaendert) { e.preventDefault(); void setzeZurueck() }
  })
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const ladeAenderungen = useCallback((signal: AbortSignal) => getAuftragAenderungen(nummer ?? '', signal), [nummer])
  const setze = (teil: Partial<AuftragFormular>) => {
    setForm((f) => ({ ...f, ...teil }))
    setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !(k in teil))))
  }
  const feld = (name: Kopffeld, label: string, mehr: { type?: string; kuenftig?: boolean; max?: number; hint?: string; required?: boolean } = {}) => (
    <Field id={`vo-${name}`} label={label} error={fehler[name]} hint={mehr.hint} required={mehr.required}>
      <input id={`vo-${name}`} className="tw-input" type={mehr.type} max={mehr.type === 'date' && !mehr.kuenftig ? isoDate(new Date()) : undefined} maxLength={mehr.max} autoComplete="off" aria-required={mehr.required || undefined} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`vo-${name}`, fehler[name], mehr.hint)} />
    </Field>
  )
  const anschrift = (name: 'rechnungsanschrift' | 'lieferanschrift', label: string, hint: string) => (
    <Field id={`vo-${name}`} label={label} error={fehler[name]} hint={hint}>
      <textarea id={`vo-${name}`} className="tw-input" rows={4} value={form[name]} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`vo-${name}`, fehler[name], hint)} />
    </Field>
  )
  const belegtext = (name: 'kopftext' | 'fusstext', label: string) => {
    const eigen = form[name] !== null
    return (
      <Field id={`vo-${name}`} label={label} error={fehler[name]} hint={eigen ? 'Eigener Text für diesen Auftrag' : 'Aus dem Textbaustein (OVT1)'}
        extra={eigen ? <button type="button" className="tw-link tw-va-vorgabe" onClick={() => setze({ [name]: null })}>Wieder den Textbaustein nehmen</button> : null}>
        <textarea id={`vo-${name}`} className="tw-input" rows={3} maxLength={6000} value={form[name] ?? zeige?.[name] ?? ''} onChange={(e) => setze({ [name]: e.target.value })} {...fieldAria(`vo-${name}`, fehler[name], 'h')} />
      </Field>
    )
  }

  const person = darf('partner.ansprechpartner.sehen')
  const entscheidet = erfasst && a.darfFreigeben && !geaendert
  const pdf = a && preise ? pdfUrl(a) : undefined
  const getippt = Object.keys(zusagen).length > 0
  // Steht noch ein Tag aus einer Rückfrage da, wäre „wie vorgeschlagen“ doppeldeutig: Zugesagt wird, was in den Zeilen steht.
  const zusagetage = [...new Set(zusage.zusagen.map((z) => z.termin))]
  const zusagetext = getippt ? 'Termine zusagen' : (a?.terminvorschlaege ?? []).length === 0 ? 'Termine wie vorgeschlagen zusagen' : zusagetage.length === 1 && zusagetage[0] ? `${formatDate(zusagetage[0])} zusagen` : 'Termine aus den Positionen zusagen'
  // Freigeben geht schon vorher, betont ist aber nur, was „bei:“ als Nächstes nennt.
  const freigabeBetont = entscheidet && a.wartetAuf === 'Freigabe'
  const zusageBetont = zusagt && zusage.zusagen.length > 0 && !freigabeBetont
  const lieferkarte = a && (liefert || a.lieferungen.length > 0) ? <Lieferkarte key={`${a.version}-${liefert}`} a={a} melden={meldetLieferung} offen={liefert} onSchliessen={() => setLiefert(false)} onFertig={fertig} onMelde={melde} /> : null
  const titel = neu ? `${abruf === undefined ? `Neuer ${wort}` : `Neuer Abruf aus Rahmen ${abruf}`}${a ? ` · ${a.kunde}` : ''}` : a ? `${wort} ${a.nummer} · ${a.kunde}` : `${wort} ${nummer}`
  const legtAn = darf('auftrag.auftrag.anlegen') && !nurAnzeigen
  const waren = a?.rahmen ? abrufbareWaren(a.rahmen) : []
  const einzige = waren.length === 1 ? waren[0] : undefined
  const passende = passendeRahmen(laufende, form.positionen)

  return (
    <div className="tw-objpage">
      <header className="tw-objhead">
        <div className="tw-objhead-main">
          <div className="tw-objhead-titlerow">
            <h1 className="tw-objhead-title">{titel}</h1>
            {a && !neu ? (a.rahmen ? <StatusBadge tone={RAHMENSTATUS[a.rahmen.status].tone}>{RAHMENSTATUS[a.rahmen.status].text}</StatusBadge> : <StatusBadge tone={AUFTRAGSSTATUS[a.status].tone}>{AUFTRAGSSTATUS[a.status].text}</StatusBadge>) : null}
            {a?.wartetAuf && !neu && erfasst ? <StatusBadge tone="neutral">{`bei: ${WARTESTELLE[a.wartetAuf]}`}</StatusBadge> : null}
            {a?.halt ? <StatusBadge tone="negative">Halt</StatusBadge> : null}
            {aenderungOffen ? <StatusBadge tone="warning">Änderung offen</StatusBadge> : null}
            {geaendert && !nurLesen ? <StatusBadge tone="warning">nicht gesichert</StatusBadge> : null}
          </div>
          {a ? (
            <p className="tw-objhead-sub">
              <a className="tw-link" href={hrefFor({ page: 'partner', nummer: a.partner, nurAnzeigen: true })}>Kunde {a.partner}</a>
              {a.angebot ? <> · {darf('angebot.angebot.sehen') ? <a className="tw-link" href={hrefFor({ page: 'angebot', nummer: a.angebot, version: a.angebotsversion ?? undefined })}>Angebot {a.angebot}/{a.angebotsversion}</a> : `Angebot ${a.angebot}`}</> : null}
              {a.abruf && !neu ? <> · Abruf{a.abruf.abrufnummer ? ` ${a.abruf.abrufnummer}` : ''} aus <a className="tw-link" href={hrefFor({ page: 'auftrag', nummer: a.abruf.rahmen, rahmen: true })}>Rahmen {a.abruf.rahmen}</a></> : null}
              {neu ? null : <> · Bestellung {bestellungText(a)}</>}
              {a.betreuer ? ` · Bearbeitung: ${a.betreuer}` : ''}
            </p>
          ) : null}
          <div className="tw-objhead-actions tw-objhead-actions-start">
            {entscheidet ? <button type="button" className={`tw-btn${freigabeBetont ? ' tw-btn-emphasized' : ''}`} disabled={laeuft} onClick={() => void gebeFrei()}>Freigeben</button> : null}
            {entscheidet ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void gebeZurueck()}>Zurückgeben …</button> : null}
            {erfasst && !nurLesen && a.rueckgabeVon && a.freigabepflichtig && !geaendert ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void legeVor()}>Erneut vorlegen</button> : null}
            {zusagt && (zusage.zusagen.length > 0 || getippt) ? <button type="button" className={`tw-btn${zusageBetont ? ' tw-btn-emphasized' : ''}`} disabled={laeuft} onClick={() => void sageZu()}>{zusagetext}{bestaetigbar ? null : <> <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></>}</button> : null}
            {bestaetigbar ? <button type="button" className={`tw-btn${freigabeBetont || zusageBetont ? '' : ' tw-btn-emphasized'}`} disabled={laeuft} onClick={() => void bestaetigeNun()}>{neu ? 'Anlegen und bestätigen' : 'Bestätigen'} <span className="tw-btn-key" aria-hidden="true">Strg+Enter</span></button> : null}
            {a && !nurLesen ? <button type="button" className="tw-btn" disabled={laeuft || (!geaendert && !neu && !neuerRahmen)} onClick={() => void sichern()}>{neu ? 'Anlegen' : 'Sichern'} <span className="tw-btn-key" aria-hidden="true">Strg+S</span></button> : null}
            {erfasst && !neu && a.belegfaehig && preise ? (geaendert && !nurLesen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={zeigeVorschau}>Sichern und Vorschau</button> : <a className="tw-btn" href={vorschauUrl(a)} target="_blank" rel="noreferrer">Vorschau</a>) : null}
            {a && einzige && legtAn && !aendert ? <a className={`tw-btn${a.bestaetigungen[0]?.versendetAm && !aenderungOffen ? ' tw-btn-emphasized' : ''}`} href={hrefFor(abrufziel({ rahmen: a.nummer, position: einzige.position }))}>Abruf</a> : null}
            {aendertGern && !aendert && !aenderungOffen ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => { setMeldung(null); setAendert(true) }}>Ändern</button> : null}
            {kannLiefern ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => { setMeldung(null); setLiefert(true) }}>Lieferung melden</button> : null}
            {haelt && !a?.halt ? (a && a.positionen.filter(aenderbar).length > 1 ? <Menueknopf text="Anhalten" eintraege={[{ wert: '', text: 'Ganzer Auftrag' }, ...a.positionen.filter((p) => aenderbar(p) && !p.halt).map((p) => ({ wert: String(p.nummer), text: `Position ${p.nummer} ${p.bezeichnung}` }))]} onWahl={(w) => void halte(true, w ? Number(w) : null)} /> : <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void halte(true, null)}>Anhalten …</button>) : null}
            {a && !neu && a.status !== 'Erfasst' && !aendert && !istRahmen && darf('auftrag.auftrag.anlegen') ? <a className="tw-btn" href={hrefFor(a.abruf ? abrufziel(a.abruf) : { page: 'auftrag-anlegen', vorlage: a.nummer })}>{a.abruf ? 'Nächster Abruf' : 'Noch einmal bestellen'}</a> : null}
            {pdf ? <a className="tw-btn" href={pdf} target="_blank" rel="noreferrer">PDF öffnen</a> : null}
            {a && nurAnzeigen && a.status === 'Erfasst' && (darf('auftrag.auftrag.aendern') || darf('auftrag.termin.zusagen')) ? <a className="tw-btn" href={hrefFor({ page: 'auftrag', nummer: a.nummer, ...(istRahmen ? { rahmen: true } : {}) })}>Ändern</a> : null}
            {a && !nurLesen && !neu ? <button type="button" className="tw-btn tw-btn-negative" disabled={laeuft} onClick={() => void loesche()}>Löschen …</button> : null}
            <button type="button" className="tw-btn tw-btn-transparent" onClick={() => onOpen(liste)}>Zur Liste <span className="tw-btn-key" aria-hidden="true">F3</span></button>
          </div>
        </div>
        {meldung ? (
          <div className="tw-objhead-meldung">
            <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}
              actions={meldung.neuLaden ? <button type="button" className="tw-btn" onClick={() => { setMeldung(null); setStand((s) => s + 1) }}>Neu laden</button> : meldung.pdf ? <a className="tw-btn" href={meldung.pdf} target="_blank" rel="noreferrer">PDF öffnen</a> : meldung.naechster ? <a className="tw-btn" href={hrefFor({ page: 'auftrag', nummer: meldung.naechster })}>{`Nächster Auftrag ${meldung.naechster}`}</a> : undefined}>{meldung.fehlend?.length ? <Fehlliste angaben={meldung.fehlend} /> : meldung.text}</MessageStrip>
          </div>
        ) : null}
      </header>
      {a && zeige ? (
        <div className="tw-objbody tw-va-body">
          <div className="tw-col-main">
            {uebernommen.map((v, i) => {
              const zeilen = vorlagenhinweise(v)
              return (
                <MessageStrip key={i} tone={zeilen.some((z) => z.warnung) ? 'warning' : 'information'} title={vorlagentitel(v)} onClose={() => setUebernommen((alt) => alt.filter((x) => x !== v))}>
                  {zeilen.length === 0 ? 'Preis, Index und Werkstoff sind wie damals.' : <ul className="tw-vo-hinweise" aria-label="Seitdem geändert">{zeilen.map((z, n) => <li key={n}>{z.text}</li>)}</ul>}
                </MessageStrip>
              )
            })}
            {passende.map((x) => <MessageStrip key={`${x.rahmen}/${x.position}`} tone="information" title={`Für ${x.artikel ?? ''} läuft der Rahmen ${x.rahmen}.`} actions={<a className="tw-btn" href={hrefFor(abrufziel(x))}>Abruf</a>}>{`Noch ${restText(x)}. Der vereinbarte Preis gilt nur für einen Abruf.`}</MessageStrip>)}
            {a.halt ? <MessageStrip tone="warning" title={`Der ${wort} steht auf Halt.`} actions={haelt ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void halte(false, null)}>Halt aufheben</button> : undefined}>{a.haltgrund ?? ''}</MessageStrip> : null}
            {a.positionen.filter((p) => p.halt).map((p) => <MessageStrip key={p.id} tone="warning" title={`Position ${p.nummer} steht auf Halt.`} actions={haelt ? <button type="button" className="tw-btn" disabled={laeuft} onClick={() => void halte(false, p.nummer)}>{`Halt für Position ${p.nummer} aufheben`}</button> : undefined}>{p.haltgrund ?? ''}</MessageStrip>)}
            {aendert ? null : (a.terminvorschlaege ?? []).map((v) => (
              <MessageStrip key={v.rueckfrage} tone="information" title={vorschlagstitel(v)} actions={zusagt || (darf('auftrag.auftrag.aendern') && !nurAnzeigen) ? (
                <span className="tw-vo-knoepfe">
                  {zusagt || aendertGern ? <button type="button" className="tw-btn" disabled={laeuft || vorschlag?.rueckfrage === v.rueckfrage} onClick={() => uebernimmVorschlag(v)}>Übernehmen</button> : null}
                  <button type="button" className="tw-btn tw-btn-transparent" disabled={laeuft} onClick={() => void verwirf(v)}>Verwerfen</button>
                </span>
              ) : undefined}>{`Rückfrage ${v.rueckfrage}, ${v.von}.${erfasst && !zusagt ? ` ${v.gegenvorschlag ? 'Ist der Kunde einverstanden, den Tag als Wunschtermin eintragen. Zusagen kann ihn die Arbeitsvorbereitung.' : 'Die Arbeitsvorbereitung trägt ihn noch ein.'}` : ''}`}</MessageStrip>
            ))}
            {a.pruefung.length > 0 ? <Card title="Seit der Bestätigung geändert" id="card-vo-pruefung"><Pruefzeilen zeilen={a.pruefung} onEntschieden={() => setStand((s) => s + 1)} /></Card> : null}
            {a.aenderung && !aendert ? <Antragskarte key={`${a.version}`} a={a} preise={preise} aendern={aendertGern} verwerfen={darf('auftrag.auftrag.aendern') && !nurAnzeigen} zusagen={darf('auftrag.termin.zusagen') && !nurAnzeigen} onBearbeiten={() => { setMeldung(null); setAendert(true) }} betont={!liefert} onFertig={(x, titel) => fertig(x, titel, '', titel === 'Änderung bestätigt.' ? pdfUrl(x) : undefined)}
              onGemeldet={async (x) => { const naechster = await naechsterWartender(x.nummer); fertig(x, 'Stand und Termine gemeldet.', '', undefined, naechster) }} onMelde={melde} /> : null}
            {liefert ? lieferkarte : null}
            {a.rahmen && !neu && !aendert ? <Rahmenkarte key={`rahmen-${a.version}`} a={a} r={a.rahmen} abrufen={legtAn} verlaengern={aendertGern && bestaetigen && !aenderungOffen} onVerlaengert={(x) => fertig(x, `Rahmen verlängert bis ${formatDate(x.rahmen?.bis ?? '')}.`, `Auftragsbestätigung Version ${x.bestaetigungen[0]?.nummer ?? ''} ersetzt die vorige.`, pdfUrl(x))} /> : null}
            {aendert ? <Aenderungskarte key={a.version} a={a} vorschlag={vorschlag} einheiten={einheiten} preise={preise} preisAendern={darf('auftrag.preis.aendern')} onFertig={aenderungFertig} onMelde={melde} onAbbrechen={() => { setAendert(false); setVorschlag(null) }} /> : null}
            <form className="tw-form" aria-label="Auftrag" noValidate onSubmit={(e) => e.preventDefault()}>
              {nurLesen ? null : (
                <Card title="Bestellung" id="card-vo-kopf">
                  <div className="tw-form-grid tw-va-kopf">
                    <Field id="vo-bestellart" label="Bestellt" error={fehler.bestellart}>
                      <Auswahlliste id="vo-bestellart" value={form.bestellart} eintraege={BESTELLARTEN} onChange={(e) => setze({ bestellart: e.target.value as Bestellart })} />
                    </Field>
                    {feld('bestellnummer', 'Bestellnummer', { max: 100, required: form.bestellart === 'Schriftlich' })}
                    {form.art === 'Abruf' ? feld('abrufnummer', 'Abrufnummer', { max: 100 }) : null}
                    {person || form.bestellart === 'Telefonisch' ? feld('besteller', 'Besteller', { max: 100, required: form.bestellart === 'Telefonisch' }) : null}
                    {feld('bestelldatum', 'Bestelldatum', { type: 'date' })}
                    {feld('eingang', 'Eingang bei uns', { type: 'date', hint: a.angebot ? 'Preise aus dem Angebot bleiben' : form.art === 'Abruf' ? undefined : 'Stichtag der Preise' })}
                    {istRahmen ? feld('laufzeitVon', 'Laufzeit von', { type: 'date', kuenftig: true, required: true }) : null}
                    {istRahmen ? feld('laufzeitBis', 'Laufzeit bis', { type: 'date', kuenftig: true, required: true }) : null}
                    {(zeige.abruf?.fragen.length ?? 0) > 0 || form.abrufgrund || fehler.abrufgrund ? feld('abrufgrund', 'Grund für diesen Abruf', { max: 200, required: (zeige.abruf?.fragen.length ?? 0) > 0, hint: zeige.abruf?.fragen.join(' ') || undefined }) : null}
                    {treffer || form.doppelgrund || fehler.doppelgrund ? feld('doppelgrund', 'Grund für die zweite Bestellung', { max: 200, required: true, hint: treffer ? doppelhinweis(treffer, bestellnummer, form.abrufnummer.trim()) : undefined }) : null}
                    {zeige.altangebot || form.eingangsgrund || fehler.eingangsgrund ? feld('eingangsgrund', 'Grund für den früheren Eingang', { max: 200, required: true, hint: zeige.altangebot ?? undefined }) : null}
                  </div>
                </Card>
              )}
              {aendert ? null : <Card title="Positionen" id="card-vo-positionen">
                <Auftragspositionen positionen={form.positionen} stand={zeige} gesichert={neu ? undefined : a.positionen} gesendet={gerechnet?.gesendet ?? KEINE} einheiten={einheiten} fehler={fehler} nurLesen={nurLesen} preise={preise} preisAendern={darf('auftrag.preis.aendern')} rechnet={rechnet} zusagen={zusagen} sprung={sprung}
                  onZusage={zusagt ? (ort, teil) => setZusagen((alt) => ({ ...alt, [ort]: { ...alt[ort], ...teil } })) : undefined}
                  klaerung={klaerbar ? { rechte: klaert, onKlaeren: klaereNun } : undefined} sperre={laeuft} onZuordnen={klaerbar ? ordneZu : undefined} kalkulation={darf('kalkulation.kalkulation.sehen')}
                  onAbweichung={!nurLesen && !neu && a.bestellart === 'Schriftlich' ? (position) => setAbweichend((s) => ({ position, folge: (s?.folge ?? 0) + 1 })) : undefined}
                  onAendern={(f) => { setForm((alt) => ({ ...alt, positionen: f(alt.positionen) })); setFehler((x) => Object.fromEntries(Object.entries(x).filter(([k]) => !k.startsWith('positionen')))) }} />
              </Card>}
              {neu || (a.bestellart === 'Telefonisch' && a.abweichungen.length === 0) ? null : <Abgleichkarte a={a} aendern={!nurLesen} preise={preise} sperre={laeuft} vorwahl={abweichend} onFesthalten={halteFest} onEntfernen={(x) => void entferne(x)} />}
              {neu ? (
                <Card title="Bestellung als Datei" id="card-vo-datei">
                  <Dateiannahme id="vo-datei" stamm={dokumentstamm} ueberall hinweis="Die Bestellung des Kunden; sie wird mit dem Auftrag abgelegt" onDateien={(neue) => setDateien((alt) => [...alt, ...neue])}>
                    {dateien.length > 0 ? <ul className="tw-list-plain">{dateien.map((d, i) => <li key={`${d.name}${i}`}>{d.name} <button type="button" className="tw-link" aria-label={`${d.name} doch nicht ablegen`} onClick={() => setDateien((alt) => alt.filter((x) => x !== d))}>Entfernen</button></li>)}</ul> : null}
                  </Dateiannahme>
                </Card>
              ) : null}
              <Card title="Anschriften, Bedingungen und Texte" id="card-vo-texte">
                {nurLesen ? (
                  <dl className="tw-va-angaben">
                    {([['Rechnung an', a.rechnungsanschrift], ['Lieferung an', a.lieferanschrift ?? 'wie Rechnung'], ['Bestellung', bestellungText(a)], ['Eingang bei uns', formatDate(a.eingang)], ['Grund für den früheren Eingang', a.eingangsgrund], ['Grund für die zweite Bestellung', a.doppelgrund], ['Zu Händen', a.ansprechpartner], ['Zahlung', a.zahlungsbedingung], ['Lieferung', a.lieferbedingung], ['Text vor den Positionen', a.kopftext], ['Text nach den Positionen', a.fusstext]] as const)
                      .map(([label, wert]) => (wert ? <div key={label}><dt className="tw-label">{label}</dt><dd data-tag={label === 'Eingang bei uns' || label === 'Bestellung' || undefined}>{wert}</dd></div> : null))}
                  </dl>
                ) : (
                  <div className="tw-form-grid tw-va-texte">
                    {anschrift('rechnungsanschrift', 'Rechnung an', 'Höchstens 8 Zeilen')}
                    {anschrift('lieferanschrift', 'Lieferung an', 'Leer heißt: wie Rechnung')}
                    {preise ? feld('zahlungsbedingung', 'Zahlung', { max: 500, hint: zeige.zahlungsvorgabe && form.zahlungsbedingung.trim() !== zeige.zahlungsvorgabe ? `Vereinbart ist: ${zeige.zahlungsvorgabe}` : undefined }) : null}
                    {istRahmen && preise ? <label className="tw-check"><input type="checkbox" checked={form.mindermengeJeAbruf} onChange={(e) => setze({ mindermengeJeAbruf: e.target.checked })} />Mindermengenzuschlag je Abruf berechnen</label> : null}
                    {feld('lieferbedingung', 'Lieferbedingung', { max: 500, hint: zeige.lieferungsvorgabe && form.lieferbedingung.trim() !== zeige.lieferungsvorgabe ? `Vereinbart ist: ${zeige.lieferungsvorgabe}` : undefined })}
                    {person ? feld('ansprechpartner', 'Zu Händen', { max: 100 }) : null}
                    {person ? feld('ansprechpartnerEMail', 'E-Mail des Ansprechpartners', { max: 200, hint: 'Vorschlag beim Versand, steht nicht im Beleg' }) : null}
                    {belegtext('kopftext', 'Text vor den Positionen')}
                    {belegtext('fusstext', 'Text nach den Positionen')}
                  </div>
                )}
              </Card>
            </form>
            {neu ? null : (
              <>
                {liefert ? null : lieferkarte}
                <Terminverlauf a={a} />
                {preise ? <Dokumentekarte objekt={auftragsbezug(a.nummer)} nurLesen={Boolean(nurAnzeigen) || !(darf('auftrag.auftrag.aendern') || bestaetigen)} stand={`${a.nummer}-${a.version}`} art={erfasst ? 'Bestellung' : null} /> : null}
                <Aenderungen laden={ladeAenderungen} stand={`${a.nummer}-${a.version}`} namen={AUFTRAGSPROTOKOLL} />
              </>
            )}
          </div>
          <div className="tw-col-side">
            {neu ? null : <Bestaetigungskarte key={a.bestaetigungen.length} a={a} melden={bestaetigen} betont={!a.aenderung && !aendert && !liefert} onFertig={(x) => { uebernimm(x); schliesseSeitenmeldung(); setMeldung({ tone: 'positive', title: `Auftragsbestätigung ${x.nummer} als versendet gemeldet.`, text: '' }) }} />}
            <Abrufkarte a={zeige} />
            {preise ? <Summenkarte a={zeige} rechnet={rechnet} fehler={gerechnet?.fehler ?? null} /> : null}
            <Offenkarte a={zeige} onSpringe={springe} />
            {neu ? null : <Rueckfragenkarte objekt={auftragsbezug(a.nummer)} stand={`${a.status}-${a.version}-${fragen}`} onGeaendert={(r) => void holeVorschlag(r)} />}
            {neu || erfasst || istRahmen ? null : <Fertigungsstand auftrag={a.nummer} stand={a.version} />}
            {laufende.length > 0 ? <Card title="Laufende Rahmen" id="card-vo-laufende"><Rahmenliste zeilen={laufende} abrufen /></Card> : null}
            {neu && a.partner && a.art !== 'Abruf' ? <Zuletztkarte partner={a.partner} sperre={laeuft} onUebernehmen={(t) => void uebernimmTeil(t)} /> : null}
            {a.bestellung && preise ? <Card title="Bestellung des Kunden" id="card-vo-bestellung"><p><a className="tw-link" href={inhaltUrl(a.bestellung.dokument, a.bestellung.version, true)} target="_blank" rel="noreferrer">Bestellung öffnen</a> <span className="tw-caption">abgelegt am Angebot</span></p></Card> : null}
            {zusagt ? <Terminlastkarte stand={a.version} /> : null}
          </div>
        </div>
      ) : null}
    </div>
  )
}
