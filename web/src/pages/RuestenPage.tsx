import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Halterkarte, type Halterschritt, type Ruestziel } from '../components/werkzeuge/Halterkarte'
import { Halterzeilen } from '../components/werkzeuge/Halterzeilen'
import { Komponentenkarte } from '../components/werkzeuge/Komponentenkarte'
import { Grossfeld, Zahlfeld } from '../components/werkzeuge/Ruestfelder'
import { Maschinenwahl, Scankopf, scanbereit, useMagazine } from '../components/werkzeuge/Scankopf'
import { Werkzeuglistenverweis } from '../components/werkzeuge/Werkzeuglistenverweis'
import { Zusammenbau } from '../components/werkzeuge/Zusammenbau'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatDate, seit } from '../lib/datum'
import { melde, neuerSchluessel, scanne, type Rueckmeldung } from '../lib/fertigung'
import { formatNumber, parseNumber } from '../lib/format'
import { lesePlatz, merkePlatz } from '../lib/geraet'
import type { Route } from '../lib/router'
import { bestaetige } from '../lib/rueckfrage'
import { beantworteAbweichung, deute, getHalter, getRuestliste, getRuestvorrat, lagetext, orttext, resttext, type Halter, type Ruestfrage, type Ruestliste, type Ruestvorrat, type Ruestzeile, type Scanziel } from '../lib/ruesten'
import { getKomponente, stueck, type Komponente } from '../lib/werkzeuge'

type Offen = { art: 'halter'; h: Halter; start: Halterschritt } | { art: 'komponente'; k: Komponente } | { art: 'bauen'; typ: string } | { art: 'fertig' } | { art: 'zeit'; code: string; gang: string; laeuftSeit: string; meldung: Rueckmeldung } | null
interface Meldung { tone: Tone; title: string; text?: string }

/** Rüsten (WZ25): Karte scannen, sehen was im Magazin fehlt, einsetzen. Was schon steckt und reicht, macht keine Arbeit und steht unten. */
export function RuestenPage({ code, onOpen }: { code?: string; onOpen: (route: Route) => void }) {
  const darf = useDarf()
  const [maschine, setMaschine] = useState(lesePlatz)
  const magazine = useMagazine()
  const [vorrat, setVorrat] = useState<readonly Ruestvorrat[] | null>(null)
  const [frage, setFrage] = useState<Ruestfrage | null>(null)
  const [l, setL] = useState<Ruestliste | null>(null)
  const [offen, setOffen] = useState<Offen>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const fangRef = useRef<((ziel: Scanziel) => boolean) | null>(null)
  /** Zählt die Anfragen: Eine späte Antwort zur vorigen Karte ersetzt die neue nicht. */
  const folge = useRef(0)
  // Der Rechner im Büro oder ein Handarbeitsplatz hat kein Magazin; dann ist nichts vorgewählt.
  const hier = magazine?.some((m) => m.arbeitsplatz === maschine) ? maschine : magazine?.length === 1 ? magazine[0]?.arbeitsplatz ?? '' : ''

  const fehlschlag = (e: unknown, was: string, titel: string) => setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `„${was}“ gibt es nicht.` : titel, text: e instanceof ApiError && Object.keys(e.fields).length > 0 ? Object.values(e.fields).join(' ') : fehlertext(e) })
  const ladeListe = async (f: Ruestfrage, was: string) => {
    const n = ++folge.current
    try {
      const neu = await getRuestliste(f)
      if (n !== folge.current) return
      setFrage(f)
      setL(neu)
    } catch (e) { if (n === folge.current) fehlschlag(e, was, 'Rüstliste nicht geladen.') }
  }
  const oeffneListe = async (f: Ruestfrage, was: string) => { setMeldung(null); setOffen(null); await ladeListe(f, was) }
  const oeffneHalter = async (kennzeichen: string, einsetzen: boolean) => {
    setMeldung(null)
    try { const h = await getHalter(kennzeichen); setOffen({ art: 'halter', h, start: einsetzen && h.zustand === 'Bereit' && !h.gesperrt ? 'einsetzen' : 'haupt' }) } catch (e) { fehlschlag(e, kennzeichen, 'Halter nicht geladen.') }
  }
  const nimm = (ziel: Scanziel) => {
    if (fangRef.current?.(ziel)) return
    if (ziel.art === 'karte') { void oeffneListe({ code: ziel.code, arbeitsplatz: hier || undefined }, ziel.code); return }
    if (ziel.art === 'halter') { void oeffneHalter(ziel.kennzeichen, l !== null); return }
    setMeldung(null)
    getKomponente(ziel.nummer).then((k) => setOffen({ art: 'komponente', k }), (e: unknown) => fehlschlag(e, ziel.nummer, 'Werkzeug nicht geladen.'))
  }
  const zurListe = () => { setOffen(null); if (frage) void ladeListe(frage, frage.code ?? frage.liste ?? ''); scanbereit() }
  const vonRoute = useEffectEvent((was: string) => { const z = deute(was); if (z) nimm(z) })
  useEffect(() => {
    if (!code) return
    const uhr = window.setTimeout(() => vonRoute(code), 0)
    return () => window.clearTimeout(uhr)
  }, [code])
  useEffect(() => {
    if (!hier || l) return
    const ctrl = new AbortController()
    getRuestvorrat(hier, ctrl.signal).then(setVorrat, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Aufträge nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [hier, l])

  const schliesse = () => { folge.current++; setL(null); setFrage(null); setOffen(null); scanbereit() }
  const abgeschlossen = () => { setMeldung({ tone: 'positive', title: 'Liste abgeschlossen.' }); schliesse() }
  /** Zurück zum Rückmelden; läuft dort noch die Rüstzeit, steht sie vorher hier, sonst zählt sie weiter. */
  const beende = async () => {
    const code = l?.auftrag?.meldecode
    if (!l?.auftrag || !code || !darf('fertigung.rueckmeldung.melden')) { abgeschlossen(); return }
    const nummer = l.auftrag.bezug.schluessel.split('/')[1]
    const n = folge.current
    const a = await scanne(code, l.arbeitsplatz).then((s) => s.fertigungsauftrag, () => null)
    if (n !== folge.current) return
    const g = a?.halte.length === 0 ? a.arbeitsgaenge.find((x) => x.nummer === nummer) : undefined
    if (g?.status === 'Laeuft' && g.phase === 'Ruesten' && g.laeuftSeit) setOffen({ art: 'zeit', code, gang: `${g.nummer} ${g.bezeichnung}`, laeuftSeit: g.laeuftSeit, meldung: { schluessel: neuerSchluessel(), arbeitsgang: g.id, stand: g.version, art: 'RuestenFertig' } })
    else onOpen({ page: 'rueckmelden', code })
  }
  const beendeRuestzeit = async (code: string, m: Rueckmeldung) => {
    setMeldung(null)
    try { await melde(m); onOpen({ page: 'rueckmelden', code }) } catch (e) { setMeldung({ tone: 'negative', title: 'Rüstzeit nicht beendet.', text: fehlertext(e) }) }
  }
  const fertig = async () => {
    if (!l) return
    if (l.fehlen > 0 && !(await bestaetige({ titel: l.fehlen === 1 ? 'Ein Werkzeug fehlt noch' : `${formatNumber(l.fehlen, 0)} Werkzeuge fehlen noch`, text: 'Trotzdem abschließen? Die Liste steht beim nächsten Scan der Karte wieder so da.', aktion: 'Trotzdem abschließen', ton: 'normal' }))) return
    if (l.abweichungen.length > 0) setOffen({ art: 'fertig' })
    else await beende()
  }
  const antworte = async (vorschlagen: boolean) => {
    if (!l) return
    try { await beantworteAbweichung(l, vorschlagen) } catch (e) { setMeldung({ tone: 'negative', title: 'Nicht gesichert.', text: fehlertext(e) }); return }
    await beende()
  }
  const zielZu = (h: Halter, liste: Ruestliste): Ruestziel => {
    const zeile = liste.zeilen.find((z) => z.komplettwerkzeug === h.komplettwerkzeug)
    const fehlende = liste.zeilen.filter((z) => z.fehlen > 0)
    return { arbeitsplatz: liste.arbeitsplatz, platz: zeile?.platzVorschlag ?? null, stattFuer: liste.schluessel, statt: zeile ? [] : (fehlende.length > 0 ? fehlende : liste.zeilen).map((z) => ({ nummer: z.komplettwerkzeug, bezeichnung: z.bezeichnung, platz: z.platzVorschlag })) }
  }
  const bezug = l?.auftrag?.bezug ?? null
  const zurueckText = l ? 'Zur Rüstliste' : 'Schließen'
  return (
    <div className="tw-listpage tw-rm">
      <Scankopf titel="Rüsten" label="Karte oder Halter scannen, oder Auftrag eintippen" onZiel={nimm}>
        {l ? null : <Maschinenwahl magazine={magazine} wert={hier} onWahl={(n) => { setMaschine(n); merkePlatz(n); setVorrat(null) }} />}
      </Scankopf>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {offen?.art === 'halter' ? (
          <Halterkarte key={offen.h.kennzeichen} h={offen.h} bezug={bezug} maschine={hier} ziel={l ? zielZu(offen.h, l) : null} start={offen.start} fangRef={fangRef} zurueckText={zurueckText} onOeffne={(k) => void oeffneHalter(k, l !== null)} onStand={(h) => setOffen({ art: 'halter', h, start: 'haupt' })} onZurueck={zurListe}
            onGebucht={(h, text, was) => { setMeldung({ tone: 'positive', title: text }); if (was === 'eingesetzt' && l) zurListe(); else { setOffen({ art: 'halter', h, start: 'haupt' }); scanbereit() } }} />
        ) : offen?.art === 'komponente' ? (
          <Komponentenkarte key={offen.k.nummer} k={offen.k} bezug={bezug} zurueckText={zurueckText} onZurueck={zurListe} onStand={() => { getKomponente(offen.k.nummer).then((k) => setOffen({ art: 'komponente', k }), () => undefined) }} onGebucht={(k, text) => { setMeldung({ tone: 'positive', title: `${k.nummer}: ${text}` }); setOffen({ art: 'komponente', k }); scanbereit() }} />
        ) : offen?.art === 'bauen' ? (
          <section className="tw-card tw-rm-karte" aria-label="Zusammenbauen"><Zusammenbau key={offen.typ} typ={offen.typ} kennzeichen={null} bezug={bezug} fangRef={fangRef} onZurueck={zurListe} onFertig={(h) => { setMeldung({ tone: 'positive', title: `${h.kennzeichen} ist zusammengebaut.`, text: 'Jetzt in die Maschine einsetzen.' }); setOffen({ art: 'halter', h, start: l ? 'einsetzen' : 'haupt' }) }} /></section>
        ) : offen?.art === 'fertig' && l ? (
          <section className="tw-card tw-rm-karte" aria-labelledby="rz-abw">
            <h2 id="rz-abw" className="tw-rm-titel">Anders gerüstet als in der Werkzeugliste</h2>
            <ul className="tw-list-plain tw-wz-bestand">{l.abweichungen.map((a) => <li key={a.kennzeichen}><span className="tw-wz-ort">{`${a.genommen} statt ${a.statt}, Platz ${a.platz}`}</span><span className="tw-mono">{a.kennzeichen}</span></li>)}</ul>
            <p className="tw-rm-frage">Soll das in Zukunft so bleiben?</p>
            <div className="tw-rm-knoepfe"><button type="button" className="tw-btn tw-rm-knopf" onClick={() => void antworte(false)}>Nur dieses Mal</button><button type="button" className="tw-btn tw-rm-knopf" onClick={() => void antworte(true)}>Der Arbeitsvorbereitung vorschlagen</button><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={zurListe}>Zurück</button></div>
          </section>
        ) : offen?.art === 'zeit' && l ? (
          <section className="tw-card tw-rm-karte" aria-labelledby="rz-zeit">
            <h2 id="rz-zeit" className="tw-rm-titel">Liste abgeschlossen, die Rüstzeit läuft noch</h2>
            <p>{`${l.auftrag?.auftrag ?? ''}, Arbeitsgang ${offen.gang}: Rüsten seit ${seit(offen.laeuftSeit)}.`}</p>
            <div className="tw-rm-knoepfe"><button type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf tw-rm-haupt" onClick={() => void beendeRuestzeit(offen.code, offen.meldung)}>Rüstzeit beenden</button><button type="button" className="tw-btn tw-rm-knopf" onClick={abgeschlossen}>Weiterlaufen lassen</button></div>
          </section>
        ) : l ? <Liste l={l} onHalter={(k, einsetzen) => void oeffneHalter(k, einsetzen)} onBauen={(typ) => { setMeldung(null); setOffen({ art: 'bauen', typ }) }} onFertig={() => void fertig()} onAndere={() => { setMeldung(null); schliesse() }} />
          : <Vorrat maschine={hier} vorrat={vorrat} ohneMagazin={magazine?.length === 0} onKarte={(v) => void oeffneListe({ code: v.code, arbeitsplatz: hier }, v.auftrag)} onListe={(liste, n) => void oeffneListe({ liste, stueck: n }, liste)} />}
      </div>
    </div>
  )
}

function Vorrat({ maschine, vorrat, ohneMagazin, onKarte, onListe }: { maschine: string; vorrat: readonly Ruestvorrat[] | null; ohneMagazin: boolean; onKarte: (v: Ruestvorrat) => void; onListe: (liste: string, stueck: number) => void }) {
  const [liste, setListe] = useState('')
  const [anzahl, setAnzahl] = useState('1')
  const [fehler, setFehler] = useState<{ liste?: string; stueck?: string }>({})
  const sende = () => {
    const n = parseNumber(anzahl)
    const f = { ...(liste.trim() ? {} : { liste: 'Bitte die Nummer eintippen, zum Beispiel WL-00003.' }), ...(Number.isInteger(n) && n > 0 ? {} : { stueck: 'Bitte eine ganze Zahl ab 1.' }) }
    setFehler(f)
    if (Object.keys(f).length === 0) onListe(liste.trim().toUpperCase(), n)
  }
  return (
    <>
      {ohneMagazin ? <MessageStrip tone="information" title="Noch kein Magazin eingerichtet.">Unter „Werkzeugmagazin“ (WZ27) legt die Arbeitsvorbereitung fest, wie viele Plätze eine Maschine hat.</MessageStrip> : null}
      {maschine ? (
        <section className="tw-card" aria-labelledby="rz-vorrat">
          <header className="tw-card-head"><h2 id="rz-vorrat" className="tw-card-title">{`Als Nächstes an ${maschine}`}</h2></header>
          {vorrat?.length === 0 ? <p className="tw-rm-karte tw-muted">Hier wartet kein Auftrag mit Werkzeugliste.</p> : (
            <ul className="tw-list-plain tw-rm-vorrat">
              {vorrat?.map((v) => (
                <li key={`${v.auftrag}/${v.arbeitsgang}`}>
                  <button type="button" className="tw-rm-zeile" onClick={() => onKarte(v)}>
                    <span className="tw-rm-zeilentitel"><strong>{v.teil}</strong><span>{[`${v.auftrag}/${v.arbeitsgang}`, v.index ? `Index ${v.index}` : null, v.programm ? `Programm ${v.programm}` : null].filter(Boolean).join(' · ')}</span></span>
                    {v.laeuft ? <StatusBadge tone="information">läuft</StatusBadge> : null}{v.halt ? <StatusBadge tone="warning">angehalten</StatusBadge> : null}
                    <span className="tw-rm-zeilenende"><strong>{stueck(v.stueck)}</strong>{v.endtermin ? <span data-tag>{`bis ${formatDate(v.endtermin)}`}</span> : null}</span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </section>
      ) : null}
      <section className="tw-card tw-rm-karte" aria-label="Ohne Karte"><details className="tw-rm-andere"><summary>Ohne Karte: nach Werkzeugliste</summary>
        <form className="tw-rm-mengen" aria-label="Nach Werkzeugliste" noValidate onSubmit={(e) => { e.preventDefault(); sende() }}>
          <Grossfeld id="rz-liste" label="Werkzeugliste" fehler={fehler.liste}><input id="rz-liste" className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={20} aria-invalid={fehler.liste ? true : undefined} aria-describedby={fehler.liste ? 'rz-liste-msg' : undefined} value={liste} onChange={(e) => setListe(e.target.value)} /></Grossfeld>
          <Zahlfeld id="rz-stueck" label="Stück" wert={anzahl} onWert={setAnzahl} fehler={fehler.stueck} />
          <button type="submit" className="tw-btn tw-rm-knopf tw-rz-unten">Zeigen</button>
        </form>
      </details></section>
    </>
  )
}

function Liste({ l, onHalter, onBauen, onFertig, onAndere }: { l: Ruestliste; onHalter: (kennzeichen: string, einsetzen: boolean) => void; onBauen: (typ: string) => void; onFertig: () => void; onAndere: () => void }) {
  const a = l.auftrag
  const offen = l.zeilen.filter((z) => z.lage === 'Fehlt' || z.lage === 'ReichtNicht')
  const unklar = l.zeilen.filter((z) => z.lage === 'RestUnbekannt')
  const da = l.zeilen.filter((z) => z.lage === 'Steckt')
  return (
    <>
      <section className="tw-card tw-rm-karte" aria-labelledby="rz-auftrag">
        <div className="tw-rm-kopf">
          <div>
            <h2 id="rz-auftrag" className="tw-rm-titel">{a ? a.teil : `Werkzeugliste ${l.liste ?? ''}`}</h2>
            <p>{[a ? `${a.auftrag}/${a.arbeitsgang}` : null, `${l.arbeitsplatz} ${l.arbeitsplatzText ?? ''}`.trim(), stueck(l.stueck), l.programm ? `Programm ${l.programm}` : null].filter(Boolean).join(' · ')}</p>
            {l.liste ? <p><Werkzeuglistenverweis nummer={l.liste} vorsatz="Werkzeugliste " />{l.versionsnummer ? `, Version ${l.versionsnummer}` : ''}</p> : null}
          </div>
          {a?.index ? <p className="tw-rm-index"><span className="tw-label">Index</span>{a.index}</p> : null}
        </div>
        {a?.halt ? <MessageStrip tone="warning" title="Angehalten.">{a.halt}</MessageStrip> : null}
        {l.hinweise.map((h) => <MessageStrip key={h} tone="warning">{h}</MessageStrip>)}
        {l.zeilen.length === 0 ? null : l.fehlen > 0 ? <p className="tw-rz-summe"><strong>{l.fehlen === 1 ? '1 Werkzeug fehlt' : `${formatNumber(l.fehlen, 0)} Werkzeuge fehlen`}</strong>{l.frei === null ? '' : `, ${l.frei === 1 ? '1 Platz ist' : `${formatNumber(l.frei, 0)} Plätze sind`} frei${l.entladen > 0 ? `. Vorher ${formatNumber(l.entladen, 0)} entladen.` : '.'}`}</p>
          : unklar.length > 0 ? <MessageStrip tone="warning" title={unklar.length === 1 ? 'Bei einem Werkzeug ist der Rest unbekannt.' : `Bei ${formatNumber(unklar.length, 0)} Werkzeugen ist der Rest unbekannt.`}>Alle Werkzeuge stecken. Bitte nachsehen, ob die Schneiden für den Auftrag reichen.</MessageStrip>
            : <MessageStrip tone="positive" title="Alles da.">{l.zeilen.some((z) => z.bedarf === null) ? 'Alle Werkzeuge stecken.' : 'Alle Werkzeuge stecken und reichen für den Auftrag.'}</MessageStrip>}
        <div className="tw-rm-knoepfe">
          {l.zeilen.length > 0 ? <button type="button" className={`tw-btn tw-rm-knopf${l.fehlen === 0 ? ' tw-btn-emphasized tw-rm-haupt' : ''}`} onClick={onFertig}>Liste abschließen</button> : null}
          <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onAndere}>Anderer Auftrag</button>
        </div>
      </section>
      {l.entladen > 0 && l.vorschlag.length > 0 ? (
        <section className="tw-card" aria-labelledby="rz-entladen">
          <header className="tw-card-head"><h2 id="rz-entladen" className="tw-card-title">Zuerst entladen, dieser Auftrag braucht sie nicht</h2></header>
          <Halterzeilen zeilen={l.vorschlag} onHalter={(k) => onHalter(k, false)} />
        </section>
      ) : null}
      {offen.length > 0 ? (
        <section className="tw-card" aria-labelledby="rz-fehlt">
          <header className="tw-card-head"><h2 id="rz-fehlt" className="tw-card-title">Fehlt oder reicht nicht</h2></header>
          <ul className="tw-list-plain tw-rm-vorrat">{offen.map((z) => <Fehlzeile key={z.komplettwerkzeug} z={z} onHalter={onHalter} onBauen={onBauen} />)}</ul>
        </section>
      ) : null}
      {unklar.length > 0 ? (
        <section className="tw-card" aria-labelledby="rz-unklar">
          <header className="tw-card-head"><h2 id="rz-unklar" className="tw-card-title">Steckt, Rest unbekannt</h2></header>
          <ul className="tw-list-plain tw-rm-vorrat">{unklar.map((z) => <li key={z.komplettwerkzeug} className="tw-rz-zeile"><Werkzeugname z={z} /><StatusBadge tone="warning">bitte prüfen</StatusBadge><Gesteckt z={z} onHalter={onHalter} /></li>)}</ul>
        </section>
      ) : null}
      {da.length > 0 ? (
        <section className="tw-card" aria-labelledby="rz-da">
          <header className="tw-card-head"><h2 id="rz-da" className="tw-card-title">Steckt schon</h2></header>
          <ul className="tw-list-plain tw-rm-vorrat">{da.map((z) => <li key={z.komplettwerkzeug} className="tw-rz-zeile"><Werkzeugname z={z} /><Gesteckt z={z} onHalter={onHalter} /></li>)}</ul>
        </section>
      ) : null}
      {l.vorrichtungen.length > 0 ? (
        <section className="tw-card" aria-labelledby="rz-vorrichtung">
          <header className="tw-card-head"><h2 id="rz-vorrichtung" className="tw-card-title">Vorrichtungen</h2></header>
          <ul className="tw-list-plain tw-rm-vorrat">{l.vorrichtungen.map((v) => <li key={v.nummer} className="tw-rz-zeile"><div className="tw-rm-zeilentitel"><strong>{v.bezeichnung ?? v.nummer}</strong><span>{[v.nummer, v.bemerkung].filter(Boolean).join(' · ')}</span></div></li>)}</ul>
        </section>
      ) : null}
    </>
  )
}

const Werkzeugname = ({ z }: { z: Ruestzeile }) => (
  <div className="tw-rm-zeilentitel"><strong>{`${z.komplettwerkzeug} ${z.bezeichnung}`}</strong><span>{lagetext(z)}</span>{z.platztext || z.bemerkung ? <span>{[z.platztext ? `laut Liste Platz ${z.platztext}` : null, z.bemerkung].filter(Boolean).join(' · ')}</span> : null}</div>
)
const Gesteckt = ({ z, onHalter }: { z: Ruestzeile; onHalter: (k: string, einsetzen: boolean) => void }) => <>{z.steckt.map((h) => <button key={h.kennzeichen} type="button" className="tw-btn tw-rm-knopf" aria-label={`Platz ${h.platz ?? ''}, ${resttext(h)}, ${h.kennzeichen}`} onClick={() => onHalter(h.kennzeichen, false)}>{`Platz ${h.platz ?? ''}, ${resttext(h)}`}</button>)}</>

/** Eine Zeile, die noch Arbeit macht: Fertig Zusammengebautes zuerst, sonst zusammenbauen. */
function Fehlzeile({ z, onHalter, onBauen }: { z: Ruestzeile; onHalter: (k: string, einsetzen: boolean) => void; onBauen: (typ: string) => void }) {
  const bereit = z.bereit.slice(0, z.fehlen)
  return (
    <li className="tw-rz-zeile">
      <Werkzeugname z={z} />
      <StatusBadge tone={z.lage === 'Fehlt' ? 'negative' : 'warning'}>{z.lage === 'Fehlt' ? 'fehlt' : 'reicht nicht'}</StatusBadge>
      {z.gesperrt ? <p className="tw-rz-voll">Wird nicht mehr verwendet. Bitte die Arbeitsvorbereitung fragen, was stattdessen gilt.</p> : (
        <>
          <div className="tw-rm-knoepfe tw-rz-voll">
            {bereit.map((h) => <button key={h.kennzeichen} type="button" className="tw-btn tw-btn-emphasized tw-rm-knopf" onClick={() => onHalter(h.kennzeichen, true)}>{`${h.kennzeichen} einsetzen, liegt in ${orttext(h)}`}</button>)}
            {bereit.length < z.fehlen ? <button type="button" className="tw-btn tw-rm-knopf" aria-label={`${z.komplettwerkzeug} zusammenbauen`} onClick={() => onBauen(z.komplettwerkzeug)}>Zusammenbauen</button> : null}
            <Gesteckt z={z} onHalter={onHalter} />
          </div>
          {bereit.length + z.montierbar < z.fehlen ? <p className="tw-rz-voll">{`${z.montierbar === 0 ? 'Im Schrank fehlen Teile dafür' : `Die Teile im Schrank reichen nur für ${z.montierbar}`}${z.knapp.length > 0 ? `: ${z.knapp.join(', ')}.` : '.'}`}</p> : null}
        </>
      )}
    </li>
  )
}
