import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Halterkarte } from '../components/werkzeuge/Halterkarte'
import { Halterzeilen } from '../components/werkzeuge/Halterzeilen'
import { Komponentenkarte } from '../components/werkzeuge/Komponentenkarte'
import { Maschinenwahl, Scankopf, scanbereit, useMagazine } from '../components/werkzeuge/Scankopf'
import { Zusammenbau } from '../components/werkzeuge/Zusammenbau'
import { ApiError, fehlertext } from '../lib/api'
import { formatNumber } from '../lib/format'
import { lesePlatz } from '../lib/geraet'
import type { Listenseite } from '../lib/listenseite'
import { hrefFor } from '../lib/router'
import { HALTERZUSTAND, deute, getHalter, getHalterliste, getRuestliste, type Halter, type Halterzeile, type Halterzustand, type Ruestkopf, type Scanziel } from '../lib/ruesten'
import { getKomponente, type Komponente } from '../lib/werkzeuge'

type Offen = { art: 'halter'; h: Halter } | { art: 'komponente'; k: Komponente } | { art: 'bauen'; kennzeichen: string | null } | null
const FILTER: readonly { zustand: Halterzustand | ''; text: string }[] = [{ zustand: '', text: 'Alle' }, { zustand: 'Bereit', text: HALTERZUSTAND.Bereit.text }, { zustand: 'InMaschine', text: HALTERZUSTAND.InMaschine.text }, { zustand: 'Verschlissen', text: HALTERZUSTAND.Verschlissen.text }, { zustand: 'Zerlegt', text: HALTERZUSTAND.Zerlegt.text }]

/** Gescannt („WHH-00003“) oder getippt wie ein vergebenes Kennzeichen („H-00003“). */
const KENNZEICHEN = /^(WH\S*\d\S*|(?!T-)[A-Z]{1,3}-\d+)$/i

/** Werkzeugausgabe (WZ31): scannen und buchen. Halter, Fach oder Auftragskarte erkennt die Seite selbst; ohne Scanner sucht dasselbe Feld. */
export function AusgabePage({ code }: { code?: string }) {
  const [offen, setOffen] = useState<Offen>(null)
  const [auftrag, setAuftrag] = useState<Ruestkopf | null>(null)
  /** Karte, deren Arbeitsgang keine Maschine nennt. */
  const [ohneMaschine, setOhneMaschine] = useState<string | null>(null)
  const [maschine, setMaschine] = useState(lesePlatz)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const [suche, setSuche] = useState('')
  const [zustand, setZustand] = useState<Halterzustand | ''>('')
  const [liste, setListe] = useState<Listenseite<Halterzeile> | null>(null)
  const [stand, setStand] = useState(0)
  const fangRef = useRef<((ziel: Scanziel) => boolean) | null>(null)
  /** Zählt die Scans: Eine späte Antwort zum vorigen ersetzt den neuen nicht. */
  const folge = useRef(0)
  useEffect(() => {
    const ctrl = new AbortController()
    getHalterliste({ suche, zustand, groesse: 50 }, ctrl.signal).then(setListe, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: 'Werkzeuge nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [suche, zustand, stand])

  const hole = async <T,>(was: string, lade: () => Promise<T>, danach: (x: T) => void, sonst?: () => void) => {
    const n = ++folge.current
    setMeldung(null)
    try {
      const x = await lade()
      if (n === folge.current) danach(x)
    } catch (e) {
      if (n !== folge.current) return
      const weg = e instanceof ApiError && e.status === 404
      if (weg && sonst) sonst()
      else setMeldung({ tone: 'negative', title: weg ? `„${was}“ gibt es nicht.` : 'Nicht geladen.', text: fehlertext(e) })
    }
  }
  const oeffneHalter = (kennzeichen: string, sonst?: () => void) => void hole(kennzeichen, () => getHalter(kennzeichen), (h) => setOffen({ art: 'halter', h }), sonst)
  const nimmKarte = (karte: string, an: string) => void hole(karte, async () => {
    try { return await getRuestliste({ code: karte, arbeitsplatz: an || undefined }) } catch (e) {
      if (e instanceof ApiError && e.fields.arbeitsplatz) return null
      throw e
    }
  }, (l) => { setOhneMaschine(l ? null : karte); if (l) { setAuftrag(l.auftrag); setMaschine(an) } })
  const nimm = (ziel: Scanziel, getippt: string) => {
    if (fangRef.current?.(ziel)) return
    setOhneMaschine(null)
    if (ziel.art === 'karte') nimmKarte(ziel.code, lesePlatz())
    else if (ziel.art === 'komponente') void hole(ziel.nummer, () => getKomponente(ziel.nummer), (k) => setOffen({ art: 'komponente', k }))
    else {
      const zeigeSuche = () => { folge.current++; setMeldung(null); setOffen(null); setZustand(''); setSuche(getippt) }
      // „T-10001“ oder „Fräser“ ist kein Kennzeichen, sondern ein Suchwort.
      // Ein frisch beklebter Halter ist noch nicht bekannt: Er wird es mit dem ersten Zusammenbau.
      const neu = () => { setMeldung({ tone: 'information', title: `${ziel.kennzeichen} ist neu.`, text: 'Bitte wählen, welches Werkzeug darin steckt.' }); setOffen({ art: 'bauen', kennzeichen: ziel.kennzeichen }) }
      if (KENNZEICHEN.test(getippt)) oeffneHalter(ziel.kennzeichen, /^WH/i.test(getippt) ? neu : zeigeSuche)
      else zeigeSuche()
    }
  }
  const vonRoute = useEffectEvent((was: string) => { const z = deute(was); if (z) nimm(z, was) })
  useEffect(() => {
    if (!code) return
    const uhr = window.setTimeout(() => vonRoute(code), 0)
    return () => window.clearTimeout(uhr)
  }, [code])
  const schliesse = () => { folge.current++; setOffen(null); setStand((s) => s + 1); scanbereit() }
  const gebucht = (neu: Offen, title: string, text?: string) => { setMeldung({ tone: 'positive', title, text }); setOffen(neu); scanbereit() }
  const bezug = auftrag?.bezug ?? null
  return (
    <div className="tw-listpage tw-rm">
      <Scankopf titel="Werkzeugausgabe" label="Halter, Fach oder Karte scannen, oder suchen" onZiel={nimm} />
      <div className="tw-listbody">
        {auftrag ? (
          <MessageStrip tone="information" title={`Gebucht wird für ${auftrag.auftrag}/${auftrag.arbeitsgang}.`} actions={<><a className="tw-btn tw-rm-knopf" href={hrefFor({ page: 'ruesten', code: auftrag.bezug.schluessel })}>Rüstliste</a><button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setAuftrag(null); scanbereit() }}>Ohne Auftrag</button></>}>{auftrag.teil}</MessageStrip>
        ) : null}
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {ohneMaschine ? <Maschinenfrage karte={ohneMaschine} onWahl={(n) => nimmKarte(ohneMaschine, n)} onZurueck={() => { setOhneMaschine(null); scanbereit() }} /> : null}
        {offen?.art === 'halter' ? <Halterkarte key={offen.h.kennzeichen} h={offen.h} bezug={bezug} maschine={maschine} fangRef={fangRef} zurueckText="Schließen" onStand={(h) => setOffen({ art: 'halter', h })} onOeffne={(k) => oeffneHalter(k)} onZurueck={schliesse} onGebucht={(h, text) => gebucht({ art: 'halter', h }, text)} />
          : offen?.art === 'komponente' ? <Komponentenkarte key={offen.k.nummer} k={offen.k} bezug={bezug} zurueckText="Schließen" onZurueck={schliesse} onStand={() => { getKomponente(offen.k.nummer).then((k) => setOffen({ art: 'komponente', k }), () => undefined) }} onGebucht={(k, text) => gebucht({ art: 'komponente', k }, `${k.nummer}: ${text}`, k.bestellvorschlag > 0 ? 'Der Meldebestand ist erreicht, das Werkzeug steht jetzt zum Nachbestellen an.' : undefined)} />
          : offen?.art === 'bauen' ? <section className="tw-card tw-rm-karte" aria-label="Zusammenbauen"><Zusammenbau key={offen.kennzeichen} typ={null} kennzeichen={offen.kennzeichen} bezug={bezug} fangRef={fangRef} onZurueck={schliesse} onFertig={(h) => gebucht({ art: 'halter', h }, `${h.kennzeichen} ist zusammengebaut.`)} /></section>
          : (
            <>
              <div className="tw-rm-knoepfe"><button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setMeldung(null); setOffen({ art: 'bauen', kennzeichen: null }) }}>Werkzeug zusammenbauen</button></div>
              <section className="tw-card" aria-labelledby="rz-liste-titel">
                <header className="tw-card-head"><h2 id="rz-liste-titel" className="tw-card-title">{suche ? `Halter zu „${suche}“` : 'Halter'}</h2>{suche ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => { setSuche(''); scanbereit() }}>Alle zeigen</button> : null}</header>
                <fieldset className="tw-rm-toepfe tw-rz-filter"><legend className="tw-visually-hidden">Zustand</legend>{FILTER.map((f) => <label key={f.zustand} className="tw-rm-topf"><input type="radio" name="rz-zustand" checked={zustand === f.zustand} onChange={() => setZustand(f.zustand)} />{f.text}</label>)}</fieldset>
                {liste?.zeilen.length === 0 ? <p className="tw-rm-karte tw-muted">{suche ? 'Kein Halter gefunden. Einzelne Fräser und Platten stehen unter „Werkzeuge“ (WZ05).' : zustand ? 'Hier ist gerade keiner.' : 'Noch kein Werkzeug zusammengebaut.'}</p> : <Halterzeilen zeilen={liste?.zeilen ?? []} onHalter={(k) => oeffneHalter(k)} />}
                {liste && liste.treffer > liste.zeilen.length ? <p className="tw-rm-karte tw-muted">{`${formatNumber(liste.treffer - liste.zeilen.length, 0)} weitere. Oben eintippen, wonach gesucht wird, zum Beispiel „T-10001“.`}</p> : null}
              </section>
            </>
          )}
      </div>
    </div>
  )
}

/** Am Arbeitsgang steht keine Maschine und am Gerät auch nicht: hier wählen, gilt nur für diese Karte. */
function Maschinenfrage({ karte, onWahl, onZurueck }: { karte: string; onWahl: (nummer: string) => void; onZurueck: () => void }) {
  const magazine = useMagazine()
  return (
    <section className="tw-card tw-rm-karte" aria-labelledby="rz-maschinenfrage">
      <h2 id="rz-maschinenfrage" className="tw-rm-titel">An welcher Maschine?</h2>
      <p>{`Zur Karte ${karte} ist keine Maschine eingetragen.`}</p>
      {magazine?.length === 0 ? <MessageStrip tone="warning" title="Noch kein Magazin eingerichtet.">Unter „Werkzeugmagazin“ (WZ27) legt die Arbeitsvorbereitung fest, wie viele Plätze eine Maschine hat.</MessageStrip> : <div><Maschinenwahl magazine={magazine} wert="" onWahl={onWahl} /></div>}
      <div className="tw-rm-knoepfe"><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>Abbrechen</button></div>
    </section>
  )
}
