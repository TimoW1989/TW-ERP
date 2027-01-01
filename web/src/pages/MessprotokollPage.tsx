import { useCallback, useEffect, useEffectEvent, useRef, useState, useSyncExternalStore } from 'react'
import { Kamerascan, kameraMoeglich } from '../components/fertigung/Kamerascan'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { Geraet, Messkarte } from '../components/pruefmittel/Messkarte'
import { useScan } from '../components/werkzeuge/useScan'
import { ApiError, fehlertext } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { Messsitzung, beginneProtokoll, getProtokolle, messtext, nachkommastellen, nimmNormal, pruefmittelnummer, scanPruefmittel, temperaturvorgabe, type Protokollzeile } from '../lib/messprotokoll'
import { getPruefmittel, getTypen, getVorgang, type Pruefmittel, type Typ, type Vorgangsausgabe } from '../lib/pruefmittel'
import { zeitpunkt } from '../lib/protokoll'
import { hrefFor, type Route } from '../lib/router'

const KEIN_ABO = () => () => undefined
interface Meldung { tone: Tone; title: string; text?: string; statt?: string }

/** Prüfmittel kalibrieren (PM11): scannen, Normal scannen, je Messpunkt eine Zahl, abschließen. Alles mit Handschuhen am Tablet; jeder Wert ist gleich gesichert. */
export function MessprotokollPage({ nummer, onOpen }: { nummer?: string; onOpen: (r: Route) => void }) {
  const [p, setP] = useState<Pruefmittel | null>(null)
  const [sitzung, setSitzung] = useState<Messsitzung | null>(null)
  const [typen, setTypen] = useState<readonly Typ[]>([])
  const [angefangen, setAngefangen] = useState<readonly Protokollzeile[] | null>(null)
  const [meldung, setMeldung] = useState<Meldung | null>(null)
  const [code, setCode] = useState('')
  const [laeuft, setLaeuft] = useState(false)
  const [kamera, setKamera] = useState(false)
  const [stoss, setStoss] = useState(0)
  const scanfeld = useRef<HTMLInputElement>(null)
  const wartend = useRef<string | null>(null)
  const status = useSyncExternalStore(sitzung?.abonniere ?? KEIN_ABO, () => sitzung?.stand().a.vorgang.status ?? null)
  /** Scans laufen nacheinander: Wer zwei Normale schnell hintereinander scannt, beginnt trotzdem nur ein Protokoll. */
  const reihe = useRef<Promise<unknown>>(Promise.resolve())

  const oeffne = useCallback((x: Pruefmittel, v: Vorgangsausgabe) => {
    const s = new Messsitzung(v, Math.max(nachkommastellen(x.aufloesung), ...v.protokoll?.punkte.map((m) => nachkommastellen(m.soll)) ?? []))
    setSitzung(s)
    s.weiter()
    return s
  }, [])
  useEffect(() => {
    const ctrl = new AbortController()
    const lade = async () => {
      if (!nummer) { setAngefangen(await getProtokolle(ctrl.signal)); return }
      const [x, t] = await Promise.all([getPruefmittel(nummer, ctrl.signal), getTypen(ctrl.signal)])
      const vorgang = x.inArbeit ?? x.vorgaenge.find((v) => v.status === 'Erfasst' && v.mitProtokoll)?.nummer
      const v = vorgang ? await getVorgang(vorgang, ctrl.signal) : null
      if (ctrl.signal.aborted) return
      setP(x)
      setTypen(t)
      if (v?.protokoll) oeffne(x, v)
    }
    lade().catch((e: unknown) => {
      if (ctrl.signal.aborted) return
      const weg = e instanceof ApiError && e.status === 404
      setMeldung({ tone: 'negative', title: weg ? `Prüfmittel ${nummer ?? ''} gibt es nicht.` : 'Nicht geladen.', text: weg ? 'Bitte die Nummer prüfen oder noch einmal scannen.' : fehlertext(e) })
    })
    return () => ctrl.abort()
  }, [nummer, oeffne, stoss])
  const zumScan = () => scanfeld.current?.focus()
  useEffect(() => { zumScan() }, [])

  const nimm = async (gescannt: string) => {
    if (!p) return
    setMeldung(null)
    setLaeuft(true)
    try {
      if (sitzung) await sitzung.tue(() => nimmNormal(sitzung.nummer, gescannt))
      else oeffne(p, await beginneProtokoll(p.nummer, gescannt))
    } catch (e) {
      const grund = e instanceof ApiError ? e.fields.normale : undefined
      setMeldung({ tone: 'negative', title: grund ? `${gescannt} geht hier nicht.` : 'Nicht übernommen.', text: grund ?? fehlertext(e), statt: grund ? gescannt : undefined })
      zumScan()
    }
    setLaeuft(false)
  }
  const gescannt = (roh: string) => {
    const wert = pruefmittelnummer(roh)
    setCode('')
    setKamera(false)
    if (!wert) return
    // Noch beim Laden: Der Scan gilt, sobald klar ist, was offen ist.
    if (nummer && !p && !meldung) { wartend.current = roh; return }
    if (!p || (status !== null && status !== 'InArbeit' && wert.toUpperCase() !== p.nummer.toUpperCase())) { onOpen({ page: 'messprotokoll', nummer: wert }); return }
    if (status === 'Abgeschlossen' || status === 'Storniert') { setP(null); setSitzung(null); setStoss((n) => n + 1); return }
    if (wert.toUpperCase() === p.nummer.toUpperCase()) { setMeldung({ tone: 'information', title: `${p.nummer} ist schon offen.`, text: status === 'Erfasst' ? undefined : 'Jetzt das Normal scannen, gegen das gemessen wird.' }); return }
    reihe.current = reihe.current.then(() => nimm(wert))
  }
  useScan(gescannt, scanPruefmittel)
  const holeNach = useEffectEvent(() => { const roh = wartend.current; wartend.current = null; if (roh !== null) gescannt(roh) })
  useEffect(() => { if (p) holeNach() }, [p])
  const onTaste = useEffectEvent((e: KeyboardEvent) => { if (e.key === 'F3') { e.preventDefault(); onOpen(nummer ? { page: 'messprotokoll' } : { page: 'pruefmittelliste' }) } })
  useEffect(() => {
    const h = (e: KeyboardEvent) => onTaste(e)
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  return (
    <div className="tw-listpage tw-rm tw-mp-seite">
      <header className="tw-objhead">
        <h1 className="tw-objhead-title">Kalibrieren</h1>
        <form className="tw-rm-scan" role="search" noValidate onSubmit={(e) => { e.preventDefault(); gescannt(code) }}>
          <label htmlFor="mp-code" className="tw-label">{p && (status === null || status === 'InArbeit') ? 'Normal scannen oder Nummer eintippen' : `${p ? 'Nächstes Prüfmittel' : 'Prüfmittel'} scannen oder Nummer eintippen`}</label>
          <div className="tw-rm-scanzeile">
            <input ref={scanfeld} id="mp-code" className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={60} value={code} onChange={(e) => setCode(e.target.value)} />
            {kameraMoeglich() ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => setKamera(true)}>Kamera</button> : null}
          </div>
        </form>
      </header>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)} actions={meldung.statt && meldung.statt !== p?.nummer ? <a className="tw-btn tw-rm-knopf" href={hrefFor({ page: 'messprotokoll', nummer: meldung.statt })}>{`${meldung.statt} kalibrieren`}</a> : undefined}>{meldung.text}</MessageStrip> : null}
        {p && sitzung ? <Messkarte key={sitzung.nummer} p={p} sitzung={sitzung} zumScan={zumScan} />
          : p ? <Vorbereitung p={p} typen={typen} laeuft={laeuft} />
          : !nummer ? <Angefangene zeilen={angefangen} onOpen={onOpen} /> : null}
      </div>
      {kamera ? <Kamerascan onCode={gescannt} onAbbruch={() => setKamera(false)} /> : null}
    </div>
  )
}

function Angefangene({ zeilen, onOpen }: { zeilen: readonly Protokollzeile[] | null; onOpen: (r: Route) => void }) {
  return (
    <section className="tw-card" aria-labelledby="mp-angefangen">
      <header className="tw-card-head"><h2 id="mp-angefangen" className="tw-card-title">Angefangen</h2><a className="tw-btn tw-btn-transparent tw-rm-knopf" href={hrefFor({ page: 'pruefmittelliste' })}>Was ist fällig?</a></header>
      {zeilen?.length === 0 ? <p className="tw-card-section tw-muted">Kein angefangenes Protokoll. Zum Beginnen das Etikett des Prüfmittels scannen.</p> : null}
      {zeilen && zeilen.length > 0 ? (
        <ul className="tw-list-plain tw-rm-vorrat">
          {zeilen.map((z) => (
            <li key={z.vorgang}>
              <button type="button" className="tw-rm-zeile" onClick={() => onOpen({ page: 'messprotokoll', nummer: z.pruefmittel })}>
                <span className="tw-rm-zeilentitel"><strong>{z.bezeichnung}</strong><span data-tag>{`${z.pruefmittel} · ${z.von} · ${zeitpunkt(z.am)}`}</span></span>
                <span className="tw-rm-zeilenende">{`${z.gemessen} von ${z.punkte}`}<span>gemessen</span></span>
              </button>
            </li>
          ))}
        </ul>
      ) : null}
    </section>
  )
}

/** Vor dem ersten Scan des Normals: woran man das Gerät erkennt, was vorzubereiten ist und was gebraucht wird. Es ist noch nichts angelegt. */
function Vorbereitung({ p, typen, laeuft }: { p: Pruefmittel; typen: readonly Typ[]; laeuft: boolean }) {
  const pflegen = useDarf()('pruefmittel.pruefmittel.aendern')
  const { temperaturVon: von, temperaturBis: bis, normale, punkte } = p.plan
  const grund = p.status === 'Ausgemustert' ? 'Es ist ausgemustert.' : p.klasse === 'Hilfsmittel' ? 'Hilfsmittel werden nicht kalibriert.' : punkte.length === 0 ? 'Dafür sind noch keine Messpunkte eingetragen.' : null
  const temperatur = temperaturvorgabe(von, bis)
  const stellen = Math.max(0, ...punkte.map((x) => nachkommastellen(x.soll)))
  return (
    <section className="tw-card tw-rm-karte" aria-labelledby="mp-titel">
      <Geraet p={p} />
      {grund ? (
        <MessageStrip tone="warning" title="Kein Messprotokoll möglich." actions={punkte.length === 0 && p.klasse !== 'Hilfsmittel' && pflegen ? <a className="tw-btn tw-rm-knopf" href={hrefFor({ page: 'pruefmittel', nummer: p.nummer })}>Messpunkte eintragen</a> : undefined}>{grund}</MessageStrip>
      ) : (
        <>
          <div className="tw-rm-gang">
            <h3>Vorbereiten</h3>
            <p>{`Reinigen und auf Beschädigungen ansehen.${temperatur ? ` Zusammen mit dem Normal temperieren, ${temperatur}.` : ''}`}</p>
            {p.vorEinsatz ? <p>{p.vorEinsatz}</p> : null}
          </div>
          <div className="tw-rm-gang">
            <h3>{laeuft ? 'Normal wird geprüft …' : 'Dann das Normal scannen'}</h3>
            <p>{normale.length > 0 ? `Gebraucht: ${normale.map((n) => typen.find((t) => t.schluessel === n)?.bezeichnung ?? n).join(', ')}. ` : ''}{`${punkte.length === 1 ? '1 Messpunkt' : `${punkte.length} Messpunkte`}: ${punkte.map((x) => messtext(x.soll, stellen)).slice(0, 12).join(' · ')}${punkte.length > 12 ? ' …' : ''} ${p.einheit ?? ''}`}</p>
          </div>
        </>
      )}
    </section>
  )
}
