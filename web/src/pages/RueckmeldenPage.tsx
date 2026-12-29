import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { Auswahlliste } from '../components/Auswahlliste'
import { Kamerascan, kameraMoeglich } from '../components/fertigung/Kamerascan'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { ApiError, fehlertext } from '../lib/api'
import { formatDate } from '../lib/datum'
import { inhaltUrl } from '../lib/dokumente'
import { FERTIGUNGSSTATUS, GANGSTATUS, getGruende, getVorrat, melde, mengentext, mitIndex, neuerSchluessel, PHASE, scanne, stueck, TOPF, type Gang, type Grund, type Grundart, type Meldungsart, type Mengenzeile, type Rueckmeldung, type Scan, type Topf, type Vorrat } from '../lib/fertigung'
import { formatNumber, parseNumber } from '../lib/format'
import { useUngesichert } from '../lib/ungesichert'

const GERAET = 'tw-erp.rueckmelden.arbeitsplatz'
const lesePlatz = () => { try { return localStorage.getItem(GERAET) ?? '' } catch { return '' } }
const uhrzeit = (iso: string) => new Date(iso).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' })
const seit = (iso: string) => { const d = new Date(iso); return d.toDateString() === new Date().toDateString() ? uhrzeit(iso) : `${formatDate(iso.slice(0, 10))}, ${uhrzeit(iso)}` }
/** Ob die Meldung ankam, ist unbekannt: Sie bleibt liegen und geht unverändert noch einmal hinaus. */
const ungewiss = (e: unknown) => e instanceof ApiError && [0, 502, 503, 504].includes(e.status)

/** Der Code einer Karte am Ende eines Textes: gescannt, während der Fokus in einem Textfeld stand. */
const scanIn = (text: string) => /FA\d{4,}-\d{2,}$/i.exec(text.trim())?.[0]

type Schritt = 'haupt' | 'abweichung' | 'unterbrechen' | 'stoerung'
interface Meldung { tone: Tone; title: string; text?: string }
interface Eingabe { gut: string | null; weitere: Mengenzeile[]; mehrgrund: string; dauer: string }
const LEER: Eingabe = { gut: null, weitere: [], mehrgrund: '', dauer: '' }
const GEMELDET: Partial<Record<Meldungsart, string>> = { Start: 'Gestartet.', RuestenFertig: 'Rüsten fertig, jetzt läuft die Fertigung.', Teilmenge: 'Teilmenge gebucht.', Unterbrechung: 'Unterbrochen.', Stoerung: 'Störung gemeldet. Der Meister sieht sie als Aufgabe.' }

function Gruende({ gruende, art, onWahl, laeuft }: { gruende: readonly Grund[]; art: Grundart; onWahl: (schluessel: string) => void; laeuft: boolean }) {
  return <>{gruende.filter((g) => g.art === art && !g.gesperrt).map((g) => <button key={g.schluessel} type="button" className="tw-btn tw-rm-knopf" disabled={laeuft} onClick={() => onWahl(g.schluessel)}>{g.bezeichnung}</button>)}</>
}

/** Rückmelden (CO11): scannen, starten, fertig melden. Der ganze Hauptweg geht mit Scanner und Eingabetaste; Tasten sind mit Handschuhen zu treffen. */
export function RueckmeldenPage({ code: vonAussen }: { code?: string }) {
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
  const [person, setPerson] = useState('')
  const [fehler, setFehler] = useState<Readonly<Record<string, string>>>({})
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [wartend, setWartend] = useState<Rueckmeldung | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  const [kamera, setKamera] = useState(false)
  const [fokus, setFokus] = useState<{ ziel: 'scan' | 'haupt' | 'menge'; n: number }>({ ziel: 'scan', n: 0 })
  const [stand, setStand] = useState(0)
  const scanfeld = useRef<HTMLInputElement>(null)
  const hauptknopf = useRef<HTMLButtonElement>(null)
  const mengenfeld = useRef<HTMLInputElement>(null)
  /** Zählt die gezeigten Karten: Eine Antwort zur vorigen ändert die neue nicht. */
  const folge = useRef(0)
  useUngesichert(wartend !== null)
  const richte = (ziel: 'scan' | 'haupt' | 'menge') => setFokus((f) => ({ ziel, n: f.n + 1 }))
  useEffect(() => {
    if (fokus.n > 0) {
      const ziel = fokus.ziel === 'haupt' ? hauptknopf.current ?? scanfeld.current : fokus.ziel === 'menge' ? mengenfeld.current : scanfeld.current
      ziel?.focus()
      // Eine falsche Nummer steht markiert da und verschwindet mit dem nächsten Zeichen.
      if (ziel === scanfeld.current) scanfeld.current?.select()
    }
  }, [fokus])

  const zeige = (s: Scan | null) => { setScan(s); setWahl(null); setSchritt('haupt'); setEingabe(LEER); setFehler({}) }
  const oeffne = async (was: string, danach: 'haupt' | 'scan' = 'haupt', am = platz): Promise<boolean> => {
    const n = ++folge.current
    try {
      const s = await scanne(was, am)
      if (n !== folge.current) return false
      zeige(s)
      // Wer schon die nächste Karte scannt, behält Feld und Fokus.
      if (!scanfeld.current?.value) richte(danach)
      return true
    } catch (e) {
      if (n !== folge.current) return false
      zeige(null)
      setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `„${was}“ gibt es nicht.` : 'Nicht gefunden.', text: fehlertext(e) })
      if (!scanfeld.current?.value) { setCode(was); richte('scan') }
      return false
    }
  }
  const scanne1 = (was: string) => { if (was.trim()) { setMeldung(null); setCode(''); setPerson(''); void oeffne(was.trim()) } }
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
  // Ein Scanner tippt dorthin, wo der Fokus steht, und schließt mit Enter: Ohne das Umlenken löste die nächste Karte den Knopf der vorigen aus.
  const lenke = useEffectEvent((e: KeyboardEvent) => {
    if (e.ctrlKey || e.altKey || e.metaKey || e.key.length !== 1 || e.key === ' ' || document.querySelector('dialog[open]')) return
    const t = e.target
    if (t instanceof HTMLElement && t.closest('.tw-auswahl')) return
    if (t instanceof HTMLTextAreaElement || (t instanceof HTMLInputElement && t.type !== 'radio' && (t.inputMode !== 'decimal' || !/[a-z]/i.test(e.key)))) return
    setCode('')
    scanfeld.current?.focus()
  })
  useEffect(() => {
    const h = (e: KeyboardEvent) => lenke(e)
    window.addEventListener('keydown', h, true)
    return () => window.removeEventListener('keydown', h, true)
  }, [])

  const a = scan?.fertigungsauftrag
  const g: Gang | undefined = a?.arbeitsgaenge.find((x) => x.id === (wahl ?? scan?.naechster))
  const weitere = eingabe.weitere.reduce((s, z) => s + z.menge, 0)
  const gutText = eingabe.gut ?? formatNumber(Math.max(0, (g?.offen ?? 0) - weitere), 0)
  const gut = gutText.trim() ? parseNumber(gutText) : 0
  const summe = gut + weitere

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
      setWartend(null)
      if (n === folge.current) await gebucht(m, r.schongebucht, nummer)
      else setStand((s) => s + 1)
    } catch (e) {
      if (ungewiss(e)) setWartend(m)
      else {
        setWartend(null)
        const felder = e instanceof ApiError ? e.fields : {}
        const hier = 'mehrgrund' in felder || 'person' in felder || 'dauerMin' in felder
        setFehler(felder)
        if (!hier) setMeldung({ tone: 'negative', title: 'Nicht gebucht.', text: Object.values(felder).join(' ') || fehlertext(e) })
        // Jemand anderes hat gemeldet: den neuen Stand zeigen, ohne dass ein Enter ihn gleich bucht.
        if (e instanceof ApiError && e.status === 409 && nummer && n === folge.current) await oeffne(nummer, 'scan')
      }
    }
    setLaeuft(false)
  }
  const sende = (art: Meldungsart, teil: Partial<Rueckmeldung> = {}) => {
    if (!g || wartend) return
    void schicke({ schluessel: neuerSchluessel(), arbeitsgang: g.id, stand: g.version, art, ...(scan?.karte == null ? {} : { karte: scan.karte }), ...(g.personErfassen && person.trim() ? { person: person.trim() } : {}), ...teil })
  }
  const sendeMenge = (art: 'Fertig' | 'Teilmenge') => {
    if (!Number.isInteger(gut) || gut < 0) { setFehler({ gut: 'Bitte eine ganze Zahl ab 0.' }); richte('menge'); return }
    const dauer = eingabe.dauer.trim() ? parseNumber(eingabe.dauer) : undefined
    if (dauer !== undefined && Number.isNaN(dauer)) { setFehler({ dauerMin: 'Bitte die Minuten als Zahl.' }); return }
    sende(art, { zeilen: [...(gut > 0 ? [{ topf: 'Gut' as const, menge: gut }] : []), ...eingabe.weitere], ...(eingabe.mehrgrund.trim() ? { mehrgrund: eingabe.mehrgrund.trim() } : {}), ...(dauer === undefined ? {} : { dauerMin: dauer }) })
  }
  /** Den Text sofort lesen: Setzt die Seite währenddessen den Fokus, stellt React das Feld auf den alten Wert zurück, bevor es die Änderung ausrechnet. */
  const tippe = (feld: 'gut' | 'dauer' | 'mehrgrund', wert: string) => setEingabe((x) => ({ ...x, [feld]: wert }))
  const nimmAbweichung = (grund: string) => {
    const n = parseNumber(anzahl)
    if (!Number.isInteger(n) || n < 1) { setFehler({ anzahl: 'Bitte eine ganze Zahl ab 1.' }); richte('menge'); return }
    setEingabe((e) => ({ ...e, weitere: [...e.weitere.filter((z) => z.topf !== topf || z.grund !== grund), { topf, menge: n + (e.weitere.find((z) => z.topf === topf && z.grund === grund)?.menge ?? 0), grund }] }))
    setSchritt('haupt')
    setFehler({})
    richte('haupt')
  }
  const waehlePlatz = (nummer: string) => {
    setPlatz(nummer)
    try { localStorage.setItem(GERAET, nummer) } catch { /* Speicher gesperrt: Die Wahl gilt bis zum Schließen. */ }
    if (a) void oeffne(a.nummer, 'haupt', nummer)
  }
  const plaetze = vorrat?.plaetze ?? []
  const eintraege = [...plaetze.map((p) => ({ wert: p.nummer, text: `${p.nummer} ${p.bezeichnung}` })), ...(platz && vorrat && !plaetze.some((p) => p.nummer === platz) ? [{ wert: platz, text: platz }] : [])]
  const name = (schluessel: string | null | undefined) => gruende.find((x) => x.schluessel === schluessel)?.bezeichnung ?? schluessel ?? ''
  const meldbar = a?.status === 'Freigegeben' || a?.status === 'InArbeit' || a?.status === 'Fertig'
  const gesperrt = !a || !meldbar || Boolean(scan?.kartenfehler)
  const halt = (a?.halte.length ?? 0) > 0
  const misst = g?.status === 'Laeuft'
  const mengen = g !== undefined && (misst || g.nurFertig)
  const zuViel = g !== undefined && summe > g.offen
  const andere = a?.arbeitsgaenge.filter((x) => x.id !== g?.id && x.status !== 'Fertig' && x.status !== 'Entfallen') ?? []
  const personfeld = g?.personErfassen ? (
    <label className="tw-rm-feld">Ihr Name<input className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={200} aria-invalid={fehler.person ? true : undefined} value={person} onChange={(e) => setPerson(e.target.value)} />{fehler.person ? <span className="tw-msg-error" role="alert">{fehler.person}</span> : null}</label>
  ) : null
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
        {wartend ? <MessageStrip tone="warning" title="Keine Antwort vom Server." actions={<button type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft} onClick={() => void schicke(wartend)}>Noch einmal senden</button>}>Die Meldung ist vielleicht angekommen. Noch einmal gesendet zählt sie trotzdem nur einmal.</MessageStrip> : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {a && scan ? (
          <section className="tw-card tw-rm-karte" aria-labelledby="rm-titel">
            <div className="tw-rm-kopf">
              <div>
                <h2 id="rm-titel" className="tw-rm-titel">{a.bezeichnung}</h2>
                <p><span className="tw-mono">{a.nummer}</span>{a.artikel ? ` · ${a.artikel}` : ''} · {stueck(a.menge)}{a.werkstoff ? ` · ${[a.werkstoff, a.masse].filter(Boolean).join(' ')}` : ''}</p>
              </div>
              {a.index ? <p className="tw-rm-index"><span className="tw-label">Index</span>{a.index}</p> : null}
            </div>
            {scan.kartenfehler ? <MessageStrip tone="negative" title="Diese Karte gilt nicht.">{scan.kartenfehler}</MessageStrip> : null}
            {meldbar ? null : <MessageStrip tone="warning" title={a.status === 'Angelegt' ? 'Der Auftrag ist noch nicht freigegeben.' : `Der Auftrag ist ${FERTIGUNGSSTATUS[a.status].text.toLowerCase()}.`}>Hier lässt sich nichts melden.</MessageStrip>}
            {a.halte.map((h, i) => <MessageStrip key={i} tone="warning" title="Angehalten.">{h.grund}</MessageStrip>)}
            {scan.hinweis && wahl === null && !gesperrt ? <MessageStrip tone="information">{scan.hinweis}</MessageStrip> : null}
            {a.bemerkung ? <p className="tw-rm-bemerkung">{a.bemerkung}</p> : null}
            {g && !gesperrt ? (
              <>
                <div className="tw-rm-gang">
                  <h3>{g.nummer} {g.bezeichnung}</h3>
                  <p>{[g.fremd ? 'außer Haus' : g.arbeitsplatz ? `${g.arbeitsplatz} ${g.platz ?? ''}`.trim() : null, `${stueck(g.offen)} offen`, mengentext(g.mengen) ? `gemeldet: ${mengentext(g.mengen)}` : null].filter(Boolean).join(' · ')}</p>
                  {[g.programm ? `Programm ${g.programm}` : null, g.werkzeugliste ? `Werkzeugliste ${g.werkzeugliste}` : null, g.pruefmitteltyp ? `Prüfmittel ${g.pruefmitteltyp}` : null].filter(Boolean).length > 0 ? <p>{[g.programm ? `Programm ${g.programm}` : null, g.werkzeugliste ? `Werkzeugliste ${g.werkzeugliste}` : null, g.pruefmitteltyp ? `Prüfmittel ${g.pruefmitteltyp}` : null].filter(Boolean).join(' · ')}</p> : null}
                  <p><StatusBadge tone={GANGSTATUS[g.status].tone}>{misst && g.phase ? `${PHASE[g.phase]} seit ${g.laeuftSeit ? seit(g.laeuftSeit) : ''}` : GANGSTATUS[g.status].text}</StatusBadge></p>
                </div>
                {schritt === 'haupt' ? (
                  <form className="tw-rm-form" noValidate onSubmit={(e) => { e.preventDefault(); const naechste = scanIn(person) ?? scanIn(eingabe.mehrgrund); if (naechste) scanne1(naechste); else if (mengen && !halt) sendeMenge('Fertig') }}>
                    {mengen ? (
                      <div className="tw-rm-mengen">
                        <label className="tw-rm-feld">Gut<input ref={mengenfeld} className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" autoComplete="off" maxLength={9} aria-invalid={fehler.gut ? true : undefined} value={gutText} onChange={(e) => tippe('gut', e.target.value)} />{fehler.gut ? <span className="tw-msg-error" role="alert">{fehler.gut}</span> : null}</label>
                        {g.nurFertig ? <label className="tw-rm-feld">Minuten (freiwillig)<input className="tw-rm-eingabe tw-rm-zahl" inputMode="decimal" autoComplete="off" maxLength={8} aria-invalid={fehler.dauerMin ? true : undefined} value={eingabe.dauer} onChange={(e) => tippe('dauer', e.target.value)} />{fehler.dauerMin ? <span className="tw-msg-error" role="alert">{fehler.dauerMin}</span> : null}</label> : null}
                        {eingabe.weitere.length > 0 ? <ul className="tw-list-plain tw-rm-weitere" aria-label="Abweichungen">{eingabe.weitere.map((z) => <li key={`${z.topf}${z.grund ?? ''}`}>{`${formatNumber(z.menge, 0)} ${TOPF[z.topf]}: ${name(z.grund)}`} <button type="button" className="tw-link" aria-label={`${TOPF[z.topf]} ${name(z.grund)} entfernen`} onClick={() => { setEingabe((x) => ({ ...x, weitere: x.weitere.filter((y) => y !== z) })); richte('haupt') }}>Entfernen</button></li>)}</ul> : null}
                        {zuViel || fehler.mehrgrund ? <label className="tw-rm-feld tw-rm-breit">{`Offen sind nur ${stueck(g.offen)}. Warum mehr?`}<input className="tw-rm-eingabe tw-rm-text" autoComplete="off" maxLength={500} aria-invalid={fehler.mehrgrund ? true : undefined} value={eingabe.mehrgrund} onChange={(e) => tippe('mehrgrund', e.target.value)} />{fehler.mehrgrund ? <span className="tw-msg-error" role="alert">Bitte den Grund angeben.</span> : null}</label> : null}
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
                      {a.zeichnung ? <a className="tw-btn tw-rm-knopf" href={inhaltUrl(a.zeichnung.dokument, a.zeichnung.version, true)} target="_blank" rel="noreferrer">Zeichnung</a> : null}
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
                    <p className="tw-rm-frage">{schritt === 'stoerung' ? 'Was ist gestört?' : 'Warum unterbrechen?'}</p>
                    <div className="tw-rm-knoepfe"><Gruende gruende={gruende} art={schritt === 'stoerung' ? 'Stoerung' : 'Unterbrechung'} laeuft={laeuft || wartend !== null} onWahl={(grund) => sende(schritt === 'stoerung' ? 'Stoerung' : 'Unterbrechung', { grund })} /><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={() => { setSchritt('haupt'); richte('haupt') }}>Zurück</button></div>
                  </div>
                )}
                {andere.length > 0 && schritt === 'haupt' ? (
                  <details className="tw-rm-andere"><summary>Anderer Arbeitsgang</summary>
                    <ul className="tw-list-plain">{andere.map((x) => <li key={x.id}><button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setWahl(x.id); setEingabe(LEER); setFehler({}); richte('haupt') }}>{`${x.nummer} ${x.bezeichnung}`}</button></li>)}</ul>
                  </details>
                ) : null}
              </>
            ) : null}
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
                      <span className="tw-rm-zeilenende">{stueck(z.offen)}<span>{z.endtermin ? `bis ${formatDate(z.endtermin)}` : 'ohne Termin'}</span></span>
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
