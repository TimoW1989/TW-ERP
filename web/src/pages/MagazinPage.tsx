import { useEffect, useRef, useState } from 'react'
import { MessageStrip, type Tone } from '../components/MessageStrip'
import { StatusBadge } from '../components/StatusBadge'
import { Halterkarte } from '../components/werkzeuge/Halterkarte'
import { Wahlfeld, Zahlfeld } from '../components/werkzeuge/Ruestfelder'
import { Maschinenwahl, Scankopf, scanbereit, useMagazine } from '../components/werkzeuge/Scankopf'
import { uebrige, useSenden } from '../components/werkzeuge/useSenden'
import { ApiError, fehlertext, getArbeitsplaetze } from '../lib/api'
import { useDarf } from '../lib/berechtigungen'
import { formatNumber } from '../lib/format'
import { merkePlatz } from '../lib/geraet'
import type { Route } from '../lib/router'
import { bereiche, freiePlaetze, getHalter, getMagazin, pflegeMagazin, resttext, type Halter, type Magazin, type Magazinzeile, type Scanziel } from '../lib/ruesten'
import { lies } from '../lib/werkzeuge'

/** Werkzeugmagazin (WZ27): was in welcher Maschine auf welchem Platz steckt. Ein Tipp auf den Platz öffnet das Werkzeug. */
export function MagazinPage({ arbeitsplatz, onOpen }: { arbeitsplatz?: string; onOpen: (route: Route) => void }) {
  const darf = useDarf()
  const [stand, setStand] = useState(0)
  const magazine = useMagazine(stand)
  const [m, setM] = useState<Magazin | null>(null)
  const [h, setH] = useState<Halter | null>(null)
  const [pflege, setPflege] = useState(false)
  const [meldung, setMeldung] = useState<{ tone: Tone; title: string; text?: string } | null>(null)
  const fangRef = useRef<((ziel: Scanziel) => boolean) | null>(null)
  useEffect(() => {
    if (!arbeitsplatz) return
    const ctrl = new AbortController()
    getMagazin(arbeitsplatz, ctrl.signal).then(setM, (e: unknown) => { if (!ctrl.signal.aborted) setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `Den Arbeitsplatz ${arbeitsplatz} gibt es nicht.` : 'Magazin nicht geladen.', text: fehlertext(e) }) })
    return () => ctrl.abort()
  }, [arbeitsplatz, stand])

  const oeffne = (kennzeichen: string) => {
    setMeldung(null)
    getHalter(kennzeichen).then((x) => { setPflege(false); setH(x) }, (e: unknown) => setMeldung({ tone: 'negative', title: e instanceof ApiError && e.status === 404 ? `Den Halter „${kennzeichen}“ gibt es nicht.` : 'Halter nicht geladen.', text: fehlertext(e) }))
  }
  const nimm = (ziel: Scanziel) => {
    if (fangRef.current?.(ziel)) return
    if (ziel.art === 'halter') oeffne(ziel.kennzeichen)
    else if (ziel.art === 'karte') onOpen({ page: 'ruesten', code: ziel.code })
    else onOpen({ page: 'werkzeugausgabe', code: ziel.nummer })
  }
  const zurueck = () => { setH(null); setStand((s) => s + 1); scanbereit() }
  const aendern = darf('werkzeuge.stamm.aendern')
  const gesichert = (titel: string) => { setPflege(false); setMeldung({ tone: 'positive', title: titel }); setStand((s) => s + 1) }
  const frei = m ? freiePlaetze(m) : []
  return (
    <div className="tw-listpage tw-rm">
      <Scankopf titel="Werkzeugmagazin" label="Halter scannen oder Kennzeichen eintippen" onZiel={nimm}>
        {magazine && magazine.length > 0 ? <Maschinenwahl magazine={magazine} wert={arbeitsplatz ?? ''} onWahl={(n) => { merkePlatz(n); onOpen({ page: 'werkzeugmagazin', arbeitsplatz: n }) }} /> : null}
      </Scankopf>
      <div className="tw-listbody">
        {meldung ? <MessageStrip tone={meldung.tone} title={meldung.title} onClose={() => setMeldung(null)}>{meldung.text}</MessageStrip> : null}
        {h ? <Halterkarte key={h.kennzeichen} h={h} bezug={null} maschine={arbeitsplatz ?? ''} fangRef={fangRef} zurueckText={arbeitsplatz ? 'Zum Magazin' : 'Schließen'} onStand={setH} onOeffne={oeffne} onZurueck={zurueck} onGebucht={(neu, text) => { setH(neu); setMeldung({ tone: 'positive', title: text }); scanbereit() }} />
          : pflege ? <Pflege m={arbeitsplatz ? m : null} onFertig={gesichert} onZurueck={() => setPflege(false)} />
          : !arbeitsplatz ? <Uebersicht magazine={magazine} onWahl={(n) => onOpen({ page: 'werkzeugmagazin', arbeitsplatz: n })} onNeu={aendern ? () => setPflege(true) : null} />
          : m ? (
            <>
              <section className="tw-card tw-rm-karte" aria-labelledby="rz-magazin">
                <h2 id="rz-magazin" className="tw-rm-titel">{`${m.arbeitsplatz} ${m.bezeichnung ?? ''}`.trim()}</h2>
                {m.plaetze === null ? <MessageStrip tone="information" title="Noch kein Magazin eingerichtet.">{aendern ? 'Bitte festlegen, wie viele Plätze es hat.' : 'Die Arbeitsvorbereitung legt fest, wie viele Plätze es hat.'}</MessageStrip>
                  : <p>{frei.length === 0 ? `Alle ${formatNumber(m.plaetze, 0)} Plätze sind belegt.` : <><strong>{`${formatNumber(frei.length, 0)} von ${formatNumber(m.plaetze, 0)} Plätzen frei:`}</strong> {bereiche(frei)}</>}</p>}
                <div className="tw-rm-knoepfe">
                  {aendern ? <button type="button" className={`tw-btn tw-rm-knopf${m.plaetze === null ? ' tw-btn-emphasized' : ''}`} onClick={() => { setMeldung(null); setPflege(true) }}>{m.plaetze === null ? 'Magazin einrichten' : 'Platzzahl ändern'}</button> : null}
                  <button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={() => onOpen({ page: 'werkzeugmagazin' })}>Alle Maschinen</button>
                </div>
              </section>
              {m.belegt.length > 0 ? (
                <section className="tw-card" aria-labelledby="rz-belegt">
                  <header className="tw-card-head"><h2 id="rz-belegt" className="tw-card-title">Belegte Plätze</h2></header>
                  <ul className="tw-list-plain tw-rm-vorrat">
                    {m.belegt.map((x) => (
                      <li key={x.kennzeichen}>
                        <button type="button" className="tw-rm-zeile" onClick={() => oeffne(x.kennzeichen)}>
                          <span className="tw-rz-platz"><span className="tw-visually-hidden">Platz </span>{x.platz}</span>
                          <span className="tw-rm-zeilentitel"><strong>{`${x.komplettwerkzeug ?? ''} ${x.bezeichnung ?? ''}`.trim()}</strong><span>{x.kennzeichen}</span></span>
                          {x.fest ? <StatusBadge tone="neutral">bleibt stecken</StatusBadge> : null}
                          {x.gesperrt ? <StatusBadge tone="warning">nicht mehr verwenden</StatusBadge> : null}
                          {x.eingetragen ? null : <StatusBadge tone="warning">Maße nicht eingetragen</StatusBadge>}
                          {x.zustand === 'Verschlissen' ? <StatusBadge tone="negative">verbraucht</StatusBadge> : <span className="tw-rm-zeilenende">{resttext(x)}</span>}
                        </button>
                      </li>
                    ))}
                  </ul>
                </section>
              ) : null}
            </>
          ) : null}
      </div>
    </div>
  )
}

function Uebersicht({ magazine, onWahl, onNeu }: { magazine: readonly Magazinzeile[] | null; onWahl: (arbeitsplatz: string) => void; onNeu: (() => void) | null }) {
  return (
    <section className="tw-card" aria-labelledby="rz-maschinen">
      <header className="tw-card-head"><h2 id="rz-maschinen" className="tw-card-title">Maschinen</h2></header>
      {magazine?.length === 0 ? <p className="tw-rm-karte tw-muted">Noch kein Magazin eingerichtet.</p> : (
        <ul className="tw-list-plain tw-rm-vorrat">
          {magazine?.map((x) => (
            <li key={x.arbeitsplatz}>
              <button type="button" className="tw-rm-zeile" onClick={() => onWahl(x.arbeitsplatz)}>
                <span className="tw-rm-zeilentitel"><strong>{`${x.arbeitsplatz} ${x.bezeichnung ?? ''}`.trim()}</strong><span>{`${formatNumber(x.belegt, 0)} von ${formatNumber(x.plaetze, 0)} Plätzen belegt`}</span></span>
                {x.verschlissen > 0 ? <StatusBadge tone="negative">{`${formatNumber(x.verschlissen, 0)} verbraucht`}</StatusBadge> : null}
              </button>
            </li>
          ))}
        </ul>
      )}
      {onNeu ? <div className="tw-rm-knoepfe tw-rm-karte"><button type="button" className="tw-btn tw-rm-knopf" onClick={onNeu}>Weiteres Magazin einrichten</button></div> : null}
    </section>
  )
}

/** Platzzahl festlegen; 0 nimmt ein leeres Magazin wieder weg. */
function Pflege({ m, onFertig, onZurueck }: { m: Magazin | null; onFertig: (titel: string) => void; onZurueck: () => void }) {
  const [nummer, setNummer] = useState(m?.arbeitsplatz ?? '')
  const [plaetze, setPlaetze] = useState(m?.plaetze ? String(m.plaetze) : '')
  const [wahl, setWahl] = useState<readonly { wert: string; text: string }[]>([])
  const { laeuft, fehler, setzeFehler, sende } = useSenden()
  const neu = m === null
  useEffect(() => {
    if (!neu) return
    const ctrl = new AbortController()
    getArbeitsplaetze(ctrl.signal).then((l) => setWahl(l.filter((a) => !a.gesperrt).map((a) => ({ wert: a.nummer, text: `${a.nummer} ${a.bezeichnung}` }))), (e: unknown) => { if (!ctrl.signal.aborted) setzeFehler({ alles: `Arbeitsplätze nicht geladen. ${fehlertext(e)}` }) })
    return () => ctrl.abort()
    // eslint-disable-next-line react-hooks/exhaustive-deps -- setzeFehler ist ein State-Setter
  }, [neu])
  const sichere = () => {
    const falsch: Record<string, string> = {}
    const n = lies(plaetze, 'plaetze', falsch, true)
    if (n === null && !falsch.plaetze) falsch.plaetze = 'Bitte die Zahl der Plätze eintippen.'
    if (!nummer) falsch.arbeitsplatz = 'Bitte die Maschine wählen.'
    if (n === null || Object.keys(falsch).length > 0) { setzeFehler(falsch); return }
    void sende({ nummer, n }, () => pflegeMagazin(nummer, m?.version ?? 0, n), () => onFertig(n === 0 ? `Magazin von ${nummer} entfernt.` : `${nummer}: Magazin mit ${formatNumber(n, 0)} Plätzen gesichert.`))
  }
  const sonst = uebrige(fehler, 'plaetze', 'arbeitsplatz')
  return (
    <section className="tw-card tw-rm-karte" aria-labelledby="rz-pflege">
      <h2 id="rz-pflege" className="tw-rm-titel">{m ? `Magazin von ${m.arbeitsplatz}` : 'Magazin einrichten'}</h2>
      <form className="tw-rm-form" aria-labelledby="rz-pflege" noValidate onSubmit={(e) => { e.preventDefault(); sichere() }}>
        {sonst ? <MessageStrip tone="negative" title="Nicht gesichert.">{sonst}</MessageStrip> : null}
        <div className="tw-rm-mengen">
          {neu ? <Wahlfeld id="rz-ap" label="Maschine" filter wert={nummer} onWert={(w) => { setNummer(w); setzeFehler({}) }} eintraege={wahl} fehler={fehler.arbeitsplatz} /> : null}
          <Zahlfeld id="rz-plaetze" label="Plätze" wert={plaetze} onWert={(w) => { setPlaetze(w); setzeFehler({}) }} hinweis="Nummeriert ab 1, wie an der Steuerung" fehler={fehler.plaetze} />
        </div>
        <div className="tw-rm-knoepfe"><button type="submit" className="tw-btn tw-btn-emphasized tw-rm-knopf" disabled={laeuft}>Sichern</button><button type="button" className="tw-btn tw-btn-transparent tw-rm-knopf" onClick={onZurueck}>Zurück</button></div>
      </form>
    </section>
  )
}
